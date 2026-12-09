using OpenworldCrime.Controls;
using OpenworldCrime.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace OpenworldCrime.EditorTools
{
    /// <summary>
    /// Builds the boat's touch control layout prefab (menu Tools > OpenworldCrime > UI > Build Boat Touch Controls; re-runnable,
    /// overwrites it), the same way as the plane's (PlaneTouchControlsBuilder): icon buttons without text. Left thumb: STEER LEFT /
    /// STEER RIGHT; right thumb: THROTTLE over REVERSE at the screen edge, below the vehicle exit button. Each button presses the
    /// virtual input <see cref="OpenworldCrime.Vehicles.BoatController"/> reads. The icons are drawn here (round blue buttons
    /// like the plane's) into Assets/_Project/Art/Boat. The prefab lives in Resources (<see cref="BoatHudView.TouchLayoutResource"/>)
    /// so <see cref="OpenworldCrime.Gameplay.GameplayRuntimeAddons"/> can put it on the touch controls canvas at run time.
    /// Built in a preview scene: the open scene is untouched.
    /// </summary>
    public static class BoatTouchControlsBuilder
    {
        public const string LayoutName = "Boat Touch Layout";
        private const string ArtFolder = "Assets/_Project/Art/Boat";
        private static readonly Color Disc = new Color(0.19f, 0.31f, 0.56f, 0.96f);

        [MenuItem("Tools/OpenworldCrime/UI/Build Boat Touch Controls")]
        public static void BuildMenu() => Debug.Log(Build());

        public static string Build()
        {
            ProceduralArt.EnsureFolder(ArtFolder);
            Sprite forward = Icon("BoatForward", (x, y) => Arrow(x, y));
            Sprite reverse = Icon("BoatReverse", (x, y) => Arrow(x, -y));
            Sprite left = Icon("BoatLeft", (x, y) => Arrow(y, -x));
            Sprite right = Icon("BoatRight", (x, y) => Arrow(y, x));

            Scene preview = EditorSceneManager.NewPreviewScene();
            try
            {
                var root = new GameObject(LayoutName, typeof(RectTransform));
                SceneManager.MoveGameObjectToScene(root, preview);
                var rootRect = (RectTransform)root.transform;
                rootRect.anchorMin = Vector2.zero;
                rootRect.anchorMax = Vector2.one;
                rootRect.offsetMin = rootRect.offsetMax = Vector2.zero;

                var bottomLeft = new Vector2(0f, 0f);
                Button(root, "Steer Left", left, "M_BoatLeft", bottomLeft, new Vector2(130f, 150f), 170f);
                Button(root, "Steer Right", right, "M_BoatRight", bottomLeft, new Vector2(330f, 150f), 170f);
                // Right thumb: below the exit button at (-463, 475), size 132.
                var bottomRight = new Vector2(1f, 0f);
                Button(root, "Throttle", forward, "M_BoatForward", bottomRight, new Vector2(-140f, 345f), 175f);
                Button(root, "Reverse", reverse, "M_BoatReverse", bottomRight, new Vector2(-140f, 140f), 150f);

                string fullPath = "Assets/_Project/Resources/" + BoatHudView.TouchLayoutResource + ".prefab";
                ProceduralArt.EnsureFolder("Assets/_Project/Resources/UI");
                PrefabUtility.SaveAsPrefabAsset(root, fullPath, out bool saved);
                return saved ? "[BoatTouchControlsBuilder] Saved " + fullPath + "." : "[BoatTouchControlsBuilder] Saving " + fullPath + " failed.";
            }
            finally
            {
                EditorSceneManager.ClosePreviewScene(preview);
            }
        }

        // An upward arrow (u, v in -1..1): shaft and head; other directions are the same glyph with the axes swapped / flipped.
        private static float Arrow(float x, float y)
        {
            float shaft = ProceduralArt.Segment(x, y, new Vector2(0f, -0.45f), new Vector2(0f, 0.3f), 0.1f);
            float headLeft = ProceduralArt.Segment(x, y, new Vector2(0f, 0.48f), new Vector2(-0.33f, 0.14f), 0.1f);
            float headRight = ProceduralArt.Segment(x, y, new Vector2(0f, 0.48f), new Vector2(0.33f, 0.14f), 0.1f);
            return Mathf.Max(shaft, Mathf.Max(headLeft, headRight));
        }

        private static Sprite Icon(string file, System.Func<float, float, float> glyph)
        {
            string path = ArtFolder + "/" + file + ".png";
            ProceduralArt.Icon(path, glyph, Disc);
            return AssetDatabase.LoadAssetAtPath<Sprite>(path);
        }

        private static void Button(GameObject parent, string name, Sprite sprite, string inputName, Vector2 anchor, Vector2 position, float size)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(VirtualButton));
            var rect = (RectTransform)go.transform;
            rect.SetParent(parent.transform, false);
            rect.anchorMin = rect.anchorMax = anchor;
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.sizeDelta = new Vector2(size, size);
            rect.anchoredPosition = position;
            var image = go.GetComponent<Image>();
            image.sprite = sprite;
            image.preserveAspect = true;
            image.color = new Color(1f, 1f, 1f, 0.95f);

            var button = new SerializedObject(go.GetComponent<VirtualButton>());
            button.FindProperty("buttonName").stringValue = inputName;
            button.FindProperty("targetGraphic").objectReferenceValue = image;
            button.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}
