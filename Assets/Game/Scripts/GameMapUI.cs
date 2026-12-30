using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

// Builds the HUD at runtime: GTA-style minimap, full-screen map for placing markers, and messages.
public class GameMapUI : MonoBehaviour
{
    public static GameMapUI Instance { get; private set; }

    public MiniMapData mapData;

    public enum MinimapShape { Circle, Square, Rectangle }

    [Header("Minimap")]
    [Tooltip("Round, square or wide rectangle minimap (the Minimap Manager in the scene sets this).")]
    public MinimapShape minimapShape = MinimapShape.Rectangle;
    [Tooltip("Square minimap: corner rounding as a share of its size.")]
    [Range(0f, 0.3f)] public float minimapCornerRadius = 0.08f;
    [Tooltip("Rectangle minimap: width and height (reference pixels at 1920x1080).")]
    public Vector2 minimapRectangleSize = new Vector2(400f, 250f);
    [Tooltip("Rectangle minimap: how far its edges blur out, in reference pixels.")]
    [Range(0f, 80f)] public float minimapEdgeBlur = 34f;
    public float minimapSize = 280f;
    public float minimapMargin = 36f;
    [Tooltip("Metres of world shown from the centre to the edge of the minimap.")]
    public float minimapRange = 170f;
    public Color minimapGroundColor = new Color(0.58f, 0.76f, 0.52f, 1f);
    [Tooltip("The ground fades to this colour where it meets a road.")]
    public Color minimapGroundShade = new Color(0.3f, 0.42f, 0.3f, 1f);
    public Color minimapRoadColor = new Color(0.86f, 0.87f, 0.84f, 1f);
    [Tooltip("How soft the ground's edge is, in metres of world.")]
    public float minimapGroundBlur = 8f;

    [Header("Full Map Look")]
    [Tooltip("Empty space around the city (outside the road network): a soft pink glow blurring out from the city's edge...")]
    public Color fullMapGlow = new Color(0.95f, 0.25f, 0.68f, 1f);
    [Tooltip("...fading to this colour further out; the blocks inside the city are this colour too.")]
    public Color fullMapGround = new Color(0.122f, 0.106f, 0.15f, 1f); // times MapColorTheme's map tint = its background
    public Color fullMapRoad = new Color(0.78f, 0.74f, 0.86f, 1f);
    [Tooltip("How far the pink glow reaches from the roads, in metres of world.")]
    public float fullMapGlowReach = 120f;
    [Tooltip("Buildings seen from above on the full map...")]
    public Color fullMapBuilding = new Color(0.25f, 0.21f, 0.32f, 1f);
    [Tooltip("...with this lighter rim, and a short soft shadow on the ground beside them. (Rebake with Game > Bake Road Map.)")]
    public Color fullMapBuildingEdge = new Color(0.43f, 0.37f, 0.53f, 1f);

    [Header("Place Names")]
    [Tooltip("District names written on the full map (from the map data's places).")]
    public Color placeLabelColor = new Color(1f, 1f, 1f, 0.78f);
    [Tooltip("Seconds the place banner stays up after driving / walking into a district.")]
    public float placeBannerSeconds = 3f;

    [Header("Place Icons")]
    [Tooltip("Soft halo behind every place icon so it stands out on the map (alpha 0 = off).")]
    public Color iconGlow = new Color(1f, 0.82f, 0.96f, 0.95f);
    [Tooltip("Place icons on the full map are drawn this much larger than on the minimap.")]
    public float fullMapIconScale = 1.6f;

    [Header("Colors")]
    public Color routeArrowColor = new Color(0.15f, 0.95f, 0.3f, 1f);
    [Tooltip("Minimap GPS route: a solid band over the road while a marker is set.")]
    public Color minimapRouteColor = new Color(0.25f, 0.88f, 0.76f, 1f);
    public Color minimapRouteRimColor = new Color(0.07f, 0.5f, 0.45f, 1f);
    [Tooltip("Minimap GPS route width in world metres (the minimap draws roads wider than they are; 28 fills them).")]
    public float minimapRouteWidth = 28f;
    public Color markerColor = new Color(1f, 0.78f, 0.1f, 1f);
    public Color taxiColor = new Color(1f, 0.9f, 0.2f, 1f);

    public bool IsMapOpen { get; private set; }
    public bool ClosedThisFrame => closedFrame == Time.frameCount;
    public Transform TrackedTaxi { get; set; }

    bool chooseDestinationMode;
    int closedFrame = -1;
    int openedFrame = -1;
    Text fullMapHelp;
    const string MapHelp = "Left click: set destination     Drag: move map     Scroll: zoom     Right click: remove marker     M: close map";
    const string MobileMapHelp = "Tap: set destination     Tap marker: remove     Drag: move map     Pinch / + –: zoom";
    const string TaxiMapHelp = "Left click: choose destination     Drag: move map     Scroll: zoom     Right click: remove marker     Esc: go";
    const string TaxiMobileMapHelp = "Tap: choose destination     Drag: move map     Pinch / + –: zoom     MAP: go";

    const float MaxFullZoom = 6f, FindPlayerZoom = 3f;
    const float FindPingSeconds = 1.2f;
    const float DragThreshold = 6f;

    Canvas canvas;
    RectTransform miniContent, miniRoot, miniRing, miniPlayer, miniPlayerOutline, miniMarker, miniTaxi, northLabel;
    // Places with their own icon (shops and the like): the minimap's icon and the full map's.
    readonly Dictionary<MapIcon, RectTransform[]> placeIcons = new Dictionary<MapIcon, RectTransform[]>();
    readonly List<MapIcon> goneIcons = new List<MapIcon>();
    UIRouteLine miniRoute;
    float miniContentSize;
    float miniRadius;

    GameObject fullPanel;
    RectTransform fullViewport, fullMap, fullPlayer, fullMarker, fullTaxi, fullPing;
    RectTransform findPlayerButton, zoomInButton, zoomOutButton, fullSliderArea, fullSliderTrack, fullSliderKnob;
    RectTransform legendPanel;
    string legendKey;
    Image fullPingImage;
    UIRouteLine fullRoute;
    float fullZoom = 1f;
    // At zoom 1 the square map covers the whole screen, and that is as far out as it goes (no empty space around it).
    float fullMinZoom = 1f;
    readonly List<RectTransform> placeLabels = new List<RectTransform>();

    // The district banner: shown for a few seconds on entering a named place.
    RectTransform placeBanner;
    CanvasGroup placeBannerGroup;
    Text placeBannerText;
    float placeBannerAt = -100f;
    int currentPlace = -2;
    float nextPlaceCheck;
    readonly Dictionary<int, float> placeShownAt = new Dictionary<int, float>();
    Vector2 fittedViewSize;
    Vector2 fullPan;
    float findPingLeft;
    bool draggingSlider, pressingMap, movedMap;
    Vector2 pressPointer, pressPan;
    // Two-finger pinch / drag on phones; after a pinch nothing happens until every finger is off the screen.
    bool pinching, waitForRelease;
    float pinchDistance;
    Vector2 pinchMiddle;

    Text messageText, hintText;
    float messageUntil;
    Sprite circleSprite, ringSprite, squareSprite, squareRingSprite, arrowSprite, diamondSprite, personSprite, glowSprite;
    Image miniMaskImage, miniRingImage;
    Mask miniMask;
    RectMask2D miniSoftMask;
    Sprite softRectSprite;
    Vector2 miniHalf; // half width / height of the minimap as shown
    Color fullMapEdgeColor;
    Font font;
    readonly List<Vector2> linePoints = new List<Vector2>();
    bool routeDirty;

    void Awake()
    {
        Instance = this;
        font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        circleSprite = MakeSprite(128, (u, v) => Mathf.Clamp01((0.5f - Vector2.Distance(new Vector2(u, v), new Vector2(0.5f, 0.5f))) * 128f));
        ringSprite = MakeSprite(256, (u, v) =>
        {
            float d = Vector2.Distance(new Vector2(u, v), new Vector2(0.5f, 0.5f));
            return Mathf.Clamp01((0.5f - d) * 256f) * Mathf.Clamp01((d - 0.475f) * 256f);
        });
        squareSprite = MakeSprite(256, (u, v) => Mathf.Clamp01(-RoundedSquare(u, v) * 256f));
        squareRingSprite = MakeSprite(256, (u, v) =>
        {
            float d = RoundedSquare(u, v);
            return Mathf.Clamp01(-d * 256f) * Mathf.Clamp01((d + 0.022f) * 256f);
        });
        arrowSprite = MakeSprite(64, (u, v) =>
        {
            // Arrow pointing up with a notch at the base.
            float x = Mathf.Abs(u - 0.5f) * 2f;
            float notch = 0.18f + x * 0.34f;
            return v > notch && x < (1f - v) * 0.92f ? 1f : 0f;
        });
        glowSprite = MakeSprite(128, (u, v) =>
        {
            float d = Mathf.Clamp01(Vector2.Distance(new Vector2(u, v), new Vector2(0.5f, 0.5f)) * 2f);
            float t = 1f - d;
            return t * t;
        });
        diamondSprite = MakeSprite(64, (u, v) => Mathf.Abs(u - 0.5f) + Mathf.Abs(v - 0.5f) < 0.48f ? 1f : 0f);
        personSprite = MakeSprite(64, (u, v) =>
        {
            // Head and shoulders.
            bool head = Vector2.Distance(new Vector2(u, v), new Vector2(0.5f, 0.72f)) < 0.2f;
            float bodyX = (u - 0.5f) / 0.36f, bodyY = (v - 0.08f) / 0.42f;
            bool body = v > 0.08f && bodyX * bodyX + bodyY * bodyY < 1f;
            return head || body ? 1f : 0f;
        });

        BuildCanvas();
        BuildMinimap();
        BuildFullMap();
        BuildMessages();
        BuildPlaceBanner();
    }

