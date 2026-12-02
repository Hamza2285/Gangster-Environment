using System.Collections.Generic;
using OpenworldCrime.Player;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace OpenworldCrime.Vehicles
{
    /// <summary>
    /// Traffic never drives into the player. Ten times a second every traffic car and bike near him checks whether he (on foot,
    /// or the vehicle he is in) is in its path ahead; if so its speed is capped at the speed from which it can still stop gently
    /// (Comfort Deceleration) a safe gap short of him - 4 m from a person, 3 m from a vehicle - so it slows down smoothly as it
    /// closes in and waits there. Out of its path, the cap goes and it drives on. Uses the same speed-limit input of iTS'
    /// TSSimpleCar as TrafficSirenYield (the lower of the two applies). Starts by itself in any scene with traffic.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class TrafficPlayerYield : MonoBehaviour
    {
        const float ScanInterval = 0.1f;
        const float ScanRange = 70f;
        const float GapOnFoot = 4f;
        const float GapVehicle = 3f;
        const float ComfortDeceleration = 4.5f;   // m/s²: a normal, unhurried stop
        const float PathMargin = 0.7f;            // m either side of the car's width that still counts as "in its path"

        static TrafficPlayerYield instance;
        readonly List<TSSimpleCar> limited = new List<TSSimpleCar>();
        readonly List<TSSimpleCar> scratch = new List<TSSimpleCar>();
        // Each traffic car's half length / width (its own axes), measured once from all its solid colliders.
        readonly Dictionary<TSSimpleCar, Vector2> sizes = new Dictionary<TSSimpleCar, Vector2>();
        float nextScan;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => instance = null;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
            TryStart();
        }

        static void OnSceneLoaded(Scene scene, LoadSceneMode mode) => TryStart();

        static void TryStart()
        {
            if (instance != null || FindFirstObjectByType<TSMainManager>() == null) return;
            instance = new GameObject("[Traffic Player Yield]").AddComponent<TrafficPlayerYield>();
        }

        void OnDestroy()
        {
            foreach (var car in limited) if (car != null) car.PlayerSpeedLimit = float.PositiveInfinity;
            limited.Clear();
            if (instance == this) instance = null;
        }

        void Update()
        {
            if (Time.time < nextScan) return;
            nextScan = Time.time + ScanInterval;

            scratch.Clear();
            if (TryGetPlayer(out Vector3 at, out float halfLength, out float halfWidth, out float gap))
            {
                foreach (var car in TrafficVehicleAdapter.ActiveCars) Check(car, at, halfLength, halfWidth, gap);
                foreach (var bike in TrafficBikeAdapter.ActiveBikes) Check(bike, at, halfLength, halfWidth, gap);
            }
            // Cars no longer blocked drive on.
            if (sizes.Count > 400) sizes.Clear();
            for (int i = limited.Count - 1; i >= 0; i--)
            {
                var car = limited[i];
                if (car != null && scratch.Contains(car)) continue;
                if (car != null) car.PlayerSpeedLimit = float.PositiveInfinity;
                limited.RemoveAt(i);
            }
        }

        // The player, or the vehicle he is in: its centre, half length / width along its own axes, and the gap traffic keeps.
        static bool TryGetPlayer(out Vector3 at, out float halfLength, out float halfWidth, out float gap)
        {
            at = Vector3.zero;
            halfLength = halfWidth = 0.4f;
            gap = GapOnFoot;
            var player = GamePlayer.Current;
            if (player == null) return false;
            at = player.transform.position;
            var interaction = player.transform.GetComponent<PlayerVehicleInteraction>();
            if (interaction != null && interaction.State == VehicleInteractionState.InVehicle && interaction.CurrentVehicle is Component vehicle && vehicle != null)
            {
                var body = vehicle.GetComponentInParent<Rigidbody>();
                Transform root = body != null ? body.transform : vehicle.transform;
                at = root.position;
                float hl = 0f, hw = 0f;
                foreach (var c in root.GetComponentsInChildren<Collider>())
                {
                    if (c.isTrigger || !c.enabled || c is WheelCollider) continue;
                    Bounds b = c.bounds;
                    for (int i = 0; i < 8; i++)
                    {
                        Vector3 corner = b.center + Vector3.Scale(b.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                        Vector3 local = root.InverseTransformPoint(corner);
                        hl = Mathf.Max(hl, Mathf.Abs(local.z));
                        hw = Mathf.Max(hw, Mathf.Abs(local.x));
                    }
                }
                // Seen from a traffic car the other vehicle may stand at any angle: its longest half size is the safe one.
                halfLength = Mathf.Clamp(Mathf.Max(hl, hw), 1f, 8f);
                halfWidth = Mathf.Clamp(Mathf.Max(hl, hw), 0.7f, 8f);
                gap = GapVehicle;
            }
            return true;
        }

        Vector2 SizeOf(TSSimpleCar car)
        {
            if (sizes.TryGetValue(car, out Vector2 size)) return size;
            Transform t = car.transform;
            float halfLength = 0f, halfWidth = 0f;
            foreach (var c in car.GetComponentsInChildren<Collider>(true))
            {
                if (c.isTrigger || c is WheelCollider) continue;
                Bounds b = c.bounds;
                // The collider's box corners in the car's own space.
                for (int i = 0; i < 8; i++)
                {
                    Vector3 corner = b.center + Vector3.Scale(b.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                    Vector3 local = t.InverseTransformPoint(corner);
                    halfLength = Mathf.Max(halfLength, Mathf.Abs(local.z));
                    halfWidth = Mathf.Max(halfWidth, Mathf.Abs(local.x));
                }
            }
            size = new Vector2(Mathf.Clamp(halfLength, 1.8f, 6f), Mathf.Clamp(halfWidth, 0.7f, 1.6f));
            sizes[car] = size;
            return size;
        }

        void Check(Component traffic, Vector3 target, float targetHalfLength, float targetHalfWidth, float gap)
        {
            if (traffic == null || !traffic.gameObject.activeInHierarchy) return;
            var car = traffic.GetComponent<TSSimpleCar>();
            if (car == null) return;
            Transform t = car.transform;
            Vector3 rel = target - t.position;
            if (rel.sqrMagnitude > ScanRange * ScanRange || Mathf.Abs(rel.y) > 4f) return;
            Vector3 forward = t.forward;
            forward.y = 0f;
            if (forward.sqrMagnitude < 0.01f) return;
            forward.Normalize();
            Vector3 right = Vector3.Cross(Vector3.up, forward);
            float ahead = Vector3.Dot(rel, forward);
            if (ahead <= 0f) return;                                   // behind it

            var body = car.GetComponent<Rigidbody>();
            float speed = body != null ? Mathf.Max(0f, Vector3.Dot(body.linearVelocity, forward)) : 10f;
            // How far it looks: its stopping distance plus the gap and a margin.
            float lookAhead = speed * speed / (2f * ComfortDeceleration) + gap + 12f;
            Vector2 size = SizeOf(car);
            float carHalfLength = size.x, carHalfWidth = size.y;
            float free = ahead - carHalfLength - targetHalfLength - gap;   // road left before the safe gap
            if (free > lookAhead) return;
            float side = Mathf.Abs(Vector3.Dot(rel, right));
            if (side > carHalfWidth + targetHalfWidth + PathMargin) return; // not in its lane

            // The speed from which it can still stop in the road left.
            // (A metre in hand: iTS brakes a little behind the cap.)
            float limit = free <= 1f ? 0f : Mathf.Sqrt(2f * ComfortDeceleration * (free - 1f));
            if (limit < 0.6f) limit = 0f;
            car.PlayerSpeedLimit = limit;
            if (!limited.Contains(car)) limited.Add(car);
            scratch.Add(car);
        }
    }
}
