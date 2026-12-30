using System.Collections.Generic;
using UnityEngine;

// Read-only road graph built from the iTS lanes. Used for the GPS route and the taxi.
// Roads without traffic lanes (the south-west loop) are added as route-only lanes: the GPS marker and route use them, while
// everything that drives on the iTS lanes (taxi, intro mission cars) never sees them.
public sealed class RoadNetwork
{
    public sealed class Link
    {
        public int from, to;
        public TSLaneConnector source;
        public Vector3[] points;
        public float length;
    }

    public sealed class Lane
    {
        public TSLaneInfo source;
        public Vector3[] points;
        public float[] distance;   // distance from the lane start at each point
        public float length;
        public readonly List<Link> outgoing = new List<Link>();
        public readonly List<Link> incoming = new List<Link>();
        // Route-only: no iTS lane behind it (source is null); only the GPS route uses it.
        public bool routeOnly;
        // Links from this (iTS) lane onto route-only lanes, kept apart so lane-following code never takes them.
        public readonly List<Link> routeOnlyOutgoing = new List<Link>();
    }

    public struct RoadPoint
    {
        public int lane;
        public int index;
        public Vector3 position;
        public Vector3 direction;
        public float sqrDistance;
    }

    static RoadNetwork instance;
    public readonly List<Lane> lanes = new List<Lane>();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { instance = null; }

    public static RoadNetwork Instance
    {
        get
        {
            if (instance == null)
            {
                var manager = Object.FindFirstObjectByType<TSMainManager>();
                if (manager == null) return null;
                instance = new RoadNetwork(manager);
            }
            return instance;
        }
    }

    RoadNetwork(TSMainManager manager)
    {
        foreach (var source in manager.lanes)
        {
            var lane = new Lane { source = source };
            lane.points = Clean(source.points);
            lane.distance = Cumulative(lane.points, out lane.length);
            lanes.Add(lane);
        }
        for (int i = 0; i < manager.lanes.Length; i++)
        {
            foreach (var connector in manager.lanes[i].connectors)
            {
                if (connector.nextLane < 0 || connector.nextLane >= lanes.Count) continue;
                var link = new Link { from = i, to = connector.nextLane, source = connector, points = Clean(connector.points) };
                Cumulative(link.points, out link.length);
                lanes[i].outgoing.Add(link);
                lanes[link.to].incoming.Add(link);
            }
        }
        try { AddRouteOnlyRoads(); }
        catch (System.Exception e) { Debug.LogException(e); }
    }

    // ------------------------------------------------------------------ roads without traffic lanes

    struct ExtraRoad
    {
        public string collider;          // its road collider: the centre line is measured on it
        public Vector3[] rough;          // rough centre line (x, z), junction edge to junction edge
        public Vector3 junctionA, junctionB;
    }

    static readonly ExtraRoad[] ExtraRoads =
    {
        // South-west loop: from the junction west of Canal Side (-316, -557) south and round the corner east to the junction
        // at (-66, -714).
        new ExtraRoad
        {
            collider = "Col_polySurface831",
            rough = Bend(new Vector3(-316f, 0f, -573f), new Vector3(-316f, 0f, -625f), new Vector3(-316f, 0f, -713f), new Vector3(-205f, 0f, -713f), new Vector3(-87f, 0f, -713f)),
            junctionA = new Vector3(-316f, 28f, -557f),
            junctionB = new Vector3(-66f, 28f, -714f),
        },
    };

    // Straight, then a quadratic bend around the corner point, then straight.
    static Vector3[] Bend(Vector3 start, Vector3 bendIn, Vector3 corner, Vector3 bendOut, Vector3 end)
    {
        var list = new List<Vector3> { start };
        for (int i = 0; i <= 24; i++)
        {
            float t = i / 24f;
            list.Add((1f - t) * (1f - t) * bendIn + 2f * (1f - t) * t * corner + t * t * bendOut);
        }
        list.Add(end);
        return list.ToArray();
    }

    void AddRouteOnlyRoads()
    {
        int trafficLanes = lanes.Count;
        foreach (var road in ExtraRoads)
        {
            var centre = CentreLine(road);
            if (centre.Count < 2) continue;
            // Traffic keeps left: each direction 3 m left of the centre line.
            var forward = Offset(centre, 3f);
            centre.Reverse();
            var backward = Offset(centre, 3f);
            int f = AddRouteOnlyLane(forward), b = AddRouteOnlyLane(backward);
            Connect(trafficLanes, road.junctionA, f, true);
            Connect(trafficLanes, road.junctionB, f, false);
            Connect(trafficLanes, road.junctionB, b, true);
            Connect(trafficLanes, road.junctionA, b, false);
        }
    }

