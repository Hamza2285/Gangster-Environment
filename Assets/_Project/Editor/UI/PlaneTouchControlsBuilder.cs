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
    /// Builds the plane's touch control layout prefab (menu Tools > OpenworldCrime > UI > Build Plane Touch Controls; re-runnable,
    /// overwrites the prefab). Buttons only, icons without text. Left thumb: GLIDE LEFT / GLIDE RIGHT (bank) over TURN LEFT /
    /// TURN RIGHT (rudder). Right thumb: THRUST / BRAKE at the screen edge and PITCH UP / PITCH DOWN beside them, below the
    /// vehicle exit button. Each button presses the virtual input that <see cref="OpenworldCrime.Vehicles.PlaneController"/>
    /// reads. The prefab lives in Resources so <see cref="OpenworldCrime.Gameplay.GameplayRuntimeAddons"/> can put it into the
    /// scene's plane controls (<see cref="PlaneHudView.TouchControls"/>) at run time. Built in a preview scene: the open scene
    /// is untouched.
    /// </summary>
    public static class PlaneTouchControlsBuilder
    {
        private const string ArtFolder = "Assets/_Project/Art/Plane";
        private static readonly string[] ImportedIcons = { "GlideLeft", "GlideRight", "TurnLeft", "TurnRight", "PitchUp", "PitchDown" };

        [MenuItem("Tools/OpenworldCrime/UI/Build Plane Touch Controls")]
        public static void BuildMenu() => Debug.Log(Build());

        public static string Build()
        {
            ImportSprites();
            Sprite glideLeft = LoadSprite("GlideLeft"), glideRight = LoadSprite("GlideRight");
            Sprite turnLeft = LoadSprite("TurnLeft"), turnRight = LoadSprite("TurnRight");
            Sprite pitchUp = LoadSprite("PitchUp"), pitchDown = LoadSprite("PitchDown");
            Sprite thrust = LoadSprite("ThrottleUp"), brake = LoadSprite("ThrottleDown");
            if (glideLeft == null || glideRight == null || turnLeft == null || turnRight == null || pitchUp == null || pitchDown == null
                || thrust == null || brake == null)
                return "[PlaneTouchControlsBuilder] Missing button sprites under " + ArtFolder + ".";

            Scene preview = EditorSceneManager.NewPreviewScene();
            try
            {
                var root = new GameObject(PlaneHudView.TouchLayoutName, typeof(RectTransform));
                SceneManager.MoveGameObjectToScene(root, preview);
                var rootRect = (RectTransform)root.transform;
                rootRect.anchorMin = Vector2.zero;
                rootRect.anchorMax = Vector2.one;
                rootRect.offsetMin = rootRect.offsetMax = Vector2.zero;

                // Left thumb: bank on the top row, rudder below (bottom-left corner, under the minimap).
                var left = new Vector2(0f, 0f);
                Button(root, "Glide Left", glideLeft, "M_PlaneGlideLeft", left, new Vector2(120f, 330f), 150f);
                Button(root, "Glide Right", glideRight, "M_PlaneGlideRight", left, new Vector2(300f, 330f), 150f);
                Button(root, "Turn Left", turnLeft, "M_PlaneTurnLeft", left, new Vector2(120f, 140f), 150f);
                Button(root, "Turn Right", turnRight, "M_PlaneTurnRight", left, new Vector2(300f, 140f), 150f);

                // Right thumb: throttle at the edge, pitch beside it - both below the exit button at (-463, 475), size 132.
                var right = new Vector2(1f, 0f);
                Button(root, "Thrust", thrust, "M_PlaneThrottleUp", right, new Vector2(-135f, 340f), 160f);
                Button(root, "Brake", brake, "M_PlaneThrottleDown", right, new Vector2(-135f, 140f), 160f);
                Button(root, "Pitch Up", pitchUp, "M_PlanePitchUp", right, new Vector2(-325f, 320f), 145f);
                Button(root, "Pitch Down", pitchDown, "M_PlanePitchDown", right, new Vector2(-325f, 140f), 145f);

                string fullPath = "Assets/_Project/Resources/" + PlaneHudView.TouchLayoutResource + ".prefab";
                EnsureFolder("Assets/_Project/Resources/UI");
                PrefabUtility.SaveAsPrefabAsset(root, fullPath, out bool saved);
                return saved ? "[PlaneTouchControlsBuilder] Saved " + fullPath + "." : "[PlaneTouchControlsBuilder] Saving " + fullPath + " failed.";
            }
            finally
            {
                EditorSceneManager.ClosePreviewScene(preview);
            }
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

        private static Sprite LoadSprite(string file) => AssetDatabase.LoadAssetAtPath<Sprite>(ArtFolder + "/" + file + ".png");

        // The button art imports as UI sprites like the existing ThrottleUp / ThrottleDown.
        private static void ImportSprites()
        {
            foreach (string file in ImportedIcons)
            {
                string path = ArtFolder + "/" + file + ".png";
                if (AssetImporter.GetAtPath(path) is not TextureImporter importer) continue;
                if (importer.textureType == TextureImporterType.Sprite && !importer.mipmapEnabled) continue;
                importer.textureType = TextureImporterType.Sprite;
                importer.spriteImportMode = SpriteImportMode.Single;
                importer.mipmapEnabled = false;
                importer.alphaIsTransparency = true;
                importer.maxTextureSize = 256;
                importer.SaveAndReimport();
            }
        }

        private static void EnsureFolder(string folder)
        {
            if (AssetDatabase.IsValidFolder(folder)) return;
            int slash = folder.LastIndexOf('/');
            EnsureFolder(folder.Substring(0, slash));
            AssetDatabase.CreateFolder(folder.Substring(0, slash), folder.Substring(slash + 1));
        }
    }
}
