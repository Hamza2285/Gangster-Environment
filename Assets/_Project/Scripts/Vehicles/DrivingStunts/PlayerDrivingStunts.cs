using System;
using System.Collections.Generic;
using OpenworldCrime.Pedestrians;
using OpenworldCrime.Player;
using UnityEngine;

namespace OpenworldCrime.Vehicles
{
    public enum DrivingStuntType
    {
        /// <summary>A slide held long enough. Value: the largest slide angle (deg).</summary>
        Drift,
        /// <summary>Passed very close to a traffic car at speed without touching it. Value: the closest clearance (m).</summary>
        CloseCall,
        /// <summary>Passed very close to a pedestrian at speed without hitting him. Value: the closest clearance (m).</summary>
        NearMiss,
        /// <summary>All wheels off the ground long enough, landed upright. Value: seconds in the air.</summary>
        Airtime
    }

    /// <summary>
    /// Spots driving stunts of this character while he drives a car (not aircraft; bikes get close calls and airtime, no drift):
    /// drifts (slide angle above a minimum at speed for a minimum time, scored by angle x speed), close calls / near misses
    /// (traffic car or pedestrian passed within a small clearance at speed, no contact) and airtime. It only reports them
    /// through static events (<see cref="OnDriftProgress"/>, <see cref="OnStuntScored"/>, <see cref="OnDriftLost"/>); the HUD
    /// (DrivingPopupsView) shows the popups. One per playable character, next to its <see cref="PlayerVehicleInteraction"/>;
    /// it switches itself on only while that character drives. Close calls read the traffic / pedestrian registries a few
    /// times a second (no physics queries, no allocations).
    /// </summary>
    [DisallowMultipleComponent]
    public class PlayerDrivingStunts : MonoBehaviour
    {
        private struct Pass
        {
            public UnityEngine.Object Key;
            public bool Pedestrian;
            public float MinClearance;
            public float SpeedAtClosest;
            public float LastSeen;
        }

        private const int MaxPasses = 8;

        /// <summary>A drift is running: its score so far (raised when the score changed, a few times a second).</summary>
        public static event Action<int> OnDriftProgress;
        /// <summary>A stunt finished: type, points, value (see <see cref="DrivingStuntType"/>).</summary>
        public static event Action<DrivingStuntType, int, float> OnStuntScored;
        /// <summary>A running drift was lost (crash, or the drift ended too short to count).</summary>
        public static event Action OnDriftLost;

        [Header("References")]
        [SerializeField] private PlayerVehicleInteraction vehicleInteraction;

        [Header("Drift")]
        [Tooltip("Minimum speed (km/h) for a slide to count.")]
        [SerializeField, Min(0f)] private float driftMinSpeedKmh = 30f;
        [Tooltip("Minimum angle (deg) between where the car points and where it moves.")]
        [SerializeField, Range(5f, 60f)] private float driftMinAngle = 15f;
        [Tooltip("Seconds the slide must last before 'DRIFT!' shows (and before it can score).")]
        [SerializeField, Min(0.1f)] private float driftMinSeconds = 0.5f;
        [Tooltip("Seconds the car may straighten out between two slides without ending the drift (chained drifts).")]
        [SerializeField, Min(0f)] private float driftGraceSeconds = 0.45f;
        [Tooltip("Points per second at 1 deg of slide and 1 km/h.")]
        [SerializeField, Min(0f)] private float driftPointsRate = 0.08f;

        [Header("Close Call")]
        [Tooltip("Minimum speed (km/h) of the player's car for a close call.")]
        [SerializeField, Min(0f)] private float closeCallMinSpeedKmh = 50f;
        [Tooltip("A pass closer than this (m, gap between the bodies) counts as a close call.")]
        [SerializeField, Min(0.1f)] private float closeCallClearance = 1.3f;
        [Tooltip("Gaps under this (m) count as a touch (no close call).")]
        [SerializeField, Min(0f)] private float contactClearance = 0.06f;
        [Tooltip("Seconds between two close-call popups.")]
        [SerializeField, Min(0f)] private float closeCallCooldown = 2f;
        [Tooltip("Seconds between two close-call checks.")]
        [SerializeField, Range(0.02f, 0.3f)] private float closeCallInterval = 0.07f;
        [SerializeField, Min(0)] private int closeCallPoints = 150;
        [SerializeField, Min(0)] private int nearMissPoints = 100;

        [Header("Airtime")]
        [Tooltip("Seconds with every wheel off the ground before a landing counts.")]
        [SerializeField, Min(0.1f)] private float airtimeMinSeconds = 0.8f;
        [SerializeField, Min(0f)] private float airtimeMinSpeedKmh = 25f;
        [SerializeField, Min(0f)] private float airtimePointsPerSecond = 200f;