    // The rough line every 4 m, each point moved to the middle of the road surface across it (and onto its height).
    static List<Vector3> CentreLine(ExtraRoad road)
    {
        // A point every 4 m or less along the rough line (straight stretches included).
        var raw = new List<Vector3> { road.rough[0] };
        for (int i = 1; i < road.rough.Length; i++)
        {
            Vector3 a = road.rough[i - 1], b = road.rough[i];
            int steps = Mathf.Max(1, Mathf.CeilToInt(Vector3.Distance(a, b) / 4f));
            for (int k = 1; k <= steps; k++) raw.Add(Vector3.Lerp(a, b, k / (float)steps));
        }
        var go = GameObject.Find(road.collider);
        var collider = go != null ? go.GetComponent<Collider>() : null;
        var result = new List<Vector3>(raw.Count);
        for (int i = 0; i < raw.Count; i++)
        {
            Vector3 p = raw[i];
            p.y = 28f;
            if (collider != null)
            {
                Vector3 dir = raw[Mathf.Min(i + 1, raw.Count - 1)] - raw[Mathf.Max(i - 1, 0)];
                dir.y = 0f;
                Vector3 across = new Vector3(-dir.z, 0f, dir.x).normalized;
                float min = float.MaxValue, max = float.MinValue, height = 0f;
                int hits = 0;
                for (float s = -16f; s <= 16f; s += 0.5f)
                {
                    Vector3 o = raw[i] + across * s;
                    if (!collider.Raycast(new Ray(new Vector3(o.x, 80f, o.z), Vector3.down), out RaycastHit hit, 120f)) continue;
                    min = Mathf.Min(min, s);
                    max = Mathf.Max(max, s);
                    height += hit.point.y;
                    hits++;
                }
                if (hits > 0)
                {
                    p = raw[i] + across * ((min + max) * 0.5f);
                    p.y = height / hits;
                }
            }
            result.Add(p);
        }
        return result;
    }

    static Vector3[] Offset(List<Vector3> line, float left)
    {
        var result = new Vector3[line.Count];
        for (int i = 0; i < line.Count; i++)
        {
            Vector3 dir = line[Mathf.Min(i + 1, line.Count - 1)] - line[Mathf.Max(i - 1, 0)];
            dir.y = 0f;
            dir.Normalize();
            result[i] = line[i] + new Vector3(-dir.z, 0f, dir.x) * left;
        }
        return result;
    }

    int AddRouteOnlyLane(Vector3[] points)
    {
        var lane = new Lane { points = points, routeOnly = true };
        lane.distance = Cumulative(lane.points, out lane.length);
        lanes.Add(lane);
        return lanes.Count - 1;
    }

    // Joins a route-only lane to the iTS lanes at a junction: atStart = the lanes arriving at the junction lead into it;
    // otherwise it leads into the lanes leaving the junction. Through the junction's middle.
    void Connect(int trafficLanes, Vector3 junction, int lane, bool atStart)
    {
        const float radius = 32f;
        var extra = lanes[lane];
        for (int i = 0; i < trafficLanes; i++)
        {
            var pts = lanes[i].points;
            if (pts.Length < 2) continue;
            if (atStart)
            {
                Vector3 end = pts[pts.Length - 1];
                if (Flat(end - junction) > radius) continue;
                var link = new Link { from = i, to = lane, points = new[] { end, Middle(junction, end, extra.points[0]), extra.points[0] } };
                Cumulative(link.points, out link.length);
                lanes[i].routeOnlyOutgoing.Add(link);
                extra.incoming.Add(link);
            }
            else
            {
                Vector3 start = pts[0];
                if (Flat(start - junction) > radius) continue;
                Vector3 last = extra.points[extra.points.Length - 1];
                var link = new Link { from = lane, to = i, points = new[] { last, Middle(junction, last, start), start } };
                Cumulative(link.points, out link.length);
                extra.outgoing.Add(link);   // (not in the iTS lane's incoming: the taxi walks those backwards)
            }
        }
    }

    static float Flat(Vector3 v) { v.y = 0f; return v.magnitude; }
    static Vector3 Middle(Vector3 junction, Vector3 a, Vector3 b) => new Vector3(junction.x, (a.y + b.y) * 0.5f, junction.z);

    static Vector3[] Clean(TSPoints[] source)
    {
        var result = new List<Vector3>(source.Length);
        foreach (var p in source)
        {
            if (result.Count == 0 || (result[result.Count - 1] - p.point).sqrMagnitude > 0.01f) result.Add(p.point);
        }
        return result.ToArray();
    }

