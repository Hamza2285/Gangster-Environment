using System.Collections;
using OpenworldCrime.Player;
using UnityEngine;

namespace OpenworldCrime.Vehicles
{
    /// <summary>
    /// Puts the car the player is driving back on its wheels when it has come to rest on its roof or its side.
    /// - Only the car being driven, and only cars (bikes fall over on purpose and have their own crash handling; boats and
    ///   aircraft are not RCC cars).
    /// - The car must lie still for Settle Seconds first, so a roll that is still going on, or a car in the air, is left alone.
    /// - It is then turned upright where it is, keeping the way it was facing, and set down just above the ground on its wheels.
    ///   This is quicker and gentler than RCC's own reset (3 s, then a jump 3 m up), which stays as the fallback.
    /// Starts by itself once per session and costs one small check per physics step while the player drives.
    /// </summary>
    [DisallowMultipleComponent]
    public class VehicleFlipRecovery : MonoBehaviour
    {
        // The car counts as flipped when its roof points this far away from straight up (1 = upright, 0 = on its side).
        private const float FlippedUpY = 0.35f;
        // Lying still: slower than this (m/s) and turning slower than this (rad/s) ...
        private const float StillSpeed = 2.5f;
        private const float StillSpin = 1.2f;
        // ... for this long (s) before it is turned over.
        private const float SettleSeconds = 1.5f;
        // It ends this far above where its wheels touch the ground (m), rises this much on the way over (m), and the turn
        // takes this long (s). Without ground or wheels to measure, it is simply lifted by Fallback Lift.
        private const float DropHeight = 0.25f;
        private const float ArcHeight = 1f;
        private const float FallbackLift = 0.9f;
        private const float TurnSeconds = 0.7f;
        private const float GroundProbe = 6f;
        private static readonly RaycastHit[] groundHits = new RaycastHit[12];
        // Players are looked up again this often (s) while nobody is driving.
        private const float PlayerScanSeconds = 1f;

        private PlayerVehicleInteraction[] players = new PlayerVehicleInteraction[0];
        private float nextScan;
        private Rigidbody watched;
        private float flippedFor;
        private bool turning;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Bootstrap()
        {
            if (FindFirstObjectByType<VehicleFlipRecovery>() != null) return;
            var holder = new GameObject("Vehicle Flip Recovery");
            DontDestroyOnLoad(holder);
            holder.AddComponent<VehicleFlipRecovery>();
        }

        private void FixedUpdate()
        {
            if (turning) return;
            Rigidbody body = DrivenCarBody();
            if (body != watched)
            {
                watched = body;
                flippedFor = 0f;
            }
            if (body == null || body.isKinematic) return;

            bool flipped = body.transform.up.y < FlippedUpY;
            bool still = body.linearVelocity.sqrMagnitude < StillSpeed * StillSpeed && body.angularVelocity.sqrMagnitude < StillSpin * StillSpin;
            flippedFor = flipped && still ? flippedFor + Time.fixedDeltaTime : 0f;
            if (flippedFor >= SettleSeconds) StartCoroutine(TurnUpright(body));
        }

        // The body of the car the player is driving right now, or null (on foot, on a bike, in a boat or an aircraft).
        private Rigidbody DrivenCarBody()
        {
            PlayerVehicleInteraction driver = null;
            for (int i = 0; i < players.Length; i++)
                if (players[i] != null && players[i].isActiveAndEnabled && players[i].IsInVehicle) { driver = players[i]; break; }
            if (driver == null)
            {
                if (Time.unscaledTime >= nextScan)
                {
                    nextScan = Time.unscaledTime + PlayerScanSeconds;
                    players = FindObjectsByType<PlayerVehicleInteraction>(FindObjectsSortMode.None);
                }
                return null;
            }
            IVehicleController vehicle = driver.CurrentVehicle;
            if (vehicle == null || vehicle.UsesQuickMount) return null;
            var adapter = vehicle as RCCVehicleAdapter;
            return adapter != null ? adapter.GetComponent<Rigidbody>() : null;
        }

        // Where the car's pivot belongs once upright: just above the ground under it, by the height its wheels need. On its roof
        // the pivot is a car's height up, so lifting from there would drop it from far too high.
        private static Vector3 UprightPosition(Rigidbody body, Vector3 from)
        {
            float wheelReach = -1f;
            foreach (WheelCollider wheel in body.GetComponentsInChildren<WheelCollider>())
            {
                // Pivot down to the bottom of this wheel, measured in the car's own space (the car is not upright now).
                Vector3 local = body.transform.InverseTransformPoint(wheel.transform.TransformPoint(wheel.center));
                wheelReach = Mathf.Max(wheelReach, -local.y + wheel.radius + wheel.suspensionDistance * 0.5f);
            }
            Vector3 origin = body.worldCenterOfMass + Vector3.up * 0.5f;
            int count = Physics.RaycastNonAlloc(origin, Vector3.down, groundHits, GroundProbe, ~0, QueryTriggerInteraction.Ignore);
            float groundY = float.NegativeInfinity;
            for (int i = 0; i < count; i++)
            {
                if (groundHits[i].rigidbody == body) continue;   // the car itself
                groundY = Mathf.Max(groundY, groundHits[i].point.y);
            }
            if (wheelReach < 0f || float.IsNegativeInfinity(groundY)) return from + Vector3.up * FallbackLift;
            return new Vector3(from.x, groundY + wheelReach + DropHeight, from.z);
        }

        private IEnumerator TurnUpright(Rigidbody body)
        {
            turning = true;
            flippedFor = 0f;
            Transform car = body.transform;

            // Keep the way it was facing: its nose along the ground, or its side when the nose points at the sky.
            Vector3 forward = Vector3.ProjectOnPlane(car.forward, Vector3.up);
            if (forward.sqrMagnitude < 0.04f) forward = Vector3.Cross(car.right, Vector3.up);
            if (forward.sqrMagnitude < 0.0001f) forward = Vector3.forward;
            Quaternion fromRotation = car.rotation;
            Quaternion toRotation = Quaternion.LookRotation(forward.normalized, Vector3.up);
            Vector3 fromPosition = car.position;
            Vector3 toPosition = UprightPosition(body, fromPosition);

            // Moved by hand for the turn: a kinematic body only supports speculative continuous collision detection.
            CollisionDetectionMode mode = body.collisionDetectionMode;
            if (mode == CollisionDetectionMode.Continuous || mode == CollisionDetectionMode.ContinuousDynamic)
                body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            body.isKinematic = true;

            float t = 0f;
            var wait = new WaitForFixedUpdate();
            while (t < 1f && body != null)
            {
                t += Time.fixedDeltaTime / TurnSeconds;
                float eased = Mathf.SmoothStep(0f, 1f, t);
                // Up and over: the roof clears the ground before the wheels come down.
                Vector3 arc = Vector3.up * (Mathf.Sin(Mathf.Clamp01(t) * Mathf.PI) * ArcHeight);
                body.MovePosition(Vector3.Lerp(fromPosition, toPosition, eased) + arc);
                body.MoveRotation(Quaternion.Slerp(fromRotation, toRotation, eased));
                yield return wait;
            }

            if (body != null)
            {
                body.isKinematic = false;
                body.collisionDetectionMode = mode;
                body.linearVelocity = Vector3.zero;
                body.angularVelocity = Vector3.zero;
                body.WakeUp();
            }
            turning = false;
        }
    }
}
