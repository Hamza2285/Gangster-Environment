using System;
using System.Collections.Generic;
using Invector.vCharacterController;
using OpenworldCrime.Controls;
using OpenworldCrime.Environment;
using UnityEngine;

namespace OpenworldCrime.Vehicles
{
    /// <summary>
    /// A drivable motor boat (one per boat, not a Singleton). Plugs into the player's normal enter / exit flow as an
    /// <see cref="IVehicleController"/> (quick mount: the player hops onto the helm seat; PlayerVehicleInteraction owns the
    /// get-in / get-out), like the helicopter, so nothing on the player side is boat specific.
    /// Floating (arcade, mobile friendly): four hull points are pushed up by how deep they sit under the water surface
    /// (<see cref="WaterManager.TryGetSurface"/>) plus a gentle swell, damped, so the boat bobs, pitches and rolls on its own.
    /// The propeller (stern) only pushes while it is in the water: on land / a beach the boat cannot be driven, and it can only
    /// be got into while it floats. Steering turns the hull (more with speed), sideways slip is damped hard (it carves).
    /// Getting out only when slow and next to dry land (a dock, the shore): <see cref="GetExitPoint"/> picks the dry side.
    /// Input: keyboard W / S (throttle / reverse), A / D (steer); touch: BoatHudView's buttons, read through Invector's
    /// GenericInput (<see cref="TouchAwareInput"/>). Damage / wreck: <see cref="VehicleHealth"/> on the same object; a wreck sinks.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Rigidbody))]
    public class BoatController : MonoBehaviour, IVehicleController, IVehicleExitRule, IVehicleEntrySide
    {
        [Header("Parts")]
        [SerializeField] private Rigidbody body;
        [Tooltip("Optional: health / crash damage / wreck (shared VehicleDamageSettings).")]
        [SerializeField] private VehicleHealth health;
        [Tooltip("The city's water. Set by whoever spawns the boat (SetWater); looked up once when left empty.")]
        [SerializeField] private WaterManager water;

        [Header("Seat & Points")]
        [SerializeField] private Transform driverSeat;
        [Tooltip("Where a passenger (e.g. a mission partner) sits. Optional.")]
        [SerializeField] private Transform passengerSeat;
        [SerializeField] private Transform enterPoint;
        [Tooltip("Exit points checked for dry land, in order (sides, bow, stern). The first one with dry ground under it is used.")]
        [SerializeField] private Transform[] exitPoints = new Transform[0];
        [SerializeField] private Transform interactionPoint;
        [Tooltip("Static seated driver shown while driving (SeatedDriverLook dresses it). Inactive by default.")]
        [SerializeField] private GameObject driverDummy;

        [Header("Camera")]
        [SerializeField] private HelicopterCamera chaseCamera;

        [Header("Input")]
        [SerializeField] private GenericInput forwardInput = new GenericInput("W", "", "M_BoatForward");
        [SerializeField] private GenericInput reverseInput = new GenericInput("S", "", "M_BoatReverse");
        [SerializeField] private GenericInput leftInput = new GenericInput("A", "", "M_BoatLeft");
        [SerializeField] private GenericInput rightInput = new GenericInput("D", "", "M_BoatRight");

        [Header("Floating")]
        [Tooltip("Centre of mass (local): low and a little aft keeps it upright and the bow light.")]
        [SerializeField] private Vector3 centerOfMass = new Vector3(0f, -0.35f, -0.3f);
        [Tooltip("Hull points (local) that float: bow left / right, stern left / right. At rest they sit Rest Depth under the surface.")]
        [SerializeField] private Vector3[] floatPoints =
        {
            new Vector3(-0.9f, -0.3f, 1.9f), new Vector3(0.9f, -0.3f, 1.9f),
            new Vector3(-0.9f, -0.3f, -2.0f), new Vector3(0.9f, -0.3f, -2.0f),
        };
        [Tooltip("Depth (m) of the float points under the surface at rest.")]
        [SerializeField, Min(0.05f)] private float restDepth = 0.3f;
        [Tooltip("Largest buoyancy per point as a share of its weight (stops it shooting out of the water after a drop).")]
        [SerializeField, Min(1f)] private float maxBuoyancy = 3f;
        [Tooltip("Vertical damping at the float points (1/s).")]
        [SerializeField, Min(0f)] private float heaveDamping = 3.2f;
        [Tooltip("Swell height (m) and period (s): the bobbing.")]
        [SerializeField, Min(0f)] private float swellHeight = 0.12f;
        [SerializeField, Min(0.5f)] private float swellPeriod = 3.4f;
        [SerializeField, Min(1f)] private float swellLength = 14f;

