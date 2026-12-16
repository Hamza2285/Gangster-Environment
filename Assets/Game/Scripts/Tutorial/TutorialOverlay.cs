using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

// The look of the game's tutorials (the same as DriveTutorial's): the instruction in the objective panel under the health bars
// (ObjectivePanel.SetInstruction) and a soft white glow that blinks, with a ring rippling out of it, on whatever the player
// should press next. Drawn over everything
// (the phone, the full map, the touch buttons) and never catches a touch: presses go straight through to the button under it.
// Used by CallTutorial and MapTutorial; created as a child of the tutorial and destroyed with it.
[DisallowMultipleComponent]
public class TutorialOverlay : MonoBehaviour
{
    Canvas canvas;
    CanvasGroup group;
    RectTransform canvasRect;
    Text title, sub;
    Image back;
    Font font;
    readonly List<Glow> glows = new List<Glow>();
    readonly List<GameObject> keys = new List<GameObject>();
    float shownAt = -10f;
    bool hidden;
    string promptText = "", promptSub = "";

    /// <summary>Round: a soft blob with a ring rippling out (buttons). Box: a glowing border hugging a square or rectangle
    /// (a square minimap) with a border rippling out. Circle: a glowing ring round a circle (a round minimap).</summary>
    public enum GlowShape { Round, Box, Circle }

    const float BoxPad = 22f;          // a Box glow's root reaches this far (canvas units) outside the target's edge
    const float CircleEdge = 0.84f;    // a Circle glow's edge, as a share of its root's radius

    class Glow
    {
        public GlowShape shape;
        public RectTransform root, disk, ring;
        public Image diskImage, ringImage;
        public RectTransform target;         // a button to sit on...
        public Func<Vector2?> screenPoint;   // ...or a point on the screen (null: hidden this frame)
        public Vector2 size;                 // for a screen point
        public float phase;
        public Color tint = Color.white;
    }

    static Sprite diskSprite, ringSprite;

