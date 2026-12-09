using System;
using UnityEngine;
using UnityEngine.AI;

namespace OpenworldCrime.Police
{
    /// <summary>
    /// Places off the road network that the police still follow the player into (the airport island and its causeway): for each
    /// area a box and the drive in from the road network (<see cref="PoliceCarAreaAccess"/> takes the cruisers along it), plus the
    /// extra NavMesh the officers on foot need there and the NavMesh links that join it to the city's (loaded by
    /// <see cref="PoliceFieldRules"/>). Configuration only - nothing here changes at run time. Loaded from Resources.
    /// </summary>
    [CreateAssetMenu(menuName = "OpenworldCrime/Police/Access Areas", fileName = ResourceName)]
    public class PoliceAccessAreas : ScriptableObject
    {
        public const string ResourceName = "PoliceAccessAreas";

        [Serializable]
        public class Area
        {
            public string name;
            [Tooltip("The suspect (or his last known position) inside this box: cruisers drive in along the Entry Route.")]
            public Bounds bounds;
            [Tooltip("World points from the road network to inside the area (first point on / beside a traffic lane).")]
            public Vector3[] entryRoute = new Vector3[0];

            public bool Contains(Vector3 point)
            {
                Vector3 min = bounds.min, max = bounds.max;
                return point.x >= min.x && point.x <= max.x && point.z >= min.z && point.z <= max.z && point.y >= min.y && point.y <= max.y;
            }
        }

        [Serializable]
        public class Link
        {
            public Vector3 start;
            public Vector3 end;
            [Min(0f)] public float width = 8f;
        }

        [Header("Cruisers")]
        [SerializeField] private Area[] areas = new Area[0];
        [Tooltip("A cruiser this close (m) to an entry route joins it where it is instead of driving to its start.")]
        [SerializeField, Min(2f)] private float joinDistance = 22f;
        [Tooltip("Closer than this (m) to the suspect the cruiser is left to its own driving (straight approach, deploying).")]
        [SerializeField, Min(5f)] private float arriveDistance = 25f;
        [Tooltip("Seconds between checks per cruiser.")]
        [SerializeField, Min(0.05f)] private float checkInterval = 0.3f;

        [Header("Officers on foot")]
        [Tooltip("Extra NavMesh for the areas (baked by Tools > OpenworldCrime > Police > Bake Access Area NavMesh).")]
        [SerializeField] private NavMeshData[] extraNavMeshes = new NavMeshData[0];
        [Tooltip("Links joining the extra NavMesh to the city's panic NavMesh (its edge does not meet it).")]
        [SerializeField] private Link[] navMeshLinks = new Link[0];

        public float JoinDistance => joinDistance;
        public float ArriveDistance => arriveDistance;
        public float CheckInterval => checkInterval;
        public NavMeshData[] ExtraNavMeshes => extraNavMeshes;
        public Link[] NavMeshLinks => navMeshLinks;

        /// <summary>The area holding <paramref name="point"/>, or null.</summary>
        public Area Find(Vector3 point)
        {
            for (int i = 0; i < areas.Length; i++)
                if (areas[i] != null && areas[i].entryRoute != null && areas[i].entryRoute.Length > 0 && areas[i].Contains(point)) return areas[i];
            return null;
        }

        public static PoliceAccessAreas Load() => Resources.Load<PoliceAccessAreas>(ResourceName);

#if UNITY_EDITOR
        public void EditorSetup(Area[] newAreas, NavMeshData[] navMeshes, Link[] links)
        {
            areas = newAreas;
            extraNavMeshes = navMeshes;
            navMeshLinks = links;
        }
#endif
    }
}