        [Header("Driving")]
        [SerializeField, Min(1f)] private float maxForwardSpeed = 19f;
        [SerializeField, Min(0.5f)] private float maxReverseSpeed = 5f;
        [Tooltip("Thrust acceleration (m/s²) at full throttle.")]
        [SerializeField, Min(0.5f)] private float thrust = 7f;
        [Tooltip("Reverse thrust multiplier while the hull is partly on a beach (pushing off the sand).")]
        [SerializeField, Min(1f)] private float beachPushOff = 2.6f;
        [Tooltip("Speed loss in the water with the throttle off (1/s).")]
        [SerializeField, Min(0f)] private float forwardDrag = 0.35f;
        [Tooltip("Sideways slip damping (1/s): high = carves like a keel.")]
        [SerializeField, Min(0f)] private float sideDrag = 2.6f;
        [Tooltip("Turn rate (deg/s) at full steer and speed; a little at standstill.")]
        [SerializeField, Min(1f)] private float turnRate = 55f;
        [SerializeField, Range(0f, 1f)] private float standstillTurnShare = 0.3f;
        [Tooltip("Roll into a turn (deg) and nose up under full throttle (deg).")]
        [SerializeField, Range(0f, 20f)] private float turnLean = 7f;
        [SerializeField, Range(0f, 15f)] private float throttleNoseUp = 4f;
        [Tooltip("Propeller position (local); it pushes only while under the surface.")]
        [SerializeField] private Vector3 propeller = new Vector3(0f, -0.35f, -2.7f);

        [Header("Getting In / Out")]
        [SerializeField, Min(0f)] private float maxEnterSpeed = 2f;
        [SerializeField, Min(0f)] private float maxExitSpeed = 3f;
        [Tooltip("Dry ground for an exit must be at least this high above the water (m).")]
        [SerializeField, Min(0f)] private float dryMargin = 0.25f;
        [SerializeField] private LayerMask groundLayers = 1;
        [Tooltip("How far above an exit point dry ground is looked for (a dock can stand a few metres above the water).")]
        [SerializeField, Min(0.5f)] private float dryProbeHeight = 4f;

        [Header("Effects")]
        [SerializeField] private AudioSource engineAudio;
        [SerializeField, Range(0f, 1f)] private float idleVolume = 0.25f;
        [SerializeField, Range(0f, 1f)] private float fullVolume = 0.75f;
        [SerializeField] private float idlePitch = 0.5f;
        [SerializeField] private float fullPitch = 1.05f;
        [Tooltip("Wake / spray at the stern; emission follows speed (cheap: a few particles).")]
        [SerializeField] private ParticleSystem wake;
        [SerializeField, Min(0f)] private float maxWakeRate = 22f;

        /// <summary>The player took (true) or gave up (false) the wheel of a boat.</summary>
        public static event Action<BoatController, bool> OnPlayerDrivingChanged;

