using System.Collections.Generic;
using System.Text;
using OpenworldCrime.Vehicles;
using UnityEditor;
using UnityEngine;

namespace OpenworldCrime.EditorTools
{
    /// <summary>
    /// Seats of the imported car models, measured on each model's own interior instead of one offset from the steering wheel:
    /// - the player (FitNewModelCabin): the seated CarPlayer figure is slid back along the seat until its back meets the backrest
    ///   and lowered onto the cushion (both read from the interior mesh under / in front of the seat), then reclined until the
    ///   head clears the roof; hands and feet are then put on the wheel and the floor (FitDummy).
    /// - the pedestrian and police drivers (FitNewModelDrivers): per roster driver the leg pose (PedDriverLegPoseBaker), recline and
    ///   seat height that keep the head under the roof, the feet on the cabin floor (never below it) and the seat under him.
    /// </summary>
    public static partial class FinalCarBuilder
    {
        private const float SeatSink = 0.02f;          // the figure may sink this far into the cushion / backrest
        private const float NewRoofClearance = 0.03f;  // crown to roof lining
        private const float MaxSeatRecline = 30f;
        private const float MaxSeatLeanForward = 16f;  // pedestrian drivers: forward of the baked lean (upright backrests)      // (pedestrian drivers' baked meshes lean back already)
        private const float MaxPlayerRecline = 48f;    // the CarPlayer figure sits upright: supercars need a driver laid well back
        private static readonly float[] PlayerNods = { 0f, 6f, 12f }; // chin lowered (degrees) when the roof is the limit: the crown drops 1-2 cm
        private const float MaxLowCarSink = 0.10f;     // lowest cars: the figure may sit this far into the cushion (hidden by the seat's sides)
        private const float PlayerHeadTarget = 0.015f; // the real head mesh to the roof lining, checked after the fit (MeasureHeadroom)
        private const float HeadCap = 0.08f;           // the top of the head: points this close below the crown
        private const float FootFloat = 0.02f;
        private const float MaxBackInto = 0.04f;       // shoulders may press this far into the backrest         // feet may stay this far above the floor and still count as on it

        // ---------------------------------------------------------------------------------------------------------------
        // Interior probe: crossings of the model's triangles with lines along one axis, on a 2 cm grid of the other two.
        // ---------------------------------------------------------------------------------------------------------------
        private sealed class LineField
        {
            private const float Step = 0.02f;
            private readonly int axis;              // 1 = vertical lines (grid x / z), 2 = lines along z (grid x / y)
            private readonly float u0, v0;
            private readonly int nu, nv;
            private readonly List<float>[] cells;

            public LineField(List<Vector3> triangles, int axis, float uMin, float uMax, float vMin, float vMax)
            {
                this.axis = axis;
                u0 = uMin; v0 = vMin;
                nu = Mathf.Max(1, Mathf.CeilToInt((uMax - uMin) / Step) + 1);
                nv = Mathf.Max(1, Mathf.CeilToInt((vMax - vMin) / Step) + 1);
                cells = new List<float>[nu * nv];
                for (int t = 0; t + 2 < triangles.Count; t += 3)
                {
                    Vector3 a = Map(triangles[t]), b = Map(triangles[t + 1]), c = Map(triangles[t + 2]);
                    int i0 = Mathf.Max(0, Mathf.CeilToInt((Mathf.Min(a.x, Mathf.Min(b.x, c.x)) - u0) / Step));
                    int i1 = Mathf.Min(nu - 1, Mathf.FloorToInt((Mathf.Max(a.x, Mathf.Max(b.x, c.x)) - u0) / Step));
                    int j0 = Mathf.Max(0, Mathf.CeilToInt((Mathf.Min(a.y, Mathf.Min(b.y, c.y)) - v0) / Step));
                    int j1 = Mathf.Min(nv - 1, Mathf.FloorToInt((Mathf.Max(a.y, Mathf.Max(b.y, c.y)) - v0) / Step));
                    if (i0 > i1 || j0 > j1) continue;
                    float den = (b.y - c.y) * (a.x - c.x) + (c.x - b.x) * (a.y - c.y);
                    if (Mathf.Abs(den) < 1e-9f) continue;
                    for (int i = i0; i <= i1; i++)
                        for (int j = j0; j <= j1; j++)
                        {
                            float u = u0 + i * Step, v = v0 + j * Step;
                            float l1 = ((b.y - c.y) * (u - c.x) + (c.x - b.x) * (v - c.y)) / den;
                            float l2 = ((c.y - a.y) * (u - c.x) + (a.x - c.x) * (v - c.y)) / den;
                            float l3 = 1f - l1 - l2;
                            if (l1 < -1e-4f || l2 < -1e-4f || l3 < -1e-4f) continue;
                            int k = i * nv + j;
                            if (cells[k] == null) cells[k] = new List<float>(4);
                            cells[k].Add(l1 * a.z + l2 * b.z + l3 * c.z);
                        }
                }
                foreach (List<float> list in cells) list?.Sort();
            }

