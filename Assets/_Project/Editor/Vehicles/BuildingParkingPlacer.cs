using System.Collections.Generic;
using OpenworldCrime.Vehicles;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace OpenworldCrime.EditorTools
{
    /// <summary>
    /// Tools > OpenworldCrime > Vehicles > Place Parked Cars At Buildings.
    /// Parks drivable cars in the open paved forecourts in front of buildings: never on a road and never on the footpath along
    /// the kerb. The city is sampled from above on a 1 m grid (road, paving, car park, building, props); a spot is a flat, empty,
    /// car-sized patch of paving or car park that is
    /// - set back from the road (beyond the kerb-side footpath strip, but still on the street front),
    /// - with a building right behind it (so it is in front of that building, not in the middle of a plaza),
    /// - clear of every collider, prop and trigger (shop doors, mission markers) around it,
    /// - and away from the other parked cars.
    /// Each car faces the street (squared to the block). Cars go under "Parked Vehicles (Buildings)", replaced on every run,
    /// as prefab instances of the drivable cars (random paint at run time); the scene's TrafficTakeoverManager puts them to sleep
    /// while the player is far away.
    /// </summary>
    public static class BuildingParkingPlacer
    {
        const string GroupName = "Parked Vehicles (Buildings)";
        const float Cell = 1f;
        static readonly Rect Area = new Rect(-320f, -800f, 1120f, 1300f);   // x, z, width, depth of the city
        const float GroundMin = 25.5f, GroundMax = 31.5f;                  // street level
        const float FootpathStrip = 7f;                                      // the footpath along the kerb: no cars
        const float MaxFromRoad = 22f;                                       // still on the street front
        const float BuildingBehind = 13f;                                     // a building within this behind the car
        const float MinSpacing = 26f;
        const int MaxCars = 30;

        static readonly string[] Prefabs =
        {
            "Drivable_Car1", "Drivable_Car2", "Drivable_Car3", "Drivable_Car4", "Drivable_Car5", "Drivable_NewCar1",
            "Drivable_NewCar3", "Drivable_Talenter", "Drivable_Khodge2", "Drivable_WMB", "Drivable_GWagon", "Drivable_LandSover",
        };
        const string PrefabFolder = "Assets/_Project/Prefabs/Vehicles/Drivable/";

        enum Kind : byte { None, Road, Path, Parking, Building, Other, Water }

        [MenuItem("Tools/OpenworldCrime/Vehicles/Place Parked Cars At Buildings")]
        public static void Run() => Debug.Log(Place());

        public static string Place()
        {
            if (Application.isPlaying) return "Stop play mode first.";
            int w = Mathf.RoundToInt(Area.width / Cell), h = Mathf.RoundToInt(Area.height / Cell);
            var kind = new Kind[w, h];
            var ground = new float[w, h];
            Sample(kind, ground, w, h);
            var props = PropMask(ground, kind, w, h);
            var roadDist = RoadDistance(kind, w, h, out int[,] nearX, out int[,] nearZ);

            // Old placements go first so they do not block their own spots.
            var scene = EditorSceneManager.GetActiveScene();
            foreach (var root in scene.GetRootGameObjects())
                if (root.name == GroupName) Object.DestroyImmediate(root);

            var spots = FindSpots(kind, ground, props, roadDist, nearX, nearZ, w, h);
            var group = new GameObject(GroupName);
            SceneManager_MoveTo(group, scene);
            var rng = new System.Random(1977);
            int placed = 0;
            var log = new System.Text.StringBuilder();
            foreach (var spot in spots)
            {
                if (placed >= MaxCars) break;
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabFolder + Prefabs[rng.Next(Prefabs.Length)] + ".prefab");
                if (prefab == null) continue;
                var car = (GameObject)PrefabUtility.InstantiatePrefab(prefab, group.transform);
                car.transform.rotation = Quaternion.LookRotation(spot.facing, Vector3.up);
                car.transform.position = spot.position;
                // Wheels on the ground: the lowest point of the car's renderers sits on the paving.
                float lowest = float.MaxValue;
                foreach (var r in car.GetComponentsInChildren<Renderer>())
                    if (r.enabled && !(r is ParticleSystemRenderer) && r.bounds.size.y < 4f) lowest = Mathf.Min(lowest, r.bounds.min.y);
                if (lowest < float.MaxValue) car.transform.position += Vector3.up * (spot.position.y - lowest + 0.03f);
                car.name = prefab.name + " (Parked " + (placed + 1) + ")";
                log.AppendLine(car.name + " " + spot.position.ToString("F0"));
                placed++;
            }
            EditorSceneManager.MarkSceneDirty(scene);
            return "Parked " + placed + " cars (" + spots.Count + " spots found).\n" + log;
        }

        static void SceneManager_MoveTo(GameObject go, UnityEngine.SceneManagement.Scene scene) =>
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(go, scene);

        // ---------- The city from above ----------

        static Vector3 World(int x, int z, float y = 0f) => new Vector3(Area.x + (x + 0.5f) * Cell, y, Area.y + (z + 0.5f) * Cell);

        static void Sample(Kind[,] kind, float[,] ground, int w, int h)
        {
            var byName = new Dictionary<string, MeshRenderer>();
            foreach (var r in Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
                if (!byName.ContainsKey(r.name)) byName[r.name] = r;
            for (int x = 0; x < w; x++)
                for (int z = 0; z < h; z++)
                {
                    Vector3 p = World(x, z, 300f);
                    if (!Physics.Raycast(p, Vector3.down, out RaycastHit hit, 400f, ~0, QueryTriggerInteraction.Ignore)) continue;
                    ground[x, z] = hit.point.y;
                    if (hit.point.y > GroundMax || hit.normal.y < 0.97f) { kind[x, z] = Kind.Building; continue; }
                    if (hit.point.y < GroundMin) { kind[x, z] = Kind.Water; continue; }
                    string material = SurfaceMaterial(hit.collider, byName);
                    if (material == "Road Atlas" || material == "City PNG Markings") kind[x, z] = Kind.Road;
                    else if (material == "Pathways") kind[x, z] = Kind.Path;
                    else if (material.Contains("Parking")) kind[x, z] = Kind.Parking;
                    else kind[x, z] = Kind.Other;
                }
        }

        // The ground's own mesh: collision-only copies are named after it (Col_ / Walk_ + its name).
        static string SurfaceMaterial(Collider collider, Dictionary<string, MeshRenderer> byName)
        {
            var r = collider.GetComponent<MeshRenderer>();
            if (r == null)
            {
                string n = collider.name;
                if (n.StartsWith("Col_")) n = n.Substring(4);
                else if (n.StartsWith("Walk_")) n = n.Substring(5);
                byName.TryGetValue(n, out r);
            }
            return r != null && r.sharedMaterial != null ? r.sharedMaterial.name : "";
        }

        // Cells covered by anything standing on the ground (props, plants, lamp posts, signs - with or without a collider).
        static bool[,] PropMask(float[,] ground, Kind[,] kind, int w, int h)
        {
            var mask = new bool[w, h];
            foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None))
            {
                if (!r.enabled || r is ParticleSystemRenderer || r is TrailRenderer || r is LineRenderer) continue;
                if (r.GetComponentInParent<RCCVehicleAdapter>() != null) continue;     // cars are checked by their colliders
                string m = r.sharedMaterial != null ? r.sharedMaterial.name : "";
                if (m == "Pathways" || m == "Road Atlas" || m == "City PNG Markings" || m.Contains("Parking") || m.Contains("Sand")) continue;
                Bounds b = r.bounds;
                if (b.size.x > 80f || b.size.z > 80f) continue;                          // ground sheets and whole blocks
                int x0 = Mathf.FloorToInt((b.min.x - Area.x) / Cell), x1 = Mathf.FloorToInt((b.max.x - Area.x) / Cell);
                int z0 = Mathf.FloorToInt((b.min.z - Area.y) / Cell), z1 = Mathf.FloorToInt((b.max.z - Area.y) / Cell);
                for (int x = Mathf.Max(0, x0); x <= Mathf.Min(w - 1, x1); x++)
                    for (int z = Mathf.Max(0, z0); z <= Mathf.Min(h - 1, z1); z++)
                    {
                        float g = ground[x, z];
                        if (b.max.y > g + 0.15f && b.min.y < g + 2.4f) mask[x, z] = true;
                    }
            }
            return mask;
        }

        // Metres to the nearest road cell (and which cell), over the grid.
        static float[,] RoadDistance(Kind[,] kind, int w, int h, out int[,] nearX, out int[,] nearZ)
        {
            var dist = new float[w, h];
            nearX = new int[w, h];
            nearZ = new int[w, h];
            var queue = new Queue<Vector2Int>();
            for (int x = 0; x < w; x++)
                for (int z = 0; z < h; z++)
                {
                    dist[x, z] = float.MaxValue;
                    if (kind[x, z] != Kind.Road) continue;
                    dist[x, z] = 0f;
                    nearX[x, z] = x;
                    nearZ[x, z] = z;
                    queue.Enqueue(new Vector2Int(x, z));
                }
            var steps = new[] { new Vector2Int(1, 0), new Vector2Int(-1, 0), new Vector2Int(0, 1), new Vector2Int(0, -1),
                                new Vector2Int(1, 1), new Vector2Int(-1, 1), new Vector2Int(1, -1), new Vector2Int(-1, -1) };
            while (queue.Count > 0)
            {
                var c = queue.Dequeue();
                int rx = nearX[c.x, c.y], rz = nearZ[c.x, c.y];
                foreach (var s in steps)
                {
                    int x = c.x + s.x, z = c.y + s.y;
                    if (x < 0 || z < 0 || x >= w || z >= h) continue;
                    float d = Mathf.Sqrt((x - rx) * (x - rx) + (z - rz) * (z - rz)) * Cell;
                    if (d >= dist[x, z] || d > MaxFromRoad + 15f) continue;
                    dist[x, z] = d;
                    nearX[x, z] = rx;
                    nearZ[x, z] = rz;
                    queue.Enqueue(new Vector2Int(x, z));
                }
            }
            return dist;
        }

        // ---------- Spots ----------

        struct Spot { public Vector3 position, facing; public float score; }

        static List<Spot> FindSpots(Kind[,] kind, float[,] ground, bool[,] props, float[,] roadDist, int[,] nearX, int[,] nearZ, int w, int h)
        {
            var candidates = new List<Spot>();
            for (int x = 3; x < w - 3; x += 2)
                for (int z = 3; z < h - 3; z += 2)
                {
                    Kind k = kind[x, z];
                    if (k != Kind.Path && k != Kind.Parking) continue;
                    float d = roadDist[x, z];
                    if (d < FootpathStrip + 2.5f || d > MaxFromRoad) continue;

                    // Nose to the street, squared to the block.
                    Vector3 toRoad = World(nearX[x, z], nearZ[x, z]) - World(x, z);
                    toRoad.y = 0f;
                    if (toRoad.sqrMagnitude < 0.01f) continue;
                    Vector3 facing = Mathf.Abs(toRoad.x) > Mathf.Abs(toRoad.z) ? new Vector3(Mathf.Sign(toRoad.x), 0f, 0f) : new Vector3(0f, 0f, Mathf.Sign(toRoad.z));

                    float y = ground[x, z];
                    if (!FootprintClear(kind, ground, props, roadDist, x, z, facing, y, w, h)) continue;
                    if (!BuildingBehindIt(kind, x, z, facing, w, h)) continue;

                    Vector3 position = World(x, z, y);
                    if (!PhysicsClear(position, facing)) continue;
                    candidates.Add(new Spot { position = position, facing = facing, score = Mathf.Abs(d - 12f) });
                }

            // Nearest the ideal set-back first, then spread out over the city.
            candidates.Sort((a, b) => a.score.CompareTo(b.score));
            var chosen = new List<Spot>();
            float minSqr = MinSpacing * MinSpacing;
            var existing = new List<Vector3>();
            foreach (var adapter in Object.FindObjectsByType<RCCVehicleAdapter>(FindObjectsInactive.Include, FindObjectsSortMode.None)) existing.Add(adapter.transform.position);
            foreach (var c in candidates)
            {
                bool near = false;
                foreach (var s in chosen) if ((s.position - c.position).sqrMagnitude < minSqr) { near = true; break; }
                foreach (var e in existing) if ((e - c.position).sqrMagnitude < 12f * 12f) { near = true; break; }
                if (!near) chosen.Add(c);
            }
            return chosen;
        }

        // A car (5.2 x 2.6 m, with a margin) of flat paving / car park, nothing standing in it, no road or footpath strip.
        static bool FootprintClear(Kind[,] kind, float[,] ground, bool[,] props, float[,] roadDist, int cx, int cz, Vector3 facing, float y, int w, int h)
        {
            Vector3 right = new Vector3(facing.z, 0f, -facing.x);
            for (float along = -3.4f; along <= 3.4f; along += 0.5f)
                for (float across = -2.1f; across <= 2.1f; across += 0.5f)
                {
                    Vector3 p = World(cx, cz) + facing * along + right * across;
                    int x = Mathf.FloorToInt((p.x - Area.x) / Cell), z = Mathf.FloorToInt((p.z - Area.y) / Cell);
                    if (x < 0 || z < 0 || x >= w || z >= h) return false;
                    if (kind[x, z] != Kind.Path && kind[x, z] != Kind.Parking) return false;
                    if (props[x, z]) return false;
                    if (Mathf.Abs(ground[x, z] - y) > 0.25f) return false;
                    if (roadDist[x, z] < FootpathStrip) return false;
                }
            return true;
        }

        static bool BuildingBehindIt(Kind[,] kind, int cx, int cz, Vector3 facing, int w, int h)
        {
            for (float back = 3f; back <= BuildingBehind; back += 1f)
            {
                Vector3 p = World(cx, cz) - facing * back;
                int x = Mathf.FloorToInt((p.x - Area.x) / Cell), z = Mathf.FloorToInt((p.z - Area.y) / Cell);
                if (x < 0 || z < 0 || x >= w || z >= h) return false;
                if (kind[x, z] == Kind.Building) return true;
                if (kind[x, z] == Kind.Road || kind[x, z] == Kind.Water) return false;
            }
            return false;
        }

        // Nothing solid in the car's space, and no trigger (a shop door, a mission or taxi marker) close by.
        static readonly Collider[] overlap = new Collider[32];
        static bool PhysicsClear(Vector3 at, Vector3 facing)
        {
            Quaternion rotation = Quaternion.LookRotation(facing);
            int n = Physics.OverlapBoxNonAlloc(at + Vector3.up * 1.2f, new Vector3(1.5f, 0.95f, 3f), overlap, rotation, ~0, QueryTriggerInteraction.Ignore);
            if (n > 0) return false;
            n = Physics.OverlapSphereNonAlloc(at + Vector3.up, 6f, overlap, ~0, QueryTriggerInteraction.Collide);
            // (Big trigger volumes - districts, sound zones - do not count: only door-sized ones.)
            for (int i = 0; i < n; i++) if (overlap[i].isTrigger && overlap[i].bounds.size.magnitude < 30f) return false;
            return true;
        }
    }
}