        private IVehicleController vehicle;
        private VehicleHealth vehicleHealth;
        private Transform car;
        private Rigidbody body;
        private bool canDrift;
        private readonly List<WheelCollider> wheels = new List<WheelCollider>(4);
        private Bounds localBox;

        // Drift
        private bool drifting, driftShown;
        private float driftTime, driftGrace, driftPoints, driftMaxAngle;
        private int reportedDrift = -1;
        private float nextDriftReport;

        // Close calls
        private readonly Pass[] passes = new Pass[MaxPasses];
        private float nextCloseCheck, nextCloseCallAllowed, lastCrashTime = -100f;

        // Airtime
        private float airTime;

        private void Awake()
        {
            if (vehicleInteraction == null) vehicleInteraction = GetComponent<PlayerVehicleInteraction>();
            if (vehicleInteraction == null)
            {
                Debug.LogError($"[{nameof(PlayerDrivingStunts)}] No PlayerVehicleInteraction on '{name}'.", this);
                enabled = false;
                return;
            }
            vehicleInteraction.OnVehicleEntered += HandleEntered;
            vehicleInteraction.OnVehicleExited += HandleExited;
            enabled = false;
        }

        private void OnDestroy()
        {
            if (vehicleInteraction == null) return;
            vehicleInteraction.OnVehicleEntered -= HandleEntered;
            vehicleInteraction.OnVehicleExited -= HandleExited;
            Unbind();
        }

        private void HandleEntered(IVehicleController entered)
        {
            Unbind();
            if (entered == null || (entered as UnityEngine.Object) == null || entered is IFlyingVehicle) return;
            Rigidbody rb = entered.transform.GetComponent<Rigidbody>();
            if (rb == null) return;
            vehicle = entered;
            car = entered.transform;
            body = rb;
            canDrift = !entered.UsesQuickMount; // bikes lean, they do not slide
            vehicleHealth = car.GetComponent<VehicleHealth>();
            if (vehicleHealth != null) vehicleHealth.OnDamaged += HandleCarDamaged;
            car.GetComponentsInChildren(false, wheels);
            localBox = MeasureLocalBox(car, entered.GetColliders());
            ResetState();
            enabled = true;
        }

        private void HandleExited(IVehicleController exited)
        {
            if (drifting) EndDrift(false);
            Unbind();
        }

        private void Unbind()
        {
            if (vehicleHealth != null) vehicleHealth.OnDamaged -= HandleCarDamaged;
            vehicleHealth = null;
            vehicle = null;
            car = null;
            body = null;
            wheels.Clear();
            enabled = false;
        }

        private void ResetState()
        {
            drifting = driftShown = false;
            driftTime = driftGrace = driftPoints = driftMaxAngle = 0f;
            reportedDrift = -1;
            airTime = 0f;
            for (int i = 0; i < passes.Length; i++) passes[i].Key = null;
            lastCrashTime = -100f;
        }

        private void HandleCarDamaged(float amount, Transform sender)
        {
            if (vehicleHealth == null || !vehicleHealth.LastDamageWasCrash) return;
            lastCrashTime = Time.time;
            if (drifting) EndDrift(false);
            // Whatever we were passing was hit (or close to it): no close call for it.
            for (int i = 0; i < passes.Length; i++) passes[i].Key = null;
        }

        private void FixedUpdate()
        {
            if (car == null || !car.gameObject.activeInHierarchy || body == null)
            {
                Unbind();
                return;
            }
            float dt = Time.fixedDeltaTime;
            Vector3 velocity = body.linearVelocity;
            Vector3 flat = new Vector3(velocity.x, 0f, velocity.z);
            float speedKmh = flat.magnitude * 3.6f;
            bool grounded = AnyWheelGrounded();

            UpdateAirtime(grounded, speedKmh, dt);
            if (canDrift) UpdateDrift(flat, speedKmh, grounded, dt);
        }

        private void Update()
        {
            if (car == null || Time.time < nextCloseCheck) return;
            nextCloseCheck = Time.time + closeCallInterval;
            UpdateCloseCalls();
        }

        // ------------------------------------------------------------------ drift