    void Start()
    {
        if (WaypointSystem.Instance != null) WaypointSystem.Instance.RouteChanged += () => routeDirty = true;
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    // Out of the map the message goes to the top-right notification panel (sender: GPS, TAXI, ...); on the open map it stays
    // in the map's own message line, where the player is looking.
    public void ShowMessage(string text, float seconds = 3.5f, string sender = "INFO")
    {
        if (!IsMapOpen && !chooseDestinationMode && OpenworldCrime.Story.Missions.MissionHud.CanShowNotice)
        {
            OpenworldCrime.Story.Missions.MissionHud.ShowNotice(sender, text, seconds);
            return;
        }
        messageText.text = text;
        messageUntil = Time.unscaledTime + seconds;
    }

    public void SetHint(string text)
    {
        hintText.text = MobileControls() ? ForTouch(text) : text;
    }

    OpenworldCrime.Controls.ControlsModeManager controlsMode;

    bool MobileControls()
    {
        if (controlsMode == null) controlsMode = FindFirstObjectByType<OpenworldCrime.Controls.ControlsModeManager>(FindObjectsInactive.Include);
        return controlsMode != null && controlsMode.IsMobile;
    }

    // "T: whistle for a taxi     M: map" -> the buttons' names; key-only hints (with no button) are left out.
    static string ForTouch(string text)
    {
        if (string.IsNullOrEmpty(text)) return text;
        var parts = text.Split(new[] { "     " }, System.StringSplitOptions.RemoveEmptyEntries);
        var kept = new System.Collections.Generic.List<string>();
        foreach (var raw in parts)
        {
            string part = raw.Trim();
            if (part.StartsWith("T: ")) kept.Add("TAXI: " + part.Substring(3));
            else if (part.StartsWith("Enter: ")) kept.Add("GET IN: " + part.Substring(7));
            else if (part.StartsWith("M: ")) continue;                       // the MAP button is always there
            else if (part.Length > 1 && part[1] == ':' && char.IsUpper(part[0])) continue;   // other single keys
            else kept.Add(part);
        }
        return string.Join("     ", kept.ToArray());
    }

    // Phones: the minimap sits in the top-left corner (under the health bars); MobileGameButtons lays a tap area over it
    // that opens the full map.
    bool? laidOutMobile;
    public RectTransform MinimapRect => miniRoot;

    // ---- Turned off for now: the missions will unlock them later ----
    /// <summary>The places on the minimap and the full map (food, garages, shops, showroom, races, club, airport,
    /// helicopters, parachutes). Off: only you, your waypoint and route, your taxi, the mission markers and the police show.</summary>
    public static bool ShowPlaceIcons = false;
    /// <summary>The MAP INFO box on the full map.</summary>
    public static bool ShowMapInfo = false;

    /// <summary>Is this blip a place (hidden while ShowPlaceIcons is off)? Mission markers, race gates, police and areas are not.</summary>
    public static bool IsPlaceBlip(OpenworldCrime.UI.MapBlip blip)
    {
        if (blip == null || blip.Icon == null || blip.WorldRadius > 0f || blip.StoryUnlocked) return false;
        if (blip.name.StartsWith("MissionMarker") || blip.name == "Checkpoint Blip") return false;
        for (var t = blip.transform; t != null; t = t.parent) if (t.name.Contains("Police")) return false;
        return true;
    }

    /// <summary>The bottom edge of the minimap on screen, in pixels from the top (phones: the objective panel goes under it).</summary>
    public float MinimapBottomFromTop
    {
        get
        {
            if (miniRoot == null || !miniRoot.gameObject.activeInHierarchy) return -1f;
            var corners = new Vector3[4];
            miniRoot.GetWorldCorners(corners);
            return Screen.height - corners[0].y;
        }
    }

    void LayOutMinimap(bool mobile)
    {
        if (miniRoot == null || laidOutMobile == mobile) return;
        laidOutMobile = mobile;
        PlaceMinimap();
        if (fullMapHelp != null && (fullMapHelp.text == MapHelp || fullMapHelp.text == MobileMapHelp)) fullMapHelp.text = mobile ? MobileMapHelp : MapHelp;
    }

    // Bottom-left on desktop, top-left under the health bars on phones, by the minimap's current size.
    void PlaceMinimap()
    {
        bool mobile = laidOutMobile == true;
        Vector2 anchor = mobile ? new Vector2(0f, 1f) : Vector2.zero;
        Vector2 position = mobile
            ? new Vector2(minimapMargin + miniHalf.x, -(105f + miniHalf.y))
            : Vector2.one * minimapMargin + miniHalf;
        foreach (var rect in new[] { miniRoot, miniRing })
        {
            if (rect == null) continue;
            rect.anchorMin = rect.anchorMax = anchor;
            rect.anchoredPosition = position;
        }
    }

    void Update()
    {
        LayOutMinimap(MobileControls());
        var player = GamePlayer.Current;
        // A loading screen or a cutscene starting while the map is open closes it: the map has no say over them and its close
        // button can be hidden under them (phones: a tap on the minimap as the loading screen lifted left the game stuck).
        if (IsMapOpen && !chooseDestinationMode && OpeningBlocked()) ToggleMap();
        else if (!IsMapOpen && OpeningBlocked()) { }
        else if (player != null && GameInput.MapDown && (IsMapOpen || player.ControlEnabled)) ToggleMap();
        else if (IsMapOpen && GameInput.CancelDown) ToggleMap();
        // Phones: a finger landing on the minimap opens the full map, read straight from the touch screen (any finger, even with
        // one on the stick), so no canvas in front of the minimap can swallow the tap. The touch button over it does the same.
        else if (!IsMapOpen && player != null && player.ControlEnabled && !GamePlayer.MenuOpen && MobileControls()
                 && miniRoot != null && miniRoot.gameObject.activeInHierarchy && canvas.enabled
                 && GameInput.PressBeganIn(miniRoot, canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera))
            OpenFullMap();

        if (IsMapOpen)
        {
            if (fullViewport.rect.size != fittedViewSize)
            {
                // The window changed shape while the map is open.
                FitMapToScreen();
                SetFullPan(fullPan);
                routeDirty = true;
            }
            HandleMapClicks();
        }
        if (routeDirty) RebuildRoutes();
        if (player != null)
        {
            UpdateMinimap(player.transform);
            if (IsMapOpen) UpdateFullMap(player.transform);
            UpdatePlaceBanner(player);
        }
        messageText.enabled = Time.unscaledTime < messageUntil;
        hintText.enabled = !IsMapOpen;
        canvas.enabled = !GamePlayer.MenuOpen;
    }

    void ToggleMap()
    {
        // Not while the phone is out (the minimap stays on screen beside it, but tapping it does nothing).
        if (!IsMapOpen && !chooseDestinationMode && PhoneUI.IsOpen) return;
        IsMapOpen = !IsMapOpen;
        fullPanel.SetActive(IsMapOpen);
        draggingSlider = pressingMap = false;
        if (IsMapOpen)
        {
            FitMapToScreen();
            CenterOnPlayer();
            RefreshLegend();
        }
        if (!IsMapOpen) closedFrame = Time.frameCount;
        else openedFrame = Time.frameCount;
        var player = GamePlayer.Current;
        if (player != null)
        {
            // While sitting in the taxi, the taxi service owns the player's control.
            if (!chooseDestinationMode) player.SetControl(!IsMapOpen);
            player.LockCursor(!IsMapOpen);
        }
        if (!IsMapOpen)
        {
            chooseDestinationMode = false;
            fullMapHelp.text = MobileControls() ? MobileMapHelp : MapHelp;
        }
        routeDirty = true;
    }

    /// <summary>Opens the full map (the touch minimap's tap calls this directly, not through the M input and its checks).</summary>
    public void OpenFullMap()
    {
        if (!IsMapOpen && fullPanel != null && !OpeningBlocked()) ToggleMap();
    }

    /// <summary>Closes the full map if it is open (the player died while choosing where the taxi should go).</summary>
    public void CloseFullMap()
    {
        if (IsMapOpen) ToggleMap();
    }

    // The loading screen, the opening mission's cutscene or a story cutscene own the screen: no map over them.
    static bool OpeningBlocked() =>
        OpenworldCrime.UI.Menu.LoadingScreen.CoversGame || OpenworldCrime.Story.Missions.MissionHud.IsCutsceneOn
        || IntroMission.InCutscene || IntroMission.Restarting;

    // Opened from inside the taxi: closing it (Esc or M) is how the player confirms the destination.
    public void OpenToChooseDestination()
    {
        if (IsMapOpen) return;
        chooseDestinationMode = true;
        fullMapHelp.text = MobileControls() ? TaxiMobileMapHelp : TaxiMapHelp;
        ToggleMap();
    }

    void HandleMapClicks()
    {
        if (HandlePinch()) return;
        Vector2 pointer = GameInput.PointerPosition;
        if (GameInput.SecondaryClickDown && WaypointSystem.Instance != null) WaypointSystem.Instance.ClearMarker();

        // The tap that opened the map (on the minimap) is not also a tap on the map.
        if (GameInput.PrimaryClickDown && Time.frameCount != openedFrame)
        {
            if (Over(findPlayerButton, pointer)) FindPlayer();
            else if (Over(zoomInButton, pointer)) SetFullZoom(fullZoom * 1.5f, Vector2.zero);
            else if (Over(zoomOutButton, pointer)) SetFullZoom(fullZoom / 1.5f, Vector2.zero);
            else if (Over(fullSliderArea, pointer)) draggingSlider = true;
            else if (legendPanel != null && Over(legendPanel, pointer)) { }   // a tap on the map info box is not a tap on the map
            else if (Over(fullViewport, pointer))
            {
                pressingMap = true;
                movedMap = false;
                pressPointer = pointer;
                pressPan = fullPan;
            }
        }

        if (draggingSlider)
        {
            if (!GameInput.PrimaryHeld) draggingSlider = false;
            else if (RectTransformUtility.ScreenPointToLocalPointInRectangle(fullSliderTrack, pointer, null, out Vector2 onTrack))
            {
                float t = Mathf.Clamp01(onTrack.y / fullSliderTrack.rect.height + 0.5f);
                SetFullZoom(fullMinZoom * Mathf.Pow(MaxFullZoom / fullMinZoom, t), Vector2.zero);
            }
        }

        // A press that doesn't move sets the destination; one that moves drags the map.
        if (pressingMap)
        {
            Vector2 moved = pointer - pressPointer;
            if (moved.magnitude > DragThreshold) movedMap = true;
            if (movedMap) SetFullPan(pressPan + moved / canvas.scaleFactor);
            if (!GameInput.PrimaryHeld)
            {
                pressingMap = false;
                if (!movedMap)
                {
                    if (GameInput.TouchActive && TapOnMarker(pointer)) WaypointSystem.Instance.ClearMarker();
                    else PlaceMarker(pointer);
                }
            }
        }

        float steps = GameInput.ScrollStep;
        if (steps != 0f)
        {
            Vector2 around = Vector2.zero;
            if (Over(fullViewport, pointer)) RectTransformUtility.ScreenPointToLocalPointInRectangle(fullViewport, pointer, null, out around);
            SetFullZoom(fullZoom * Mathf.Pow(1.25f, steps), around);
        }
        float keys = GameInput.ZoomKeys;
        if (keys != 0f) SetFullZoom(fullZoom * Mathf.Exp(keys * 1.5f * Time.unscaledDeltaTime), Vector2.zero);
    }

    // Two fingers: spreading / pinching zooms around the point between them, moving them together drags the map.
    // True while it owns the touch (the one-finger tap / drag below must not also act on it).
    bool HandlePinch()
    {
        if (GameInput.TwoFingers(out Vector2 a, out Vector2 b))
        {
            float distance = Vector2.Distance(a, b);
            Vector2 middle = (a + b) * 0.5f;
            if (pinching && pinchDistance > 1f)
            {
                SetFullPan(fullPan + (middle - pinchMiddle) / canvas.scaleFactor);
                RectTransformUtility.ScreenPointToLocalPointInRectangle(fullViewport, middle, null, out Vector2 around);
                SetFullZoom(fullZoom * distance / pinchDistance, around);
            }
            pinching = true;
            pinchDistance = distance;
            pinchMiddle = middle;
            pressingMap = draggingSlider = false;
            waitForRelease = true;
            return true;
        }
        pinching = false;
        if (waitForRelease)
        {
            if (GameInput.TouchCount > 0) return true;
            waitForRelease = false;
        }
        return false;
    }

    // A tap on the marker that is already there takes it away (phones have no right click).
    bool TapOnMarker(Vector2 pointer)
    {
        var waypoints = WaypointSystem.Instance;
        if (waypoints == null || !waypoints.HasMarker || !fullMarker.gameObject.activeInHierarchy) return false;
        Vector2 onScreen = RectTransformUtility.WorldToScreenPoint(null, fullMarker.position);
        return Vector2.Distance(onScreen, pointer) <= 34f * canvas.scaleFactor;
    }

    static bool Over(RectTransform rect, Vector2 pointer)
    {
        return RectTransformUtility.RectangleContainsScreenPoint(rect, pointer, null);
    }

    void PlaceMarker(Vector2 pointer)
    {
        var waypoints = WaypointSystem.Instance;
        if (waypoints == null) return;
        if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(fullMap, pointer, null, out Vector2 local)) return;
        Rect r = fullMap.rect;
        Vector2 uv = new Vector2((local.x - r.x) / r.width, (local.y - r.y) / r.height);
        if (uv.x < 0f || uv.x > 1f || uv.y < 0f || uv.y > 1f) return;
        waypoints.SetMarker(mapData.UVToWorld(uv));
    }

