using UnityEngine;
using UnityEngine.Rendering;

namespace OpenworldCrime.Interiors
{
    /// <summary>
    /// Moves the parachute towers' street doors that were built on a back alley / parking side (<see cref="RooftopStreetDoors"/>)
    /// to the tower's road-facing east wall, once when the scene starts. The whole "Street Door" group moves: frame and doors, sign,
    /// the "Go to Roof" trigger with its entry marker, and "Street Arrival" (the roof's "Go Down" destination, so coming down lands
    /// at the new door too). The door's meshes are static-batched (their geometry cannot move): they are hidden and drawn again
    /// by plain copies (same mesh primitive, materials and transform) under the moved group.
    /// Run-time patch for the saved scene: re-running Tools > OpenworldCrime > Rooftops > Build Rooftop Access builds the doors
    /// in the new place, after which this finds nothing to move. Added at run time by
    /// <see cref="OpenworldCrime.Gameplay.GameplayRuntimeAddons"/>; not a Singleton, no Update.
    /// </summary>
    [DisallowMultipleComponent]
    public class RooftopStreetDoorRelocator : MonoBehaviour
    {
        private const string AccessRootName = "Rooftop Access";
        private const string GroupPrefix = "Rooftop Access - ";
        private const string TowerParentPath = "env/Building 01";

        [Tooltip("A door already this close (m) to its road-side spot is left where it is.")]
        [SerializeField, Min(0.05f)] private float alreadyThereDistance = 0.5f;

        private static Mesh cubeMesh, quadMesh;

        public int MovedCount { get; private set; }

        private void Start()
        {
            GameObject access = FindRoot(AccessRootName);
            GameObject towers = GameObject.Find(TowerParentPath);
            if (access == null || towers == null) return; // no rooftop access in this scene
            foreach (Transform group in access.transform)
            {
                if (!group.name.StartsWith(GroupPrefix)) continue;
                string towerName = group.name.Substring(GroupPrefix.Length);
                if (!RooftopStreetDoors.UsesEastDoor(towerName)) continue;
                Transform tower = towers.transform.Find(towerName);
                Transform street = group.Find("Street Door");
                if (tower == null || street == null)
                {
                    Debug.LogWarning($"[{nameof(RooftopStreetDoorRelocator)}] '{group.name}': tower or Street Door missing, not moved.", this);
                    continue;
                }
                RooftopStreetDoors.EastDoor(tower, out Vector3 wall, out Vector3 facing);
                float groundY = RooftopStreetDoors.GroundY(wall + facing * 1.6f, tower.position.y);
                var target = new Vector3(wall.x, groundY, wall.z);
                if (Vector3.Distance(street.position, target) < alreadyThereDistance) continue;
                RedrawStaticMeshes(street);
                street.SetPositionAndRotation(target, Quaternion.LookRotation(facing));
                MovedCount++;
            }
        }

        private static GameObject FindRoot(string rootName)
        {
            foreach (GameObject root in UnityEngine.SceneManagement.SceneManager.GetActiveScene().GetRootGameObjects())
                if (root.name == rootName) return root;
            return null;
        }

        // Static-batched renderers stay where they were baked: each one is hidden and a movable copy takes its place.
        private static void RedrawStaticMeshes(Transform street)
        {
            foreach (MeshRenderer r in street.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (!r.isPartOfStaticBatch || r.GetComponentInParent<EntryMarker>(true) != null) continue;
                var copy = new GameObject(r.name);
                copy.layer = r.gameObject.layer;
                copy.transform.SetParent(r.transform.parent, false);
                copy.transform.localPosition = r.transform.localPosition;
                copy.transform.localRotation = r.transform.localRotation;
                copy.transform.localScale = r.transform.localScale;
                copy.AddComponent<MeshFilter>().sharedMesh = r.name == "Sign" ? Quad() : Cube(); // the builder's primitives
                var renderer = copy.AddComponent<MeshRenderer>();
                renderer.sharedMaterials = r.sharedMaterials;
                renderer.shadowCastingMode = r.shadowCastingMode;
                renderer.receiveShadows = r.receiveShadows;
                renderer.lightProbeUsage = LightProbeUsage.BlendProbes; // the baked lightmap is for the old spot
                renderer.reflectionProbeUsage = r.reflectionProbeUsage;
                copy.SetActive(r.gameObject.activeSelf);
                r.enabled = false;
            }
        }

        private static Mesh Cube() => cubeMesh != null ? cubeMesh : (cubeMesh = PrimitiveMesh(PrimitiveType.Cube));
        private static Mesh Quad() => quadMesh != null ? quadMesh : (quadMesh = PrimitiveMesh(PrimitiveType.Quad));

        private static Mesh PrimitiveMesh(PrimitiveType type)
        {
            GameObject temp = GameObject.CreatePrimitive(type);
            temp.SetActive(false);
            Mesh mesh = temp.GetComponent<MeshFilter>().sharedMesh;
            Destroy(temp);
            return mesh;
        }
    }
}