        public bool IsOccupied { get; private set; }
        public bool IsControlled { get; private set; }
        public float CurrentSpeed => body != null ? body.linearVelocity.magnitude : 0f;
        /// <summary>True while the hull floats (at least half its float points in the water, propeller wet or not).</summary>
        public bool IsFloating { get; private set; }
        /// <summary>True while the propeller is under the surface (the boat can be driven).</summary>
        public bool PropellerInWater { get; private set; }
        public bool CanExit => IsOccupied && CurrentSpeed <= maxExitSpeed && FindDryExit() != null;
        public bool UsesQuickMount => true;
        public bool AllowsBailOut => false;
        public bool AllowsAirJump => false;
        /// <summary>Only from dry land beside a floating boat (a dock, the shore): never from the water or onto a beached hull.</summary>
        public bool CanEnter => isValid && isActiveAndEnabled && !IsOccupied && !IsWrecked && IsFloating && CurrentSpeed <= maxEnterSpeed
                                && FindDryExit() != null;
        public bool IsWrecked => health != null && health.IsDestroyed;
        public bool IsReadyForEntry => CurrentSpeed <= maxEnterSpeed;
        public VehicleEntryPrompt EntryPrompt => VehicleEntryPrompt.Enter;
        /// <summary>Where a passenger sits (null when the boat has no passenger seat).</summary>
        public Transform PassengerSeat => passengerSeat;
        /// <summary>Current throttle (-1 reverse .. 1 full ahead) after input / scripted control.</summary>
        public float Throttle { get; private set; }

        private bool isValid;
        private bool externalInput;
        private float smoothThrottle;
        private float externalThrottle, externalSteer;
        private float steer;
        private Collider[] colliders = new Collider[0];
        private bool wrecked;
        private Transform exitSpot;

        private void Reset() => body = GetComponent<Rigidbody>();

        private void Awake()
        {
            if (body == null) body = GetComponent<Rigidbody>();
            isValid = body != null && driverSeat != null && enterPoint != null && exitPoints != null && exitPoints.Length > 0;
            if (!isValid)
            {
                Debug.LogError($"[{nameof(BoatController)}] Missing references on '{name}' (Rigidbody, DriverSeat, EnterPoint, ExitPoints).", this);
                return;
            }
            colliders = GetComponentsInChildren<Collider>(true);
            body.centerOfMass = centerOfMass;
            if (driverDummy != null) driverDummy.SetActive(false);
            if (chaseCamera != null) chaseCamera.gameObject.SetActive(false);
            if (engineAudio != null)
            {
                engineAudio.loop = true;
                engineAudio.volume = 0f;
            }
            SetWakeRate(0f);
        }

        private void Start()
        {
            // Spawned at run time (no scene reference possible): the one water manager is found once if nobody set it.
            if (water == null) water = FindFirstObjectByType<WaterManager>();
            if (water == null) Debug.LogWarning($"[{nameof(BoatController)}] No WaterManager in the scene: '{name}' cannot float.", this);
        }

        private void OnEnable()
        {
            if (health != null) health.OnDestroyedWreck += HandleWrecked;
        }

        private void OnDisable()
        {
            if (health != null) health.OnDestroyedWreck -= HandleWrecked;
            if (IsControlled) DisableControl();
        }

        private void HandleWrecked()
        {
            // Blown up: the engine stops and the hull fills with water (it sinks; the player side ejects the driver).
            wrecked = true;
            if (engineAudio != null) engineAudio.Stop();
            SetWakeRate(0f);
        }

        /// <summary>The water the boat floats on (set by the spawner).</summary>
        public void SetWater(WaterManager waterManager) => water = waterManager;

        // ------------------------------------------------------------------ IVehicleController

        public Transform GetDriverSeat() => driverSeat;
        public Transform GetEnterPoint() => enterPoint;

        /// <summary>The dry side (dock / shore) nearest <paramref name="from"/>: the player steps aboard from there.</summary>
        public Transform GetEnterPoint(Vector3 from)
        {
            Vector3 best = default;
            float bestSqr = float.MaxValue;
            bool found = false;
            for (int i = 0; i < exitPoints.Length; i++)
            {
                if (exitPoints[i] == null || !TryDrySpot(exitPoints[i], out Vector3 spot)) continue;
                float sqr = (spot - from).sqrMagnitude;
                if (sqr < bestSqr) { bestSqr = sqr; best = spot; found = true; }
            }
            if (!found) return enterPoint;
            // On the dock, facing the boat, like a door enter point.
            enterPoint.position = best;
            enterPoint.rotation = Quaternion.LookRotation(Vector3.ProjectOnPlane(transform.position - best, Vector3.up).normalized, Vector3.up);
            return enterPoint;
        }
        public Transform GetInteractionPoint() => interactionPoint != null ? interactionPoint : transform;
        public Transform GetStealPoint() => null;
        public IReadOnlyList<Collider> GetColliders() => colliders;
        public VehicleDoor GetDriverDoor() => null;
        public Transform GetCabinFloor() => null;
        public TrafficVehicleDriver GetNpcDriver() => null;