    void FindPlayer()
    {
        if (fullZoom < FindPlayerZoom) SetFullZoom(FindPlayerZoom, Vector2.zero);
        CenterOnPlayer();
        findPingLeft = FindPingSeconds;
    }

    /// <summary>Tutorials: zooms the open full map in (as "Find me" does) and centres it on a world point, as far as the
    /// map's edges let it (a point by the coast stays a little off centre).</summary>
    public void FocusFullMap(Vector3 world)
    {
        if (!IsMapOpen || fullMap == null) return;
        fullZoom = Mathf.Clamp(Mathf.Max(fullZoom, FindPlayerZoom), fullMinZoom, MaxFullZoom);
        ApplyFullZoom();
        SetFullPan(-FullLocal(world) * fullZoom);
        routeDirty = true;
    }

    /// <summary>Where a world point is drawn on the screen (pixels) while the full map is open.</summary>
    public bool TryFullMapScreenPoint(Vector3 world, out Vector2 screen)
    {
        screen = Vector2.zero;
        if (!IsMapOpen || fullMap == null || fullViewport == null) return false;
        Canvas root = fullMap.GetComponentInParent<Canvas>().rootCanvas;
        Camera cam = root.renderMode == RenderMode.ScreenSpaceOverlay ? null : root.worldCamera;
        screen = RectTransformUtility.WorldToScreenPoint(cam, fullMap.TransformPoint(FullLocal(world)));
        return RectTransformUtility.RectangleContainsScreenPoint(fullViewport, screen, cam);
    }

    void CenterOnPlayer()
    {
        var player = GamePlayer.Current;
        if (player != null) SetFullPan(-FullLocal(player.transform.position) * fullZoom);
    }

    // The screen shape can change between openings, so the map is sized each time it opens.
    void FitMapToScreen()
    {
        Rect view = fullViewport.rect;
        fittedViewSize = view.size;
        // The square map is as wide as the screen's longer side, so even fully zoomed out it fills the screen.
        float side = Mathf.Max(view.width, view.height);
        fullMinZoom = 1f;
        fullMap.sizeDelta = Vector2.one * side;
        fullRoute.rectTransform.sizeDelta = Vector2.one * side;
        fullZoom = Mathf.Clamp(fullZoom, fullMinZoom, MaxFullZoom);
        var places = mapData.places;
        for (int i = 0; i < placeLabels.Count && places != null && i < places.Length; i++) placeLabels[i].anchoredPosition = FullLocal(places[i].LabelPosition);
        ApplyFullZoom();
    }

    // Keeps the map point under "around" (in viewport space) in the same place on screen.
    void SetFullZoom(float zoom, Vector2 around)
    {
        zoom = Mathf.Clamp(zoom, fullMinZoom, MaxFullZoom);
        Vector2 mapPoint = (around - fullPan) / fullZoom;
        fullZoom = zoom;
        SetFullPan(around - mapPoint * zoom);
        ApplyFullZoom();
    }

    void SetFullPan(Vector2 pan)
    {
        // Never lets the map's edge come inside the screen; a side smaller than the screen stays centred.
        float scaled = fullMap.rect.width * fullZoom;
        Rect view = fullViewport.rect;
        float limitX = Mathf.Max(0f, (scaled - view.width) * 0.5f);
        float limitY = Mathf.Max(0f, (scaled - view.height) * 0.5f);
        fullPan = new Vector2(Mathf.Clamp(pan.x, -limitX, limitX), Mathf.Clamp(pan.y, -limitY, limitY));
        fullMap.anchoredPosition = fullPan;
    }

