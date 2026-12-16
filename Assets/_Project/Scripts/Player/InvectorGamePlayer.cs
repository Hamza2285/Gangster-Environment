using System.Collections.Generic;
using Invector.vCamera;
using UnityEngine;

namespace OpenworldCrime.Player
{
    /// <summary>
    /// Connects the Invector player to the map, taxi and route line (<see cref="IGamePlayer"/>). Lives on the player root.
    /// Those systems move the object they get as <see cref="CameraPivot"/> and reparent it, which would break the Invector camera,
    /// so they get a stand-in transform and this script copies it to the Main Camera while riding in a taxi.
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(1000)] // After TaxiService.LateUpdate has moved the pivot.
    public class InvectorGamePlayer : MonoBehaviour, IGamePlayer
    {
        [Header("Player")]
        [SerializeField] private PlayerManager playerManager;
        [SerializeField] private PlayerVehicleInteraction vehicleInteraction;
        [SerializeField] private Rigidbody body;
        [SerializeField] private CapsuleCollider capsule;
        [Tooltip("Hidden while the player rides in a taxi.")]
        [SerializeField] private GameObject characterModel;

        [Header("Camera")]
        [SerializeField] private vThirdPersonCamera thirdPersonCamera;
        [SerializeField] private Camera playerCamera;
        [Tooltip("Empty child of the player that the taxi moves during a trip.")]
        [SerializeField] private Transform rideCameraPivot;

        private readonly List<Renderer> hiddenRenderers = new List<Renderer>();
        private bool controlEnabled = true;
        private bool riding;
        private bool posed;

        /// <summary>
        /// A playable character became the one being played (its player root switched on: scene start or a character switch).
        /// </summary>
        public static event System.Action<InvectorGamePlayer> OnPlayerActivated;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => OnPlayerActivated = null;

        public Transform CameraPivot => rideCameraPivot;
        /// <summary>The player's view camera (moved directly by the caller while <see cref="IsPosed"/>).</summary>
        public Camera PlayerCamera => playerCamera;
        /// <summary>True while another system holds the body in a pose (e.g. sitting) and owns the camera.</summary>
        public bool IsPosed => posed;
        public bool ControlEnabled => controlEnabled;
        public float FacingYaw => transform.eulerAngles.y;

        private void Awake()
        {
            if (playerManager == null || vehicleInteraction == null || body == null || capsule == null || characterModel == null
                || thirdPersonCamera == null || playerCamera == null || rideCameraPivot == null)
            {
                Debug.LogError($"[{nameof(InvectorGamePlayer)}] Missing references on '{name}'; the map and taxi will not work with this player.", this);
                enabled = false;
            }
        }

        private void OnEnable()
        {
            GamePlayer.Register(this);
            vehicleInteraction.OnVehicleEnterStarted += HandleVehicleEnterStarted;
            vehicleInteraction.OnVehicleExited += HandleVehicleExited;
            OnPlayerActivated?.Invoke(this);
        }

        private void OnDisable()
        {
            GamePlayer.Unregister(this);
            GamePlayer.InVehicle = false;
            vehicleInteraction.OnVehicleEnterStarted -= HandleVehicleEnterStarted;
            vehicleInteraction.OnVehicleExited -= HandleVehicleExited;
        }

        private void LateUpdate()
        {
            // The enter / exit events miss a get-in called off half way (carjack abandoned, player killed, car destroyed): left
            // set, the flag hid the on-foot touch buttons (get in, taxi) for good. It follows the interaction state instead.
            if (vehicleInteraction != null && ReferenceEquals(GamePlayer.Current, this))
            {
                VehicleInteractionState state = vehicleInteraction.State;
                GamePlayer.InVehicle = state != VehicleInteractionState.OnFoot && state != VehicleInteractionState.Approaching;
            }
            if (riding) playerCamera.transform.SetPositionAndRotation(rideCameraPivot.position, rideCameraPivot.rotation);
        }

        public void SetControl(bool enabledNow)
        {
            if (controlEnabled == enabledNow) return;
            controlEnabled = enabledNow;
            // The full map can open while driving; the vehicle system owns the player then - and also while it walks him to a
            // car or gets him in / out of one: unlocking his input half way through left the controls half working.
            if (!playerManager.IsInVehicle && vehicleInteraction.State == VehicleInteractionState.OnFoot) playerManager.SetInputLocked(!enabledNow);
            if (enabledNow) EndRide();
        }

        public void LockCursor(bool locked)
        {
            Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !locked;
        }

        public void ResetLook()
        {
            thirdPersonCamera.mouseX = transform.eulerAngles.y;
        }

        public void SetRidingPose(Vector3 position, float yaw)
        {
            if (!riding) BeginRide();
            transform.SetPositionAndRotation(position, Quaternion.Euler(0f, yaw, 0f));
        }

        public void Teleport(Vector3 feetPosition, float yaw)
        {
            EndRide();
            transform.SetPositionAndRotation(feetPosition, Quaternion.Euler(0f, yaw, 0f));
            body.position = feetPosition;
            body.linearVelocity = Vector3.zero;
            Physics.SyncTransforms();
        }

        /// <summary>
        /// Holds the visible player in a pose placed by another system (seats): physics body frozen, capsule off, the
        /// Invector camera paused so the caller can place <see cref="PlayerCamera"/>. Ending the pose puts the camera back
        /// behind the player, looking along <paramref name="yaw"/>.
        /// </summary>
        public void SetPosed(bool enable, float yaw = 0f)
        {
            if (posed == enable || riding) return;
            posed = enable;
            if (enable)
            {
                body.linearVelocity = Vector3.zero;
                body.isKinematic = true;
                capsule.enabled = false;
                thirdPersonCamera.enabled = false;
                return;
            }
            body.isKinematic = false;
            body.position = transform.position;
            capsule.enabled = true;
            playerCamera.transform.localPosition = Vector3.zero;
            playerCamera.transform.localRotation = Quaternion.identity;
            thirdPersonCamera.transform.SetPositionAndRotation(transform.position - Quaternion.Euler(0f, yaw, 0f) * Vector3.forward * 2.5f + Vector3.up * 1.7f, Quaternion.Euler(8f, yaw, 0f));
            thirdPersonCamera.enabled = true;
            thirdPersonCamera.Init();
            thirdPersonCamera.mouseX = yaw;
            thirdPersonCamera.mouseY = 8f;
            Physics.SyncTransforms();
        }

        private void BeginRide()
        {
            riding = true;
            body.linearVelocity = Vector3.zero;
            body.isKinematic = true;
            capsule.enabled = false;
            thirdPersonCamera.enabled = false;
            HideModel();
        }

        private void EndRide()
        {
            if (!riding) return;
            riding = false;
            body.isKinematic = false;
            capsule.enabled = true;
            thirdPersonCamera.enabled = true;
            playerCamera.transform.localPosition = Vector3.zero;
            playerCamera.transform.localRotation = Quaternion.identity;
            ShowModel();
        }

        // Looked up per ride: equipped weapons are added to the model at runtime.
        private void HideModel()
        {
            foreach (Renderer part in characterModel.GetComponentsInChildren<Renderer>())
            {
                if (!part.enabled) continue;
                part.enabled = false;
                hiddenRenderers.Add(part);
            }
        }

        private void ShowModel()
        {
            foreach (Renderer part in hiddenRenderers)
            {
                if (part != null) part.enabled = true;
            }
            hiddenRenderers.Clear();
        }

        private void HandleVehicleEnterStarted(OpenworldCrime.Vehicles.IVehicleController vehicle) => GamePlayer.InVehicle = true;

        private void HandleVehicleExited(OpenworldCrime.Vehicles.IVehicleController vehicle) => GamePlayer.InVehicle = false;
    }
}
