using UnityEngine;

namespace OpenworldCrime.Vehicles
{
    /// <summary>
    /// Keeps a drivable car on the road when it hits another car. A fast car-on-car hit (the AI cars use discrete collision
    /// detection, so at speed one ends up partly inside the other) can be solved by the physics with a big upward push and
    /// a roll / pitch spin: the car flew into the air or flipped from an ordinary crash. In the physics step after a contact
    /// with another vehicle, an upward speed gained in that one step is cut back, and so is a sudden roll / pitch spin.
    /// Speed along the road, the stop of the crash and its yaw (the car turned by the hit) are left as they are; ramps, kerbs
    /// and the car's own jumps are not affected (only vehicle contacts count).
    /// Added at run time by RCCVehicleAdapter to every drivable car (like the other contact helpers).
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Rigidbody))]
    public class VehicleCrashLaunchGuard : MonoBehaviour
    {
        [Tooltip("Most upward speed (m/s) a hit on another car may give in one physics step.")]
        [SerializeField, Min(0f)] private float maxUpKick = 1.2f;
        [Tooltip("Most roll / pitch spin (degrees per second) a hit on another car may add in one physics step.")]
        [SerializeField, Min(0f)] private float maxTiltSpinKick = 40f;

        private Rigidbody body;
        private Vector3 lastVelocity, lastAngular;
        private bool hitVehicle;

        private void Awake() => body = GetComponent<Rigidbody>();

        private void FixedUpdate()
        {
            if (body == null || body.isKinematic) { hitVehicle = false; return; }
            if (hitVehicle)
            {
                hitVehicle = false;
                Vector3 v = body.linearVelocity;
                float allowedUp = Mathf.Max(lastVelocity.y, 0f) + maxUpKick;
                if (v.y > allowedUp) { v.y = allowedUp; body.linearVelocity = v; }

                // Roll / pitch (spin about the car's own forward and right axes) gained in the hit.
                Vector3 local = transform.InverseTransformDirection(body.angularVelocity);
                Vector3 before = transform.InverseTransformDirection(lastAngular);
                float limit = maxTiltSpinKick * Mathf.Deg2Rad;
                local.x = Mathf.Clamp(local.x, before.x - limit, before.x + limit);
                local.z = Mathf.Clamp(local.z, before.z - limit, before.z + limit);
                body.angularVelocity = transform.TransformDirection(local);
            }
            lastVelocity = body.linearVelocity;
            lastAngular = body.angularVelocity;
        }

        private void OnCollisionEnter(Collision collision) => Check(collision);
        private void OnCollisionStay(Collision collision) => Check(collision);

        private void Check(Collision collision)
        {
            Rigidbody other = collision.rigidbody;
            if (other == null || other == body) return;
            if (IsVehicle(other)) hitVehicle = true;
        }

        // Another car (drivable, traffic or police): anything with wheels or a car controller. Remembered per body.
        private static readonly System.Collections.Generic.Dictionary<int, bool> vehicles = new System.Collections.Generic.Dictionary<int, bool>();

        private static bool IsVehicle(Rigidbody other)
        {
            int id = other.GetInstanceID();
            if (vehicles.TryGetValue(id, out bool known)) return known;
            bool vehicle = other.GetComponentInChildren<WheelCollider>(true) != null || other.GetComponent<RCC_CarControllerV3>() != null;
            if (vehicles.Count > 4000) vehicles.Clear();
            vehicles[id] = vehicle;
            return vehicle;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => vehicles.Clear();
    }
}