    void ApplyFullZoom()
    {
        fullMap.localScale = Vector3.one * fullZoom;
        // Icons and arrows stay the same size on screen while the roads grow.
        Vector3 iconScale = Vector3.one / fullZoom;
        fullPlayer.localScale = fullMarker.localScale = fullTaxi.localScale = iconScale;
        foreach (var rects in placeIcons.Values) if (rects[1] != null) rects[1].localScale = iconScale;
        foreach (var label in placeLabels) label.localScale = iconScale;
        fullRoute.SetSizeScale(1f / fullZoom);
        SetKnob(fullSliderKnob, fullSliderTrack, fullZoom, fullMinZoom, MaxFullZoom);
    }

    static void SetKnob(RectTransform knob, RectTransform track, float zoom, float min, float max)
    {
        float t = Mathf.Log(zoom / min) / Mathf.Log(max / min);
        knob.anchoredPosition = new Vector2(0f, (t - 0.5f) * track.rect.height);
    }

    void UpdateMinimap(Transform player)
    {
        Vector2 playerLocal = MiniLocal(player.position);
        float yaw = player.eulerAngles.y;
        Quaternion rot = Quaternion.Euler(0f, 0f, yaw);
        // The map turns with the camera; the arrow shows which way she is facing.
        miniPlayer.localRotation = miniPlayerOutline.localRotation = Quaternion.Euler(0f, 0f, yaw - GamePlayer.Current.FacingYaw);
        miniContent.localRotation = rot;
        miniContent.anchoredPosition = -(Vector2)(rot * playerLocal);
        northLabel.anchoredPosition = InsideEdge((Vector2)(rot * Vector2.up) * miniRadius * 2f, miniRadius - 14f);

        var waypoints = WaypointSystem.Instance;
        bool hasMarker = waypoints != null && waypoints.HasMarker;
        miniMarker.gameObject.SetActive(hasMarker);
        if (hasMarker) miniMarker.anchoredPosition = Clamp(rot * (MiniLocal(waypoints.MarkerPosition) - playerLocal));

        bool hasTaxi = TrackedTaxi != null;
        miniTaxi.gameObject.SetActive(hasTaxi);
        if (hasTaxi) miniTaxi.anchoredPosition = Clamp(rot * (MiniLocal(TrackedTaxi.position) - playerLocal));

        UpdatePlaceIcons(player, rot, playerLocal);
    }

    void UpdatePlaceIcons(Transform player, Quaternion rot, Vector2 playerLocal)
    {
        goneIcons.Clear();
        foreach (var pair in placeIcons) if (pair.Key == null || !MapIcon.All.Contains(pair.Key)) goneIcons.Add(pair.Key);
        foreach (var gone in goneIcons)
        {
            foreach (var rect in placeIcons[gone]) if (rect != null) Destroy(rect.gameObject);
            placeIcons.Remove(gone);
        }

        foreach (var place in MapIcon.All)
        {
            if (!place.Shown)
            {
                if (placeIcons.TryGetValue(place, out var hidden)) foreach (var rect in hidden) if (rect != null) rect.gameObject.SetActive(false);
                continue;
            }
            if (!placeIcons.TryGetValue(place, out var rects))
            {
                var mini = NewGlowIcon("Place " + place.label, miniRing, place.icon, place.tint, place.size);
                Reparent(mini, miniRing);
                mini.SetSiblingIndex(miniMarker.GetSiblingIndex());
                var full = NewGlowIcon("Place " + place.label, fullMap, place.icon, place.tint, place.size * fullMapIconScale);
                full.SetSiblingIndex(fullPlayer.GetSiblingIndex());
                full.localScale = Vector3.one / fullZoom;
                rects = new[] { mini, full };
                placeIcons[place] = rects;
            }

            Vector2 offset = rot * (MiniLocal(place.transform.position) - playerLocal);
            bool inRange = place.minimapRange <= 0f || Vector3.Distance(place.transform.position, player.position) <= place.minimapRange;
            bool onMinimap = inRange && FitsInside(offset, miniRadius - 12f);
            rects[0].gameObject.SetActive(onMinimap);
            if (onMinimap) rects[0].anchoredPosition = offset;
            rects[1].gameObject.SetActive(true);
            rects[1].anchoredPosition = FullLocal(place.transform.position);
        }
    }

    Vector2 Clamp(Vector2 v)
    {
        return InsideEdge(v, miniRadius - 12f);
    }

    void UpdateFullMap(Transform player)
    {
        fullPlayer.anchoredPosition = FullLocal(player.position);
        fullPlayer.localRotation = Quaternion.Euler(0f, 0f, -GamePlayer.Current.FacingYaw);
        var waypoints = WaypointSystem.Instance;
        bool hasMarker = waypoints != null && waypoints.HasMarker;
        fullMarker.gameObject.SetActive(hasMarker);
        if (hasMarker) fullMarker.anchoredPosition = FullLocal(waypoints.MarkerPosition);
        fullTaxi.gameObject.SetActive(TrackedTaxi != null);
        if (TrackedTaxi != null) fullTaxi.anchoredPosition = FullLocal(TrackedTaxi.position);

        // A ring that spreads out from the player after pressing Find player.
        findPingLeft -= Time.unscaledDeltaTime;
        bool pinging = findPingLeft > 0f;
        fullPing.gameObject.SetActive(pinging);
        if (pinging)
        {
            float t = 1f - findPingLeft / FindPingSeconds;
            fullPing.anchoredPosition = fullPlayer.anchoredPosition;
            fullPing.localScale = Vector3.one * (1f + t * 5f) / fullZoom;
            var c = routeArrowColor;
            c.a = 1f - t;
            fullPingImage.color = c;
        }
    }

    Vector2 MiniLocal(Vector3 world)
    {
        return (mapData.WorldToUV(world) - new Vector2(0.5f, 0.5f)) * miniContentSize;
    }

    Vector2 FullLocal(Vector3 world)
    {
        return (mapData.WorldToUV(world) - new Vector2(0.5f, 0.5f)) * fullMap.rect.width;
    }

    // A race's route, drawn like the GPS line in place of the way to the marker (null: none).
    IReadOnlyList<Vector3> fixedRoute;

    /// <summary>Draws this way on both maps, in the GPS line's colour, instead of the way to the marker. Null: the GPS again.</summary>
    public void SetFixedRoute(IReadOnlyList<Vector3> points)
    {
        fixedRoute = points;
        routeDirty = true;
    }

    void RebuildRoutes()
    {
        routeDirty = false;
        var waypoints = WaypointSystem.Instance;
        IReadOnlyList<Vector3> route = fixedRoute ?? (waypoints != null && waypoints.HasMarker ? waypoints.Route : null);
        int from = fixedRoute == null && route != null ? waypoints.RouteIndex : 0;
        linePoints.Clear();
        for (int i = from; route != null && i < route.Count; i++) linePoints.Add(MiniLocal(route[i]));
        miniRoute.SetPoints(linePoints);

        if (IsMapOpen)
        {
            linePoints.Clear();
            for (int i = from; route != null && i < route.Count; i++) linePoints.Add(FullLocal(route[i]));
            fullRoute.SetPoints(linePoints);
        }
    }

    void BuildCanvas()
    {
        var go = new GameObject("Game HUD");
        go.transform.SetParent(transform, false);
        canvas = go.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 50;
        var scaler = go.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;
    }

