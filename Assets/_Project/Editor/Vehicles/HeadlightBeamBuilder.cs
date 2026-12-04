using System.Collections.Generic;
using System.Text;
using OpenworldCrime.Vehicles;
using UnityEditor;
using UnityEngine;

namespace OpenworldCrime.EditorTools
{
    /// <summary>
    /// Fake headlights (<see cref="VehicleHeadlightBeams"/>):
    /// - creates the shared material and the settings (Resources/HeadlightBeamSettings, used by every car without its own);
    /// - on the new-model car prefabs (one combined lamp atlas, so the lamp area is not known from the materials) writes the
    ///   exact lamp centres, found from the lit texels of the atlas emission map on the front of the body mesh.
    ///   FinalCarBuilder.NewModels calls <see cref="Attach"/> on every build; the menu re-applies it without a rebuild.
    /// The older car prefabs are not edited: VehicleLights adds the component at runtime and it places the lamps itself.
    /// Menu: Tools > OpenworldCrime > Vehicles > Build Headlight Beams.
    /// </summary>
    public static class HeadlightBeamBuilder
    {
        private const string ShaderName = "OpenworldCrime/Vehicles/Headlight Beam";
        private const string MaterialPath = "Assets/_Project/Materials/Vehicles/Effects/HeadlightBeam.mat";
        private const string SettingsPath = "Assets/_Project/Resources/" + HeadlightBeamSettings.ResourceName + ".asset";
        private static readonly string[] NewModelFolders =
        {
            "Assets/_Project/Prefabs/Vehicles/Drivable/NewModels",
            "Assets/_Project/Prefabs/Vehicles/Traffic/NewModels"
        };
        private static readonly string[] NewModelExtras =
        {
            "Assets/_Project/Prefabs/Police/PoliceCruiser_N08.prefab",
            "Assets/_Project/Prefabs/Vehicles/Taxi_Service_N01.prefab"
        };

        private const float LitThreshold = 0.22f;
        private const float FrontDepth = 0.9f; // metres behind the nose searched for lamp texels
        private const int MinLampVertices = 3;

        [MenuItem("Tools/OpenworldCrime/Vehicles/Build Headlight Beams")]
        private static void BuildMenu()
        {
            string report = Build();
            Debug.Log(report);
        }

        /// <summary>Creates the assets and writes the lamp centres on the new-model prefabs. Returns a report.</summary>
        public static string Build()
        {
            var report = new StringBuilder("[HeadlightBeamBuilder]\n");
            HeadlightBeamSettings settings = EnsureAssets(report);
            var paths = new List<string>();
            foreach (string guid in AssetDatabase.FindAssets("t:Prefab", NewModelFolders)) paths.Add(AssetDatabase.GUIDToAssetPath(guid));
            foreach (string path in NewModelExtras) if (AssetDatabase.LoadAssetAtPath<GameObject>(path) != null) paths.Add(path);
            foreach (string path in paths)
            {
                GameObject root = PrefabUtility.LoadPrefabContents(path);
                try
                {
                    string line = Attach(root, settings);
                    if (line == null) continue;
                    PrefabUtility.SaveAsPrefabAsset(root, path);
                    report.AppendLine($"{System.IO.Path.GetFileNameWithoutExtension(path)}: {line}");
                }
                finally { PrefabUtility.UnloadPrefabContents(root); }
            }
            AssetDatabase.SaveAssets();
            return report.ToString();
        }

        /// <summary>Adds / updates the fake headlights on a car prefab root (null when it has no VehicleLights).</summary>
        public static string Attach(GameObject root, HeadlightBeamSettings settings = null)
        {
            var lights = root.GetComponent<VehicleLights>();
            if (lights == null) return null;
            if (settings == null) settings = AssetDatabase.LoadAssetAtPath<HeadlightBeamSettings>(SettingsPath);
            var beams = root.GetComponent<VehicleHeadlightBeams>();
            if (beams == null) beams = root.AddComponent<VehicleHeadlightBeams>();
            if (FindLamps(root, lights, out Vector3 left, out Vector3 right, out string how))
            {
                beams.SetCustomLamps(left, right, settings, lights);
            }
            else
            {
                var so = new SerializedObject(beams);
                so.FindProperty("useCustomLamps").boolValue = false;
                so.FindProperty("settings").objectReferenceValue = settings;
                so.FindProperty("lights").objectReferenceValue = lights;
                so.ApplyModifiedPropertiesWithoutUndo();
            }
            EditorUtility.SetDirty(beams);
            return how;
        }