        /// <summary>The first exit point with dry ground under it (the dock / shore side), else the first one.</summary>
        public Transform GetExitPoint()
        {
            Transform dry = FindDryExit();
            return dry != null ? dry : exitPoints[0];
        }

        public Transform GetAlternateExitPoint()
        {
            Transform dry = FindDryExit();
            return dry != null ? dry : (exitPoints.Length > 1 ? exitPoints[1] : null);
        }

        public Camera GetActiveCamera() => IsControlled && chaseCamera != null && chaseCamera.isActiveAndEnabled ? chaseCamera.Camera : null;

        public void ReserveForEntry() => SetOccupied(true);
        public void CancelEntryReservation() => SetOccupied(false);
        public IVehicleController CompleteEntry() => this;
        public void SetOccupied(bool occupied) => IsOccupied = occupied;

        public void EnableControl()
        {
            if (!isValid) return;
            IsControlled = true;
            body.isKinematic = false;
            body.WakeUp();
            if (chaseCamera != null)
            {
                chaseCamera.gameObject.SetActive(true);
                chaseCamera.SnapBehind(transform);
            }
            if (engineAudio != null && !wrecked && !engineAudio.isPlaying) engineAudio.Play();
            OnPlayerDrivingChanged?.Invoke(this, true);
        }

        public void DisableControl()
        {
            if (!isValid) return;
            bool was = IsControlled;
            IsControlled = false;
            Throttle = 0f;
            if (chaseCamera != null) chaseCamera.gameObject.SetActive(false);
            if (engineAudio != null) engineAudio.Stop();
            SetWakeRate(0f);
            if (was) OnPlayerDrivingChanged?.Invoke(this, false);
        }

        public void ReleaseControlRolling() => DisableControl();

        public void SetDriverVisualActive(bool active)
        {
            if (driverDummy != null) driverDummy.SetActive(active);
        }

        /// <summary>
        /// Drives on given inputs instead of the player's controls (cutscenes, tests). Values -1..1: throttle (ahead +), steer (right +).
        /// </summary>
        public void SetExternalInput(bool active, float throttle = 0f, float steering = 0f)
        {
            externalInput = active;
            externalThrottle = Mathf.Clamp(throttle, -1f, 1f);
            externalSteer = Mathf.Clamp(steering, -1f, 1f);
        }

        /// <summary>
        /// Drives with nobody at the wheel (a mission's NPC takes the boat away): the engine and the given inputs run, but
        /// without the chase camera or the boat HUD, which belong to a player driver. Off stops it.
        /// </summary>
        public void Autopilot(bool on, float throttle = 0f, float steering = 0f)
        {
            if (!isValid) return;
            IsControlled = on;
            SetExternalInput(on, throttle, steering);
            if (on)
            {
                body.isKinematic = false;
                body.WakeUp();
                if (engineAudio != null && !wrecked && !engineAudio.isPlaying) engineAudio.Play();
            }
            else
            {
                Throttle = 0f;
                if (engineAudio != null) engineAudio.Stop();
                SetWakeRate(0f);
            }
        }

        /// <summary>The chase camera (cutscenes use its fixed views).</summary>
        public HelicopterCamera ChaseCamera => chaseCamera;

        // ------------------------------------------------------------------ physics