    void BuildMinimap()
    {
        miniRadius = minimapSize * 0.5f;

        miniRoot = NewRect("Minimap", canvas.transform);
        miniRoot.anchorMin = miniRoot.anchorMax = Vector2.zero;
        miniRoot.pivot = new Vector2(0.5f, 0.5f);
        miniRoot.sizeDelta = Vector2.one * minimapSize;
        miniRoot.anchoredPosition = Vector2.one * (minimapMargin + miniRadius);

        var maskImage = miniRoot.gameObject.AddComponent<Image>();
        miniMaskImage = maskImage;
        maskImage.sprite = circleSprite;
        maskImage.color = minimapGroundColor;
        maskImage.raycastTarget = false;
        miniMask = miniRoot.gameObject.AddComponent<Mask>();
        miniMask.showMaskGraphic = true;
        // The rectangle fades its map out at the edges instead of a hard stencil cut.
        miniSoftMask = miniRoot.gameObject.AddComponent<RectMask2D>();
        miniSoftMask.enabled = false;

        miniContentSize = mapData.worldSize * (miniRadius / minimapRange);
        miniContent = NewRect("Map Content", miniRoot);
        miniContent.sizeDelta = Vector2.one * miniContentSize;

        var map = miniContent.gameObject.AddComponent<RawImage>();
        map.texture = MakeMinimapTexture();
        map.raycastTarget = false;

        // GTA-style GPS line: one solid band covering the road (only drawn while a marker is set).
        miniRoute = NewRoute("Route", miniContent, minimapRouteWidth * (miniRadius / minimapRange));
        miniRoute.solid = true;
        miniRoute.color = minimapRouteColor;
        miniRoute.rimColor = minimapRouteRimColor;
        miniRoute.rimWidth = 1.5f;


        // Icons sit outside the rotating content so they stay upright and can clamp to the edge.
        var ring = NewImage("Ring", miniRoot.parent, ringSprite, new Color(0.82f, 0.82f, 0.82f, 1f), minimapSize + 4f);
        ring.anchorMin = ring.anchorMax = Vector2.zero;
        ring.anchoredPosition = miniRoot.anchoredPosition;

        miniRing = ring;
        miniRingImage = ring.GetComponent<Image>();
        miniMarker = NewImage("Marker", miniRoot.parent, diamondSprite, markerColor, 22f);
        Reparent(miniMarker, ring);
        miniTaxi = NewImage("Taxi", miniRoot.parent, circleSprite, taxiColor, 15f);
        Reparent(miniTaxi, ring);
        // A dark edge keeps the white arrow visible on the light roads.
        miniPlayerOutline = NewImage("Player Outline", miniRoot.parent, arrowSprite, new Color(0f, 0f, 0f, 0.85f), 36f);
        Reparent(miniPlayerOutline, ring);
        miniPlayer = NewImage("Player", miniRoot.parent, arrowSprite, Color.white, 26f);
        Reparent(miniPlayer, ring);
        miniPlayer.anchoredPosition = Vector2.zero;
        miniMarker.gameObject.SetActive(false);
        miniTaxi.gameObject.SetActive(false);

        northLabel = NewText("N", ring, 22, TextAnchor.MiddleCenter, Color.white).rectTransform;
        northLabel.sizeDelta = new Vector2(30f, 30f);
        ApplyMinimapShape();
    }

    /// <summary>Switches the minimap between round and square (also while playing).</summary>
    public void SetMinimapShape(MinimapShape shape)
    {
        minimapShape = shape;
        ApplyMinimapShape();
    }

    void ApplyMinimapShape()
    {
        if (miniRoot == null) return;
        bool rectangle = minimapShape == MinimapShape.Rectangle;
        bool square = minimapShape == MinimapShape.Square;
        Vector2 size = rectangle ? minimapRectangleSize : Vector2.one * minimapSize;
        miniHalf = size * 0.5f;
        miniRoot.sizeDelta = size;
        if (miniRing != null) miniRing.sizeDelta = size + Vector2.one * 4f;
        PlaceMinimap();

        if (rectangle && (softRectSprite == null || softRectSprite.rect.size != new Vector2(Mathf.Round(size.x), Mathf.Round(size.y)))) softRectSprite = MakeSoftRectSprite(size, minimapEdgeBlur);
        miniMaskImage.sprite = rectangle ? softRectSprite : square ? squareSprite : circleSprite;
        miniMask.enabled = !rectangle;
        miniSoftMask.enabled = rectangle;
        int blur = Mathf.RoundToInt(minimapEdgeBlur);
        miniSoftMask.softness = new Vector2Int(blur, blur);
        if (miniRingImage != null)
        {
            // The rectangle has no rim: its edges just blur out.
            miniRingImage.enabled = !rectangle;
            miniRingImage.sprite = square ? squareRingSprite : ringSprite;
        }
    }

