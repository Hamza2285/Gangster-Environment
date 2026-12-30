using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace OpenworldCrime.Vehicles
{
    /// <summary>
    /// <see cref="IVehicleController"/> for Realistic Car Controller V3 vehicles. Every RCC-specific call
    /// (control on/off, engine, RCC camera, player-vehicle registration) lives here, so the player side
    /// never touches RCC. Lives on the vehicle root next to RCC_CarControllerV3. Not a Singleton.
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(-50)] // Awake before RCC's own, so the handling profile is in place when RCC initialises
    public class RCCVehicleAdapter : MonoBehaviour, IVehicleController, IVehicleEntrySide, IVehiclePassengerSide
    {
        private const float KmhToMs = 1f / 3.6f;

        [Header("RCC")]
        [SerializeField] private RCC_CarControllerV3 carController;
        [Tooltip("Scene RCC camera. Keep its GameObject inactive in the scene; it is activated and targeted at this vehicle only while driven. " +
                 "Leave empty on vehicle prefabs spawned at runtime; the spawning system assigns it (SetVehicleCamera).")]
        [SerializeField] private RCC_Camera rccCamera;
        [Tooltip("Start the engine when the driver takes control.")]
        [SerializeField] private bool startEngineOnEnter = true;
        [Tooltip("Keep the engine off while nobody drives (at start and after the driver leaves).")]
        [SerializeField] private bool engineOffWhenParked = true;
        [Tooltip("Shared driving feel (steering, grip, assists, suspension) applied when the car is created. Empty = the RCC values on this prefab.")]
        [SerializeField] private VehicleHandlingProfile handlingProfile;
        [Tooltip("Engine character of this model (RCC clips, pitch and volume range), applied when the car is created. Empty = the RCC values on this prefab.")]
        [SerializeField] private VehicleEngineSound engineSound;
        [SerializeField] private AudioClip hornClip;

        [Header("Exhaust Flames")]
        [Tooltip("Backfire flames and their pop sound (RCC exhaust flame) only on cars whose RCC top speed (km/h) is at least this. " +
                 "Slower cars never backfire. 0 = every car keeps its prefab setting.")]
        [SerializeField, Min(0f)] private float exhaustFlameMinTopSpeed = 260f;

        [Header("Seat & Door Points")]
        [Tooltip("Character root anchor while seated (root of the seated pose, not the hips).")]
        [SerializeField] private Transform driverSeat;
        [Tooltip("Character root when the enter animation starts (beside the driver door, facing the car).")]
        [SerializeField] private Transform enterPoint;
        [Tooltip("Character root when the exit animation ends (driver side, facing away from the car).")]
        [SerializeField] private Transform exitPoint;
        [Tooltip("Optional second enter point on the other side (bikes: get on from whichever side the player stands). Empty = one side only.")]
        [SerializeField] private Transform alternateEnterPoint;
        [Tooltip("Optional fallback exit (other side). Used without animation when the main exit is blocked.")]
        [SerializeField] private Transform alternateExitPoint;
        [Tooltip("Used to rank nearby vehicles. The interaction trigger itself can be any trigger collider under the vehicle.")]
        [SerializeField] private Transform interactionPoint;
        [Tooltip("Driver door, opened before the enter/exit animation and closed after it. Optional.")]
        [SerializeField] private VehicleDoor driverDoor;
        [Tooltip("Cabin floor at the driver door sill (up = floor normal, right = into the cabin). Keeps the driver's feet inside the car. Optional.")]
        [SerializeField] private Transform cabinFloor;

        [Header("Passenger Side")]
        [Tooltip("Cars: the player may also get in from the passenger side (whichever door is nearer); he opens the passenger door " +
                 "and slides over to the wheel. Ignored for quick-mount vehicles (bikes, helicopter).")]
        [SerializeField] private bool passengerSideEntry = true;
        [Tooltip("Optional. Empty = mirrored from the Enter Point across the car's centre line at runtime.")]
        [SerializeField] private Transform passengerEnterPoint;
        [Tooltip("Optional. Empty = the door mesh mirroring the driver door is hinged at runtime (none found = no door animation).")]
        [SerializeField] private VehicleDoor passengerDoor;

        [Header("Driver Visual")]
        [Tooltip("Static seated character (CarPlayer) shown while driving. Inactive by default.")]
        [SerializeField] private GameObject driverDummy;
        [Tooltip("Optional NPC driver sitting at the wheel (vehicles taken over from traffic). Pulled out when the player gets in.")]
        [SerializeField] private TrafficVehicleDriver npcDriver;

        [Header("Damage")]
        [Tooltip("Health of this car. Blown up it is put to sleep as a wreck and removed once off camera.")]
        [SerializeField] private VehicleHealth health;
        [Tooltip("Seconds the wreck stays physical after the blast before it is put to sleep.")]
        [SerializeField, Min(0f)] private float wreckSettleTime = 3f;

        [Header("Mounting")]
        [Tooltip("Mounted without a door (bikes): the player swings onto the seat and steps off instead of the car door clips.")]
        [SerializeField] private bool quickMount;

        [Header("Rules")]
        [Tooltip("Max speed (m/s) at which the vehicle can be entered.")]
        [SerializeField, Min(0f)] private float maxEnterSpeed = 1f;
        [Tooltip("Max speed (m/s) at which the driver can get out.")]
        [SerializeField, Min(0f)] private float maxExitSpeed = 1f;

        [Header("Physics Safety")]
        [Tooltip("Fastest (m/s) the physics may push this car out of something it overlaps. Unity's default (10) launches a car " +
                 "that appears slightly inside the road (a traffic car swapped for its drivable twin while its nose dips under " +
                 "braking) into the air and onto its roof; a low value lifts it out gently. Ordinary crashes are not affected.")]
        [SerializeField, Min(0.1f)] private float maxDepenetrationSpeed = 1.5f;
        [Tooltip("Seconds after being swapped in for a traffic car during which the car may not be launched or spun: a pooled car " +
                 "teleported onto the road has its wheels go from hanging free to compressed in one physics step, and the " +
                 "suspension's damper answers that with a kick strong enough to flip it.")]
        [SerializeField, Min(0f)] private float spawnSettleSeconds = 0.6f;

        [Header("Rolling On (driver bailed out)")]
        [Tooltip("A vehicle the driver bailed out of rolls on (no throttle, brake or handbrake) until it is slower than this (m/s), then parks.")]
        [SerializeField, Min(0.05f)] private float rollParkSpeed = 0.5f;
        [Tooltip("Light brake (0-1) while rolling on, standing in for engine drag so the vehicle stops in a sensible distance. 0 = free rolling.")]
        [SerializeField, Range(0f, 0.5f)] private float rollBrakeInput = 0.1f;
        [Tooltip("Safety limit (s) for rolling on; the vehicle parks after it in any case.")]
        [SerializeField, Min(1f)] private float rollMaxDuration = 30f;

        private Collider[] vehicleColliders = new Collider[0];
        private RCC_WheelCollider[] wheelColliders = new RCC_WheelCollider[0];
        private AudioSource[] audioSources = new AudioSource[0];
        private AudioSource hornSource;
        private Rigidbody body;
        private bool bodyWasKinematic;
        private bool isValid;
        private Coroutine rollRoutine;

        public bool IsOccupied { get; private set; }
        public bool IsControlled { get; private set; }
        public float CurrentSpeed => carController != null ? Mathf.Abs(carController.speed) * KmhToMs : 0f;
        public bool CanEnter => isValid && isActiveAndEnabled && !IsOccupied && !IsWrecked && CurrentSpeed <= maxEnterSpeed;
        /// <summary>Blown up: it cannot be entered or driven any more.</summary>
        public bool IsWrecked => health != null && health.IsDestroyed;
        public bool CanExit => IsOccupied && CurrentSpeed <= maxExitSpeed;
        public bool IsReadyForEntry => CurrentSpeed <= maxEnterSpeed;
        public bool UsesQuickMount => quickMount;
        /// <summary>True when all references the enter/exit sequence needs are set (also valid on the prefab asset).</summary>
        public bool HasEntrySetup => carController != null && driverSeat != null && enterPoint != null && exitPoint != null;
        /// <summary>True while parked with RCC simulation, wheels, audio and rigidbody switched off.</summary>
        public bool IsDormant { get; private set; }
        /// <summary>True while the vehicle rolls on without a driver after a bail-out (it parks once it has stopped).</summary>
        public bool IsRolling => rollRoutine != null;
        public VehicleEntryPrompt EntryPrompt => npcDriver != null && npcDriver.HasLivingDriver ? VehicleEntryPrompt.Steal : VehicleEntryPrompt.Enter;

        private bool missingCameraReported;
        private bool passengerSideBuilt;

        private void Awake()
        {
            // RCC's default: every RCC car that gets enabled (a parked car waking up, a pre-warmed car) claims the RCC camera and
            // the player slot, even while the player drives another car. Here only EnableControl registers the player's car.
            RCC_SceneManager.Instance.registerFirstVehicleAsPlayer = false;

            isValid = HasEntrySetup;
            if (!isValid)
            {
                Debug.LogError($"[{nameof(RCCVehicleAdapter)}] Missing references on '{name}' (RCC_CarControllerV3, DriverSeat, EnterPoint, ExitPoint). Vehicle cannot be entered.", this);
                return;
            }

            vehicleColliders = GetComponentsInChildren<Collider>(true);
            body = GetComponent<Rigidbody>();
            if (body != null) body.maxDepenetrationVelocity = maxDepenetrationSpeed;
            AddContactHelpers();
            if (handlingProfile != null) handlingProfile.ApplyTo(carController, body);
            // Before RCC's Awake, which creates the engine AudioSources from these clips.
            if (engineSound != null) engineSound.ApplyTo(carController);
            ApplyExhaustFlameRule();
            if (driverDummy != null) driverDummy.SetActive(false);
            if (rccCamera != null) rccCamera.gameObject.SetActive(false);
            // Parked until a driver takes control (RCC reads player input while canControl is set).
            carController.SetCanControl(false);
        }

        // After RCC's own Awake (which starts the engine when 'runEngineAtAwake' is set).
        private void Start()
        {
            if (!isValid) return;
            // Already taken over on the frame it was spawned (a mission seats the player straight away): parking it here
            // would switch his input and engine off under him.
            if (IsControlled || IsOccupied) return;
            carController.SetCanControl(false);
            if (engineOffWhenParked) carController.KillEngine();
        }

        private float settleUntil = -1f;
        private Vector3 settleVelocity;

        /// <summary>
        /// Holds the car to roughly the velocity it was given for Spawn Settle Seconds (no upward launch, no sudden spin), while
        /// its suspension settles after a teleport (traffic takeover).
        /// </summary>
        public void SettleAfterSpawn()
        {
            if (body == null) return;
            LiftOutOfGround();
            if (spawnSettleSeconds <= 0f) return;
            settleVelocity = body.linearVelocity;
            settleUntil = Time.time + spawnSettleSeconds;
        }

        private readonly Collider[] groundOverlaps = new Collider[32];

        // The city has two sets of road colliders (the visible roads and the smoother traffic roads) a few centimetres apart: a car
        // swapped in where its traffic twin drove can start partly inside the visible road, and the physics would twist it out
        // (onto its side). Lifted straight up out of any static geometry it overlaps before the first physics step.
        private void LiftOutOfGround()
        {
            Physics.SyncTransforms();
            float lift = 0f;
            for (int i = 0; i < vehicleColliders.Length; i++)
            {
                Collider own = vehicleColliders[i];
                if (own == null || !own.enabled || own.isTrigger || own is WheelCollider || !own.gameObject.activeInHierarchy) continue;
                Bounds bounds = own.bounds;
                int count = Physics.OverlapBoxNonAlloc(bounds.center, bounds.extents, groundOverlaps, Quaternion.identity, ~0, QueryTriggerInteraction.Ignore);
                for (int j = 0; j < count; j++)
                {
                    Collider other = groundOverlaps[j];
                    if (other == null || other.attachedRigidbody != null || other.transform.IsChildOf(transform)) continue;
                    if (!Physics.ComputePenetration(own, own.transform.position, own.transform.rotation,
                            other, other.transform.position, other.transform.rotation, out Vector3 direction, out float distance)) continue;
                    // Only what is underneath (road, kerb): straight up by the depth along the push direction.
                    if (direction.y < 0.5f) continue;
                    lift = Mathf.Max(lift, distance / direction.y);
                }
            }
            if (lift <= 0.001f) return;
            lift = Mathf.Min(lift + 0.03f, 1f);
            Vector3 up = Vector3.up * lift;
            transform.position += up;
            body.position += up;
            Physics.SyncTransforms();
        }

        private void FixedUpdate()
        {
            if (settleUntil < 0f) return;
            if (Time.time >= settleUntil || body == null || body.isKinematic)
            {
                settleUntil = -1f;
                return;
            }
            Vector3 velocity = body.linearVelocity;
            velocity.y = Mathf.Clamp(velocity.y, -3f, 0.8f);
            Vector3 flat = new Vector3(velocity.x - settleVelocity.x, 0f, velocity.z - settleVelocity.z);
            flat = Vector3.ClampMagnitude(flat, 1.5f);
            velocity.x = settleVelocity.x + flat.x;
            velocity.z = settleVelocity.z + flat.z;
            body.linearVelocity = velocity;
            body.angularVelocity = Vector3.ClampMagnitude(body.angularVelocity, 0.6f);
        }

        private void Update()
        {
            if (!IsControlled || IsWrecked || GamePlayer.MenuOpen || hornClip == null || !GameInput.HornDown) return;

            if (hornSource == null)
            {
                hornSource = RCC_Core.NewAudioSource(RCC_Settings.Instance.audioMixer, gameObject,
                    carController.engineSoundPosition, "Horn AudioSource", 5f, 50f, 0.7f, hornClip, false, false, false);
                hornSource.rolloffMode = AudioRolloffMode.Linear;
                hornSource.dopplerLevel = 0f;
            }
            if (!hornSource.isPlaying) hornSource.Play();
        }

        private void OnEnable()
        {
            if (health == null) return;
            health.OnDestroyedWreck += HandleWrecked;
            health.OnWreckCleanup += HandleWreckCleanup;
        }

        // The player's side reacts first if he is inside (VehicleHealth.OnAnyDestroyed); the car only stops being a car here.
        private void HandleWrecked()
        {
            if (!isValid) return;
            StopRolling();
            if (!IsControlled) carController.KillEngine();
            if (npcDriver != null) npcDriver.SetSeated(false);
            StartCoroutine(SleepWreckRoutine());
        }

        private IEnumerator SleepWreckRoutine()
        {
            yield return new WaitForSeconds(wreckSettleTime);
            if (!IsOccupied && IsWrecked) SetDormant(true);
        }

        // Two-step like the takeover manager's retirement: iTS' player sensors must lose the collider before it is destroyed.
        private void HandleWreckCleanup()
        {
            if (IsOccupied) return;
            transform.position += Vector3.down * 2000f;
            Destroy(gameObject, 1.2f);
        }

        public Transform GetDriverSeat() => driverSeat;
        public Transform GetEnterPoint() => enterPoint;

        public Transform GetEnterPoint(Vector3 from)
        {
            if (alternateEnterPoint == null || enterPoint == null) return enterPoint;
            return (alternateEnterPoint.position - from).sqrMagnitude < (enterPoint.position - from).sqrMagnitude ? alternateEnterPoint : enterPoint;
        }
        public Transform GetExitPoint() => exitPoint;
        public Transform GetAlternateExitPoint() => alternateExitPoint;

        public Transform GetPassengerEnterPoint()
        {
            if (!passengerSideEntry || quickMount || !isValid) return null;
            if (!passengerSideBuilt)
            {
                passengerSideBuilt = true;
                if (passengerEnterPoint == null) passengerEnterPoint = VehiclePassengerSide.CreateMirroredPoint(transform, enterPoint, "PassengerEnterPoint");
                if (passengerDoor == null) passengerDoor = VehiclePassengerSide.CreateMirroredDoor(transform, driverDoor);
            }
            return passengerEnterPoint;
        }

        public VehicleDoor GetPassengerDoor() =>
            GetPassengerEnterPoint() != null && passengerDoor != null && passengerDoor.IsAvailable ? passengerDoor : null;
        public Transform GetInteractionPoint() => interactionPoint != null ? interactionPoint : transform;
        public IReadOnlyList<Collider> GetColliders() => vehicleColliders;
        public VehicleDoor GetDriverDoor() => driverDoor;
        public Transform GetCabinFloor() => cabinFloor;

        public TrafficVehicleDriver GetNpcDriver() => npcDriver;
        public Transform GetStealPoint() => npcDriver != null && npcDriver.HasLivingDriver ? npcDriver.CarjackStandPoint : null;

        public void ReserveForEntry() => SetOccupied(true);
        public void CancelEntryReservation() => SetOccupied(false);

        /// <summary>This vehicle is drivable as it is.</summary>
        public IVehicleController CompleteEntry() => this;

        /// <summary>
        /// Puts a parked, unoccupied vehicle to sleep (RCC controller, RCC wheels and its audio off, rigidbody kinematic) or
        /// wakes it up. Used for abandoned vehicles far from the player; a dormant vehicle costs almost nothing per frame.
        /// </summary>
        public void SetDormant(bool dormant)
        {
            // A car still rolling on after a bail-out is never frozen mid-roll, and a wreck never wakes up.
            if (!isValid || dormant == IsDormant || (dormant && (IsOccupied || IsRolling)) || (!dormant && IsWrecked)) return;
            IsDormant = dormant;

            if (dormant)
            {
                // Collected when first needed: RCC creates its wheel components' and audio children in Awake/Start.
                wheelColliders = GetComponentsInChildren<RCC_WheelCollider>(true);
                audioSources = GetComponentsInChildren<AudioSource>(true);
                for (int i = 0; i < audioSources.Length; i++)
                {
                    if (audioSources[i] != null) audioSources[i].enabled = false;
                }
            }

            carController.enabled = !dormant;
            for (int i = 0; i < wheelColliders.Length; i++)
            {
                if (wheelColliders[i] != null) wheelColliders[i].enabled = !dormant;
            }
            if (!dormant)
            {
                for (int i = 0; i < audioSources.Length; i++)
                {
                    if (audioSources[i] != null) audioSources[i].enabled = true;
                }
            }

            if (body == null) return;
            if (dormant)
            {
                bodyWasKinematic = body.isKinematic;
                body.linearVelocity = Vector3.zero;
                body.angularVelocity = Vector3.zero;
                body.isKinematic = true;
            }
            else
            {
                body.isKinematic = bodyWasKinematic;
                body.WakeUp();
            }
        }

        /// <summary>Driving feel applied to this car when it was created (null = prefab values).</summary>
        public VehicleHandlingProfile HandlingProfile => handlingProfile;
        /// <summary>Engine sound applied to this car when it was created (null = prefab values).</summary>
        public VehicleEngineSound EngineSound => engineSound;

#if UNITY_EDITOR
        /// <summary>Editor only: lets the builder assign the handling profile.</summary>
        public void EditorSetHandlingProfile(VehicleHandlingProfile profile) => handlingProfile = profile;
        /// <summary>Editor only: lets the builder / Car Polish tool assign the engine sound.</summary>
        public void EditorSetEngineSound(VehicleEngineSound sound) => engineSound = sound;
#endif

        // RCC pops the exhaust (flame particles, flame light, ExhaustFire clip) whenever useExhaustFlame is set and the revs drop
        // through 5000-5500 off throttle; with NOS off on every car nothing else lights it. Only the very fast cars keep it. The
        // flame lights of the others are switched off so they never take an additional-light slot.
        private void ApplyExhaustFlameRule()
        {
            if (exhaustFlameMinTopSpeed <= 0f) return;
            bool flames = carController.maxspeed >= exhaustFlameMinTopSpeed;
            carController.useExhaustFlame = flames;
            if (flames) return;
            RCC_Exhaust[] exhausts = GetComponentsInChildren<RCC_Exhaust>(true);
            for (int i = 0; i < exhausts.Length; i++)
            {
                if (exhausts[i].flame == null) continue;
                Light flameLight = exhausts[i].flame.GetComponentInChildren<Light>(true);
                if (flameLight != null) flameLight.enabled = false;
            }
        }

        /// <summary>Assigns the scene RCC camera to a vehicle spawned at runtime (prefabs cannot reference scene objects).</summary>
        public void SetVehicleCamera(RCC_Camera vehicleCamera)
        {
            rccCamera = vehicleCamera;
        }

        public Camera GetActiveCamera()
        {
            if (!IsControlled || rccCamera == null || rccCamera.thisCam == null) return null;
            return rccCamera.thisCam.isActiveAndEnabled ? rccCamera.thisCam : null;
        }

        public void SetOccupied(bool occupied)
        {
            if (occupied) SetDormant(false);
            IsOccupied = occupied;
        }

        public void EnableControl()
        {
            if (!isValid) return;
            StopRolling();
            IsControlled = true;

            // A disabled RCC_CarControllerV3 reads no input and drives no wheels, so the car could never be driven.
            if (!carController.enabled)
            {
                Debug.LogWarning($"[{nameof(RCCVehicleAdapter)}] RCC_CarControllerV3 on '{name}' was disabled; enabling it so the vehicle can be driven.", this);
                carController.enabled = true;
            }

            // A vehicle placed or spawned without a camera reference (prefabs cannot point at scene objects) uses the scene's
            // RCC camera, which starts switched off; without this the screen goes black once seated.
            if (rccCamera == null) rccCamera = FindFirstObjectByType<RCC_Camera>(FindObjectsInactive.Include);

            // Enabling the RCC camera raises RCC_Camera.OnBCGCameraSpawned, so RCC_SceneManager picks it up
            // as its active camera and RegisterPlayerVehicle targets it at this car.
            if (rccCamera != null)
            {
                rccCamera.gameObject.SetActive(true);
                rccCamera.ToggleCamera(true);
            }
            else if (!missingCameraReported)
            {
                missingCameraReported = true;
                Debug.LogWarning($"[{nameof(RCCVehicleAdapter)}] No RCC_Camera assigned on '{name}'; the player camera will stay off while driving.", this);
            }

            RCC.RegisterPlayerVehicle(carController, true, startEngineOnEnter || carController.engineRunning);
            FrameForVehicle();

            if (rccCamera != null && RCC_SceneManager.Instance.activePlayerCamera != rccCamera)
            {
                rccCamera.SetTarget(carController.gameObject);
            }
            SnapCameraBehindCar();
        }

        // RCC_Camera eases its yaw from wherever it was left on the previous car, so a fresh entry swung the chase view out to
        // the side before settling. Its rotation state is private (RCC source is not edited), so it is reset by reflection.
        private static readonly System.Reflection.FieldInfo CameraCurrentRotation =
            typeof(RCC_Camera).GetField("currentRotation", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
        private static readonly System.Reflection.FieldInfo CameraWantedRotation =
            typeof(RCC_Camera).GetField("wantedRotation", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);

        // RCC's auto focus sizes the chase view from the vehicle's size, which on a bike (small) put the camera 3 m back and
        // 1.3 m up: the rider's back filled the screen and hid the road. A bike gets its own distance and height (the rider
        // whole, the road ahead over his shoulders); a car gets RCC's sizing back.
        private const float BikeCameraDistance = 4.6f;
        private const float BikeCameraHeight = 1.7f;
        private static bool cameraDefaultsRead;
        private static float carFocusDistance, carFocusHeight;

        private void FrameForVehicle()
        {
            if (rccCamera == null) return;
            if (!cameraDefaultsRead)
            {
                cameraDefaultsRead = true;
                carFocusDistance = rccCamera.TPSFocusDistance;
                carFocusHeight = rccCamera.TPSFocusHeight;
            }
            bool bike = GetComponent<BikeMountAnimations>() != null;
            if (!bike)
            {
                rccCamera.TPSFocusDistance = carFocusDistance;
                rccCamera.TPSFocusHeight = carFocusHeight;
                return;
            }
            float size = Mathf.Max(0.3f, RCC_GetBounds.MaxBoundsExtent(carController.transform));
            rccCamera.TPSFocusDistance = BikeCameraDistance / size;   // the auto focus eases to these
            rccCamera.TPSFocusHeight = BikeCameraHeight / size;
            rccCamera.TPSDistance = BikeCameraDistance;                // and starts there (no zoom in from the last car)
            rccCamera.TPSHeight = BikeCameraHeight;
        }

        private void SnapCameraBehindCar()
        {
            if (rccCamera == null) return;
            Quaternion heading = carController.transform.rotation;
            if (CameraCurrentRotation != null) CameraCurrentRotation.SetValue(rccCamera, heading);
            if (CameraWantedRotation != null) CameraWantedRotation.SetValue(rccCamera, heading);
            rccCamera.orbitX = 0f;
            rccCamera.orbitY = 0f;
        }

        public void DisableControl()
        {
            if (!isValid) return;
            IsControlled = false;

            // With canControl off RCC zeroes throttle/steer and holds the handbrake, so the car stops and stays parked.
            if (RCC_SceneManager.Instance.activePlayerVehicle == carController) RCC.DeRegisterPlayerVehicle();
            else carController.SetCanControl(false);

            if (engineOffWhenParked) carController.KillEngine();

            if (rccCamera != null)
            {
                rccCamera.RemoveTarget();
                rccCamera.ToggleCamera(false);
                rccCamera.gameObject.SetActive(false);
            }
        }

        public void ReleaseControlRolling()
        {
            if (!isValid) return;
            DisableControl();
            StopRolling();
            // RCC holds the handbrake while nobody controls the car. Marked as externally controlled with no throttle, steering or
            // handbrake it coasts instead (RCC's own recorder uses the same switch), slowed only by a light brake standing in for
            // engine drag; the handbrake comes back once it has stopped.
            carController.externalController = true;
            carController.throttleInput = 0f;
            carController.brakeInput = rollBrakeInput;
            carController.steerInput = 0f;
            carController.handbrakeInput = 0f;
            carController.boostInput = 0f;
            rollRoutine = StartCoroutine(RollOnRoutine());
        }

        // Low-frequency check (not per frame) while the car rolls to a stop.
        private IEnumerator RollOnRoutine()
        {
            const float interval = 0.25f;
            var wait = new WaitForSeconds(interval);
            float timer = 0f;
            while (timer < rollMaxDuration && CurrentSpeed > rollParkSpeed)
            {
                yield return wait;
                timer += interval;
            }
            rollRoutine = null;
            carController.externalController = false;
        }

        private void StopRolling()
        {
            if (rollRoutine == null) return;
            StopCoroutine(rollRoutine);
            rollRoutine = null;
            if (carController != null) carController.externalController = false;
        }

        private void OnDisable()
        {
            StopRolling();
            if (health == null) return;
            health.OnDestroyedWreck -= HandleWrecked;
            health.OnWreckCleanup -= HandleWreckCleanup;
        }

        // Every drivable vehicle gets these on its prefab (Setup Contact FX tool); prefabs that are not ours (e.g. the ambulance)
        // get the same behaviour here: no sparks on people, and parked it is carved out of the officers' NavMesh.
        private void AddContactHelpers()
        {
            if (GetComponent<VehicleHumanContactFx>() == null) gameObject.AddComponent<VehicleHumanContactFx>();
            if (GetComponent<VehicleParkedBumpFilter>() == null) gameObject.AddComponent<VehicleParkedBumpFilter>(); // no crash when someone runs into it parked
            if (GetComponent<VehicleCrashLaunchGuard>() == null) gameObject.AddComponent<VehicleCrashLaunchGuard>(); // a hit on another car does not throw it into the air
            if (GetComponent<VehicleEngineAudioSmoother>() == null) gameObject.AddComponent<VehicleEngineAudioSmoother>(); // no engine-sound flutter at speed
            if (GetComponent<VehicleShiftAssist>() == null) gameObject.AddComponent<VehicleShiftAssist>(); // upshift before the rev limiter
            if (GetComponent<VehicleDriftAssist>() == null && GetComponent<BikeHandlingAssist>() == null) gameObject.AddComponent<VehicleDriftAssist>(); // calmer steering at speed, slides (cars only)
            if (GetComponent<UnityEngine.AI.NavMeshObstacle>() == null)
                VehicleNavMeshObstacle.Configure(gameObject.AddComponent<UnityEngine.AI.NavMeshObstacle>(), gameObject);
        }

        public void SetDriverVisualActive(bool active)
        {
            if (driverDummy != null) driverDummy.SetActive(active);
        }

        private void OnDrawGizmosSelected()
        {
            DrawPoint(driverSeat, Color.green);
            DrawPoint(enterPoint, Color.cyan);
            DrawPoint(exitPoint, Color.yellow);
            DrawPoint(alternateExitPoint, new Color(1f, 0.5f, 0f));
            DrawPoint(cabinFloor, Color.magenta);
        }

        private static void DrawPoint(Transform point, Color color)
        {
            if (point == null) return;
            Gizmos.color = color;
            Gizmos.DrawWireSphere(point.position, 0.15f);
            Gizmos.DrawLine(point.position, point.position + point.forward * 0.6f);
        }
    }
}
