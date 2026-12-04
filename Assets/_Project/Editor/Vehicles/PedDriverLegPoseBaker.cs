using System.Collections.Generic;
using OpenworldCrime.Vehicles;
using UnityEditor;
using UnityEngine;

namespace OpenworldCrime.EditorTools
{
    /// <summary>
    /// Bakes, for every driver of the PedDriverRoster, the seated mesh again with the legs stretched forward and the feet raised
    /// (PedDriverRoster.Entry.legPoseMeshes). The roster's seated mesh keeps the feet about 0.6 m below the hips, deeper than
    /// the floor of most cabins, so drivers' feet came out under the cars; each car picks the leg pose that fits its floor
    /// (SeatFit.legPose, see FinalCarBuilder.FitNewModelDrivers). The pose is matched to the existing bake first (same clip, same
    /// torso lean, same offset), only the legs move. Pedestrians with the same body share the meshes. Run again after Build
    /// Pedestrian Drivers / Bake Seated Officers. Menu: Tools > OpenworldCrime > Vehicles > Bake Seated Leg Poses.
    /// </summary>
    public static class PedDriverLegPoseBaker
    {
        private const string RosterPath = "Assets/_Project/Data/Vehicles/PedDriverRoster.asset";
        private const string OutFolder = "Assets/_Project/Characters/PedDrivers";
        private const string SeatedClipPath = "Assets/CustomAnimations/Vehicle/Exiting Car.fbx";
        private const float HeadLevelShare = 0.55f;    // as PedDriverBuilder.Lean
        private const float Reach = 0.9f;              // hip-to-ankle distance as a share of the leg's length

        /// <summary>Ankle below the hip joint (metres) of leg pose 1, 2, 3 (the baked seated mesh is about 0.5).</summary>
        public static readonly float[] AnkleDrops = { 0.12f, 0.24f, 0.36f };

        [MenuItem("Tools/OpenworldCrime/Vehicles/Bake Seated Leg Poses")]
        public static void BakeMenu() => Debug.Log(Bake());

        /// <summary>True when every roster driver has all leg poses.</summary>
        public static bool IsBaked(PedDriverRoster roster)
        {
            if (roster == null) return false;
            for (int i = 0; i < roster.Count; i++)
            {
                PedDriverRoster.Entry e = roster.Get(i);
                if (e == null || e.seatedMesh == null) continue;
                if (e.legPoseMeshes == null || e.legPoseMeshes.Length != AnkleDrops.Length) return false;
                foreach (Mesh m in e.legPoseMeshes) if (m == null || m.vertexCount != e.seatedMesh.vertexCount) return false;
            }
            return true;
        }

        public static string Bake()
        {
            var roster = AssetDatabase.LoadAssetAtPath<PedDriverRoster>(RosterPath);
            AnimationClip clip = null;
            foreach (Object o in AssetDatabase.LoadAllAssetsAtPath(SeatedClipPath))
                if (o is AnimationClip c && !c.name.StartsWith("__preview")) clip = c;
            if (roster == null || clip == null) return "[PedDriverLegPoseBaker] Missing roster or seated clip.";

            var log = new System.Text.StringBuilder("[PedDriverLegPoseBaker]");
            var so = new SerializedObject(roster);
            SerializedProperty list = so.FindProperty("entries");
            var done = new List<(Mesh reference, Mesh[] poses)>();
            for (int i = 0; i < roster.Count; i++)
            {
                PedDriverRoster.Entry entry = roster.Get(i);
                if (entry == null || entry.seatedMesh == null || entry.pedPrefab == null) continue;
                Mesh[] poses = null;
                foreach (var (reference, made) in done)
                    if (SameShape(reference, entry.seatedMesh)) { poses = made; log.Append($"\n  {entry.pedName}: same body as {reference.name}, shared"); break; }
                if (poses == null)
                {
                    poses = BakeEntry(entry, clip, out string entryLog);
                    log.Append($"\n  {entry.pedName}: {entryLog}");
                    if (poses == null) continue;
                    done.Add((entry.seatedMesh, poses));
                }
                SerializedProperty meshes = list.GetArrayElementAtIndex(i).FindPropertyRelative("legPoseMeshes");
                meshes.arraySize = poses.Length;
                for (int k = 0; k < poses.Length; k++) meshes.GetArrayElementAtIndex(k).objectReferenceValue = poses[k];
            }
            so.ApplyModifiedPropertiesWithoutUndo();
            AssetDatabase.SaveAssetIfDirty(roster);
            return log.ToString();
        }

        private static bool SameShape(Mesh a, Mesh b)
        {
            if (a == b) return true;
            if (a.vertexCount != b.vertexCount || a.subMeshCount != b.subMeshCount) return false;
            Vector3[] va = a.vertices, vb = b.vertices;
            for (int i = 0; i < va.Length; i++) if ((va[i] - vb[i]).sqrMagnitude > 1e-8f) return false;
            Vector2[] ua = a.uv, ub = b.uv;
            if (ua.Length != ub.Length) return false;
            for (int i = 0; i < ua.Length; i++) if ((ua[i] - ub[i]).sqrMagnitude > 1e-10f) return false;
            return true;
        }

