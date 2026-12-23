using System;
using System.Collections.Generic;
using UnityEngine;

// Holds the destination marker, keeps a GPS route to it and draws the guide line on the road.
public class WaypointSystem : MonoBehaviour
{
    public static WaypointSystem Instance { get; private set; }

    [Header("Road guide arrows")]
    public Color arrowColor = new Color(0.15f, 0.95f, 0.3f, 1f);
    public float arrowWidth = 2.6f;
    [Tooltip("Metres from one arrow to the next.")]
    public float arrowSpacing = 3.5f;
    public float lineLift = 0.22f;
    public int maxVisiblePoints = 90;

    [Header("Marker beam")]
    public Material beamMaterial;
    public float beamHeight = 90f;

    [Header("Routing")]
    public float rerouteDistance = 35f;
    public float arriveDistance = 14f;
    public float updateInterval = 0.25f;

    public bool HasMarker { get; private set; }
    /// <summary>A mission holds the marker: it stays exactly where the mission put it, is not cleared on arrival and cannot be
    /// moved or removed from the map until the mission lets go (Unpin).</summary>
    public bool Pinned { get; private set; }
    public Vector3 MarkerPosition { get; private set; }
    public IReadOnlyList<Vector3> Route => route;
    public int RouteIndex { get; private set; }
    public event Action RouteChanged;

    readonly List<Vector3> route = new List<Vector3>();
    readonly List<Vector3> otherWay = new List<Vector3>();
    readonly List<float> toEnd = new List<float>();   // metres from each route point to the end of the route
    float closest = float.MaxValue;                   // fewest metres to go since the route was worked out
    Vector3 routedFrom;
    float nextReroute;
    LineRenderer line;
    Material arrowMaterial;
    GameObject beam;
    MeshRenderer beamView;
    float nextUpdate;
    Vector3[] linePoints = new Vector3[0];
    bool flyingRoute;   // the route was worked out in the air: straight there, on the minimap only

