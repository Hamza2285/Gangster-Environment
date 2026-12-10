using System.Collections.Generic;
using UnityEngine;

namespace OpenworldCrime.Environment
{
    /// <summary>
    /// Keeps roads clear of stray invisible colliders. The city's props collide through exact collider copies under the
    /// "Environment Colliders" root; where a prop was later removed from a road its copy stayed behind as an invisible wall (a beach
    /// boulder on the airport causeway at (-372, -135)). On start every such copy overlapping a Clear Zone is switched off
    /// (only colliders under the root and without a renderer of their own; vehicles, the road and visible props are never touched).
    /// Added at scene load by GameplayRuntimeAddons; one per scene, not a Singleton. Removing the stray objects from the scene
    /// makes this a no-op.
    /// </summary>
    [DisallowMultipleComponent]
    public class RoadBlockerClearance : MonoBehaviour
    {
        [Tooltip("Root of the invisible exact collider copies of the city props.")]
        [SerializeField] private string colliderRootName = "Environment Colliders";
        [Tooltip("World boxes that must stay drivable: the road surface plus a car's height.")]
        [SerializeField] private Bounds[] clearZones =
        {
            // Airport causeway: coast road to the airport gate, the 12 m road only (the palms beside it keep their trunks).
            new Bounds(new Vector3(-428f, 29.6f, -134f), new Vector3(196f, 3f, 12f)),
        };

        private static readonly Collider[] hits = new Collider[64];

        /// <summary>Colliders switched off (QA).</summary>
        public List<Collider> Cleared { get; } = new List<Collider>();

        private void Start()
        {
            GameObject root = GameObject.Find(colliderRootName);
            if (root == null) return;
            Transform rootTransform = root.transform;
            foreach (Bounds zone in clearZones)
            {
                int count = Physics.OverlapBoxNonAlloc(zone.center, zone.extents, hits, Quaternion.identity, ~0, QueryTriggerInteraction.Ignore);
                for (int i = 0; i < count; i++)
                {
                    Collider stray = hits[i];
                    if (!stray.transform.IsChildOf(rootTransform) || stray.GetComponent<Renderer>() != null) continue;
                    stray.enabled = false;
                    Cleared.Add(stray);
                    Debug.LogWarning($"[{nameof(RoadBlockerClearance)}] Invisible collider '{stray.name}' at {stray.bounds.center} blocked the road; " +
                                     "switched off for this session. Delete it from the scene to make this permanent.", stray);
                }
            }
        }
    }
}
