using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace OpenworldCrime.EditorTools
{
    /// <summary>
    /// Headroom check of the seated player figure (DriverSeat/CarPlayer, the dummy shown for Jason and Mia) against the car's roof,
    /// measured on the real meshes: the figure's skinned head and hair as posed in the prefab against every triangle of the car
    /// (wheels, seats' figures, colliders and light bars left out, LOD0 only).
    /// - Pierce: a roof triangle passes through the upper skull (between the head bone and the top of the head) in some column.
    /// - Clearance: the smallest gap from the top of the head to the roof lining above it (columns under the open sky ignored).
    /// Also reports where the feet and hands are (floor / wheel), so a fit that lowers the seat can be checked in one go.
    /// Menu: Tools > OpenworldCrime > Vehicles > Audit Driver Headroom.
    /// </summary>
    public static partial class FinalCarBuilder
    {
        public struct HeadroomResult
        {
            public float Clearance;   // metres; +infinity when nothing is above the head (open top)
            public float Pierce;      // metres the roof cuts into the head (0 = none)
            public float CrownY;      // root space
            public float HeadBoneY;
            public int Columns;       // head columns with a roof above
            public bool Open;         // most of the head is under the open sky
        }

        [MenuItem("Tools/OpenworldCrime/Vehicles/Audit Driver Headroom")]
        public static void AuditHeadroomMenu() => Debug.Log(AuditHeadroom());

        /// <summary>Every drivable car prefab (old and new models; bikes left out), one line each.</summary>
        public static string AuditHeadroom()
        {
            var paths = new List<string>();
            foreach (string guid in AssetDatabase.FindAssets("t:Prefab Drivable_", new[] { DrivableFolder }))
            {
                string p = AssetDatabase.GUIDToAssetPath(guid);
                if (!p.Contains("Bike")) paths.Add(p);
            }
            paths.Sort();
            var sb = new StringBuilder("[FinalCarBuilder] Driver headroom (CarPlayer figure, real head mesh against the roof):\n");
            int failing = 0;
            foreach (string path in paths)
            {
                GameObject root = PrefabUtility.LoadPrefabContents(path);
                try
                {
                    Transform seat = root.transform.Find("DriverSeat");
                    Transform dummy = seat != null ? seat.Find("CarPlayer") : null;
                    if (dummy == null) { sb.AppendLine($"  {root.name}: no DriverSeat/CarPlayer"); continue; }
                    HeadroomResult r = MeasureHeadroom(root.transform, dummy);
                    bool bad = r.Pierce > 0.001f || (!r.Open && r.Clearance < 0.005f);
                    if (bad) failing++;
                    sb.AppendLine($"  {(bad ? "FAIL" : "ok  ")} {root.name}: clearance {(float.IsPositiveInfinity(r.Clearance) ? "open" : r.Clearance.ToString("F3"))} m, " +
                                  $"pierce {r.Pierce:F3} m, crown {r.CrownY:F2}{(r.Open ? " (open top)" : "")}, {LimbNote(root.transform, dummy)}");
                }
                finally { PrefabUtility.UnloadPrefabContents(root); }
            }
            sb.AppendLine($"  {failing} car(s) failing");
            return sb.ToString();
        }

        /// <summary>The figure's head against the car (root space). The figure is activated for the bake and left as it was.</summary>
        public static HeadroomResult MeasureHeadroom(Transform root, Transform dummy)
        {
            bool wasActive = dummy.gameObject.activeSelf;
            dummy.gameObject.SetActive(true);
            try
            {
                Transform headBone = FindBone(dummy, "mixamorig:Head");
                Matrix4x4 toRoot = root.worldToLocalMatrix;
                Vector3 hb = toRoot.MultiplyPoint3x4(headBone.position);
                var head = new List<Vector3>();
                var baked = new Mesh();
                foreach (SkinnedMeshRenderer smr in dummy.GetComponentsInChildren<SkinnedMeshRenderer>(false))
                {
                    if (!smr.enabled || smr.sharedMesh == null) continue;
                    smr.BakeMesh(baked, true);
                    Matrix4x4 m = toRoot * smr.transform.localToWorldMatrix;
                    foreach (Vector3 v in baked.vertices)
                    {
                        Vector3 p = m.MultiplyPoint3x4(v);
                        if ((p - hb).sqrMagnitude < 0.0625f && p.y > hb.y - 0.02f) head.Add(p);
                    }
                }
                Object.DestroyImmediate(baked);
                var result = new HeadroomResult { Clearance = float.PositiveInfinity, HeadBoneY = hb.y, CrownY = float.NegativeInfinity };
                foreach (Vector3 p in head) result.CrownY = Mathf.Max(result.CrownY, p.y);
                if (head.Count == 0) return result;

                // Car triangles over the head's footprint.
                List<Vector3> tris = CarTrianglesNear(root, hb, 0.35f);
                // Head columns on a 1.5 cm grid: the top of the head per column.
                const float cell = 0.015f;
                var tops = new Dictionary<Vector2Int, float>();
                foreach (Vector3 p in head)
                {
                    var key = new Vector2Int(Mathf.RoundToInt(p.x / cell), Mathf.RoundToInt(p.z / cell));
                    if (!tops.TryGetValue(key, out float y) || p.y > y) tops[key] = p.y;
                }
                int open = 0;
                var column = new List<float>();
                foreach (var pair in tops)
                {
                    float x = pair.Key.x * cell, z = pair.Key.y * cell, top = pair.Value;
                    if (top < hb.y + 0.04f) continue;   // the face's sides: not under the roof's middle
                    Crossings(tris, x, z, column);
                    if (column.Count == 0 || column[column.Count - 1] < hb.y) { open++; continue; }
                    // The roof skin and its lining: crossings within 8 cm of the highest one.
                    float skin = column[column.Count - 1], lining = skin;
                    for (int k = column.Count - 1; k >= 0 && column[k] >= skin - 0.08f; k--) lining = column[k];
                    result.Columns++;
                    // A roof surface between the head bone and the top of the head cuts through the skull.
                    if (lining < top && lining > hb.y) result.Pierce = Mathf.Max(result.Pierce, top - lining);
                    result.Clearance = Mathf.Min(result.Clearance, lining - top);
                }
                result.Open = open > result.Columns;
                return result;
            }
            finally { dummy.gameObject.SetActive(wasActive); }
        }

        private static string LimbNote(Transform root, Transform dummy)
        {
            Matrix4x4 toRoot = root.worldToLocalMatrix;
            Transform floor = root.Find("CabinFloor");
            Vector3 lf = toRoot.MultiplyPoint3x4(FindBone(dummy, "mixamorig:LeftFoot").position);
            Vector3 rf = toRoot.MultiplyPoint3x4(FindBone(dummy, "mixamorig:RightFoot").position);
            Vector3 lh = toRoot.MultiplyPoint3x4(FindBone(dummy, "mixamorig:LeftHand").position);
            Vector3 rh = toRoot.MultiplyPoint3x4(FindBone(dummy, "mixamorig:RightHand").position);
            var rcc = root.GetComponent<RCC_CarControllerV3>();
            string hands = "";
            if (rcc != null && rcc.SteeringWheel != null)
            {
                Vector3 w = toRoot.MultiplyPoint3x4(rcc.SteeringWheel.position);
                hands = $", hands {Vector3.Distance(lh, w):F2}/{Vector3.Distance(rh, w):F2} m from the wheel hub";
            }
            string feet = floor != null ? $"ankles {lf.y - floor.localPosition.y:F2}/{rf.y - floor.localPosition.y:F2} m over the cabin floor" : $"ankles y {lf.y:F2}/{rf.y:F2}";
            return feet + hands;
        }

        private static Transform FindBone(Transform rig, string name)
        {
            foreach (Transform t in rig.GetComponentsInChildren<Transform>(true)) if (t.name == name) return t;
            throw new System.Exception($"bone {name} not found under {rig.name}");
        }

        // Triangles (root space) of the car's visible LOD0 meshes whose footprint reaches within range of the point.
        private static List<Vector3> CarTrianglesNear(Transform root, Vector3 around, float range)
        {
            var lodOthers = new HashSet<Renderer>();
            foreach (LODGroup group in root.GetComponentsInChildren<LODGroup>(true))
            {
                LOD[] lods = group.GetLODs();
                for (int l = 1; l < lods.Length; l++) foreach (Renderer r in lods[l].renderers) if (r != null) lodOthers.Add(r);
                if (lods.Length > 0) foreach (Renderer r in lods[0].renderers) if (r != null) lodOthers.Remove(r);
            }
            var tris = new List<Vector3>();
            Matrix4x4 toRoot = root.worldToLocalMatrix;
            foreach (MeshFilter mf in root.GetComponentsInChildren<MeshFilter>(true))
            {
                var renderer = mf.GetComponent<MeshRenderer>();
                if (mf.sharedMesh == null || renderer == null || lodOthers.Contains(renderer) || !IsCarShell(mf.transform, root)) continue;
                Mesh mesh = mf.sharedMesh;
                Matrix4x4 m = toRoot * mf.transform.localToWorldMatrix;
                Vector3[] v = mesh.vertices;
                int[] t = mesh.triangles;
                var w = new Vector3[v.Length];
                for (int i = 0; i < v.Length; i++) w[i] = m.MultiplyPoint3x4(v[i]);
                for (int i = 0; i < t.Length; i += 3)
                {
                    Vector3 a = w[t[i]], b = w[t[i + 1]], c = w[t[i + 2]];
                    if (Mathf.Max(a.x, Mathf.Max(b.x, c.x)) < around.x - range || Mathf.Min(a.x, Mathf.Min(b.x, c.x)) > around.x + range) continue;
                    if (Mathf.Max(a.z, Mathf.Max(b.z, c.z)) < around.z - range || Mathf.Min(a.z, Mathf.Min(b.z, c.z)) > around.z + range) continue;
                    if (Mathf.Max(a.y, Mathf.Max(b.y, c.y)) < around.y - 0.3f) continue;
                    tris.Add(a); tris.Add(b); tris.Add(c);
                }
            }
            return tris;
        }

        private static bool IsCarShell(Transform part, Transform root)
        {
            for (Transform t = part; t != null && t != root; t = t.parent)
            {
                string n = t.name;
                if (n == "DriverSeat" || n == "PassengerSeat" || n.StartsWith("Wheel") || n == "Colliders" || n == "LightBar" || n == "Siren") return false;
            }
            return true;
        }

        // Heights where the vertical line through (x, z) crosses the triangles, ascending.
        private static void Crossings(List<Vector3> tris, float x, float z, List<float> result)
        {
            result.Clear();
            for (int i = 0; i < tris.Count; i += 3)
            {
                Vector3 a = tris[i], b = tris[i + 1], c = tris[i + 2];
                float den = (b.z - c.z) * (a.x - c.x) + (c.x - b.x) * (a.z - c.z);
                if (Mathf.Abs(den) < 1e-9f) continue;
                float l1 = ((b.z - c.z) * (x - c.x) + (c.x - b.x) * (z - c.z)) / den;
                if (l1 < 0f || l1 > 1f) continue;
                float l2 = ((c.z - a.z) * (x - c.x) + (a.x - c.x) * (z - c.z)) / den;
                if (l2 < 0f || l1 + l2 > 1f) continue;
                result.Add(l1 * a.y + l2 * b.y + (1f - l1 - l2) * c.y);
            }
            result.Sort();
        }
    }
}
