using System.Collections.Generic;
using OpenworldCrime.Vehicles;
using UnityEditor;
using UnityEngine;

namespace OpenworldCrime.EditorTools
{
    /// <summary>
    /// Re-bakes the seated police meshes of the PedDriverRoster with all their skinned parts. The officers are made of three
    /// skinned meshes (Body = head and hands, vest, uniform) and Pedestrian Drivers only bakes the first one, so officers in cars
    /// were a floating head and hands. Writes new "_SeatedFull" meshes and points the roster at them; the pose is matched to the
    /// existing bake. Run again after Build Pedestrian Drivers. Menu: Tools > OpenworldCrime > Police > Bake Seated Officers.
    /// </summary>
    public static class OfficerSeatedMeshBaker
    {
        private const string RosterPath = "Assets/_Project/Data/Vehicles/PedDriverRoster.asset";
        private const string OutFolder = "Assets/_Project/Characters/PedDrivers";
        private const string SeatedClipPath = "Assets/CustomAnimations/Vehicle/Exiting Car.fbx";
        private const float HeadLevelShare = 0.55f;

        [MenuItem("Tools/OpenworldCrime/Police/Bake Seated Officers")]
        public static void BakeMenu() => Debug.Log(Bake());

        public static string Bake()
        {
            var roster = AssetDatabase.LoadAssetAtPath<PedDriverRoster>(RosterPath);
            AnimationClip clip = null;
            foreach (Object o in AssetDatabase.LoadAllAssetsAtPath(SeatedClipPath))
                if (o is AnimationClip c && !c.name.StartsWith("__preview")) clip = c;
            if (roster == null || clip == null) return "[OfficerSeatedMeshBaker] Missing roster or seated clip.";
            string log = "[OfficerSeatedMeshBaker]";
            var so = new SerializedObject(roster);
            SerializedProperty list = so.FindProperty("entries");
            for (int i = 0; i < roster.Count; i++)
            {
                PedDriverRoster.Entry entry = roster.Get(i);
                if (!entry.police || entry.pedPrefab == null) continue;
                // The head-only bake gives the pose to match, also when the roster already shows the full one.
                var reference = AssetDatabase.LoadAssetAtPath<Mesh>($"{OutFolder}/{entry.pedName}_Seated.asset");
                if (reference == null) { log += $"\n  {entry.pedName}: no reference mesh"; continue; }
                Mesh mesh = BakeEntry(entry, reference, clip, out string entryLog);
                log += $"\n  {entry.pedName}: {entryLog}";
                if (mesh != null) list.GetArrayElementAtIndex(i).FindPropertyRelative("seatedMesh").objectReferenceValue = mesh;
            }
            so.ApplyModifiedPropertiesWithoutUndo();
            AssetDatabase.SaveAssetIfDirty(roster);
            return log;
        }

