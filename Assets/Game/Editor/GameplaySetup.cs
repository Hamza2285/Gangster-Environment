using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

// Sets up the gameplay in the open scene. Safe to run again after an environment update:
// it rebuilds its own objects and leaves everything else alone.
public static class GameplaySetup
{
    // Lets a project's own character controller be put on the Player object when the gameplay is built.
    public static event System.Action<GameObject, Transform> PlayerCreated;

    const string Root = "Assets/Game";
    const string TaxiPrefabPath = Root + "/Prefabs/Taxi.prefab";
    const string RoadMapPath = Root + "/Minimap/RoadMap.png";
    const string MapDataPath = Root + "/Minimap/MiniMapData.asset";
    const string GameplayName = "Gameplay";
    const string WalkCollidersName = "Walk Ground Colliders";

    [MenuItem("Game/Setup Gameplay In Open Scene")]
    public static void SetupAll()
    {
        Debug.Log(BakeRoadMap());
        Debug.Log(CreateAssets());
        Debug.Log(BuildColliders());
        // Buildings and props collide with their own meshes.
        Debug.Log(EnvironmentColliderBuilder.Build());
        Debug.Log(BuildGameplayObjects());
        EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
        EditorSceneManager.SaveOpenScenes();
    }

    const string FullMapPath = Root + "/Minimap/FullMap.png";

