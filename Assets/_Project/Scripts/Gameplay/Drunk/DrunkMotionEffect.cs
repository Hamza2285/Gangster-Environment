using OpenworldCrime.Player;
using OpenworldCrime.Vehicles;
using UnityEngine;

namespace OpenworldCrime.Gameplay
{
    using PlayerManager = OpenworldCrime.Player.PlayerManager; // SharedAssets has a global PlayerManager

    /// <summary>
    /// How being drunk handles, driven by <see cref="DrunkManager.Intensity"/> (there is no drunk walk clip in the project):
    /// - on foot the move input is swung left and right by a slow wobble and slowed a little, sprinting is off, so the
    ///   player weaves instead of walking straight; Invector's input is only adjusted after it was read for the frame;
    /// - driving (cars, bikes, boats; not aircraft) the vehicle gets a gentle, slowly changing yaw pull that the player has
    ///   to steer against, scaled by speed.
    /// Follows the character being played. Sits on the DrunkSystem prefab next to the <see cref="DrunkManager"/>.
    /// </summary>
    [DefaultExecutionOrder(500)] // after vThirdPersonInput.Update has written this frame's move input
    [DisallowMultipleComponent]
    public class DrunkMotionEffect : MonoBehaviour
    {
        [Header("On foot (at full intensity)")]
        [Tooltip("How far the walking direction swings either side.")]
        [SerializeField, Range(0f, 60f)] private float weaveDegrees = 28f;
        [SerializeField, Range(0.3f, 1f)] private float moveSpeedScale = 0.8f;
        [SerializeField, Range(0.1f, 3f)] private float weaveSpeed = 1f;

        [Header("Driving (at full intensity)")]
        [Tooltip("Yaw pull as angular acceleration (rad/s²).")]
        [SerializeField, Range(0f, 3f)] private float steeringDrift = 1.2f;
        [Tooltip("Below this speed (m/s) there is no pull; it reaches full strength 12 m/s above it.")]
        [SerializeField, Min(0f)] private float driftMinSpeed = 3f;

        private PlayerManager player;
        private PlayerVehicleInteraction vehicles;
        private Rigidbody vehicleBody;
        private float time;

        private void OnEnable()
        {
            InvectorGamePlayer.OnPlayerActivated += HandlePlayerActivated;
            PlayableCharacter current = PlayableCharacter.Current;
            Bind(current != null ? current.gameObject : null);
        }

        private void OnDisable()
        {
            InvectorGamePlayer.OnPlayerActivated -= HandlePlayerActivated;
            Bind(null);
        }

        private void HandlePlayerActivated(InvectorGamePlayer gamePlayer) => Bind(gamePlayer != null ? gamePlayer.gameObject : null);

        private void Bind(GameObject playerRoot)
        {
            if (vehicles != null)
            {
                vehicles.OnVehicleEntered -= HandleVehicleEntered;
                vehicles.OnVehicleExited -= HandleVehicleExited;
            }
            player = playerRoot != null ? playerRoot.GetComponent<PlayerManager>() : null;
            vehicles = playerRoot != null ? playerRoot.GetComponent<PlayerVehicleInteraction>() : null;
            vehicleBody = null;
            if (vehicles == null) return;
            vehicles.OnVehicleEntered += HandleVehicleEntered;
            vehicles.OnVehicleExited += HandleVehicleExited;
            if (vehicles.CurrentVehicle != null) HandleVehicleEntered(vehicles.CurrentVehicle);
        }

        private void HandleVehicleEntered(IVehicleController vehicle)
        {
            vehicleBody = vehicle == null || vehicle is IFlyingVehicle ? null : vehicle.transform.GetComponentInParent<Rigidbody>();
        }

        private void HandleVehicleExited(IVehicleController vehicle) => vehicleBody = null;

        private static float Intensity => DrunkManager.Instance != null ? DrunkManager.Instance.Intensity : 0f;

        // Per frame: the on-foot weave has to adjust Invector's move input every frame while drunk (returns at once while sober).
        private void Update()
        {
            float k = Intensity;
            if (k <= 0.001f)
            {
                time = 0f;
                return;
            }
            time += Time.deltaTime * weaveSpeed;
            if (player == null || player.IsInputLocked || player.IsInVehicle) return;
            var controller = player.Controller;
            if (controller == null) return;
            Vector3 input = controller.input;
            if (input.sqrMagnitude < 0.0025f) return;
            float angle = weaveDegrees * k * (Mathf.Sin(time * 1.1f) * 0.7f + Mathf.Sin(time * 2.3f + 1f) * 0.3f);
            controller.input = Quaternion.Euler(0f, angle, 0f) * input * Mathf.Lerp(1f, moveSpeedScale, k);
            if (k > 0.5f && controller.isSprinting) controller.isSprinting = false;
        }

        private void FixedUpdate()
        {
            if (vehicleBody == null || player == null || !player.IsInVehicle) return;
            float k = Intensity;
            if (k <= 0.001f) return;
            float speed = vehicleBody.linearVelocity.magnitude;
            if (speed < driftMinSpeed) return;
            float speedFactor = Mathf.Clamp01((speed - driftMinSpeed) / 12f);
            float pull = Mathf.Sin(time * 0.55f) * 0.75f + Mathf.Sin(time * 1.37f + 0.5f) * 0.25f;
            vehicleBody.AddTorque(vehicleBody.transform.up * (steeringDrift * k * speedFactor * pull), ForceMode.Acceleration);
        }
    }
}
