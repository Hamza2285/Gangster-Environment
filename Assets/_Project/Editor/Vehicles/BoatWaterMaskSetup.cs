using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace OpenworldCrime.EditorTools
{
    /// <summary>
    /// The boat's cockpit floor sits only a few centimetres above its water line, so as soon as it pitches or rolls the (transparent)
    /// sea surface showed across the floor and the swim platform. This adds an invisible depth-only lid ("Water Mask", shader
    /// OpenworldCrime/BoatWaterMask) across the hull's opening: drawn after the opaque scene and before the sea, it hides the sea
    /// wherever the hull is, and nothing else. Two levels: the cockpit inside the tubes (just under the tube tops) and the lower swim
    /// platform behind the transom bench, joined by a step face across the transom.
    /// Menu Tools > OpenworldCrime > Boat > Add Water Mask (re-runnable; also run by Build Boat Prefab).
    /// </summary>
    public static class BoatWaterMaskSetup
    {
        private const string MeshPath = "Assets/_Project/Prefabs/Vehicles/Boat/BoatWaterMask.asset";
        private const string MaterialPath = "Assets/_Project/Materials/Vehicles/Boat/M_BoatWaterMask.mat";
        private const string ShaderName = "OpenworldCrime/BoatWaterMask";
        private const string ChildName = "Water Mask";

        // Boat space (bow +z, water line y 0), measured on Boat_5_1: floor y 0.03, tube tops about 0.5, transom bench at z -1.95
        // (0.31 high), platform 0.17 high out to z -2.7, tubes centred at x +-1.25.
        private const float CockpitHeight = 0.45f;
        private const float PlatformHeight = 0.32f;
        private const float TransomZ = -1.95f;
        private const float PlatformEndZ = -2.68f;
        // Half widths along the cockpit, stern to bow (z, half width): inside the tubes, narrowing into the bow.
        private static readonly Vector2[] CockpitOutline =
        {
            new Vector2(TransomZ, 1.2f), new Vector2(1.1f, 1.2f), new Vector2(1.4f, 0.98f), new Vector2(2.0f, 0.98f),
            new Vector2(2.3f, 0.72f), new Vector2(2.6f, 0.45f), new Vector2(2.82f, 0.08f),
        };
        private const float PlatformHalfWidth = 1.2f;

        [MenuItem("Tools/OpenworldCrime/Boat/Add Water Mask")]
        public static void Menu() => Debug.Log(Apply());

        public static string Apply()
        {
            GameObject root = PrefabUtility.LoadPrefabContents(BoatSetup.PrefabPath);
            if (root == null) return "[BoatWaterMask] No boat prefab at " + BoatSetup.PrefabPath;
            try
            {
                Add(root.transform);
                PrefabUtility.SaveAsPrefabAsset(root, BoatSetup.PrefabPath, out bool saved);
                return saved ? "[BoatWaterMask] Water Mask added to " + BoatSetup.PrefabPath : "[BoatWaterMask] FAILED to save " + BoatSetup.PrefabPath;
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }

        /// <summary>Adds (or replaces) the mask under the boat root.</summary>
        public static void Add(Transform boat)
        {
            Transform old = boat.Find(ChildName);
            if (old != null) Object.DestroyImmediate(old.gameObject);

            var go = new GameObject(ChildName) { layer = boat.gameObject.layer };
            go.transform.SetParent(boat, false);
            go.AddComponent<MeshFilter>().sharedMesh = SaveMesh();
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = SaveMaterial();
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.lightProbeUsage = LightProbeUsage.Off;
            renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            renderer.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
            renderer.allowOcclusionWhenDynamic = false;
        }

        private static Mesh BuildMesh()
        {
            var vertices = new List<Vector3>();
            var triangles = new List<int>();

            // Cockpit lid: a strip of quads along the outline.
            for (int i = 0; i + 1 < CockpitOutline.Length; i++)
            {
                Vector2 a = CockpitOutline[i], b = CockpitOutline[i + 1];
                Quad(vertices, triangles,
                    new Vector3(-a.y, CockpitHeight, a.x), new Vector3(a.y, CockpitHeight, a.x),
                    new Vector3(b.y, CockpitHeight, b.x), new Vector3(-b.y, CockpitHeight, b.x));
            }
            // Step down across the transom, then the platform lid.
            Quad(vertices, triangles,
                new Vector3(-PlatformHalfWidth, PlatformHeight, TransomZ), new Vector3(PlatformHalfWidth, PlatformHeight, TransomZ),
                new Vector3(PlatformHalfWidth, CockpitHeight, TransomZ), new Vector3(-PlatformHalfWidth, CockpitHeight, TransomZ));
            Quad(vertices, triangles,
                new Vector3(-PlatformHalfWidth, PlatformHeight, PlatformEndZ), new Vector3(PlatformHalfWidth, PlatformHeight, PlatformEndZ),
                new Vector3(PlatformHalfWidth, PlatformHeight, TransomZ), new Vector3(-PlatformHalfWidth, PlatformHeight, TransomZ));

            var mesh = new Mesh { name = "BoatWaterMask" };
            mesh.SetVertices(vertices);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateBounds();
            return mesh;
        }

        private static void Quad(List<Vector3> v, List<int> t, Vector3 a, Vector3 b, Vector3 c, Vector3 d)
        {
            int i = v.Count;
            v.Add(a); v.Add(b); v.Add(c); v.Add(d);
            t.Add(i); t.Add(i + 2); t.Add(i + 1);
            t.Add(i); t.Add(i + 3); t.Add(i + 2);
        }

        private static Mesh SaveMesh()
        {
            Mesh built = BuildMesh();
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(MeshPath);
            if (existing == null)
            {
                AssetDatabase.CreateAsset(built, MeshPath);
                return built;
            }
            existing.Clear();
            existing.SetVertices(built.vertices);
            existing.SetTriangles(built.triangles, 0);
            existing.RecalculateBounds();
            EditorUtility.SetDirty(existing);
            Object.DestroyImmediate(built);
            return existing;
        }

        private static Material SaveMaterial()
        {
            Shader shader = Shader.Find(ShaderName);
            var material = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
            if (material == null)
            {
                ProceduralArt.EnsureFolder(System.IO.Path.GetDirectoryName(MaterialPath).Replace('\\', '/'));
                material = new Material(shader) { name = "M_BoatWaterMask" };
                AssetDatabase.CreateAsset(material, MaterialPath);
            }
            else if (material.shader != shader) material.shader = shader;
            material.renderQueue = (int)RenderQueue.Transparent - 1;
            EditorUtility.SetDirty(material);
            return material;
        }
    }
}