        private void Update()
        {
            if (!IsControlled) return;
            float speed01 = Mathf.Clamp01(CurrentSpeed / maxForwardSpeed);
            if (engineAudio != null)
            {
                float load = Mathf.Max(Mathf.Abs(Throttle), speed01);
                engineAudio.volume = Mathf.Lerp(idleVolume, fullVolume, load);
                engineAudio.pitch = Mathf.Lerp(idlePitch, fullPitch, Mathf.Max(speed01, Mathf.Abs(Throttle) * 0.6f));
            }
            SetWakeRate(PropellerInWater ? maxWakeRate * speed01 : 0f);
        }

        private void FixedUpdate()
        {
            if (!isValid || body.isKinematic || water == null) return;
            float dt = Time.fixedDeltaTime;
            float gravity = -Physics.gravity.y;
            float pointWeight = body.mass * gravity / floatPoints.Length;
            int wet = 0;
            float time = Time.time;

            // Buoyancy: each hull point is pushed up by its depth under the (swelling) surface, damped by its vertical speed.
            for (int i = 0; i < floatPoints.Length; i++)
            {
                Vector3 p = transform.TransformPoint(floatPoints[i]);
                if (!water.TryGetSurface(p, out float surface)) continue;
                surface += Swell(p, time) * (wrecked ? 0f : 1f);
                float depth = surface - p.y;
                if (depth <= 0f) continue;
                wet++;
                float sink = wrecked ? 0.35f : 1f;   // a wreck takes on water: not enough lift to stay up
                float lift = Mathf.Min(depth / restDepth, maxBuoyancy) * pointWeight * sink;
                float vy = body.GetPointVelocity(p).y;
                body.AddForceAtPosition(Vector3.up * (lift - vy * heaveDamping * body.mass / floatPoints.Length), p, ForceMode.Force);
            }
            IsFloating = wet * 2 >= floatPoints.Length;

            Vector3 prop = transform.TransformPoint(propeller);
            PropellerInWater = water.TryGetSurface(prop, out float propSurface) && prop.y < propSurface + 0.15f && !wrecked;

            // In the water: drag along the hull (forward light, sideways hard) and a little angular damping.
            Vector3 local = transform.InverseTransformDirection(body.linearVelocity);
            if (wet > 0)
            {
                float k = (float)wet / floatPoints.Length;
                local.x *= Mathf.Exp(-sideDrag * k * dt);
                local.z *= Mathf.Exp(-forwardDrag * k * dt);
                body.linearVelocity = transform.TransformDirection(local);
                body.angularVelocity *= Mathf.Exp(-1.5f * k * dt);
            }

            ReadInput(out float throttleTarget, out float steering);
            // The throttle eases in and out (the buttons are on / off): the boat no longer lurches forward and snaps its
            // nose up the moment the button is touched. Letting go or reversing still answers quickly.
            float throttleRate = Mathf.Abs(throttleTarget) < Mathf.Abs(smoothThrottle) || Mathf.Sign(throttleTarget) != Mathf.Sign(smoothThrottle) ? 3f : 1.6f;
            smoothThrottle = Mathf.MoveTowards(smoothThrottle, throttleTarget, throttleRate * dt);
            float throttle = externalInput ? throttleTarget : smoothThrottle;
            Throttle = throttle;
            // Turning in eases a little more gently than it straightens out (the buttons are on / off).
            steer = Mathf.MoveTowards(steer, steering, dt * (Mathf.Abs(steering) < Mathf.Abs(steer) ? 4f : 2.4f));
            // Run up onto a beach (part of the hull on the sand), the boat could not back off again: the sand held it against
            // the plain reverse thrust, and with the bow up the propeller could come out of the water. Reversing while it is
            // partly in the water pushes off harder, propeller wet or not.
            // Beached: not afloat, but the stern is still at the water's edge (not a boat left far up on land).
            bool sternAtWater = water.TryGetSurface(prop, out float edgeSurface) && prop.y < edgeSurface + 1.3f;
            bool pushOff = !IsFloating && sternAtWater && throttleTarget < 0f && !wrecked;
            if ((!PropellerInWater && !pushOff) || !IsControlled) return;

            // Thrust along the heading (flattened), capped at the top speed each way.
            Vector3 heading = Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized;
            float forwardSpeed = Vector3.Dot(body.linearVelocity, heading);
            float push = pushOff ? beachPushOff : 1f;
            if ((throttle > 0f && forwardSpeed < maxForwardSpeed) || (throttle < 0f && forwardSpeed > -maxReverseSpeed))
                body.AddForce(heading * (throttle * thrust * push), ForceMode.Acceleration);
            // Off the sand: the hull's grip on the beach held it still against any thrust, so it slides back towards the water
            // directly (with a little lift so the keel does not dig in).
            if (pushOff && forwardSpeed > -2.5f)
            {
                Vector3 v = body.linearVelocity - heading * (forwardSpeed + 2.5f);
                v.y = Mathf.Max(v.y, 0.4f);
                body.linearVelocity = v;
            }

            // Steering: a yaw rate (more with speed; reversed when going backwards), with a lean into the turn and the nose up under power.
            float speed01 = Mathf.Clamp01(Mathf.Abs(forwardSpeed) / maxForwardSpeed);
            float direction = forwardSpeed < -0.3f ? -1f : 1f;
            float yawRate = steer * turnRate * Mathf.Lerp(standstillTurnShare, 1f, Mathf.Sqrt(speed01)) * direction;
            Vector3 angular = body.angularVelocity;
            float currentYaw = Vector3.Dot(angular, Vector3.up) * Mathf.Rad2Deg;
            float yawChange = Mathf.Lerp(currentYaw, yawRate, 1f - Mathf.Exp(-4f * dt)) - currentYaw;
            body.angularVelocity = angular + Vector3.up * (yawChange * Mathf.Deg2Rad);

            float targetRoll = -steer * turnLean * speed01;
            float targetPitch = -Mathf.Max(0f, throttle) * throttleNoseUp * Mathf.Clamp01(speed01 * 2f);
            Vector3 euler = transform.eulerAngles;
            float roll = Mathf.DeltaAngle(0f, euler.z), pitch = Mathf.DeltaAngle(0f, euler.x);
            Vector3 torque = transform.forward * ((targetRoll - roll) * 0.08f) + transform.right * ((targetPitch - pitch) * 0.06f);
            body.AddTorque(torque, ForceMode.VelocityChange);
        }