    [MenuItem("Game/Bake Road Map")]
    public static string BakeRoadMap()
    {
        var manager = Object.FindFirstObjectByType<TSMainManager>(FindObjectsInactive.Include);
        if (manager == null) return "No iTSManager in the scene";

        // Everything drawn: road surfaces (traffic roads and roads traffic doesn't use: the airport's runway, taxiways and
        // causeway...), building footprints seen from above, and the airport island's ground.
        unreadableMeshes = 0;
        var roads = MapRoadSurfaces();
        var buildings = MapBuildingRenderers();
        var land = MapLandRenderers();

        Vector2 min = new Vector2(float.MaxValue, float.MaxValue), max = new Vector2(float.MinValue, float.MinValue);
        System.Action<Vector3> grow = p => { min = Vector2.Min(min, new Vector2(p.x, p.z)); max = Vector2.Max(max, new Vector2(p.x, p.z)); };
        foreach (var lane in manager.lanes) foreach (var p in lane.points) grow(p.point);
        foreach (var r in roads) { grow(r.bounds.min); grow(r.bounds.max); }
        foreach (var r in land) { grow(r.bounds.min); grow(r.bounds.max); }
        const float margin = 60f;
        float size = Mathf.Max(max.x - min.x, max.y - min.y) + margin * 2f;
        Vector2 centre = (min + max) * 0.5f;
        Vector2 worldMin = centre - Vector2.one * size * 0.5f;

        const int resolution = 2048;
        float pixelsPerMetre = resolution / size;
        // Signed "depth inside the road" in metres for every pixel; lanes stamp over each other.
        var depth = new float[resolution * resolution];
        for (int i = 0; i < depth.Length; i++) depth[i] = -100f;

        const float laneRadius = 4.6f, outline = 1.4f;
        foreach (var lane in manager.lanes)
        {
            StampLine(lane.points, worldMin, pixelsPerMetre, resolution, laneRadius, outline, depth);
            foreach (var connector in lane.connectors) StampLine(connector.points, worldMin, pixelsPerMetre, resolution, laneRadius, outline, depth);
        }

        // Road meshes fill in exactly; then a thin edge around every road.
        var roadMask = new bool[depth.Length];
        var airportRoads = new bool[depth.Length];
        var pavedMask = new bool[depth.Length];
        foreach (var r in roads)
            Rasterize(r.mesh, r.matrix, float.NegativeInfinity, worldMin, pixelsPerMetre, resolution, r.kind == 0 ? roadMask : r.kind == 1 ? airportRoads : pavedMask);
        // The airport's roads (the causeway is narrow) are drawn a little wider so they read like the city's.
        var wide = Dilate(airportRoads, resolution, Mathf.Max(1, Mathf.RoundToInt(2.5f * pixelsPerMetre)));
        for (int i = 0; i < roadMask.Length; i++) roadMask[i] |= wide[i];
        int edgePixels = Mathf.Max(1, Mathf.RoundToInt(outline * pixelsPerMetre));
        var nearRoad = Dilate(roadMask, resolution, edgePixels);
        for (int i = 0; i < depth.Length; i++)
        {
            if (roadMask[i]) depth[i] = Mathf.Max(depth[i], 1f);
            else if (nearRoad[i] && depth[i] < -outline) depth[i] = -outline * 0.5f;
        }

        // Buildings: the parts of each building more than 2.5 m above its base, flattened (roofs, upper walls).
        var buildingMask = new bool[depth.Length];
        foreach (var b in buildings)
        {
            var filter = b.GetComponent<MeshFilter>();
            Rasterize(filter.sharedMesh, b.transform.localToWorldMatrix, b.bounds.min.y + 2.5f, worldMin, pixelsPerMetre, resolution, buildingMask);
        }
        var landMask = new bool[depth.Length];
        foreach (var l in land) Rasterize(l.GetComponent<MeshFilter>().sharedMesh, l.transform.localToWorldMatrix, float.NegativeInfinity, worldMin, pixelsPerMetre, resolution, landMask);

        var pixels = new Color32[depth.Length];
        byte bg = 34, edge = 88, road = 168, paved = 74;   // paved: the airport apron, a lighter ground
        for (int i = 0; i < depth.Length; i++)
        {
            float d = depth[i];
            byte v = d >= 0f ? road : d >= -outline ? edge : pavedMask[i] ? paved : bg;
            pixels[i] = new Color32(v, buildingMask[i] && v == bg ? (byte)255 : (byte)0, landMask[i] ? (byte)255 : (byte)0, 255);
        }
        // The minimap only reads it at 1024.
        SaveMapTexture(RoadMapPath, pixels, resolution, 1024);

        var data = AssetDatabase.LoadAssetAtPath<MiniMapData>(MapDataPath);
        if (data == null)
        {
            data = ScriptableObject.CreateInstance<MiniMapData>();
            AssetDatabase.CreateAsset(data, MapDataPath);
        }
        data.roadMap = AssetDatabase.LoadAssetAtPath<Texture2D>(RoadMapPath);
        data.worldMin = worldMin;
        data.worldSize = size;

        // The full map's look, finished here at full size (too slow to build on a phone while loading).
        var mapUI = Object.FindFirstObjectByType<GameMapUI>(FindObjectsInactive.Include);
        if (mapUI != null)
        {
            Color edgeColour;
            var full = mapUI.ComposeFullMap(pixels, resolution, size, out edgeColour);
            SaveMapTexture(FullMapPath, full, resolution, resolution);
            data.fullMap = AssetDatabase.LoadAssetAtPath<Texture2D>(FullMapPath);
            data.fullMapEdge = edgeColour;
        }
        EditorUtility.SetDirty(data);
        AssetDatabase.SaveAssets();
        return "Road map baked: world " + size.ToString("F0") + " m from " + worldMin + ", " + roads.Count + " road meshes, " +
               buildings.Count + " building meshes" + (unreadableMeshes > 0 ? ", " + unreadableMeshes + " MESHES UNREADABLE (left out)" : "") + (mapUI != null ? ", full map baked" : ", no GameMapUI: full map built at runtime");
    }

    static void SaveMapTexture(string path, Color32[] pixels, int resolution, int maxSize)
    {
        var tex = new Texture2D(resolution, resolution, TextureFormat.RGBA32, false);
        tex.SetPixels32(pixels);
        tex.Apply();
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        File.WriteAllBytes(path, tex.EncodeToPNG());
        Object.DestroyImmediate(tex);
        AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
        var importer = (TextureImporter)AssetImporter.GetAtPath(path);
        importer.textureType = TextureImporterType.Default;
        importer.wrapMode = TextureWrapMode.Clamp;
        importer.mipmapEnabled = true;
        importer.filterMode = FilterMode.Trilinear;
        importer.maxTextureSize = maxSize;
        importer.npotScale = TextureImporterNPOTScale.None;
        importer.alphaSource = TextureImporterAlphaSource.None;
        importer.textureCompression = TextureImporterCompression.CompressedHQ;
        importer.SaveAndReimport();
    }

    struct MapMesh
    {
        public Mesh mesh;
        public Matrix4x4 matrix;
        public Bounds bounds;
        public int kind;   // 0 road, 1 airport road, 2 paved area
    }

