using System.Collections.Generic;
using OpenworldCrime.Police;
using UnityEditor;
using UnityEngine;
using UnityEngine.AI;
using NavMeshBuilder = UnityEngine.AI.NavMeshBuilder;

namespace OpenworldCrime.EditorTools
{
    /// <summary>
    /// Sets up the police access to the airport (menu Tools > OpenworldCrime > Police > Build Airport Access; re-runnable, asset
    /// changes only, the open scene is read, never changed):
    /// - bakes the airport + causeway NavMesh (the city's panic NavMesh was baked before the airport existed and ends on the
    ///   beach at x = -383) from the colliders under "Airport" and "Environment Colliders" - vehicles left out, and the stray
    ///   boulder collider on the causeway (switched off in play by RoadBlockerClearance) too;
    /// - writes Resources/PoliceAccessAreas: the three areas (causeway, landside, airside) with their drive in from the coast
    ///   road, the NavMesh and the link joining it to the panic NavMesh across the beach edge.
    /// Agent settings match the panic NavMesh bake (PedestrianVariantBuilder) so officers use both alike.
    /// </summary>
    public static class PoliceAccessAreasBuilder
    {
        private const string NavMeshPath = "Assets/_Project/Data/Police/AirportNavMesh.asset";
        private const string AreasPath = "Assets/_Project/Resources/" + PoliceAccessAreas.ResourceName + ".asset";
        private static readonly string[] SourceRoots = { "Airport", "Environment Colliders" };

        private const float GroundY = 27.8f;
        private const float RoadZ = -134f;
        // The panic NavMesh covers the causeway road up to here; the airport bake starts just past it and a link joins the two.
        private const float PanicEdgeX = -382f;
        private static readonly Bounds BakeBounds = MinMax(-770f, -384.5f, 15f, 75f, -532f, 262f);
        // Same road box as RoadBlockerClearance's default zone: invisible strays in it are not baked.
        private static readonly Bounds CausewayRoad = new Bounds(new Vector3(-428f, 29.6f, RoadZ), new Vector3(196f, 3f, 12f));

        [MenuItem("Tools/OpenworldCrime/Police/Build Airport Access")]
        public static void BuildMenu() => Debug.Log(Build());

        public static string Build()
        {
            NavMeshData navMesh = BakeNavMesh(out string bakeReport);
            if (navMesh == null) return bakeReport;

            Vector3 P(float x, float z) => new Vector3(x, GroundY, z);
            // Coast road (lanes at x = -322 / -316) onto the causeway, through it, then landside or through the gate airside.
            Vector3[] causeway = { P(-326f, RoadZ), P(-345f, RoadZ) };
            Vector3[] landside = { P(-326f, RoadZ), P(-380f, RoadZ), P(-468f, RoadZ), P(-495f, RoadZ) };
            Vector3[] airside = { P(-326f, RoadZ), P(-380f, RoadZ), P(-468f, RoadZ), P(-519f, RoadZ), P(-545f, RoadZ) };
            var areas = new[]
            {
                new PoliceAccessAreas.Area { name = "Airport Causeway", bounds = MinMax(-466f, -336f, 15f, 75f, -142f, -126f), entryRoute = causeway },
                new PoliceAccessAreas.Area { name = "Airport Landside", bounds = MinMax(-519f, -466f, 15f, 75f, -532f, 262f), entryRoute = landside },
                new PoliceAccessAreas.Area { name = "Airport Airside", bounds = MinMax(-770f, -519f, 15f, 75f, -532f, 262f), entryRoute = airside },
            };
            var links = new[]
            {
                new PoliceAccessAreas.Link { start = P(PanicEdgeX + 3f, RoadZ), end = P(BakeBounds.max.x - 3f, RoadZ), width = 10f },
            };

            var config = AssetDatabase.LoadAssetAtPath<PoliceAccessAreas>(AreasPath);
            if (config == null)
            {
                config = ScriptableObject.CreateInstance<PoliceAccessAreas>();
                AssetDatabase.CreateAsset(config, AreasPath);
            }
            config.EditorSetup(areas, new[] { navMesh }, links);
            EditorUtility.SetDirty(config);
            AssetDatabase.SaveAssets();
            return bakeReport + " Areas written to " + AreasPath + ".";
        }

        private static NavMeshData BakeNavMesh(out string report)
        {
            var sources = new List<NavMeshBuildSource>();
            var markups = new List<NavMeshBuildMarkup>();
            int vehicleLayer = LayerMask.NameToLayer("Vehicle");
            int mask = vehicleLayer >= 0 ? ~(1 << vehicleLayer) : ~0;
            Transform clearRoot = null;
            foreach (string rootName in SourceRoots)
            {
                GameObject root = GameObject.Find(rootName);
                if (root == null) continue;
                if (rootName == "Environment Colliders") clearRoot = root.transform;
                var part = new List<NavMeshBuildSource>();
                NavMeshBuilder.CollectSources(root.transform, mask, NavMeshCollectGeometry.PhysicsColliders, 0, markups, part);
                foreach (NavMeshBuildSource source in part)
                {
                    if (source.component is Collider collider)
                    {
                        if (!collider.bounds.Intersects(BakeBounds)) continue;
                        if (collider.isTrigger) continue;
                        if (clearRoot != null && collider.transform.IsChildOf(clearRoot) && collider.bounds.Intersects(CausewayRoad)
                            && collider.GetComponent<Renderer>() == null) continue;
                    }
                    sources.Add(source);
                }
            }
            if (sources.Count == 0)
            {
                report = "[PoliceAccessAreasBuilder] No colliders under " + string.Join(", ", SourceRoots) + " in the open scene.";
                return null;
            }

            NavMeshBuildSettings settings = NavMesh.GetSettingsByID(0);
            settings.agentRadius = 0.35f;
            settings.agentHeight = 1.8f;
            settings.agentClimb = 0.4f;
            settings.agentSlope = 40f;
            settings.overrideVoxelSize = true;
            settings.voxelSize = 0.2f;
            settings.overrideTileSize = true;
            settings.tileSize = 256;
            NavMeshData data = NavMeshBuilder.BuildNavMeshData(settings, sources, BakeBounds, Vector3.zero, Quaternion.identity);
            if (data == null)
            {
                report = "[PoliceAccessAreasBuilder] Airport NavMesh bake failed.";
                return null;
            }
            data.name = "AirportNavMesh";
            EnsureFolder("Assets/_Project/Data/Police");
            if (AssetDatabase.LoadAssetAtPath<NavMeshData>(NavMeshPath) != null) AssetDatabase.DeleteAsset(NavMeshPath);
            AssetDatabase.CreateAsset(data, NavMeshPath);
            report = $"[PoliceAccessAreasBuilder] Airport NavMesh baked from {sources.Count} colliders to {NavMeshPath}.";
            return data;
        }

        private static Bounds MinMax(float xMin, float xMax, float yMin, float yMax, float zMin, float zMax)
        {
            var b = new Bounds();
            b.SetMinMax(new Vector3(xMin, yMin, zMin), new Vector3(xMax, yMax, zMax));
            return b;
        }

        private static void EnsureFolder(string folder)
        {
            if (AssetDatabase.IsValidFolder(folder)) return;
            int slash = folder.LastIndexOf('/');
            EnsureFolder(folder.Substring(0, slash));
            AssetDatabase.CreateFolder(folder.Substring(0, slash), folder.Substring(slash + 1));
        }
    }
}
