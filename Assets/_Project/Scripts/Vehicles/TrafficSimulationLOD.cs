using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace OpenworldCrime.Vehicles
{
    /// <summary>
    /// Simulation level of detail for the iTS traffic cars (one per scene, under ///Manager///, not a Singleton).
    /// - NEAR (within Near Physics Distance of the camera, or anything the player is dealing with): untouched iTS car - full
    ///   Rigidbody + WheelCollider physics and the AI every physics step.
    /// - FAR (farther away, or behind the camera beyond Behind Physics Distance): the Rigidbody is kinematic and the four
    ///   WheelColliders, the iTS wheel / anti-roll scripts, TSSimpleCar and VehicleCharacterImpact are switched off. The car is
    ///   moved by this manager along the iTS lane the AI is steering to (pure pursuit on the AI's steer waypoint), at a speed
    ///   integrated from the AI's own throttle / brake output, at the car's resting height above the lane. The AI keeps making
    ///   every traffic decision (lights, queues, junction reservations, lane changes); it only runs every Far AI Tick Interval
    ///   physics steps. Visible far cars still spin their wheels and show brake lights (cheap transform writes, no physics).
    ///   Far cars are also muted and lose their enter-vehicle trigger zone (Far Disabled Trigger Layers) until they come near.
    /// - Switching back to NEAR hands the current speed to the Rigidbody and re-enables the wheels, so a car never stops or
    ///   jumps on the switch; hysteresis keeps cars from flipping at the boundary.
    /// iTS has a far/close range callback (TSTrafficAI.OnFarRange / OnCloserRange) but its physics switch in TSSimpleCar is
    /// commented out as experimental, and the callbacks are raised from the spawner's worker threads when multithreading is
    /// on, where Unity physics may not be touched. So the decision is made here, on the main thread, in batches.
    /// No iTS source file is changed. Distances come from the graphics profiles (<see cref="SetDistances"/>).
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(-50)] // before TSTrafficAI (0): the AI tick switch is decided before the AI's FixedUpdate runs
    public class TrafficSimulationLOD : MonoBehaviour
    {
        [Header("References")]
        [Tooltip("Distances are measured from this camera. Empty = Camera.main.")]
        [SerializeField] private Camera targetCamera;

        [Header("Distances (set by the graphics profiles)")]
        [Tooltip("Cars closer than this (m) to the camera run full physics.")]
        [SerializeField, Min(10f)] private float nearPhysicsDistance = 80f;
        [Tooltip("Cars behind the camera only run full physics within this distance (m).")]
        [SerializeField, Min(10f)] private float behindPhysicsDistance = 45f;
        [Tooltip("A far car must come this much (m) closer than the physics distance before it switches back (no flip-flop).")]
        [SerializeField, Min(1f)] private float hysteresis = 10f;

        [Header("Budget")]
        [Tooltip("Cars whose LOD is re-evaluated per frame.")]
        [SerializeField, Min(1)] private int carsCheckedPerFrame = 24;
        [Tooltip("Far cars run their AI only every N physics steps (1 = every step).")]
        [SerializeField, Range(1, 6)] private int farAiTickInterval = 3;
        [Tooltip("Far cars that are not rendered (beyond the traffic view radius, or seen by no camera) are moved every N physics steps (one bigger step).")]
        [SerializeField, Range(1, 6)] private int hiddenMoveInterval = 3;

        [Header("Far Car Motion")]
        [Tooltip("Acceleration (m/s²) at full AI throttle.")]
        [SerializeField, Min(0.1f)] private float acceleration = 3.5f;
        [Tooltip("Deceleration (m/s²) at full AI brake.")]
        [SerializeField, Min(0.1f)] private float brakeDeceleration = 9f;
        [Tooltip("Deceleration (m/s²) with neither throttle nor brake (rolling resistance).")]
        [SerializeField, Min(0f)] private float coastDeceleration = 0.6f;
        [Tooltip("Fastest turn (degrees per second) of a far car.")]
        [SerializeField, Min(1f)] private float maxTurnRate = 90f;
        [Tooltip("Turn rate per m/s of speed (a slow car turns slowly, like a real one).")]
        [SerializeField, Min(0.1f)] private float turnRatePerSpeed = 14f;
        [Tooltip("How fast (per second) a far car settles to the lane height and slope.")]
        [SerializeField, Min(0.1f)] private float heightFollow = 6f;
        [Tooltip("Far cars sit on the road surface found on these layers (lane points can be under the road on slopes and " +
                 "bridges; a car left in the road falls through it when its physics come back on).")]
        [SerializeField] private LayerMask farGroundLayers = 1;

        [Header("Far Car Extras")]
        [Tooltip("Trigger colliders on these layers are switched off while a car is far (the player's enter-vehicle zone: " +
                 "nobody can reach it there, and a moving trigger keeps making trigger pairs with the city).")]
        [SerializeField] private LayerMask farDisabledTriggerLayers;
        [Tooltip("Mute the car's sounds while it is far (engine loops are inaudible there but still mixed and updated).")]
        [SerializeField] private bool muteFarCars = true;

        public enum Tier { Near, Far }

        /// <summary>Cars currently simulated with full physics / kinematically (for the perf capture and debugging).</summary>
        public int NearCount { get; private set; }
        public int FarCount { get; private set; }

        private sealed class Car
        {
            public TSTrafficAI Ai;
            public TSSimpleCar Simple;
            public TrafficVehicleAdapter Adapter;
            public TrafficBikeAdapter Bike;
            public Behaviour[] FarOffBehaviours;
            public VehicleCharacterImpact Impact;
            public Rigidbody Body;
            public Transform Transform;
            public WheelCollider[] Wheels;
            public TSSimpleCar_Wheel[] WheelScripts;
            public Transform[] WheelVisuals;
            public float[] WheelRadius;
            public bool[] WheelIsFront;
            public Renderer WheelRenderer;
            public TSAntiRollBar[] AntiRoll;
            public Collider[] FarOffTriggers;
            public AudioSource[] Sounds;
            public bool[] SoundWasPlaying;
            public CollisionDetectionMode Detection;
            public float RestHeight;
            public float MaxSpeed;
            public Tier Tier;
            public bool Started;
            public int Index;

            public float Speed;
            public float Throttle;
            public float Brake;
            public float AppliedBrake;
            public float Steering;
            public float WheelAngle;
            public float Slope;
            public float GroundFix;      // road surface height minus lane height, where the road was last looked up
            public Vector3 GroundAt;
            public float NextGround;
            public Func<Vector3> FarSpeed;
            public Func<Vector3> SavedSpeed;
            public TSTrafficAI.OnUpdateAIDelegate AiHandler;
        }

        private readonly List<Car> cars = new List<Car>();
        private readonly Dictionary<TSTrafficAI, Car> byAi = new Dictionary<TSTrafficAI, Car>();
        private int cursor;
        private int fixedStep;
        private Coroutine aiTickRoutine;
        private static readonly WaitForFixedUpdate AfterFixedStep = new WaitForFixedUpdate();

        /// <summary>Physics distances from the graphics profile.</summary>
        public void SetDistances(float nearDistance, float behindDistance)
        {
            nearPhysicsDistance = Mathf.Max(10f, nearDistance);
            behindPhysicsDistance = Mathf.Clamp(behindDistance, 10f, nearPhysicsDistance);
        }

        internal float SpeedForPursuit(TrafficVehicleAdapter adapter)
        {
            if (adapter.Body.isKinematic && adapter.TryGetComponent(out TSTrafficAI ai)
                && byAi.TryGetValue(ai, out Car car) && car.Tier == Tier.Far) return car.Speed;
            return adapter.CurrentSpeed;
        }

        internal bool WakeForPursuit(TrafficVehicleAdapter adapter)
        {
            if (!adapter.Body.isKinematic) return true;
            if (!adapter.TryGetComponent(out TSTrafficAI ai) || !byAi.TryGetValue(ai, out Car car)
                || car.Tier != Tier.Far || !car.Started) return false;
            SetNear(car);
            return true;
        }

        private void OnEnable()
        {
            TrafficVehicleAdapter.OnCarEnabled += HandleCarEnabled;
            TrafficVehicleAdapter.OnCarDisabled += HandleCarDisabled;
            IReadOnlyList<TrafficVehicleAdapter> active = TrafficVehicleAdapter.ActiveCars;
            for (int i = 0; i < active.Count; i++) HandleCarEnabled(active[i]);
            TrafficBikeAdapter.OnBikeEnabled += HandleBikeEnabled;
            TrafficBikeAdapter.OnBikeDisabled += HandleBikeDisabled;
            IReadOnlyList<TrafficBikeAdapter> bikes = TrafficBikeAdapter.ActiveBikes;
            for (int i = 0; i < bikes.Count; i++) HandleBikeEnabled(bikes[i]);
            aiTickRoutine = StartCoroutine(FarAiTicks());
        }

        private void OnDisable()
        {
            TrafficVehicleAdapter.OnCarEnabled -= HandleCarEnabled;
            TrafficVehicleAdapter.OnCarDisabled -= HandleCarDisabled;
            TrafficBikeAdapter.OnBikeEnabled -= HandleBikeEnabled;
            TrafficBikeAdapter.OnBikeDisabled -= HandleBikeDisabled;
            if (aiTickRoutine != null) StopCoroutine(aiTickRoutine);
            aiTickRoutine = null;
            for (int i = 0; i < cars.Count; i++)
                if (cars[i].Ai != null && cars[i].Tier == Tier.Far) SetNear(cars[i]);
        }

        private void HandleCarEnabled(TrafficVehicleAdapter adapter)
        {
            if (adapter == null || !adapter.TryGetComponent(out TSTrafficAI ai)) return;
            if (!byAi.TryGetValue(ai, out Car car))
            {
                car = CreateCar(adapter, ai);
                if (car == null) return;
                car.Index = cars.Count;
                cars.Add(car);
                byAi[ai] = car;
            }
            // Every (re)spawn starts as a normal iTS car; the batched check decides once TSSimpleCar has started.
            car.Tier = Tier.Near;
            car.Speed = 0f;
        }

        // Traffic motorbikes (same iTS TSSimpleCar / TSTrafficAI underneath): far ones were the biggest physics cost left.
        private void HandleBikeEnabled(TrafficBikeAdapter bike)
        {
            if (bike == null || bike.TrafficAI == null) return;
            TSTrafficAI ai = bike.TrafficAI;
            if (!byAi.TryGetValue(ai, out Car car))
            {
                car = CreateCar(null, ai);
                if (car == null) return;
                car.Bike = bike;
                var rig = ai.GetComponent<BikeRig>();
                car.FarOffBehaviours = rig != null ? new Behaviour[] { rig } : new Behaviour[0];
                car.Index = cars.Count;
                cars.Add(car);
                byAi[ai] = car;
            }
            car.Tier = Tier.Near;
            car.Speed = 0f;
        }

        private void HandleBikeDisabled(TrafficBikeAdapter bike)
        {
            if (bike == null || bike.TrafficAI == null) return;
            if (byAi.TryGetValue(bike.TrafficAI, out Car car) && car.Tier == Tier.Far) SetNear(car);
        }

        // A vehicle the AI should drive right now (not taken out of traffic by the player, a crash or a fleeing driver).
        private static bool InTraffic(Car car)
        {
            if (car.Adapter != null && car.Adapter.State != TrafficVehicleState.TrafficControlled) return false;
            if (car.Bike != null && !car.Bike.RidingInTraffic) return false;
            return true;
        }

        // iTS disables pooled cars through TSTrafficAI.Disable (SetActive false) and later re-enables them with Enable(), which
        // writes velocities on the bodies: they have to be dynamic again before that.
        private void HandleCarDisabled(TrafficVehicleAdapter adapter)
        {
            if (adapter == null || !adapter.TryGetComponent(out TSTrafficAI ai)) return;
            if (byAi.TryGetValue(ai, out Car car) && car.Tier == Tier.Far) SetNear(car);
        }

        private Car CreateCar(TrafficVehicleAdapter adapter, TSTrafficAI ai)
        {
            Rigidbody body = ai.GetComponent<Rigidbody>();
            TSSimpleCar simple = ai.GetComponent<TSSimpleCar>();
            if (body == null || simple == null) return null;

            var car = new Car
            {
                Ai = ai,
                Simple = simple,
                Adapter = adapter,
                Impact = ai.GetComponent<VehicleCharacterImpact>(),
                Body = body,
                Transform = ai.transform,
                AntiRoll = ai.GetComponents<TSAntiRollBar>(),
                Sounds = muteFarCars ? ai.GetComponentsInChildren<AudioSource>(true) : new AudioSource[0],
                Detection = body.collisionDetectionMode,
                MaxSpeed = Mathf.Max(5f, simple.maxSpeed)
            };

            var wheels = new List<WheelCollider>();
            wheels.AddRange(simple.FrontWheels);
            wheels.AddRange(simple.BackWheels);
            car.Wheels = wheels.ToArray();
            car.WheelScripts = ai.GetComponentsInChildren<TSSimpleCar_Wheel>(true);
            car.WheelVisuals = new Transform[car.WheelScripts.Length];
            car.WheelRadius = new float[car.WheelScripts.Length];
            car.WheelIsFront = new bool[car.WheelScripts.Length];
            for (int i = 0; i < car.WheelScripts.Length; i++)
            {
                TSSimpleCar_Wheel w = car.WheelScripts[i];
                car.WheelVisuals[i] = w.transform;
                WheelCollider wc = w.CorrespondingCollider != null ? w.CorrespondingCollider : w.GetComponentInParent<WheelCollider>();
                car.WheelRadius[i] = wc != null ? Mathf.Max(0.1f, wc.radius * wc.transform.lossyScale.y) : 0.35f;
                car.WheelIsFront[i] = wc != null && Array.IndexOf(simple.FrontWheels, wc) >= 0;
                if (car.WheelRenderer == null) car.WheelRenderer = w.GetComponentInChildren<Renderer>(true);
            }
            car.RestHeight = ComputeRestHeight(car);
            car.SoundWasPlaying = new bool[car.Sounds.Length];
            var triggers = new List<Collider>();
            foreach (Collider c in ai.GetComponentsInChildren<Collider>(true))
            {
                if (c.isTrigger && (farDisabledTriggerLayers.value & (1 << c.gameObject.layer)) != 0) triggers.Add(c);
            }
            car.FarOffTriggers = triggers.ToArray();

            // One delegate per car for its whole lifetime (no per-switch allocations).
            car.FarSpeed = () => new Vector3(0f, 0f, car.Speed);
            car.AiHandler = (steering, brake, throttle, upsideDown) =>
            {
                car.Steering = steering;
                car.Brake = brake;
                car.Throttle = throttle;
            };
            ai.OnUpdateAI += car.AiHandler;
            return car;
        }

        // Height of the car's pivot above the road when it stands on its wheels at the suspension's rest position.
        private static float ComputeRestHeight(Car car)
        {
            if (car.Wheels.Length == 0) return 0.5f;
            float sum = 0f;
            int count = 0;
            for (int i = 0; i < car.Wheels.Length; i++)
            {
                WheelCollider wc = car.Wheels[i];
                if (wc == null) continue;
                float scale = wc.transform.lossyScale.y;
                float drop = (wc.suspensionDistance * (1f - wc.suspensionSpring.targetPosition) + wc.radius) * scale;
                Vector3 contact = wc.transform.position - car.Transform.up * drop;
                sum += Vector3.Dot(car.Transform.position - contact, car.Transform.up);
                count++;
            }
            return count > 0 ? sum / count : 0.5f;
        }

        private void Update()
        {
            if (targetCamera == null || !targetCamera.isActiveAndEnabled)
            {
                targetCamera = Camera.main;
                if (targetCamera == null) return;
            }
            int n = cars.Count;
            if (n == 0) return;

            Transform cam = targetCamera.transform;
            Vector3 camPos = cam.position;
            Vector3 camForward = cam.forward;
            int budget = Mathf.Min(carsCheckedPerFrame, n);
            for (int i = 0; i < budget; i++)
            {
                if (cursor >= n) cursor = 0;
                Car car = cars[cursor++];
                if (car.Ai == null || !car.Ai.gameObject.activeInHierarchy) continue;
                if (!car.Started)
                {
                    // TSSimpleCar.Start registers its speed callback on the AI; never switch before that happened.
                    car.Started = car.Ai.Initialized && car.Ai.UpdateCarSpeed != null;
                    if (!car.Started) continue;
                }
                Tier wanted = Evaluate(car, camPos, camForward);
                if (wanted == car.Tier) continue;
                if (wanted == Tier.Far) SetFar(car);
                else SetNear(car);
            }

            int near = 0;
            for (int i = 0; i < n; i++)
                if (cars[i].Tier == Tier.Near && cars[i].Ai != null && cars[i].Ai.gameObject.activeInHierarchy) near++;
            NearCount = near;
            FarCount = CountFar();
        }

        private int CountFar()
        {
            int far = 0;
            for (int i = 0; i < cars.Count; i++)
                if (cars[i].Tier == Tier.Far) far++;
            return far;
        }

        private Tier Evaluate(Car car, Vector3 camPos, Vector3 camForward)
        {
            // Anything the player is interacting with (carjack, killed driver, crash) stays a normal physics car.
            if (!InTraffic(car)) return Tier.Near;
            if (car.Ai.crashed || car.Ai.reservedForEventTrigger || !car.Ai.IsEnabled) return Tier.Near;

            Vector3 offset = car.Transform.position - camPos;
            bool behind = Vector3.Dot(offset, camForward) < 0f;
            float limit = behind ? behindPhysicsDistance : nearPhysicsDistance;
            if (car.Tier == Tier.Far) limit -= hysteresis;
            return offset.sqrMagnitude > limit * limit ? Tier.Far : Tier.Near;
        }

        private void SetFar(Car car)
        {
            car.Tier = Tier.Far;
            Vector3 velocity = car.Body.linearVelocity;
            car.Speed = Mathf.Max(0f, Vector3.Dot(velocity, car.Transform.forward));
            Vector3 heading = car.Body.rotation * Vector3.forward;
            car.Slope = Mathf.Clamp(heading.y / Mathf.Max(0.01f, new Vector2(heading.x, heading.z).magnitude), -0.4f, 0.4f);

            car.SavedSpeed = car.Ai.UpdateCarSpeed;
            car.Ai.UpdateCarSpeed = car.FarSpeed;
            car.Body.collisionDetectionMode = CollisionDetectionMode.Discrete;
            car.Body.isKinematic = true;
            SetCarScripts(car, false);
        }

        private void SetNear(Car car)
        {
            car.Tier = Tier.Near;
            if (car.Ai != null)
            {
                if (car.SavedSpeed != null) car.Ai.UpdateCarSpeed = car.SavedSpeed;
                // A car taken out of traffic while far (panic flight, bail-out) keeps its AI off: its new owner drives it.
                if (InTraffic(car)) car.Ai.enabled = true;
            }
            if (car.Body != null)
            {
                // Never hand physics a car that sits in the road: its wheels would start under the surface and it falls through.
                Vector3 at = car.Body.position;
                car.NextGround = 0f;
                float road = RoadHeight(car, at, at.y - car.RestHeight) + car.RestHeight;
                if (road > at.y + 0.02f)
                {
                    at.y = road;
                    car.Body.position = at;
                    car.Transform.position = at;
                }
                car.Body.isKinematic = false;
                car.Body.collisionDetectionMode = car.Detection;
                if (car.Body.gameObject.activeInHierarchy)
                {
                    car.Body.linearVelocity = car.Transform.forward * car.Speed;
                    car.Body.angularVelocity = Vector3.zero;
                }
            }
            SetCarScripts(car, true);
        }

        private static void SetCarScripts(Car car, bool physics)
        {
            for (int i = 0; i < car.Wheels.Length; i++)
                if (car.Wheels[i] != null) car.Wheels[i].enabled = physics;
            for (int i = 0; i < car.WheelScripts.Length; i++)
                if (car.WheelScripts[i] != null) car.WheelScripts[i].enabled = physics;
            for (int i = 0; i < car.AntiRoll.Length; i++)
                if (car.AntiRoll[i] != null) car.AntiRoll[i].enabled = physics;
            if (car.Simple != null) car.Simple.enabled = physics;
            if (car.FarOffBehaviours != null)
                for (int i = 0; i < car.FarOffBehaviours.Length; i++)
                    if (car.FarOffBehaviours[i] != null) car.FarOffBehaviours[i].enabled = physics;
            if (car.Impact != null) car.Impact.enabled = physics;
            for (int i = 0; i < car.FarOffTriggers.Length; i++)
                if (car.FarOffTriggers[i] != null) car.FarOffTriggers[i].enabled = physics;
            for (int i = 0; i < car.Sounds.Length; i++)
            {
                AudioSource source = car.Sounds[i];
                if (source == null) continue;
                if (!physics)
                {
                    car.SoundWasPlaying[i] = source.isPlaying;
                    source.enabled = false;
                }
                else
                {
                    source.enabled = true;
                    // A car being despawned is already inactive here; only an active source can play.
                    if (car.SoundWasPlaying[i] && source.loop && !source.isPlaying && source.isActiveAndEnabled) source.Play();
                }
            }
        }

        private void FixedUpdate()
        {
            float dt = Time.fixedDeltaTime;
            for (int i = 0; i < cars.Count; i++)
            {
                Car car = cars[i];
                if (car.Tier != Tier.Far || car.Ai == null || !car.Ai.gameObject.activeInHierarchy) continue;
                // Nobody sees a hidden car move (beyond the view radius, or seen by no camera and no shadow): one bigger step
                // every few physics steps is enough.
                bool hidden = car.WheelRenderer != null && (car.WheelRenderer.forceRenderingOff || !car.WheelRenderer.isVisible);
                if (!hidden || hiddenMoveInterval <= 1) MoveFarCar(car, dt);
                else if ((fixedStep + car.Index) % hiddenMoveInterval == 0) MoveFarCar(car, dt * hiddenMoveInterval);
            }
        }

        // After each physics step: far cars whose turn is the next step get their AI enabled, the others disabled. Behaviours
        // enabled during a FixedUpdate only run from the following step, so the switch is made between steps. Each car has its
        // own phase, so the AI work is spread evenly over the steps.
        private IEnumerator FarAiTicks()
        {
            while (true)
            {
                yield return AfterFixedStep;
                fixedStep++;
                for (int i = 0; i < cars.Count; i++)
                {
                    Car car = cars[i];
                    if (car.Ai == null) continue;
                    // A car out of traffic (stopped for the player, driver killed, panicking) has its AI off on purpose.
                    if (!InTraffic(car)) continue;
                    bool run = car.Tier == Tier.Near || farAiTickInterval <= 1 || (fixedStep + car.Index) % farAiTickInterval == 0;
                    if (car.Ai.enabled != run) car.Ai.enabled = run;
                }
            }
        }

        private void MoveFarCar(Car car, float dt)
        {
            // Speed from the AI's own pedals (it brakes for lights, queues and junctions exactly as it would with physics).
            float speed = car.Speed;
            float brake = car.Brake;
            float throttle = car.Throttle;
            if (car.Simple != null) car.Simple.ApplySirenSpeedLimit(speed, ref brake, ref throttle);
            car.AppliedBrake = brake;
            if (brake > 0.01f) speed -= brake * brakeDeceleration * dt;
            else if (throttle > 0.01f) speed += throttle * acceleration * dt;
            else speed -= coastDeceleration * dt;
            speed = Mathf.Clamp(speed, 0f, car.MaxSpeed);
            car.Speed = speed;

            TSPoints target = car.Ai.CurrentSteerWaypoint;
            if (target == null) return;
            Vector3 position = car.Body.position;
            Vector3 toTarget = target.point - position;
            if (car.Simple != null && !float.IsPositiveInfinity(car.Simple.SirenSpeedLimit))
                toTarget += car.Ai.PointOffset;
            toTarget.y = 0f;

            // The body's pose, not the transform: with interpolation on, the transform holds the in-between render pose.
            Vector3 forward = car.Body.rotation * Vector3.forward;
            forward.y = 0f;
            if (forward.sqrMagnitude < 0.0001f) forward = Vector3.forward;
            forward.Normalize();
            if (toTarget.sqrMagnitude > 0.25f && speed > 0.05f)
            {
                float turnRate = Mathf.Min(maxTurnRate, speed * turnRatePerSpeed);
                // A waypoint inside the turning circle can never be reached at this speed (the car would circle it): slow down
                // to the speed whose turn passes through it, as a driver brakes for a tight corner.
                float distance = toTarget.magnitude;
                float sinAngle = Mathf.Abs(Vector3.Cross(forward, toTarget / distance).y);
                if (sinAngle > 0.05f)
                {
                    float cornerSpeed = maxTurnRate * Mathf.Deg2Rad * distance / (2f * sinAngle);
                    if (speed > cornerSpeed)
                    {
                        speed = Mathf.Max(Mathf.Min(speed, cornerSpeed), speed - brakeDeceleration * dt);
                        car.Speed = speed;
                    }
                }
                forward = Vector3.RotateTowards(forward, toTarget / distance, turnRate * dt * Mathf.Deg2Rad, 0f);
            }
            position += forward * (speed * dt);

            // Height and slope from the lane segment the car is on (previous -> current steer waypoint).
            TSPoints previous = car.Ai.PreviousSteerWaypoint;
            float laneY = target.point.y;
            float slope = 0f;
            if (previous != null)
            {
                Vector3 segment = target.point - previous.point;
                float flatLength = new Vector2(segment.x, segment.z).magnitude;
                if (flatLength > 0.01f)
                {
                    Vector3 fromPrev = position - previous.point;
                    float t = Mathf.Clamp01(Vector3.Dot(new Vector3(fromPrev.x, 0f, fromPrev.z), new Vector3(segment.x, 0f, segment.z)) / (flatLength * flatLength));
                    laneY = previous.point.y + segment.y * t;
                    slope = segment.y / flatLength;
                }
            }
            // Only height and slope are smoothed. The heading is used exactly as steered above: smoothing it as well cut the car's
            // turn rate to a fraction, so far cars overshot every corner, circled their waypoint and drove off the road.
            float follow = 1f - Mathf.Exp(-heightFollow * dt);
            // Smoothed, but held close to the road: lagging behind on a slope would put the car into it (or above it).
            float onRoad = RoadHeight(car, position, laneY) + car.RestHeight;
            position.y = Mathf.Clamp(Mathf.Lerp(position.y, onRoad, follow), onRoad - 0.04f, onRoad + 0.12f);
            car.Slope = Mathf.Lerp(car.Slope, Mathf.Clamp(slope, -0.4f, 0.4f), follow);
            Quaternion rotation = Quaternion.LookRotation(new Vector3(forward.x, car.Slope, forward.z), Vector3.up);

            car.Body.MovePosition(position);
            car.Body.MoveRotation(rotation);
        }

        private static readonly RaycastHit[] GroundHits = new RaycastHit[8];

        // The road surface under a far car (the lane height when there is none near it). Looked up again after 0.6 m or 0.3 s.
        private float RoadHeight(Car car, Vector3 position, float laneY)
        {
            float dx = position.x - car.GroundAt.x, dz = position.z - car.GroundAt.z;
            if (Time.time < car.NextGround && dx * dx + dz * dz < 0.36f) return laneY + car.GroundFix;
            car.GroundAt = position;
            car.NextGround = Time.time + 0.3f;

            const float above = 2.5f, below = 1.5f;
            Vector3 origin = new Vector3(position.x, laneY + above, position.z);
            int count = Physics.RaycastNonAlloc(origin, Vector3.down, GroundHits, above + below, farGroundLayers, QueryTriggerInteraction.Ignore);
            float best = float.NegativeInfinity;
            for (int i = 0; i < count; i++)
            {
                RaycastHit hit = GroundHits[i];
                if (hit.collider.attachedRigidbody != null) continue;   // cars, people, props: not the road
                if (hit.point.y > laneY + 1.2f) continue;               // a bridge or sign over the lane
                if (hit.point.y > best) best = hit.point.y;
            }
            car.GroundFix = best > float.NegativeInfinity ? best - laneY : 0f;
            return laneY + car.GroundFix;
        }

        // Wheel spin and brake lights for far cars that are on screen (transform writes only).
        private void LateUpdate()
        {
            float dt = Time.deltaTime;
            for (int i = 0; i < cars.Count; i++)
            {
                Car car = cars[i];
                if (car.Tier != Tier.Far || car.WheelRenderer == null || car.WheelRenderer.forceRenderingOff || !car.WheelRenderer.isVisible) continue;
                car.WheelAngle = Mathf.Repeat(car.WheelAngle + car.Speed * dt * Mathf.Rad2Deg / car.WheelRadius[0], 360f);
                float steer = car.Simple != null ? car.Simple.maxSteering * Mathf.Clamp(car.Steering, -1f, 1f) : 0f;
                for (int w = 0; w < car.WheelVisuals.Length; w++)
                {
                    Transform visual = car.WheelVisuals[w];
                    if (visual == null) continue;
                    visual.rotation = visual.parent.rotation * Quaternion.Euler(car.WheelAngle, car.WheelIsFront[w] ? steer : 0f, 0f);
                }
                if (car.Simple != null) car.Simple.BrakeLight(car.AppliedBrake);
            }
        }
    }
}