    // Road surfaces: the traffic roads' own meshes (their colliders), plus the airport's runway, taxiways, apron and the
    // causeway road to it.
    static List<MapMesh> MapRoadSurfaces()
    {
        var list = new List<MapMesh>();
        var scene = SceneManager.GetActiveScene();
        var roadRoot = scene.GetRootGameObjects().FirstOrDefault(g => g.name == "Traffic Road Colliders");
        if (roadRoot != null)
        {
            foreach (var c in roadRoot.GetComponentsInChildren<MeshCollider>(true))
                if (c.sharedMesh != null) list.Add(new MapMesh { mesh = c.sharedMesh, matrix = c.transform.localToWorldMatrix, bounds = c.bounds });
        }
        var airport = scene.GetRootGameObjects().FirstOrDefault(g => g.name == "Airport");
        if (airport != null)
        {
            foreach (var r in airport.GetComponentsInChildren<MeshRenderer>(true))
            {
                var m = r.sharedMaterial;
                var filter = r.GetComponent<MeshFilter>();
                if (m == null || filter == null || filter.sharedMesh == null || r.bounds.size.y > 2f) continue;
                bool asphalt = m.name.StartsWith("AirportAsphalt");
                bool apron = m.name.StartsWith("AirportConcrete") && r.name.StartsWith("Combined") && r.name.EndsWith("_Off");
                if (!asphalt && !apron) continue;
                list.Add(new MapMesh { mesh = filter.sharedMesh, matrix = r.transform.localToWorldMatrix, bounds = r.bounds, kind = asphalt ? 1 : 2 });
            }
        }
        return list;
    }

    // Buildings: the city's building groups, shops, the airport's terminal, tower and hangars. Only meshes at least 3 m tall.
    static List<MeshRenderer> MapBuildingRenderers()
    {
        var list = new List<MeshRenderer>();
        var scene = SceneManager.GetActiveScene();
        var env = scene.GetRootGameObjects().FirstOrDefault(g => g.name == "env");
        string[] groups = { "Building 01", "Building 02", "Building 03", "Bus and casino", "Cafe", "Petrol pump", "Miami Clothing Store", "Gangfire Weapon Shop" };
        if (env != null)
        {
            foreach (Transform child in env.transform)
                if (groups.Any(g => child.name.StartsWith(g))) CollectBuildings(child, list);
        }
        var airport = scene.GetRootGameObjects().FirstOrDefault(g => g.name == "Airport");
        if (airport != null)
        {
            foreach (Transform child in airport.transform)
                if (child.name.StartsWith("Hangar") || child.name == "Control Tower" || child.name == "Terminal") CollectBuildings(child, list);
            var combined = airport.transform.Find("Combined");
            if (combined != null)
                foreach (var r in combined.GetComponentsInChildren<MeshRenderer>(true))
                    if ((r.name.Contains("AirportWall") || r.name.Contains("AirportRoof")) && r.GetComponent<MeshFilter>() != null) list.Add(r);
        }
        return list;
    }

    static void CollectBuildings(Transform root, List<MeshRenderer> list)
    {
        foreach (var r in root.GetComponentsInChildren<MeshRenderer>(true))
        {
            var filter = r.GetComponent<MeshFilter>();
            if (filter == null || filter.sharedMesh == null || r.bounds.size.y < 3f) continue;
            list.Add(r);
        }
    }

    // Land the city's roads don't enclose: the airport island.
    static List<MeshRenderer> MapLandRenderers()
    {
        var list = new List<MeshRenderer>();
        var airport = SceneManager.GetActiveScene().GetRootGameObjects().FirstOrDefault(g => g.name == "Airport");
        var grass = airport != null ? airport.transform.Find("Island/Grass") : null;
        if (grass != null && grass.GetComponent<MeshRenderer>() != null && grass.GetComponent<MeshFilter>() != null) list.Add(grass.GetComponent<MeshRenderer>());
        return list;
    }

    static int unreadableMeshes;