            // Grid coordinates in x / y, the line coordinate in z.
            private Vector3 Map(Vector3 p) => axis == 1 ? new Vector3(p.x, p.z, p.y) : new Vector3(p.x, p.y, p.z);

            /// <summary>Crossings of the line through (u, v), ascending (null outside the grid or where nothing is crossed).</summary>
            public List<float> At(float u, float v)
            {
                int i = Mathf.RoundToInt((u - u0) / Step), j = Mathf.RoundToInt((v - v0) / Step);
                if (i < 0 || j < 0 || i >= nu || j >= nv) return null;
                return cells[i * nv + j];
            }

            /// <summary>The highest crossing below <paramref name="below"/> (-infinity if none).</summary>
            public float HighestBelow(float u, float v, float below)
            {
                List<float> list = At(u, v);
                float best = float.NegativeInfinity;
                if (list != null) foreach (float w in list) { if (w >= below) break; best = w; }
                return best;
            }

            /// <summary>Roof lining over (u, v): of the crossings above <paramref name="above"/>, the lowest one within 8 cm of the
            /// highest (the roof skin and its lining), +infinity under the open sky.</summary>
            public float LiningAbove(float u, float v, float above)
            {
                List<float> list = At(u, v);
                if (list == null || list.Count == 0 || list[list.Count - 1] <= above) return float.PositiveInfinity;
                float top = list[list.Count - 1], under = top;
                for (int k = list.Count - 1; k >= 0 && list[k] >= top - 0.08f && list[k] > above; k--) under = list[k];
                return under;
            }
        }

        /// <summary>The cabin of a built car: its model triangles (root space; wheels, the distance LOD and seat visuals left out).</summary>
        private sealed class CabinProbe
        {
            public LineField Vertical;   // lines along y over x / z
            public LineField Along;      // lines along z over x / y

            public CabinProbe(Transform root, Transform model, Vector3 seatHips)
            {
                var triangles = new List<Vector3>();
                Matrix4x4 toRoot = root.worldToLocalMatrix;
                foreach (MeshFilter mf in model.GetComponentsInChildren<MeshFilter>(true))
                {
                    if (mf.sharedMesh == null || !IsCabinPart(mf.transform, root)) continue;
                    Mesh m = mf.sharedMesh;
                    Vector3[] v = m.vertices;
                    int[] t = m.triangles;
                    Matrix4x4 full = toRoot * mf.transform.localToWorldMatrix;
                    var w = new Vector3[v.Length];
                    for (int i = 0; i < v.Length; i++) w[i] = full.MultiplyPoint3x4(v[i]);
                    foreach (int index in t) triangles.Add(w[index]);
                }
                float x = seatHips.x;
                Vertical = new LineField(triangles, 1, x - 0.6f, x + 0.6f, seatHips.z - 1.2f, seatHips.z + 1.6f);
                Along = new LineField(triangles, 2, x - 0.6f, x + 0.6f, seatHips.y - 0.6f, seatHips.y + 1.4f);
            }

            private static bool IsCabinPart(Transform part, Transform root)
            {
                for (Transform t = part; t != null && t != root; t = t.parent)
                {
                    string n = t.name;
                    if (n.StartsWith("Wheel") || n == "Tire" || n == "Body_Distance" || n == "Colliders" || n == "LightBar" ||
                        n == "DriverSeat" || n == "PassengerSeat") return false;
                }
                return true;
            }
        }

