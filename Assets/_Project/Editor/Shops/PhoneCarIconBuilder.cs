using System.IO;
using OpenworldCrime.Shops;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace OpenworldCrime.EditorTools.Shops
{
    /// <summary>
    /// Makes the pictures of the showroom cars for the phone's Cars app: each catalog car's drivable prefab, seen from the front
    /// corner on a transparent background, saved as a sprite under Resources/Shops/CarIcons/&lt;prefab name&gt;.png
    /// (PhoneCarsPage loads them). Rendered in a preview scene, so no open scene is touched. Rerunnable.
    /// Tools > OpenworldCrime > Shops > Build Phone Car Pictures.
    /// </summary>
    public static class PhoneCarIconBuilder
    {
        private const string Folder = "Assets/_Project/Resources/Shops/CarIcons/";
        private const int Width = 384, Height = 240;

        [MenuItem("Tools/OpenworldCrime/Shops/Build Phone Car Pictures")]
        public static void Build() => Debug.Log(Run());

        public static string Run()
        {
            var guids = AssetDatabase.FindAssets("t:ShowroomCatalog");
            if (guids.Length == 0) return "[PhoneCarIconBuilder] no ShowroomCatalog";
            var catalog = AssetDatabase.LoadAssetAtPath<ShowroomCatalog>(AssetDatabase.GUIDToAssetPath(guids[0]));
            Directory.CreateDirectory(Folder);
            // New objects land in the open scene before they are moved to the preview scene: that marks it changed. It is not.
            var open = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
            bool wasDirty = open.isDirty;
            int made = 0;
            foreach (var entry in catalog.Cars)
            {
                if (entry == null || entry.drivablePrefab == null) continue;
                string path = Folder + entry.drivablePrefab.name + ".png";
                File.WriteAllBytes(path, Render(entry));
                AssetDatabase.ImportAsset(path);
                var importer = (TextureImporter)AssetImporter.GetAtPath(path);
                importer.textureType = TextureImporterType.Sprite;
                importer.spriteImportMode = SpriteImportMode.Single;
                importer.alphaIsTransparency = true;
                importer.mipmapEnabled = false;
                importer.SaveAndReimport();
                made++;
            }
            if (!wasDirty)
            {
                var clear = typeof(EditorSceneManager).GetMethod("ClearSceneDirtiness", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
                if (clear != null) clear.Invoke(null, new object[] { open });
            }
            return "[PhoneCarIconBuilder] made " + made + " pictures in " + Folder;
        }

        private static byte[] Render(ShowroomCatalog.Entry entry)
        {
            var scene = EditorSceneManager.NewPreviewScene();
            try
            {
                var car = (GameObject)PrefabUtility.InstantiatePrefab(entry.drivablePrefab, scene);
                car.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                var paint = car.GetComponent<OpenworldCrime.Vehicles.VehiclePaintVariants>();
                if (paint != null && entry.colourIndex >= 0) paint.ApplyVariant(entry.colourIndex);
                // Only what is drawn of the car (not its colliders or effects) frames the picture.
                Bounds bounds = new Bounds(car.transform.position, Vector3.zero);
                bool any = false;
                foreach (var r in car.GetComponentsInChildren<MeshRenderer>())
                {
                    if (!r.enabled || !r.gameObject.activeInHierarchy) continue;
                    if (any) bounds.Encapsulate(r.bounds); else { bounds = r.bounds; any = true; }
                }
                foreach (var r in car.GetComponentsInChildren<SkinnedMeshRenderer>())
                {
                    if (any) bounds.Encapsulate(r.bounds); else { bounds = r.bounds; any = true; }
                }

                // The lights and camera go under the car, so they are in the preview scene (not the open one).
                Transform holder = car.transform;
                var lightGo = new GameObject("Key Light");
                lightGo.transform.SetParent(holder, false);
                var light = lightGo.AddComponent<Light>();
                light.type = LightType.Directional;
                light.intensity = 1.6f;
                lightGo.transform.rotation = Quaternion.Euler(40f, -30f, 0f);
                var fillGo = new GameObject("Fill Light");
                fillGo.transform.SetParent(holder, false);
                var fill = fillGo.AddComponent<Light>();
                fill.type = LightType.Directional;
                fill.intensity = 0.8f;
                fillGo.transform.rotation = Quaternion.Euler(20f, 150f, 0f);

                var camGo = new GameObject("Camera");
                camGo.transform.SetParent(holder, false);
                var cam = camGo.AddComponent<Camera>();
                cam.scene = scene;
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = new Color(0f, 0f, 0f, 0f);
                cam.fieldOfView = 22f;
                cam.nearClipPlane = 0.1f;
                cam.farClipPlane = 200f;
                Vector3 view = Quaternion.Euler(14f, -145f, 0f) * Vector3.forward;   // from the front-left corner, a little above
                float radius = bounds.extents.magnitude;
                float distance = radius / Mathf.Sin(cam.fieldOfView * 0.5f * Mathf.Deg2Rad) * 0.62f;
                cam.transform.position = bounds.center - view * distance;
                cam.transform.rotation = Quaternion.LookRotation(view);

                var rt = new RenderTexture(Width, Height, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
                cam.targetTexture = rt;
                cam.Render();
                var previous = RenderTexture.active;
                RenderTexture.active = rt;
                var texture = new Texture2D(Width, Height, TextureFormat.RGBA32, false);
                texture.ReadPixels(new Rect(0, 0, Width, Height), 0, 0);
                texture.Apply();
                RenderTexture.active = previous;
                cam.targetTexture = null;
                rt.Release();
                Object.DestroyImmediate(rt);
                byte[] png = texture.EncodeToPNG();
                Object.DestroyImmediate(texture);
                return png;
            }
            finally
            {
                EditorSceneManager.ClosePreviewScene(scene);
            }
        }
    }
}