    // Marks every pixel whose centre a triangle covers, seen from above (triangles wholly below minY are skipped).
    static void Rasterize(Mesh mesh, Matrix4x4 matrix, float minY, Vector2 worldMin, float ppm, int res, bool[] mask)
    {
        if (mesh == null) return;
        var vertices = mesh.vertices;
        if (vertices.Length == 0 && mesh.vertexCount > 0 && EditorUtility.IsPersistent(mesh))
        {
            // A non-readable mesh whose CPU copy was released (after Play mode): unloaded, it comes back from disk with it.
            Resources.UnloadAsset(mesh);
            vertices = mesh.vertices;
        }
        if (vertices.Length == 0 && mesh.vertexCount > 0)
        {
            unreadableMeshes++;
            return;
        }
        var points = new Vector3[vertices.Length];
        for (int i = 0; i < vertices.Length; i++) points[i] = matrix.MultiplyPoint3x4(vertices[i]);
        for (int sub = 0; sub < mesh.subMeshCount; sub++)
        {
            if (mesh.GetTopology(sub) != MeshTopology.Triangles) continue;
            var tris = mesh.GetTriangles(sub);
            for (int t = 0; t + 2 < tris.Length; t += 3)
            {
                Vector3 a = points[tris[t]], b = points[tris[t + 1]], c = points[tris[t + 2]];
                if (Mathf.Max(a.y, Mathf.Max(b.y, c.y)) < minY) continue;
                Vector2 pa = new Vector2((a.x - worldMin.x) * ppm, (a.z - worldMin.y) * ppm);
                Vector2 pb = new Vector2((b.x - worldMin.x) * ppm, (b.z - worldMin.y) * ppm);
                Vector2 pc = new Vector2((c.x - worldMin.x) * ppm, (c.z - worldMin.y) * ppm);
                float area = (pb.x - pa.x) * (pc.y - pa.y) - (pb.y - pa.y) * (pc.x - pa.x);
                if (Mathf.Abs(area) < 1e-6f) continue;
                int x0 = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(pa.x, Mathf.Min(pb.x, pc.x))));
                int x1 = Mathf.Min(res - 1, Mathf.CeilToInt(Mathf.Max(pa.x, Mathf.Max(pb.x, pc.x))));
                int y0 = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(pa.y, Mathf.Min(pb.y, pc.y))));
                int y1 = Mathf.Min(res - 1, Mathf.CeilToInt(Mathf.Max(pa.y, Mathf.Max(pb.y, pc.y))));
                float sign = Mathf.Sign(area);
                for (int y = y0; y <= y1; y++)
                {
                    float py = y + 0.5f;
                    for (int x = x0; x <= x1; x++)
                    {
                        float px = x + 0.5f;
                        float w0 = ((pb.x - pa.x) * (py - pa.y) - (pb.y - pa.y) * (px - pa.x)) * sign;
                        float w1 = ((pc.x - pb.x) * (py - pb.y) - (pc.y - pb.y) * (px - pb.x)) * sign;
                        float w2 = ((pa.x - pc.x) * (py - pc.y) - (pa.y - pc.y) * (px - pc.x)) * sign;
                        if (w0 >= 0f && w1 >= 0f && w2 >= 0f) mask[y * res + x] = true;
                    }
                }
            }
        }
    }

    // True within Radius pixels (a square) of any marked pixel.
    static bool[] Dilate(bool[] mask, int res, int radius)
    {
        var across = new bool[mask.Length];
        for (int y = 0; y < res; y++)
        {
            int last = -1000000;
            for (int x = 0; x < res; x++) { if (mask[y * res + x]) last = x; if (x - last <= radius) across[y * res + x] = true; }
            last = 1000000;
            for (int x = res - 1; x >= 0; x--) { if (mask[y * res + x]) last = x; if (last - x <= radius) across[y * res + x] = true; }
        }
        var result = new bool[mask.Length];
        for (int x = 0; x < res; x++)
        {
            int last = -1000000;
            for (int y = 0; y < res; y++) { if (across[y * res + x]) last = y; if (y - last <= radius) result[y * res + x] = true; }
            last = 1000000;
            for (int y = res - 1; y >= 0; y--) { if (across[y * res + x]) last = y; if (last - y <= radius) result[y * res + x] = true; }
        }
        return result;
    }

    static void StampLine(TSPoints[] points, Vector2 worldMin, float ppm, int res, float radius, float outline, float[] depth)
    {
        float reach = radius + outline;
        int pixelReach = Mathf.CeilToInt(reach * ppm) + 1;
        for (int i = 0; i < points.Length - 1; i++)
        {
            Vector3 a3 = points[i].point, b3 = points[i + 1].point;
            Vector2 a = new Vector2(a3.x, a3.z), b = new Vector2(b3.x, b3.z);
            float length = Vector2.Distance(a, b);
            int steps = Mathf.Max(1, Mathf.CeilToInt(length / 2f));
            for (int s = 0; s <= steps; s++)
            {
                Vector2 p = Vector2.Lerp(a, b, s / (float)steps);
                int cx = Mathf.RoundToInt((p.x - worldMin.x) * ppm), cy = Mathf.RoundToInt((p.y - worldMin.y) * ppm);
                for (int y = Mathf.Max(0, cy - pixelReach); y <= Mathf.Min(res - 1, cy + pixelReach); y++)
                {
                    for (int x = Mathf.Max(0, cx - pixelReach); x <= Mathf.Min(res - 1, cx + pixelReach); x++)
                    {
                        float dx = x / ppm + worldMin.x - p.x, dy = y / ppm + worldMin.y - p.y;
                        float d = radius - Mathf.Sqrt(dx * dx + dy * dy);
                        int index = y * res + x;
                        if (d > depth[index]) depth[index] = d;
                    }
                }
            }
        }
    }

    public static string CreateAssets()
    {
        Directory.CreateDirectory(Root + "/Materials");
        Directory.CreateDirectory(Root + "/Prefabs");
        var beam = Unlit(Root + "/Materials/MarkerBeam.mat", new Color(1f, 0.78f, 0.1f, 0.35f), true);
        var sign = Unlit(Root + "/Materials/TaxiSign.mat", new Color(1f, 0.95f, 0.55f, 1f), false);

        var source = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/iTS/Vehicles/Car17.prefab");
        var car = Object.Instantiate(source);
        car.name = "Taxi";
        // Dependent components first so Unity allows removing the rest.
        foreach (var name in new[] { "TSTrafficAI", "TSNavigation", "TSAntiRollBar", "TSSimpleCar_Wheel", "TSSimpleCar" })
        {
            foreach (var c in car.GetComponentsInChildren<MonoBehaviour>(true).Where(m => m != null && m.GetType().Name == name).ToList()) Object.DestroyImmediate(c);
        }
        foreach (var c in car.GetComponentsInChildren<WheelCollider>(true).ToList()) Object.DestroyImmediate(c);
        foreach (var c in car.GetComponentsInChildren<Collider>(true).ToList()) Object.DestroyImmediate(c);
        foreach (var c in car.GetComponentsInChildren<Rigidbody>(true).ToList()) Object.DestroyImmediate(c);
        foreach (var c in car.GetComponentsInChildren<AudioSource>(true).ToList()) Object.DestroyImmediate(c);
        car.layer = 0;
        foreach (var t in car.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = 0;
        car.tag = "Untagged";

        var roofSign = GameObject.CreatePrimitive(PrimitiveType.Cube);
        roofSign.name = "Taxi Roof Sign";
        Object.DestroyImmediate(roofSign.GetComponent<Collider>());
        roofSign.transform.SetParent(car.transform, false);
        roofSign.transform.localPosition = new Vector3(0f, 2.0f, 0.2f);
        roofSign.transform.localScale = new Vector3(1.0f, 0.26f, 0.42f);
        roofSign.GetComponent<MeshRenderer>().sharedMaterial = sign;

        PrefabUtility.SaveAsPrefabAsset(car, TaxiPrefabPath);
        Object.DestroyImmediate(car);
        AssetDatabase.SaveAssets();
        return "Assets ready (beam " + beam.name + ", taxi prefab)";
    }

    static Material Unlit(string path, Color color, bool transparent)
    {
        var material = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (material == null)
        {
            material = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
            AssetDatabase.CreateAsset(material, path);
        }
        material.SetColor("_BaseColor", color);
        if (transparent)
        {
            material.SetFloat("_Surface", 1f);
            material.SetFloat("_Blend", 0f);
            material.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            material.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            material.SetFloat("_ZWrite", 0f);
            material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            material.SetOverrideTag("RenderType", "Transparent");
            material.renderQueue = (int)RenderQueue.Transparent;
        }
        EditorUtility.SetDirty(material);
        return material;
    }

    public static string BuildColliders()
    {
        var scene = SceneManager.GetActiveScene();
        var env = scene.GetRootGameObjects().FirstOrDefault(g => g.name == "env");
        Transform FindEnv(string name)
        {
            if (env != null)
            {
                var t = env.transform.Find(name);
                if (t != null) return t;
            }
            return scene.GetRootGameObjects().FirstOrDefault(g => g.name == name)?.transform;
        }

        // Walkable ground that has no collider (sidewalk tops, lots, paths).
        DestroyRoot(scene, WalkCollidersName);
        var walkRoot = new GameObject(WalkCollidersName);
        int walk = 0;
        var roads = FindEnv("Track Roads");
        if (roads != null)
        {
            foreach (var filter in roads.GetComponentsInChildren<MeshFilter>(true))
            {
                var renderer = filter.GetComponent<MeshRenderer>();
                if (renderer == null || filter.sharedMesh == null || filter.GetComponent<Collider>() != null) continue;
                if (filter.name.StartsWith("UtilityCovers") || filter.name.StartsWith("GardenPlants")) continue;
                Bounds b = renderer.bounds;
                if (b.size.y > 1.5f || Mathf.Max(b.size.x, b.size.z) < 3f) continue;
                var go = Clone(filter.transform, "Walk_" + filter.name, walkRoot.transform);
                go.AddComponent<MeshCollider>().sharedMesh = filter.sharedMesh;
                walk++;
            }
        }

        var manager = Object.FindFirstObjectByType<TSMainManager>(FindObjectsInactive.Include);

        // Small seams where road pieces meet.
        var roadRoot = scene.GetRootGameObjects().FirstOrDefault(g => g.name == "Traffic Road Colliders");
        int patches = 0;
        if (roadRoot != null && manager != null)
        {
            Physics.SyncTransforms();
            foreach (var old in roadRoot.GetComponentsInChildren<BoxCollider>(true).Where(c => c.name == "SeamPatch").ToList()) Object.DestroyImmediate(old.gameObject);
            var gaps = new List<Vector3>();
            foreach (var lane in manager.lanes)
            {
                foreach (var p in lane.points) if (!Physics.Raycast(p.point + Vector3.up * 1.5f, Vector3.down, 3f)) gaps.Add(p.point);
                foreach (var c in lane.connectors) foreach (var p in c.points) if (!Physics.Raycast(p.point + Vector3.up * 1.5f, Vector3.down, 3f)) gaps.Add(p.point);
            }
            foreach (var group in gaps.GroupBy(p => new Vector2Int(Mathf.RoundToInt(p.x / 3f), Mathf.RoundToInt(p.z / 3f))))
            {
                var centre = group.Aggregate(Vector3.zero, (a, b) => a + b) / group.Count();
                var go = new GameObject("SeamPatch");
                go.transform.SetParent(roadRoot.transform, false);
                go.transform.position = new Vector3(centre.x, centre.y - 0.15f, centre.z);
                go.AddComponent<BoxCollider>().size = new Vector3(5f, 0.3f, 5f);
                go.isStatic = true;
                patches++;
            }
        }
        Physics.SyncTransforms();
        return "Colliders: walk ground " + walk + ", seam patches " + patches;
    }

    static void DestroyRoot(Scene scene, string name)
    {
        foreach (var g in scene.GetRootGameObjects().Where(g => g.name == name).ToList()) Object.DestroyImmediate(g);
    }

    static GameObject Clone(Transform source, string name, Transform parent)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.SetPositionAndRotation(source.position, source.rotation);
        go.transform.localScale = source.lossyScale;
        go.isStatic = true;
        return go;
    }

    public static string BuildGameplayObjects()
    {
        var scene = SceneManager.GetActiveScene();
        var manager = Object.FindFirstObjectByType<TSMainManager>(FindObjectsInactive.Include);
        var env = scene.GetRootGameObjects().FirstOrDefault(g => g.name == "env");

        // Keep the camera if a previous run moved it under the player.
        var existing = scene.GetRootGameObjects().FirstOrDefault(g => g.name == GameplayName);
        Camera camera = existing != null ? existing.GetComponentInChildren<Camera>(true) : null;
        if (camera != null) camera.transform.SetParent(null, true);
        if (existing != null) Object.DestroyImmediate(existing);

        if (camera == null)
        {
            var cameraObject = scene.GetRootGameObjects().FirstOrDefault(g => g.name == "Main Camera");
            camera = cameraObject != null ? cameraObject.GetComponent<Camera>() : new GameObject("Main Camera", typeof(Camera), typeof(AudioListener)).GetComponent<Camera>();
        }
        // The camera that came with the environment defines the look; use its settings and switch it off.
        var envCameraTransform = env != null ? env.transform.Find("Camera") : null;
        if (envCameraTransform != null)
        {
            var envCamera = envCameraTransform.GetComponent<Camera>();
            EditorUtility.CopySerialized(envCamera, camera);
            var envData = envCameraTransform.GetComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>();
            var data = camera.GetComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>();
            if (envData != null && data != null) EditorUtility.CopySerialized(envData, data);
            envCameraTransform.gameObject.SetActive(false);
        }
        camera.tag = "MainCamera";
        camera.enabled = true;
        camera.gameObject.SetActive(true);
        camera.nearClipPlane = 0.1f;

        var gameplay = new GameObject(GameplayName);

        // Player: stand on the sidewalk beside a lane, facing along the road.
        var player = new GameObject("Player");
        player.transform.SetParent(gameplay.transform, false);
        var controller = player.AddComponent<CharacterController>();
        controller.height = 1.8f;
        controller.radius = 0.35f;
        controller.center = new Vector3(0f, 0.9f, 0f);
        controller.stepOffset = 0.5f;
        controller.slopeLimit = 55f;
        player.tag = "Player";
        camera.transform.SetParent(player.transform, false);
        camera.transform.localPosition = new Vector3(0f, 1.65f, 0f);
        camera.transform.localRotation = Quaternion.identity;
        PlacePlayer(player.transform, manager);
        PlayerCreated?.Invoke(player, camera.transform);

        var waypoints = gameplay.AddComponent<WaypointSystem>();
        waypoints.beamMaterial = AssetDatabase.LoadAssetAtPath<Material>(Root + "/Materials/MarkerBeam.mat");
        gameplay.AddComponent<TrafficFlowKeeper>();
        gameplay.AddComponent<ScreenBlink>();
        gameplay.AddComponent<GameMapUI>().mapData = AssetDatabase.LoadAssetAtPath<MiniMapData>(MapDataPath);
        gameplay.AddComponent<TaxiHud>();
        gameplay.AddComponent<TaxiService>().taxiPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(TaxiPrefabPath);

        // Traffic spawner follows the player's camera.
        var spawner = Object.FindFirstObjectByType<TSTrafficSpawner>(FindObjectsInactive.Include);
        if (spawner == null)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Root + "/Traffic/iTS Traffic Spawner.prefab");
            if (prefab != null) spawner = ((GameObject)PrefabUtility.InstantiatePrefab(prefab, scene)).GetComponent<TSTrafficSpawner>();
        }
        if (spawner != null)
        {
            spawner.manager = manager;
            // The spawner measures its radius from its own transform, so it travels with the player.
            spawner.transform.SetParent(player.transform, false);
            spawner.transform.localPosition = Vector3.zero;
            spawner.maxDistance = 180f;   // cars appear 100 m to 260 m from the player
            spawner.offset = 80f;
            spawner.initialNotSpawningRadius = 40f;
            var field = typeof(TSTrafficSpawner).GetField("transformSpawningCheck");
            var type = field.FieldType.GetElementType();
            var check = System.Activator.CreateInstance(type);
            type.GetField("transform").SetValue(check, camera.transform);
            type.GetField("initialNotSpawningRadius").SetValue(check, 40f);
            var array = System.Array.CreateInstance(type, 1);
            array.SetValue(check, 0);
            field.SetValue(spawner, array);
            EditorUtility.SetDirty(spawner);
        }
        return "Gameplay objects ready. Player at " + player.transform.position.ToString("F1");
    }

    static void PlacePlayer(Transform player, TSMainManager manager)
    {
        if (manager == null || manager.lanes.Length == 0) return;
        // Middle of a long lane, then out past the road edge on the curb side (traffic keeps left).
        var lane = manager.lanes.Where(l => l.totalDistance > 100f).OrderBy(l => Vector3.Distance(l.conectorA, new Vector3(449f, 27.7f, 199.5f))).First();
        var points = lane.points;
        Vector3 mid = points[points.Length / 2].point;
        Vector3 dir = points[points.Length / 2 + 1].point - points[points.Length / 2 - 1].point;
        dir.y = 0f;
        dir.Normalize();
        Vector3 curb = new Vector3(-dir.z, 0f, dir.x);
        Physics.SyncTransforms();
        Vector3 spot = mid + curb * 11.5f;
        spot = Physics.Raycast(spot + Vector3.up * 3f, Vector3.down, out RaycastHit hit, 10f) ? hit.point + Vector3.up * 0.05f : spot;
        player.SetPositionAndRotation(spot, Quaternion.LookRotation(dir));
    }
}
