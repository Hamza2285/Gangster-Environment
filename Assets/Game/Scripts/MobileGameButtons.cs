using System.Collections.Generic;
using OpenworldCrime.Controls;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using UnityStandardAssets.CrossPlatformInput;

// The game's own on-screen buttons for phones, next to the combat and driving controls (Touch Controls, RCC):
// ENTER CAR / STEAL CAR / RIDE BIKE when standing at a vehicle, TAXI and the character picture (hold to switch) on foot, MAP and START MISSION (in an ambulance, when a mission is on offer) in a vehicle,
// CLOSE while the map is open, and the taxi's GET IN / WATCH / SKIP / BACK / CAMERA when the taxi asks for them. Each button
// presses the same action as its key through CrossPlatformInputManager (see GameInput). Only the buttons that make sense right
// now are shown, and only in mobile mode. Styled like the Touch Controls buttons; starts by itself with the touch controls.
public class MobileGameButtons : MonoBehaviour
{
    class Button
    {
        public GameObject root;
        public System.Func<bool> visible;
    }

    readonly List<Button> buttons = new List<Button>();
    ControlsModeManager controls;
    GameMapUI map;
    TaxiService taxi;
    AmbulanceMission mission;
    Sprite knob;
    Font font;
    GameObject canvasRoot;