    static float[] Cumulative(Vector3[] points, out float total)
    {
        var d = new float[points.Length];
        for (int i = 1; i < points.Length; i++) d[i] = d[i - 1] + Vector3.Distance(points[i - 1], points[i]);
        total = points.Length > 0 ? d[points.Length - 1] : 0f;
        return d;
    }

    // Height counts extra so a point under a bridge does not snap onto the deck above.
    static float ScoredSqrDistance(Vector3 a, Vector3 b)
    {
        float dx = a.x - b.x, dy = (a.y - b.y) * 3f, dz = a.z - b.z;
        return dx * dx + dy * dy + dz * dz;
    }

    public bool TryFindNearest(Vector3 position, out RoadPoint result) => TryFindNearest(position, out result, false);

    // IncludeRouteOnly: roads without traffic lanes count too (the GPS marker).
    public bool TryFindNearest(Vector3 position, out RoadPoint result, bool includeRouteOnly)
    {
        result = default;
        float best = float.MaxValue;
        bool found = false;
        for (int l = 0; l < lanes.Count; l++)
        {
            var pts = lanes[l].points;
            if (lanes[l].length < 10f || (lanes[l].routeOnly && !includeRouteOnly)) continue;
            for (int i = 0; i < pts.Length; i++)
            {
                float d = ScoredSqrDistance(pts[i], position);
                if (d < best)
                {
                    best = d;
                    result = MakePoint(l, i, d);
                    found = true;
                }
            }
        }
        return found;
    }

    RoadPoint MakePoint(int lane, int index, float sqrDistance)
    {
        var pts = lanes[lane].points;
        int a = Mathf.Max(0, index - 1), b = Mathf.Min(pts.Length - 1, index + 1);
        Vector3 dir = pts[b] - pts[a];
        dir.y = 0f;
        return new RoadPoint { lane = lane, index = index, position = pts[index], direction = dir.normalized, sqrDistance = sqrDistance };
    }

    const float BothDirections = 22f;

    // Nearest point on every lane within radius of the position (both travel directions of a road).
    List<RoadPoint> Candidates(Vector3 position, float radius, bool includeRouteOnly = false)
    {
        var list = new List<RoadPoint>();
        float limit = radius * radius;
        for (int l = 0; l < lanes.Count; l++)
        {
            if (lanes[l].length < 10f || (lanes[l].routeOnly && !includeRouteOnly)) continue;
            var pts = lanes[l].points;
            float best = float.MaxValue;
            int bestIndex = -1;
            for (int i = 0; i < pts.Length; i++)
            {
                float d = ScoredSqrDistance(pts[i], position);
                if (d < best) { best = d; bestIndex = i; }
            }
            if (bestIndex >= 0 && best <= limit) list.Add(MakePoint(l, bestIndex, best));
        }
        if (list.Count == 0 && TryFindNearest(position, out RoadPoint nearest, includeRouteOnly))
        {
            // Off the roads: every lane about as near as the nearest one, so both travel directions of that road count (with
            // only one, the way there could be a loop round the block just to arrive from the other side).
            float far = Mathf.Sqrt(nearest.sqrDistance) + BothDirections;
            if (far > radius) list = Candidates(position, far, includeRouteOnly);
            if (list.Count == 0) list.Add(nearest);
        }
        return list;
    }

    // Shortest drivable route that respects lane directions. Output is spaced about every spacing metres. A route of points
    // only (GPS line, camera runs), so roads without traffic lanes are used too.
    public bool TryFindRoute(Vector3 from, Vector3 to, List<Vector3> output, float spacing = 4f)
    {
        output.Clear();
        var starts = Candidates(from, 24f, true);
        var ends = Candidates(to, 24f, true);
        if (starts.Count == 0 || ends.Count == 0) return false;
        return FindRoute(starts, ends, output, spacing, null, true);
    }

    // Route between two exact road points, for a car that is already on a lane.
    public bool TryFindRoute(RoadPoint from, RoadPoint to, List<Vector3> output, List<Link> linksUsed, float spacing = 4f)
    {
        output.Clear();
        linksUsed.Clear();
        return FindRoute(new List<RoadPoint> { from }, new List<RoadPoint> { to }, output, spacing, linksUsed);
    }