        // ---------------------------------------------------------------------------------------------------------------
        // Player seat
        // ---------------------------------------------------------------------------------------------------------------
        /// <summary>
        /// Seat of an imported model for the CarPlayer figure (template pose, hips bone at seat + hipsOffset). Reclines the figure's
        /// torso in place when the roof is low (kept in the prefab: it is what shows while the player drives).
        /// </summary>
        private static CabinFit FitNewModelCabin(ModelInfo info, Transform model, Transform root, Transform seat, Dictionary<string, Transform> bones, Vector3 hipsOffset)
        {
            var fit = new CabinFit { Wheel = info.SteeringCenter };
            Vector3 wheel = fit.Wheel;
            var probe = new CabinProbe(root, model, new Vector3(wheel.x, wheel.y - WheelAboveHips, wheel.z - HipsBehindWheel));

            // Floor: in the footwell under the wheel, the top of the slab at the bottom of the car (crossings less than 8 cm apart
            // from the underside up; pedals and the dash further up are not the floor).
            var floors = new List<float>();
            foreach (float dz in new[] { -0.1f, 0.05f, 0.2f })
                foreach (float dx in new[] { -0.1f, 0f, 0.1f })
                {
                    List<float> column = probe.Vertical.At(wheel.x + dx, wheel.z + dz);
                    if (column == null || column.Count == 0) continue;
                    float top = column[0];
                    for (int k = 1; k < column.Count && column[k] - top < 0.08f && column[k] < wheel.y - 0.3f; k++) top = column[k];
                    floors.Add(top);
                }
            floors.Sort();
            fit.FloorY = floors.Count > 0 ? floors[floors.Count / 2] : Mathf.Max(0.2f, wheel.y - 0.6f);

            Transform hipsBone = bones["mixamorig:Hips"];
            var original = new Dictionary<Transform, Quaternion>();
            foreach (Transform t in bones.Values) original[t] = t.localRotation;
            Transform dummy = seat.Find("CarPlayer");

            float bestRecline = -1f, bestNod = 0f, bestZ = 0f, bestY = 0f, bestGap = float.NegativeInfinity, bestRoof = float.PositiveInfinity;
            float fallbackZ = 0f, fallbackY = 0f, fallbackRoof = float.PositiveInfinity, fallbackRecline = 0f, fallbackNod = 0f, fallbackGap = 0f, fallbackMiss = float.PositiveInfinity;
            for (float recline = 0f; recline <= MaxPlayerRecline + 0.01f && bestRecline < 0f; recline += 3f)
                foreach (float nod in PlayerNods)
                {
                    foreach (var pair in original) pair.Key.localRotation = pair.Value;
                    ReclineFigure(bones, root, recline, nod);
                    List<Vector3> cloud = FigureCloud(dummy, root, root.InverseTransformPoint(hipsBone.position));
                    if (!SlideIntoSeat(probe, fit, cloud, out float z, out float y, out float backInto)) break; // the nod does not move the seat
                    float gap = HeadGap(probe.Vertical, cloud, new Vector3(wheel.x, y, z), out float roof);
                    // Upright enough for the roof and laid back as far as the backrest: the first recline (head level first) that fits both.
                    if (gap >= NewRoofClearance && backInto <= MaxBackInto) { bestRecline = recline; bestNod = nod; bestZ = z; bestY = y; bestGap = gap; bestRoof = roof; break; }
                    float miss = Mathf.Max(0f, NewRoofClearance - gap) * 3f + Mathf.Max(0f, backInto - MaxBackInto) + nod * 0.0005f;   // the roof first
                    if (miss < fallbackMiss) { fallbackMiss = miss; fallbackGap = gap; fallbackZ = z; fallbackY = y; fallbackRoof = roof; fallbackRecline = recline; fallbackNod = nod; }
                    if (backInto > MaxBackInto) break;   // the nod cannot help the backrest
                }
            if (bestRecline < 0f && float.IsPositiveInfinity(fallbackMiss))
            {
                // No seat surface found: the generic fit from the steering wheel (caller).
                foreach (var pair in original) pair.Key.localRotation = pair.Value;
                return null;
            }
            if (bestRecline < 0f)
            {
                // Lowest car: the pose that came closest, sunk a little further into the cushion when the roof is the limit.
                bestRecline = fallbackRecline; bestNod = fallbackNod; bestZ = fallbackZ; bestRoof = fallbackRoof; bestGap = fallbackGap;
                float sink = Mathf.Clamp(NewRoofClearance - bestGap, 0f, MaxLowCarSink);
                bestY = fallbackY - sink;
                bestGap += sink;
                if (sink > 0.005f) fit.Note += $", sunk {sink:F2} into the cushion";
                fit.Sunk = sink;
                if (bestGap < NewRoofClearance) fit.Note += ", HEAD TOUCHES ROOF";
                foreach (var pair in original) pair.Key.localRotation = pair.Value;
                ReclineFigure(bones, root, bestRecline, bestNod);
            }
            if (bestRecline > 0f) fit.Note += $", reclined {bestRecline:F0} deg";
            if (bestNod > 0f) fit.Note += $", chin down {bestNod:F0} deg";
            fit.Hips = new Vector3(wheel.x, bestY, bestZ);
            fit.RoofY = bestRoof;
            fit.Headroom = bestGap;
            return fit;
        }

