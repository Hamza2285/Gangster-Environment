using System;
using OpenworldCrime.Vehicles;
using UnityEngine;

namespace OpenworldCrime.Story.Missions
{
    /// <summary>
    /// The enemy's jet in Chapter 6 (on the story-only copy of the airport jet, with <see cref="ScriptedAircraft"/>): it taxis
    /// along a path to the runway, rolls down it speeding up and lifts off. Rammed hard enough by the mission's jeep while
    /// it is still on the ground, it is crippled: smoke and fire on it, and it grinds to a halt with a slow slew.
    /// Not player-flown; one per jet (not a Singleton). FixedUpdate moves it while it runs.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(ScriptedAircraft))]
    public class RunawayPlane : MonoBehaviour
    {
        public enum PlaneState { Parked, Taxiing, Rolling, Airborne, Stopping, Stopped }

        [Header("Taxi")]
        [SerializeField, Min(1f)] private float taxiSpeed = 18f;
        [SerializeField, Min(5f)] private float turnRate = 45f;
        [SerializeField, Min(1f)] private float waypointRadius = 6f;

        [Header("Take-off")]
        [Tooltip("m/s² down the runway.")]
        [SerializeField, Min(0.2f)] private float rollAcceleration = 1.8f;
        [SerializeField, Min(10f)] private float liftOffSpeed = 40f;
        [SerializeField, Min(10f)] private float maxSpeed = 75f;
        [SerializeField, Min(0.5f)] private float climbRate = 7f;
        [SerializeField, Range(0f, 20f)] private float climbPitch = 9f;

        [Header("Ram")]
        [Tooltip("Closing speed (m/s) a hit needs to cripple it.")]
        [SerializeField, Min(1f)] private float ramMinSpeed = 9f;
        [Tooltip("m/s² it slows down by once hit.")]
        [SerializeField, Min(0.5f)] private float stopDeceleration = 6f;
        [Tooltip("Degrees per second it slews round while grinding to a halt.")]
        [SerializeField] private float stopSlew = 9f;
        [Tooltip("Smoke / fire put on it when it is hit (parented to these points).")]
        [SerializeField] private GameObject smokePrefab;
        [SerializeField] private GameObject firePrefab;
        [SerializeField] private Transform[] damagePoints = new Transform[0];

        public event Action OnRammed;
        public event Action OnLiftOff;
        public event Action OnStopped;

        public PlaneState State { get; private set; } = PlaneState.Parked;
        public float Speed { get; private set; }
        public float LiftOffSpeed => liftOffSpeed;
        /// <summary>Height above the ground it started on.</summary>
        public float Height => transform.position.y - groundY;
        /// <summary>Only this body's hits count (the mission's jeep); any moving body when empty.</summary>
        public Rigidbody Rammer { get; set; }

        private ScriptedAircraft aircraft;
        private Vector3[] path = new Vector3[0];
        private Vector3 runwayEnd;
        private int next;
        private float yaw, pitch, roll, groundY, slewSign = 1f;
        private bool liftOffRaised, crippled;

        private void Awake()
        {
            aircraft = GetComponent<ScriptedAircraft>();
            groundY = transform.position.y;
            yaw = transform.eulerAngles.y;
        }

        /// <summary>Puts it at its start, engines idling, waiting for <see cref="Begin"/>.</summary>
        public void Park(Vector3 position, float heading)
        {
            State = PlaneState.Parked;
            Speed = 0f;
            pitch = roll = 0f;
            yaw = heading;
            groundY = position.y;
            liftOffRaised = false;
            crippled = false;
            aircraft.Place(position, Quaternion.Euler(0f, yaw, 0f));
            aircraft.SetPower(0.35f);
        }

        /// <summary>Taxis through <paramref name="taxiPath"/>, then takes off towards <paramref name="runwayFar"/>
        /// (<paramref name="rollingAt"/>: already moving at this speed, for a chase that cuts in).</summary>
        public void Begin(Vector3[] taxiPath, Vector3 runwayFar, float rollingAt = 0f)
        {
            path = taxiPath ?? new Vector3[0];
            runwayEnd = runwayFar;
            next = 0;
            Speed = Mathf.Max(Speed, rollingAt);
            State = path.Length > 0 ? PlaneState.Taxiing : PlaneState.Rolling;
            aircraft.SetPower(0.6f);
        }

        /// <summary>Puts it down crippled and still (a retry after the crash).</summary>
        public void PlaceCrippled(Vector3 position, float heading)
        {
            Park(position, heading);
            Cripple();
            State = PlaneState.Stopped;
            aircraft.SetPower(0f, true);
        }