        private void UpdateDrift(Vector3 flatVelocity, float speedKmh, bool grounded, float dt)
        {
            float angle = 0f;
            if (flatVelocity.sqrMagnitude > 1f)
            {
                Vector3 forward = car.forward;
                forward.y = 0f;
                angle = Vector3.Angle(forward, flatVelocity);
            }
            // Over 100 deg the car rolls backwards or spins: not a drift.
            bool sliding = grounded && speedKmh >= driftMinSpeedKmh && angle >= driftMinAngle && angle <= 100f;

            if (sliding)
            {
                drifting = true;
                driftGrace = driftGraceSeconds;
                driftTime += dt;
                driftMaxAngle = Mathf.Max(driftMaxAngle, angle);
                driftPoints += Mathf.Min(angle, 70f) * speedKmh * driftPointsRate * dt;
                if (driftTime >= driftMinSeconds)
                {
                    driftShown = true;
                    ReportDrift();
                }
                return;
            }
            if (!drifting) return;
            driftGrace -= dt;
            if (driftGrace <= 0f) EndDrift(true);
        }

        private void ReportDrift()
        {
            int score = Mathf.RoundToInt(driftPoints);
            if (score == reportedDrift || Time.time < nextDriftReport) return;
            reportedDrift = score;
            nextDriftReport = Time.time + 0.1f;
            OnDriftProgress?.Invoke(score);
        }

        private void EndDrift(bool landed)
        {
            bool counts = landed && driftTime >= driftMinSeconds;
            int score = Mathf.RoundToInt(driftPoints);
            if (counts && score > 0) OnStuntScored?.Invoke(DrivingStuntType.Drift, score, driftMaxAngle);
            else if (driftShown) OnDriftLost?.Invoke();
            drifting = driftShown = false;
            driftTime = driftPoints = driftMaxAngle = 0f;
            reportedDrift = -1;
        }

        // ------------------------------------------------------------------ airtime

        private void UpdateAirtime(bool grounded, float speedKmh, float dt)
        {
            if (wheels.Count == 0) return;
            if (!grounded)
            {
                if (speedKmh >= airtimeMinSpeedKmh || airTime > 0f) airTime += dt;
                return;
            }
            if (airTime >= airtimeMinSeconds && car.up.y > 0.6f && Time.time - lastCrashTime > 0.5f)
                OnStuntScored?.Invoke(DrivingStuntType.Airtime, Mathf.RoundToInt(airTime * airtimePointsPerSecond), airTime);
            airTime = 0f;
        }

        private bool AnyWheelGrounded()
        {
            if (wheels.Count == 0) return true;
            for (int i = 0; i < wheels.Count; i++)
                if (wheels[i] != null && wheels[i].enabled && wheels[i].isGrounded) return true;
            return false;
        }

        // ------------------------------------------------------------------ close calls

        private void UpdateCloseCalls()
        {
            float speedKmh = vehicle != null ? vehicle.CurrentSpeed * 3.6f : 0f;
            Vector3 centre = car.TransformPoint(localBox.center);
            float reach = localBox.extents.magnitude + 6f;
            float reachSqr = reach * reach;
            float now = Time.time;
            bool fastEnough = speedKmh >= closeCallMinSpeedKmh;

            if (fastEnough)
            {
                IReadOnlyList<TrafficVehicleAdapter> cars = TrafficVehicleAdapter.ActiveCars;
                for (int i = 0; i < cars.Count; i++)
                {
                    TrafficVehicleAdapter other = cars[i];
                    if (other == null || other.transform == car || other.IsWrecked) continue;
                    if ((other.transform.position - centre).sqrMagnitude > reachSqr) continue;
                    float clearance = CarClearance(other.GetColliders(), centre);
                    if (clearance < float.MaxValue) Track(other, false, clearance, speedKmh, now);
                }
                IReadOnlyList<PedestrianDamage> people = PedestrianDamage.Active;
                for (int i = 0; i < people.Count; i++)
                {
                    PedestrianDamage person = people[i];
                    if (person == null || person.IsDead || person.IsDown || person.IsSeated) continue;
                    Vector3 p = person.transform.position + Vector3.up * 0.9f;
                    if ((p - centre).sqrMagnitude > reachSqr) continue;
                    Track(person, true, BoxDistance(p) - 0.3f, speedKmh, now);
                }
            }

            // A pass is over once its object was not near for a moment (or we slowed down): judge it.
            for (int i = 0; i < passes.Length; i++)
            {
                if (passes[i].Key == null) continue;
                if (fastEnough && now - passes[i].LastSeen < 0.15f) continue;
                Judge(passes[i]);
                passes[i].Key = null;
            }
        }