    public static TutorialOverlay Create(Transform parent, string name)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        var overlay = go.AddComponent<TutorialOverlay>();
        overlay.Build();
        return overlay;
    }

    /// <summary>The overlay on or off (a menu, a cutscene) without losing its prompt and hints.</summary>
    public void SetShown(bool on)
    {
        if (group != null) group.alpha = on ? 1f : 0f;
        if (hidden == !on) return;
        hidden = !on;
        if (hidden) ObjectivePanel.ClearInstruction(this);
        else ObjectivePanel.SetInstruction(this, promptText, promptSub);
    }

    void OnDestroy()
    {
        ObjectivePanel.ClearInstruction(this);
    }

    /// <summary>The instruction, in the objective panel: a yellow line and a smaller one under it ("" clears it).</summary>
    public void Prompt(string text, string subText)
    {
        promptText = text ?? "";
        promptSub = subText ?? "";
        if (!hidden) ObjectivePanel.SetInstruction(this, promptText, promptSub);
        if (ObjectivePanel.Instance != null) { text = subText = ""; }   // the panel shows it; no banner in the middle
        if (title == null) return;
        if (title.text != text) shownAt = Time.unscaledTime;
        title.text = text;
        sub.text = subText;
        back.enabled = !string.IsNullOrEmpty(text);
        back.rectTransform.sizeDelta = new Vector2(Mathf.Max(620f, Mathf.Max(title.preferredWidth, sub.preferredWidth) + 160f), 130f);
    }

    /// <summary>The glow on a button (or any piece of UI) of any canvas; hidden while it is. <paramref name="tint"/>: for
    /// something pale (the minimap), where white would not show.</summary>
    public void GlowOn(RectTransform target, Color? tint = null, GlowShape shape = GlowShape.Round)
    {
        if (target == null) return;
        var glow = MakeGlow(shape);
        glow.target = target;
        if (tint.HasValue) glow.tint = tint.Value;
        glows.Add(glow);
    }

    /// <summary>The glow on a point of the screen (pixels), <paramref name="size"/> across (this canvas' units).</summary>
    public void GlowAt(Func<Vector2?> screenPoint, Vector2 size)
    {
        var glow = MakeGlow();
        glow.screenPoint = screenPoint;
        glow.size = size;
        glows.Add(glow);
    }

    /// <summary>Keyboard: a round on-screen key near the bottom of the screen, with its glow.</summary>
    public void Key(string letter, string label)
    {
        Vector2 at = new Vector2(0f, 210f);
        var glow = MakeGlow();
        glow.root.anchorMin = glow.root.anchorMax = new Vector2(0.5f, 0f);
        glow.root.anchoredPosition = at;
        glow.root.sizeDelta = new Vector2(190f, 190f);
        glows.Add(glow);

        var key = new GameObject("Key " + letter, typeof(RectTransform)).GetComponent<RectTransform>();
        key.SetParent(canvasRect, false);
        key.anchorMin = key.anchorMax = new Vector2(0.5f, 0f);
        key.anchoredPosition = at;
        key.sizeDelta = new Vector2(Mathf.Max(118f, 40f + letter.Length * 34f), 118f);
        var face = key.gameObject.AddComponent<Image>();
        face.sprite = DiskSprite;
        face.color = new Color(0.08f, 0.08f, 0.1f, 0.85f);
        face.raycastTarget = false;
        var text = NewText("Letter", letter.Length > 2 ? 34 : 58, Vector2.zero, FontStyle.Bold);
        text.rectTransform.SetParent(key, false);
        text.rectTransform.anchorMin = text.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
        text.rectTransform.anchoredPosition = Vector2.zero;
        text.text = letter;
        var caption = NewText("Label", 26, Vector2.zero, FontStyle.Bold);
        caption.rectTransform.SetParent(key, false);
        caption.rectTransform.anchorMin = caption.rectTransform.anchorMax = new Vector2(0.5f, 0f);
        caption.rectTransform.anchoredPosition = new Vector2(0f, -30f);
        caption.text = label;
        keys.Add(key.gameObject);
    }

    /// <summary>Takes away every glow and key (the banner stays).</summary>
    public void ClearHints()
    {
        foreach (var glow in glows) if (glow.root != null) Destroy(glow.root.gameObject);
        glows.Clear();
        foreach (var key in keys) if (key != null) Destroy(key);
        keys.Clear();
    }

    void Build()
    {
        font = GameButtonStyle.Font != null ? GameButtonStyle.Font : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        canvas = gameObject.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 1300;                    // over the phone (1150), the touch buttons (1100) and the full map (1000)
        var scaler = gameObject.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;
        group = gameObject.AddComponent<CanvasGroup>();
        group.blocksRaycasts = false;
        group.interactable = false;
        canvasRect = (RectTransform)transform;

        var backRect = new GameObject("Prompt Back", typeof(RectTransform)).GetComponent<RectTransform>();
        backRect.SetParent(canvasRect, false);
        backRect.anchorMin = backRect.anchorMax = new Vector2(0.5f, 1f);
        backRect.anchoredPosition = new Vector2(0f, -170f);
        back = backRect.gameObject.AddComponent<Image>();
        back.sprite = DiskSprite;
        back.color = new Color(0f, 0f, 0f, 0.5f);
        back.raycastTarget = false;

        title = NewText("Prompt", 52, new Vector2(0f, -158f), FontStyle.Bold);
        title.rectTransform.anchorMin = title.rectTransform.anchorMax = new Vector2(0.5f, 1f);
        sub = NewText("Prompt Sub", 30, new Vector2(0f, -208f), FontStyle.Normal);
        sub.rectTransform.anchorMin = sub.rectTransform.anchorMax = new Vector2(0.5f, 1f);
        sub.color = new Color(1f, 0.85f, 0.3f, 1f);
        Prompt("", "");
    }

    Text NewText(string name, int size, Vector2 position, FontStyle style)
    {
        var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
        rect.SetParent(canvasRect, false);
        rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = position;
        rect.sizeDelta = new Vector2(1500f, 80f);
        var text = rect.gameObject.AddComponent<Text>();
        text.font = font;
        text.fontSize = size;
        text.fontStyle = style;
        text.alignment = TextAnchor.MiddleCenter;
        text.color = Color.white;
        text.raycastTarget = false;
        text.horizontalOverflow = HorizontalWrapMode.Overflow;
        text.verticalOverflow = VerticalWrapMode.Overflow;
        var outline = rect.gameObject.AddComponent<Outline>();
        outline.effectColor = new Color(0f, 0f, 0f, 0.9f);
        outline.effectDistance = new Vector2(2.5f, -2.5f);
        return text;
    }

    void LateUpdate()
    {
        float now = Time.unscaledTime;
        // A new prompt pops in.
        float pop = Mathf.Clamp01((now - shownAt) / 0.25f);
        float s = Mathf.Lerp(0.85f, 1f, 1f - (1f - pop) * (1f - pop)) + Mathf.Sin(pop * Mathf.PI) * 0.06f;
        back.rectTransform.localScale = title.rectTransform.localScale = sub.rectTransform.localScale = Vector3.one * s;
        foreach (var glow in glows) UpdateGlow(glow, now);
    }

    void UpdateGlow(Glow glow, float now)
    {
        if (glow.root == null) return;
        if (glow.target != null || glow.screenPoint != null)
        {
            Vector2 centre, size;
            if (!Place(glow, out centre, out size)) { glow.root.gameObject.SetActive(false); return; }
            glow.root.gameObject.SetActive(true);
            glow.root.anchorMin = glow.root.anchorMax = new Vector2(0.5f, 0.5f);
            glow.root.anchoredPosition = centre;
            glow.root.sizeDelta = size;
        }
        float t = now + glow.phase;
        float blink = 0.5f + 0.5f * Mathf.Sin(t * Mathf.PI * 2f * 1.4f);
        Color c = glow.tint;
        float ripple = Mathf.Repeat(t * 1.1f, 1f);
        if (glow.shape != GlowShape.Round)
        {
            // The border itself blinks in place; a copy of it grows out and fades (the same distance on every side).
            glow.diskImage.color = new Color(c.r, c.g, c.b, Mathf.Lerp(0.45f, 1f, blink));
            glow.ringImage.color = new Color(c.r, c.g, c.b, (1f - ripple) * 0.8f);
            if (glow.shape == GlowShape.Box)
            {
                float grow = Mathf.Lerp(0f, 26f, ripple);
                glow.ring.offsetMin = -Vector2.one * grow;
                glow.ring.offsetMax = Vector2.one * grow;
            }
            else glow.ring.localScale = Vector3.one * Mathf.Lerp(1f, 1.18f, ripple);
            return;
        }
        glow.diskImage.color = new Color(c.r, c.g, c.b, Mathf.Lerp(0.12f, 0.55f, blink));
        glow.disk.localScale = Vector3.one * Mathf.Lerp(0.92f, 1.05f, blink);
        glow.ringImage.color = new Color(c.r, c.g, c.b, (1f - ripple) * 0.95f);
        glow.ring.localScale = Vector3.one * Mathf.Lerp(0.8f, 1.45f, ripple);
    }

    // Where the glow goes on this canvas: round the target's rectangle as it is on the screen, whatever its canvas.
    bool Place(Glow glow, out Vector2 centre, out Vector2 size)
    {
        centre = size = Vector2.zero;
        float scale = canvas.scaleFactor > 0f ? canvas.scaleFactor : 1f;
        Vector2 screen;
        if (glow.target != null)
        {
            if (!glow.target.gameObject.activeInHierarchy) return false;
            Canvas theirs = glow.target.GetComponentInParent<Canvas>();
            if (theirs == null || !theirs.enabled || !theirs.rootCanvas.enabled) return false;
            Camera cam = theirs.rootCanvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : theirs.rootCanvas.worldCamera;
            var corners = new Vector3[4];
            glow.target.GetWorldCorners(corners);
            Vector2 a = RectTransformUtility.WorldToScreenPoint(cam, corners[0]);
            Vector2 b = RectTransformUtility.WorldToScreenPoint(cam, corners[2]);
            screen = (a + b) * 0.5f;
            Vector2 extent = new Vector2(Mathf.Abs(b.x - a.x), Mathf.Abs(b.y - a.y)) / scale;
            if (glow.shape == GlowShape.Box) size = extent + Vector2.one * (BoxPad * 2f);
            else if (glow.shape == GlowShape.Circle) size = Vector2.one * (Mathf.Max(extent.x, extent.y) / CircleEdge);
            else size = extent * 1.12f + Vector2.one * 40f;
        }
        else
        {
            Vector2? point = glow.screenPoint();
            if (!point.HasValue) return false;
            screen = point.Value;
            size = glow.size;
        }
        return RectTransformUtility.ScreenPointToLocalPointInRectangle(canvasRect, screen, null, out centre);
    }

    Glow MakeGlow(GlowShape shape = GlowShape.Round)
    {
        var root = new GameObject("Glow", typeof(RectTransform)).GetComponent<RectTransform>();
        root.SetParent(canvasRect, false);
        root.SetAsFirstSibling();
        var glow = new Glow { root = root, phase = glows.Count * 0.15f, shape = shape };
        if (shape == GlowShape.Box)
        {
            glow.disk = Layer(root, "Border", BoxGlowSprite, out glow.diskImage);
            glow.ring = Layer(root, "Ripple", BoxLineSprite, out glow.ringImage);
            glow.diskImage.type = glow.ringImage.type = Image.Type.Sliced;   // the border keeps its width at any size
        }
        else if (shape == GlowShape.Circle)
        {
            glow.disk = Layer(root, "Border", CircleGlowSprite, out glow.diskImage);
            glow.ring = Layer(root, "Ripple", CircleLineSprite, out glow.ringImage);
        }
        else
        {
            glow.disk = Layer(root, "Blur", DiskSprite, out glow.diskImage);
            glow.ring = Layer(root, "Ring", RingSprite, out glow.ringImage);
        }
        return glow;
    }

    static RectTransform Layer(RectTransform parent, string name, Sprite sprite, out Image image)
    {
        var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
        rect.SetParent(parent, false);
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = rect.offsetMax = Vector2.zero;
        image = rect.gameObject.AddComponent<Image>();
        image.sprite = sprite;
        image.color = Color.white;
        image.raycastTarget = false;
        return rect;
    }

    static Sprite DiskSprite => diskSprite != null ? diskSprite : (diskSprite = MakeSprite(r => Mathf.SmoothStep(1f, 0f, Mathf.InverseLerp(0.35f, 1f, r))));
    static Sprite RingSprite => ringSprite != null ? ringSprite : (ringSprite = MakeSprite(r => Mathf.Exp(-Mathf.Pow((r - 0.8f) / 0.08f, 2f))));

    // Box border: a 9-sliced sprite, 1 pixel = 1 canvas unit, whose glowing edge is BoxPad in from its own edge with
    // rounded corners. A bright line on the edge, a soft glow spreading out from it and a little inside.
    static Sprite boxGlowSprite, boxLineSprite, circleGlowSprite, circleLineSprite;
    static Sprite BoxGlowSprite => boxGlowSprite != null ? boxGlowSprite : (boxGlowSprite = MakeBoxSprite(EdgeGlow));
    static Sprite BoxLineSprite => boxLineSprite != null ? boxLineSprite : (boxLineSprite = MakeBoxSprite(d => Mathf.Exp(-(d / 2.2f) * (d / 2.2f))));

    static float EdgeGlow(float d)   // d: distance from the edge in pixels, outside positive
    {
        float line = Mathf.Exp(-(d / 2.4f) * (d / 2.4f));
        float soft = d >= 0f ? Mathf.Exp(-(d / 9f) * (d / 9f)) * 0.65f : Mathf.Exp(-(d / 5f) * (d / 5f)) * 0.4f;
        return Mathf.Clamp01(line + soft);
    }

    static Sprite MakeBoxSprite(Func<float, float> alpha)
    {
        const int size = 96, half = size / 2;
        const float corner = 10f;
        var texture = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
        var pixels = new Color32[size * size];
        float inner = half - BoxPad - corner;
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float qx = Mathf.Abs(x + 0.5f - half) - inner, qy = Mathf.Abs(y + 0.5f - half) - inner;
                float d = new Vector2(Mathf.Max(qx, 0f), Mathf.Max(qy, 0f)).magnitude + Mathf.Min(Mathf.Max(qx, qy), 0f) - corner;
                pixels[y * size + x] = new Color32(255, 255, 255, (byte)(Mathf.Clamp01(alpha(d)) * 255f));
            }
        texture.SetPixels32(pixels);
        texture.Apply(false, true);
        return Sprite.Create(texture, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect,
                             new Vector4(half - 1, half - 1, half - 1, half - 1));
    }

    // Circle border: the edge at CircleEdge of the radius (a 256 px sprite: its 1/128 is about a canvas unit on a
    // 250-unit minimap).
    static Sprite CircleGlowSprite => circleGlowSprite != null ? circleGlowSprite : (circleGlowSprite = MakeSprite(r => EdgeGlow((r - CircleEdge) * 150f), 256));
    static Sprite CircleLineSprite => circleLineSprite != null ? circleLineSprite : (circleLineSprite = MakeSprite(r => Mathf.Exp(-Mathf.Pow((r - CircleEdge) * 150f / 2.2f, 2f)), 256));

    static Sprite MakeSprite(Func<float, float> alpha, int size)
    {
        var texture = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
        var pixels = new Color32[size * size];
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float dx = (x + 0.5f) / size * 2f - 1f, dy = (y + 0.5f) / size * 2f - 1f;
                float r = Mathf.Sqrt(dx * dx + dy * dy);
                pixels[y * size + x] = new Color32(255, 255, 255, (byte)(Mathf.Clamp01(r > 1f ? 0f : alpha(r)) * 255f));
            }
        texture.SetPixels32(pixels);
        texture.Apply(false, true);
        return Sprite.Create(texture, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f));
    }

    static Sprite MakeSprite(Func<float, float> alpha)
    {
        const int size = 128;
        var texture = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
        var pixels = new Color32[size * size];
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float dx = (x + 0.5f) / size * 2f - 1f, dy = (y + 0.5f) / size * 2f - 1f;
                float r = Mathf.Sqrt(dx * dx + dy * dy);
                pixels[y * size + x] = new Color32(255, 255, 255, (byte)(Mathf.Clamp01(r > 1f ? 0f : alpha(r)) * 255f));
            }
        texture.SetPixels32(pixels);
        texture.Apply(false, true);
        return Sprite.Create(texture, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f));
    }
}
