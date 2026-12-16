using System.Text;
using OpenworldCrime.Vehicles;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace OpenworldCrime.EditorTools
{
    /// <summary>
    /// The drivable motor boat prefab (menu Tools > OpenworldCrime > Boat > Build Boat Prefab; re-runnable, overwrites it):
    /// Assets/_Project/Prefabs/Vehicles/Boat/Boat.prefab around Assets/MissionAssets/Boat_5_1.fbx (the FBX is unchanged; its
    /// texture gets mobile import settings): a URP Lit material, Rigidbody, a hull box collider, the interaction trigger,
    /// <see cref="BoatController"/> (float points, propeller, seats, exit points), <see cref="VehicleHealth"/> (shared damage
    /// settings), a seated driver copied from the car driver figure (SeatedDriverLook dresses it as the player), its own chase
    /// camera (a <see cref="HelicopterCamera"/>, set up like the main camera), the engine loop and a cheap stern wake.
    /// Nothing is placed in a scene: missions spawn it at run time.
    /// </summary>
    public static class BoatSetup
    {
        public const string PrefabPath = PrefabFolder + "/Boat.prefab";
        private const string ModelPath = "Assets/MissionAssets/Boat_5_1.fbx";
        private const string TexturePath = "Assets/MissionAssets/Boat 5.png";
        private const string PrefabFolder = "Assets/_Project/Prefabs/Vehicles/Boat";
        private const string MaterialFolder = "Assets/_Project/Materials/Vehicles/Boat";
        private const string EngineClipPath = "Assets/iTS/Demo/Sound/Car/engine_loop_clickfix3_pitch.wav";
        private const string DamageSettingsPath = "Assets/_Project/Data/Vehicles/VehicleDamageSettings.asset";
        private const string DriverSourcePrefab = "Assets/_Project/Prefabs/Vehicles/Drivable/Drivable_Car1.prefab";
        private const int VehicleLayer = 19;
        private const int IgnoreRaycastLayer = 2;

        /// <summary>Model offset: the hull's water line at the root (y 0), so the root never dips under the sea surface.</summary>
        private static readonly Vector3 ModelOffset = new Vector3(0f, 0.75f, 0f);
        // Seats (boat space): the helm seat on the right behind the console, the partner on the left bench.
        private static readonly Vector3 DriverSeatLocal = new Vector3(0.6f, -0.17f, -0.4f);   // the car driver pose on the helm seat (measured in play)
        private static readonly Vector3 PassengerSeatLocal = new Vector3(-0.72f, 0.2f, -0.75f);

        [MenuItem("Tools/OpenworldCrime/Boat/Build Boat Prefab")]
        public static void Menu() => Debug.Log(Build());

        public static string Build()
        {
            var log = new StringBuilder("[BoatSetup]\n");
            ProceduralArt.EnsureFolder(PrefabFolder);
            ProceduralArt.EnsureFolder(MaterialFolder);
            var modelAsset = AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath);
            if (modelAsset == null) return "[BoatSetup] No boat model at " + ModelPath;

            var root = new GameObject("Boat") { layer = VehicleLayer };
            try
            {
                var body = root.AddComponent<Rigidbody>();
                body.mass = 900f;
                body.linearDamping = 0.05f;
                body.angularDamping = 0.6f;
                body.interpolation = RigidbodyInterpolation.Interpolate;
                body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;

                // Model (bow +z), lifted so its water line sits at the root.
                var model = (GameObject)PrefabUtility.InstantiatePrefab(modelAsset);
                model.name = "Model";
                model.transform.SetParent(root.transform, false);
                model.transform.localPosition = ModelOffset;
                model.transform.localRotation = Quaternion.identity;
                Material material = BoatMaterial();
                foreach (Renderer r in model.GetComponentsInChildren<Renderer>(true))
                {
                    r.sharedMaterial = material;
                    r.shadowCastingMode = ShadowCastingMode.On;
                    r.lightProbeUsage = LightProbeUsage.BlendProbes;
                    r.gameObject.layer = VehicleLayer;
                }
                Bounds b = Bounds(model, root.transform);
                log.AppendLine($"  model bounds (boat space) centre {b.center:F2} size {b.size:F2}");

                // Hull collider (Vehicle layer).
                var hull = new GameObject("Hull Collider") { layer = VehicleLayer };
                hull.transform.SetParent(root.transform, false);
                var box = hull.AddComponent<BoxCollider>();
                box.center = new Vector3(0f, b.min.y + 0.5f, b.center.z);
                box.size = new Vector3(b.size.x * 0.95f, 1.0f, b.size.z * 0.95f);

                // Interaction trigger (the player's vehicle sensor).
                var trigger = new GameObject("Interaction Trigger") { layer = IgnoreRaycastLayer };
                trigger.transform.SetParent(root.transform, false);
                var tc = trigger.AddComponent<BoxCollider>();
                tc.isTrigger = true;
                tc.center = new Vector3(0f, 0.8f, 0f);
                tc.size = new Vector3(b.size.x + 4.5f, 3.5f, b.size.z + 3f);

                // Points.
                Transform seat = Point(root.transform, "DriverSeat", DriverSeatLocal, Quaternion.identity);
                Transform passenger = Point(root.transform, "PassengerSeat", PassengerSeatLocal, Quaternion.identity);
                Transform enter = Point(root.transform, "EnterPoint", new Vector3(2.4f, 0.3f, 0f), Quaternion.Euler(0f, -90f, 0f));
                float side = b.extents.x + 0.95f, end = b.extents.z + 0.9f;
                Transform[] exits =
                {
                    Point(root.transform, "ExitPoint Right", new Vector3(side, 0.3f, -0.2f), Quaternion.Euler(0f, 90f, 0f)),
                    Point(root.transform, "ExitPoint Left", new Vector3(-side, 0.3f, -0.2f), Quaternion.Euler(0f, -90f, 0f)),
                    Point(root.transform, "ExitPoint Bow", new Vector3(0f, 0.3f, b.center.z + end), Quaternion.identity),
                    Point(root.transform, "ExitPoint Stern", new Vector3(0f, 0.3f, b.center.z - end), Quaternion.Euler(0f, 180f, 0f)),
                };
                Transform interaction = Point(root.transform, "InteractionPoint", new Vector3(0f, 0.6f, 0f), Quaternion.identity);

                // Seated driver: a copy of the cars' driver figure, posed at the helm.
                GameObject dummy = null;
                var car = AssetDatabase.LoadAssetAtPath<GameObject>(DriverSourcePrefab);
                Transform carDriver = car != null ? car.transform.Find("DriverSeat/CarPlayer") : null;
                if (carDriver != null)
                {
                    dummy = Object.Instantiate(carDriver.gameObject, seat);
                    dummy.name = "DriverVisual";
                    dummy.transform.localPosition = carDriver.localPosition;
                    dummy.transform.localRotation = carDriver.localRotation;
                    dummy.transform.localScale = carDriver.localScale;
                    foreach (Collider c in dummy.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(c);
                    dummy.SetActive(false);
                }
                else log.AppendLine("  WARNING: no seated driver figure in " + DriverSourcePrefab);

                // Engine loop.
                var audio = root.AddComponent<AudioSource>();
                audio.clip = AssetDatabase.LoadAssetAtPath<AudioClip>(EngineClipPath);
                if (audio.clip == null) log.AppendLine("  WARNING: no engine sound at " + EngineClipPath);
                audio.loop = true;
                audio.playOnAwake = false;
                audio.spatialBlend = 0.85f;
                audio.dopplerLevel = 0.2f;
                audio.rolloffMode = AudioRolloffMode.Logarithmic;
                audio.minDistance = 8f;
                audio.maxDistance = 200f;
                audio.volume = 0f;

                ParticleSystem wake = BuildWake(root.transform, new Vector3(0f, 0.05f, b.min.z - 0.2f));

                // Chase camera (inactive until driven), set up like the main camera.
                var camGo = new GameObject("Boat Camera") { tag = "MainCamera" };
                camGo.transform.SetParent(root.transform, false);
                var cam = camGo.AddComponent<Camera>();
                Camera main = Camera.main;
                if (main != null)
                {
                    cam.CopyFrom(main);
                    var mainData = main.GetComponent<UniversalAdditionalCameraData>();
                    var data = camGo.AddComponent<UniversalAdditionalCameraData>();
                    if (mainData != null) EditorUtility.CopySerialized(mainData, data);
                }
                cam.fieldOfView = 60f;
                cam.targetTexture = null;
                camGo.AddComponent<AudioListener>();
                var chase = camGo.AddComponent<HelicopterCamera>();
                chase.EditorSetup(root.transform);
                chase.EditorSetupFraming(9.5f, 3.4f, 3f, 19f, 6f, 1.2f, 4f, 2.6f, 0f);
                camGo.SetActive(false);

                var health = root.AddComponent<VehicleHealth>();
                var hso = new SerializedObject(health);
                hso.FindProperty("settings").objectReferenceValue = AssetDatabase.LoadAssetAtPath<ScriptableObject>(DamageSettingsPath);
                hso.FindProperty("effectAnchor").objectReferenceValue = Point(root.transform, "Engine", new Vector3(0f, 0.6f, b.min.z + 0.3f), Quaternion.identity);
                hso.ApplyModifiedPropertiesWithoutUndo();

                // Float points at the hull bottom corners (bow narrower), the propeller under the stern.
                float bottom = -0.3f;
                Vector3[] floats =
                {
                    new Vector3(-b.extents.x * 0.55f, bottom, b.center.z + b.extents.z * 0.6f), new Vector3(b.extents.x * 0.55f, bottom, b.center.z + b.extents.z * 0.6f),
                    new Vector3(-b.extents.x * 0.7f, bottom, b.center.z - b.extents.z * 0.65f), new Vector3(b.extents.x * 0.7f, bottom, b.center.z - b.extents.z * 0.65f),
                };
                Vector3 propeller = new Vector3(0f, -0.35f, b.min.z + 0.1f);

                var controller = root.AddComponent<BoatController>();
                controller.EditorSetup(body, health, seat, passenger, enter, exits, interaction, dummy, chase, audio, wake, floats, propeller);

                BoatWaterMaskSetup.Add(root.transform);   // the sea never shows inside the hull
                PrefabUtility.SaveAsPrefabAsset(root, PrefabPath, out bool saved);
                log.AppendLine(saved ? "  saved " + PrefabPath : "  FAILED to save " + PrefabPath);
            }
            finally { Object.DestroyImmediate(root); }
            return log.ToString();
        }

        private static Material BoatMaterial()
        {
            if (AssetImporter.GetAtPath(TexturePath) is TextureImporter importer)
            {
                importer.maxTextureSize = 1024;
                importer.mipmapEnabled = true;
                TextureImporterPlatformSettings android = importer.GetPlatformTextureSettings("Android");
                android.overridden = true;
                android.maxTextureSize = 1024;
                android.format = TextureImporterFormat.ASTC_6x6;
                importer.SetPlatformTextureSettings(android);
                importer.SaveAndReimport();
            }
            var texture = AssetDatabase.LoadAssetAtPath<Texture2D>(TexturePath);
            return ProceduralArt.Lit(MaterialFolder + "/M_Boat5.mat", Color.white, texture, 0.45f, 0f);
        }

        // A few soft white foam puffs left on the water behind the stern (low, flat, short-lived: never a cloud in front of the chase
        // camera); the controller sets the rate from the speed (0 when idle).
        private static ParticleSystem BuildWake(Transform parent, Vector3 local)
        {
            var go = new GameObject("Wake");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = local;
            go.transform.localRotation = Quaternion.Euler(4f, 180f, 0f);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.loop = true;
            main.playOnAwake = true;
            main.duration = 1f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.6f, 1.0f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.8f, 1.8f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.35f, 0.7f);
            main.startColor = new Color(1f, 1f, 1f, 0.45f);
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 40;
            main.gravityModifier = 0.4f;
            var emission = ps.emission;
            emission.rateOverTime = 0f;
            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 18f;
            shape.radius = 0.4f;
            var size = ps.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.6f, 1f, 1.6f));
            var colour = ps.colorOverLifetime;
            colour.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0.6f, 0f), new GradientAlphaKey(0f, 1f) });
            colour.color = gradient;
            var renderer = go.GetComponent<ParticleSystemRenderer>();
            Texture2D dot = AssetDatabase.LoadAssetAtPath<Texture2D>(MaterialFolder + "/BoatFoam.png") ?? ProceduralArt.SoftDot(MaterialFolder + "/BoatFoam.png");
            renderer.sharedMaterial = ProceduralArt.Particle(MaterialFolder + "/M_BoatFoam.mat", new Color(1f, 1f, 1f, 0.8f), dot, false);
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            return ps;
        }

        private static Transform Point(Transform parent, string name, Vector3 local, Quaternion rotation)
        {
            var t = new GameObject(name).transform;
            t.SetParent(parent, false);
            t.localPosition = local;
            t.localRotation = rotation;
            return t;
        }

        private static Bounds Bounds(GameObject model, Transform space)
        {
            bool any = false;
            var bounds = new Bounds();
            foreach (MeshFilter mf in model.GetComponentsInChildren<MeshFilter>(true))
            {
                if (mf.sharedMesh == null) continue;
                Bounds m = mf.sharedMesh.bounds;
                for (int i = 0; i < 8; i++)
                {
                    Vector3 corner = m.center + Vector3.Scale(m.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                    Vector3 p = space.InverseTransformPoint(mf.transform.TransformPoint(corner));
                    if (!any) { bounds = new Bounds(p, Vector3.zero); any = true; }
                    else bounds.Encapsulate(p);
                }
            }
            return bounds;
        }
    }
}
