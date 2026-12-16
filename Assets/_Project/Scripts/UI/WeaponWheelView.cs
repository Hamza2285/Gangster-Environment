using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace OpenworldCrime.UI
{
    /// <summary>
    /// Visuals of the weapon wheel panel only: slot labels, availability and highlight.
    /// It owns no gameplay data and does not equip anything - UIManager drives it.
    /// The weapon circle (the user's design, Resources/Inventory): a dark round backdrop with four boxes on its edge - the fist
    /// on the right, the three picked weapons at the top, left and bottom (slot 0 = fist, 1-3 = the picks). The highlighted box
    /// glows pink, the others are white. The boxes take taps (touch: the circle opens from the weapon box and a tap equips).
    /// Behind it the whole screen (game and HUD) is shown heavily blurred: a snapshot taken as the circle opens.
    /// Without the design art it falls back to the scene's old radial slots (clockwise from the top).
    /// </summary>
    [DisallowMultipleComponent]
    public class WeaponWheelView : MonoBehaviour
    {
        [Serializable]
        private class SlotView
        {
            public Image background;
            public Text label;
            [Tooltip("Optional weapon icon.")]
            public Image icon;
        }

        [Header("Slots (clockwise from top)")]
        [SerializeField] private List<SlotView> slots = new List<SlotView>();

        [Header("Selection")]
        [Tooltip("Cursor distance (0-1) required before the highlight follows the direction.")]
        [SerializeField, Range(0f, 0.9f)] private float deadZone = 0.35f;
        [Tooltip("Optional marker that shows the current selection direction.")]
        [SerializeField] private RectTransform directionMarker;
        [SerializeField, Min(0f)] private float markerRadius = 90f;
        [Tooltip("Optional text in the wheel centre showing the highlighted slot name.")]
        [SerializeField] private Text selectedNameText;

        [Header("Colors")]
        [SerializeField] private Color normalColor = new Color(0f, 0f, 0f, 0.6f);
        [SerializeField] private Color highlightColor = new Color(1f, 0.75f, 0.1f, 0.9f);
        [SerializeField] private Color unavailableColor = new Color(0.3f, 0.3f, 0.3f, 0.35f);

        [Header("Weapon circle (design)")]
        [SerializeField] private float circleSize = 470f;
        [SerializeField] private Vector2 boxSize = new Vector2(206f, 150f);
        [SerializeField] private float boxDistance = 222f;

        /// <summary>A box was tapped / clicked (its slot index).</summary>
        public event Action<int> SlotClicked;

        public int SlotCount { get { EnsureBuilt(); return slots.Count; } }
        public int HighlightedIndex { get; private set; } = -1;

        private readonly List<bool> availability = new List<bool>();
        private readonly List<string> names = new List<string>();
        private readonly List<Vector2> directions = new List<Vector2>();   // design: each box's direction from the centre
        private readonly List<RectTransform> boxes = new List<RectTransform>();
        private bool design, built;
        private RawImage blur;
        private CanvasGroup group;
        private RenderTexture snapshot, blurred;
        private Coroutine blurRoutine;
        private Text emptyHint;

        // Fist right, then the picks top, left, bottom (the design's layout).
        private static readonly Vector2[] BoxDirections = { Vector2.right, Vector2.up, Vector2.left, Vector2.down };

        private void Awake() => EnsureBuilt();

        // Built on first use (UIManager fills the slots before it shows the panel, i.e. before Awake).
        private void EnsureBuilt()
        {
            if (built) return;
            built = true;
            if (InventoryArt.WhiteBox == null || InventoryArt.PinkBox == null) return;   // no art: the old radial slots
            BuildCircle();
        }

        private void Update()
        {
            if (!design) return;
            // The highlighted box breathes a little.
            float pulse = 1f + 0.03f * Mathf.Sin(Time.unscaledTime * Mathf.PI * 2f * 1.2f);
            for (int i = 0; i < boxes.Count; i++) boxes[i].localScale = Vector3.one * (i == HighlightedIndex ? 1.06f * pulse : 1f);
        }

        private void BuildCircle()
        {
            design = true;
            foreach (Transform child in transform) child.gameObject.SetActive(false);   // the old radial slots
            var own = GetComponent<Image>();
            if (own != null) own.enabled = false;

            // Its own canvas, over the whole HUD (the touch buttons, the minimap, the phone), so the blur covers them too.
            var canvas = GetComponent<Canvas>();
            if (canvas == null) canvas = gameObject.AddComponent<Canvas>();
            canvas.overrideSorting = true;
            canvas.sortingOrder = 1210;
            if (GetComponent<GraphicRaycaster>() == null) gameObject.AddComponent<GraphicRaycaster>();
            group = GetComponent<CanvasGroup>();
            if (group == null) group = gameObject.AddComponent<CanvasGroup>();

            blur = new GameObject("Blur", typeof(RectTransform)).AddComponent<RawImage>();
            blur.rectTransform.SetParent(transform, false);
            blur.color = new Color(0.78f, 0.76f, 0.84f, 1f);
            blur.raycastTarget = false;
            blur.enabled = false;

            // A tap anywhere off the boxes closes the circle (touch).
            var outside = NewImage("Outside", transform, null, new Color(0f, 0f, 0f, 0.25f));
            outside.rectTransform.sizeDelta = Vector2.one * 6000f;
            var outsideButton = outside.gameObject.AddComponent<Button>();
            outsideButton.transition = Selectable.Transition.None;
            outsideButton.onClick.AddListener(() => SlotClicked?.Invoke(-1));

            var circle = NewImage("Circle", transform, InventoryArt.Circle, new Color(1f, 1f, 1f, 0.92f));
            circle.rectTransform.sizeDelta = Vector2.one * circleSize;
            circle.raycastTarget = false;

            slots = new List<SlotView>();
            directionMarker = null;
            for (int i = 0; i < BoxDirections.Length; i++)
            {
                var box = NewImage("Box " + i, transform, InventoryArt.WhiteBox, Color.white);
                var rect = box.rectTransform;
                rect.sizeDelta = boxSize;
                rect.anchoredPosition = BoxDirections[i] * boxDistance;
                int index = i;
                var button = box.gameObject.AddComponent<Button>();
                button.transition = Selectable.Transition.None;
                button.navigation = new Navigation { mode = Navigation.Mode.None };
                button.onClick.AddListener(() => SlotClicked?.Invoke(index));

                var icon = NewImage("Icon", rect, null, Color.white);
                icon.rectTransform.sizeDelta = boxSize - new Vector2(52f, 46f);
                icon.rectTransform.anchoredPosition = new Vector2(0f, 8f);
                icon.preserveAspect = true;
                icon.raycastTarget = false;

                var label = NewText("Label", rect, 20, TextAnchor.LowerCenter);
                label.rectTransform.anchorMin = Vector2.zero;
                label.rectTransform.anchorMax = Vector2.one;
                label.rectTransform.offsetMin = new Vector2(8f, 12f);
                label.rectTransform.offsetMax = new Vector2(-8f, -8f);

                slots.Add(new SlotView { background = box, icon = icon, label = label });
                directions.Add(BoxDirections[i]);
                boxes.Add(rect);
            }

            selectedNameText = NewText("Selected Name", transform, 30, TextAnchor.MiddleCenter);
            selectedNameText.rectTransform.sizeDelta = new Vector2(230f, 90f);
            selectedNameText.fontStyle = FontStyle.Bold;

            emptyHint = NewText("Empty Hint", transform, 22, TextAnchor.MiddleCenter);
            emptyHint.rectTransform.anchoredPosition = new Vector2(0f, -boxDistance - boxSize.y * 0.5f - 46f);
            emptyHint.rectTransform.sizeDelta = new Vector2(700f, 40f);
            emptyHint.color = new Color(1f, 1f, 1f, 0.75f);
            emptyHint.text = "Pick your weapons in the phone's INVENTORY";
        }

        private void OnEnable()
        {
            if (!design) return;
            // (Set here: a nested canvas drops its sorting when set while inactive.)
            var canvas = GetComponent<Canvas>();
            if (canvas != null) { canvas.overrideSorting = true; canvas.sortingOrder = 1210; }
            if (blurRoutine != null) StopCoroutine(blurRoutine);
            blurRoutine = StartCoroutine(Snapshot());
        }

        private void OnDisable()
        {
            blurRoutine = null;
            if (blur != null) blur.enabled = false;
            if (group != null) group.alpha = 1f;
        }

        private void OnDestroy()
        {
            if (snapshot != null) { snapshot.Release(); Destroy(snapshot); }
            if (blurred != null) RenderTexture.ReleaseTemporary(blurred);
        }

        // Hidden for one frame, the screen is grabbed as it is, blurred, and shown behind the circle.
        private System.Collections.IEnumerator Snapshot()
        {
            if (group != null) group.alpha = 0f;
            blur.enabled = false;
            yield return new WaitForEndOfFrame();
            if (snapshot == null || snapshot.width != Screen.width || snapshot.height != Screen.height)
            {
                if (snapshot != null) { snapshot.Release(); Destroy(snapshot); }
                snapshot = new RenderTexture(Screen.width, Screen.height, 0, RenderTextureFormat.ARGB32);
            }
            ScreenCapture.CaptureScreenshotIntoRenderTexture(snapshot);
            if (blurred != null) RenderTexture.ReleaseTemporary(blurred);
            blurred = Blur(snapshot);
            blur.texture = blurred;
            // Some graphics APIs hand the screen back upside down.
            blur.uvRect = SystemInfo.graphicsUVStartsAtTop ? new Rect(0f, 1f, 1f, -1f) : new Rect(0f, 0f, 1f, 1f);
            CoverScreen(blur.rectTransform);
            blur.transform.SetAsFirstSibling();
            blur.enabled = true;
            if (group != null) group.alpha = 1f;
            blurRoutine = null;
        }

        // As blurred as it gets: halved five times (to 1/32), then doubled twice, each step smoothing the last.
        private static RenderTexture Blur(RenderTexture source)
        {
            int w = source.width, h = source.height;
            RenderTexture current = source;
            for (int i = 0; i < 7; i++)
            {
                bool down = i < 5;
                w = down ? Mathf.Max(4, w / 2) : w * 2;
                h = down ? Mathf.Max(4, h / 2) : h * 2;
                var next = RenderTexture.GetTemporary(w, h, 0, RenderTextureFormat.ARGB32);
                next.filterMode = FilterMode.Bilinear;
                Graphics.Blit(current, next);
                if (current != source) RenderTexture.ReleaseTemporary(current);
                current = next;
            }
            return current;
        }

        // The whole screen, whatever the panel's own size and place.
        private void CoverScreen(RectTransform rect)
        {
            var root = GetComponentInParent<Canvas>().rootCanvas.transform as RectTransform;
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0.5f);
            rect.position = root.position;
            float scale = rect.lossyScale.x > 0f ? root.lossyScale.x / rect.lossyScale.x : 1f;
            rect.sizeDelta = root.rect.size * scale;
        }

        /// <summary>Sets label and availability for one slot.</summary>
        public void SetSlot(int index, string displayName, bool available) => SetSlot(index, displayName, available, null);

        /// <summary>Sets label, availability and icon (hidden when null) for one slot.</summary>
        public void SetSlot(int index, string displayName, bool available, Sprite iconSprite)
        {
            EnsureBuilt();
            if (index < 0 || index >= slots.Count) return;
            if (design && index == 0) { iconSprite = InventoryArt.Fist; displayName = "Fist"; available = true; }
            // UIManager writes "Group\nWeapon"; the circle names just the weapon.
            if (design && !string.IsNullOrEmpty(displayName) && displayName.Contains("\n")) displayName = displayName.Substring(displayName.LastIndexOf('\n') + 1);
            Image iconImage = slots[index].icon;
            if (iconImage != null)
            {
                iconImage.sprite = iconSprite;
                iconImage.enabled = iconSprite != null;
                iconImage.color = available ? Color.white : new Color(1f, 1f, 1f, 0.35f);
            }
            while (availability.Count <= index) { availability.Add(false); names.Add(string.Empty); }
            availability[index] = available;
            names[index] = displayName;
            if (slots[index].label != null)
            {
                // The design shows the picture only; an empty spot says so.
                slots[index].label.text = !design ? displayName : string.IsNullOrEmpty(displayName) ? "EMPTY" : "";
                if (design) slots[index].label.alignment = string.IsNullOrEmpty(displayName) ? TextAnchor.MiddleCenter : TextAnchor.LowerCenter;
            }
            if (emptyHint != null)
            {
                bool anyPick = false;
                for (int i = 1; i < names.Count; i++) if (!string.IsNullOrEmpty(names[i])) anyPick = true;
                emptyHint.gameObject.SetActive(!anyPick);
            }
            RefreshColors();
        }

        /// <summary>Highlights a slot directly (e.g. the currently equipped weapon when the wheel opens).</summary>
        public void SetHighlighted(int index)
        {
            EnsureBuilt();
            HighlightedIndex = index >= 0 && index < slots.Count ? index : -1;
            if (selectedNameText != null) selectedNameText.text = HighlightedIndex >= 0 && HighlightedIndex < names.Count ? names[HighlightedIndex] : string.Empty;
            RefreshColors();
        }

        /// <summary>Updates the highlight from a cursor vector (length 0-1, +Y = up). Unavailable slots are skipped.</summary>
        public void UpdateSelection(Vector2 cursor)
        {
            if (directionMarker != null) directionMarker.anchoredPosition = cursor * markerRadius;
            if (slots.Count == 0 || cursor.magnitude < deadZone) return;

            int index;
            if (design)
            {
                // The box whose direction is closest to the cursor's.
                index = 0;
                float best = float.MinValue;
                Vector2 dir = cursor.normalized;
                for (int i = 0; i < directions.Count; i++)
                {
                    float dot = Vector2.Dot(dir, directions[i]);
                    if (dot > best) { best = dot; index = i; }
                }
            }
            else
            {
                // Clockwise angle from the top, 0-360.
                float angle = Mathf.Atan2(cursor.x, cursor.y) * Mathf.Rad2Deg;
                if (angle < 0f) angle += 360f;
                float step = 360f / slots.Count;
                index = Mathf.RoundToInt(angle / step) % slots.Count;
            }

            if (index != HighlightedIndex && IsAvailable(index)) SetHighlighted(index);
        }

        public bool IsAvailable(int index) => index >= 0 && index < availability.Count && availability[index];

        private void RefreshColors()
        {
            for (int i = 0; i < slots.Count; i++)
            {
                Image background = slots[i].background;
                if (background == null) continue;
                if (design)
                {
                    bool on = i == HighlightedIndex;
                    background.sprite = on ? InventoryArt.PinkBox : InventoryArt.WhiteBox;
                    background.color = on ? Color.white : IsAvailable(i) ? new Color(1f, 1f, 1f, 0.9f) : new Color(1f, 1f, 1f, 0.45f);
                    continue;
                }
                background.color = !IsAvailable(i) ? unavailableColor : (i == HighlightedIndex ? highlightColor : normalColor);
            }
        }

        private static Image NewImage(string name, Transform parent, Sprite sprite, Color colour)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var image = go.AddComponent<Image>();
            image.sprite = sprite;
            image.color = colour;
            return image;
        }

        private static Text NewText(string name, Transform parent, int size, TextAnchor align)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var text = go.AddComponent<Text>();
            text.font = GameButtonStyle.Font != null ? GameButtonStyle.Font : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            text.fontSize = size;
            text.alignment = align;
            text.color = Color.white;
            text.raycastTarget = false;
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            var shadow = go.AddComponent<Shadow>();
            shadow.effectColor = new Color(0f, 0f, 0f, 0.85f);
            shadow.effectDistance = new Vector2(1.5f, -1.5f);
            return text;
        }
    }
}
