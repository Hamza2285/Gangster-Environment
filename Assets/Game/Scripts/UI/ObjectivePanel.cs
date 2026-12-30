using OpenworldCrime.Story.Missions;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

// Every instruction the game gives in text, in one panel under the health bars (top left), in the game's look: dark glass, a
// pink edge, a pink header. Three parts, each shown only while it has something to say:
//  - the objective (the story missions through MissionHud.SetObjective; the opening mission and Mia's ride too),
//  - a tutorial instruction (SetInstruction: the drive, call and map tutorials) in yellow, with a smaller line under it,
//  - a warning (MissionHud.SetWarning: "Get back in the boat!") in flashing red.
// On phones the main objective always stays, but the tutorial instruction and the warning are temporary: they show when
// they appear or change, fold away after a few seconds into a small "TAP TO SHOW" line, and a tap on the panel opens them
// again (another tap folds them). On PC they stay open.
// A HIDE button in the header shrinks the panel to its header (SHOW brings it back); a new tip or warning shows it again.
// Slides in when there is something, flashes pink when it changes, slides out when it is all cleared. Hidden over cutscenes,
// menus and the loading screen. While an instruction is up it is drawn over the full map and the phone (tutorials run there).
// One for the whole game, made by itself; the story HUD's own centred objective and warning lines stay empty while it is
// there (MissionHudView). On phones the minimap sits under the health bars, so there the panel goes under the minimap.
[DisallowMultipleComponent]
public class ObjectivePanel : MonoBehaviour
{
    public static ObjectivePanel Instance { get; private set; }
    /// <summary>How much room the panel takes under the health bars right now (HUD units, 1920x1080), gap included.</summary>
    public static float ReservedHeight => Instance != null ? Instance.reserved : 0f;

    static readonly Color Pink = new Color(1f, 0.24f, 0.62f, 1f);
    static readonly Color Yellow = new Color(1f, 0.85f, 0.3f, 1f);
    static readonly Color Red = new Color(1f, 0.3f, 0.3f, 1f);
    static readonly Color Glass = new Color(0.05f, 0.035f, 0.08f, 0.84f);
    const float Left = 48f, Top = 100f, Width = 470f, Gap = 14f, TextLeft = 34f;
    const float FoldAfter = 5f;                        // seconds a tip or warning stays open on phones
    const int NormalOrder = 60, OverMapOrder = 1250;   // under the full map (1000) and the phone (1150); over them

    Canvas canvas;
    RectTransform panel;
    CanvasGroup group;
    Image flash, dot, divider;
    Text header, line, tip, tipSub, alert, more;
    Image glass;
    bool folded, mobile, userHidden;
    Text toggleText;
    float foldAt;
    string objective = "", mission = "", instruction = "", instructionSub = "", warning = "";
    object instructionOwner;
    bool cutscene;
    float shown, flashAt = -10f, reserved;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Create()
    {
        if (Instance != null) return;
        var go = new GameObject("Objective Panel");
        DontDestroyOnLoad(go);
        go.AddComponent<ObjectivePanel>();
    }

    /// <summary>The mission's name in the header (null: just "OBJECTIVE").</summary>
    public static void SetMission(string name)
    {
        if (Instance == null) return;
        Instance.mission = string.IsNullOrEmpty(name) ? "" : name.ToUpperInvariant();
        Instance.Refresh(false);
    }

    /// <summary>A tutorial's instruction (<paramref name="text"/> empty clears it). <paramref name="owner"/>: whoever set it;
    /// only the same owner's ClearInstruction takes it away again.</summary>
    public static void SetInstruction(object owner, string text, string sub)
    {
        if (Instance == null) return;
        text = text ?? "";
        sub = sub ?? "";
        if (text.Length == 0) { ClearInstruction(owner); return; }
        bool changed = text != Instance.instruction || sub != Instance.instructionSub;
        Instance.instructionOwner = owner;
        Instance.instruction = text;
        Instance.instructionSub = sub;
        if (changed) { Instance.Unfold(); Instance.Refresh(true); }
    }

