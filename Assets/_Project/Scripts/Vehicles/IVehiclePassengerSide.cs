using System.Collections.Generic;
using UnityEngine;

namespace OpenworldCrime.Vehicles
{
    /// <summary>
    /// A car the player can also get into from the passenger side (he opens the passenger door and slides over to the wheel).
    /// The player picks the nearer side when he commits; the driver side (<see cref="IVehicleInteractionTarget.GetEnterPoint"/>)
    /// stays the default. Bikes, the helicopter and the plane do not implement it.
    /// </summary>
    public interface IVehiclePassengerSide
    {
        /// <summary>Where the character stands, facing the car, at the passenger door. Null = no passenger-side entry.</summary>
        Transform GetPassengerEnterPoint();
        /// <summary>The passenger door, opened and closed around the slide-over. May be null (no animated door).</summary>
        VehicleDoor GetPassengerDoor();
    }

    /// <summary>
    /// Builds the passenger side of a car at runtime as the mirror image (across the car's centre line, local X = 0) of its
    /// driver side, so no prefab needs extra setup: the enter point, and a hinge for the passenger door pieces (every renderer
    /// mirroring one under the driver door hinge: panel, glass, handles, mirrors) with a <see cref="VehicleDoor"/> swinging the
    /// other way. One-off work per car instance.
    /// </summary>
    public static class VehiclePassengerSide
    {
        // How far (m) a passenger door piece's bounds centre may be from the exact mirror of its driver door counterpart ...
        private const float PieceCentreTolerance = 0.08f;
        // ... and how much (m, plus a share of its size) its bounds size may differ.
        private const float PieceSizeTolerance = 0.06f;
        private const float PieceSizeShare = 0.15f;

        /// <summary>A new child of <paramref name="root"/> at the mirror image of <paramref name="source"/>.</summary>
        public static Transform CreateMirroredPoint(Transform root, Transform source, string name)
        {
            if (root == null || source == null) return null;
            var point = new GameObject(name).transform;
            point.SetParent(root, false);
            point.localPosition = Mirror(root.InverseTransformPoint(source.position));
            point.localRotation = Quaternion.LookRotation(Mirror(root.InverseTransformDirection(source.forward)),
                Mirror(root.InverseTransformDirection(source.up)));
            return point;
        }

        /// <summary>A world position mirrored across the car's centre line (e.g. the passenger seat from the driver seat).</summary>
        public static Vector3 MirrorPoint(Transform root, Vector3 worldPosition) =>
            root.TransformPoint(Mirror(root.InverseTransformPoint(worldPosition)));

        /// <summary>
        /// Hinges the passenger door pieces like the driver door and returns its door, or null when the passenger door panel
        /// (the mirror of the driver door's first renderer) is not found or is a separate physics part. Every other renderer
        /// under the driver hinge (glass, lettering, handle, mirror) brings its mirror-image counterpart along when there is one.
        /// </summary>
        public static VehicleDoor CreateMirroredDoor(Transform root, VehicleDoor driverDoor)
        {
            if (root == null || driverDoor == null) return null;
            Renderer[] driverPieces = driverDoor.GetComponentsInChildren<Renderer>(true);
            if (driverPieces.Length == 0) return null;
            Rigidbody rootBody = root.GetComponent<Rigidbody>();
            Renderer[] candidates = root.GetComponentsInChildren<Renderer>(true);
            var pieces = new List<Renderer>(driverPieces.Length);
            foreach (Renderer driverPiece in driverPieces)
            {
                Renderer match = FindMirroredPiece(root, rootBody, driverDoor.transform, driverPiece, candidates, pieces);
                if (match != null) pieces.Add(match);
                else if (pieces.Count == 0) return null; // no passenger door panel: no passenger door
            }

            // Built inactive so the door's Awake reads the mirrored settings (and the closed pose) once they are in place.
            Renderer panel = pieces[0];
            var hingeObject = new GameObject("PassengerDoorHinge");
            hingeObject.SetActive(false);
            Transform hinge = hingeObject.transform;
            hinge.SetParent(panel.transform.parent, false);
            hingeObject.layer = panel.gameObject.layer;
            hinge.position = root.TransformPoint(Mirror(root.InverseTransformPoint(driverDoor.transform.position)));
            hinge.rotation = root.rotation * Quaternion.LookRotation(Mirror(root.InverseTransformDirection(driverDoor.transform.forward)),
                Mirror(root.InverseTransformDirection(driverDoor.transform.up)));
            Transform handle = null;
            if (driverDoor.Handle != null)
            {
                handle = CreateMirroredPoint(root, driverDoor.Handle, "Handle");
                handle.SetParent(hinge, true);
            }
            // The panel first (the door measures its swing from its first mesh); a piece under another piece moves with it.
            foreach (Renderer piece in pieces)
            {
                if (!IsUnderAnother(piece, pieces)) piece.transform.SetParent(hinge, true);
            }
            VehicleDoor door = hingeObject.AddComponent<VehicleDoor>();
            door.CopyMirroredFrom(driverDoor, handle);
            hingeObject.SetActive(true);
            return door;
        }

