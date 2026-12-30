using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using UnityStandardAssets.CrossPlatformInput;

namespace OpenworldCrime.Controls
{
    /// <summary>
    /// On-screen movement stick. Writes a -1..1 value into two virtual axes (Invector's mobile Horizontal / Vertical).
    /// The stick stays put in its corner (Recentre On Touch off): only a touch on or near it takes it. With Recentre On
    /// Touch on it moves to where the finger first touches inside its area instead. Pushing the finger forward past the rim
    /// (towards the SPRINT marker above the stick) holds the sprint button, GTA-style; pulling back releases it.
    /// Sprint lock (with a Sprint Lock Sprite): while the stick is dragged a sprint icon shows above it; letting go on the icon
    /// locks the stick forward at full sprint (steer with the camera) until the stick is touched again.
    /// </summary>
    public class VirtualJoystick : MonoBehaviour, IPointerDownHandler, IDragHandler, IPointerUpHandler
    {
        [SerializeField] private string horizontalAxis = "Horizontal";
        [SerializeField] private string verticalAxis = "Vertical";
        [SerializeField] private RectTransform background;
        [SerializeField] private RectTransform handle;
        [Tooltip("Handle travel (UI units) for full input.")]
        [SerializeField, Min(10f)] private float radius = 110f;
        [SerializeField, Range(0f, 0.5f)] private float deadZone = 0.1f;
        [Tooltip("Off: the stick stays in its place. On: it moves to where the finger first touches inside its area.")]
        [SerializeField] private bool recentreOnTouch = false;
        [Tooltip("Fixed stick: how far from its centre a touch still takes it (times the base's half-width).")]
        [SerializeField, Min(1f)] private float grabReach = 1.6f;

        [Header("Sprint by pushing past the rim")]
        [Tooltip("Virtual button held while sprinting. Empty = no joystick sprint.")]
        [SerializeField] private string sprintButtonName = "M_Sprint";
        [Tooltip("Finger distance from the stick centre, in stick radii, that starts sprinting.")]
        [SerializeField, Min(1f)] private float sprintPull = 1.35f;
        [Tooltip("How forward the push must be (0 = any direction, 1 = straight up).")]
        [SerializeField, Range(0f, 1f)] private float sprintForward = 0.55f;
        [Tooltip("Player controller. With Invector's continuous (toggle) sprint the stick taps the button to switch sprint on " +
                 "when pushed past the rim and taps it again when pulled back; without it the button is simply held.")]
        [SerializeField] private Invector.vCharacterController.vThirdPersonController controller;
        [Tooltip("Optional marker above the stick, tinted while sprinting.")]
        [SerializeField] private Graphic sprintIndicator;
        [SerializeField] private Color sprintIdleColor = new Color(1f, 1f, 1f, 0.35f);
        [SerializeField] private Color sprintActiveColor = new Color(1f, 0.65f, 0.1f, 0.95f);

        [Header("Sprint lock")]
        [Tooltip("Icon shown above the stick while dragging; letting go on it keeps sprinting forward. Empty = no sprint lock.")]
        [SerializeField] private Sprite sprintLockSprite;
        [Tooltip("Size of the sprint lock icon (UI units).")]
        [SerializeField, Min(40f)] private float sprintLockSize = 112f;
        [Tooltip("Gap between the top of the stick's base and the icon (UI units).")]
        [SerializeField] private float sprintLockGap = 34f;
        [SerializeField] private Color sprintLockIdle = new Color(1f, 1f, 1f, 0.55f);
        [SerializeField] private Color sprintLockHover = new Color(1f, 0.75f, 0.25f, 1f);
        [SerializeField] private Color sprintLockOn = new Color(1f, 0.6f, 0.1f, 1f);

        private const float SprintRetryInterval = 0.2f;
        private const float SprintLockFade = 0.15f;

        private RectTransform sprintLock;
        private Image sprintLockImage;
        private bool dragging, overLock, sprintLocked;
        private float sprintLockAlpha;

        /// <summary>The stick is locked forward at a sprint (released on the sprint lock icon).</summary>
        public bool SprintLocked => sprintLocked;

        private Vector2 backgroundHome;
        private Camera eventCamera;
        private bool sprinting;
        private float nextSprintTry;