        private void FixedUpdate()
        {
            float dt = Time.fixedDeltaTime;
            Vector3 position = aircraft.Body.position;
            switch (State)
            {
                case PlaneState.Taxiing:
                    // Slower through the corners.
                    float off = Steer(path[next], position, dt);
                    Speed = Mathf.MoveTowards(Speed, taxiSpeed * Mathf.Lerp(1f, 0.6f, off / 45f), (off > 12f ? 6f : 3f) * dt);
                    if (Reached(path[next], position) && ++next >= path.Length)
                    {
                        State = PlaneState.Rolling;
                        aircraft.SetPower(1f);
                    }
                    break;
                case PlaneState.Rolling:
                    Speed = Mathf.Min(maxSpeed, Speed + rollAcceleration * dt);
                    Steer(runwayEnd, position, dt);
                    if (Speed >= liftOffSpeed) State = PlaneState.Airborne;
                    break;
                case PlaneState.Airborne:
                    Speed = Mathf.Min(maxSpeed, Speed + rollAcceleration * dt);
                    pitch = Mathf.MoveTowards(pitch, climbPitch, 6f * dt);
                    position.y += climbRate * Mathf.InverseLerp(0f, climbPitch, pitch) * dt;
                    if (!liftOffRaised && Height > 1.5f)
                    {
                        liftOffRaised = true;
                        OnLiftOff?.Invoke();
                    }
                    break;
                case PlaneState.Stopping:
                    Speed = Mathf.MoveTowards(Speed, 0f, stopDeceleration * dt);
                    yaw += stopSlew * slewSign * Mathf.InverseLerp(0f, 12f, Speed) * dt;
                    roll = Mathf.MoveTowards(roll, 4f * slewSign, 3f * dt);
                    if (Speed <= 0.01f)
                    {
                        State = PlaneState.Stopped;
                        aircraft.SetPower(0f);
                        OnStopped?.Invoke();
                    }
                    break;
                default:
                    return;
            }
            Quaternion rotation = Quaternion.Euler(-pitch, yaw, roll);
            position += Quaternion.Euler(0f, yaw, 0f) * Vector3.forward * (Speed * dt);
            if (State != PlaneState.Airborne) position.y = groundY;
            aircraft.MoveTo(position, rotation);
        }

        // At the waypoint, or passed it closely (it is behind): on to the next one, so a tight corner never makes it circle.
        private bool Reached(Vector3 target, Vector3 from)
        {
            Vector3 d = target - from;
            d.y = 0f;
            if (d.magnitude < waypointRadius) return true;
            Vector3 forward = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
            return d.magnitude < waypointRadius * 3f && Vector3.Dot(forward, d) < 0f;
        }

        // Returns how far (deg) it still has to turn.
        private float Steer(Vector3 target, Vector3 from, float dt)
        {
            Vector3 d = target - from;
            d.y = 0f;
            if (d.sqrMagnitude < 0.01f) return 0f;
            float want = Quaternion.LookRotation(d).eulerAngles.y;
            yaw = Mathf.MoveTowardsAngle(yaw, want, turnRate * dt);
            return Mathf.Abs(Mathf.DeltaAngle(yaw, want));
        }

        private void OnCollisionEnter(Collision collision) => CheckRam(collision);
        private void OnCollisionStay(Collision collision) => CheckRam(collision);

        private void CheckRam(Collision collision)
        {
            if (State != PlaneState.Taxiing && State != PlaneState.Rolling && State != PlaneState.Parked) return;
            Rigidbody other = collision.rigidbody;
            if (other == null || other.isKinematic) return;
            if (Rammer != null && other != Rammer) return;
            // Closing speed: the hit's own relative speed, or the rammer's speed into the plane (a kinematic mover's
            // velocity is not always in the contact).
            Vector3 mine = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward * Speed;
            float closing = Mathf.Max(collision.relativeVelocity.magnitude, (other.linearVelocity - mine).magnitude);
            if (closing < ramMinSpeed) return;
            Vector3 hitSide = transform.InverseTransformPoint(collision.GetContact(0).point);
            slewSign = hitSide.x >= 0f ? -1f : 1f;
            State = PlaneState.Stopping;
            Speed = Mathf.Max(Speed, 3f);
            Cripple();
            OnRammed?.Invoke();
        }

        // Smoke and fire on the damage points (the engines), from the car effect pool: they follow the points and go back to
        // the pool by themselves once the jet is gone.
        private void Cripple()
        {
            if (crippled) return;
            crippled = true;
            foreach (Transform point in damagePoints)
            {
                if (point == null) continue;
                if (smokePrefab != null) VehicleEffectPool.Spawn(smokePrefab, point.position, 8)?.Follow(point, Vector3.zero);
                if (firePrefab != null) VehicleEffectPool.Spawn(firePrefab, point.position, 8)?.Follow(point, Vector3.zero);
            }
        }

#if UNITY_EDITOR
        public void EditorSetup(GameObject smoke, GameObject fire, Transform[] points)
        {
            smokePrefab = smoke;
            firePrefab = fire;
            damagePoints = points;
        }
#endif
    }
}