        // Torso leaned back about the hips over the spine (head kept about level, arms following, FitDummy re-aims them); nod lowers
        // the chin on top of that.
        private static void ReclineFigure(Dictionary<string, Transform> bones, Transform root, float degrees, float nod = 0f)
        {
            if (degrees <= 0f && nod <= 0f) return;
            Vector3 axis = root.right;
            foreach (string s in new[] { "mixamorig:Spine", "mixamorig:Spine1", "mixamorig:Spine2" })
                if (bones.TryGetValue(s, out Transform t)) t.rotation = Quaternion.AngleAxis(-degrees / 3f, axis) * t.rotation;
            if (bones.TryGetValue("mixamorig:Head", out Transform head)) head.rotation = Quaternion.AngleAxis(degrees * 0.55f + nod, axis) * head.rotation;
        }

        /// <summary>
        /// After the fit: the real head mesh against the whole car (MeasureHeadroom). Where it is still closer than PlayerHeadTarget
        /// to the roof lining the seat goes down (within MaxLowCarSink in all), the hands and feet refitted each time; only if that
        /// is not enough the figure is scaled down a little (at most 6 %), the last resort.
        /// </summary>
        private static void SettleHeadUnderRoof(Transform root, Transform seat, Transform dummy, Dictionary<string, Transform> bones, CabinFit cabin)
        {
            HeadroomResult r = MeasureHeadroom(root, dummy);
            float lowered = 0f;
            for (int i = 0; i < 6 && !r.Open && r.Clearance < PlayerHeadTarget && cabin.Sunk + lowered < MaxLowCarSink - 0.001f; i++)
            {
                float step = Mathf.Min(PlayerHeadTarget - r.Clearance + 0.002f, MaxLowCarSink - cabin.Sunk - lowered);
                seat.localPosition -= new Vector3(0f, step, 0f);
                cabin.Hips.y -= step;
                lowered += step;
                FitDummy(bones, root, cabin);
                r = MeasureHeadroom(root, dummy);
            }
            if (lowered > 0.001f) cabin.Note += $", seat lowered {lowered:F2} more for the head";
            float baseScale = dummy.localScale.x, scale = 1f;
            for (int i = 0; i < 6 && !r.Open && r.Clearance < PlayerHeadTarget && scale > 0.941f; i++)
            {
                // Scaled about the hips, which stay on the seat.
                Transform hips = bones["mixamorig:Hips"];
                Vector3 hipsBefore = hips.position;
                scale = Mathf.Max(0.94f, scale - 0.01f);
                dummy.localScale = Vector3.one * (baseScale * scale);
                dummy.position += hipsBefore - hips.position;
                FitDummy(bones, root, cabin);
                r = MeasureHeadroom(root, dummy);
            }
            if (scale < 0.999f) cabin.Note += $", figure scaled x{scale:F2} (last resort)";

            // Laid well back, the arms may not reach the rim: the seat goes forward (at most 10 cm) while the head stays clear.
            float forward = 0f;
            for (int i = 0; i < 5; i++)
            {
                float miss = HandReachMiss(bones, root, cabin);
                if (miss < 0.02f || forward >= 0.099f) break;
                float step = Mathf.Min(miss, 0.1f - forward);
                seat.localPosition += new Vector3(0f, 0f, step);
                cabin.Hips.z += step;
                FitDummy(bones, root, cabin);
                HeadroomResult moved = MeasureHeadroom(root, dummy);
                if (!moved.Open && moved.Clearance < PlayerHeadTarget)
                {
                    seat.localPosition -= new Vector3(0f, 0f, step);
                    cabin.Hips.z -= step;
                    FitDummy(bones, root, cabin);
                    break;
                }
                forward += step;
                r = moved;
            }
            if (forward > 0.001f) cabin.Note += $", seat {forward:F2} forward for the hands";
            cabin.Headroom = r.Clearance;
            // The cabin probe's verdict is superseded by the real head mesh.
            cabin.Note = cabin.Note.Replace(", HEAD TOUCHES ROOF", "");
            if (!r.Open && r.Clearance < 0f) cabin.Note += ", HEAD THROUGH ROOF";
        }

        // How far the hands are from their grips on the rim (the targets FitDummy aims them at), the larger of the two.
        private static float HandReachMiss(Dictionary<string, Transform> bones, Transform root, CabinFit cabin)
        {
            Vector3 wheel = root.TransformPoint(cabin.Wheel);
            float miss = 0f;
            foreach (int side in new[] { -1, 1 })
            {
                Transform hand = Bone(bones, (side < 0 ? "Left" : "Right") + "Hand");
                if (hand == null) continue;
                Vector3 target = wheel + root.right * (0.17f * side) + root.up * 0.04f - root.forward * 0.04f;
                miss = Mathf.Max(miss, Vector3.Distance(hand.position, target));
            }
            return miss;
        }