    bool FindRoute(List<RoadPoint> starts, List<RoadPoint> ends, List<Vector3> output, float spacing, List<Link> linksUsed = null, bool routeOnlyRoads = false)
    {
        int n = lanes.Count;
        var entryCost = new float[n];       // cost to reach the start of a lane
        var exitCost = new float[n];        // cost to reach the end of a lane
        var viaLink = new Link[n];
        var startIndex = new int[n];
        var done = new bool[n];
        for (int i = 0; i < n; i++) { entryCost[i] = float.MaxValue; exitCost[i] = float.MaxValue; startIndex[i] = -1; }

        foreach (var s in starts)
        {
            exitCost[s.lane] = lanes[s.lane].length - lanes[s.lane].distance[s.index];
            startIndex[s.lane] = s.index;
        }

        for (int step = 0; step < n; step++)
        {
            int current = -1;
            float best = float.MaxValue;
            for (int i = 0; i < n; i++)
            {
                if (!done[i] && exitCost[i] < best) { best = exitCost[i]; current = i; }
            }
            if (current < 0) break;
            done[current] = true;
            var outgoing = lanes[current].outgoing;
            var extra = routeOnlyRoads ? lanes[current].routeOnlyOutgoing : null;
            int count = outgoing.Count + (extra != null ? extra.Count : 0);
            for (int o = 0; o < count; o++)
            {
                var link = o < outgoing.Count ? outgoing[o] : extra[o - outgoing.Count];
                float entry = exitCost[current] + link.length;
                if (entry < entryCost[link.to])
                {
                    entryCost[link.to] = entry;
                    viaLink[link.to] = link;
                    float exit = entry + lanes[link.to].length;
                    if (exit < exitCost[link.to]) { exitCost[link.to] = exit; if (!done[link.to]) startIndex[link.to] = -1; }
                }
            }
        }

        float bestTotal = float.MaxValue;
        RoadPoint bestEnd = default;
        bool sameLane = false;
        foreach (var e in ends)
        {
            float along = lanes[e.lane].distance[e.index];
            if (startIndex[e.lane] >= 0 && startIndex[e.lane] <= e.index)
            {
                float direct = along - lanes[e.lane].distance[startIndex[e.lane]];
                if (direct < bestTotal) { bestTotal = direct; bestEnd = e; sameLane = true; }
            }
            if (entryCost[e.lane] < float.MaxValue && entryCost[e.lane] + along < bestTotal)
            {
                bestTotal = entryCost[e.lane] + along;
                bestEnd = e;
                sameLane = false;
            }
        }
        if (bestTotal == float.MaxValue) return false;

        var raw = new List<Vector3>();
        if (sameLane)
        {
            AppendRange(raw, lanes[bestEnd.lane].points, startIndex[bestEnd.lane], bestEnd.index);
        }
        else
        {
            var chain = new List<Link>();
            int lane = bestEnd.lane;
            while (viaLink[lane] != null && chain.Count <= n)
            {
                chain.Add(viaLink[lane]);
                lane = viaLink[lane].from;
                if (startIndex[lane] >= 0) break;
            }
            chain.Reverse();
            linksUsed?.AddRange(chain);
            int first = startIndex[lane] >= 0 ? startIndex[lane] : 0;
            AppendRange(raw, lanes[lane].points, first, lanes[lane].points.Length - 1);
            for (int i = 0; i < chain.Count; i++)
            {
                raw.AddRange(chain[i].points);
                int nextLane = chain[i].to;
                int last = i == chain.Count - 1 ? bestEnd.index : lanes[nextLane].points.Length - 1;
                AppendRange(raw, lanes[nextLane].points, 0, last);
            }
        }
        Resample(raw, spacing, output);
        return output.Count >= 2;
    }

    static void AppendRange(List<Vector3> target, Vector3[] source, int from, int to)
    {
        for (int i = from; i <= to && i < source.Length; i++) target.Add(source[i]);
    }

    static void Resample(List<Vector3> raw, float spacing, List<Vector3> output)
    {
        if (raw.Count == 0) return;
        output.Add(raw[0]);
        Vector3 last = raw[0];
        for (int i = 1; i < raw.Count; i++)
        {
            if ((raw[i] - last).sqrMagnitude >= spacing * spacing)
            {
                output.Add(raw[i]);
                last = raw[i];
            }
        }
        if (raw[raw.Count - 1] != last) output.Add(raw[raw.Count - 1]);
    }

    // Best place for a car to pull over near a position: the lane next to the footpath on that side.
    public bool TryFindCurbStop(Vector3 position, out RoadPoint result)
    {
        if (!TryFindNearest(position, out result)) return false;
        Vector3 left = new Vector3(-result.direction.z, 0f, result.direction.x);
        float best = 0f;
        Vector3 origin = result.position;
        Vector3 forward = result.direction;
        foreach (var candidate in Candidates(position, 30f))
        {
            if (Vector3.Dot(candidate.direction, forward) < 0.85f) continue;
            float side = Vector3.Dot(candidate.position - origin, left);
            if (side > best && side <= 9f)
            {
                best = side;
                result = candidate;
            }
        }
        return true;
    }