        private void Awake()
        {
            if (background == null || handle == null)
            {
                Debug.LogError($"[{nameof(VirtualJoystick)}] Background or handle not assigned on '{name}'.", this);
                enabled = false;
                return;
            }
            backgroundHome = background.anchoredPosition;
            if (sprintIndicator != null) sprintIndicator.color = sprintIdleColor;
            if (sprintLockSprite != null) BuildSprintLock();
        }

        // The icon sits above the stick's base, in the same parent and anchors as the base.
        private void BuildSprintLock()
        {
            var go = new GameObject("Sprint Lock", typeof(RectTransform), typeof(Image));
            sprintLock = (RectTransform)go.transform;
            sprintLock.SetParent(background.parent, false);
            sprintLock.anchorMin = background.anchorMin;
            sprintLock.anchorMax = background.anchorMax;
            sprintLock.pivot = new Vector2(0.5f, 0.5f);
            sprintLock.sizeDelta = Vector2.one * sprintLockSize;
            sprintLock.anchoredPosition = backgroundHome + new Vector2(0f, background.rect.height * 0.5f + sprintLockGap + sprintLockSize * 0.5f);
            sprintLockImage = go.GetComponent<Image>();
            sprintLockImage.sprite = sprintLockSprite;
            sprintLockImage.preserveAspect = true;
            sprintLockImage.raycastTarget = false;   // the stick's own area takes the finger
            go.SetActive(false);
        }

        private bool OverSprintLock(Vector2 screen)
        {
            if (sprintLock == null) return false;
            // A little bigger than drawn: easy to hit with a thumb.
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(sprintLock, screen, eventCamera, out Vector2 local)) return false;
            return local.magnitude <= sprintLockSize * 0.75f;
        }

        // Fades in while the stick is used, stays lit while locked, grows a little under the finger.
        private void UpdateSprintLockIcon()
        {
            if (sprintLock == null) return;
            bool show = dragging || sprintLocked;
            float step = Time.unscaledDeltaTime / SprintLockFade;
            sprintLockAlpha = Mathf.MoveTowards(sprintLockAlpha, show ? 1f : 0f, step);
            bool visible = sprintLockAlpha > 0f;
            if (sprintLock.gameObject.activeSelf != visible) sprintLock.gameObject.SetActive(visible);
            if (!visible) return;
            Color c = sprintLocked ? sprintLockOn : overLock ? sprintLockHover : sprintLockIdle;
            c.a *= sprintLockAlpha;
            sprintLockImage.color = c;
            float scale = overLock || sprintLocked ? 1.15f : 1f;
            sprintLock.localScale = Vector3.Lerp(sprintLock.localScale, Vector3.one * scale, Mathf.Clamp01(Time.unscaledDeltaTime * 14f));
        }

        // The player character can change (character switch): use the one being played.
        private void FindController()
        {
            if (controller != null && controller.isActiveAndEnabled) return;
            var player = GamePlayer.Current;
            var found = player != null ? player.transform.GetComponentInParent<Invector.vCharacterController.vThirdPersonController>() : null;
            if (found != null) controller = found;
        }

        private void OnDisable() => ResetStick();

        // Invector only starts a sprint once the character is already moving forward, so a push from standstill can miss the
        // first tap. While the finger stays in the sprint zone, retry a few times a second until the controller is sprinting.
        /// <summary>Held by the SPRINT button (SprintHoldButton): sprints like pushing the stick into the sprint zone.</summary>
        public static bool SprintButtonHeld { get; set; }
        private bool zoneSprint;

        private void Update()
        {
            // A mission, cutscene or menu taking the player over ends a sprint lock / held sprint: when the controls came back
            // he kept running on his own (the stick stayed locked forward and the retry below switched the sprint on again).
            if ((sprintLocked || sprinting) && OnFootControlTaken())
            {
                engaged = false;
                ResetStick();
            }
            UpdateSprintLockIcon();
            if (sprinting) FindController();
            if (SprintButtonHeld != sprinting && (SprintButtonHeld || !zoneSprint)) SetSprint(zoneSprint || SprintButtonHeld);
            if (!sprinting || controller == null || !controller.useContinuousSprint || controller.isSprinting) return;
            if (Time.unscaledTime < nextSprintTry) return;
            nextSprintTry = Time.unscaledTime + SprintRetryInterval;
            CrossPlatformInputManager.SetButtonDown(sprintButtonName);
            CrossPlatformInputManager.SetButtonUp(sprintButtonName);
        }