        // The figure's skinned vertices relative to its hips (root axes).
        private static List<Vector3> FigureCloud(Transform dummy, Transform root, Vector3 hips)
        {
            var cloud = new List<Vector3>();
            var mesh = new Mesh();
            foreach (SkinnedMeshRenderer smr in dummy.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (!smr.gameObject.activeSelf || smr.sharedMesh == null) continue;
                smr.BakeMesh(mesh, true);
                Matrix4x4 m = root.worldToLocalMatrix * smr.transform.localToWorldMatrix;
                Vector3[] v = mesh.vertices;
                for (int i = 0; i < v.Length; i += 2) cloud.Add(m.MultiplyPoint3x4(v[i]) - hips);
            }
            Object.DestroyImmediate(mesh);
            return cloud;
        }

        // Pelvis, thighs and back: what rests on the seat (arms, hands and lower legs left out).
        private static bool IsSeatContact(Vector3 r) =>
            r.z > -0.4f && r.z < 0.22f && r.y > -0.3f && r.y < 0.55f && Mathf.Abs(r.x) < 0.2f && !(r.y > 0f && r.z > 0.02f);

        /// <summary>
        /// Hips of the figure on the seat: from just behind the wheel it slides back, each step lowered onto whatever is under its
        /// pelvis and thighs, until its back would go into the backrest; the last free position is the seat.
        /// </summary>
        private static bool SlideIntoSeat(CabinProbe probe, CabinFit fit, List<Vector3> cloud, out float hipsZ, out float hipsY, out float backInto)
        {
            Vector3 wheel = fit.Wheel;
            float cap = wheel.y - 0.2f;   // under the steering wheel's rim
            var seatOn = new List<Vector3>();
            var lumbar = new List<Vector3>();
            var upper = new List<Vector3>();
            foreach (Vector3 r in cloud)
            {
                if (!IsSeatContact(r)) continue;
                if (r.y <= 0f) { if (Mathf.Abs(r.x) < 0.15f && r.z > -0.1f) seatOn.Add(r); }   // the seat bones and thighs, not the buttocks' back                                                // pelvis and thighs: on the cushion
                else if (r.z < -0.05f && Mathf.Abs(r.x) < 0.12f && r.y < 0.25f) lumbar.Add(r);  // lower back: against the backrest
                else if (r.z < -0.02f && Mathf.Abs(r.x) < 0.12f) upper.Add(r);                 // shoulders: not into the backrest
            }
            hipsZ = hipsY = 0f;
            backInto = 0f;
            bool found = false, backrest = false;
            float defaultY = 0f;
            for (float z = wheel.z - 0.1f; z >= wheel.z - 1.0f; z -= 0.01f)
            {
                float y = SettleY(probe, fit, seatOn, wheel.x, z, cap);
                bool blocked = false;
                foreach (Vector3 r in lumbar)
                {
                    float back = probe.Along.HighestBelow(wheel.x + r.x, y + r.y, z);   // the first surface behind the pelvis
                    if (!float.IsNegativeInfinity(back) && z + r.z < back - SeatSink) { blocked = true; break; }
                }
                if (blocked) { backrest = true; break; }
                if (Mathf.Abs(z - (wheel.z - HipsBehindWheel)) < 0.005f) defaultY = y;
                hipsZ = z; hipsY = y; found = true;
            }
            // No backrest found (open or missing seat mesh): the usual distance behind the wheel.
            if (found && !backrest) { hipsZ = wheel.z - HipsBehindWheel; hipsY = defaultY; }
            if (!found) return false;
            foreach (Vector3 r in upper)
            {
                float back = probe.Along.HighestBelow(wheel.x + r.x, hipsY + r.y, hipsZ);
                if (!float.IsNegativeInfinity(back) && back - (hipsZ + r.z) < 0.3f) backInto = Mathf.Max(backInto, back - (hipsZ + r.z));
            }
            return true;
        }

        // Lowest hips height at which nothing under the pelvis / thighs is above them (a little sink allowed).
        private static float SettleY(CabinProbe probe, CabinFit fit, List<Vector3> seatOn, float x, float z, float cap)
        {
            // Per point the height that puts it on the surface under it; the 85th percentile, so the side bolsters of a bucket
            // seat and stray details under the thighs' edges do not lift the whole figure.
            var needed = new List<float>(seatOn.Count);
            foreach (Vector3 r in seatOn)
            {
                float under = probe.Vertical.HighestBelow(x + r.x, z + r.z, cap);
                if (!float.IsNegativeInfinity(under)) needed.Add(under - r.y - SeatSink);
            }
            if (needed.Count == 0) return fit.FloorY + 0.05f;
            needed.Sort();
            return Mathf.Max(fit.FloorY + 0.05f, needed[Mathf.Min(needed.Count - 1, (int)(needed.Count * 0.85f))]);
        }

