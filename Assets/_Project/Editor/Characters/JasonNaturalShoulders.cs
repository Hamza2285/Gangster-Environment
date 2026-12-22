using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace OpenworldCrime.EditorTools
{
    /// <summary>
    /// Gives Jason's final model natural shoulders. T-Pose_Facial_Rig.fbx holds the same body as Assets/finalC.fbx (same
    /// vertices, same UVs), but with the arms pulled up into a T, which flattened the shoulders and stretched the back; with the
    /// arms down again they stood up square. finalC was modelled with the arms half lowered. This builds copies of every mesh
    /// that reaches the shoulders or arms in that natural pose, on that model's arm joints and arm skin weights:
    /// parts both files have are taken over vertex by vertex, the other garments follow the body under them.
    /// Head, trunk, legs and the rest of the skeleton stay those of the final model. Neither FBX is changed.
    /// Used by <see cref="JasonModelSetup"/> (avatar, outfit prefabs).
    /// </summary>
    public sealed class JasonNaturalShoulders
    {
        private const string NaturalModelPath = "Assets/finalC.fbx";
        private const string MeshFolder = JasonModelSetup.Folder + "/Meshes";
        private const string Prefix = "mixamorig:";
        private const string Chest = Prefix + "Spine2", Hips = Prefix + "Hips";
        private const string BodyPart = "TopBody", StillPart = "Hair_0";

        // How far a point moved between the two poses before it takes the natural shape (metres), and the height under which
        // nothing does (the legs stand differently in the two files).
        private const float MoveStart = 0.008f, MoveFull = 0.035f, HeightStart = 1.2f, HeightFull = 1.32f;
        private const float Touched = 0.15f; // less than this everywhere and no arm bones: the part is left as delivered (head)
        private const int Neighbours = 12;
        // Cloth hung loose over the raised shoulders of the T-pose and stood up like padding over the lowered ones: around the
        // shoulder joints the part of its gap to the skin above CloseGap is cut down to LooseKept of it.
        private const float CloseGap = 0.008f, LooseKept = 0.3f, ShoulderNear = 0.13f, ShoulderFar = 0.24f;
        // The delivered rig hangs the chin and jaw partly on the neck and chest, so the chin stretched whenever the head turned
        // against the chest (running). Above the jaw line (from the throat, where the head mesh ends under the chin, back and
        // up to under the ear) the face and the underside of the jaw follow the head alone; the line is given from the head
        // joint, and the change fades in over FaceFade above it so the seam with the body keeps the body's weights.
        private const string HeadBone = Prefix + "Head";
        private const float ThroatBelowHead = 0.062f, ThroatAhead = 0.055f, JawRise = 0.507f, JawRun = 0.862f, FaceFade = 0.02f;
        // It also hangs the whole neck on the chest, with next to nothing on the neck joint: when the head went forward the
        // skin under the jaw took all of the stretch. The neck column (within NeckWide of the line through the neck and head
        // joints, from NeckBelow under the neck joint upwards) follows the neck joint instead, on every part alike so that
        // collars and the seam between head and body stay together.
        private const string NeckBone = Prefix + "Neck";
        private const float NeckBelow = 0.035f, NeckFull = 0.005f, NeckWide = 0.10f, NeckWidest = 0.15f;

        private sealed class Part
        {
            public string name;
            public Mesh mesh;
            public Transform[] bones;
            public Vector3[] points, normals; // in the pose of the file, model space
            public Vector4[] tangents;
            public BoneWeight[] weights;
            public int[] triangles;
        }

        private readonly Dictionary<string, Transform> finalBones = new Dictionary<string, Transform>();
        private readonly Dictionary<string, Transform> naturalBones = new Dictionary<string, Transform>();
        private readonly Dictionary<string, Matrix4x4> rest = new Dictionary<string, Matrix4x4>(); // new bind pose, model space
        private readonly List<string> armBones = new List<string>(); // parents first
        private readonly Dictionary<string, SkinnedMeshRenderer> naturalParts = new Dictionary<string, SkinnedMeshRenderer>();
        private readonly Vector3 offset; // natural model -> final model
        private readonly Part body, naturalBody;
        private readonly Quaternion[] bodyTurn;

        public JasonNaturalShoulders()
        {
            var final = AssetDatabase.LoadAssetAtPath<GameObject>(JasonModelSetup.ModelPath);
            var natural = AssetDatabase.LoadAssetAtPath<GameObject>(NaturalModelPath);
            foreach (Transform t in final.GetComponentsInChildren<Transform>(true)) if (t.name.StartsWith(Prefix)) finalBones[t.name] = t;
            foreach (Transform t in natural.GetComponentsInChildren<Transform>(true)) if (t.name.StartsWith(Prefix)) naturalBones[t.name] = t;
            var finalParts = new Dictionary<string, SkinnedMeshRenderer>();
            foreach (SkinnedMeshRenderer r in final.GetComponentsInChildren<SkinnedMeshRenderer>(true)) finalParts[r.name] = r;
            foreach (SkinnedMeshRenderer r in natural.GetComponentsInChildren<SkinnedMeshRenderer>(true)) naturalParts[r.name] = r;

            // The two files stand a few millimetres apart; the hair did not change shape.
            Vector3[] still = Read(finalParts[StillPart], Vector3.zero).points, stillNatural = Read(naturalParts[StillPart], Vector3.zero).points;
            for (int i = 0; i < still.Length; i++) offset += (still[i] - stillNatural[i]) / still.Length;

            foreach (KeyValuePair<string, Transform> pair in finalBones) rest[pair.Key] = pair.Value.localToWorldMatrix;
            foreach (string side in new[] { "Left", "Right" }) CollectArm(finalBones[Prefix + side + "Shoulder"]);
            foreach (string bone in armBones)
            {
                if (naturalBones.TryGetValue(bone, out Transform t)) { rest[bone] = Matrix4x4.TRS(t.position + offset, t.rotation, Vector3.one); continue; }
                // A finger end only the final model has: carried along with its parent.
                Transform own = finalBones[bone];
                rest[bone] = rest[own.parent.name] * Matrix4x4.TRS(own.localPosition, own.localRotation, Vector3.one);
            }

            body = Read(finalParts[BodyPart], Vector3.zero);
            naturalBody = Read(naturalParts[BodyPart], offset);
            bodyTurn = LocalTurns(body, naturalBody);
        }

        private void CollectArm(Transform bone)
        {
            if (!finalBones.ContainsKey(bone.name)) return;
            armBones.Add(bone.name);
            foreach (Transform child in bone) CollectArm(child);
        }

        // ------------------------------------------------------------------ skeleton

        /// <summary>Arm bone positions and T-pose rotations for the avatar. <paramref name="skeleton"/> is the final model's.</summary>
        public void AvatarArms(SkeletonBone[] skeleton, Dictionary<string, Vector3> positions, Dictionary<string, Quaternion> rotations)
        {
            var naturalAvatar = ((ModelImporter)AssetImporter.GetAtPath(NaturalModelPath)).humanDescription.skeleton;
            Dictionary<string, Quaternion> own = AvatarRotations(skeleton, finalBones), theirs = AvatarRotations(naturalAvatar, naturalBones);
            var world = new Dictionary<string, Quaternion>(own);
            foreach (string bone in armBones)
            {
                string parent = finalBones[bone].parent.name;
                Matrix4x4 local = rest[parent].inverse * rest[bone];
                positions[bone] = local.GetColumn(3);
                world[bone] = theirs.TryGetValue(bone, out Quaternion turn) ? turn : world[parent] * local.rotation;
                rotations[bone] = Quaternion.Inverse(world[parent]) * world[bone];
            }
        }

        private static Dictionary<string, Quaternion> AvatarRotations(SkeletonBone[] skeleton, Dictionary<string, Transform> bones)
        {
            var local = new Dictionary<string, Quaternion>();
            foreach (SkeletonBone b in skeleton) if (bones.ContainsKey(b.name)) local[b.name] = b.rotation;
            var world = new Dictionary<string, Quaternion>();
            foreach (string name in local.Keys)
            {
                Quaternion turn = Quaternion.identity;
                for (Transform t = bones[name]; t != null && local.TryGetValue(t.name, out Quaternion q); t = t.parent) turn = q * turn;
                world[name] = turn;
            }
            return world;
        }

        /// <summary>Puts the arm bones of a copy of the model where the corrected meshes were bound.</summary>
        public void PoseArms(GameObject model)
        {
            var bones = new Dictionary<string, Transform>();
            foreach (Transform t in model.GetComponentsInChildren<Transform>(true)) bones[t.name] = t;
            foreach (string bone in armBones)
            {
                Matrix4x4 local = rest[finalBones[bone].parent.name].inverse * rest[bone];
                bones[bone].localPosition = local.GetColumn(3);
                bones[bone].localRotation = local.rotation;
                bones[bone].localScale = Vector3.one;
            }
        }

        // ------------------------------------------------------------------ meshes

        /// <summary>Puts the corrected mesh on a part that reaches the shoulders or arms. Returns false for the others.</summary>
        public bool Apply(SkinnedMeshRenderer renderer, StringBuilder log)
        {
            Part part = Read(renderer, Vector3.zero);
            int count = part.points.Length;
            Part twin = Twin(part);
            var points = new Vector3[count];
            var normals = new Vector3[count];
            var tangents = new Vector4[count];
            var weights = new Dictionary<string, float>[count];
            bool touched = false;
            float furthest = 0f;
            float onHead = 0f;
            for (int i = 0; i < count; i++) if (Weights(part, i, 1f, null).TryGetValue(HeadBone, out float h)) onHead += h;
            bool face = onHead > count * 0.5f; // head, mask, cap, glasses: not collars
            Vector3 headJoint = rest[HeadBone].GetColumn(3);
            Vector3 neckJoint = rest[NeckBone].GetColumn(3);
            for (int i = 0; i < count; i++)
            {
                Vector3 point, normal, tangent;
                Dictionary<string, float> naturalWeights;
                if (twin != null)
                {
                    point = twin.points[i];
                    normal = twin.normals[i];
                    tangent = twin.tangents[i];
                    naturalWeights = Weights(twin, i, 1f, null);
                }
                else Follow(part, i, out point, out normal, out tangent, out naturalWeights);

                float moved = Vector3.Distance(point, part.points[i]);
                furthest = Mathf.Max(furthest, moved);
                float amount = Smooth(MoveStart, MoveFull, moved) * Smooth(HeightStart, HeightFull, part.points[i].y);
                touched |= amount > Touched;
                points[i] = Vector3.Lerp(part.points[i], point, amount);
                normals[i] = Vector3.Slerp(part.normals[i], normal, amount).normalized;
                Vector3 side = Vector3.Slerp(part.tangents[i], tangent, amount).normalized;
                tangents[i] = new Vector4(side.x, side.y, side.z, part.tangents[i].w);
                weights[i] = Weights(part, i, 1f - amount, null);
                foreach (KeyValuePair<string, float> w in naturalWeights) Add(weights[i], w.Key, w.Value * amount);
                {
                    Vector3 at = points[i];
                    float along = (at.y - neckJoint.y) / (headJoint.y - neckJoint.y);
                    Vector3 axis = Vector3.LerpUnclamped(neckJoint, headJoint, along);
                    float column = 1f - Smooth(NeckWide, NeckWidest, new Vector2(at.x - axis.x, at.z - axis.z).magnitude);
                    float onNeck = column * Smooth(-NeckBelow, NeckFull, at.y - neckJoint.y);
                    weights[i].TryGetValue(NeckBone, out float neckAlready);
                    weights[i].TryGetValue(HeadBone, out float headAlready);
                    float chest = 1f - neckAlready - headAlready; // what the chest and shoulders hold of this point
                    if (onNeck > 0f && chest > 0.001f)
                    {
                        touched |= onNeck * chest > Touched;
                        var kept = new Dictionary<string, float>();
                        foreach (KeyValuePair<string, float> w in weights[i])
                            kept[w.Key] = w.Key == NeckBone || w.Key == HeadBone ? w.Value : w.Value * (1f - onNeck);
                        Add(kept, NeckBone, chest * onNeck);
                        weights[i] = kept;
                    }
                }
                if (face)
                {
                    float above = (points[i].y - (headJoint.y - ThroatBelowHead)) * JawRise + (points[i].z - (headJoint.z + ThroatAhead)) * JawRun;
                    float held = Smooth(0f, FaceFade, above);
                    weights[i].TryGetValue(HeadBone, out float already);
                    if (held > 0f && already < 0.999f)
                    {
                        touched |= held * (1f - already) > 0.02f;
                        var kept = new Dictionary<string, float>();
                        foreach (KeyValuePair<string, float> w in weights[i]) kept[w.Key] = w.Value * (1f - held);
                        Add(kept, HeadBone, held);
                        weights[i] = kept;
                    }
                }
                foreach (KeyValuePair<string, float> w in weights[i]) touched |= w.Value > Touched && armBones.Contains(w.Key);
            }
            if (!touched) return false;

            var bones = new List<string>();
            var skin = new BoneWeight[count];
            for (int i = 0; i < count; i++) skin[i] = Pack(weights[i], bones);
            var binds = new Matrix4x4[bones.Count];
            var transforms = new Transform[bones.Count];
            var inModel = new Dictionary<string, Transform>();
            foreach (Transform t in renderer.transform.root.GetComponentsInChildren<Transform>(true)) inModel[t.name] = t;
            for (int b = 0; b < bones.Count; b++) { binds[b] = rest[bones[b]].inverse; transforms[b] = inModel[bones[b]]; }

            Mesh mesh = Save(part, points, normals, tangents, skin, binds);
            renderer.sharedMesh = mesh;
            renderer.bones = transforms;
            renderer.rootBone = inModel[Hips];
            // Room for any pose: an arm's length around the body, as the character is never far off screen.
            renderer.localBounds = new Bounds(new Vector3(0f, 0.15f, 0f), new Vector3(1.9f, 2.2f, 1.9f));
            log.AppendLine($"    {part.name}: {(twin != null ? "natural shape" : "follows the body")}, moved up to {furthest:F2} m");
            return true;
        }

        private Part Twin(Part part)
        {
            if (!naturalParts.TryGetValue(part.name, out SkinnedMeshRenderer r) || r.sharedMesh.vertexCount != part.points.Length) return null;
            int[] a = r.sharedMesh.triangles;
            if (a.Length != part.triangles.Length) return null;
            for (int i = 0; i < a.Length; i++) if (a[i] != part.triangles[i]) return null;
            return Read(r, offset);
        }

        // A garment point keeps its place against the body points nearest to it, which carry it from one pose to the other.
        private void Follow(Part part, int i, out Vector3 point, out Vector3 normal, out Vector3 tangent, out Dictionary<string, float> weights)
        {
            Vector3 p = part.points[i], n = part.normals[i];
            var near = new List<KeyValuePair<float, int>>();
            for (int b = 0; b < body.points.Length; b++)
            {
                float d = Vector3.Distance(p, body.points[b]);
                if (Vector3.Dot(n, body.normals[b]) < -0.2f) d = d * 2f + 0.03f; // the other side of the arm or chest
                if (near.Count == Neighbours && d >= near[Neighbours - 1].Key) continue;
                int at = near.Count;
                while (at > 0 && near[at - 1].Key > d) at--;
                near.Insert(at, new KeyValuePair<float, int>(d, b));
                if (near.Count > Neighbours) near.RemoveAt(Neighbours);
            }
            float nearest = near[0].Key, reach = Mathf.Max(0.02f, nearest * 0.6f), total = 0f;
            point = normal = tangent = Vector3.zero;
            weights = new Dictionary<string, float>();
            var share = new float[near.Count];
            for (int k = 0; k < near.Count; k++)
            {
                float away = (near[k].Key - nearest) / reach;
                share[k] = Mathf.Exp(-away * away * 0.5f);
                total += share[k];
            }
            for (int k = 0; k < near.Count; k++)
            {
                int b = near[k].Value;
                float w = share[k] / total;
                point += w * (naturalBody.points[b] + bodyTurn[b] * (p - body.points[b]));
                normal += w * (bodyTurn[b] * n);
                tangent += w * (bodyTurn[b] * (Vector3)part.tangents[i]);
                Weights(naturalBody, b, w, weights);
            }
            normal.Normalize();
            tangent.Normalize();

            Vector3 skin = Vector3.zero, outwards = Vector3.zero;
            for (int k = 0; k < near.Count; k++)
            {
                skin += naturalBody.points[near[k].Value] * (share[k] / total);
                outwards += naturalBody.normals[near[k].Value] * (share[k] / total);
            }
            outwards.Normalize();
            float gap = Vector3.Dot(point - skin, outwards);
            if (gap <= CloseGap) return;
            string side = skin.x < 0f ? "Left" : "Right";
            float joint = Vector3.Distance(skin, rest[Prefix + side + "Arm"].GetColumn(3));
            float shoulder = 1f - Smooth(ShoulderNear, ShoulderFar, joint);
            point -= outwards * ((gap - CloseGap) * (1f - LooseKept) * shoulder);
        }

        // How the skin around every body point turned between the two poses (best fit over the points around it).
        private static Quaternion[] LocalTurns(Part from, Part to)
        {
            int count = from.points.Length;
            var same = new Dictionary<Vector3Int, int>(); // points split at texture seams count as one
            var id = new int[count];
            for (int i = 0; i < count; i++)
            {
                Vector3Int key = Vector3Int.RoundToInt(from.points[i] * 20000f);
                if (!same.TryGetValue(key, out id[i])) same[key] = id[i] = i;
            }
            var ring = new HashSet<int>[count];
            for (int i = 0; i < count; i++) ring[i] = new HashSet<int>();
            for (int t = 0; t < from.triangles.Length; t += 3)
                for (int a = 0; a < 3; a++)
                    for (int b = 0; b < 3; b++)
                        if (a != b) ring[id[from.triangles[t + a]]].Add(id[from.triangles[t + b]]);

            var turns = new Quaternion[count];
            for (int i = 0; i < count; i++)
            {
                var around = new HashSet<int>(ring[id[i]]);
                foreach (int r in ring[id[i]]) around.UnionWith(ring[r]);
                Vector3 c0 = Vector3.zero, c1 = Vector3.zero, c2 = Vector3.zero; // columns of sum(to * from^T)
                float size = 0f;
                foreach (int j in around)
                {
                    Vector3 f = from.points[j] - from.points[i], g = to.points[j] - to.points[i];
                    c0 += g * f.x; c1 += g * f.y; c2 += g * f.z;
                    size += f.sqrMagnitude;
                }
                Vector3 fn = from.normals[i], gn = to.normals[i];
                float w = Mathf.Max(size * 0.5f, 1e-6f);
                c0 += gn * (fn.x * w); c1 += gn * (fn.y * w); c2 += gn * (fn.z * w);
                Quaternion q = Quaternion.FromToRotation(fn, gn);
                for (int step = 0; step < 60; step++)
                {
                    Vector3 x = q * Vector3.right, y = q * Vector3.up, z = q * Vector3.forward;
                    Vector3 omega = (Vector3.Cross(x, c0) + Vector3.Cross(y, c1) + Vector3.Cross(z, c2))
                                    / (Mathf.Abs(Vector3.Dot(x, c0) + Vector3.Dot(y, c1) + Vector3.Dot(z, c2)) + 1e-9f);
                    float angle = omega.magnitude;
                    if (angle < 1e-5f) break;
                    q = Quaternion.AngleAxis(angle * Mathf.Rad2Deg, omega / angle) * q;
                }
                turns[i] = q;
            }
            return turns;
        }

        // ------------------------------------------------------------------ helpers

        // The part as it stands in its file: every point where its bones put it.
        private static Part Read(SkinnedMeshRenderer r, Vector3 move)
        {
            Mesh mesh = r.sharedMesh;
            var part = new Part { name = r.name, mesh = mesh, bones = r.bones, weights = mesh.boneWeights, triangles = mesh.triangles };
            Matrix4x4[] binds = mesh.bindposes;
            var pose = new Matrix4x4[binds.Length];
            for (int b = 0; b < binds.Length; b++) pose[b] = part.bones[b].localToWorldMatrix * binds[b];
            Vector3[] v = mesh.vertices, n = mesh.normals;
            Vector4[] t = mesh.tangents;
            part.points = new Vector3[v.Length];
            part.normals = new Vector3[v.Length];
            part.tangents = new Vector4[v.Length];
            for (int i = 0; i < v.Length; i++)
            {
                BoneWeight w = part.weights[i];
                var m = new Matrix4x4();
                for (int e = 0; e < 16; e++)
                    m[e] = pose[w.boneIndex0][e] * w.weight0 + pose[w.boneIndex1][e] * w.weight1 + pose[w.boneIndex2][e] * w.weight2 + pose[w.boneIndex3][e] * w.weight3;
                part.points[i] = m.MultiplyPoint3x4(v[i]) + move;
                part.normals[i] = m.MultiplyVector(n[i]).normalized;
                Vector3 side = t.Length > 0 ? m.MultiplyVector(t[i]).normalized : Vector3.right;
                part.tangents[i] = new Vector4(side.x, side.y, side.z, t.Length > 0 ? t[i].w : 1f);
            }
            return part;
        }

        private Dictionary<string, float> Weights(Part part, int i, float scale, Dictionary<string, float> into)
        {
            if (into == null) into = new Dictionary<string, float>();
            BoneWeight w = part.weights[i];
            Add(into, BoneName(part, w.boneIndex0), w.weight0 * scale);
            Add(into, BoneName(part, w.boneIndex1), w.weight1 * scale);
            Add(into, BoneName(part, w.boneIndex2), w.weight2 * scale);
            Add(into, BoneName(part, w.boneIndex3), w.weight3 * scale);
            return into;
        }

        // A bone the final model does not have (extra finger joints) counts as its parent.
        private string BoneName(Part part, int index)
        {
            Transform t = part.bones[index];
            while (!rest.ContainsKey(t.name) && t.parent != null) t = t.parent;
            return t.name;
        }

        private static void Add(Dictionary<string, float> weights, string bone, float value)
        {
            if (value <= 0f) return;
            weights.TryGetValue(bone, out float sum);
            weights[bone] = sum + value;
        }

        private static BoneWeight Pack(Dictionary<string, float> weights, List<string> bones)
        {
            var sorted = new List<KeyValuePair<string, float>>(weights);
            sorted.Sort((a, b) => b.Value.CompareTo(a.Value));
            var index = new int[4];
            var value = new float[4];
            float total = 0f;
            for (int k = 0; k < 4 && k < sorted.Count; k++)
            {
                index[k] = bones.IndexOf(sorted[k].Key);
                if (index[k] < 0) { index[k] = bones.Count; bones.Add(sorted[k].Key); }
                value[k] = sorted[k].Value;
                total += value[k];
            }
            return new BoneWeight
            {
                boneIndex0 = index[0], boneIndex1 = index[1], boneIndex2 = index[2], boneIndex3 = index[3],
                weight0 = value[0] / total, weight1 = value[1] / total, weight2 = value[2] / total, weight3 = value[3] / total
            };
        }

        private static Mesh Save(Part part, Vector3[] points, Vector3[] normals, Vector4[] tangents, BoneWeight[] skin, Matrix4x4[] binds)
        {
            JasonModelSetup.EnsureFolder(MeshFolder);
            string path = $"{MeshFolder}/Jason_{part.name}.asset";
            var built = Object.Instantiate(part.mesh); // sub-meshes, UVs, colours
            built.name = "Jason_" + part.name;
            built.vertices = points;
            built.normals = normals;
            built.tangents = tangents;
            built.boneWeights = skin;
            built.bindposes = binds;
            built.RecalculateBounds();
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (mesh == null)
            {
                AssetDatabase.CreateAsset(built, path);
                return built;
            }
            EditorUtility.CopySerialized(built, mesh);
            Object.DestroyImmediate(built);
            EditorUtility.SetDirty(mesh);
            return mesh;
        }

        private static float Smooth(float from, float to, float value)
        {
            float t = Mathf.Clamp01((value - from) / (to - from));
            return t * t * (3f - 2f * t);
        }
    }
}