        private OpenworldCrime.Player.PlayerManager manager;
        private bool OnFootControlTaken()
        {
            if (OpenworldCrime.Story.Missions.MissionHud.IsCutsceneOn) return true;
            var player = GamePlayer.Current;
            if (player == null) return false;
            if (manager == null || !manager.isActiveAndEnabled) manager = player.transform.GetComponentInParent<OpenworldCrime.Player.PlayerManager>();
            if (manager != null && manager.IsInVehicle) return false;
            return !player.ControlEnabled || manager != null && manager.IsInputLocked;
        }

        private bool engaged;   // this touch belongs to the stick (fixed stick: it started on or near it)

        public void OnPointerDown(PointerEventData eventData)
        {
            eventCamera = eventData.pressEventCamera;
            if (!recentreOnTouch)
            {
                // A fixed stick only answers a touch on or near it.
                background.anchoredPosition = backgroundHome;
                Vector2 centre = RectTransformUtility.WorldToScreenPoint(eventCamera, background.position);
                var canvas = background.GetComponentInParent<Canvas>();
                float scale = canvas != null ? canvas.rootCanvas.scaleFactor : 1f;
                float reach = background.rect.width * 0.5f * grabReach * scale;
                if (Vector2.Distance(eventData.position, centre) > reach) { engaged = false; return; }
            }
            engaged = true;
            // Touching the stick again ends a sprint lock: it is back under the finger.
            sprintLocked = false;
            dragging = true;
            // The result is relative to the parent's pivot, so it goes into localPosition (anchoredPosition is relative to the anchors).
            if (recentreOnTouch && RectTransformUtility.ScreenPointToLocalPointInRectangle((RectTransform)background.parent, eventData.position, eventCamera, out Vector2 local))
                background.localPosition = local;
            OnDrag(eventData);
        }

        public void OnDrag(PointerEventData eventData)
        {
            if (!engaged) return;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(background, eventData.position, eventCamera, out Vector2 local)) return;
            Vector2 offset = Vector2.ClampMagnitude(local, radius);
            handle.anchoredPosition = offset;
            Vector2 value = offset / radius;
            if (value.magnitude < deadZone) value = Vector2.zero;
            CrossPlatformInputManager.SetAxis(horizontalAxis, value.x);
            CrossPlatformInputManager.SetAxis(verticalAxis, value.y);

            overLock = OverSprintLock(eventData.position);
            zoneSprint = overLock || (local.magnitude > radius * sprintPull && local.normalized.y > sprintForward);
            SetSprint(zoneSprint || SprintButtonHeld);
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            if (!engaged) return;
            engaged = false;
            dragging = false;
            if (overLock && OverSprintLock(eventData.position))
            {
                LockSprint();
                return;
            }
            ResetStick();
        }

        // Full forward, sprinting, with the knob held at the top of the base, until the stick is touched again.
        private void LockSprint()
        {
            sprintLocked = true;
            overLock = false;
            background.anchoredPosition = backgroundHome;
            handle.anchoredPosition = new Vector2(0f, radius);
            CrossPlatformInputManager.SetAxis(horizontalAxis, 0f);
            CrossPlatformInputManager.SetAxis(verticalAxis, 1f);
            zoneSprint = true;
            FindController();
            SetSprint(true);
        }

        private void SetSprint(bool value)
        {
            if (value == sprinting || string.IsNullOrEmpty(sprintButtonName)) return;
            sprinting = value;
            if (controller != null && controller.useContinuousSprint)
            {
                // Toggle sprint: one tap switches it, so only tap when the controller's state differs from what we want.
                if (controller.isSprinting != value)
                {
                    CrossPlatformInputManager.SetButtonDown(sprintButtonName);
                    CrossPlatformInputManager.SetButtonUp(sprintButtonName);
                }
                nextSprintTry = Time.unscaledTime + SprintRetryInterval;
            }
            else if (value) CrossPlatformInputManager.SetButtonDown(sprintButtonName);
            else CrossPlatformInputManager.SetButtonUp(sprintButtonName);
            if (sprintIndicator != null) sprintIndicator.color = value ? sprintActiveColor : sprintIdleColor;
        }

        private void ResetStick()
        {
            sprintLocked = dragging = overLock = false;
            zoneSprint = false;
            SetSprint(false);
            if (handle != null) handle.anchoredPosition = Vector2.zero;
            if (background != null) background.anchoredPosition = backgroundHome;
            CrossPlatformInputManager.SetAxisZero(horizontalAxis);
            CrossPlatformInputManager.SetAxisZero(verticalAxis);
        }
    }
}
