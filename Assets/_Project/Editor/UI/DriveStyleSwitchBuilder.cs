using OpenworldCrime.UI;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace OpenworldCrime.EditorTools
{
    /// <summary>
    /// Builds Resources/UI/DriveStyleSwitch.prefab: the PRO / SIMPLE handling buttons for the driving touch controls (right side,
    /// between the rev counter and the handbrake): two rounded buttons, the chosen one lit. Placed at run time by GameplayRuntimeAddons.
    /// Menu Tools > OpenworldCrime > UI > Build Drive Style Switch.
    /// </summary>
    public static class DriveStyleSwitchBuilder
    {
        private const string PrefabPath = "Assets/_Project/Resources/UI/DriveStyleSwitch.prefab";

        // On the 1920 x 1080 touch canvas, anchored bottom right: above the handbrake, below the rev counter.
        private static readonly Vector2 Position = new Vector2(-190f, 640f);
        private static readonly Vector2 ButtonSize = new Vector2(150f, 66f);
        private const float Gap = 10f;

        [MenuItem("Tools/OpenworldCrime/UI/Build Drive Style Switch")]
        public static void Build()
        {
            // Unity's rounded UI button sprite (built in, ships with the player).
            Sprite pill = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/UISprite.psd");
            Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

            var root = new GameObject("DriveStyleSwitch", typeof(RectTransform));
            var rt = (RectTransform)root.transform;
            rt.anchorMin = rt.anchorMax = new Vector2(1f, 0f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = Position;
            rt.sizeDelta = new Vector2(ButtonSize.x * 2f + Gap, ButtonSize.y + 34f);

            var content = new GameObject("Content", typeof(RectTransform));
            var crt = (RectTransform)content.transform;
            crt.SetParent(rt, false);
            crt.anchorMin = Vector2.zero;
            crt.anchorMax = Vector2.one;
            crt.offsetMin = crt.offsetMax = Vector2.zero;

            Text caption = NewText("Caption", crt, font, "HANDLING", 22, new Color(1f, 1f, 1f, 0.8f));
            var capRt = caption.rectTransform;
            capRt.anchorMin = new Vector2(0f, 1f);
            capRt.anchorMax = new Vector2(1f, 1f);
            capRt.pivot = new Vector2(0.5f, 1f);
            capRt.anchoredPosition = Vector2.zero;
            capRt.sizeDelta = new Vector2(0f, 30f);
            var shadow = caption.gameObject.AddComponent<Shadow>();
            shadow.effectColor = new Color(0f, 0f, 0f, 0.8f);

            Button pro = NewButton("Pro", crt, pill, font, "DRIFT", -(ButtonSize.x + Gap) * 0.5f, out Image proImage, out Text proText);
            Button simple = NewButton("Simple", crt, pill, font, "SIMPLE", (ButtonSize.x + Gap) * 0.5f, out Image simpleImage, out Text simpleText);

            root.AddComponent<DriveStyleSwitch>().EditorSetup(content, pro, simple, proImage, simpleImage, proText, simpleText);
            PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            Object.DestroyImmediate(root);
            Debug.Log($"[DriveStyleSwitchBuilder] {PrefabPath} (pill sprite: {pill != null})");
        }

        private static Button NewButton(string name, RectTransform parent, Sprite sprite, Font font, string label, float x, out Image image, out Text text)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0f);
            rt.pivot = new Vector2(0.5f, 0f);
            rt.anchoredPosition = new Vector2(x, 0f);
            rt.sizeDelta = ButtonSize;
            image = go.GetComponent<Image>();
            image.sprite = sprite;
            image.type = Image.Type.Sliced;
            image.pixelsPerUnitMultiplier = 0.35f;   // rounder corners at this size
            var button = go.GetComponent<Button>();
            button.targetGraphic = image;
            ColorBlock colors = button.colors;
            colors.normalColor = Color.white;
            colors.highlightedColor = Color.white;
            colors.selectedColor = Color.white;
            colors.pressedColor = new Color(0.8f, 0.8f, 0.8f, 1f);
            button.colors = colors;
            var nav = button.navigation;
            nav.mode = Navigation.Mode.None;
            button.navigation = nav;
            text = NewText("Label", rt, font, label, 28, Color.white);
            text.fontStyle = FontStyle.Bold;
            text.raycastTarget = false;
            var trt = text.rectTransform;
            trt.anchorMin = Vector2.zero;
            trt.anchorMax = Vector2.one;
            trt.offsetMin = trt.offsetMax = Vector2.zero;
            return button;
        }

        private static Text NewText(string name, RectTransform parent, Font font, string value, int size, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Text));
            go.transform.SetParent(parent, false);
            var text = go.GetComponent<Text>();
            text.font = font;
            text.text = value;
            text.fontSize = size;
            text.color = color;
            text.alignment = TextAnchor.MiddleCenter;
            text.raycastTarget = false;
            return text;
        }
    }
}