        private void ReadInput(out float throttle, out float steering)
        {
            throttle = 0f;
            steering = 0f;
            if (!IsControlled || wrecked) return;
            if (externalInput)
            {
                throttle = externalThrottle;
                steering = externalSteer;
                return;
            }
            if (GamePlayer.MenuOpen) return;
            throttle = (TouchAwareInput.GetButton(forwardInput) ? 1f : 0f) - (TouchAwareInput.GetButton(reverseInput) ? 1f : 0f);
            steering = (TouchAwareInput.GetButton(rightInput) ? 1f : 0f) - (TouchAwareInput.GetButton(leftInput) ? 1f : 0f);
        }

        private float Swell(Vector3 p, float time)
        {
            if (swellHeight <= 0f) return 0f;
            float w = 2f * Mathf.PI / swellPeriod;
            float k = 2f * Mathf.PI / swellLength;
            return swellHeight * (Mathf.Sin(time * w + p.x * k) * 0.6f + Mathf.Sin(time * w * 0.73f + p.z * k * 1.3f) * 0.4f);
        }

        // An exit point with dry ground (a dock, the shore) under it, above the water line.
        // The first exit side with dry ground (dock / shore) and room for a person: the exit spot is put there, on top of the
        // ground (a dock stands well above the water, higher than the exit points beside the hull).
        private Transform FindDryExit()
        {
            if (!isValid) return null;
            for (int i = 0; i < exitPoints.Length; i++)
            {
                if (exitPoints[i] == null || !TryDrySpot(exitPoints[i], out Vector3 spot)) continue;
                if (exitSpot == null)
                {
                    exitSpot = new GameObject("Exit Spot").transform;
                    exitSpot.SetParent(transform, false);
                }
                Vector3 away = Vector3.ProjectOnPlane(spot - transform.position, Vector3.up);
                exitSpot.SetPositionAndRotation(spot, away.sqrMagnitude > 0.001f ? Quaternion.LookRotation(away.normalized, Vector3.up) : transform.rotation);
                return exitSpot;
            }
            return null;
        }