        private static Mesh[] BakeEntry(PedDriverRoster.Entry entry, AnimationClip clip, out string log)
        {
            Mesh reference = entry.seatedMesh;
            var inst = Object.Instantiate(entry.pedPrefab, Vector3.zero, Quaternion.identity);
            var scratch = new Mesh();
            try
            {
                foreach (MonoBehaviour mb in inst.GetComponentsInChildren<MonoBehaviour>(true)) mb.enabled = false;
                var animator = inst.GetComponent<Animator>();
                if (animator == null || entry.humanoidAvatar == null) { log = "no Animator / avatar"; return null; }
                animator.avatar = entry.humanoidAvatar;
                animator.runtimeAnimatorController = null;
                var bones = new Dictionary<string, Transform>();
                foreach (Transform t in inst.GetComponentsInChildren<Transform>(true)) if (!bones.ContainsKey(t.name)) bones[t.name] = t;

                // The skinned parts in the reference bake: the first one (Build Pedestrian Drivers) or all (Bake Seated Officers).
                SkinnedMeshRenderer[] all = inst.GetComponentsInChildren<SkinnedMeshRenderer>(true);
                if (all.Length == 0) { log = "no skinned mesh"; return null; }
                int total = 0;
                foreach (SkinnedMeshRenderer s in all) total += s.sharedMesh != null ? s.sharedMesh.vertexCount : 0;
                SkinnedMeshRenderer[] skins = all[0].sharedMesh.vertexCount == reference.vertexCount ? new[] { all[0] }
                    : total == reference.vertexCount ? all : null;
                if (skins == null) { log = $"reference has {reference.vertexCount} vertices, the skins {all[0].sharedMesh.vertexCount} / {total}"; return null; }

                // The torso lean and offset of the reference bake.
                Vector3[] wanted = reference.vertices;
                float bestLean = 0f, bestError = float.MaxValue;
                Vector3 offset = Vector3.zero;
                for (float lean = 20f; lean <= 52f; lean += 1f)
                {
                    Pose(inst, clip, bones, lean);
                    Vector3[] v = BakeAll(skins, inst.transform, scratch, null);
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
                if (bestError > 0.006f) { log = $"pose does not match the existing bake ({bestError * 1000f:F1} mm)"; return null; }

                string side = bones.ContainsKey("Bip01 L Thigh") ? "biped" : "mixamo";
                var poses = new Mesh[AnkleDrops.Length];
                var lows = new List<string>();
                for (int k = 0; k < AnkleDrops.Length; k++)
                {
                    Pose(inst, clip, bones, bestLean);
                    foreach (bool left in new[] { true, false })
                    {
                        Transform thigh = Bone(bones, left ? "Bip01 L Thigh" : "Bip01 R Thigh", left ? "mixamorig:LeftUpLeg" : "mixamorig:RightUpLeg");
                        Transform calf = Bone(bones, left ? "Bip01 L Calf" : "Bip01 R Calf", left ? "mixamorig:LeftLeg" : "mixamorig:RightLeg");
                        Transform foot = Bone(bones, left ? "Bip01 L Foot" : "Bip01 R Foot", left ? "mixamorig:LeftFoot" : "mixamorig:RightFoot");
                        if (thigh == null || calf == null || foot == null) { log = "leg bones missing"; return null; }
                        Quaternion footRotation = foot.rotation;
                        float length = Vector3.Distance(thigh.position, calf.position) + Vector3.Distance(calf.position, foot.position);
                        float drop = AnkleDrops[k];
                        float forward = Mathf.Sqrt(Mathf.Max(0.01f, Reach * Reach * length * length - drop * drop));
                        Vector3 target = new Vector3(foot.position.x, thigh.position.y - drop, thigh.position.z + forward);
                        TwoBoneIK(thigh, calf, foot, target, Vector3.up * 0.8f + Vector3.forward * 0.5f);
                        // Sole kept level, then toes up a little as the leg stretches out (heel on the floor, foot on the pedal).
                        foot.rotation = Quaternion.AngleAxis(-12f * (AnkleDrops.Length - k) / AnkleDrops.Length, Vector3.right) * footRotation;
                    }
                    var normals = new List<Vector3>();
                    Vector3[] vertices = BakeAll(skins, inst.transform, scratch, normals);
                    float lowest = float.PositiveInfinity;
                    for (int v = 0; v < vertices.Length; v++) { vertices[v] += offset; lowest = Mathf.Min(lowest, vertices[v].y); }
                    lows.Add(lowest.ToString("F2"));

                    string path = $"{OutFolder}/{entry.pedName}_SeatedLegs{k + 1}.asset";
                    var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
                    bool create = mesh == null;
                    if (create) mesh = new Mesh();
                    mesh.Clear();
                    mesh.name = $"{entry.pedName}_SeatedLegs{k + 1}";
                    mesh.indexFormat = reference.indexFormat;
                    mesh.SetVertices(vertices);
                    mesh.SetNormals(normals);
                    mesh.SetUVs(0, reference.uv);
                    mesh.subMeshCount = reference.subMeshCount;
                    for (int s = 0; s < reference.subMeshCount; s++) mesh.SetTriangles(reference.GetTriangles(s), s);
                    mesh.RecalculateTangents();
                    mesh.RecalculateBounds();
                    MeshUtility.SetMeshCompression(mesh, ModelImporterMeshCompression.Medium);
                    if (create) AssetDatabase.CreateAsset(mesh, path);
                    // No CPU copy in builds: only the GPU draws it (the editor still reads it for the fits).
                    var meshSo = new SerializedObject(mesh);
                    meshSo.FindProperty("m_IsReadable").boolValue = false;
                    meshSo.ApplyModifiedPropertiesWithoutUndo();
                    EditorUtility.SetDirty(mesh);
                    AssetDatabase.SaveAssetIfDirty(mesh);
                    poses[k] = mesh;
                }
                log = $"{side} rig, {skins.Length} part(s), lean {bestLean} matches the bake to {bestError * 1000f:F2} mm, feet lowest y {string.Join(" / ", lows)} (seat space; the bake {reference.bounds.min.y:F2})";
                return poses;
            }
            finally
            {
                Object.DestroyImmediate(scratch);
                Object.DestroyImmediate(inst);
            }
        }

        private static Transform Bone(Dictionary<string, Transform> bones, string biped, string mixamo) =>
            bones.TryGetValue(biped, out Transform t) ? t : bones.TryGetValue(mixamo, out t) ? t : null;

        // All parts in root space (root at the origin, unrotated), vertices concatenated in renderer order, as the reference bakes do.
        private static Vector3[] BakeAll(SkinnedMeshRenderer[] skins, Transform root, Mesh scratch, List<Vector3> normals)
        {
            var all = new List<Vector3>();
            Quaternion inverse = Quaternion.Inverse(root.rotation);
            foreach (SkinnedMeshRenderer skin in skins)
            {
                skin.BakeMesh(scratch, false);
                Matrix4x4 toWorld = skin.transform.localToWorldMatrix;
                foreach (Vector3 v in scratch.vertices) all.Add(inverse * (toWorld.MultiplyPoint3x4(v) - root.position));
                if (normals != null) foreach (Vector3 n in scratch.normals) normals.Add((inverse * toWorld.MultiplyVector(n)).normalized);
            }
            return all.ToArray();
        }

        // The pose of Build Pedestrian Drivers: first frame of the exit clip through the humanoid avatar, torso leaned back.
        private static void Pose(GameObject inst, AnimationClip clip, Dictionary<string, Transform> bones, float degrees)
        {
            inst.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            clip.SampleAnimation(inst, 0f);
            inst.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            bool biped = bones.ContainsKey("Bip01 Spine");
            string[] spine = biped ? new[] { "Bip01 Spine", "Bip01 Spine1", "Bip01 Spine2" } : new[] { "mixamorig:Spine", "mixamorig:Spine1", "mixamorig:Spine2" };
            int links = 0;
            foreach (string s in spine) if (bones.ContainsKey(s)) links++;
            if (links == 0) return;
            Vector3 right = inst.transform.right;
            foreach (string s in spine) Turn(bones, s, -degrees / links, right);
            Turn(bones, biped ? "Bip01 Head" : "mixamorig:Head", degrees * HeadLevelShare, right);
            Turn(bones, biped ? "Bip01 L UpperArm" : "mixamorig:LeftArm", degrees, right);
            Turn(bones, biped ? "Bip01 R UpperArm" : "mixamorig:RightArm", degrees, right);
        }

        private static void Turn(Dictionary<string, Transform> bones, string bone, float degrees, Vector3 axis)
        {
            if (bones.TryGetValue(bone, out Transform t)) t.rotation = Quaternion.AngleAxis(degrees, axis) * t.rotation;
        }

        private static void TwoBoneIK(Transform a, Transform b, Transform c, Vector3 target, Vector3 pole)
        {
            float l1 = Vector3.Distance(a.position, b.position), l2 = Vector3.Distance(b.position, c.position);
            Vector3 toTarget = target - a.position;
            float d = Mathf.Clamp(toTarget.magnitude, 0.01f, (l1 + l2) * 0.999f);
            Vector3 dir = toTarget.normalized;
            float cosA = Mathf.Clamp((l1 * l1 + d * d - l2 * l2) / (2f * l1 * d), -1f, 1f);
            float angA = Mathf.Acos(cosA);
            Vector3 bend = Vector3.ProjectOnPlane(pole, dir);
            if (bend.sqrMagnitude < 1e-6f) bend = Vector3.ProjectOnPlane(Vector3.forward, dir);
            bend.Normalize();
            Vector3 joint = a.position + dir * (Mathf.Cos(angA) * l1) + bend * (Mathf.Sin(angA) * l1);
            a.rotation = Quaternion.FromToRotation(b.position - a.position, joint - a.position) * a.rotation;
            b.rotation = Quaternion.FromToRotation(c.position - b.position, a.position + dir * d - b.position) * b.rotation;
        }
    }
}
