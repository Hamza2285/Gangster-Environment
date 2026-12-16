using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace OpenworldCrime.EditorTools
{
    /// <summary>
    /// In low cars the car builder drops the driver's seat until his head clears the roof, but the steering wheel stays where the
    /// model has it: in the GT Racer (the opening mission's car), Car3 and the hypercars it ended up level with his chin, his
    /// hands raised to his face to hold it. This lowers each such wheel (its RCC pivot) until it sits as far below the seated
    /// figure's head as in the cars that fit (<see cref="HeadAboveWheel"/>), then fits the figure's hands back onto its rim
    /// (the same two-bone IK as the builder; the player's seated look copies the figure's pose).
    /// Menu Tools > OpenworldCrime > Vehicles > Fit Steering Wheels To Seats (re-runnable: fitted cars are left alone).
    /// </summary>
    public static class SteeringWheelSeatFit
    {
        private const string DrivableFolder = "Assets/_Project/Prefabs/Vehicles/Drivable";
        // Head bone above the wheel centre in the cars where the wheel sits right (Car2, Saloon, Taxi: 0.21-0.24 m).
        private const float HeadAboveWheel = 0.21f;
        private const float MinDrop = 0.02f;

        [MenuItem("Tools/OpenworldCrime/Vehicles/Fit Steering Wheels To Seats")]
        public static void Menu() => Debug.Log(FitAll());

        public static string FitAll()
        {
            var log = new StringBuilder("[SteeringWheelSeatFit]\n");
            foreach (string guid in AssetDatabase.FindAssets("t:Prefab Drivable_", new[] { DrivableFolder }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                GameObject root = PrefabUtility.LoadPrefabContents(path);
                try
                {
                    string note = Fit(root.transform);
                    if (note == null) continue;
                    PrefabUtility.SaveAsPrefabAsset(root, path);
                    log.AppendLine($"  {root.name}: {note}");
                }
                finally { PrefabUtility.UnloadPrefabContents(root); }
            }
            return log.ToString();
        }

        /// <summary>Lowers the wheel and refits the hands; null when the car has no wheel / figure or already fits.</summary>
        public static string Fit(Transform root)
        {
            Transform pivot = null, figure = null;
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
            {
                if (t.name == "SteeringWheelPivot") pivot = t;
                else if (t.name == "CarPlayer" && t.parent != null && t.parent.name == "DriverSeat") figure = t;
            }
            if (pivot == null || figure == null) return null;
            Dictionary<string, Transform> bones = Bones(figure);
            Transform head = Bone(bones, "Head");
            Renderer wheel = pivot.GetComponentInChildren<Renderer>(true);
            if (head == null || wheel == null) return null;

            Vector3 centre = root.InverseTransformPoint(wheel.bounds.center);
            float headAbove = root.InverseTransformPoint(head.position).y - centre.y;
            float drop = HeadAboveWheel - headAbove;
            if (drop < MinDrop) return null;

            pivot.position -= root.up * drop;
            Vector3 rim = wheel.bounds.center;
            foreach (int side in new[] { -1, 1 })
            {
                string sd = side < 0 ? "Left" : "Right";
                Vector3 target = rim + root.right * (0.17f * side) + root.up * 0.04f - root.forward * 0.04f;
                TwoBoneIK(Bone(bones, sd + "Arm"), Bone(bones, sd + "ForeArm"), Bone(bones, sd + "Hand"), target,
                    root.right * (0.6f * side) - root.up * 0.8f);
            }
            return $"wheel lowered {drop:F2} m (head was {headAbove:F2} m above it), hands refitted";
        }

        private static Transform Bone(Dictionary<string, Transform> bones, string name) =>
            bones.TryGetValue("mixamorig:" + name, out Transform t) ? t : null;

        private static Dictionary<string, Transform> Bones(Transform rig)
        {
            var bones = new Dictionary<string, Transform>();
            foreach (Transform t in rig.GetComponentsInChildren<Transform>(true)) if (!bones.ContainsKey(t.name)) bones[t.name] = t;
            return bones;
        }

        // As FinalCarBuilder.TwoBoneIK.
        private static void TwoBoneIK(Transform a, Transform b, Transform c, Vector3 target, Vector3 pole)
        {
            if (a == null || b == null || c == null) return;
            float l1 = Vector3.Distance(a.position, b.position), l2 = Vector3.Distance(b.position, c.position);
            Vector3 toTarget = target - a.position;
            float d = Mathf.Clamp(toTarget.magnitude, 0.01f, (l1 + l2) * 0.999f);
            Vector3 dir = toTarget.normalized;
            float cosA = Mathf.Clamp((l1 * l1 + d * d - l2 * l2) / (2f * l1 * d), -1f, 1f);
            float angA = Mathf.Acos(cosA);
            Vector3 bend = Vector3.ProjectOnPlane(pole, dir);
            if (bend.sqrMagnitude < 1e-6f) bend = Vector3.ProjectOnPlane(Vector3.forward, dir);
            bend.Normalize();
            Vector3 jointWanted = a.position + dir * (Mathf.Cos(angA) * l1) + bend * (Mathf.Sin(angA) * l1);
            a.rotation = Quaternion.FromToRotation(b.position - a.position, jointWanted - a.position) * a.rotation;
            Vector3 endWanted = a.position + dir * d;
            b.rotation = Quaternion.FromToRotation(c.position - b.position, endWanted - b.position) * b.rotation;
        }
    }
}