        // Dry ground beside an exit point (stepping a little further from the hull if the edge is blocked), clear for a person.
        private bool TryDrySpot(Transform point, out Vector3 spot)
        {
            spot = default;
            Vector3 outward = Vector3.ProjectOnPlane(point.position - transform.position, Vector3.up);
            outward = outward.sqrMagnitude > 0.001f ? outward.normalized : point.forward;
            float surface = float.NegativeInfinity;
            if (water != null && water.TryGetSurface(point.position, out float s)) surface = s;
            for (int step = 0; step < 4; step++)
            {
                Vector3 probe = point.position + outward * (step * 0.6f);
                if (!TryGround(probe, out float ground) || ground < surface + dryMargin) continue;
                Vector3 feet = new Vector3(probe.x, ground + 0.02f, probe.z);
                if (IsClear(feet)) { spot = feet; return true; }
            }
            return false;
        }

        private bool TryGround(Vector3 point, out float height)
        {
            int count = Physics.RaycastNonAlloc(point + Vector3.up * dryProbeHeight, Vector3.down, Hits, dryProbeHeight + 3f, groundLayers, QueryTriggerInteraction.Ignore);
            height = float.NegativeInfinity;
            for (int i = 0; i < count; i++)
                if (!Hits[i].collider.transform.IsChildOf(transform) && Hits[i].point.y > height) height = Hits[i].point.y;
            return !float.IsNegativeInfinity(height);
        }

        private bool IsClear(Vector3 feet)
        {
            int count = Physics.OverlapCapsuleNonAlloc(feet + Vector3.up * 0.4f, feet + Vector3.up * 1.4f, 0.32f, Overlaps, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                Transform other = Overlaps[i].transform;
                if (other.IsChildOf(transform)) continue;
                if (other.GetComponentInParent<OpenworldCrime.Player.PlayerVehicleInteraction>() != null) continue;   // the player himself
                return false;
            }
            return true;
        }

        private static readonly Collider[] Overlaps = new Collider[8];
        private static readonly RaycastHit[] Hits = new RaycastHit[6];

        private void SetWakeRate(float rate)
        {
            if (wake == null) return;
            ParticleSystem.EmissionModule emission = wake.emission;
            emission.rateOverTime = rate;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => OnPlayerDrivingChanged = null;

#if UNITY_EDITOR
        public void EditorSetup(Rigidbody rigidbody, VehicleHealth vehicleHealth, Transform seat, Transform passenger, Transform enter,
            Transform[] exits, Transform interaction, GameObject dummy, HelicopterCamera cameraRig, AudioSource audio, ParticleSystem wakeFx,
            Vector3[] hullPoints, Vector3 propellerPoint)
        {
            body = rigidbody;
            health = vehicleHealth;
            driverSeat = seat;
            passengerSeat = passenger;
            enterPoint = enter;
            exitPoints = exits;
            interactionPoint = interaction;
            driverDummy = dummy;
            chaseCamera = cameraRig;
            engineAudio = audio;
            wake = wakeFx;
            floatPoints = hullPoints;
            propeller = propellerPoint;
        }

        private void OnDrawGizmosSelected()
        {
            Gizmos.color = Color.cyan;
            foreach (Vector3 p in floatPoints) Gizmos.DrawWireSphere(transform.TransformPoint(p), 0.15f);
            Gizmos.color = Color.yellow;
            Gizmos.DrawWireSphere(transform.TransformPoint(propeller), 0.15f);
            Gizmos.color = Color.green;
            if (driverSeat != null) Gizmos.DrawWireSphere(driverSeat.position, 0.2f);
            if (passengerSeat != null) Gizmos.DrawWireSphere(passengerSeat.position, 0.2f);
        }
#endif
    }
}