    // A build starts in the Splash scene (no touch controls there): the gameplay scene comes later, so every scene load is
    // checked, not only the first (only the editor starts straight in the gameplay scene).
    static bool hooked;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetHook() => hooked = false;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        if (!hooked) { hooked = true; SceneManager.sceneLoaded += (scene, mode) => TryCreate(); }
        TryCreate();
    }

    static void TryCreate()
    {
        if (FindFirstObjectByType<MobileGameButtons>() != null) return;
        if (FindFirstObjectByType<ControlsModeManager>(FindObjectsInactive.Include) == null) return;
        new GameObject("Mobile Game Buttons").AddComponent<MobileGameButtons>();
    }

    void Start()
    {
        controls = FindFirstObjectByType<ControlsModeManager>(FindObjectsInactive.Include);
        map = FindFirstObjectByType<GameMapUI>();
        taxi = FindFirstObjectByType<TaxiService>();
        mission = FindFirstObjectByType<AmbulanceMission>();
        FindStyle();
        Build();
    }

    // A round disc with a light rim, in the look of the icon buttons (Game_Play_buttons sheet); the font of the touch buttons.
    // (The touch buttons now carry icons, so their art can no longer be borrowed for these labelled buttons.)
    void FindStyle()
    {
        knob = MakeDisc();
        foreach (var text in FindObjectsByType<Text>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (text.transform.parent == null || text.transform.parent.name != "Jump") continue;
            font = text.font;
            break;
        }
        if (font == null) font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
    }

    static Sprite MakeDisc()
    {
        const int size = 128;
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        float r = size * 0.5f;
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(r, r));
                float edge = Mathf.Clamp01(r - d);                                   // soft outer edge
                float rim = Mathf.Clamp01(1f - Mathf.Abs(d - (r - 5f)) / 2.5f);      // light ring just inside it
                float fill = d < r - 5f ? 0.82f : 0f;
                float a = Mathf.Max(fill, rim) * edge;
                float v = Mathf.Lerp(0.85f, 1f, rim);
                tex.SetPixel(x, y, new Color(v, v, v, a));
            }
        tex.Apply();
        return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
    }

    void Build()
    {
        canvasRoot = new GameObject("Mobile Game Buttons Canvas");
        canvasRoot.transform.SetParent(transform, false);
        var canvas = canvasRoot.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 1100;   // above the full map, the character wheel, the taxi screens and the touch controls
        var scaler = canvasRoot.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;
        canvasRoot.AddComponent<GraphicRaycaster>();

        Color dark = new Color(0.2f, 0.2f, 0.2f, 0.65f);
        Color yellow = new Color(0.85f, 0.62f, 0.1f, 0.7f);
        Color pink = new Color(0.8f, 0.3f, 0.6f, 0.65f);
        Color green = new Color(0.15f, 0.5f, 0.2f, 0.7f);
        Color red = new Color(0.85f, 0.15f, 0.15f, 0.8f);
        Color blue = new Color(0.1f, 0.35f, 0.8f, 0.65f);

        // The minimap itself (top left): tap it to open the full map. Invisible; follows the minimap each frame.
        // It opens the map directly (on some phones the press through the M_Map input never reached the map).
        minimapHotspot = Add("", "", new Vector2(0f, 1f), new Vector2(175f, -245f), 280f, Color.clear, 10, () => Free() && !MapOpen());
        minimapHotspot.graphic = null;   // no press flash
        minimapHotspot.onPress = () => { if (map != null) map.OpenFullMap(); };
        // Standing at a vehicle: get in (replaces Touch Controls' always-on CAR button, same input).
        enterButton = Add("ENTER\nCAR", "M_Vehicle", new Vector2(1f, 0f), new Vector2(-130f, 550f), 135f, new Color(0.15f, 0.5f, 0.2f, 0.75f), 22,
            () => Free() && !MapOpen() && FocusedVehicle() != null);   // FocusedVehicle: only on foot
        // The tap asks for the get-in directly (not through the input), so it also works for a car found by the fallback search.
        enterButton.action = "";
        enterButton.onPress = EnterFocusedVehicle;
        // Whatever the player can interact with right now (buy food at a beach cart, enter a shop): its own label, the interact input.
        actionButton = Add("ACTION", "M_Interact", new Vector2(0.5f, 0f), new Vector2(0f, 330f), 160f, new Color(0.85f, 0.45f, 0.1f, 0.8f), 22,
            () => Free() && !MapOpen() && !GamePlayer.InVehicle && FocusPrompt() != null && !GamePromptShown());
        // On foot, beside the minimap (top left; tapping the minimap opens the full map).
        var taxiButton = Add("TAXI", "M_Taxi", new Vector2(0f, 1f), new Vector2(395f, -170f), 100f, yellow, 20, () => Free() && !MapOpen() && !GamePlayer.InVehicle && (TaxiIdle() ? TaxiService.CanWhistle : taxi.CanWhistleAgain));
        Draw(taxiButton, Art("Taxi"));
        besideMinimap.Add(taxiButton);
        besideMinimap.Add(Add("HORN", "M_Horn", new Vector2(0f, 1f), new Vector2(395f, -170f), 100f, yellow, 20,
            () => Free() && !MapOpen() && GamePlayer.InVehicle && !OpenworldCrime.UI.CarTouchLayout.HornOnBar));   // cars and bikes: on the quick bar
        // The picture of whoever is being played. Hold it: the character wheel opens; drag onto a character and let go to switch.
        switchButton = Add("SWITCH", "M_Switch", new Vector2(0f, 1f), new Vector2(395f, -285f), 96f, pink, 18,
            () => (Free() || WheelOpen()) && !MapOpen() && !GamePlayer.InVehicle && CanSwitch());
        switchButton.reportsPointer = true;
        besideMinimap.Add(switchButton);

        // (No SCOPE button: the user asked for it to go. Scoped guns still aim with AIM.)

        // The ambulance: start a paramedic mission (beside the vehicle EXIT button).
        Add("START\nMISSION", "M_Mission", new Vector2(1f, 1f), new Vector2(-335f, -420f), 170f, red, 24, () => GamePlayer.InVehicle && !MapOpen() && mission != null && mission.OfferingStart);

        // The full map: close it.
        Add("EXIT\nMAP", "M_Cancel", new Vector2(1f, 1f), new Vector2(-110f, -110f), 110f, dark, 20, () => MapOpen() && !TaxiStateIs(TaxiService.State.ChoosingTrip, TaxiService.State.Watching, TaxiService.State.Arriving));   // always while the map is open, except during a taxi ride

        // The taxi.
        Add("GET IN", "M_Enter", new Vector2(0.5f, 0f), new Vector2(0f, 200f), 150f, green, 26, () => TaxiStateIs(TaxiService.State.TaxiWaiting) && taxi.PlayerAtTaxi && !MapOpen() && !GamePlayer.InVehicle);
        Add("WATCH", "M_Watch", new Vector2(0.5f, 0f), new Vector2(-190f, 200f), 140f, blue, 22, () => TaxiStateIs(TaxiService.State.ChoosingTrip));
        Add("SKIP", "M_Skip", new Vector2(0.5f, 0f), new Vector2(0f, 200f), 140f, green, 22, () => TaxiStateIs(TaxiService.State.ChoosingTrip));
        Add("BACK", "M_Cancel", new Vector2(0.5f, 0f), new Vector2(190f, 200f), 140f, dark, 22, () => TaxiStateIs(TaxiService.State.ChoosingTrip));
        Add("SKIP\nRIDE", "M_Enter", new Vector2(0.5f, 0f), new Vector2(-110f, 200f), 140f, green, 22, () => TaxiStateIs(TaxiService.State.Watching));
        Add("CAMERA", "M_Camera", new Vector2(0.5f, 0f), new Vector2(110f, 200f), 140f, dark, 20, () => TaxiStateIs(TaxiService.State.Watching));
    }

    // ------------------------------------------------------------------ the button art (Assets/Game_Play_Final.png)

    static Sprite Art(string name) => Resources.Load<Sprite>("UI/HudButtons/" + name);

    // The button's own picture instead of the labelled disc (which stays when the picture is missing).
    static void Draw(TapButton button, Sprite sprite)
    {
        if (sprite == null) return;
        var image = button.GetComponent<Image>();
        image.sprite = sprite;
        image.preserveAspect = true;
        image.color = new Color(1f, 1f, 1f, 0.92f);
        button.GetComponentInChildren<Text>(true).enabled = false;
    }

    PlayableCharacter pictured;

    // SWITCH shows the character being played.
    void UpdateSwitchPicture()
    {
        var switcher = CharacterSwitcher.Instance;
        var who = switcher != null ? switcher.Current : null;
        if (switchButton == null || who == null || who == pictured) return;
        pictured = who;
        Draw(switchButton, Art(who.id + "_on"));
    }

    TapButton switchButton, scopeButton, minimapHotspot, enterButton, actionButton;
    // TAXI / HORN / SWITCH sit just right of the minimap, whatever its shape and width.
    readonly List<TapButton> besideMinimap = new List<TapButton>();
    Text actionLabel;
    OpenworldCrime.Player.PlayerInteractionController interactionFocus;
    Text enterLabel;
    GameObject touchCarButton;
    GameObject rccControls;

    TapButton Add(string label, string action, Vector2 anchor, Vector2 position, float size, Color colour, int fontSize, System.Func<bool> visible)
    {
        var go = new GameObject(label.Replace("\n", " "), typeof(RectTransform));
        go.transform.SetParent(canvasRoot.transform, false);
        var rect = (RectTransform)go.transform;
        rect.anchorMin = rect.anchorMax = anchor;
        rect.anchoredPosition = position;
        rect.sizeDelta = new Vector2(size, size);
        var image = go.AddComponent<Image>();
        image.sprite = knob;
        image.color = colour;
        var tap = go.AddComponent<TapButton>();
        tap.action = action;
        tap.graphic = image;

        var text = new GameObject("Label", typeof(RectTransform));
        text.transform.SetParent(go.transform, false);
        var textRect = (RectTransform)text.transform;
        textRect.anchorMin = Vector2.zero;
        textRect.anchorMax = Vector2.one;
        textRect.offsetMin = textRect.offsetMax = Vector2.zero;
        var t = text.AddComponent<Text>();
        t.font = font;
        t.text = label;
        t.fontSize = fontSize;
        t.fontStyle = FontStyle.Bold;
        t.alignment = TextAnchor.MiddleCenter;
        t.color = Color.white;
        t.raycastTarget = false;
        go.SetActive(false);
        buttons.Add(new Button { root = go, visible = visible });
        return tap;
    }

    void Update()
    {
        if (taxi == null) taxi = TaxiService.Instance;
        bool mobile = controls != null && controls.IsMobile;
        if (canvasRoot.activeSelf != mobile) canvasRoot.SetActive(mobile);
        if (!mobile) return;
        if (GamePlayer.InVehicle) LayOutCarDashboard();
        if (scopeButton != null) scopeButton.action = ScopeAction();
        FollowMinimap();
        UpdateEnterButton();
        UpdateActionButton();
        UpdateOnFootControls();
        UpdateSwitchPicture();
        // The finger on SWITCH steers the character wheel.
        CharacterWheelUI.TouchPoint = switchButton != null && switchButton.Held ? switchButton.Pointer : (Vector2?)null;
        foreach (var b in buttons)
        {
            bool show = SafeVisible(b.visible) || b.root.GetComponent<TapButton>().Held;
            if (b.root.activeSelf != show)
            {
                if (!show) b.root.GetComponent<TapButton>().Release();
                b.root.SetActive(show);
            }
        }
    }

    // The HUD's "Enter / Steal Vehicle" prompt (UIManager) shows on phones too: a tap on it gets in, like the door button.
    bool vehiclePromptWired;
    void WireVehiclePrompt()
    {
        if (vehiclePromptWired) return;
        foreach (var image in FindObjectsByType<Image>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (image.name != "VehiclePrompt") continue;
            image.raycastTarget = true;
            var tap = image.GetComponent<TapButton>();
            if (tap == null) tap = image.gameObject.AddComponent<TapButton>();
            tap.action = "M_Vehicle";
            tap.graphic = image;
            vehiclePromptWired = true;
            break;
        }
    }

    // The vehicle the current character could get into right now (Ghost's PlayerVehicleInteraction picks it), or null.
    static OpenworldCrime.Vehicles.IVehicleInteractionTarget FocusedVehicle()
    {
        var player = GamePlayer.Current;
        if (player == null) return null;
        var interaction = player.transform.GetComponent<OpenworldCrime.Player.PlayerVehicleInteraction>();
        if (interaction == null || interaction.State != OpenworldCrime.Player.VehicleInteractionState.OnFoot) return null;
        var target = interaction.FocusedVehicle;
        if (target != null && (target as Object) != null && target.CanEnter) return target;
        return NearbyVehicle(player.transform.position);
    }

    static void EnterFocusedVehicle()
    {
        var player = GamePlayer.Current;
        var interaction = player != null ? player.transform.GetComponent<OpenworldCrime.Player.PlayerVehicleInteraction>() : null;
        var target = FocusedVehicle();
        if (interaction != null && target != null) interaction.RequestEnter(target);
    }

    // Fallback when the vehicle interaction has nothing in focus (its trigger events can be missed): the enterable vehicle whose
    // body is within reach of the player, looked up a few times a second.
    const float NearbyReach = 1.8f;
    static readonly Collider[] nearbyHits = new Collider[48];
    static OpenworldCrime.Vehicles.IVehicleInteractionTarget nearbyCache;
    static float nextNearbyScan;

    static OpenworldCrime.Vehicles.IVehicleInteractionTarget NearbyVehicle(Vector3 position)
    {
        if (Time.unscaledTime >= nextNearbyScan)
        {
            nextNearbyScan = Time.unscaledTime + 0.25f;
            nearbyCache = null;
            float best = NearbyReach * NearbyReach;
            Vector3 centre = position + Vector3.up;
            int count = Physics.OverlapSphereNonAlloc(centre, 4.5f, nearbyHits, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                var hit = nearbyHits[i];
                if (hit == null) continue;
                var target = hit.GetComponentInParent<OpenworldCrime.Vehicles.IVehicleInteractionTarget>();
                if (target == null || (target as Object) == null || !target.CanEnter) continue;
                Vector3 toBody = hit.bounds.ClosestPoint(centre) - centre;   // bounds: mesh colliders may be non-convex
                toBody.y = 0f;
                if (toBody.sqrMagnitude < best) { best = toBody.sqrMagnitude; nearbyCache = target; }
            }
        }
        return nearbyCache != null && (nearbyCache as Object) != null && nearbyCache.CanEnter ? nearbyCache : null;
    }

    static bool IsBike(Transform vehicle)
    {
        if (vehicle.GetComponentInParent<OpenworldCrime.Vehicles.TrafficBikeAdapter>() != null) return true;
        if (vehicle.GetComponentInParent<OpenworldCrime.Vehicles.BikeMountAnimations>() != null) return true;
        var controller = vehicle.GetComponentInParent<OpenworldCrime.Vehicles.IVehicleController>();
        return controller != null && controller.UsesQuickMount;
    }

    void UpdateEnterButton()
    {
        // Touch Controls' own CAR button is always on; the contextual one here takes its place.
        if (touchCarButton == null)
            foreach (var b in FindObjectsByType<VirtualButton>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (b.name == "Vehicle") touchCarButton = b.gameObject;
        if (touchCarButton != null && touchCarButton.activeSelf) touchCarButton.SetActive(false);
        WireVehiclePrompt();

        if (enterButton == null) return;
        if (enterLabel == null) enterLabel = enterButton.GetComponentInChildren<Text>(true);
        var target = FocusedVehicle();
        if (target == null || enterLabel == null) return;
        bool bike = IsBike(target.transform);
        bool steal = target.EntryPrompt == OpenworldCrime.Vehicles.VehicleEntryPrompt.Steal;
        string label = bike ? (steal ? "STEAL\nBIKE" : "RIDE\nBIKE") : (steal ? "STEAL\nCAR" : "ENTER\nCAR");
        if (enterLabel.text != label) enterLabel.text = label;

        // Every vehicle (cars and bikes, steal or enter): the get-in door icon of the controls sheet, where the mock puts it.
        // The labelled disc is only a fallback when the sheet's icon is missing.
        var image = enterButton.GetComponent<Image>();
        var rect = (RectTransform)enterButton.transform;
        Sprite door = GameButtonStyle.EnterCar;
        bool icon = door != null;
        image.sprite = icon ? door : knob;
        image.preserveAspect = icon;
        image.color = icon ? new Color(1f, 1f, 1f, 0.92f) : new Color(0.15f, 0.5f, 0.2f, 0.75f);
        enterLabel.enabled = !icon;
        rect.anchoredPosition = icon ? new Vector2(1455f - 1920f, 1080f - 460f) : new Vector2(-130f, 550f);
        rect.sizeDelta = Vector2.one * (icon ? 132f : 135f);
    }

    // The touch combat buttons and stick mean nothing while the player has no control (seated in the club, shop screens,
    // riding in a taxi): hidden then, so they don't sit under those screens' own buttons.
    CanvasGroup onFootGroup;
    OpenworldCrime.Club.ClubPlayerSeating clubSeating;
    float nextSeatLookup;

    void UpdateOnFootControls()
    {
        if (onFootGroup == null)
        {
            var touch = GameObject.Find("Touch Controls");
            var onFoot = touch != null ? touch.transform.Find("OnFootControls") : null;
            if (onFoot == null) return;
            onFootGroup = onFoot.GetComponent<CanvasGroup>();
            if (onFootGroup == null) onFootGroup = onFoot.gameObject.AddComponent<CanvasGroup>();
            var jump = onFoot.Find("Jump");
            var jumpImage = jump != null ? jump.GetComponent<Image>() : null;
            var jumpArt = Art("Jump");
            if (jumpImage != null && jumpArt != null) jumpImage.sprite = jumpArt;
        }
        // Sitting in the club keeps the player's control on (the club's own buttons work then): asked separately.
        if (clubSeating == null && Time.unscaledTime >= nextSeatLookup)
        {
            clubSeating = FindFirstObjectByType<OpenworldCrime.Club.ClubPlayerSeating>();
            nextSeatLookup = Time.unscaledTime + 1f;
        }
        var player = GamePlayer.Current;
        bool seated = clubSeating != null && clubSeating.IsSeated;
        bool canAct = (player == null || player.ControlEnabled) && !seated;
        onFootGroup.alpha = canAct ? 1f : 0f;
        onFootGroup.blocksRaycasts = onFootGroup.interactable = canAct;
    }

    // The prompt of the interactable in focus ("Buy food ($20)"), or null.
    string FocusPrompt()
    {
        var player = GamePlayer.Current;
        if (player == null) return null;
        if (interactionFocus == null || interactionFocus.transform != player.transform)
            interactionFocus = player.transform.GetComponent<OpenworldCrime.Player.PlayerInteractionController>();
        var focus = interactionFocus != null && interactionFocus.isActiveAndEnabled ? interactionFocus.CurrentFocus : null;
        return focus != null && (focus as Object) != null ? focus.InteractionPrompt : null;
    }

    void UpdateActionButton()
    {
        if (actionButton == null) return;
        if (actionLabel == null) actionLabel = actionButton.GetComponentInChildren<Text>(true);
        string prompt = FocusPrompt();
        if (prompt == null || actionLabel == null) return;
        // The pink button of the UI art with the whole prompt on one line ("Buy food ($20)"), or the old disc without the art.
        var image = actionButton.GetComponent<Image>();
        if (!actionStyled && GameButtonStyle.Button(image))
        {
            actionStyled = true;
            ((RectTransform)actionButton.transform).sizeDelta = new Vector2(440f, 88f);
            actionLabel.fontSize = 34;
            GameButtonStyle.Label(actionLabel);
        }
        string label = actionStyled
            ? GameInput.WithoutKeys(prompt)
            // "Buy food ($20)" -> "BUY FOOD" over "$20"
            : prompt.Replace(" ($", System.Environment.NewLine.Substring(System.Environment.NewLine.Length - 1) + "$").Replace(")", "").ToUpperInvariant();
        if (actionLabel.text != label) actionLabel.text = label;
    }

    bool actionStyled;

    // The HUD's own interact prompt (UIManager) is a tap button on phones: when it shows, this one would only repeat it.
    GameObject gamePrompt;
    bool GamePromptShown()
    {
        if (gamePrompt == null)
            foreach (var image in FindObjectsByType<Image>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (image.name == "InteractPrompt") { gamePrompt = image.gameObject; break; }
        return gamePrompt != null && gamePrompt.activeInHierarchy;
    }

    // Nothing to press may sit under the minimap. The touch controls come from canvases that scale differently (RCC's with
    // the screen height, Invector's 800x600 HUD with the width), so on phones wider or narrower than 16:9 their top-left
    // buttons slid under it. Any button overlapping it is moved straight down to just below it (screen pixels), every frame
    // after the layouts have placed them.
    readonly List<RectTransform> clearCandidates = new List<RectTransform>();
    RectTransform weaponSwitch;
    float nextWeaponLookup;
    // Space (reference pixels) kept between the minimap and the buttons beside / under it: its soft edge reaches past its rect,
    // and a closer button looked half hidden behind it on phones.
    const float MinimapGap = 32f;
    float nextClearScan;

    void LateUpdate()
    {
        if (map == null || !GameInput.MobileControls) return;
        var mini = map.MinimapRect;
        if (mini == null || !mini.gameObject.activeInHierarchy) return;
        var corners = new Vector3[4];
        mini.GetWorldCorners(corners);
        Rect miniRect = new Rect(corners[0].x, corners[0].y, corners[2].x - corners[0].x, corners[2].y - corners[0].y);
        Canvas mapCanvas = mini.GetComponentInParent<Canvas>();
        if (mapCanvas == null || !mapCanvas.enabled || mapCanvas.renderMode != RenderMode.ScreenSpaceOverlay) return;   // minimap hidden: nothing to clear
        Canvas ownCanvas = canvasRoot != null ? canvasRoot.GetComponent<Canvas>() : null;

        if (Time.unscaledTime >= nextClearScan)
        {
            nextClearScan = Time.unscaledTime + 0.5f;
            clearCandidates.Clear();
            // Every pressable thing: uGUI selectables (RCC's pedals, Invector's buttons) and the Touch Controls' virtual buttons.
            var pressable = new List<RectTransform>();
            // Bars (health / stamina sliders) and anything that can't be pressed stay where the HUD put them.
            foreach (var sel in FindObjectsByType<Selectable>(FindObjectsSortMode.None))
                if (sel.interactable && !(sel is Slider) && !(sel is Scrollbar)) pressable.Add(sel.transform as RectTransform);
            foreach (var vb in FindObjectsByType<VirtualButton>(FindObjectsSortMode.None)) pressable.Add(vb.transform as RectTransform);
            foreach (var r in pressable)
            {
                if (r == null || !r.gameObject.activeInHierarchy) continue;
                var c = r.GetComponentInParent<Canvas>();
                if (c == null) continue;
                Canvas root = c.rootCanvas;
                if (root == ownCanvas || root == mapCanvas || root.renderMode != RenderMode.ScreenSpaceOverlay) continue;
                if (r.rect.width * root.scaleFactor > Screen.width * 0.35f || r.rect.height * root.scaleFactor > Screen.height * 0.5f) continue;   // stick / drag areas
                if (!clearCandidates.Contains(r)) clearCandidates.Add(r);
            }
        }
        float Gap = MinimapGap * Mathf.Sqrt(Screen.width / 1920f * Screen.height / 1080f);   // screen pixels, as the HUD scales
        // The old weapon button (Touch Controls' WeaponSwitch) is gone: weapons are chosen by holding the HUD's weapon button
        // (top right), which opens the weapon circle. Kept in the scene, shrunk to nothing (untouchable).
        if (weaponSwitch == null && Time.unscaledTime >= nextWeaponLookup)
        {
            nextWeaponLookup = Time.unscaledTime + 1f;
            foreach (var vb in FindObjectsByType<VirtualButton>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (vb.name == "WeaponSwitch") { weaponSwitch = vb.transform as RectTransform; break; }
        }
        if (weaponSwitch != null && weaponSwitch.localScale != Vector3.zero) weaponSwitch.localScale = Vector3.zero;
        foreach (var r in clearCandidates)
        {
            if (r == null || !r.gameObject.activeInHierarchy) continue;
            var own = r.GetComponentInParent<Canvas>();
            if (own == null || !own.enabled) continue;
            r.GetWorldCorners(corners);
            Rect b = new Rect(corners[0].x, corners[0].y, corners[2].x - corners[0].x, corners[2].y - corners[0].y);
            if (!b.Overlaps(miniRect)) continue;
            Vector3 p = r.position;
            p.y -= b.yMax - (miniRect.yMin - Gap);   // its top just under the minimap's bottom
            r.position = p;
        }
    }

    void FollowMinimap()
    {
        var mini = map != null ? map.MinimapRect : null;
        if (minimapHotspot == null || mini == null) return;
        var rect = (RectTransform)minimapHotspot.transform;
        rect.position = mini.position;   // both are screen-space overlay canvases
        var mine = rect.GetComponentInParent<Canvas>();
        var theirs = mini.GetComponentInParent<Canvas>();
        if (mine != null && theirs != null && mine.scaleFactor > 0f)
            rect.sizeDelta = mini.rect.size * theirs.scaleFactor / mine.scaleFactor;
        if (mine == null || mine.scaleFactor <= 0f) return;
        float rightEdge = mini.TransformPoint(new Vector3(mini.rect.xMax, 0f, 0f)).x;   // screen pixels
        foreach (var button in besideMinimap)
        {
            if (button == null) continue;
            var b = (RectTransform)button.transform;
            Vector3 p = b.position;
            p.x = rightEdge + (b.rect.width * 0.5f + MinimapGap) * mine.scaleFactor;
            b.position = p;
        }
    }

    static bool SafeVisible(System.Func<bool> visible)
    {
        try { return visible(); }
        catch { return false; }
    }

    // Nothing else is on screen that takes over (a shop, a menu, a character switch, being dead, a taxi ride).
    bool Free()
    {
        if (GamePlayer.MenuOpen && !MapOpen()) return false;
        var wanted = OpenworldCrime.Police.WantedManager.Instance;
        if (wanted != null && wanted.IsBustInProgress) return false;   // being arrested
        var switcher = CharacterSwitcher.Instance;
        if (switcher != null && switcher.Busy) return false;
        if (taxi != null && taxi.CurrentState != TaxiService.State.Idle && taxi.CurrentState != TaxiService.State.TaxiWaiting && taxi.CurrentState != TaxiService.State.TaxiComing) return false;
        var player = GamePlayer.Current;
        return player != null && player.ControlEnabled || GamePlayer.InVehicle;
    }

    bool MapOpen() => map != null && map.IsMapOpen;

    static bool WheelOpen()
    {
        var switcher = CharacterSwitcher.Instance;
        return switcher != null && GameInput.SwitchHeld;
    }

    // The current character's Invector shooter (Jason or Mia).
    static Invector.vCharacterController.vShooterMeleeInput Shooter()
    {
        var player = GamePlayer.Current;
        return player != null ? player.transform.GetComponent<Invector.vCharacterController.vShooterMeleeInput>() : null;
    }

    // The scope button presses the shooter's own scope input (its mobile button name).
    static string ScopeAction()
    {
        var shooter = Shooter();
        if (shooter == null || shooter.scopeViewInput == null) return "M_Scope";
        // Invector ships the scope input without a mobile name; give it one so the button can press it.
        if (string.IsNullOrEmpty(shooter.scopeViewInput.mobile)) shooter.scopeViewInput.mobile = "M_Scope";
        return shooter.scopeViewInput.mobile;
    }

    static bool CanScope()
    {
        var shooter = Shooter();
        if (shooter == null) return false;
        var manager = shooter.GetComponent<Invector.vShooter.vShooterManager>();
        var weapon = manager != null ? manager.CurrentWeapon : null;
        return weapon != null && weapon.scopeTarget != null && shooter.IsAiming;
    }

    // In a car on a phone: RCC's speed and rev gauges go to the bottom middle (smaller), out of the minimap's and the HUD's
    // way, and RCC's demo buttons (options, customiser, record / replay) are hidden.
    // RCC switches its demo buttons back on whenever a car is entered, so this runs every frame while driving.
    void LayOutCarDashboard()
    {
        if (rccControls == null)
            foreach (var root in UnityEngine.SceneManagement.SceneManager.GetActiveScene().GetRootGameObjects())
                if (root.name == "RCC Mobile Controls") rccControls = root;
        var rcc = rccControls;
        if (rcc == null) return;
        Place(rcc.transform.Find("Dashboard/KMH"), new Vector2(-215f, 150f));
        Place(rcc.transform.Find("Dashboard/RPM"), new Vector2(215f, 150f));
        foreach (var path in new[] { "TEST BUTTONS", "Controller Buttons/Record / Play" })
        {
            var t = rcc.transform.Find(path);
            if (t == null) continue;
            // RCC's dashboard script turns its top buttons back on every frame, so hide them instead of disabling them.
            var group = t.GetComponent<CanvasGroup>();
            if (group == null) group = t.gameObject.AddComponent<CanvasGroup>();
            group.alpha = 0f;
            group.interactable = group.blocksRaycasts = false;
        }
    }

    static void Place(Transform t, Vector2 position)
    {
        var rect = t as RectTransform;
        if (rect == null || rect.anchorMin == new Vector2(0.5f, 0f)) return;
        rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0f);
        rect.anchoredPosition = position;
        rect.localScale = Vector3.one * 0.7f;
    }

    bool TaxiIdle() => taxi == null || taxi.CurrentState == TaxiService.State.Idle;

    bool TaxiStateIs(params TaxiService.State[] states)
    {
        if (taxi == null) taxi = TaxiService.Instance;   // it may start after this (scene load order differs on phones)
        if (taxi == null) return false;
        foreach (var s in states) if (taxi.CurrentState == s) return true;
        return false;
    }

    static bool CanSwitch()
    {
        var switcher = CharacterSwitcher.Instance;
        return switcher != null && !switcher.Busy && switcher.characters != null && switcher.characters.Length > 1;
    }

    // Presses its action while the finger is down (a tap is a press and a release), with a little feedback.
    public class TapButton : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IDragHandler
    {
        public string action;
        public System.Action onPress;   // called on the press as well (or instead, with no action)
        public Graphic graphic;
        public bool reportsPointer;
        bool held;
        Color normal;
        public bool Held => held;
        public Vector2 Pointer { get; private set; }

        public void OnDrag(PointerEventData eventData) => Pointer = eventData.position;

        void Awake()
        {
            if (graphic != null) normal = graphic.color;
        }

        public void OnPointerDown(PointerEventData eventData)
        {
            if (held) return;
            held = true;
            Pointer = eventData.position;
            if (!string.IsNullOrEmpty(action)) CrossPlatformInputManager.SetButtonDown(action);
            onPress?.Invoke();
            if (graphic != null) { normal = graphic.color; graphic.color = new Color(normal.r, normal.g, normal.b, Mathf.Min(1f, normal.a + 0.25f)); }
            transform.localScale = Vector3.one * 0.94f;
        }

        public void OnPointerUp(PointerEventData eventData) => Release();

        public void Release()
        {
            if (!held) return;
            held = false;
            if (!string.IsNullOrEmpty(action)) CrossPlatformInputManager.SetButtonUp(action);
            if (graphic != null) graphic.color = normal;
            transform.localScale = Vector3.one;
        }

        void OnDisable() => Release();
    }
}