    // A rectangle whose alpha fades out over Blur pixels at every edge (drawn at its shown size, so the fade is even).
    static Sprite MakeSoftRectSprite(Vector2 size, float blur)
    {
        int w = Mathf.Max(8, Mathf.RoundToInt(size.x)), h = Mathf.Max(8, Mathf.RoundToInt(size.y));
        var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
        tex.wrapMode = TextureWrapMode.Clamp;
        tex.filterMode = FilterMode.Bilinear;
        var pixels = new Color32[w * h];
        float b = Mathf.Max(1f, blur);
        for (int y = 0; y < h; y++)
        {
            float fy = Mathf.Clamp01(Mathf.Min(y + 0.5f, h - y - 0.5f) / b);
            for (int x = 0; x < w; x++)
            {
                float fx = Mathf.Clamp01(Mathf.Min(x + 0.5f, w - x - 0.5f) / b);
                float a = Mathf.SmoothStep(0f, 1f, fx) * Mathf.SmoothStep(0f, 1f, fy);
                pixels[y * w + x] = new Color32(255, 255, 255, (byte)(a * 255f));
            }
        }
        tex.SetPixels32(pixels);
        tex.Apply();
        return Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f));
    }

    // Signed distance (in sprite UV) to the minimap's rounded-square outline: negative inside.
    float RoundedSquare(float u, float v)
    {
        float r = minimapCornerRadius * 0.5f;
        float half = 0.5f - 1f / 256f;
        float x = Mathf.Max(Mathf.Abs(u - 0.5f) - (half - r), 0f);
        float y = Mathf.Max(Mathf.Abs(v - 0.5f) - (half - r), 0f);
        float outside = Mathf.Sqrt(x * x + y * y) - r;
        float inside = Mathf.Min(Mathf.Max(Mathf.Abs(u - 0.5f), Mathf.Abs(v - 0.5f)) - half, 0f);
        return outside + inside;
    }

    // Keeps a point inside the minimap's edge (circle: by distance; square: by the larger axis, keeping its direction).
    Vector2 InsideEdge(Vector2 v, float limit)
    {
        if (minimapShape == MinimapShape.Circle) return Vector2.ClampMagnitude(v, limit);
        float m = EdgeScale(v, limit);
        return m > 1f ? v / m : v;
    }

    bool FitsInside(Vector2 v, float limit) =>
        minimapShape == MinimapShape.Circle ? v.magnitude <= limit : EdgeScale(v, limit) <= 1f;

    // How far out a point is relative to the (square / rectangle) edge, kept Limit's margin in from it: > 1 = outside.
    float EdgeScale(Vector2 v, float limit)
    {
        float margin = miniRadius - limit;
        // On the rectangle the outer part is blurred away; icons stay in the clear part.
        if (minimapShape == MinimapShape.Rectangle) margin += minimapEdgeBlur * 0.45f;
        float hw = Mathf.Max(1f, miniHalf.x - margin), hh = Mathf.Max(1f, miniHalf.y - margin);
        return Mathf.Max(Mathf.Abs(v.x) / hw, Mathf.Abs(v.y) / hh);
    }

    // The road map with its empty ground painted a soft, blurry light green.
    Texture2D MakeMinimapTexture()
    {
        int size = Mathf.Min(mapData.roadMap.width, 1024);
        // The road map isn't readable in memory, so it is copied through a render texture.
        var copy = RenderTexture.GetTemporary(size, size, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
        Graphics.Blit(mapData.roadMap, copy);
        var previous = RenderTexture.active;
        RenderTexture.active = copy;
        var texture = new Texture2D(size, size, TextureFormat.RGBA32, true);
        texture.wrapMode = TextureWrapMode.Clamp;
        texture.ReadPixels(new Rect(0f, 0f, size, size), 0, 0);
        RenderTexture.active = previous;
        RenderTexture.ReleaseTemporary(copy);

        // Grey levels from GameplaySetup: 34 is empty ground, 168 is road.
        var pixels = texture.GetPixels32();
        var road = new float[pixels.Length];
        var ground = new float[pixels.Length];
        for (int i = 0; i < pixels.Length; i++)
        {
            road[i] = Mathf.InverseLerp(34f, 168f, pixels[i].r);
            ground[i] = road[i] < 0.05f ? 1f : 0f;
        }
        Blur(ground, size, Mathf.Max(1, Mathf.RoundToInt(minimapGroundBlur / mapData.worldSize * size)));

        float patchScale = mapData.worldSize / size / 45f;
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                int i = y * size + x;
                // A block's edge blurs to about 0.5, so that is where the fade starts.
                float soft = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.5f, 1f, ground[i]));
                float patches = 0.75f + 0.25f * Mathf.PerlinNoise(x * patchScale, y * patchScale);
                Color color = Color.Lerp(minimapGroundShade, minimapGroundColor, soft * patches);
                pixels[i] = Color.Lerp(color, minimapRoadColor, road[i]);
            }
        }
        texture.SetPixels32(pixels);
        texture.Apply(true, true);
        return texture;
    }

    // Three box blurs each way, which comes out close to a gaussian.
    static void Blur(float[] values, int size, int radius)
    {
        var line = new float[size];
        for (int pass = 0; pass < 6; pass++)
        {
            bool across = pass % 2 == 0;
            for (int a = 0; a < size; a++)
            {
                for (int b = 0; b < size; b++) line[b] = values[across ? a * size + b : b * size + a];
                float sum = 0f;
                for (int b = -radius; b <= radius; b++) sum += line[Mathf.Clamp(b, 0, size - 1)];
                for (int b = 0; b < size; b++)
                {
                    values[across ? a * size + b : b * size + a] = sum / (radius * 2 + 1);
                    sum += line[Mathf.Min(b + radius + 1, size - 1)] - line[Mathf.Max(b - radius, 0)];
                }
            }
        }
    }

    void BarLabel(string content, RectTransform parent, float y, int size)
    {
        var label = NewText(content, parent, size, TextAnchor.MiddleCenter, Color.white).rectTransform;
        label.sizeDelta = new Vector2(40f, 40f);
        label.anchoredPosition = new Vector2(0f, y);
    }

    static void Reparent(RectTransform child, RectTransform parent)
    {
        child.SetParent(parent, false);
        child.anchorMin = child.anchorMax = new Vector2(0.5f, 0.5f);
        child.anchoredPosition = Vector2.zero;
    }

    void BuildFullMap()
    {
        var panel = NewRect("Full Map", canvas.transform);
        panel.anchorMin = Vector2.zero;
        panel.anchorMax = Vector2.one;
        panel.offsetMin = panel.offsetMax = Vector2.zero;
        var bg = panel.gameObject.AddComponent<Image>();
        bg.color = fullMapGround;
        fullPanel = panel.gameObject;
        // Its own canvas above everything else, so the map also covers and blocks the day/night buttons.
        var panelCanvas = panel.gameObject.AddComponent<Canvas>();
        panelCanvas.overrideSorting = true;
        panelCanvas.sortingOrder = 1000;
        panel.gameObject.AddComponent<GraphicRaycaster>();

        fullViewport = NewRect("Map Viewport", panel);
        fullViewport.anchorMin = Vector2.zero;
        fullViewport.anchorMax = Vector2.one;
        fullViewport.offsetMin = fullViewport.offsetMax = Vector2.zero;
        fullViewport.gameObject.AddComponent<RectMask2D>();

        fullMap = NewRect("Map", fullViewport);
        fullMap.sizeDelta = Vector2.one * 980f;
        var map = fullMap.gameObject.AddComponent<RawImage>();
        map.texture = MakeFullMapTexture();
        map.raycastTarget = false;
        bg.color = fullMapEdgeColor; // the panel continues the map's own edge colour: no visible border

        // District names, under the route and the icons; they keep their size on screen like the icons.
        if (mapData.places != null)
        {
            foreach (var place in mapData.places)
            {
                var label = NewText(place.name.ToUpperInvariant(), fullMap, 21, TextAnchor.MiddleCenter, placeLabelColor);
                label.fontStyle = FontStyle.Bold;
                label.rectTransform.sizeDelta = new Vector2(320f, 30f);
                var outline = label.gameObject.AddComponent<Outline>();
                outline.effectColor = new Color(0.05f, 0.02f, 0.08f, 0.85f);
                outline.effectDistance = new Vector2(1.5f, -1.5f);
                placeLabels.Add(label.rectTransform);
            }
        }

        fullRoute = NewRoute("Route", fullMap, 7f);
        fullMarker = NewImage("Marker", fullMap, diamondSprite, markerColor, 30f);
        fullTaxi = NewImage("Taxi", fullMap, circleSprite, taxiColor, 18f);
        fullPing = NewImage("Find Ping", fullMap, ringSprite, routeArrowColor, 40f);
        fullPingImage = fullPing.GetComponent<Image>();
        fullPing.gameObject.SetActive(false);
        fullPlayer = NewImage("Player", fullMap, arrowSprite, Color.white, 30f);

        BuildFullMapSideBar(panel);
        ApplyFullZoom();

        var helpStrip = NewRect("Help Strip", panel);
        helpStrip.anchorMin = new Vector2(0f, 0f);
        helpStrip.anchorMax = new Vector2(1f, 0f);
        helpStrip.pivot = new Vector2(0.5f, 0f);
        helpStrip.sizeDelta = new Vector2(0f, 48f);
        var stripImage = helpStrip.gameObject.AddComponent<Image>();
        stripImage.color = new Color(0f, 0f, 0f, 0.75f);
        stripImage.raycastTarget = false;

        var help = NewText(MapHelp, panel, 26, TextAnchor.LowerCenter, Color.white);
        fullMapHelp = help;
        help.rectTransform.anchorMin = new Vector2(0f, 0f);
        help.rectTransform.anchorMax = new Vector2(1f, 0f);
        help.rectTransform.pivot = new Vector2(0.5f, 0f);
        help.rectTransform.sizeDelta = new Vector2(0f, 40f);
        help.rectTransform.anchoredPosition = new Vector2(0f, 6f);

        fullPanel.SetActive(false);
    }

    // Map info, bottom left corner: each kind of icon on the map with what it stands for. Built from what the
    // map actually shows: the shop / food icons (MapIcon, one row per name with up to three different icons, e.g. the food
    // stalls) and the blips of the other systems (helicopters, parachutes, airport, races, club, police). Rebuilt on opening
    // the map only when that set changed.
    struct LegendIcon
    {
        public Sprite sprite, back;
        public Color color, backColor;
        public bool glow;
        public Vector2 size;
    }

    void RefreshLegend()
    {
        if (!ShowMapInfo)
        {
            if (legendPanel != null) Destroy(legendPanel.gameObject);
            legendPanel = null;
            legendKey = null;
            return;
        }
        var entries = new List<KeyValuePair<string, List<LegendIcon>>>();
        void Add(string label, LegendIcon icon)
        {
            int at = entries.FindIndex(e => e.Key == label);
            if (at < 0) { entries.Add(new KeyValuePair<string, List<LegendIcon>>(label, new List<LegendIcon>())); at = entries.Count - 1; }
            var icons = entries[at].Value;
            if (icons.Count < 3 && !icons.Exists(i => i.sprite == icon.sprite)) icons.Add(icon);
        }

        Add("You", new LegendIcon { sprite = arrowSprite, color = Color.white, size = Vector2.one * 26f });
        Add("Destination", new LegendIcon { sprite = diamondSprite, color = markerColor, size = Vector2.one * 22f });
        Add("GPS route", new LegendIcon { color = routeArrowColor, size = new Vector2(30f, 7f) });
        Add("Your taxi", new LegendIcon { sprite = circleSprite, color = taxiColor, size = Vector2.one * 16f });
        foreach (var place in MapIcon.All)
            if (place != null && place.Shown && place.icon != null && !string.IsNullOrEmpty(place.label))
                Add(place.label, new LegendIcon { sprite = place.icon, color = place.tint, glow = true, size = Vector2.one * 26f });
        foreach (var blip in OpenworldCrime.UI.MapBlip.Active)
            if (blip != null && blip.Icon != null && blip.WorldRadius <= 0f && (ShowPlaceIcons || !IsPlaceBlip(blip)))
            {
                // Blips with their own background (the soft glow of the races and the club) look like the place icons;
                // the others sit on a coloured disc.
                bool glow = blip.BackgroundSprite != null;
                Add(BlipLabel(blip), new LegendIcon { sprite = blip.Icon, color = blip.IconColour, glow = glow, back = glow ? null : circleSprite, backColor = blip.BackgroundColour, size = Vector2.one * 26f });
            }

        var key = new System.Text.StringBuilder();
        foreach (var e in entries)
        {
            key.Append(e.Key);
            foreach (var i in e.Value) key.Append('|').Append(i.sprite != null ? i.sprite.GetInstanceID() : 0);
            key.Append(';');
        }
        if (legendPanel != null && key.ToString() == legendKey) return;
        legendKey = key.ToString();
        if (legendPanel != null) Destroy(legendPanel.gameObject);

        const float column = 256f, row = 38f, pad = 12f, title = 34f;
        int columns = entries.Count > 8 ? 3 : 2;
        int rows = (entries.Count + columns - 1) / columns;
        legendPanel = NewRect("Map Info", fullPanel.transform);
        legendPanel.anchorMin = legendPanel.anchorMax = legendPanel.pivot = new Vector2(0f, 0f);
        legendPanel.sizeDelta = new Vector2(column * columns + pad * 2f, title + rows * row + pad);
        legendPanel.anchoredPosition = new Vector2(20f, 58f);   // bottom left corner, above the help strip
        var bg = legendPanel.gameObject.AddComponent<Image>();
        bg.color = new Color(0.05f, 0.03f, 0.08f, 0.93f);
        bg.raycastTarget = false;

        var heading = NewText("MAP INFO", legendPanel, 20, TextAnchor.MiddleLeft, new Color(1f, 1f, 1f, 0.7f));
        heading.fontStyle = FontStyle.Bold;
        var h = heading.rectTransform;
        h.anchorMin = h.anchorMax = h.pivot = new Vector2(0f, 1f);
        h.sizeDelta = new Vector2(200f, title);
        h.anchoredPosition = new Vector2(pad + 4f, -2f);

        for (int index = 0; index < entries.Count; index++)
        {
            var holder = NewRect("Info " + entries[index].Key, legendPanel);
            holder.anchorMin = holder.anchorMax = holder.pivot = new Vector2(0f, 1f);
            holder.sizeDelta = new Vector2(column, row);
            holder.anchoredPosition = new Vector2(pad + (index % columns) * column, -(title + (index / columns) * row));
            var text = NewText(entries[index].Key, holder, 21, TextAnchor.MiddleLeft, Color.white).rectTransform;
            text.anchorMin = text.anchorMax = text.pivot = new Vector2(0f, 0.5f);
            text.sizeDelta = new Vector2(column - 100f, row);
            text.anchoredPosition = new Vector2(98f, 0f);

            var icons = entries[index].Value;
            for (int slot = 0; slot < icons.Count; slot++)
            {
                var i = icons[slot];
                RectTransform icon;
                if (i.glow) icon = NewGlowIcon("Icon", holder, i.sprite, i.color, i.size.x);
                else if (i.back != null)
                {
                    icon = NewImage("Icon", holder, i.back, i.backColor, i.size.x);
                    NewImage("Symbol", icon, i.sprite, i.color, i.size.x * 0.72f).GetComponent<Image>().preserveAspect = true;
                }
                else
                {
                    icon = NewImage("Icon", holder, i.sprite, i.color, 1f);
                    icon.sizeDelta = i.size;
                }
                icon.anchorMin = icon.anchorMax = new Vector2(0f, 0.5f);
                icon.anchoredPosition = new Vector2(16f + slot * 28f, 0f);
            }
        }
    }

    // What a blip stands for, from its icon (the blips have no name of their own), else from its object's name.
    static string BlipLabel(OpenworldCrime.UI.MapBlip blip)
    {
        for (var t = blip.transform; t != null; t = t.parent)
            if (t.name.IndexOf("Police", System.StringComparison.OrdinalIgnoreCase) >= 0) return "Police";
        string icon = blip.Icon.name;
        if (icon.Contains("Helipad")) return "Helicopter";
        if (icon.Contains("Parachute")) return "Parachute";
        if (icon.Contains("Airport")) return "Airport";
        if (icon.Contains("RaceFlag")) return "Street race";
        if (icon.Contains("Club")) return "Night club";
        string name = blip.name == "Map Icon" && blip.transform.parent != null ? blip.transform.parent.name : blip.name;
        if (name.StartsWith("MissionMarker")) return "Mission";      // the story missions' "?" and objective markers
        int cut = name.IndexOf(" - ");
        if (cut > 0) name = name.Substring(0, cut);
        cut = name.IndexOf(" (");
        if (cut > 0) name = name.Substring(0, cut);
        return name;
    }

    void BuildFullMapSideBar(RectTransform panel)
    {
        var bar = NewRect("Side Bar", panel);
        bar.anchorMin = bar.anchorMax = new Vector2(1f, 0.5f);
        bar.sizeDelta = new Vector2(96f, 520f);
        bar.anchoredPosition = new Vector2(-72f, 0f);
        bar.gameObject.AddComponent<Image>().color = new Color(0.14f, 0.14f, 0.14f, 1f);

        findPlayerButton = NewImage("Find Player", bar, circleSprite, new Color(0.26f, 0.26f, 0.26f, 1f), 68f);
        findPlayerButton.anchoredPosition = new Vector2(0f, 205f);
        NewImage("Player Icon", findPlayerButton, personSprite, routeArrowColor, 44f);
        BarLabel("Find me", bar, 155f, 18);

        zoomInButton = NewRect("Zoom In", bar);
        zoomInButton.sizeDelta = new Vector2(60f, 44f);
        zoomInButton.anchoredPosition = new Vector2(0f, 112f);
        BarLabel("+", zoomInButton, 0f, 38);

        zoomOutButton = NewRect("Zoom Out", bar);
        zoomOutButton.sizeDelta = new Vector2(60f, 44f);
        zoomOutButton.anchoredPosition = new Vector2(0f, -222f);
        BarLabel("−", zoomOutButton, 0f, 38);

        fullSliderArea = NewRect("Zoom Slider", bar);
        fullSliderArea.sizeDelta = new Vector2(72f, 270f);
        fullSliderArea.anchoredPosition = new Vector2(0f, -55f);
        fullSliderTrack = NewImage("Track", fullSliderArea, null, new Color(0.6f, 0.6f, 0.6f, 1f), 1f);
        fullSliderTrack.sizeDelta = new Vector2(8f, 240f);
        fullSliderKnob = NewImage("Knob", fullSliderArea, circleSprite, Color.white, 30f);
    }

    void BuildMessages()
    {
        messageText = NewText("", canvas.transform, 34, TextAnchor.MiddleCenter, Color.white);
        var m = messageText.rectTransform;
        m.anchorMin = m.anchorMax = new Vector2(0.5f, 1f);
        m.pivot = new Vector2(0.5f, 1f);
        m.sizeDelta = new Vector2(1400f, 60f);
        m.anchoredPosition = new Vector2(0f, -70f);
        AddShadow(messageText);
        messageText.enabled = false;

        hintText = NewText("M: open map", canvas.transform, 26, TextAnchor.LowerCenter, Color.white);
        var h = hintText.rectTransform;
        h.anchorMin = h.anchorMax = new Vector2(0.5f, 0f);
        h.pivot = new Vector2(0.5f, 0f);
        h.sizeDelta = new Vector2(1200f, 44f);
        h.anchoredPosition = new Vector2(0f, 36f);
        AddShadow(hintText);
    }

    // A small dark panel at the top of the screen: a pink caption and the district's name.
    void BuildPlaceBanner()
    {
        placeBanner = NewRect("Place Banner", canvas.transform);
        placeBanner.anchorMin = placeBanner.anchorMax = new Vector2(0.5f, 1f);
        placeBanner.pivot = new Vector2(0.5f, 1f);
        placeBanner.sizeDelta = new Vector2(420f, 78f);
        placeBanner.anchoredPosition = new Vector2(0f, -150f);
        placeBannerGroup = placeBanner.gameObject.AddComponent<CanvasGroup>();
        placeBannerGroup.blocksRaycasts = placeBannerGroup.interactable = false;
        var back = placeBanner.gameObject.AddComponent<Image>();
        back.color = new Color(0.07f, 0.04f, 0.1f, 0.82f);
        back.raycastTarget = false;

        var accent = NewImage("Accent", placeBanner, null, fullMapGlow, 1f);
        accent.anchorMin = new Vector2(0f, 0f);
        accent.anchorMax = new Vector2(1f, 0f);
        accent.pivot = new Vector2(0.5f, 0f);
        accent.sizeDelta = new Vector2(0f, 4f);
        accent.anchoredPosition = Vector2.zero;

        var caption = NewText("NOW ENTERING", placeBanner, 15, TextAnchor.MiddleCenter, fullMapGlow);
        caption.fontStyle = FontStyle.Bold;
        caption.rectTransform.anchorMin = caption.rectTransform.anchorMax = new Vector2(0.5f, 1f);
        caption.rectTransform.sizeDelta = new Vector2(400f, 20f);
        caption.rectTransform.anchoredPosition = new Vector2(0f, -17f);

        placeBannerText = NewText("", placeBanner, 32, TextAnchor.MiddleCenter, Color.white);
        placeBannerText.fontStyle = FontStyle.Bold;
        placeBannerText.rectTransform.sizeDelta = new Vector2(600f, 40f);
        placeBannerText.rectTransform.anchoredPosition = new Vector2(0f, -8f);
        AddShadow(placeBannerText);
        placeBanner.gameObject.SetActive(false);
    }

    /// <summary>Shows a district's name in the banner for a few seconds.</summary>
    public void ShowPlaceBanner(string placeName)
    {
        placeBannerText.text = placeName.ToUpperInvariant();
        placeBanner.sizeDelta = new Vector2(Mathf.Max(300f, placeBannerText.preferredWidth + 90f), placeBanner.sizeDelta.y);
        placeBannerAt = Time.unscaledTime;
    }

    // Driving: to the right of the car on screen and a little up (the km/h readout is on its left), off the touch buttons.
    // On foot: top centre.
    Vector2 bannerAt, bannerVelocity;
    bool bannerBesideCar;
    static readonly Vector2 BannerBesideCar = new Vector2(14f, 158f);

    void PlacePlaceBanner(float slide)
    {
        float scale = canvas.scaleFactor;
        var car = CarSideHud.PlayerCar();
        if (car != null && CarSideHud.TryBeside(car, BannerBesideCar, scale, out Vector2 at))
        {
            placeBanner.pivot = new Vector2(0f, 0.5f);
            at = CarSideHud.KeepClear(at, placeBanner.rect.size * scale, placeBanner.pivot, 14f * scale, 30f * scale, canvas);
            if (!bannerBesideCar) { bannerAt = at; bannerVelocity = Vector2.zero; }
            else bannerAt = Vector2.SmoothDamp(bannerAt, at, ref bannerVelocity, 0.14f, Mathf.Infinity, Time.unscaledDeltaTime);
            bannerBesideCar = true;
            placeBanner.position = new Vector3(bannerAt.x, bannerAt.y + slide * 12f * scale, 0f);
            return;
        }
        bannerBesideCar = false;
        placeBanner.pivot = new Vector2(0.5f, 1f);
        placeBanner.anchoredPosition = new Vector2(0f, -150f + slide * 12f);
    }

    void UpdatePlaceBanner(IGamePlayer player)
    {
        // Fades in, holds, fades out; hidden while the map or a menu is up.
        float t = Time.unscaledTime - placeBannerAt;
        float alpha = t < 0.25f ? t / 0.25f : t < placeBannerSeconds ? 1f : 1f - (t - placeBannerSeconds) / 0.6f;
        if (IsMapOpen || GamePlayer.MenuOpen) alpha = 0f;
        alpha = Mathf.Clamp01(alpha);
        placeBannerGroup.alpha = alpha;
        if (placeBanner.gameObject.activeSelf != alpha > 0f) placeBanner.gameObject.SetActive(alpha > 0f);
        if (alpha > 0f) PlacePlaceBanner(1f - Mathf.Clamp01(t / 0.25f));
        else bannerBesideCar = false;

        if (Time.unscaledTime < nextPlaceCheck) return;
        nextPlaceCheck = Time.unscaledTime + 0.25f;
        // Cutscenes and menus: the place is noticed once the player is back in charge.
        if (IsMapOpen || GamePlayer.MenuOpen || IntroMission.InCutscene || !(player.ControlEnabled || GamePlayer.InVehicle)) return;
        int place = mapData.PlaceIndexAt(player.transform.position);
        if (place == currentPlace) return;
        currentPlace = place;
        if (place < 0) return;
        // Going back and forth over a border doesn't repeat the banner.
        float shown;
        if (placeShownAt.TryGetValue(place, out shown) && Time.unscaledTime - shown < 45f) return;
        placeShownAt[place] = Time.unscaledTime;
        ShowPlaceBanner(mapData.places[place].name);
    }

    static void AddShadow(Text text)
    {
        var shadow = text.gameObject.AddComponent<Shadow>();
        shadow.effectColor = new Color(0f, 0f, 0f, 0.9f);
        shadow.effectDistance = new Vector2(2f, -2f);
    }

    UIRouteLine NewRoute(string name, RectTransform parent, float thickness)
    {
        var rect = NewRect(name, parent);
        rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.sizeDelta = parent.sizeDelta;
        var route = rect.gameObject.AddComponent<UIRouteLine>();
        route.thickness = thickness;
        route.color = routeArrowColor;
        route.raycastTarget = false;
        return route;
    }

    static RectTransform NewRect(string name, Transform parent)
    {
        var go = new GameObject(name, typeof(RectTransform));
        var rect = go.GetComponent<RectTransform>();
        rect.SetParent(parent, false);
        return rect;
    }

    // An icon with a soft halo behind it: an empty holder (positioned like any icon) with the glow, then the icon.
    RectTransform NewGlowIcon(string name, Transform parent, Sprite sprite, Color color, float size)
    {
        var holder = NewRect(name, parent);
        holder.sizeDelta = Vector2.one * size;
        if (iconGlow.a > 0f) NewImage("Glow", holder, glowSprite, iconGlow, size * 1.9f);
        NewImage("Icon", holder, sprite, color, size).GetComponent<Image>().preserveAspect = true;
        return holder;
    }

    // The full map: the finished look baked with the road map (Game > Bake Road Map), or built here from the road map.
    Texture2D MakeFullMapTexture()
    {
        if (mapData.fullMap != null)
        {
            fullMapEdgeColor = mapData.fullMapEdge;
            return mapData.fullMap;
        }
        int size = Mathf.Min(mapData.roadMap.width, 1024);
        var copy = RenderTexture.GetTemporary(size, size, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
        Graphics.Blit(mapData.roadMap, copy);
        var previous = RenderTexture.active;
        RenderTexture.active = copy;
        var texture = new Texture2D(size, size, TextureFormat.RGBA32, true);
        texture.wrapMode = TextureWrapMode.Clamp;
        texture.ReadPixels(new Rect(0f, 0f, size, size), 0, 0);
        RenderTexture.active = previous;
        RenderTexture.ReleaseTemporary(copy);

        texture.SetPixels32(ComposeFullMap(texture.GetPixels32(), size, mapData.worldSize, out fullMapEdgeColor));
        texture.Apply(true, true);
        return texture;
    }

    /// <summary>
    /// The full map's look from road map pixels (R roads, G buildings, B land; see MiniMapData): roads on a deep purple
    /// ground, buildings seen from above with a light rim and a short shadow, and a soft pink glow around the city.
    /// </summary>
    public Color32[] ComposeFullMap(Color32[] source, int size, float worldSize, out Color edgeColour)
    {
        int count = size * size;
        var pixels = new Color32[count];
        var road = new float[count];
        var glow = new float[count];
        var building = new bool[count];
        var land = new bool[count];
        for (int i = 0; i < count; i++)
        {
            road[i] = Mathf.InverseLerp(34f, 168f, source[i].r);
            glow[i] = road[i] > 0.05f ? 1f : 0f;
            building[i] = source[i].g > 127;
            land[i] = source[i].b > 127;
        }
        Blur(glow, size, Mathf.Max(1, Mathf.RoundToInt(fullMapGlowReach / worldSize * size)));

        // Outside the city: empty ground reachable from the texture's border without crossing a road or land (flood fill).
        // The blocks enclosed by roads (and the airport island) stay dark; only the space around the city glows.
        var outside = new float[count];
        var queue = new Queue<int>();
        System.Action<int> seed = i => { if (outside[i] == 0f && road[i] < 0.05f && !land[i]) { outside[i] = 1f; queue.Enqueue(i); } };
        for (int k = 0; k < size; k++) { seed(k); seed((size - 1) * size + k); seed(k * size); seed(k * size + size - 1); }
        while (queue.Count > 0)
        {
            int i = queue.Dequeue(), x = i % size, y = i / size;
            if (x > 0) seed(i - 1);
            if (x < size - 1) seed(i + 1);
            if (y > 0) seed(i - size);
            if (y < size - 1) seed(i + size);
        }
        Blur(outside, size, 2); // soft edge where it meets the roads

        // Buildings cast a short, soft shadow towards the bottom right.
        int shift = Mathf.Max(1, Mathf.RoundToInt(3f / worldSize * size));
        var shadow = new float[count];
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                int sx = x - shift, sy = y + shift;
                if (sx >= 0 && sy < size && building[sy * size + sx]) shadow[y * size + x] = 1f;
            }
        Blur(shadow, size, 1);

        float fade = size * 0.03f;
        for (int i = 0; i < count; i++)
        {
            int x = i % size, y = i / size;
            // Fade to the panel's colour at the texture's edge so the map has no visible border.
            float edge = Mathf.Clamp01(Mathf.Min(Mathf.Min(x, size - 1 - x), Mathf.Min(y, size - 1 - y)) / fade);
            float g = Mathf.Clamp01(glow[i] * 1.6f);
            float pink = Mathf.Clamp01(g * g * (3f - 2f * g) * 1.1f + 0.22f) * outside[i] * edge;
            Color colour = Color.Lerp(fullMapGround, fullMapGlow, pink);
            if (building[i])
            {
                bool rim = x == 0 || y == 0 || x == size - 1 || y == size - 1 ||
                           !building[i - 1] || !building[i + 1] || !building[i - size] || !building[i + size];
                colour = rim ? fullMapBuildingEdge : fullMapBuilding;
            }
            else colour = Color.Lerp(colour, Color.black, shadow[i] * 0.45f);
            pixels[i] = Color.Lerp(colour, fullMapRoad, road[i]);
        }
        edgeColour = pixels[0];
        return pixels;
    }

    static RectTransform NewImage(string name, Transform parent, Sprite sprite, Color color, float size)
    {
        var rect = NewRect(name, parent);
        rect.sizeDelta = Vector2.one * size;
        var image = rect.gameObject.AddComponent<Image>();
        image.sprite = sprite;
        image.color = color;
        image.raycastTarget = false;
        return rect;
    }

    Text NewText(string content, Transform parent, int size, TextAnchor anchor, Color color)
    {
        var rect = NewRect("Text", parent);
        var text = rect.gameObject.AddComponent<Text>();
        text.font = font;
        text.text = content;
        text.fontSize = size;
        text.alignment = anchor;
        text.color = color;
        text.raycastTarget = false;
        text.horizontalOverflow = HorizontalWrapMode.Overflow;
        text.verticalOverflow = VerticalWrapMode.Overflow;
        return text;
    }

    static Sprite MakeSprite(int size, System.Func<float, float, float> alpha)
    {
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        tex.wrapMode = TextureWrapMode.Clamp;
        tex.filterMode = FilterMode.Bilinear;
        var pixels = new Color32[size * size];
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                byte a = (byte)(Mathf.Clamp01(alpha((x + 0.5f) / size, (y + 0.5f) / size)) * 255f);
                pixels[y * size + x] = new Color32(255, 255, 255, a);
            }
        }
        tex.SetPixels32(pixels);
        tex.Apply();
        return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f));
    }
}