    // Where a car already driving can join its lane: the point at least "ahead" metres further along.
    // False when the car isn't on a lane heading that way (inside a junction) or the lane ends too soon.
    public bool TryFindLaneAhead(Vector3 position, Vector3 forward, float ahead, out RoadPoint result)
    {
        result = default;
        float best = 49f;
        int bestLane = -1, bestIndex = -1;
        for (int l = 0; l < lanes.Count; l++)
        {
            if (lanes[l].length < 10f) continue;
            var pts = lanes[l].points;
            if (lanes[l].routeOnly) continue;
            for (int i = 0; i < pts.Length; i++)
            {
                float d = ScoredSqrDistance(pts[i], position);
                if (d < best && Vector3.Dot(MakePoint(l, i, d).direction, forward) > 0.7f)
                {
                    best = d;
                    bestLane = l;
                    bestIndex = i;
                }
            }
        }
        if (bestLane < 0) return false;
        var lane = lanes[bestLane];
        for (int i = bestIndex; i < lane.points.Length; i++)
        {
            if (lane.distance[i] - lane.distance[bestIndex] < ahead) continue;
            result = MakePoint(bestLane, i, best);
            return true;
        }
        return false;
    }

    // Traffic keeps left, so the curb is to the left of travel. Moves the path sideways toward it,
    // fading in over the first and last stretches so the car eases in and out of the curb.
    public static void OffsetToCurb(List<Vector3> path, float offset, float startBlend, float endBlend)
    {
        if (path.Count < 2) return;
        var distance = new float[path.Count];
        for (int i = 1; i < path.Count; i++) distance[i] = distance[i - 1] + Vector3.Distance(path[i - 1], path[i]);
        float total = distance[path.Count - 1];
        var moved = new Vector3[path.Count];
        for (int i = 0; i < path.Count; i++)
        {
            float start = startBlend > 0f ? Mathf.SmoothStep(1f, 0f, distance[i] / startBlend) : 0f;
            float end = endBlend > 0f ? Mathf.SmoothStep(1f, 0f, (total - distance[i]) / endBlend) : 0f;
            float weight = Mathf.Max(start, end);
            Vector3 dir = path[Mathf.Min(i + 1, path.Count - 1)] - path[Mathf.Max(i - 1, 0)];
            dir.y = 0f;
            dir.Normalize();
            moved[i] = path[i] + new Vector3(-dir.z, 0f, dir.x) * (offset * weight);
        }
        for (int i = 0; i < path.Count; i++) path[i] = moved[i];
    }

    // Path of roughly the given length that ends at the road point, walking lanes backwards.
    public List<Vector3> BuildApproachPath(RoadPoint end, float length, List<Link> linksUsed, out int firstLane)
    {
        linksUsed.Clear();
        var reversed = new List<Vector3>();
        float travelled = 0f;
        int lane = end.lane;
        int index = end.index;
        int guard = 0;
        while (travelled < length && guard++ < 64)
        {
            var pts = lanes[lane].points;
            for (int i = index; i >= 0; i--) reversed.Add(pts[i]);
            travelled += lanes[lane].distance[index];
            var incoming = lanes[lane].incoming;
            if (incoming.Count == 0) break;
            var link = incoming[Random.Range(0, incoming.Count)];
            for (int i = link.points.Length - 1; i >= 0; i--) reversed.Add(link.points[i]);
            travelled += link.length;
            linksUsed.Add(link);
            lane = link.from;
            index = lanes[lane].points.Length - 1;
        }
        firstLane = lane;
        linksUsed.Reverse();
        reversed.Reverse();
        return reversed;
    }

    // Path of roughly the given length that starts at the road point, following traffic direction.
    public List<Vector3> BuildDepartPath(RoadPoint start, float length, List<Link> linksUsed)
    {
        linksUsed.Clear();
        var path = new List<Vector3>();
        float travelled = 0f;
        int lane = start.lane;
        int index = start.index;
        int guard = 0;
        while (travelled < length && guard++ < 64)
        {
            var pts = lanes[lane].points;
            for (int i = index; i < pts.Length; i++) path.Add(pts[i]);
            travelled += lanes[lane].length - lanes[lane].distance[index];
            var outgoing = lanes[lane].outgoing;
            if (outgoing.Count == 0) break;
            var link = outgoing[Random.Range(0, outgoing.Count)];
            path.AddRange(link.points);
            travelled += link.length;
            linksUsed.Add(link);
            lane = link.to;
            index = 0;
        }
        return path;
    }
}
