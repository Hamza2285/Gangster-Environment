using System;
using Invector.vCharacterController;
using OpenworldCrime.Player;
using UnityEngine;
using UnityStandardAssets.CrossPlatformInput;

namespace OpenworldCrime.Controls
{
    /// <summary>
    /// Owner of the control scheme (lives under ///Manager///, one per scene, not a Singleton).
    /// - Mobile on: Invector reads the on-screen controls (vInput device = Mobile, its virtual input names), RCC uses its
    ///   mobile controller, the on-foot buttons show while walking and the RCC mobile canvas + exit button while driving (the exit
    ///   button not while getting out is locked, see PlayerVehicleInteraction.SetExitLock).
    /// - Mobile off: keyboard / mouse only, no on-screen buttons.
    /// Invector's automatic device switching (vInput.OnGUI) is turned off so this checkbox is the only source of truth.
    /// Touch devices always start in mobile mode. Elsewhere toggle <see cref="useMobileControls"/> in the Inspector (also in play
    /// mode) or call <see cref="SetMobile"/>. Mobile mode needs the MOBILE_INPUT scripting define: without it Invector reports every
    /// mobile button as held.
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(-10000)]
    public class ControlsModeManager : MonoBehaviour
    {
        [Header("Mode")]
        [Tooltip("On: on-screen touch controls. Off: keyboard and mouse, no on-screen buttons.")]
        [SerializeField] private bool useMobileControls;

        [Header("References")]
        [SerializeField] private OpenworldCrime.Player.PlayerManager playerManager; // qualified: SharedAssets has a global PlayerManager
        [SerializeField] private vThirdPersonInput playerInput;
        [Tooltip("On-foot controls (joystick, look area, action buttons). Shown in mobile mode while not in a vehicle.")]
        [SerializeField] private GameObject onFootControls;
        [Tooltip("Our in-vehicle controls (exit button). Shown in mobile mode while in a vehicle.")]
        [SerializeField] private GameObject vehicleControls;
        [Tooltip("RCC mobile canvas (gas, brake, steering, handbrake, dashboard). Shown in mobile mode while in a vehicle.")]
        [SerializeField] private GameObject rccCanvas;
        [Tooltip("Keyboard-only HUD (e.g. Invector's equip-slot display with key hints). Hidden in mobile mode so it never " +
                 "covers or blocks the touch controls.")]
        [SerializeField] private GameObject[] keyboardOnlyObjects = new GameObject[0];

        /// <summary>Raised after the control mode changed (true = mobile).</summary>
        public static event Action<bool> OnControlsModeChanged;

        public bool IsMobile => useMobileControls;

        private bool applied;
        private bool appliedMobile;
        private bool cursorReleasedByEscape;
        private bool[] keyboardOnlyStartStates = new bool[0];
        // The player's vehicle interaction (same object as the PlayerManager): the exit button shows only once he is seated,
        // not while getting in or already getting out.
        private PlayerVehicleInteraction vehicleInteraction;
#if UNITY_EDITOR
        // RCC keeps the controller type on its shared settings asset; put it back after play mode.
        private int originalRccControllerIndex = -1;
#endif

        private void Awake()
        {
            if (Application.isMobilePlatform) useMobileControls = true;
            if (playerManager == null) Debug.LogWarning($"[{nameof(ControlsModeManager)}] No PlayerManager on '{name}'; on-foot / vehicle layouts won't switch.", this);
            if (onFootControls == null || rccCanvas == null) Debug.LogWarning($"[{nameof(ControlsModeManager)}] On-screen control roots are not all assigned on '{name}'.", this);
            // Remember how each keyboard-only HUD started (a canvas may be off by design) so keyboard mode restores exactly that.
            keyboardOnlyStartStates = new bool[keyboardOnlyObjects.Length];
            for (int i = 0; i < keyboardOnlyObjects.Length; i++)
            {
                Canvas canvas = keyboardOnlyObjects[i] != null ? keyboardOnlyObjects[i].GetComponent<Canvas>() : null;
                keyboardOnlyStartStates[i] = canvas == null || canvas.enabled;
            }
#if UNITY_EDITOR
            originalRccControllerIndex = RCC_Settings.Instance.controllerSelectedIndex;
#endif
        }

        private void OnEnable()
        {
            if (playerManager != null) playerManager.OnStateChanged += HandlePlayerStateChanged;
            PlayerVehicleInteraction.OnExitLockChanged += HandleExitLockChanged;
            // Looked up here, not cached once: a character switch retargets playerManager and cycles this component.
            vehicleInteraction = playerManager != null ? playerManager.GetComponent<PlayerVehicleInteraction>() : null;
            if (vehicleInteraction != null) vehicleInteraction.OnStateChanged += HandleVehicleStateChanged;
            if (applied) RefreshLayout();
        }

        private void Start() => Apply();

        private void OnDisable()
        {
            if (playerManager != null) playerManager.OnStateChanged -= HandlePlayerStateChanged;
            PlayerVehicleInteraction.OnExitLockChanged -= HandleExitLockChanged;
            if (vehicleInteraction != null) vehicleInteraction.OnStateChanged -= HandleVehicleStateChanged;
            vehicleInteraction = null;
        }

#if UNITY_EDITOR
        private void OnDestroy()
        {
            if (originalRccControllerIndex >= 0 && RCC_Settings.Instance.controllerSelectedIndex != originalRccControllerIndex)
                RCC_SceneManager.SetController(originalRccControllerIndex);
        }

        // Ticking the checkbox in play mode switches immediately.
        private void OnValidate()
        {
            if (Application.isPlaying && applied && appliedMobile != useMobileControls) Apply();
        }
#endif

        private void Update()
        {
            // Presses from the on-screen controls become visible to every script this frame.
            CrossPlatformInputManager.Tick();

            // Unity's UI input module ignores all drags (joystick, look area) while the cursor is locked, and Invector locks it
            // in its own Start and again after menus. Touch controls need it free, so mobile mode keeps it unlocked.
            if (useMobileControls && Cursor.lockState != CursorLockMode.None)
            {
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
            }
            else if (!useMobileControls)
            {
                UpdateDesktopCursor(Application.isFocused);
            }
        }

        // RCC's scene manager unlocks the cursor on Esc and nothing locks it again, while Invector keeps it hidden: an invisible
        // cursor that wanders onto a second monitor. A hidden cursor is therefore always locked here. Esc frees it and a click
        // takes it back. Menus that show the cursor (map, inventory) are left alone because they make it visible.
        private void UpdateDesktopCursor(bool focused)
        {
            if (!focused) return;

            if (cursorReleasedByEscape)
            {
                if (!Input.GetMouseButtonDown(0)) return;
                cursorReleasedByEscape = false;
                Cursor.visible = false;
                Cursor.lockState = CursorLockMode.Locked;
                return;
            }

            if (Input.GetKeyDown(KeyCode.Escape) && !Cursor.visible)
            {
                cursorReleasedByEscape = true;
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
                return;
            }

            if (!Cursor.visible && Cursor.lockState != CursorLockMode.Locked) Cursor.lockState = CursorLockMode.Locked;
        }

        /// <summary>Switches between on-screen touch controls (true) and keyboard / mouse (false).</summary>
        public void SetMobile(bool mobile)
        {
            if (applied && mobile == useMobileControls) return;
            useMobileControls = mobile;
            Apply();
        }

        private void Apply()
        {
#if !MOBILE_INPUT
            if (useMobileControls)
            {
                Debug.LogError($"[{nameof(ControlsModeManager)}] Mobile controls need the MOBILE_INPUT scripting define for this build target; staying on keyboard / mouse.", this);
                useMobileControls = false;
            }
#endif
            applied = true;
            appliedMobile = useMobileControls;
            CrossPlatformInputManager.ResetAll();

            vInput input = vInput.instance;
            input.inputDevice = useMobileControls ? InputDevice.Mobile : InputDevice.MouseKeyboard;
            input.enabled = false;

            RCC_SceneManager.SetController(useMobileControls ? 1 : 0);

            if (useMobileControls && playerInput != null)
            {
                playerInput.ShowCursor(true);
                playerInput.LockCursor(true);
            }
            else if (playerInput != null)
            {
                playerInput.ShowCursor(playerInput.showCursorOnStart);
                playerInput.LockCursor(playerInput.unlockCursorOnStart);
            }

            RefreshLayout();
            OnControlsModeChanged?.Invoke(useMobileControls);
        }

        // Invector shows its equipment slot boxes again by itself (weapon change, inventory closing, character switch), which
        // put them over the stick on phones: in mobile mode they are pushed back to hidden every frame.
        private void LateUpdate()
        {
            if (!applied || !useMobileControls) return;
            for (int i = 0; i < keyboardOnlyObjects.Length; i++)
            {
                GameObject target = keyboardOnlyObjects[i];
                if (target == null) continue;
                Canvas canvas = target.GetComponent<Canvas>();
                CanvasGroup group = canvas == null ? target.GetComponent<CanvasGroup>() : null;
                if ((canvas != null && canvas.enabled) || (canvas == null && (group == null || group.alpha > 0f || group.blocksRaycasts)))
                    SetHudVisible(target, false);
            }
        }

        private void HandlePlayerStateChanged(PlayerState state) => RefreshLayout();

        // The exit button goes while getting out is locked (e.g. the intro chase until the cops are lost).
        private void HandleExitLockChanged(bool locked) => RefreshLayout();

        private void HandleVehicleStateChanged(VehicleInteractionState state) => RefreshLayout();

        private void RefreshLayout()
        {
            bool inVehicle = playerManager != null && playerManager.IsInVehicle;
            if (onFootControls != null) onFootControls.SetActive(useMobileControls && !inVehicle);
            bool seated = inVehicle && (vehicleInteraction == null || vehicleInteraction.State == VehicleInteractionState.InVehicle);
            if (vehicleControls != null) vehicleControls.SetActive(useMobileControls && seated && !PlayerVehicleInteraction.IsExitLocked);
            if (rccCanvas != null) rccCanvas.SetActive(useMobileControls && inVehicle);
            for (int i = 0; i < keyboardOnlyObjects.Length; i++)
                if (keyboardOnlyObjects[i] != null) SetHudVisible(keyboardOnlyObjects[i], !useMobileControls && keyboardOnlyStartStates[i]);
        }

        // Third-party HUD keeps running (Invector starts coroutines on these objects), so it is hidden without deactivating:
        // a canvas is switched off, anything else gets a transparent, non-blocking CanvasGroup.
        private static void SetHudVisible(GameObject target, bool visible)
        {
            Canvas canvas = target.GetComponent<Canvas>();
            if (canvas != null)
            {
                canvas.enabled = visible;
                UnityEngine.UI.GraphicRaycaster raycaster = target.GetComponent<UnityEngine.UI.GraphicRaycaster>();
                if (raycaster != null) raycaster.enabled = visible;
                return;
            }
            CanvasGroup group = target.GetComponent<CanvasGroup>();
            if (group == null)
            {
                if (visible) return;
                group = target.AddComponent<CanvasGroup>();
            }
            group.alpha = visible ? 1f : 0f;
            group.blocksRaycasts = visible;
            group.interactable = visible;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => OnControlsModeChanged = null;
    }
}