        // Smallest gap between the top of the head and the roof lining over it (+infinity under an open roof).
        private static float HeadGap(LineField vertical, List<Vector3> cloud, Vector3 hips, out float roofY)
        {
            float crown = float.NegativeInfinity;
            foreach (Vector3 r in cloud) if (r.z < 0.25f && Mathf.Abs(r.x) < 0.15f) crown = Mathf.Max(crown, r.y);
            float gap = float.PositiveInfinity;
            roofY = float.PositiveInfinity;
            foreach (Vector3 r in cloud)
            {
                if (r.y < crown - HeadCap || Mathf.Abs(r.x) > 0.15f) continue;
                Vector3 p = hips + r;
                float lining = vertical.LiningAbove(p.x, p.z, hips.y + 0.4f);
                if (lining - p.y < gap) { gap = lining - p.y; roofY = lining; }
            }
            return gap;
        }

        // ---------------------------------------------------------------------------------------------------------------
        // Pedestrian / police drivers
        // ---------------------------------------------------------------------------------------------------------------
        /// <summary>
        /// The fit of every roster driver for the seat of an imported car (seat space: the roster's seated meshes): the leg pose with
        /// the feet closest above the cabin floor, then the smallest recline and seat change that keep the head under the roof and
        /// the pelvis on the cushion.
        /// </summary>
        private static PedDriverRoster.SeatFit[] ComputeNewModelFits(Transform root, Transform model, Transform seat, PedDriverRoster roster, StringBuilder log, string label)
        {
            Vector3 hips = root.InverseTransformPoint(seat.TransformPoint(PedDriverBuilder.PlayerSeatedHips));
            var probe = new CabinProbe(root, model, hips);
            // Cabin floor in front of the seat (for feet over a hole in the floor mesh): the top of the bottom slab.
            var floors = new List<float>();
            for (float dz = 0.3f; dz <= 0.81f; dz += 0.1f)
                foreach (float dx in new[] { -0.1f, 0f, 0.1f })
                {
                    List<float> column = probe.Vertical.At(hips.x + dx, hips.z + dz);
                    if (column == null || column.Count == 0) continue;
                    float top = column[0];
                    for (int k = 1; k < column.Count && column[k] - top < 0.08f && column[k] < hips.y - 0.12f; k++) top = column[k];
                    floors.Add(top);
                }
            floors.Sort();
            float cabinFloor = floors.Count > 0 ? floors[floors.Count / 2] : hips.y - 0.45f;
            // Open car (nothing over the seat): headrests and roll hoops behind the head are not a roof.
            bool open = float.IsPositiveInfinity(probe.Vertical.LiningAbove(hips.x, hips.z - 0.1f, hips.y + 0.45f)) &&
                        float.IsPositiveInfinity(probe.Vertical.LiningAbove(hips.x, hips.z + 0.15f, hips.y + 0.45f));
            Matrix4x4 seatToRoot = root.worldToLocalMatrix * seat.localToWorldMatrix;
            var fits = new PedDriverRoster.SeatFit[roster.Count];
            var cache = new Dictionary<Mesh, PedDriverRoster.SeatFit>();
            float worstHead = float.PositiveInfinity, worstFoot = float.PositiveInfinity, maxRecline = 0f, maxDrop = 0f;
            int failed = 0;
            var poses = new int[PedDriverLegPoseBaker.AnkleDrops.Length + 1];
            for (int i = 0; i < roster.Count; i++)
            {
                PedDriverRoster.Entry e = roster.Get(i);
                if (e == null || e.seatedMesh == null) continue;
                Mesh key = e.legPoseMeshes != null && e.legPoseMeshes.Length > 0 && e.legPoseMeshes[0] != null ? e.legPoseMeshes[0] : e.seatedMesh;
                if (!cache.TryGetValue(key, out PedDriverRoster.SeatFit fit))
                {
                    fit = BestDriverFit(e, probe, seatToRoot, hips, cabinFloor, open, out float headGap, out float footGap, out bool ok);
                    cache[key] = fit;
                    worstHead = Mathf.Min(worstHead, headGap);
                    worstFoot = Mathf.Min(worstFoot, footGap);
                    if (!ok) failed++;
                }
                fits[i] = fit;
                poses[Mathf.Clamp(fit.legPose, 0, poses.Length - 1)]++;
                maxRecline = Mathf.Max(maxRecline, Mathf.Abs(fit.recline));
                maxDrop = Mathf.Max(maxDrop, Mathf.Abs(fit.drop));
            }
            log?.AppendLine($"    {label}: drivers' leg poses [{string.Join(",", poses)}], recline up to {maxRecline:F0} deg{(open ? " (open top)" : "")}, seat moved up to {maxDrop:F2} m, " +
                            $"worst head gap {worstHead:F2} m, worst foot gap {worstFoot:F2} m{(failed > 0 ? $", {failed} BODY TYPES DO NOT FIT" : "")}");
            return fits;
        }