    void Awake()
    {
        Instance = this;

        var lineObject = new GameObject("Road Guide Line");
        lineObject.transform.SetParent(transform, false);
        lineObject.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
        line = lineObject.AddComponent<LineRenderer>();
        line.alignment = LineAlignment.TransformZ;
        line.useWorldSpace = true;
        line.widthMultiplier = arrowWidth;
        line.numCornerVertices = 2;
        line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        line.receiveShadows = false;
        line.textureMode = LineTextureMode.Tile;
        line.textureScale = new Vector2(1f / arrowSpacing, 1f);
        // The beam's material is already transparent, which the gaps between arrows need.
        arrowMaterial = new Material(beamMaterial);
        arrowMaterial.SetTexture("_BaseMap", MakeArrowTexture());
        arrowMaterial.SetColor("_BaseColor", arrowColor);
        line.sharedMaterial = arrowMaterial;
        line.positionCount = 0;

        beam = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        beam.name = "Marker Beam";
        Destroy(beam.GetComponent<Collider>());
        beam.transform.SetParent(transform, false);
        beam.transform.localScale = new Vector3(2.2f, beamHeight * 0.5f, 2.2f);
        var beamRenderer = beamView = beam.GetComponent<MeshRenderer>();
        beamRenderer.sharedMaterial = beamMaterial;
        beamRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        beam.SetActive(false);
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    /// <summary>A mission's destination: exactly this spot (not snapped to the road), kept until Unpin.</summary>
    public void Pin(Vector3 world)
    {
        Pinned = true;
        Place(world);
    }

    /// <summary>Pin for every frame: pins again only when the place has moved by this much (or nothing is pinned).</summary>
    public void KeepPinned(Vector3 world, float moved = 6f)
    {
        if (Pinned && HasMarker && Horizontal(world - MarkerPosition) < moved) return;
        Pin(world);
    }

    public void Unpin()
    {
        if (!Pinned) return;
        Pinned = false;
        ClearMarker();
    }

    // Snaps to the nearest road, like a GPS destination.
    // Farther than this (m) from any road (the airport, the beach), the marker stays where it was put instead of jumping to the
    // nearest street; the route then runs as far as the roads go and straight on to it.
    const float OffRoadDistance = 40f;

    public bool SetMarker(Vector3 world)
    {
        if (Pinned) { MissionHoldsMarker(); return false; }
        var network = RoadNetwork.Instance;
        if (network == null) return false;
        var tap = new Vector3(world.x, 28f, world.z);
        bool onRoad = network.TryFindNearest(tap, out RoadNetwork.RoadPoint point, true);
        Vector3 flat = onRoad ? point.position - tap : Vector3.zero;
        flat.y = 0f;
        Place(onRoad && flat.magnitude <= OffRoadDistance ? point.position : GroundAt(world));
        return true;
    }

    void Place(Vector3 at)
    {
        MarkerPosition = at;
        HasMarker = true;
        beam.transform.position = at + Vector3.up * beamHeight * 0.5f;
        beam.SetActive(true);
        Recalculate();
    }

    static void MissionHoldsMarker()
    {
        if (GameMapUI.Instance != null) GameMapUI.Instance.ShowMessage("Finish the mission first", 3f, "GPS");
    }

    // The ground under a map point: the highest still surface below 200 m (cars and people are left out), or road height.
    static Vector3 GroundAt(Vector3 world)
    {
        float ground = float.NegativeInfinity;
        foreach (var hit in Physics.RaycastAll(new Vector3(world.x, 200f, world.z), Vector3.down, 400f, ~0, QueryTriggerInteraction.Ignore))
            if (hit.rigidbody == null) ground = Mathf.Max(ground, hit.point.y);
        return new Vector3(world.x, float.IsNegativeInfinity(ground) ? 28f : ground, world.z);
    }

    public void ClearMarker()
    {
        if (Pinned) { MissionHoldsMarker(); return; }
        HasMarker = false;
        route.Clear();
        toEnd.Clear();
        RouteIndex = 0;
        line.positionCount = 0;
        beam.SetActive(false);
        RouteChanged?.Invoke();
    }

    // Shows a route somebody else worked out (the taxi's trip).
    public void UseRoute(List<Vector3> newRoute)
    {
        route.Clear();
        route.AddRange(newRoute);
        ShowNewRoute();
    }

    /// <summary>Out of the taxi: the marker was for the trip, unless a mission holds it (then the way goes on from here).</summary>
    public void EndTrip()
    {
        if (Pinned) Recalculate(); else ClearMarker();
    }

    void Recalculate()
    {
        var player = GamePlayer.Current;
        var network = RoadNetwork.Instance;
        if (player == null || network == null || !HasMarker) return;
        Vector3 from = routedFrom = player.transform.position;
        nextReroute = Time.time + 0.6f;
        // In a helicopter or a plane: no road arrows (they would lead up the side of a building to a roof), just the straight
        // way there on the minimap.
        flyingRoute = Flying(player);
        if (flyingRoute)
        {
            route.Clear();
            route.Add(from);
            route.Add(MarkerPosition);
            ShowNewRoute();
            return;
        }
        bool level = Mathf.Abs(from.y - MarkerPosition.y) < 6f;   // (not from a helicopter or up to a roof)
        // The pier, the airport: the roads end where the way there begins.
        OffRoadWay wayIn = null, wayOut = null;
        if (level)
            foreach (var way in OffRoadWays)
                if (way.Leads(MarkerPosition)) wayIn = way;
                else if (way.IsOn(from) && network.TryFindNearest(from, out RoadNetwork.RoadPoint road, true) && Horizontal(road.position - from) > 30f) wayOut = way;
        // Just beside it, on the way to it already, or no road between: no roads.
        bool straight = level && (wayIn != null && wayIn.IsOn(from) || Horizontal(from - MarkerPosition) < StraightDistance && ClearWay(from, MarkerPosition));
        if (!straight && !RouteOnRoads(network, player, wayOut != null ? wayOut.points[0] : from, wayIn != null ? wayIn.points[0] : MarkerPosition))
        {
            route.Clear();
            straight = level;
        }
        if (straight)
        {
            route.Clear();
            route.Add(from);
            AddStraight(MarkerPosition);
            ShowNewRoute();
            return;
        }
        LeadIn(from, wayOut);
        // Off-road marker: the roads end near it, the last stretch goes straight to it.
        if (route.Count > 0)
        {
            Vector3 end = route[route.Count - 1] - MarkerPosition;
            // Up on a roof (the helipad on the tower): the arrows stop in the street below, not climb the wall.
            bool high = end.y < -6f;
            end.y = 0f;
            if (end.magnitude > 3f && !high)
            {
                // Already past the end of the roads (on the beach): no way back to the road, straight on.
                if (wayIn == null && wayOut == null && end.magnitude > OffRoadDistance && Horizontal(from - MarkerPosition) < end.magnitude)
                {
                    route.Clear();
                    route.Add(from);
                }
                AddStraight(MarkerPosition);
            }
        }
        ShowNewRoute();
    }

    // From where he stands to where the route starts on the road, so the arrows begin at him (when he can walk or drive there).
    void LeadIn(Vector3 from, OffRoadWay way)
    {
        if (route.Count == 0) return;
        Vector3 start = route[0];
        float gap = Horizontal(start - from);
        leadIn.Clear();
        leadIn.Add(from);
        if (way != null)
        {
            // Back along the way to the road.
            for (int i = NextOnWay(way.points, from); i >= 0; i--)
                if (i == 0 || !way.Behind(i, from)) AddSteps(leadIn, way.points[i]);
        }
        else if (gap < 5f || gap > 90f || Mathf.Abs(start.y - from.y) > 4f || !ClearWay(from, start)) return;
        AddSteps(leadIn, start);
        leadIn.RemoveAt(leadIn.Count - 1);
        route.InsertRange(0, leadIn);
    }

    readonly List<Vector3> leadIn = new List<Vector3>();

    void ShowNewRoute()
    {
        toEnd.Clear();
        for (int i = 0; i < route.Count; i++) toEnd.Add(0f);
        for (int i = route.Count - 2; i >= 0; i--) toEnd[i] = toEnd[i + 1] + Vector3.Distance(route[i], route[i + 1]);
        closest = float.MaxValue;
        RouteIndex = 0;
        RefreshLine();
        RouteChanged?.Invoke();
    }

    const float StraightDistance = 30f;
    // This many metres farther from the destination than he already was (he passed it, or went back): new arrows from where he is.
    const float LeaveDistance = 7f;

    // The way along the roads. The roads know one direction per lane: a few steps past the destination that could mean once
    // round the block. Then the way back along the same road is taken (always on foot; close by in a car).
    bool RouteOnRoads(RoadNetwork network, IGamePlayer player, Vector3 from, Vector3 to)
    {
        bool found = network.TryFindRoute(from, to, route);
        float length = found ? Length(route) : float.MaxValue;
        float direct = Horizontal(from - to);
        if (length < direct * 1.5f + 30f) return true;
        if (riddenBy != player.transform) { riddenBy = player.transform; vehicles = riddenBy.GetComponent<OpenworldCrime.Player.PlayerVehicleInteraction>(); }
        bool driving = vehicles != null && vehicles.IsInVehicle;
        if (found && driving && direct > 150f) return true;
        if (!network.TryFindRoute(to, from, otherWay)) return found;
        if (Length(otherWay) > (driving ? length - 100f : length * 0.8f)) return found;
        route.Clear();
        for (int i = otherWay.Count - 1; i >= 0; i--) route.Add(otherWay[i]);
        return true;
    }

    Transform riddenBy;
    OpenworldCrime.Player.PlayerVehicleInteraction vehicles;

    bool Flying(IGamePlayer player)
    {
        if (riddenBy != player.transform) { riddenBy = player.transform; vehicles = riddenBy.GetComponent<OpenworldCrime.Player.PlayerVehicleInteraction>(); }
        return vehicles != null && vehicles.IsInVehicle && vehicles.CurrentVehicle is OpenworldCrime.Vehicles.IFlyingVehicle;
    }

    static float Length(List<Vector3> path)
    {
        float length = 0f;
        for (int i = 1; i < path.Count; i++) length += Vector3.Distance(path[i - 1], path[i]);
        return length;
    }

    static readonly RaycastHit[] hits = new RaycastHit[24];

    // People and cars are no obstacle (and no ground).
    static bool Still(RaycastHit hit) => hit.rigidbody == null && !(hit.collider is CapsuleCollider) && !(hit.collider is CharacterController);

    static bool ClearWay(Vector3 a, Vector3 b)
    {
        a.y += 1f;
        b.y += 1f;
        Vector3 d = b - a;
        int count = Physics.RaycastNonAlloc(a, d.normalized, hits, d.magnitude, ~(1 << 2), QueryTriggerInteraction.Ignore);
        for (int i = 0; i < count; i++) if (Still(hits[i])) return false;
        return true;
    }

    // The arrows lie on the ground there (kerbs, slopes), not in it.
    static Vector3 OnGround(Vector3 p)
    {
        int count = Physics.RaycastNonAlloc(p + Vector3.up * 2.5f, Vector3.down, hits, 6f, ~(1 << 2), QueryTriggerInteraction.Ignore);
        float best = float.MaxValue;
        for (int i = 0; i < count; i++)
            if (hits[i].distance < best && Still(hits[i])) { best = hits[i].distance; p.y = hits[i].point.y; }
        return p;
    }

    // The stretch without a road in short steps, as the road part has them: the guide line follows the player along it (as one
    // long step, he was "off the route" in the middle of it and was sent back round the block).
    void AddStraight(Vector3 to)
    {
        foreach (var way in OffRoadWays)
        {
            Vector3 from = route[route.Count - 1];
            if (!way.Leads(to) || way.Leads(from)) continue;
            for (int i = NextOnWay(way.points, from); i < way.points.Length; i++) AddSteps(route, way.points[i]);
            break;
        }
        AddSteps(route, to);
    }

    // A way off the roads where straight on would be across the water: from the road to the area it leads to.
    class OffRoadWay
    {
        public Vector3[] points;
        public Rect area;   // x, z
        public bool Leads(Vector3 to) => area.Contains(new Vector2(to.x, to.z));
        // In the area, or on (right beside) the way to it.
        public bool IsOn(Vector3 p)
        {
            if (Leads(p)) return true;
            for (int i = 1; i < points.Length; i++)
            {
                Vector3 a = points[i - 1], d = points[i] - a, e = p - a;
                d.y = e.y = 0f;
                if (Horizontal(e - d * Mathf.Clamp01(Vector3.Dot(e, d) / d.sqrMagnitude)) < 20f) return true;
            }
            return false;
        }
        // Going back to the road from here, this point is already behind him.
        public bool Behind(int i, Vector3 p) => Vector3.Dot(points[i - 1] - points[i], p - points[i]) > 0f;
    }

    static readonly OffRoadWay[] OffRoadWays =
    {
        // The port: over the sand onto the pier, past its building and along the jetty to the boat.
        new OffRoadWay
        {
            area = Rect.MinMaxRect(-260f, -860f, -235f, -838f),
            points = new[]
            {
                new Vector3(-223f, 28f, -713f), new Vector3(-237f, 28f, -740f), new Vector3(-252f, 28f, -769f), new Vector3(-263f, 28f, -796f),
                new Vector3(-270f, 28f, -816f), new Vector3(-271f, 28f, -826f), new Vector3(-262f, 28f, -842f), new Vector3(-247f, 28f, -848f),
            },
        },
        // The airport: over the bridge.
        new OffRoadWay
        {
            area = Rect.MinMaxRect(-2000f, -1000f, -455f, 1000f),
            points = new[] { new Vector3(-320f, 28f, -134f), new Vector3(-338f, 28f, -134f), new Vector3(-458f, 28f, -134f) },
        },
    };

    // The point of the way to go to next from here: the nearest one, or the one after it when that is already behind him.
    static int NextOnWay(Vector3[] way, Vector3 from)
    {
        int nearest = 0;
        for (int i = 1; i < way.Length; i++) if (Horizontal(way[i] - from) < Horizontal(way[nearest] - from)) nearest = i;
        if (nearest + 1 < way.Length && Vector3.Dot(way[nearest + 1] - way[nearest], from - way[nearest]) > 0f) nearest++;
        return nearest;
    }

    static void AddSteps(List<Vector3> path, Vector3 to)
    {
        Vector3 from = path[path.Count - 1];
        int steps = Mathf.Max(1, Mathf.CeilToInt(Vector3.Distance(from, to) / 4f));
        for (int i = 1; i <= steps; i++) path.Add(OnGround(Vector3.Lerp(from, to, i / (float)steps)));
    }

    // Seen from inside, the beam would tint the whole screen: not drawn while the camera is in (or right at) it.
    void LateUpdate()
    {
        if (!HasMarker || beamView == null) return;
        var view = Camera.main;
        if (view == null)
            foreach (var c in Camera.allCameras) if (c.targetTexture == null) { view = c; break; }
        bool show = view == null || Horizontal(view.transform.position - MarkerPosition) > 3.5f;
        if (beamView.enabled != show) beamView.enabled = show;
    }

    void Update()
    {
        if (!HasMarker || Time.time < nextUpdate) return;
        nextUpdate = Time.time + updateInterval;

        var player = GamePlayer.Current;
        if (player == null) return;
        Vector3 position = player.transform.position;
        // In the taxi the trip owns the route: only follow along it.
        bool riding = !player.ControlEnabled;

        if (!Pinned && !riding && Horizontal(position - MarkerPosition) < arriveDistance)
        {
            ClearMarker();
            GameMapUI.Instance?.ShowMessage("You have reached your destination", 3.5f, "GPS");
            return;
        }
        // A new way only once he has moved on from where the last one was worked out (a moment later when there was none).
        bool mayReroute = !riding && Time.time >= nextReroute && (Horizontal(position - routedFrom) > 4f || Time.time >= nextReroute + 4f);
        // Into or out of a helicopter: the other kind of route at once.
        if (!riding && Flying(player) != flyingRoute) { Recalculate(); return; }
        if (route.Count < 2)
        {
            if (mayReroute) Recalculate();
            return;
        }

        // Move along the route as the player does; look only a short way ahead.
        float best = float.MaxValue;
        int bestIndex = RouteIndex;
        int end = Mathf.Min(route.Count, RouteIndex + 60);
        for (int i = RouteIndex; i < end; i++)
        {
            float d = Horizontal(route[i] - position);
            if (d < best) { best = d; bestIndex = i; }
        }
        // Off the route; or he was there (or nearly) and went away again: the arrows come back and lead him from where he is.
        float left = best + toEnd[bestIndex];
        closest = Mathf.Min(closest, left);
        if (best > rerouteDistance || left > closest + LeaveDistance)
        {
            if (mayReroute) { Recalculate(); return; }
            if (best > rerouteDistance) return;
        }
        if (bestIndex != RouteIndex)
        {
            RouteIndex = bestIndex;
            RefreshLine();
            RouteChanged?.Invoke();
        }
    }

    static float Horizontal(Vector3 v)
    {
        v.y = 0f;
        return v.magnitude;
    }

    void RefreshLine()
    {
        int count = Mathf.Min(route.Count - RouteIndex, maxVisiblePoints);
        if (count < 2 || flyingRoute)
        {
            line.positionCount = 0;
            return;
        }
        if (linePoints.Length != count) linePoints = new Vector3[count];
        for (int i = 0; i < count; i++) linePoints[i] = route[RouteIndex + i] + Vector3.up * lineLift;
        line.positionCount = count;
        line.SetPositions(linePoints);

        // The line gets shorter from its start as the player advances; this keeps the arrows painted in place.
        float passed = toEnd[0] - toEnd[RouteIndex];
        arrowMaterial.SetTextureOffset("_BaseMap", new Vector2(passed / arrowSpacing, 0f));
    }

    // One arrow pointing along +U, repeated down the line.
    static Texture2D MakeArrowTexture()
    {
        const int size = 64;
        var texture = new Texture2D(size, size, TextureFormat.RGBA32, true);
        texture.wrapModeU = TextureWrapMode.Repeat;
        texture.wrapModeV = TextureWrapMode.Clamp;
        texture.filterMode = FilterMode.Trilinear;
        var pixels = new Color32[size * size];
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float u = (x + 0.5f) / size;
                float across = Mathf.Abs((y + 0.5f) / size - 0.5f) * 2f;
                float swept = u + across * 0.45f;
                bool arrow = across < 0.9f && swept > 0.45f && swept < 0.9f;
                pixels[y * size + x] = new Color32(255, 255, 255, (byte)(arrow ? 255 : 0));
            }
        }
        texture.SetPixels32(pixels);
        texture.Apply(true);
        return texture;
    }
}