        private static Mesh BakeEntry(PedDriverRoster.Entry entry, Mesh reference, AnimationClip clip, out string log)
        {
            var inst = Object.Instantiate(entry.pedPrefab, Vector3.zero, Quaternion.identity);
            var baked = new Mesh();
            try
            {
                foreach (MonoBehaviour mb in inst.GetComponentsInChildren<MonoBehaviour>(true)) mb.enabled = false;
                var animator = inst.GetComponent<Animator>();
                animator.avatar = entry.humanoidAvatar;
                animator.runtimeAnimatorController = null;
                var bones = new Dictionary<string, Transform>();
                foreach (Transform t in inst.GetComponentsInChildren<Transform>(true)) if (!bones.ContainsKey(t.name)) bones[t.name] = t;
                var skins = inst.GetComponentsInChildren<SkinnedMeshRenderer>(true);
                Vector3[] wanted = reference.vertices;

                float bestLean = 0f, bestError = float.MaxValue;
                Vector3 offset = Vector3.zero;
                for (float lean = 23f; lean <= 50f; lean += 3f)
                {
                    Pose(inst, clip, bones, lean);
                    Vector3[] v = Bake(skins[0], inst.transform, baked);
                    if (v.Length != wanted.Length) { log = "the reference is not the bake of " + skins[0].name; return null; }
                    Vector3 shift = Vector3.zero;
                    for (int k = 0; k < v.Length; k++) shift += wanted[k] - v[k];
                    shift /= v.Length;
                    float error = 0f;
                    for (int k = 0; k < v.Length; k++) error += (v[k] + shift - wanted[k]).magnitude;
                    error /= v.Length;
                    if (error >= bestError) continue;
                    bestError = error;
                    bestLean = lean;
                    offset = shift;
                }
                if (bestError > 0.005f) { log = $"pose does not match the existing bake ({bestError * 1000f:F1} mm)"; return null; }

                Pose(inst, clip, bones, bestLean);
                var vertices = new List<Vector3>();
                var normals = new List<Vector3>();
                var uvs = new List<Vector2>();
                var triangles = new List<int>();
                foreach (SkinnedMeshRenderer skin in skins)
                {
                    if (skin.sharedMaterial != skins[0].sharedMaterial) { log = "parts use different materials"; return null; }
                    int start = vertices.Count;
                    foreach (Vector3 p in Bake(skin, inst.transform, baked)) vertices.Add(p + offset);
                    foreach (Vector3 n in baked.normals) normals.Add(skin.transform.TransformDirection(n).normalized);
                    uvs.AddRange(baked.uv);
                    foreach (int t in baked.triangles) triangles.Add(start + t);
                }
                string path = $"{OutFolder}/{entry.pedName}_SeatedFull.asset";
                var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
                bool create = mesh == null;
                if (create) mesh = new Mesh();
                mesh.Clear();
                mesh.name = entry.pedName + "_SeatedFull";
                mesh.SetVertices(vertices);
                mesh.SetNormals(normals);
                mesh.SetUVs(0, uvs);
                mesh.SetTriangles(triangles, 0);
                mesh.RecalculateTangents();
                mesh.RecalculateBounds();
                MeshUtility.SetMeshCompression(mesh, ModelImporterMeshCompression.Medium);
                if (create) AssetDatabase.CreateAsset(mesh, path);
                EditorUtility.SetDirty(mesh);
                AssetDatabase.SaveAssetIfDirty(mesh);
                log = $"{skins.Length} parts, {vertices.Count} verts, lean {bestLean}, matches old bake to {bestError * 1000f:F2} mm, bounds {mesh.bounds.min.y:F2}..{mesh.bounds.max.y:F2}";
                return mesh;
            }
            finally
            {
                Object.DestroyImmediate(baked);
                Object.DestroyImmediate(inst);
            }
        }

        private static Vector3[] Bake(SkinnedMeshRenderer skin, Transform root, Mesh into)
        {
            skin.BakeMesh(into, false);
            Vector3[] v = into.vertices;
            Matrix4x4 toWorld = skin.transform.localToWorldMatrix;
            for (int i = 0; i < v.Length; i++) v[i] = Quaternion.Inverse(root.rotation) * (toWorld.MultiplyPoint3x4(v[i]) - root.position);
            return v;
        }

        // The pose of Build Pedestrian Drivers (mixamo rig): first frame of the exit clip, torso leaned back over the spine.
        private static void Pose(GameObject inst, AnimationClip clip, Dictionary<string, Transform> bones, float degrees)
        {
            inst.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            clip.SampleAnimation(inst, 0f);
            inst.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            Vector3 right = inst.transform.right;
            foreach (string s in new[] { "mixamorig:Spine", "mixamorig:Spine1", "mixamorig:Spine2" }) Turn(bones, s, -degrees / 3f, right);
            Turn(bones, "mixamorig:Head", degrees * HeadLevelShare, right);
            Turn(bones, "mixamorig:LeftArm", degrees, right);
            Turn(bones, "mixamorig:RightArm", degrees, right);
        }

        private static void Turn(Dictionary<string, Transform> bones, string bone, float degrees, Vector3 axis)
        {
            if (bones.TryGetValue(bone, out Transform t)) t.rotation = Quaternion.AngleAxis(degrees, axis) * t.rotation;
        }
    }
}
