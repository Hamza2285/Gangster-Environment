using System.Collections.Generic;
using UnityEngine;

namespace OpenworldCrime.Police
{
    /// <summary>
    /// Takes a cruiser into an area off the road network (<see cref="PoliceAccessAreas"/>: the airport and its causeway) when the
    /// suspect is there. <see cref="PoliceCarUnit"/> only routes along the traffic lanes and stops at the lane point nearest the
    /// suspect, so with him on the airport it waited on the coast road. Per cruiser (added by <see cref="PoliceFieldRules"/>,
    /// not a Singleton); runs after the unit at the areas' check interval:
    /// - Pursuing, searching or about to deploy, driver seated, suspect (or his last known position) in an area, and the car's
    ///   path not leading into that area: the path becomes the road route to the area's entry (or straight onto the entry route
    ///   when already near it / inside), the entry route, then the suspect.
    /// - Close to the suspect, or with the path already leading into the area, the unit's own driving is left alone.
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(110)]
    public class PoliceCarAreaAccess : MonoBehaviour
    {
        private const float PathSpacing = 4f;

        private PoliceCarUnit unit;
        private ChaseDriver chase;
        private PoliceAccessAreas config;
        private readonly List<Vector3> path = new List<Vector3>(160);
        private readonly List<Vector3> roadLeg = new List<Vector3>(128);
        private float nextCheck;

        /// <summary>Times this cruiser was sent into an area (QA counter).</summary>
        public int Redirects { get; private set; }

        public void Initialise(PoliceAccessAreas areas)
        {
            config = areas;
            unit = GetComponent<PoliceCarUnit>();
            chase = GetComponent<ChaseDriver>();
            enabled = config != null && unit != null;
        }

        private void Update()
        {
            if (Time.time < nextCheck) return;
            nextCheck = Time.time + config.CheckInterval;
            WantedManager wanted = WantedManager.Instance;
            if (wanted == null || unit.IsAmbient || !unit.enabled) return;
            PoliceCarUnit.UnitState state = unit.State;
            if (state != PoliceCarUnit.UnitState.Pursue && state != PoliceCarUnit.UnitState.Search && state != PoliceCarUnit.UnitState.Deployed) return;
            if (unit.Crew != null && !unit.Crew.IsOccupied(PoliceCarCrew.DriverSeat)) return; // crew out: the car waits
            if (chase == null && !TryGetComponent(out chase)) return; // the chase driver is added when the car is put on the road

            Vector3 target = state == PoliceCarUnit.UnitState.Pursue && wanted.PlayerTarget != null ? wanted.PlayerTarget.position : wanted.LastKnownPosition;
            PoliceAccessAreas.Area area = config.Find(target);
            if (area == null) return;
            Vector3 position = transform.position;
            if (FlatDistance(position, target) <= config.ArriveDistance) return;
            if (chase.RemainingOnPath > 1f && area.Contains(chase.LastPathPoint)) return; // its own path already goes in

            if (!BuildPath(area, position, target)) return;
            chase.SetPath(path);
            if (chase.Stopped) chase.SetStopped(false);
            Redirects++;
        }

        private bool BuildPath(PoliceAccessAreas.Area area, Vector3 from, Vector3 target)
        {
            Vector3[] route = area.entryRoute;
            path.Clear();
            path.Add(from);
            int next;
            float distance = DistanceToRoute(route, from, out int segment);
            if (distance <= config.JoinDistance) next = segment + 1;          // on or beside the entry route: carry on along it
            else if (area.Contains(from)) next = route.Length;                 // already inside: straight on
            else
            {
                // Over the roads to the start of the entry route.
                RoadNetwork network = RoadNetwork.Instance;
                if (network == null || !network.TryFindRoute(from + transform.forward * 6f, route[0], roadLeg)) return false;
                for (int i = 0; i < roadLeg.Count; i++) AddDense(roadLeg[i]);
                next = 0;
            }
            for (int i = next; i < route.Length; i++) AddDense(route[i]);
            AddDense(target);
            return path.Count > 1;
        }

        // Points every Path Spacing metres, like the unit's own lane routes.
        private void AddDense(Vector3 point)
        {
            Vector3 last = path[path.Count - 1];
            float length = Vector3.Distance(last, point);
            int steps = Mathf.CeilToInt(length / PathSpacing);
            for (int i = 1; i <= steps; i++) path.Add(Vector3.Lerp(last, point, (float)i / steps));
        }

        // Flat distance to the route's polyline; segment = index of the segment's first point (the last point for a single one).
        private static float DistanceToRoute(Vector3[] route, Vector3 point, out int segment)
        {
            segment = 0;
            float best = FlatDistance(route[0], point);
            for (int i = 0; i + 1 < route.Length; i++)
            {
                Vector2 a = Flat(route[i]), b = Flat(route[i + 1]), p = Flat(point);
                Vector2 ab = b - a;
                float t = ab.sqrMagnitude > 0.001f ? Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude) : 0f;
                float d = Vector2.Distance(p, a + ab * t);
                if (d < best)
                {
                    best = d;
                    segment = t >= 1f ? i + 1 : i;
                }
            }
            return best;
        }

        private static Vector2 Flat(Vector3 v) => new Vector2(v.x, v.z);

        private static float FlatDistance(Vector3 a, Vector3 b) => Vector2.Distance(Flat(a), Flat(b));
    }
}
