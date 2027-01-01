using OpenworldCrime.Vehicles;
using UnityEngine;
using UnityEngine.UI;

namespace OpenworldCrime.UI
{
    /// <summary>
    /// The small bar at the bottom of the screen while driving with the touch controls: the car handling (DRIFT over SIMPLE,
    /// <see cref="DrivingStyleSetting"/>, the chosen one lit), headlights, horn and camera, with an arrow tab on top that slides the bar out of sight and back (remembered). Pictures: Resources/UI/CarBar, cut from
    /// sprite-sheet-n.png. Lives on RCC's touch canvas, so it comes and goes with the pedals; <see cref="CarTouchLayout"/>
    /// builds it, puts it in its place and tells it when the headlights are on.
    /// </summary>
    [DisallowMultipleComponent]
    public class CarQuickBar : MonoBehaviour
    {
        /// <summary>Size of the bar in units of a 1080 high screen (the tab sits on top of it).</summary>
        public const float Width = 472f, Height = 112f;

        private const string HiddenKey = "Driving.QuickBarHidden";
        private const string Art = "UI/CarBar/";
        private const float IconSize = 84f, IconStep = 104f, IconsX = 66f;   // the middle one of the three
        private const float StyleX = -158f, StyleWidth = 116f, StyleHeight = 43f, StyleGap = 6f;
        private const float TabWidth = 90f, TabHeight = 40f;
        private const float BottomMargin = 12f;
        private const float SlideSeconds = 0.18f;

        private static readonly Color LightsOnColour = new Color(0.55f, 1f, 0.25f, 1f);
        private static readonly Color IconColour = new Color(1f, 1f, 1f, 0.92f);

        private static readonly Color ChosenColour = new Color(1f, 0.76f, 0.1f, 0.95f), ChosenTextColour = new Color(0.1f, 0.08f, 0.02f, 1f);
        private static readonly Color OtherColour = new Color(0.08f, 0.08f, 0.08f, 0.7f), OtherTextColour = new Color(1f, 1f, 1f, 0.85f);

        private RectTransform slide;
        private CanvasGroup icons;
        private Image lights, tab, drift, simple;
        private Sprite arrowDown, arrowUp;
        private bool hidden;
        private float shown;   // 1 = out, 0 = slid away

        /// <summary>Builds the bar on <paramref name="canvas"/>, or returns null when its pictures are missing.</summary>
        public static CarQuickBar Build(Transform canvas)
        {
            Sprite panel = Load("Panel"), light = Load("Lights"), horn = Load("Horn"), view = Load("Camera");
            if (panel == null || light == null || horn == null || view == null)
            {
                Debug.LogWarning($"[{nameof(CarQuickBar)}] Pictures missing in Resources/{Art}: no quick bar in cars.");
                return null;
            }
            var rect = NewRect("Car Quick Bar", canvas);
            rect.anchorMin = rect.anchorMax = Vector2.zero;
            rect.pivot = new Vector2(0.5f, 0f);
            rect.sizeDelta = new Vector2(Width, Height);
            var bar = rect.gameObject.AddComponent<CarQuickBar>();
            bar.BuildParts(panel, light, horn, view);
            return bar;
        }

        /// <summary>Puts the bar's bottom middle at <paramref name="x"/> on the screen's lower edge (screen pixels).</summary>
        public void Place(float x, float unit)
        {
            var rect = (RectTransform)transform;
            rect.position = new Vector3(x, 0f, rect.position.z);
            float parentScale = rect.parent != null ? rect.parent.lossyScale.x : 1f;
            if (parentScale > 0f) rect.localScale = Vector3.one * (unit / parentScale);
        }

        public void ShowLights(bool on)
        {
            Color colour = on ? LightsOnColour : IconColour;
            if (lights.color != colour) lights.color = colour;
        }

        private void BuildParts(Sprite panel, Sprite light, Sprite horn, Sprite view)
        {
            hidden = PlayerPrefs.GetInt(HiddenKey, 0) == 1;
            shown = hidden ? 0f : 1f;
            arrowDown = Load("ArrowDown");
            arrowUp = Load("ArrowUp");

            slide = NewRect("Slide", transform);
            slide.anchorMin = Vector2.zero;
            slide.anchorMax = Vector2.one;
            slide.sizeDelta = Vector2.zero;

            var back = NewImage("Panel", slide, panel, Color.white);
            back.type = Image.Type.Sliced;
            Stretch(back.rectTransform);
            icons = back.gameObject.AddComponent<CanvasGroup>();

            lights = AddIcon("Lights", back.transform, light, IconsX - IconStep);
            lights.GetComponent<MobileGameButtons.TapButton>().onPress = ToggleHeadlights;
            // Held down for as long as the finger stays on it, like the horn button it takes the place of.
            AddIcon("Horn", back.transform, horn, IconsX).GetComponent<MobileGameButtons.TapButton>().action = "M_Horn";
            AddIcon("Camera", back.transform, view, IconsX + IconStep).GetComponent<MobileGameButtons.TapButton>().onPress = VehicleCameraViews.Switch;

            drift = AddStyle("Drift", "DRIFT", back.transform, 1f, DriveStyle.Pro);
            simple = AddStyle("Simple", "SIMPLE", back.transform, -1f, DriveStyle.Simple);
            ShowStyle(DrivingStyleSetting.Current);

            tab = NewImage("Show Hide", slide, arrowDown, Color.white);
            tab.rectTransform.anchorMin = tab.rectTransform.anchorMax = new Vector2(0.5f, 1f);
            tab.rectTransform.pivot = new Vector2(0.5f, 0f);
            tab.rectTransform.sizeDelta = new Vector2(TabWidth, TabHeight);
            tab.rectTransform.anchoredPosition = new Vector2(0f, 2f);
            tab.raycastPadding = new Vector4(-30f, 0f, -30f, -25f);   // easier to hit than it is big
            var tap = tab.gameObject.AddComponent<MobileGameButtons.TapButton>();
            tap.onPress = Toggle;
            Refresh();
        }