        private static PedDriverRoster.SeatFit BestDriverFit(PedDriverRoster.Entry e, CabinProbe probe, Matrix4x4 seatToRoot, Vector3 seatHips, float cabinFloor, bool open,
            out float bestHead, out float bestFoot, out bool ok)
        {
            float hipsY = seatHips.y;
            var best = default(PedDriverRoster.SeatFit);
            float bestScore = float.PositiveInfinity;
            bestHead = bestFoot = float.NegativeInfinity;
            var fallback = default(PedDriverRoster.SeatFit);
            float fallbackScore = float.PositiveInfinity, fallbackHead = 0f, fallbackFoot = 0f;
            int poseCount = 1 + (e.legPoseMeshes != null ? e.legPoseMeshes.Length : 0);
            for (int pose = 0; pose < poseCount; pose++)
            {
                Mesh mesh = pose == 0 ? e.seatedMesh : e.legPoseMeshes[pose - 1];
                if (mesh == null) continue;
                SplitDriver(mesh, e, out List<Vector3> head, out List<Vector3> feet, out List<Vector3> seatPart, out List<Vector3> torso);
                // Negative: leaned forward, for a backrest more upright than the baked lean.
                for (float recline = -MaxSeatLeanForward; recline <= MaxSeatRecline + 0.01f; recline += 2f)
                    for (float drop = -0.04f; drop <= 0.10f + 1e-4f; drop += 0.02f)
                    {
                        var fit = new PedDriverRoster.SeatFit { drop = drop, recline = recline, legPose = pose };
                        PedDriverRoster.GetSeatedPose(e.seatedHips, fit, out Vector3 position, out Quaternion rotation);
                        Matrix4x4 m = seatToRoot * Matrix4x4.TRS(position, rotation, Vector3.one);
                        float headGap = float.PositiveInfinity;
                        if (!open) foreach (Vector3 v in head)
                        {
                            Vector3 p = m.MultiplyPoint3x4(v);
                            headGap = Mathf.Min(headGap, probe.Vertical.LiningAbove(p.x, p.z, hipsY + 0.35f) - p.y);
                        }
                        // Feet: never under the floor (the surface under them below the seat).
                        float footGap = float.PositiveInfinity;
                        foreach (Vector3 v in feet)
                        {
                            Vector3 p = m.MultiplyPoint3x4(v);
                            float floor = probe.Vertical.HighestBelow(p.x, p.z, hipsY - 0.12f);
                            if (float.IsNegativeInfinity(floor)) floor = cabinFloor;
                            footGap = Mathf.Min(footGap, p.y - floor);
                        }
                        if (float.IsPositiveInfinity(footGap)) footGap = 0f;
                        // Pelvis: on the cushion, at most a few cm into it, not floating over it.
                        float sink = float.NegativeInfinity;
                        foreach (Vector3 v in seatPart)
                        {
                            Vector3 p = m.MultiplyPoint3x4(v);
                            float under = probe.Vertical.HighestBelow(p.x, p.z, hipsY + 0.05f);
                            if (!float.IsNegativeInfinity(under)) sink = Mathf.Max(sink, under - p.y);
                        }
                        if (float.IsNegativeInfinity(sink)) sink = 0f;
                        // Back: not into the backrest (the first surface behind the pelvis).
                        float backInto = 0f;
                        foreach (Vector3 v in torso)
                        {
                            Vector3 p = m.MultiplyPoint3x4(v);
                            float back = probe.Along.HighestBelow(p.x, p.y, seatHips.z);
                            if (!float.IsNegativeInfinity(back) && back - p.z < 0.3f) backInto = Mathf.Max(backInto, back - p.z);
                        }
                        float score = Mathf.Max(0f, footGap - FootFloat) * 2f + Mathf.Abs(recline) * 0.01f + Mathf.Abs(drop) * 2f +
                                      Mathf.Max(0f, sink - SeatSink) * 3f + Mathf.Max(0f, -sink - 0.02f) * 3f + Mathf.Max(0f, backInto - 0.02f) * 3f;
                        bool valid = headGap >= NewRoofClearance && footGap >= -0.005f && sink <= 0.05f && backInto <= MaxBackInto;
                        if (valid && score < bestScore) { bestScore = score; best = fit; bestHead = headGap; bestFoot = footGap; }
                        // Without a fit: the head and feet first (seen from outside), then the cushion, then the backrest.
                        float miss = Mathf.Max(0f, NewRoofClearance - headGap) * 10f + Mathf.Max(0f, -footGap) * 10f + Mathf.Max(0f, sink - 0.05f) * 3f +
                                     Mathf.Max(0f, backInto - MaxBackInto) * 1f + score * 0.1f;   // a head through the roof shows, a back in the backrest hardly
                        if (miss < fallbackScore) { fallbackScore = miss; fallback = fit; fallbackHead = headGap; fallbackFoot = footGap; }
                    }
            }
            ok = !float.IsPositiveInfinity(bestScore);
            if (!ok) { best = fallback; bestHead = fallbackHead; bestFoot = fallbackFoot; }
            return best;
        }

