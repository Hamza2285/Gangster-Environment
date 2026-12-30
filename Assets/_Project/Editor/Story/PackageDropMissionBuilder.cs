using System.IO;
using System.Text;
using OpenworldCrime.Interiors;
using OpenworldCrime.Story.Missions;
using OpenworldCrime.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace OpenworldCrime.EditorTools.Story
{
    /// <summary>
    /// Builds everything Chapter 2 "The Drop" needs (menu Tools > OpenworldCrime > Story > Build Chapter 2 Mission; re-runnable,
    /// overwrites its own assets; runs the NPC, boat and boat touch control builders first):
    /// - art (Assets/_Project/Art/Story/Missions): map blip glyphs ("?" contact, objective dot, package), the package wrap
    ///   texture, the phone alert and mission complete sounds (generated WAVs);
    /// - prefabs (Assets/_Project/Prefabs/Story/Missions): yellow ground markers with map blips (copies of the shop EntryMarker),
    ///   the floating package, the white drop plane (a visual copy of the airport jet, taken from the open scene), the mission HUD;
    /// - the mission data asset (Assets/_Project/Data/Story/Missions/Chapter2_PackageDrop.asset: places, dialogue, reward);
    /// - Resources/Story/PackageDropMission.prefab, which GameplayRuntimeAddons puts under ///Manager/// at run time.
    /// The open scene is only read (the jet model); nothing in it is changed or saved.
    /// </summary>
    public static class PackageDropMissionBuilder
    {
        private const string ArtFolder = "Assets/_Project/Art/Story/Missions";
        private const string MaterialFolder = "Assets/_Project/Materials/Effects/Missions";
        private const string PrefabFolder = "Assets/_Project/Prefabs/Story/Missions";
        private const string DataFolder = "Assets/_Project/Data/Story/Missions";
        private const string DataPath = DataFolder + "/Chapter2_PackageDrop.asset";
        private const string MissionPrefabPath = "Assets/_Project/Resources/" + PackageDropMission.ResourcePath + ".prefab";
        private const string EntryMarkerPath = "Assets/_Project/Prefabs/Interiors/EntryMarker.prefab";
        private const string SplashClipPath = "Assets/AudioClip 1/waterSplash.ogg";
        private const string PlaneClipPath = "Assets/planeloop.mp3";
        private const string JetRootName = "Jet - Phenom 100";
        private const string JetModelName = "Embraer Phenom 100 private jet airplane";

        private static readonly Color MarkerYellow = new Color(1f, 0.8f, 0.15f, 1f);
        private static readonly Color BlipBackground = new Color(0.08f, 0.08f, 0.08f, 0.92f);

        [MenuItem("Tools/OpenworldCrime/Story/Build Chapter 2 Mission (The Drop)")]
        public static void Menu() => Debug.Log(Build(true));

        public static string Build(bool withDependencies)
        {
            var log = new StringBuilder("[PackageDropMissionBuilder]\n");
            if (withDependencies)
            {
                log.AppendLine(MissionNpcBuilder.Build());
                log.AppendLine(BoatSetup.Build());
                log.AppendLine(BoatTouchControlsBuilder.Build());
            }
            ProceduralArt.EnsureFolder(ArtFolder);
            ProceduralArt.EnsureFolder(MaterialFolder);
            ProceduralArt.EnsureFolder(PrefabFolder);
            ProceduralArt.EnsureFolder(DataFolder);
            ProceduralArt.EnsureFolder("Assets/_Project/Resources/Story");

            Sprite question = Glyph("BlipQuestion", QuestionMark);
            Sprite dot = Glyph("BlipObjective", (x, y) => Mathf.Clamp01((0.55f - Mathf.Sqrt(x * x + y * y)) / 0.03f));
            Sprite box = Glyph("BlipPackage", PackageBox);
            AudioClip alert = Wav(ArtFolder + "/MissionPhoneAlert.wav", new[] { 988f, 1319f }, new[] { 0.13f, 0.28f }, 0.55f);
            AudioClip sting = Wav(ArtFolder + "/MissionComplete.wav", new[] { 523f, 659f, 784f, 1047f }, new[] { 0.12f, 0.12f, 0.12f, 0.6f }, 0.5f);

            GameObject contactMarker = Marker("MissionMarker_Contact", question, 30f, 1f, log);
            GameObject objectiveMarker = Marker("MissionMarker_Objective", dot, 24f, 1f, log);
            GameObject packageMarker = Marker("MissionMarker_Package", box, 22f, 0.7f, log);
            FloatingPackage package = Package(packageMarker, log);
            DropPlaneFlyover plane = Plane(log);
            GameObject hud = Hud(alert, sting, question, log);

            PackageDropMissionData data = Data(contactMarker, objectiveMarker, package, plane, hud, log);
            var root = new GameObject("Package Drop Mission");
            try
            {
                root.AddComponent<PackageDropMission>().EditorSetup(data);
                PrefabUtility.SaveAsPrefabAsset(root, MissionPrefabPath);
                log.AppendLine("  " + MissionPrefabPath);
            }
            finally { Object.DestroyImmediate(root); }
            AssetDatabase.SaveAssets();
            log.AppendLine(OpenworldCrime.EditorTools.StoryVoiceAssigner.Apply());   // the lines were written anew: their recordings again
            return log.ToString();
        }

        // ---------------------------------------------------------------- data

        private static PackageDropMissionData Data(GameObject contactMarker, GameObject objectiveMarker, FloatingPackage package,
            DropPlaneFlyover plane, GameObject hud, StringBuilder log)
        {
            var data = AssetDatabase.LoadAssetAtPath<PackageDropMissionData>(DataPath);
            if (data == null)
            {
                data = ScriptableObject.CreateInstance<PackageDropMissionData>();
                AssetDatabase.CreateAsset(data, DataPath);
            }
            data.contactPrefab = AssetDatabase.LoadAssetAtPath<MissionNpc>(MissionNpcBuilder.PrefabPath("Skin1"));
            data.partnerPrefab = AssetDatabase.LoadAssetAtPath<MissionNpc>(MissionNpcBuilder.PrefabPath("Skin2"));   // black outfit, white mask: unlike Ruiz
            data.boatPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(BoatSetup.PrefabPath);
            data.packagePrefab = package;
            data.contactMarkerPrefab = contactMarker;
            data.objectiveMarkerPrefab = objectiveMarker;
            data.planePrefab = plane;
            data.hudPrefab = hud;

            // Places (measured in the city): the contact waits on a pavement in one of five districts (the mission takes the one
            // a drive away from the player); the boat moored at the end of the middle wooden pier east of the Yatch_Port
            // platform (bow out to sea), the dock marker on the pier's tip; the drop zone south-east of the pier.
            data.contactPosition = new Vector3(-118f, 27.77f, -540.5f);
            data.contactYaw = 180f;
            data.contactSpots = new[]
            {
                Spot("by the old market", new Vector3(-118f, 27.77f, -540.5f), 180f),
                Spot("in Old Town", new Vector3(-119f, 27.74f, -251.5f), 180f),
                Spot("in Midtown", new Vector3(-99.8f, 27.74f, 93f), 90f),
                Spot("on Motor Mile", new Vector3(807.8f, 27.92f, -111f), 90f),
                Spot("in the Neon District", new Vector3(811.8f, 27.74f, 275f), 90f),
            };
            data.contactDistance = 350f;
            data.contactMinDistance = 220f;
            data.dockedBoatPosition = new Vector3(-248.23f, 25.9f, -850.31f);
            data.dockedBoatYaw = 111.8f;                              // along the pier, bow out to sea
            data.dockMarkerPosition = new Vector3(-246.98f, 28f, -847.85f);
            data.shoreBoatPosition = data.dockedBoatPosition;
            data.shoreRadius = 14f;
            data.cutsceneBoatStart = new Vector3(-236f, 25.9f, -872f);
            data.cutsceneBoatYaw = 158f;
            data.controlBoatPosition = new Vector3(-222f, 25.9f, -975f);
            data.controlBoatYaw = 145f;
            data.planeFrom = new Vector3(-460f, 80f, -935f);   // low enough to be seen from the boat, not straight overhead
            data.planeTo = new Vector3(120f, 80f, -1175f);
            Vector3 dir = (data.planeTo - data.planeFrom);
            dir.y = 0f;
            dir.Normalize();
            Vector3 side = Vector3.Cross(Vector3.up, dir);
            float[] xs = { -255f, -215f, -175f, -135f, -95f };
            float[] offsets = { 12f, -9f, 14f, -11f, 7f };
            data.packagePositions = new Vector3[xs.Length];
            for (int i = 0; i < xs.Length; i++)
            {
                float t = (xs[i] - data.planeFrom.x) / (data.planeTo.x - data.planeFrom.x);
                Vector3 onLine = Vector3.Lerp(data.planeFrom, data.planeTo, t);
                data.packagePositions[i] = new Vector3(onLine.x, 25.9f, onLine.z) + side * offsets[i];
            }

            data.notificationCaller = "UNKNOWN NUMBER";
            data.notificationText = "Don Emelio has work for you. A friend waits {0}. Come alone.";
            data.briefingLines = new[]
            {
                L("RUIZ", "You're Jason. The driver who made the cops look stupid."),
                L("JASON", "Depends who's asking."),
                L("RUIZ", "Don Emelio is asking. He watched your little chase. He liked it."),
                L("JASON", "Never met the man."),
                L("RUIZ", "Nobody meets him. You meet me. I bring his words."),
                L("RUIZ", "Tonight a plane drops five packages off the coast. You pick them up."),
                L("JASON", "Packages of what?"),
                L("RUIZ", "Of none of your business. A boat waits at the port. Teo rides with you."),
                L("RUIZ", "Bring back all five. The Don pays well... and he never forgets a face."),
            };
            data.boatLines = new[]
            {
                L("TEO", "So you're the Don's new wheelman. Ever driven a boat?"),
                L("JASON", "How hard can it be? No traffic, no cops."),
                L("TEO", "Ha. Tell that to the coast guard."),
                L("TEO", "Listen... there she is. Right on time."),
                L("JASON", "That's a lot of money falling out of the sky."),
                L("TEO", "Five packages. Get me close and I'll grab them."),
                L("JASON", "Hold on to something."),
            };
            data.planeLineIndex = 3;
            data.pickupLines = new[]
            {
                L("TEO", "Got one!"),
                L("TEO", "Two. Keep going."),
                L("TEO", "Three. Halfway home."),
                L("TEO", "Four. One more out there."),
                L("TEO", "That's all five. Get us back to the port."),
            };
            data.debriefLines = new[]
            {
                L("RUIZ", "All five. Not even wet."),
                L("JASON", "Teo got wet. I just drove."),
                L("RUIZ", "The Don will be pleased. Here. For your trouble."),
                L("JASON", "That's it? No handshake?"),
                L("RUIZ", "Keep your phone on, Jason. When Don Emelio calls... you answer."),
            };
            EditorUtility.SetDirty(data);
            log.AppendLine($"  {DataPath}: boat at {data.dockedBoatPosition:F1}, dock marker {data.dockMarkerPosition:F1}");
            return data;
        }

        private static MissionLine L(string speaker, string line) => new MissionLine { speaker = speaker, line = line };

        private static ContactSpot Spot(string place, Vector3 position, float yaw) => new ContactSpot { place = place, position = position, yaw = yaw };

        private static Vector3 GroundAt(Vector3 point)
        {
            return Physics.Raycast(point + Vector3.up * 5f, Vector3.down, out RaycastHit hit, 20f, ~((1 << 2) | (1 << 19)), QueryTriggerInteraction.Ignore)
                ? hit.point : point;
        }

        // ---------------------------------------------------------------- markers / package / plane

        // A yellow copy of the shop entry marker (ring, column, arrow) with a map blip on its root.
        private static GameObject Marker(string name, Sprite blipIcon, float blipSize, float scale, StringBuilder log) =>
            Marker(name, blipIcon, blipSize, scale, MarkerYellow, "MissionMarker_", log);

        /// <summary>
        /// A copy of the shop entry marker (ring, column, arrow) tinted <paramref name="colour"/> (materials saved as
        /// <paramref name="materialPrefix"/> + the original's name) with a map blip on its root, saved as a prefab under the mission
        /// prefab folder. Used by the other story mission builders too.
        /// </summary>
        internal static GameObject Marker(string name, Sprite blipIcon, float blipSize, float scale, Color colour, string materialPrefix, StringBuilder log)
        {
            var source = AssetDatabase.LoadAssetAtPath<GameObject>(EntryMarkerPath);
            if (source == null) { log.AppendLine("  missing " + EntryMarkerPath); return null; }
            GameObject marker = Object.Instantiate(source);
            try
            {
                marker.name = name;
                marker.transform.localScale = Vector3.one * scale;
                foreach (Renderer r in marker.GetComponentsInChildren<Renderer>(true))
                {
                    Material original = r.sharedMaterial;
                    string path = $"{MaterialFolder}/{materialPrefix}{original.name}.mat";
                    var tinted = AssetDatabase.LoadAssetAtPath<Material>(path);
                    if (tinted == null) { tinted = new Material(original); AssetDatabase.CreateAsset(tinted, path); }
                    else tinted.CopyPropertiesFromMaterial(original);
                    Color c = colour;
                    c.a = original.GetColor("_BaseColor").a;
                    tinted.SetColor("_BaseColor", c);
                    EditorUtility.SetDirty(tinted);
                    r.sharedMaterial = tinted;
                    r.shadowCastingMode = ShadowCastingMode.Off;
                }
                var blip = marker.AddComponent<MapBlip>();
                var so = new SerializedObject(blip);
                so.FindProperty("icon").objectReferenceValue = blipIcon;
                so.FindProperty("iconColour").colorValue = colour;
                so.FindProperty("backgroundColour").colorValue = BlipBackground;
                so.FindProperty("size").floatValue = blipSize;
                so.FindProperty("tracksMovement").boolValue = false;
                so.ApplyModifiedPropertiesWithoutUndo();
                string prefabPath = PrefabFolder + "/" + name + ".prefab";
                GameObject prefab = PrefabUtility.SaveAsPrefabAsset(marker, prefabPath);
                log.AppendLine("  " + prefabPath);
                return prefab;
            }
            finally { Object.DestroyImmediate(marker); }
        }

        private static FloatingPackage Package(GameObject markerPrefab, StringBuilder log)
        {
            var root = new GameObject("MissionPackage");
            try
            {
                var model = GameObject.CreatePrimitive(PrimitiveType.Cube);
                model.name = "Model";
                Object.DestroyImmediate(model.GetComponent<Collider>());
                model.transform.SetParent(root.transform, false);
                model.transform.localScale = new Vector3(0.62f, 0.36f, 0.44f);
                var wrap = ProceduralArt.SaveTexture(ArtFolder + "/PackageWrap.png", 128, 128, (u, v) =>
                {
                    // Dark olive plastic, a tan tape band each way, a little grain.
                    bool tape = Mathf.Abs(u - 0.5f) < 0.07f || Mathf.Abs(v - 0.5f) < 0.07f;
                    float grain = Mathf.PerlinNoise(u * 18f, v * 18f) * 0.08f;
                    return tape ? new Color(0.72f + grain, 0.6f + grain, 0.38f, 1f) : new Color(0.2f + grain, 0.24f + grain, 0.16f + grain, 1f);
                }, repeat: true, maxSize: 128);
                model.GetComponent<MeshRenderer>().sharedMaterial = ProceduralArt.Lit(MaterialFolder + "/M_MissionPackage.mat", Color.white, wrap, 0.55f);
                model.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;

                GameObject marker = markerPrefab != null ? Object.Instantiate(markerPrefab, root.transform) : null;
                if (marker != null) marker.name = "Marker";

                var splashGo = new GameObject("Splash");
                splashGo.transform.SetParent(root.transform, false);
                var ps = splashGo.AddComponent<ParticleSystem>();
                ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                var main = ps.main;
                main.playOnAwake = false;
                main.loop = false;
                main.duration = 0.5f;
                main.startLifetime = new ParticleSystem.MinMaxCurve(0.6f, 1.1f);
                main.startSpeed = new ParticleSystem.MinMaxCurve(3f, 7f);
                main.startSize = new ParticleSystem.MinMaxCurve(0.25f, 0.6f);
                main.startColor = new Color(1f, 1f, 1f, 0.8f);
                main.gravityModifier = 1.2f;
                main.simulationSpace = ParticleSystemSimulationSpace.World;
                main.maxParticles = 18;
                var emission = ps.emission;
                emission.rateOverTime = 0f;
                emission.SetBursts(new[] { new ParticleSystem.Burst(0f, 16) });
                var shape = ps.shape;
                shape.shapeType = ParticleSystemShapeType.Cone;
                shape.angle = 30f;
                shape.radius = 0.3f;
                shape.rotation = new Vector3(-90f, 0f, 0f);
                var renderer = splashGo.GetComponent<ParticleSystemRenderer>();
                Texture2D foam = AssetDatabase.LoadAssetAtPath<Texture2D>(ArtFolder + "/SplashDot.png") ?? ProceduralArt.SoftDot(ArtFolder + "/SplashDot.png");
                renderer.sharedMaterial = ProceduralArt.Particle(MaterialFolder + "/M_PackageSplash.mat", Color.white, foam, false);
                renderer.shadowCastingMode = ShadowCastingMode.Off;

                var audio = root.AddComponent<AudioSource>();
                audio.clip = AssetDatabase.LoadAssetAtPath<AudioClip>(SplashClipPath);
                audio.playOnAwake = false;
                audio.spatialBlend = 1f;
                audio.minDistance = 6f;
                audio.maxDistance = 150f;

                var package = root.AddComponent<FloatingPackage>();
                package.EditorSetup(marker, ps, audio);
                string path = PrefabFolder + "/MissionPackage.prefab";
                GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, path);
                log.AppendLine("  " + path);
                return prefab.GetComponent<FloatingPackage>();
            }
            finally { Object.DestroyImmediate(root); }
        }

        // Solid: the boxes of the same jet in Chapter 6 (fuselage, wing, tail, engines) on a kinematic body.
        private static void AddPlaneColliders(GameObject root)
        {
            var jet = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabFolder + "/RunawayJet.prefab");
            if (jet == null) return;
            var body = root.AddComponent<Rigidbody>();
            body.isKinematic = true;
            body.useGravity = false;
            foreach (BoxCollider source in jet.GetComponentsInChildren<BoxCollider>(true))
            {
                if (source.isTrigger) continue;
                var part = new GameObject(source.name) { layer = jet.layer };
                part.transform.SetParent(root.transform, false);
                part.transform.localPosition = jet.transform.InverseTransformPoint(source.transform.position);
                part.transform.localRotation = Quaternion.Inverse(jet.transform.rotation) * source.transform.rotation;
                part.transform.localScale = source.transform.lossyScale;
                var box = part.AddComponent<BoxCollider>();
                box.center = source.center;
                box.size = source.size;
            }
        }

        // A copy of the airport jet (white Phenom 100) from the open scene, nose +z.
        private static DropPlaneFlyover Plane(StringBuilder log)
        {
            string path = PrefabFolder + "/DropPlane.prefab";
            GameObject jetRoot = null;
            foreach (GameObject r in SceneManager.GetActiveScene().GetRootGameObjects())
            {
                Transform found = FindDeep(r.transform, JetRootName);
                if (found != null) { jetRoot = found.gameObject; break; }
            }
            Transform jetModel = jetRoot != null ? jetRoot.transform.Find(JetModelName) : null;
            if (jetModel == null)
            {
                log.AppendLine("  no '" + JetRootName + "/" + JetModelName + "' in the open scene: drop plane prefab kept as it is");
                var existing = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                return existing != null ? existing.GetComponent<DropPlaneFlyover>() : null;
            }
            var root = new GameObject("DropPlane");
            try
            {
                GameObject model = Object.Instantiate(jetModel.gameObject, root.transform);
                model.name = "Model";
                model.transform.localPosition = jetModel.localPosition;
                model.transform.localRotation = jetModel.localRotation;
                model.transform.localScale = jetModel.localScale;
                // Render only: no colliders, scripts, cameras or lights.
                foreach (Component c in model.GetComponentsInChildren<Component>(true))
                {
                    if (c is Transform || c is MeshFilter || c is MeshRenderer) continue;
                    Object.DestroyImmediate(c);
                }
                // Repainted white: the airport jet's red body paint and navy trim are swapped for white / light grey copies.
                Material white = Repaint("Jet", "M_DropPlane_White", new Color(0.95f, 0.95f, 0.95f, 1f));
                Material trim = Repaint("Jet 1", "M_DropPlane_Trim", new Color(0.72f, 0.74f, 0.78f, 1f));
                foreach (Renderer r in model.GetComponentsInChildren<Renderer>(true))
                {
                    r.shadowCastingMode = ShadowCastingMode.Off;
                    r.gameObject.layer = 0;
                    Material[] mats = r.sharedMaterials;
                    for (int i = 0; i < mats.Length; i++)
                    {
                        if (mats[i] == null) continue;
                        if (mats[i].name == "Jet" && white != null) mats[i] = white;
                        else if (mats[i].name == "Jet 1" && trim != null) mats[i] = trim;
                    }
                    r.sharedMaterials = mats;
                }

                AddPlaneColliders(root);

                var audioGo = new GameObject("Engine Audio");
                audioGo.transform.SetParent(root.transform, false);
                var audio = audioGo.AddComponent<AudioSource>();
                audio.clip = AssetDatabase.LoadAssetAtPath<AudioClip>(PlaneClipPath);
                audio.loop = true;
                audio.playOnAwake = false;
                audio.spatialBlend = 1f;
                audio.dopplerLevel = 0.6f;
                audio.rolloffMode = AudioRolloffMode.Logarithmic;
                audio.minDistance = 40f;
                audio.maxDistance = 900f;
                var door = new GameObject("Cargo Door").transform;
                door.SetParent(root.transform, false);
                door.localPosition = new Vector3(0f, -0.3f, -2f);

                var flyover = root.AddComponent<DropPlaneFlyover>();
                flyover.EditorSetup(audio, door);
                GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, path);
                log.AppendLine("  " + path);
                return prefab.GetComponent<DropPlaneFlyover>();
            }
            finally { Object.DestroyImmediate(root); }
        }

        // A recoloured copy of one of the jet's materials (Assets/<source>.mat), kept with the mission materials.
        private static Material Repaint(string source, string name, Color colour)
        {
            var original = AssetDatabase.LoadAssetAtPath<Material>("Assets/" + source + ".mat");
            if (original == null) return null;
            string path = MaterialFolder + "/" + name + ".mat";
            var copy = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (copy == null) { copy = new Material(original); AssetDatabase.CreateAsset(copy, path); }
            else copy.CopyPropertiesFromMaterial(original);
            if (copy.HasProperty("_BaseColor")) copy.SetColor("_BaseColor", colour);
            if (copy.HasProperty("_Color")) copy.SetColor("_Color", colour);
            EditorUtility.SetDirty(copy);
            return copy;
        }

        private static Transform FindDeep(Transform t, string name)
        {
            if (t.name == name) return t;
            for (int i = 0; i < t.childCount; i++)
            {
                Transform found = FindDeep(t.GetChild(i), name);
                if (found != null) return found;
            }
            return null;
        }

        // ---------------------------------------------------------------- HUD

        private static GameObject Hud(AudioClip alert, AudioClip sting, Sprite callerIcon, StringBuilder log)
        {
            Scene preview = EditorSceneManager.NewPreviewScene();
            try
            {
                var root = new GameObject("Mission HUD", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
                SceneManager.MoveGameObjectToScene(root, preview);
                var canvas = root.GetComponent<Canvas>();
                canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                canvas.sortingOrder = 1200;   // over the touch buttons (1100) and the phone (1150)
                var scaler = root.GetComponent<CanvasScaler>();
                scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                scaler.referenceResolution = new Vector2(1920f, 1080f);
                scaler.matchWidthOrHeight = 0.5f;
                Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                RectTransform r = (RectTransform)root.transform;

                // Back to front: tap area, bars, subtitle, SKIP, objective / counter / warning, banner, notification, fade.
                Button tap = Rect(r, "Tap Area", Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero).gameObject.AddComponent<Button>();
                var tapImage = tap.gameObject.AddComponent<Image>();
                tapImage.color = new Color(0f, 0f, 0f, 0f);
                tap.targetGraphic = tapImage;
                tap.transition = Selectable.Transition.None;

                RectTransform top = Rect(r, "Bar Top", new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), Vector2.zero, new Vector2(0f, 120f));
                Img(top, Color.black, false);
                RectTransform bottom = Rect(r, "Bar Bottom", new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f), Vector2.zero, new Vector2(0f, 120f));
                Img(bottom, Color.black, false);
                Text subtitle = Label(Rect(r, "Subtitle", new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 20f), new Vector2(1500f, 100f)),
                    font, 40, Color.white, TextAnchor.MiddleCenter);

                RectTransform skipRect = Rect(r, "Skip", new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-40f, 26f), new Vector2(190f, 68f));
                Image skipImage = Img(skipRect, new Color(1f, 0.36f, 0.62f, 0.95f), true);
                var skip = skipRect.gameObject.AddComponent<Button>();
                skip.targetGraphic = skipImage;
                Label(Rect(skipRect, "Label", Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero), font, 34, Color.white, TextAnchor.MiddleCenter).text = "SKIP";

                Text objective = Label(Rect(r, "Objective", new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -118f), new Vector2(1100f, 60f)),
                    font, 34, Color.white, TextAnchor.MiddleCenter);
                Text counter = Label(Rect(r, "Counter", new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -172f), new Vector2(600f, 56f)),
                    font, 38, MarkerYellow, TextAnchor.MiddleCenter);
                Text warning = Label(Rect(r, "Warning", new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -232f), new Vector2(1100f, 60f)),
                    font, 40, new Color(1f, 0.3f, 0.25f, 1f), TextAnchor.MiddleCenter);

                RectTransform banner = Rect(r, "Banner", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 140f), new Vector2(1400f, 230f));
                Img(banner, new Color(0f, 0f, 0f, 0.55f), false);
                Text bannerTitle = Label(Rect(banner, "Title", new Vector2(0f, 0.42f), new Vector2(1f, 1f), new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero),
                    font, 92, MarkerYellow, TextAnchor.MiddleCenter);
                Text bannerSub = Label(Rect(banner, "Subtitle", new Vector2(0f, 0f), new Vector2(1f, 0.42f), new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero),
                    font, 40, Color.white, TextAnchor.MiddleCenter);
                var bannerAudio = banner.gameObject.AddComponent<AudioSource>();
                bannerAudio.clip = sting;
                bannerAudio.playOnAwake = false;
                bannerAudio.spatialBlend = 0f;
                bannerAudio.ignoreListenerPause = true;

                RectTransform note = Rect(r, "Notification", new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-36f, -36f), new Vector2(600f, 160f));
                Img(note, new Color(0.07f, 0.07f, 0.09f, 0.94f), false);
                Image accent = Img(Rect(note, "Accent", new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(0f, 0.5f), Vector2.zero, new Vector2(8f, 0f)), MarkerYellow, false);
                accent.raycastTarget = false;
                Image icon = Img(Rect(note, "Icon", new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(70f, 0f), new Vector2(84f, 84f)), MarkerYellow, false);
                icon.sprite = callerIcon;
                icon.preserveAspect = true;
                Text caller = Label(Rect(note, "Caller", new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, 1f), new Vector2(130f, -14f), new Vector2(-150f, 40f)),
                    font, 28, MarkerYellow, TextAnchor.MiddleLeft);
                Text message = Label(Rect(note, "Message", new Vector2(0f, 0f), new Vector2(1f, 1f), new Vector2(0f, 1f), new Vector2(130f, -54f), new Vector2(-150f, -64f)),
                    font, 25, Color.white, TextAnchor.UpperLeft);
                message.horizontalOverflow = HorizontalWrapMode.Wrap;
                var noteAudio = note.gameObject.AddComponent<AudioSource>();
                noteAudio.clip = alert;
                noteAudio.playOnAwake = false;
                noteAudio.spatialBlend = 0f;
                noteAudio.ignoreListenerPause = true;

                Image fade = Img(Rect(r, "Fade", Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero), Color.black, false);

                var view = root.AddComponent<MissionHudView>();
                view.EditorSetup(objective, counter, warning, banner.gameObject, bannerTitle, bannerSub, bannerAudio, note, caller, message, noteAudio,
                    top, bottom, subtitle, skip, tap, fade);
                AddMeter(r, view, font);
                fade.transform.SetAsLastSibling();
                string path = PrefabFolder + "/MissionHud.prefab";
                GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, path);
                log.AppendLine("  " + path);
                return prefab;
            }
            finally { EditorSceneManager.ClosePreviewScene(preview); }
        }

        /// <summary>
        /// The labelled meter bar under the objective (Chapter 4: the delivery car's health), wired to the view. Also used by the
        /// Chapter 4 builder to add it to an existing HUD prefab.
        /// </summary>
        internal static void AddMeter(RectTransform root, MissionHudView view, Font font)
        {
            RectTransform meter = Rect(root, "Meter", new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -188f), new Vector2(520f, 44f));
            Text label = Label(Rect(meter, "Label", new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(0f, 0.5f), Vector2.zero, new Vector2(110f, 0f)),
                font, 32, MarkerYellow, TextAnchor.MiddleLeft);
            label.text = "CAR";
            RectTransform back = Rect(meter, "Back", new Vector2(0f, 0.5f), new Vector2(1f, 0.5f), new Vector2(0f, 0.5f), new Vector2(110f, 0f), new Vector2(-110f, 24f));
            Img(back, new Color(0f, 0f, 0f, 0.65f), false);
            RectTransform fill = Rect(back, "Fill", new Vector2(0f, 0f), new Vector2(1f, 1f), new Vector2(0f, 0.5f), Vector2.zero, new Vector2(-6f, -6f));
            fill.anchoredPosition = new Vector2(3f, 0f);
            Image fillImage = Img(fill, new Color(0.3f, 0.9f, 0.35f, 1f), false);
            meter.gameObject.SetActive(false);
            view.EditorSetupMeter(meter.gameObject, label, fill, fillImage);
        }

        private static RectTransform Rect(RectTransform parent, string name, Vector2 anchorMin, Vector2 anchorMax, Vector2 pivot, Vector2 position, Vector2 size)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var rect = (RectTransform)go.transform;
            rect.SetParent(parent, false);
            rect.anchorMin = anchorMin;
            rect.anchorMax = anchorMax;
            rect.pivot = pivot;
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
            return rect;
        }

        private static Image Img(RectTransform rect, Color colour, bool raycast)
        {
            var image = rect.gameObject.AddComponent<Image>();
            image.color = colour;
            image.raycastTarget = raycast;
            return image;
        }

        private static Text Label(RectTransform rect, Font font, int size, Color colour, TextAnchor anchor)
        {
            var text = rect.gameObject.AddComponent<Text>();
            text.font = font;
            text.fontSize = size;
            text.color = colour;
            text.alignment = anchor;
            text.supportRichText = true;
            text.raycastTarget = false;
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            var outline = rect.gameObject.AddComponent<Outline>();
            outline.effectColor = new Color(0f, 0f, 0f, 0.85f);
            outline.effectDistance = new Vector2(2f, -2f);
            return text;
        }

        // ---------------------------------------------------------------- art

        internal static Sprite Glyph(string file, System.Func<float, float, float> glyph)
        {
            string path = ArtFolder + "/" + file + ".png";
            ProceduralArt.SaveTexture(path, 128, 128, (u, v) => new Color(1f, 1f, 1f, Mathf.Clamp01(glyph(u * 2f - 1f, v * 2f - 1f))), sprite: true, maxSize: 128);
            return AssetDatabase.LoadAssetAtPath<Sprite>(path);
        }

        // "?": an arc over the top, a short stem, a dot.
        private static float QuestionMark(float x, float y)
        {
            Vector2 c = new Vector2(0f, 0.3f);
            float dx = x - c.x, dy = y - c.y;
            float r = Mathf.Sqrt(dx * dx + dy * dy);
            float angle = Mathf.Atan2(dy, dx) * Mathf.Rad2Deg;
            float arc = angle >= -65f && angle <= 168f ? Mathf.Clamp01((0.12f - Mathf.Abs(r - 0.32f)) / 0.03f) : 0f;
            Vector2 arcEnd = c + new Vector2(Mathf.Cos(-65f * Mathf.Deg2Rad), Mathf.Sin(-65f * Mathf.Deg2Rad)) * 0.32f;
            float stem = ProceduralArt.Segment(x, y, arcEnd, new Vector2(0f, -0.2f), 0.12f);
            float dot = Mathf.Clamp01((0.13f - Mathf.Sqrt(x * x + (y + 0.58f) * (y + 0.58f))) / 0.03f);
            return Mathf.Max(arc, Mathf.Max(stem, dot));
        }

        // A wrapped brick with a tape band.
        private static float PackageBox(float x, float y)
        {
            float inside = Mathf.Clamp01((0.5f - Mathf.Abs(x)) / 0.03f) * Mathf.Clamp01((0.38f - Mathf.Abs(y)) / 0.03f);
            float band = Mathf.Abs(x) < 0.07f ? 0.35f : 1f;
            return inside * band;
        }

        // A short synthesised chime (sine notes with a soft attack and decay), saved as a 16-bit mono WAV asset.
        private static AudioClip Wav(string path, float[] notes, float[] seconds, float volume)
        {
            const int rate = 22050;
            int total = 0;
            foreach (float s in seconds) total += Mathf.CeilToInt(s * rate);
            var samples = new float[total + rate / 4];
            int start = 0;
            for (int n = 0; n < notes.Length; n++)
            {
                int length = Mathf.CeilToInt(seconds[n] * rate) + rate / 4;   // each note rings into the next
                for (int i = 0; i < length && start + i < samples.Length; i++)
                {
                    float t = i / (float)rate;
                    float env = Mathf.Clamp01(t / 0.008f) * Mathf.Exp(-t * 7f);
                    float s = Mathf.Sin(2f * Mathf.PI * notes[n] * t) + 0.3f * Mathf.Sin(4f * Mathf.PI * notes[n] * t);
                    samples[start + i] += s * env * volume * 0.6f;
                }
                start += Mathf.CeilToInt(seconds[n] * rate);
            }
            using (var stream = new FileStream(path, FileMode.Create))
            using (var writer = new BinaryWriter(stream))
            {
                writer.Write(Encoding.ASCII.GetBytes("RIFF"));
                writer.Write(36 + samples.Length * 2);
                writer.Write(Encoding.ASCII.GetBytes("WAVEfmt "));
                writer.Write(16);
                writer.Write((short)1);
                writer.Write((short)1);
                writer.Write(rate);
                writer.Write(rate * 2);
                writer.Write((short)2);
                writer.Write((short)16);
                writer.Write(Encoding.ASCII.GetBytes("data"));
                writer.Write(samples.Length * 2);
                foreach (float s in samples) writer.Write((short)(Mathf.Clamp(s, -1f, 1f) * 32000f));
            }
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            return AssetDatabase.LoadAssetAtPath<AudioClip>(path);
        }
    }
}
