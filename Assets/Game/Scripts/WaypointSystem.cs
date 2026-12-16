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
    LineRenderer line;
    Material arrowMaterial;
    GameObject beam;
    MeshRenderer beamView;
    float nextUpdate;
    Vector3[] linePoints = new Vector3[0];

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
        RouteIndex = 0;
        RefreshLine();
        RouteChanged?.Invoke();
    }

    void Recalculate()
    {
        var player = GamePlayer.Current;
        var network = RoadNetwork.Instance;
        if (player == null || network == null || !HasMarker) return;
        if (!network.TryFindRoute(player.transform.position, MarkerPosition, route))
        {
            route.Clear();
        }
        // Off-road marker: the roads end near it, the last stretch goes straight to it.
        if (route.Count > 0)
        {
            Vector3 end = route[route.Count - 1] - MarkerPosition;
            end.y = 0f;
            if (end.magnitude > 3f) route.Add(MarkerPosition);
        }
        RouteIndex = 0;
        RefreshLine();
        RouteChanged?.Invoke();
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
        if (route.Count < 2)
        {
            if (!riding) Recalculate();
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
        if (best > rerouteDistance)
        {
            if (!riding) Recalculate();
            return;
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
        if (count < 2)
        {
            line.positionCount = 0;
            return;
        }
        if (linePoints.Length != count) linePoints = new Vector3[count];
        for (int i = 0; i < count; i++) linePoints[i] = route[RouteIndex + i] + Vector3.up * lineLift;
        line.positionCount = count;
        line.SetPositions(linePoints);

        // The line gets shorter from its start as the player advances; this keeps the arrows painted in place.
        float passed = 0f;
        for (int i = 1; i <= RouteIndex; i++) passed += Vector3.Distance(route[i - 1], route[i]);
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
