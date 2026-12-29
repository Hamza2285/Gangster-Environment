using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace OpenworldCrime.UI.Menu
{
    /// <summary>
    /// The panel style of the splash and loading screens: a slanted window on the left with a picture slowly zooming in, a
    /// one-line tip or feature on the right that changes together with the picture, and a dark blurred copy of the picture
    /// behind it all. The top of the screen is kept free for banner ads.
    /// Installed at run time in place of the full-screen artwork of every <see cref="ArtSlideshow"/> (splash, menu loading
    /// screen, story loading screen), so no scene is changed; the content is the <see cref="SplashPanelSet"/> in Resources.
    /// Without that asset the old artwork simply stays. Unscaled time; only its own few graphics change per frame.
    /// </summary>
    [DisallowMultipleComponent]
    public class SplashPanelView : MonoBehaviour
    {
        private const float SlideSeconds = 4.5f;
        private const float FadeSeconds = 0.8f;
        // Zoom at the start of a picture and what it gains per second. Constant speed: it never slows to a stop on screen.
        private const float ZoomStart = 1.02f;
        private const float ZoomPerSecond = 0.03f;
        // Long frames while the game loads must not make the picture jump.
        private const float MaxStep = 0.05f;

        // Panel artwork measures (its pixels, from its top left).
        private static readonly Vector2 PanelSize = new Vector2(1823f, 622f);
        private static readonly Vector2 WindowTL = new Vector2(96f, 70f), WindowTR = new Vector2(915f, 70f);
        private static readonly Vector2 WindowBR = new Vector2(758f, 587f), WindowBL = new Vector2(2f, 587f);
        private const float CornerCut = 8f;
        private static readonly Rect TabArea = new Rect(215f, 4f, 335f, 64f);
        private static readonly Rect LineArea = new Rect(950f, 130f, 700f, 370f);

        // Share of the screen the panel may take, and its centre's height above the middle.
        private const float MaxWidth = 0.95f;
        private const float MaxHeight = 0.576f;
        private const float CentreLift = 0.008f;

        private class Layer
        {
            public WindowPicture Picture;
            public RawImage Backdrop;
            public RenderTexture Blur;
            public Vector2 Focus;
            public float Age;
        }

        // The order is shuffled once per session and carried on from screen to screen, so nothing repeats early.
        private static readonly List<int> order = new List<int>();
        private static int next;

        private SplashPanelSet set;
        private RectTransform area, panel, titleRoot;
        private readonly Layer[] layers = new Layer[2];
        private int front;
        private float shownFor;
        private bool fading;
        private Text tab, line;
        private Vector2 lineHome;
        private string nextTitle, nextLine;
        private Vector2 laidOutFor;

        /// <summary>Name of the picture on screen (for tests / logs).</summary>
        public string CurrentPicture { get; private set; }

        private void Build(SplashPanelSet content)
        {
            set = content;
            area = (RectTransform)transform;
            for (int i = 0; i < 2; i++)
            {
                layers[i] = new Layer { Backdrop = NewGraphic<RawImage>("Backdrop " + i, area) };
                Stretch(layers[i].Backdrop.rectTransform);
            }
            panel = NewRect("Panel", area);
            panel.sizeDelta = PanelSize;
            for (int i = 0; i < 2; i++)
            {
                layers[i].Picture = NewGraphic<WindowPicture>("Picture " + i, panel);
                Stretch(layers[i].Picture.rectTransform);
                layers[i].Picture.SetShape(WindowShape());
            }
            Image frame = NewGraphic<Image>("Frame", panel);
            frame.sprite = set.panel;
            Stretch(frame.rectTransform);
            tab = NewText("Title", TabArea, 46, TextAnchor.MiddleCenter);
            line = NewText("Line", LineArea, 66, TextAnchor.MiddleCenter);
            line.lineSpacing = 1.1f;
            lineHome = line.rectTransform.anchoredPosition;
            HideOldArt();
            Layout();
            Fill(0);
            Fade(0, 1f);
            Fade(1, 0f);
            ShowText(1f, 0f);
        }

        private void OnDestroy()
        {
            foreach (Layer layer in layers)
                if (layer != null && layer.Blur != null) { layer.Blur.Release(); Destroy(layer.Blur); }
        }

        private void Update()
        {
            if (set == null) return;
            if (area.rect.size != laidOutFor) Layout();
            float dt = Mathf.Min(Time.unscaledDeltaTime, MaxStep);
            shownFor += dt;
            if (!fading && shownFor >= SlideSeconds && set.slides.Length > 1)
            {
                fading = true;
                shownFor = 0f;
                // The incoming picture is drawn over the outgoing one.
                int back = 1 - front;
                Fill(back);
                layers[back].Picture.transform.SetSiblingIndex(1);
                layers[back].Backdrop.transform.SetSiblingIndex(1);
                Fade(back, 0f);
            }
            if (fading)
            {
                float k = Mathf.Clamp01(shownFor / FadeSeconds);
                Fade(1 - front, Smooth(k));
                // Old line out to the left, new line in from the right.
                if (k < 0.5f) ShowText(1f - Smooth(k * 2f), -Smooth(k * 2f));
                else
                {
                    tab.text = nextTitle;
                    line.text = nextLine;
                    ShowText(Smooth(k * 2f - 1f), 1f - Smooth(k * 2f - 1f));
                }
                if (k >= 1f)
                {
                    Fade(front, 0f);
                    front = 1 - front;
                    fading = false;
                }
            }
            foreach (Layer layer in layers)
            {
                if (layer.Picture.color.a <= 0f) continue;
                layer.Age += dt;
                layer.Picture.SetView(ZoomStart + ZoomPerSecond * layer.Age, layer.Focus);
            }
        }

        // Puts the next picture on a layer and gets its text ready.
        private void Fill(int index)
        {
            if (order.Count != set.slides.Length) Shuffle(set.slides.Length);
            SplashPanelSet.Slide slide = set.slides[order[next % order.Count]];
            next = (next + 1) % order.Count;
            Layer layer = layers[index];
            layer.Age = 0f;
            layer.Focus = slide.focus;
            layer.Picture.SetPicture(slide.picture);
            layer.Picture.SetView(ZoomStart, slide.focus);
            Blur(slide.picture, layer);
            layer.Backdrop.texture = layer.Blur;
            nextTitle = slide.title.ToUpperInvariant();
            nextLine = slide.line;
            if (!fading) { tab.text = nextTitle; line.text = nextLine; }
            CurrentPicture = slide.picture != null ? slide.picture.name : "-";
        }

        // A tiny copy of the picture, made in halving steps; stretched over the screen it reads as a strong blur.
        private static void Blur(Texture source, Layer layer)
        {
            if (layer.Blur == null) layer.Blur = new RenderTexture(30, 17, 0) { name = "Splash Backdrop", filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            if (source == null) return;
            RenderTexture from = null;
            for (int w = 480, h = 270; w >= 60; w /= 2, h /= 2)
            {
                RenderTexture to = RenderTexture.GetTemporary(w, h, 0);
                to.filterMode = FilterMode.Bilinear;
                Graphics.Blit(from != null ? from : source, to);
                if (from != null) RenderTexture.ReleaseTemporary(from);
                from = to;
            }
            Graphics.Blit(from, layer.Blur);
            RenderTexture.ReleaseTemporary(from);
        }

        private void Fade(int index, float alpha)
        {
            layers[index].Picture.color = new Color(1f, 1f, 1f, alpha);
            layers[index].Backdrop.color = new Color(0.17f, 0.12f, 0.16f, alpha);
        }

        private void ShowText(float alpha, float side)
        {
            line.color = new Color(1f, 1f, 1f, alpha);
            tab.color = new Color(1f, 1f, 1f, alpha);
            line.rectTransform.anchoredPosition = lineHome + new Vector2(side * 45f, 0f);
        }

        private void Layout()
        {
            Vector2 size = area.rect.size;
            if (size.x <= 0f || size.y <= 0f) return;
            laidOutFor = size;
            float scale = Mathf.Min(size.x * MaxWidth / PanelSize.x, size.y * MaxHeight / PanelSize.y);
            panel.localScale = new Vector3(scale, scale, 1f);
            panel.anchoredPosition = new Vector2(0f, size.y * CentreLift);
            if (titleRoot == null) return;
            // The splash title sits in the space left under the panel (its scale is animated by SplashController).
            float below = size.y * (0.5f + CentreLift) - PanelSize.y * scale * 0.5f;
            titleRoot.sizeDelta = new Vector2(titleRoot.sizeDelta.x, below * 0.82f);
            titleRoot.anchoredPosition = new Vector2(0f, below * 0.08f);
            foreach (Text text in titleRoot.GetComponentsInChildren<Text>(true))
                text.fontSize = Mathf.RoundToInt(below * (text.name == "Tagline" ? 0.17f : 0.5f));
        }

        // The full-screen artwork, its light effects, the bottom shade and the old corner tip give way to the panel.
        private void HideOldArt()
        {
            Transform slides = transform.parent, screen = slides.parent;
            foreach (Transform child in slides) if (child != transform) child.gameObject.SetActive(false);
            foreach (string old in new[] { "Ambience", "Shade Bottom", "Safe Area/Tip" })
            {
                Transform t = screen.Find(old);
                if (t != null) t.gameObject.SetActive(false);
            }
            titleRoot = screen.Find("Safe Area/Content/Title") as RectTransform;
        }

        private static Vector2[] WindowShape()
        {
            Vector2[] corners = { WindowTL, WindowTR, WindowBR, WindowBL };
            var shape = new Vector2[8];
            for (int i = 0; i < 4; i++)
            {
                // Each corner is cut off a little: the frame's corners are rounded.
                Vector2 c = corners[i];
                shape[i * 2] = ToLocal(Vector2.MoveTowards(c, corners[(i + 3) % 4], CornerCut));
                shape[i * 2 + 1] = ToLocal(Vector2.MoveTowards(c, corners[(i + 1) % 4], CornerCut));
            }
            return shape;
        }

        private static Vector2 ToLocal(Vector2 pixel) => new Vector2(pixel.x - PanelSize.x * 0.5f, PanelSize.y * 0.5f - pixel.y);

        private static void Shuffle(int count)
        {
            order.Clear();
            for (int i = 0; i < count; i++) order.Insert(Random.Range(0, order.Count + 1), i);
            next = 0;
        }

        private Text NewText(string name, Rect box, int size, TextAnchor anchor)
        {
            Text text = NewGraphic<Text>(name, panel);
            text.rectTransform.sizeDelta = box.size;
            text.rectTransform.anchoredPosition = ToLocal(box.center);
            text.font = set.font;
            text.fontSize = size;
            text.resizeTextForBestFit = true;
            text.resizeTextMinSize = 20;
            text.resizeTextMaxSize = size;
            text.alignment = anchor;
            var shadow = text.gameObject.AddComponent<Shadow>();
            shadow.effectColor = new Color(0f, 0f, 0f, 0.7f);
            shadow.effectDistance = new Vector2(3f, -3f);
            return text;
        }

        private static RectTransform NewRect(string name, Transform parent)
        {
            var rect = (RectTransform)new GameObject(name, typeof(RectTransform)).transform;
            rect.SetParent(parent, false);
            return rect;
        }

        private static T NewGraphic<T>(string name, Transform parent) where T : Graphic
        {
            T graphic = NewRect(name, parent).gameObject.AddComponent<T>();
            graphic.raycastTarget = false;
            return graphic;
        }

        private static void Stretch(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
        }

        private static float Smooth(float t) => 0.5f - 0.5f * Mathf.Cos(Mathf.Clamp01(t) * Mathf.PI);

        // ------------------------------------------------------------------ install

        private static bool hooked;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            hooked = false;
            order.Clear();
            next = 0;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Install()
        {
            if (!hooked)
            {
                SceneManager.sceneLoaded += (scene, mode) => AttachAll();
                hooked = true;
            }
            AttachAll();
        }

        private static void AttachAll()
        {
            ArtSlideshow[] shows = FindObjectsByType<ArtSlideshow>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            if (shows.Length == 0) return;
            var content = Resources.Load<SplashPanelSet>(SplashPanelSet.ResourcePath);
            if (content == null || !content.IsValid) return;
            foreach (ArtSlideshow show in shows)
            {
                if (show.transform.Find("Splash Panel") != null) continue;
                RectTransform host = NewRect("Splash Panel", show.transform);
                Stretch(host);
                host.gameObject.AddComponent<SplashPanelView>().Build(content);
            }
        }
    }
}