    public static void ClearInstruction(object owner)
    {
        if (Instance == null || Instance.instruction.Length == 0) return;
        if (owner != null && Instance.instructionOwner != null && !ReferenceEquals(owner, Instance.instructionOwner)) return;
        Instance.instruction = Instance.instructionSub = "";
        Instance.instructionOwner = null;
        Instance.Refresh(false);
    }

    void Awake()
    {
        if (Instance != null && Instance != this) { Destroy(gameObject); return; }
        Instance = this;
        Build();
    }

    void OnEnable()
    {
        MissionHud.OnObjective += HandleObjective;
        MissionHud.OnWarning += HandleWarning;
        MissionHud.OnCutscene += HandleCutscene;
        SceneManager.sceneLoaded += HandleScene;
    }

    void OnDisable()
    {
        MissionHud.OnObjective -= HandleObjective;
        MissionHud.OnWarning -= HandleWarning;
        MissionHud.OnCutscene -= HandleCutscene;
        SceneManager.sceneLoaded -= HandleScene;
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    void HandleScene(Scene scene, LoadSceneMode mode)
    {
        objective = mission = instruction = instructionSub = warning = "";
        instructionOwner = null;
        cutscene = false;
        folded = false;
        userHidden = false;
        shown = 0f;
        Refresh(false);
    }

    void HandleCutscene(bool on) => cutscene = on;

    void HandleObjective(string text)
    {
        text = text ?? "";
        if (text == objective) return;      // missions set it every frame
        objective = text;
        Refresh(text.Length > 0);
    }

    void HandleWarning(string text)
    {
        text = text ?? "";
        if (text == warning) return;
        warning = text;
        if (text.Length > 0) Unfold();
        Refresh(text.Length > 0);
    }

    bool HasAnything => objective.Length > 0 || HasTemporary;
    bool HasTemporary => instruction.Length > 0 || warning.Length > 0;

    // A new or changed tip or warning opens for a few seconds.
    void Unfold()
    {
        folded = false;
        foldAt = Time.unscaledTime + FoldAfter;
        userHidden = false;      // a new tip or warning shows the panel again
    }

    // HIDE / SHOW in the header: the panel shrinks to its header, or opens again.
    void ToggleHidden()
    {
        userHidden = !userHidden;
        if (!userHidden) Unfold();
        Refresh(false);
    }

    // A tap on the panel (phones): opens the folded tips and warnings, or folds them again.
    void Tapped()
    {
        if (userHidden) { ToggleHidden(); return; }
        if (!mobile || !HasTemporary) return;
        if (folded) Unfold();
        else folded = true;
        Refresh(false);
    }

    // Lays the parts out top to bottom. While everything is being cleared the old text stays on as it slides out.
    void Refresh(bool flashIt)
    {
        if (panel == null) return;
        string pink = ColorUtility.ToHtmlStringRGB(Pink);
        string kind = objective.Length > 0 ? "OBJECTIVE" : instruction.Length > 0 ? "TUTORIAL" : "WARNING";
        header.text = "<color=#" + pink + ">" + kind + "</color>" + (mission.Length > 0 ? "<color=#FFFFFFA0>   |   " + mission + "</color>" : "");
        canvas.sortingOrder = instruction.Length > 0 ? OverMapOrder : NormalOrder;
        if (toggleText != null) toggleText.text = userHidden ? "SHOW" : "HIDE";
        if (!HasAnything) return;

        if (userHidden)
        {
            // Just the header.
            foreach (var t in new[] { line, tip, tipSub, alert, more }) t.gameObject.SetActive(false);
            divider.gameObject.SetActive(false);
            panel.sizeDelta = new Vector2(Width, 50f);
            if (flashIt && shown > 0.01f) flashAt = Time.unscaledTime;
            return;
        }

        bool hide = mobile && folded && HasTemporary;      // the temporary lines are folded away
        float y = -48f;
        y = Place(line, objective, y, 6f);
        bool tipOn = instruction.Length > 0 && !hide;
        bool lineOn = (tipOn || hide) && objective.Length > 0;
        divider.gameObject.SetActive(lineOn);
        if (lineOn) { divider.rectTransform.anchoredPosition = new Vector2(TextLeft, y - 2f); y -= 12f; }
        y = Place(tip, tipOn ? instruction : "", y, 2f);
        y = Place(tipSub, tipOn ? instructionSub : "", y, 4f);
        y = Place(alert, hide ? "" : warning, y, 4f);
        string what = instruction.Length > 0 && warning.Length > 0 ? "TIP + WARNING" : instruction.Length > 0 ? "TIP" : "WARNING";
        y = Place(more, hide ? "TAP TO SHOW " + what : "", y, 4f);
        panel.sizeDelta = new Vector2(Width, -y + 12f);
        if (flashIt && shown > 0.01f) flashAt = Time.unscaledTime;
    }

    float Place(Text text, string value, float y, float after)
    {
        bool on = !string.IsNullOrEmpty(value);
        text.gameObject.SetActive(on);
        if (!on) return y;
        text.text = value;
        text.rectTransform.anchoredPosition = new Vector2(TextLeft, y);
        float height = Mathf.Max(text.fontSize + 4f, text.preferredHeight);
        text.rectTransform.sizeDelta = new Vector2(Width - TextLeft - 20f, height);
        return y - height - after;
    }

    void LateUpdate()
    {
        bool nowMobile = GameInput.MobileControls;
        if (nowMobile != mobile) { mobile = nowMobile; Refresh(false); }
        // Not while the full map is open (the map tutorial's steps are read there), nor while the map tutorial waits.
        bool keepOpen = (GameMapUI.Instance != null && GameMapUI.Instance.IsMapOpen) || MapTutorial.Running;
        if (keepOpen) { if (folded) { Unfold(); Refresh(false); } else foldAt = Time.unscaledTime + FoldAfter; }
        if (mobile && !folded && HasTemporary && Time.unscaledTime > foldAt) { folded = true; Refresh(false); }

        bool visible = HasAnything && !cutscene && (!GamePlayer.MenuOpen || InShowroom) && GamePlayer.Current != null
                       && !OpenworldCrime.UI.Menu.LoadingScreen.CoversGame;
        shown = Mathf.MoveTowards(shown, visible ? 1f : 0f, Time.unscaledDeltaTime / 0.35f);
        float k = Mathf.SmoothStep(0f, 1f, shown);
        panel.anchoredPosition = new Vector2(Mathf.Lerp(-Width - 40f, Left, k), -TopNow());
        group.alpha = k;
        reserved = (panel.sizeDelta.y + Gap) * k;
        bool tappable = mobile && visible && HasTemporary;     // only takes touches when there is something to fold
        group.blocksRaycasts = visible && k > 0.5f;            // the HIDE / SHOW button
        glass.raycastTarget = tappable || userHidden;

        float now = Time.unscaledTime;
        float f = Mathf.Clamp01((now - flashAt) / 0.7f);
        flash.color = new Color(Pink.r, Pink.g, Pink.b, (1f - f) * 0.45f);
        panel.localScale = Vector3.one * (1f + (f < 1f ? Mathf.Sin(f * Mathf.PI) * 0.035f : 0f));
        float pulse = 0.5f + 0.5f * Mathf.Sin(now * Mathf.PI * 2f * 0.9f);
        dot.color = new Color(Pink.r, Pink.g, Pink.b, Mathf.Lerp(0.45f, 1f, pulse));
        dot.rectTransform.localScale = Vector3.one * Mathf.Lerp(0.85f, 1.15f, pulse);
        if (alert.gameObject.activeSelf)
            alert.color = new Color(Red.r, Red.g, Red.b, Mathf.Lerp(0.45f, 1f, 0.5f + 0.5f * Mathf.Sin(now * Mathf.PI * 2f * 1.6f)));
        if (more.gameObject.activeSelf)
        {
            Color c = warning.Length > 0 ? Red : Pink;
            more.color = new Color(c.r, c.g, c.b, Mathf.Lerp(0.55f, 1f, pulse));
        }
        if (tip.gameObject.activeSelf)
            tip.color = Color.Lerp(Yellow, Color.white, 0.25f + 0.25f * Mathf.Sin(now * Mathf.PI * 2f * 1.2f));
    }

    // Under the health bars; on phones under the minimap (which is there instead), when it shows.
    // The showroom hides the city's HUD as a menu does, but "Pick a car" is read in there.
    static bool InShowroom => ShowroomTravel.Instance != null && ShowroomTravel.Instance.Inside && Time.timeScale > 0f;

    float TopNow()
    {
        float top = BaseTop();
        float scale = canvas.scaleFactor > 0f ? canvas.scaleFactor : 1f;
        TopPixels = top * scale;
        // Under the race's position / time / buttons while a race is on.
        float race = OpenworldCrime.Racing.RaceHudView.BottomFromTop;
        return race > 0f ? race / scale + Gap : top;
    }

    /// <summary>Where the free space on the left begins, in pixels from the top of the screen.</summary>
    public static float TopPixels { get; private set; } = 100f;

    float BaseTop()
    {
        if (!mobile || GameMapUI.Instance == null) return Top;
        float bottom = GameMapUI.Instance.MinimapBottomFromTop;
        float scale = canvas.scaleFactor > 0f ? canvas.scaleFactor : 1f;
        return bottom > 0f ? bottom / scale + Gap : Top;
    }

    // ---------- Building ----------

    void Build()
    {
        canvas = gameObject.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = NormalOrder;
        var scaler = gameObject.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;            // as the map HUD and the touch buttons
        // Without its own raycaster no tap reached the panel (the HIDE button, the fold): it went to the joystick's
        // touch area under it.
        gameObject.AddComponent<GraphicRaycaster>();

        panel = new GameObject("Panel", typeof(RectTransform)).GetComponent<RectTransform>();
        panel.SetParent(transform, false);
        panel.anchorMin = panel.anchorMax = new Vector2(0f, 1f);
        panel.pivot = new Vector2(0f, 1f);
        panel.sizeDelta = new Vector2(Width, 100f);
        group = panel.gameObject.AddComponent<CanvasGroup>();
        group.blocksRaycasts = false;
        group.interactable = false;
        group.alpha = 0f;

        glass = Rounded(panel, "Glass", Glass, 16f);
        // The tap (an event trigger, not a Button: a Button under the non-interactable group dims the glass).
        var tap = glass.gameObject.AddComponent<UnityEngine.EventSystems.EventTrigger>();
        var click = new UnityEngine.EventSystems.EventTrigger.Entry { eventID = UnityEngine.EventSystems.EventTriggerType.PointerClick };
        click.callback.AddListener(_ => Tapped());
        tap.triggers.Add(click);
        flash = Rounded(panel, "Flash", new Color(Pink.r, Pink.g, Pink.b, 0f), 16f);
        // The pink edge down the left side.
        var edge = Rounded(panel, "Edge", Pink, 3f);
        edge.rectTransform.anchorMin = new Vector2(0f, 0f);
        edge.rectTransform.anchorMax = new Vector2(0f, 1f);
        edge.rectTransform.pivot = new Vector2(0f, 0.5f);
        edge.rectTransform.offsetMin = new Vector2(10f, 12f);
        edge.rectTransform.offsetMax = new Vector2(16f, -12f);

        dot = new GameObject("Dot", typeof(RectTransform)).AddComponent<Image>();
        dot.rectTransform.SetParent(panel, false);
        dot.sprite = PhoneArt.Disk;
        dot.raycastTarget = false;
        dot.rectTransform.anchorMin = dot.rectTransform.anchorMax = new Vector2(0f, 1f);
        dot.rectTransform.anchoredPosition = new Vector2(36f, -27f);
        dot.rectTransform.sizeDelta = new Vector2(12f, 12f);

        divider = new GameObject("Divider", typeof(RectTransform)).AddComponent<Image>();
        divider.rectTransform.SetParent(panel, false);
        divider.color = new Color(1f, 1f, 1f, 0.18f);
        divider.raycastTarget = false;
        divider.rectTransform.anchorMin = divider.rectTransform.anchorMax = new Vector2(0f, 1f);
        divider.rectTransform.pivot = new Vector2(0f, 1f);
        divider.rectTransform.sizeDelta = new Vector2(Width - TextLeft - 20f, 2f);

        header = NewText("Header", 20, FontStyle.Bold, Color.white);
        header.rectTransform.anchoredPosition = new Vector2(52f, -12f);
        header.rectTransform.sizeDelta = new Vector2(Width - 160f, 30f);

        // HIDE / SHOW, top right of the panel.
        var toggle = Rounded(panel, "Hide Toggle", new Color(1f, 1f, 1f, 0.12f), 14f);
        var tr = toggle.rectTransform;
        tr.anchorMin = tr.anchorMax = tr.pivot = new Vector2(1f, 1f);
        tr.anchoredPosition = new Vector2(-12f, -10f);
        tr.sizeDelta = new Vector2(86f, 32f);
        toggle.raycastTarget = true;
        // An event trigger, not a Button: a Button under the panel's non-interactable group never clicks.
        var toggleTap = toggle.gameObject.AddComponent<UnityEngine.EventSystems.EventTrigger>();
        var toggleClick = new UnityEngine.EventSystems.EventTrigger.Entry { eventID = UnityEngine.EventSystems.EventTriggerType.PointerClick };
        toggleClick.callback.AddListener(_ => ToggleHidden());
        toggleTap.triggers.Add(toggleClick);
        toggleText = NewText("Label", 18, FontStyle.Bold, Pink);
        toggleText.rectTransform.SetParent(tr, false);
        toggleText.rectTransform.anchorMin = Vector2.zero;
        toggleText.rectTransform.anchorMax = Vector2.one;
        toggleText.rectTransform.offsetMin = toggleText.rectTransform.offsetMax = Vector2.zero;
        toggleText.alignment = TextAnchor.MiddleCenter;
        toggleText.text = "HIDE";
        header.supportRichText = true;
        line = NewText("Objective", 28, FontStyle.Normal, Color.white);
        tip = NewText("Instruction", 26, FontStyle.Bold, Yellow);
        tipSub = NewText("Instruction Sub", 21, FontStyle.Normal, new Color(1f, 1f, 1f, 0.8f));
        alert = NewText("Warning", 25, FontStyle.Bold, Red);
        more = NewText("Tap To Show", 21, FontStyle.Bold, Pink);
        panel.anchoredPosition = new Vector2(-Width - 40f, -Top);
        Refresh(false);
    }

    Image Rounded(RectTransform parent, string name, Color colour, float radius)
    {
        var image = new GameObject(name, typeof(RectTransform)).AddComponent<Image>();
        var rect = image.rectTransform;
        rect.SetParent(parent, false);
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = rect.offsetMax = Vector2.zero;
        image.sprite = PhoneArt.Rounded;
        image.type = Image.Type.Sliced;
        image.pixelsPerUnitMultiplier = PhoneArt.RoundedRadius / Mathf.Max(1f, radius);
        image.color = colour;
        image.raycastTarget = false;
        return image;
    }

    Text NewText(string name, int size, FontStyle style, Color colour)
    {
        var text = new GameObject(name, typeof(RectTransform)).AddComponent<Text>();
        var rect = text.rectTransform;
        rect.SetParent(panel, false);
        rect.anchorMin = rect.anchorMax = new Vector2(0f, 1f);
        rect.pivot = new Vector2(0f, 1f);
        rect.sizeDelta = new Vector2(Width - TextLeft - 20f, size + 4f);
        text.font = GameButtonStyle.Font != null ? GameButtonStyle.Font : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        text.fontSize = size;
        text.fontStyle = style;
        text.alignment = TextAnchor.UpperLeft;
        text.color = colour;
        text.raycastTarget = false;
        text.horizontalOverflow = HorizontalWrapMode.Wrap;
        text.verticalOverflow = VerticalWrapMode.Overflow;
        text.lineSpacing = 0.95f;
        var shadow = text.gameObject.AddComponent<Shadow>();
        shadow.effectColor = new Color(0f, 0f, 0f, 0.8f);
        shadow.effectDistance = new Vector2(1.5f, -1.5f);
        return text;
    }
}