        private static HeadlightBeamSettings EnsureAssets(StringBuilder report)
        {
            var material = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
            if (material == null)
            {
                Shader shader = Shader.Find(ShaderName);
                if (shader == null)
                {
                    report.AppendLine($"Shader '{ShaderName}' not found.");
                    return null;
                }
                material = new Material(shader) { name = "HeadlightBeam", enableInstancing = false };
                AssetDatabase.CreateAsset(material, MaterialPath);
                report.AppendLine("Created " + MaterialPath);
            }
            var settings = AssetDatabase.LoadAssetAtPath<HeadlightBeamSettings>(SettingsPath);
            if (settings == null)
            {
                settings = ScriptableObject.CreateInstance<HeadlightBeamSettings>();
                AssetDatabase.CreateAsset(settings, SettingsPath);
                report.AppendLine("Created " + SettingsPath);
            }
            var so = new SerializedObject(settings);
            so.FindProperty("material").objectReferenceValue = material;
            so.ApplyModifiedPropertiesWithoutUndo();
            return settings;
        }

        // Lamp centres = mean of the front body vertices whose atlas emission texel is lit, one cluster per side.
        private static bool FindLamps(GameObject root, VehicleLights lights, out Vector3 left, out Vector3 right, out string how)
        {
            left = right = Vector3.zero;
            how = "auto placement (no lit lamp texels found)";
            Matrix4x4 toRoot = root.transform.worldToLocalMatrix;
            var leftSum = Vector3.zero;
            var rightSum = Vector3.zero;
            int leftCount = 0, rightCount = 0;
            var uvs = new List<Vector2>();
            var vertices = new List<Vector3>();
            var seen = new HashSet<Mesh>();
            foreach (VehicleLights.LightSlot slot in lights.Slots)
            {
                // The full-detail body only (its Distance LOD repeats the same lamps).
                if (slot.role != VehicleLightRole.Combined || slot.renderer == null || slot.renderer.name.Contains("Distance")) continue;
                var filter = slot.renderer.GetComponent<MeshFilter>();
                Mesh mesh = filter != null ? filter.sharedMesh : null;
                if (mesh == null || !mesh.isReadable || !seen.Add(mesh)) continue;
                Material[] mats = slot.renderer.sharedMaterials;
                if (slot.materialIndex >= mats.Length || mats[slot.materialIndex] == null) continue;
                Material material = mats[slot.materialIndex];
                Texture emission = material.HasProperty("_EmissionMap") ? material.GetTexture("_EmissionMap") : null;
                if (emission == null) continue;
                Color[] texels = ReadTexture(emission, 1024, out int size);
                // Car01 atlas: lamp mask in R (G metal, B smoothness); Car02 atlas: emission colour in RGB.
                bool maskInRed = material.shader != null && material.shader.name.StartsWith("Car01");

                Matrix4x4 m = toRoot * slot.renderer.transform.localToWorldMatrix;
                mesh.GetVertices(vertices);
                mesh.GetUVs(0, uvs);
                int[] indices = mesh.GetIndices(Mathf.Min(slot.materialIndex, mesh.subMeshCount - 1));
                float frontZ = float.MinValue;
                foreach (int i in indices) frontZ = Mathf.Max(frontZ, m.MultiplyPoint3x4(vertices[i]).z);
                var used = new HashSet<int>();
                foreach (int i in indices)
                {
                    if (!used.Add(i)) continue;
                    Vector3 p = m.MultiplyPoint3x4(vertices[i]);
                    if (p.z < frontZ - FrontDepth) continue;
                    Vector2 uv = uvs[i];
                    int x = Mathf.Clamp(Mathf.FloorToInt(Mathf.Repeat(uv.x, 1f) * size), 0, size - 1);
                    int y = Mathf.Clamp(Mathf.FloorToInt(Mathf.Repeat(uv.y, 1f) * size), 0, size - 1);
                    Color c = texels[y * size + x];
                    float lit = maskInRed ? c.r : Mathf.Max(c.r, Mathf.Max(c.g, c.b));
                    if (lit < LitThreshold) continue;
                    if (p.x < 0f) { leftSum += p; leftCount++; }
                    else { rightSum += p; rightCount++; }
                }
            }
            if (leftCount < MinLampVertices || rightCount < MinLampVertices) return false;
            left = leftSum / leftCount;
            right = rightSum / rightCount;
            how = $"lamps from emission texels L {left:F2} ({leftCount} v) R {right:F2} ({rightCount} v)";
            return true;
        }

        // Reads any texture (compressed / not readable included) through a small render texture.
        private static Color[] ReadTexture(Texture source, int size, out int outSize)
        {
            outSize = size;
            RenderTexture previous = RenderTexture.active;
            RenderTexture rt = RenderTexture.GetTemporary(size, size, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear);
            Graphics.Blit(source, rt);
            RenderTexture.active = rt;
            var copy = new Texture2D(size, size, TextureFormat.RGBA32, false, true);
            copy.ReadPixels(new Rect(0, 0, size, size), 0, 0);
            copy.Apply();
            RenderTexture.active = previous;
            RenderTexture.ReleaseTemporary(rt);
            Color[] texels = copy.GetPixels();
            Object.DestroyImmediate(copy);
            return texels;
        }
    }
}