        private void OnEnable()
        {
            DrivingStyleSetting.Changed += ShowStyle;
            if (drift != null) ShowStyle(DrivingStyleSetting.Current);
        }

        private void OnDisable() => DrivingStyleSetting.Changed -= ShowStyle;

        private void ShowStyle(DriveStyle style)
        {
            Paint(drift, style == DriveStyle.Pro);
            Paint(simple, style == DriveStyle.Simple);
        }

        private static void Paint(Image box, bool chosen)
        {
            box.color = chosen ? ChosenColour : OtherColour;
            box.GetComponentInChildren<Text>(true).color = chosen ? ChosenTextColour : OtherTextColour;
        }

        private void Toggle()
        {
            hidden = !hidden;
            PlayerPrefs.SetInt(HiddenKey, hidden ? 1 : 0);
        }

        private void Update()
        {
            float target = hidden ? 0f : 1f;
            if (Mathf.Approximately(shown, target)) return;
            shown = Mathf.MoveTowards(shown, target, Time.unscaledDeltaTime / SlideSeconds);
            Refresh();
        }

        private void Refresh()
        {
            float amount = Mathf.SmoothStep(0f, 1f, shown);
            // Slid away, the tab alone is left standing on the lower edge of the screen.
            slide.anchoredPosition = new Vector2(0f, Mathf.Lerp(-Height, BottomMargin, amount));
            icons.alpha = amount;
            icons.blocksRaycasts = icons.interactable = !hidden;
            Sprite arrow = hidden ? arrowUp : arrowDown;
            if (tab.sprite != arrow) tab.sprite = arrow;
        }

        private static void ToggleHeadlights()
        {
            RCC_CarControllerV3 car = RCC_SceneManager.Instance != null ? RCC_SceneManager.Instance.activePlayerVehicle : null;
            if (car == null) return;
            car.lowBeamHeadLightsOn = !car.lowBeamHeadLightsOn;
            car.highBeamHeadLightsOn = false;
        }

        private static Image AddIcon(string name, Transform parent, Sprite sprite, float x)
        {
            Image image = NewImage(name, parent, sprite, IconColour);
            image.rectTransform.sizeDelta = Vector2.one * IconSize;
            image.rectTransform.anchoredPosition = new Vector2(x, 0f);
            image.raycastPadding = Vector4.one * -9f;
            image.gameObject.AddComponent<MobileGameButtons.TapButton>();
            return image;
        }

        // One of the two handling boxes: side 1 = the upper one, -1 = the lower one.
        private static Image AddStyle(string name, string label, Transform parent, float side, DriveStyle style)
        {
            Image box = NewImage(name, parent, PhoneArt.Rounded, OtherColour);
            box.type = Image.Type.Sliced;
            box.pixelsPerUnitMultiplier = 3f;
            box.rectTransform.sizeDelta = new Vector2(StyleWidth, StyleHeight);
            box.rectTransform.anchoredPosition = new Vector2(StyleX, side * (StyleHeight + StyleGap) * 0.5f);
            // Low boxes: the touch area goes on past the edge of the bar and meets the other one's in the middle.
            const float inner = -StyleGap * 0.5f, outer = -24f;
            box.raycastPadding = new Vector4(-16f, side > 0f ? inner : outer, -8f, side > 0f ? outer : inner);
            var tap = box.gameObject.AddComponent<MobileGameButtons.TapButton>();
            tap.onPress = () => DrivingStyleSetting.Set(style);

            var text = NewRect("Label", box.transform).gameObject.AddComponent<Text>();
            Stretch(text.rectTransform);
            text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            text.text = label;
            text.fontSize = 23;
            text.fontStyle = FontStyle.Bold;
            text.alignment = TextAnchor.MiddleCenter;
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            text.raycastTarget = false;
            return box;
        }

        private static Image NewImage(string name, Transform parent, Sprite sprite, Color colour)
        {
            var image = NewRect(name, parent).gameObject.AddComponent<Image>();
            image.sprite = sprite;
            image.color = colour;
            return image;
        }

        private static RectTransform NewRect(string name, Transform parent)
        {
            var rect = (RectTransform)new GameObject(name, typeof(RectTransform)).transform;
            rect.SetParent(parent, false);
            return rect;
        }

        private static void Stretch(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
        }

        private static Sprite Load(string name) => Resources.Load<Sprite>(Art + name);
    }
}