        private static readonly Dictionary<Mesh, (List<Vector3> head, List<Vector3> feet, List<Vector3> seat, List<Vector3> torso)> driverParts =
            new Dictionary<Mesh, (List<Vector3>, List<Vector3>, List<Vector3>, List<Vector3>)>();

        // Seat-space points of a seated mesh: the top of the head, the shins and feet, the seat bones and thighs, the torso's middle
        // (no arms) (thinned).
        private static void SplitDriver(Mesh mesh, PedDriverRoster.Entry e, out List<Vector3> head, out List<Vector3> feet, out List<Vector3> seatPart,
            out List<Vector3> torso)
        {
            if (driverParts.TryGetValue(mesh, out var parts)) { head = parts.head; feet = parts.feet; seatPart = parts.seat; torso = parts.torso; return; }
            head = new List<Vector3>(); feet = new List<Vector3>(); seatPart = new List<Vector3>(); torso = new List<Vector3>();
            Vector3[] v = mesh.vertices;
            float top = float.NegativeInfinity;
            foreach (Vector3 p in v) if ((p - e.seatedHeadCenter).sqrMagnitude < 0.09f) top = Mathf.Max(top, p.y);
            Vector3 hips = e.seatedHips;
            for (int i = 0; i < v.Length; i++)
            {
                Vector3 p = v[i];
                if (p.y > top - HeadCap && (p - e.seatedHeadCenter).sqrMagnitude < 0.09f) head.Add(p);
                else if (p.y < hips.y - 0.1f && p.z > hips.z + 0.25f) { if (i % 5 == 0) feet.Add(p); }   // shins and feet
                else if (p.y < hips.y && p.z < hips.z + 0.2f && p.z > hips.z - 0.08f && Mathf.Abs(p.x - hips.x) < 0.15f && i % 3 == 0) seatPart.Add(p);
                else if (p.y > hips.y + 0.08f && p.y < top - 0.25f && p.z < hips.z && Mathf.Abs(p.x - hips.x) < 0.12f && i % 6 == 0) torso.Add(p);
            }
            driverParts[mesh] = (head, feet, seatPart, torso);
        }

        /// <summary>
        /// Writes the new-model fits on a built car's prefabs (the drivable twin's seat is the traffic car's): the traffic car's
        /// driver, the taken-over driver on the drivable car. Called after PedDriverBuilder.RepatchPrefabs (which only fits heads).
        /// </summary>
        private static string FitNewModelDrivers(CarDef def, string drivablePath, string trafficPath)
        {
            var roster = AssetDatabase.LoadAssetAtPath<PedDriverRoster>(RosterAssetPath);
            if (roster == null || roster.Count == 0) return "no roster";
            if (!PedDriverLegPoseBaker.IsBaked(roster)) Debug.Log(PedDriverLegPoseBaker.Bake());
            var sb = new StringBuilder();
            PedDriverRoster.SeatFit[] fits = null;
            GameObject drivable = PrefabUtility.LoadPrefabContents(drivablePath);
            try
            {
                Transform rt = drivable.transform;
                fits = ComputeNewModelFits(rt, rt.Find("Model"), rt.Find("DriverSeat"), roster, sb, "seat");
                var driver = drivable.GetComponent<TrafficVehicleDriver>();
                if (driver != null) driver.EditorSetDriverFits(fits);
                PrefabUtility.SaveAsPrefabAsset(drivable, drivablePath);
            }
            finally { PrefabUtility.UnloadPrefabContents(drivable); }
            GameObject traffic = PrefabUtility.LoadPrefabContents(trafficPath);
            try
            {
                var adapter = traffic.GetComponent<TrafficVehicleAdapter>();
                if (adapter != null) adapter.EditorSetDriverRoster(roster, fits);
                PrefabUtility.SaveAsPrefabAsset(traffic, trafficPath);
            }
            finally { PrefabUtility.UnloadPrefabContents(traffic); }
            return sb.ToString().TrimEnd();
        }
    }
}