        private void Track(UnityEngine.Object key, bool pedestrian, float clearance, float speedKmh, float now)
        {
            int slot = -1, free = -1;
            for (int i = 0; i < passes.Length; i++)
            {
                if (passes[i].Key == key) { slot = i; break; }
                if (free < 0 && passes[i].Key == null) free = i;
            }
            // Only things that come within the close-call band are followed.
            if (slot < 0)
            {
                if (clearance > closeCallClearance * 2f || free < 0) return;
                slot = free;
                passes[slot] = new Pass { Key = key, Pedestrian = pedestrian, MinClearance = float.MaxValue };
            }
            if (clearance > closeCallClearance * 2.5f) return; // moving away: stops counting as 'seen', the pass ends
            passes[slot].LastSeen = now;
            if (clearance < passes[slot].MinClearance)
            {
                passes[slot].MinClearance = clearance;
                passes[slot].SpeedAtClosest = speedKmh;
            }
        }

        private void Judge(Pass pass)
        {
            if (pass.MinClearance > closeCallClearance || pass.MinClearance < contactClearance) return;
            if (pass.SpeedAtClosest < closeCallMinSpeedKmh || Time.time < nextCloseCallAllowed) return;
            if (Time.time - lastCrashTime < 0.6f) return;
            if (pass.Pedestrian && pass.Key is PedestrianDamage person && (person == null || person.IsDown || person.IsDead)) return;
            nextCloseCallAllowed = Time.time + closeCallCooldown;
            if (pass.Pedestrian) OnStuntScored?.Invoke(DrivingStuntType.NearMiss, nearMissPoints, pass.MinClearance);
            else OnStuntScored?.Invoke(DrivingStuntType.CloseCall, closeCallPoints, pass.MinClearance);
        }

        // Gap between the other car's body and ours: the nearest point of each of its solid colliders to our centre, measured to
        // our body box. Box / sphere / capsule / convex colliders only (traffic cars use boxes); wheel colliders have no
        // closest point (it returns the query point itself, which read as a touch).
        private float CarClearance(IReadOnlyList<Collider> colliders, Vector3 centre)
        {
            float best = float.MaxValue;
            if (colliders == null) return best;
            for (int i = 0; i < colliders.Count; i++)
            {
                Collider c = colliders[i];
                if (c == null || !c.enabled || c.isTrigger || c is WheelCollider) continue;
                if (c is MeshCollider mesh && !mesh.convex) continue;
                best = Mathf.Min(best, BoxDistance(c.ClosestPoint(centre)));
            }
            return best;
        }

        private float BoxDistance(Vector3 worldPoint)
        {
            Vector3 local = car.InverseTransformPoint(worldPoint) - localBox.center;
            Vector3 e = localBox.extents;
            float dx = Mathf.Max(Mathf.Abs(local.x) - e.x, 0f);
            float dy = Mathf.Max(Mathf.Abs(local.y) - e.y, 0f);
            float dz = Mathf.Max(Mathf.Abs(local.z) - e.z, 0f);
            return Mathf.Sqrt(dx * dx + dy * dy + dz * dz);
        }

        // Our body box in the car's space, from its solid colliders (once per entry).
        private static Bounds MeasureLocalBox(Transform car, IReadOnlyList<Collider> colliders)
        {
            bool any = false;
            Bounds box = new Bounds(Vector3.zero, Vector3.zero);
            if (colliders != null)
            {
                for (int i = 0; i < colliders.Count; i++)
                {
                    Collider c = colliders[i];
                    if (c == null || c.isTrigger || c is WheelCollider) continue;
                    if (c is BoxCollider b)
                    {
                        // The eight corners in car space (bounds would grow with the car's world rotation).
                        Vector3 half = b.size * 0.5f;
                        for (int k = 0; k < 8; k++)
                        {
                            Vector3 corner = b.center + new Vector3((k & 1) == 0 ? -half.x : half.x, (k & 2) == 0 ? -half.y : half.y, (k & 4) == 0 ? -half.z : half.z);
                            Vector3 p = car.InverseTransformPoint(b.transform.TransformPoint(corner));
                            if (!any) { box = new Bounds(p, Vector3.zero); any = true; }
                            else box.Encapsulate(p);
                        }
                    }
                    else
                    {
                        Bounds w = c.bounds;
                        Vector3 p0 = car.InverseTransformPoint(w.min), p1 = car.InverseTransformPoint(w.max);
                        if (!any) { box = new Bounds(p0, Vector3.zero); any = true; }
                        box.Encapsulate(p0);
                        box.Encapsulate(p1);
                    }
                }
            }
            if (!any) box = new Bounds(new Vector3(0f, 0.8f, 0f), new Vector3(1.9f, 1.4f, 4.4f));
            return box;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            OnDriftProgress = null;
            OnStuntScored = null;
            OnDriftLost = null;
        }

#if UNITY_EDITOR
        public void EditorSetup(PlayerVehicleInteraction interaction) => vehicleInteraction = interaction;
#endif
    }
}