        // The renderer whose bounds (in car space) are the mirror image of the driver piece's: same size, mirrored centre.
        private static Renderer FindMirroredPiece(Transform root, Rigidbody rootBody, Transform driverHinge, Renderer driverPiece,
            Renderer[] candidates, List<Renderer> taken)
        {
            Bounds wanted = GetRootBounds(root, driverPiece);
            if (wanted.size.sqrMagnitude < 0.0001f) return null; // e.g. an empty decal: nothing to match
            wanted.center = Mirror(wanted.center);
            float sizeTolerance = PieceSizeTolerance + wanted.size.magnitude * PieceSizeShare;

            Renderer best = null;
            float bestScore = float.MaxValue;
            foreach (Renderer candidate in candidates)
            {
                Transform t = candidate.transform;
                if (t == root || t.IsChildOf(driverHinge) || driverHinge.IsChildOf(t) || taken.Contains(candidate)) continue;
                if (candidate.GetComponentInParent<Rigidbody>() != rootBody) continue; // a detachable physics door: left alone
                Bounds bounds = GetRootBounds(root, candidate);
                float centreGap = Vector3.Distance(bounds.center, wanted.center);
                float sizeGap = (bounds.size - wanted.size).magnitude;
                if (centreGap > PieceCentreTolerance || sizeGap > sizeTolerance) continue;
                float score = centreGap + sizeGap;
                if (score < bestScore) { bestScore = score; best = candidate; }
            }
            return best;
        }

        // Axis-aligned bounds of a renderer's mesh in the car's local space (independent of how the car is turned in the world).
        private static Bounds GetRootBounds(Transform root, Renderer renderer)
        {
            Bounds local = renderer.localBounds;
            Transform t = renderer.transform;
            Vector3 min = Vector3.one * float.MaxValue;
            Vector3 max = Vector3.one * float.MinValue;
            for (int i = 0; i < 8; i++)
            {
                Vector3 corner = local.center + Vector3.Scale(local.extents,
                    new Vector3((i & 1) == 0 ? -1f : 1f, (i & 2) == 0 ? -1f : 1f, (i & 4) == 0 ? -1f : 1f));
                Vector3 p = root.InverseTransformPoint(t.TransformPoint(corner));
                min = Vector3.Min(min, p);
                max = Vector3.Max(max, p);
            }
            var bounds = new Bounds();
            bounds.SetMinMax(min, max);
            return bounds;
        }

        private static bool IsUnderAnother(Renderer piece, List<Renderer> pieces)
        {
            foreach (Renderer other in pieces)
            {
                if (other != piece && piece.transform != other.transform && piece.transform.IsChildOf(other.transform)) return true;
            }
            return false;
        }

        private static Vector3 Mirror(Vector3 v) => new Vector3(-v.x, v.y, v.z);
    }
}
