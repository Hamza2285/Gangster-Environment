using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace OpenworldCrime.EditorTools
{
    /// <summary>
    /// Gives the old Mia (Player_Girl) a mouth that can talk. Her head mesh has parted lips but only "Eyes Close", "Happy" and
    /// "Angry" shapes, so FaceRig found nothing to move. This makes a copy of the head with the shapes FaceRig looks for:
    /// jawOpen (the lower lip, chin and cheeks swing down about the jaw joint), mouthFunnel (rounded lips) and eyeBlink (her own
    /// "Eyes Close"), plus a dark mouth inside with a row of upper teeth, all on her one material (no extra draw call).
    /// The original FBX is untouched; Player_Girl's Head uses the copy. Re-runnable.
    /// Menu: Tools > OpenworldCrime > Characters > Give Mia Mouth Shapes.
    /// </summary>
    public static class MiaMouthShapes
    {
        private const string Fbx = "Assets/female character/female/Female PlayerT-Pose (2).fbx";
        private const string Skin = "Assets/female character/female/Material-_2_Base_color.jpg";
        private const string PlayerPrefab = "Assets/_Project/Prefabs/Characters/Player_Girl.prefab";
        private const string Output = "Assets/_Project/Characters/Mia/Mia_Head_Talking.asset";

        // Mesh space: x = side, -y = forward, z = up (metres).
        private static readonly Vector3 JawJoint = new Vector3(0f, -0.005f, 1.425f);
        private const float JawDegrees = 9f;

        [MenuItem("Tools/OpenworldCrime/Characters/Give Mia Mouth Shapes")]
        public static void Run() => Debug.Log(Build());

        public static string Build()
        {
            Mesh source = AssetDatabase.LoadAllAssetsAtPath(Fbx).OfType<Mesh>().FirstOrDefault(m => m.name == "Head");
            if (source == null) return "[MiaMouthShapes] no Head mesh in " + Fbx;
            Mesh mesh = Object.Instantiate(source);
            var so = new SerializedObject(mesh);
            so.FindProperty("m_IsReadable").boolValue = true;
            so.ApplyModifiedPropertiesWithoutUndo();

            Vector3[] v = mesh.vertices, n = mesh.normals;
            Vector4[] tan = mesh.tangents;
            Vector2[] uv = mesh.uv;
            BoneWeight[] bw = mesh.boneWeights;
            Matrix4x4[] bind = mesh.bindposes;
            int[] tris = mesh.triangles;
            int count = v.Length;

            // Weld (the mesh is split along UV seams), neighbours and the open edge between the lips.
            var ids = new Dictionary<Vector3Int, int>();
            var weld = new int[count];
            var points = new List<Vector3>();
            for (int i = 0; i < count; i++)
            {
                var key = Vector3Int.RoundToInt(v[i] * 100000f);
                if (!ids.TryGetValue(key, out int id)) { ids[key] = id = points.Count; points.Add(v[i]); }
                weld[i] = id;
            }
            var links = new HashSet<int>[points.Count];
            for (int i = 0; i < links.Length; i++) links[i] = new HashSet<int>();
            var edges = new Dictionary<long, int>();
            for (int t = 0; t < tris.Length; t += 3)
                for (int e = 0; e < 3; e++)
                {
                    int a = weld[tris[t + e]], b = weld[tris[t + (e + 1) % 3]];
                    if (a == b) continue;
                    links[a].Add(b); links[b].Add(a);
                    long key = ((long)Mathf.Min(a, b) << 32) | (uint)Mathf.Max(a, b);
                    edges[key] = edges.TryGetValue(key, out int c) ? c + 1 : 1;
                }
            var open = new Dictionary<int, List<int>>();
            foreach (KeyValuePair<long, int> e in edges)
            {
                if (e.Value != 1) continue;
                int a = (int)(e.Key >> 32), b = (int)(e.Key & 0xffffffff);
                if (points[a].y > -0.085f || points[a].z < 1.39f || points[a].z > 1.415f) continue;   // the neck's edge
                if (!open.ContainsKey(a)) open[a] = new List<int>();
                if (!open.ContainsKey(b)) open[b] = new List<int>();
                open[a].Add(b); open[b].Add(a);
            }
            if (open.Count < 12) return "[MiaMouthShapes] the lips are not open in this mesh (" + open.Count + ")";
            var loop = new List<int>();
            int at = open.Keys.OrderBy(i => points[i].x).First(), before = -1;
            int start = at;
            do
            {
                loop.Add(at);
                int next = open[at].FirstOrDefault(o => o != before && (o == start ? loop.Count > 2 : !loop.Contains(o)));
                before = at; at = next;
            } while (at != start && loop.Count < open.Count);
            int far = loop.IndexOf(loop.OrderByDescending(i => points[i].x).First());
            // The two ways from corner to corner: the lips. The lower one is linked to lower points around it.
            List<int> one = loop.GetRange(1, far - 1), two = loop.GetRange(far + 1, loop.Count - far - 1);
            float Around(List<int> lip) => lip.Average(i => links[i].Where(o => !open.ContainsKey(o)).Select(o => points[o].z - points[i].z).DefaultIfEmpty(0f).Average());
            List<int> lower = Around(one) < Around(two) ? one : two, upper = lower == one ? two : one;

            // How far each point goes with the jaw: 1 on the lower lip and chin, 0 on the upper lip and everything above and
            // behind, eased in between over the skin itself.
            var jaw = new float[points.Count];
            var pinned = new bool[points.Count];
            for (int i = 0; i < points.Count; i++)
            {
                Vector3 p = points[i];
                if (p.z > 1.428f || p.y > -0.02f || p.z < 1.345f) pinned[i] = true;
                else if (Mathf.Abs(p.x) < 0.018f && p.y < -0.08f && p.z > 1.362f && p.z < 1.392f) { pinned[i] = true; jaw[i] = 1f; }
            }
            foreach (int i in upper) pinned[i] = true;
            float half = points[loop[far]].x;
            foreach (int i in lower)
            {
                pinned[i] = true;
                jaw[i] = Mathf.Lerp(1f, 0.45f, Mathf.Pow(Mathf.Abs(points[i].x) / half, 3f));
            }
            pinned[start] = pinned[loop[far]] = true;
            jaw[start] = jaw[loop[far]] = 0.32f;
            for (int pass = 0; pass < 1500; pass++)
                for (int i = 0; i < points.Count; i++)
                {
                    if (pinned[i] || links[i].Count == 0) continue;
                    float sum = 0f;
                    foreach (int o in links[i]) sum += jaw[o];
                    jaw[i] = sum / links[i].Count;
                }
            var round = new float[points.Count];
            for (int i = 0; i < points.Count; i++)
                if (points[i].y < -0.07f) round[i] = Mathf.SmoothStep(1f, 0f, Mathf.InverseLerp(0.004f, 0.022f, loop.Min(o => Vector3.Distance(points[o], points[i]))));

            // Inside the mouth: the edge of the lips, pushed back and closed. Then the teeth.
            Color32[] texels = ReadTexture(out int width, out int height);
            Vector2 dark = Texel(texels, width, height, false), light = Texel(texels, width, height, true);
            var nv = new List<Vector3>(v); var nn = new List<Vector3>(n); var nt = new List<Vector4>(tan); var nu = new List<Vector2>(uv);
            var nb = new List<BoneWeight>(bw); var ntri = new List<int>(tris);
            var addJaw = new List<float>(); var addRound = new List<float>();
            int[] first = new int[points.Count];
            for (int i = count - 1; i >= 0; i--) first[weld[i]] = i;
            int Add(Vector3 p, int like, Vector2 tex, float jawWeight, float roundWeight)
            {
                nv.Add(p); nn.Add(Vector3.down); nt.Add(new Vector4(1f, 0f, 0f, 1f)); nu.Add(tex); nb.Add(bw[first[like]]);
                addJaw.Add(jawWeight); addRound.Add(roundWeight);
                return nv.Count - 1;
            }
            void Face(int a, int b, int c)   // seen from the front
            {
                if (Vector3.Cross(nv[b] - nv[a], nv[c] - nv[a]).y > 0f) (b, c) = (c, b);
                ntri.Add(a); ntri.Add(b); ntri.Add(c);
            }
            Vector3 middle = loop.Aggregate(Vector3.zero, (sum, i) => sum + points[i]) / loop.Count;
            var ring = new int[loop.Count]; var inner = new int[loop.Count];
            for (int i = 0; i < loop.Count; i++)
            {
                Vector3 p = points[loop[i]];
                bool low = lower.Contains(loop[i]);
                ring[i] = Add(p, loop[i], dark, jaw[loop[i]], round[loop[i]]);
                inner[i] = Add(new Vector3(p.x * 0.85f, p.y + 0.018f, p.z + (low ? -0.006f : 0.006f)), loop[i], dark, jaw[loop[i]], round[loop[i]] * 0.5f);
            }
            int back = Add(middle + new Vector3(0f, 0.03f, 0f), loop[0], dark, 0.5f, 0f);
            for (int i = 0; i < loop.Count; i++)
            {
                int j = (i + 1) % loop.Count;
                // The walls are seen from inside the mouth at any slant: both sides.
                ntri.AddRange(new[] { ring[i], ring[j], inner[i], ring[j], inner[j], inner[i], ring[i], inner[i], ring[j], ring[j], inner[i], inner[j] });
                Face(inner[i], inner[j], back);
            }
            const int Teeth = 10;
            float lip = upper.Min(i => points[i].y), edge = upper.Average(i => points[i].z);
            int under = upper.OrderBy(i => Mathf.Abs(points[i].x)).First();
            int previousTop = -1, previousBottom = -1;
            for (int i = 0; i <= Teeth; i++)
            {
                float k = i / (float)Teeth * 2f - 1f;
                var p = new Vector3(k * 0.0155f, lip + 0.0075f + k * k * 0.007f, edge);
                int top = Add(p + Vector3.forward * 0.006f, under, light, 0f, 0f);
                int bottom = Add(p - Vector3.forward * (0.0028f - k * k * 0.001f), under, light, 0f, 0f);
                if (i > 0) { Face(previousTop, top, bottom); Face(previousTop, bottom, previousBottom); }
                previousTop = top; previousBottom = bottom;
            }

            // The shapes she had, then the new ones.
            int total = nv.Count, shapes = source.blendShapeCount;
            var result = new Mesh { name = "Mia Head (talking)" };
            result.SetVertices(nv); result.SetNormals(nn); result.SetTangents(nt); result.SetUVs(0, nu);
            result.boneWeights = nb.ToArray();
            result.bindposes = bind;
            result.SetTriangles(ntri, 0);
            int blinkFrom = -1;
            for (int s = 0; s < shapes; s++)
            {
                if (mesh.GetBlendShapeName(s) == "Eyes Close") blinkFrom = s;
                CopyShape(mesh, result, s, mesh.GetBlendShapeName(s), count, total);
            }
            if (blinkFrom >= 0) CopyShape(mesh, result, blinkFrom, "eyeBlink_Both", count, total);

            var moveJaw = new Vector3[total]; var turnJaw = new Vector3[total]; var moveRound = new Vector3[total];
            for (int i = 0; i < total; i++)
            {
                float w = i < count ? jaw[weld[i]] : addJaw[i - count], r = i < count ? round[weld[i]] : addRound[i - count];
                Quaternion swing = Quaternion.AngleAxis(JawDegrees * w, Vector3.right);
                moveJaw[i] = JawJoint + swing * (nv[i] - JawJoint) - nv[i];
                turnJaw[i] = swing * nn[i] - nn[i];
                moveRound[i] = new Vector3(-nv[i].x * 0.32f, -0.004f, 0f) * r;
            }
            // Down, whichever way round the axis turns.
            if (moveJaw[first[lower[lower.Count / 2]]].z > 0f)
                for (int i = 0; i < total; i++)
                {
                    float w = i < count ? jaw[weld[i]] : addJaw[i - count];
                    Quaternion swing = Quaternion.AngleAxis(-JawDegrees * w, Vector3.right);
                    moveJaw[i] = JawJoint + swing * (nv[i] - JawJoint) - nv[i];
                    turnJaw[i] = swing * nn[i] - nn[i];
                }
            result.AddBlendShapeFrame("jawOpen", 100f, moveJaw, turnJaw, null);
            result.AddBlendShapeFrame("mouthFunnel", 100f, moveRound, null, null);
            result.bounds = source.bounds;
            float opens = -moveJaw[first[lower[lower.Count / 2]]].z;
            Object.DestroyImmediate(mesh);

            var saved = AssetDatabase.LoadAssetAtPath<Mesh>(Output);
            if (saved == null) { AssetDatabase.CreateAsset(result, Output); saved = result; }
            else { EditorUtility.CopySerialized(result, saved); Object.DestroyImmediate(result); }
            EditorUtility.SetDirty(saved);
            AssetDatabase.SaveAssetIfDirty(saved);

            GameObject player = PrefabUtility.LoadPrefabContents(PlayerPrefab);
            int set = 0;
            try
            {
                foreach (SkinnedMeshRenderer r in player.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                {
                    if (r.name != "Head" || (r.sharedMesh != source && r.sharedMesh != saved)) continue;
                    r.sharedMesh = saved;
                    set++;
                }
                if (set > 0) PrefabUtility.SaveAsPrefabAsset(player, PlayerPrefab);
            }
            finally { PrefabUtility.UnloadPrefabContents(player); }
            return $"[MiaMouthShapes] {saved.blendShapeCount} shapes, {total - count} new vertices, lips {upper.Count}+{lower.Count}, the lower lip drops {opens * 1000f:F0} mm, set on {set} head(s)";
        }

        private static void CopyShape(Mesh from, Mesh to, int shape, string shapeName, int count, int total)
        {
            for (int f = 0; f < from.GetBlendShapeFrameCount(shape); f++)
            {
                Vector3[] dv = new Vector3[count], dn = new Vector3[count], dt = new Vector3[count];
                from.GetBlendShapeFrameVertices(shape, f, dv, dn, dt);
                System.Array.Resize(ref dv, total); System.Array.Resize(ref dn, total); System.Array.Resize(ref dt, total);
                to.AddBlendShapeFrame(shapeName, from.GetBlendShapeFrameWeight(shape, f), dv, dn, dt);
            }
        }

        private static Color32[] ReadTexture(out int width, out int height)
        {
            var file = new Texture2D(2, 2);
            file.LoadImage(System.IO.File.ReadAllBytes(Skin));
            width = file.width; height = file.height;
            Color32[] texels = file.GetPixels32();
            Object.DestroyImmediate(file);
            return texels;
        }

        // The middle of the darkest / lightest even patch of her skin texture.
        private static Vector2 Texel(Color32[] texels, int width, int height, bool lightest)
        {
            const int Patch = 8;
            float best = float.MaxValue;
            Vector2 found = Vector2.zero;
            for (int y = 0; y + Patch <= height; y += Patch)
                for (int x = 0; x + Patch <= width; x += Patch)
                {
                    float worst = 0f;
                    for (int j = 0; j < Patch && worst < best; j += 2)
                        for (int i = 0; i < Patch; i += 2)
                        {
                            Color32 c = texels[(y + j) * width + x + i];
                            float off = lightest ? Mathf.Abs(c.r - 225) + Mathf.Abs(c.g - 218) + Mathf.Abs(c.b - 205) : c.r + c.g + c.b;
                            worst = Mathf.Max(worst, off);
                        }
                    if (worst < best) { best = worst; found = new Vector2((x + Patch / 2f) / width, (y + Patch / 2f) / height); }
                }
            return found;
        }
    }
}
