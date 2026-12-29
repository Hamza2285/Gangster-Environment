using System.Collections.Generic;
using System.Text;
using OpenworldCrime.Story.Missions;
using OpenworldCrime.Vehicles;
using UnityEditor;
using UnityEngine;

namespace OpenworldCrime.EditorTools.Story
{
    /// <summary>
    /// Builds everything Chapter 6 "The Betrayal" needs (menu Tools > OpenworldCrime > Story > Build Chapter 6 Mission (The Betrayal);
    /// re-runnable, overwrites its own assets only). Needs the Chapter 2, 4 and 5 builds and the gameplay scene open (the airport
    /// jet is copied from it and the ground is read from it; nothing in the scene is changed or saved).
    /// - the runaway jet: a copy of the airport's Phenom (model, colliders, engine sound) that nobody can board, with
    ///   <see cref="RunawayPlane"/> (taxi, take-off roll, ram) and smoke / fire points on its engines;
    /// - Emelio's escape helicopter: a copy of the drivable helicopter (model, rotors, sound) with <see cref="ScriptedAircraft"/>;
    /// - Lucas Ferro, the rat: the Skin 5 mission NPC in a grey suit;
    /// - data Assets/_Project/Data/Story/Missions/Chapter6_Betrayal.asset and Resources/Story/BetrayalMission.prefab, which
    ///   StoryFinaleAddons puts under ///Manager/// at run time.
    /// </summary>
    public static class BetrayalMissionBuilder
    {
        private const string PrefabFolder = "Assets/_Project/Prefabs/Story/Missions";
        private const string NpcMaterialFolder = "Assets/_Project/Materials/Characters/MissionNpcs";
        private const string DataFolder = "Assets/_Project/Data/Story/Missions";
        private const string DataPath = DataFolder + "/Chapter6_Betrayal.asset";
        private const string MissionPrefabPath = "Assets/_Project/Resources/" + BetrayalMission.ResourcePath + ".prefab";
        private const string HudPath = PrefabFolder + "/MissionHud.prefab";
        private const string ObjectiveMarkerPath = PrefabFolder + "/MissionMarker_Objective.prefab";
        private const string EmelioPath = PrefabFolder + "/MissionNpc_Emelio.prefab";
        private const string FerroPath = PrefabFolder + "/MissionNpc_Ferro.prefab";
        private const string JetPrefabPath = PrefabFolder + "/RunawayJet.prefab";
        private const string EscapeHeliPath = PrefabFolder + "/EscapeHelicopter.prefab";
        private const string JeepPath = "Assets/_Project/Prefabs/Vehicles/Drivable_RCC_Jeep.prefab";
        private const string HelicopterPath = "Assets/_Project/Prefabs/Vehicles/Helicopter/Helicopter.prefab";
        private const string ParachutePath = "Assets/_Project/Prefabs/Parachute/ParachutePickup.prefab";
        private const string Effects = "Assets/_Project/Prefabs/Vehicles/Effects/";
        private const string BigFirePath = "Assets/Vefects/Free Fire VFX URP/Particles/VFX_Fire_01_Big_Smoke.prefab";
        private const string ExplosionSoundPath = "Assets/AudioClip/fire_explosion_huge.ogg";
        private const string SceneJetName = "Jet - Phenom 100";

        private static readonly Color SuitGrey = new Color(0.42f, 0.42f, 0.45f, 1f);

        // Places measured in the city (ground 27.75 at the airport, the runway runs north along x -705).
        private static readonly Vector3 JeepAtGate = new Vector3(-505f, 27.7f, -134f);   // the causeway just outside the airport gate (x -519)
        private const float JeepYaw = 270f;
        private static readonly Vector3 JetStart = new Vector3(-652f, 27.75f, -245f);     // on the taxiway, south of the gate: it is on the runway when the jeep gets there
        private const float JetStartYaw = 180f;
        private static readonly Vector3[] TaxiPath =
        {
            new Vector3(-652f, 27.75f, -250f),
            new Vector3(-652f, 27.75f, -420f),
            new Vector3(-672f, 27.75f, -446f),
            new Vector3(-700f, 27.75f, -448f),
            new Vector3(-705f, 27.75f, -430f),
        };
        private static readonly Vector3 RunwayEnd = new Vector3(-705f, 27.75f, 195f);
        private static readonly Vector3 CrashedJet = new Vector3(-703f, 27.75f, -250f);
        private static readonly Vector3 PortHeli = new Vector3(-254.6f, 28.0f, -764.0f);
        private const float PortHeliYaw = 22f;
        // The tallest roofs in the city are the twin towers "hivizcayne" (roof 141.7, walls up to 146.1). The west one of
        // hivizcayne (3) (x -51..-9, z 144..160) has nothing on it: the helicopter deck lies on top of its walls. South of it,
        // east of x -28, is open ground all the way down, so that is where he leaps.
        private static readonly Vector3 DeckTop = new Vector3(-30f, 146.7f, 152f);
        private static readonly Vector3 DeckSize = new Vector3(44f, 0.5f, 28f);
        private const string HelideckPath = PrefabFolder + "/TowerHelideck.prefab";
        private const string PistolModelPath = PrefabFolder + "/CutscenePistol.prefab";
        private const string PadMeshPath = "Assets/Scenes/Oasis/YachtPortAtlas/RooftopHelipads/Shared Rooftop Helipad.asset";
        private const string PadMaterialPath = "Assets/Scenes/Oasis/YachtPortAtlas/RooftopHelipads/Helipad H Night Glow.mat";
        private const string DeckMaterialFolder = "Assets/_Project/Materials/Story";
        private const string PosesPath = "Assets/Invector-3rdPersonController/Shooter/3DModels/Animations/Shooter_UpperBodyPoses.fbx";
        private const string AimLegsPath = "Assets/Invector-3rdPersonController/Shooter/3DModels/Animations/Shooter_StrafeMoveset.fbx";
        private const string RunPath = "Assets/Invector-3rdPersonController/Basic Locomotion/3D Models/Animations/Basic_FreeMovement.fbx";
        private const string PistolDisplayPath = "Assets/_Project/Prefabs/Weapons/Display/pistol_Display.prefab";

        [MenuItem("Tools/OpenworldCrime/Story/Build Chapter 6 Mission (The Betrayal)")]
        public static void Menu() => Debug.Log(Build());

        public static string Build()
        {
            var log = new StringBuilder("[BetrayalMissionBuilder]\n");
            ProceduralArt.EnsureFolder(PrefabFolder);
            ProceduralArt.EnsureFolder(DataFolder);
            ProceduralArt.EnsureFolder("Assets/_Project/Resources/Story");

            RunawayPlane jet = Jet(log);
            ScriptedAircraft escape = EscapeHelicopter(log);
            MissionNpc ferro = Ferro(log);
            BetrayalMissionData data = Data(jet, escape, ferro, log);
            var root = new GameObject("Betrayal Mission");
            try
            {
                root.AddComponent<BetrayalMission>().EditorSetup(data);
                PrefabUtility.SaveAsPrefabAsset(root, MissionPrefabPath);
                log.AppendLine("  " + MissionPrefabPath);
            }
            finally { Object.DestroyImmediate(root); }
            AssetDatabase.SaveAssets();
            log.AppendLine(OpenworldCrime.EditorTools.StoryVoiceAssigner.Apply());   // the lines were written anew: their recordings again
            return log.ToString();
        }

        // ---------------------------------------------------------------- the jet

        private static RunawayPlane Jet(StringBuilder log)
        {
            GameObject source = null;
            foreach (PlaneController p in Object.FindObjectsByType<PlaneController>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (p.name == SceneJetName) { source = p.gameObject; break; }
            if (source == null)
            {
                log.AppendLine("  '" + SceneJetName + "' not in the open scene (open the gameplay scene): the jet keeps its last build");
                var old = AssetDatabase.LoadAssetAtPath<GameObject>(JetPrefabPath);
                return old != null ? old.GetComponent<RunawayPlane>() : null;
            }
            GameObject copy = Object.Instantiate(source);
            try
            {
                copy.name = "RunawayJet";
                copy.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                Strip(copy, new[] { "Plane Camera", "Interaction Trigger", "EnterPoint", "ExitPoint" });
                var body = copy.GetComponent<Rigidbody>() ?? copy.AddComponent<Rigidbody>();
                body.isKinematic = true;
                body.useGravity = false;
                foreach (Collider c in copy.GetComponentsInChildren<Collider>(true)) if (c.isTrigger) Object.DestroyImmediate(c);
                AudioSource engine = copy.GetComponentInChildren<AudioSource>(true);
                if (engine != null) { engine.playOnAwake = false; engine.spatialBlend = 1f; engine.maxDistance = 220f; }
                var aircraft = copy.AddComponent<ScriptedAircraft>();
                aircraft.EditorSetup(new ScriptedAircraft.Spinner[0], engine);
                var plane = copy.AddComponent<RunawayPlane>();

                // The engines sit high on the tail, one each side.
                Bounds b = Bounds(copy);
                var points = new List<Transform>();
                foreach (float side in new[] { -1f, 1f })
                {
                    var point = new GameObject(side < 0f ? "Damage Left" : "Damage Right").transform;
                    point.SetParent(copy.transform, false);
                    point.localPosition = new Vector3(b.center.x + side * b.extents.x * 0.14f, b.center.y + b.extents.y * 0.25f, b.center.z - b.extents.z * 0.45f);
                    points.Add(point);
                }
                plane.EditorSetup(AssetDatabase.LoadAssetAtPath<GameObject>(Effects + "VFX_CarSmokeHeavy.prefab"),
                    AssetDatabase.LoadAssetAtPath<GameObject>(Effects + "VFX_CarEngineFire.prefab"), points.ToArray());
                GameObject prefab = PrefabUtility.SaveAsPrefabAsset(copy, JetPrefabPath);
                log.AppendLine($"  {JetPrefabPath}: {copy.GetComponentsInChildren<Collider>(true).Length} colliders, size {b.size:F1}");
                return prefab.GetComponent<RunawayPlane>();
            }
            finally { Object.DestroyImmediate(copy); }
        }

        // ---------------------------------------------------------------- Emelio's helicopter

        private static ScriptedAircraft EscapeHelicopter(StringBuilder log)
        {
            var source = AssetDatabase.LoadAssetAtPath<GameObject>(HelicopterPath);
            if (source == null) { log.AppendLine("  missing " + HelicopterPath); return null; }
            GameObject copy = Object.Instantiate(source);
            try
            {
                copy.name = "EscapeHelicopter";
                copy.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                Strip(copy, new[] { "Camera", "Interaction Trigger", "EnterPoint", "ExitPoint" });
                // Solid like the one it stands in for (fuselage, tail boom, skids); only the boarding triggers go.
                foreach (Collider c in copy.GetComponentsInChildren<Collider>(true)) if (c.isTrigger) Object.DestroyImmediate(c);
                var body = copy.GetComponent<Rigidbody>() ?? copy.AddComponent<Rigidbody>();
                body.isKinematic = true;
                body.useGravity = false;
                AudioSource engine = copy.GetComponent<AudioSource>() ?? copy.GetComponentInChildren<AudioSource>(true);
                if (engine != null) { engine.playOnAwake = false; engine.spatialBlend = 1f; engine.maxDistance = 300f; }
                var spinners = new List<ScriptedAircraft.Spinner>();
                Transform main = Find(copy.transform, "Main_Rotor"), tail = Find(copy.transform, "Tail_Rotor");
                if (main != null) spinners.Add(new ScriptedAircraft.Spinner { part = main, axis = new Vector3(0f, 0f, 1f), degreesPerSecond = 2600f });
                if (tail != null) spinners.Add(new ScriptedAircraft.Spinner { part = tail, axis = new Vector3(1f, 0f, 0f), degreesPerSecond = 4200f });
                var aircraft = copy.AddComponent<ScriptedAircraft>();
                aircraft.EditorSetup(spinners.ToArray(), engine);
                GameObject prefab = PrefabUtility.SaveAsPrefabAsset(copy, EscapeHeliPath);
                log.AppendLine($"  {EscapeHeliPath}: {spinners.Count} rotors");
                return prefab.GetComponent<ScriptedAircraft>();
            }
            finally { Object.DestroyImmediate(copy); }
        }

        // Everything that drives, boards, shows on the map or takes damage goes (the model, colliders, rigidbody and sound stay).
        private static void Strip(GameObject copy, string[] childNames)
        {
            foreach (string child in childNames)
            {
                Transform t = Find(copy.transform, child);
                if (t != null && t != copy.transform) Object.DestroyImmediate(t.gameObject);
            }
            foreach (Camera cam in copy.GetComponentsInChildren<Camera>(true)) Object.DestroyImmediate(cam.gameObject);
            for (int pass = 0; pass < 6; pass++)
            {
                bool removed = false;
                foreach (MonoBehaviour m in copy.GetComponentsInChildren<MonoBehaviour>(true))
                {
                    if (m == null) continue;
                    Object.DestroyImmediate(m);
                    removed = true;
                }
                if (!removed) break;
            }
        }

        private static Transform Find(Transform root, string name)
        {
            if (root.name == name) return root;
            foreach (Transform child in root)
            {
                Transform found = Find(child, name);
                if (found != null) return found;
            }
            return null;
        }

        private static Bounds Bounds(GameObject go)
        {
            var b = new Bounds(go.transform.position, Vector3.zero);
            bool first = true;
            foreach (Renderer r in go.GetComponentsInChildren<Renderer>(true))
            {
                if (first) { b = r.bounds; first = false; }
                else b.Encapsulate(r.bounds);
            }
            b.center = go.transform.InverseTransformPoint(b.center);
            return b;
        }

        // ---------------------------------------------------------------- Lucas Ferro

        // Skin 5 in a grey suit: the accountant.
        private static MissionNpc Ferro(StringBuilder log)
        {
            var source = AssetDatabase.LoadAssetAtPath<GameObject>(MissionNpcBuilder.PrefabPath("Skin5"));
            if (source == null) { log.AppendLine("  missing " + MissionNpcBuilder.PrefabPath("Skin5")); return null; }
            GameObject instance = Object.Instantiate(source);
            try
            {
                instance.name = "MissionNpc_Ferro";
                foreach (Renderer r in instance.GetComponentsInChildren<Renderer>(true))
                {
                    Material[] materials = r.sharedMaterials;
                    for (int i = 0; i < materials.Length; i++)
                    {
                        Material m = materials[i];
                        if (m == null || !(m.name.EndsWith("_body") || m.name.EndsWith("_shorts"))) continue;
                        string part = m.name.EndsWith("_body") ? "body" : "shorts";
                        string path = NpcMaterialFolder + "/M_MissionNpc_Ferro_" + part + ".mat";
                        var grey = AssetDatabase.LoadAssetAtPath<Material>(path);
                        if (grey == null) { grey = new Material(m); AssetDatabase.CreateAsset(grey, path); }
                        else grey.CopyPropertiesFromMaterial(m);
                        grey.SetColor("_BaseColor", SuitGrey);
                        EditorUtility.SetDirty(grey);
                        materials[i] = grey;
                    }
                    r.sharedMaterials = materials;
                }
                GameObject prefab = PrefabUtility.SaveAsPrefabAsset(instance, FerroPath);
                log.AppendLine("  " + FerroPath);
                return prefab.GetComponent<MissionNpc>();
            }
            finally { Object.DestroyImmediate(instance); }
        }

        // ---------------------------------------------------------------- data

        private static BetrayalMissionData Data(RunawayPlane jet, ScriptedAircraft escape, MissionNpc ferro, StringBuilder log)
        {
            var data = AssetDatabase.LoadAssetAtPath<BetrayalMissionData>(DataPath);
            if (data == null)
            {
                data = ScriptableObject.CreateInstance<BetrayalMissionData>();
                AssetDatabase.CreateAsset(data, DataPath);
            }
            data.emelioPrefab = AssetDatabase.LoadAssetAtPath<MissionNpc>(EmelioPath);
            data.dexPrefab = AssetDatabase.LoadAssetAtPath<MissionNpc>(MissionNpcBuilder.PrefabPath("Skin4"));
            data.ratPrefab = ferro;
            data.objectiveMarkerPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(ObjectiveMarkerPath);
            data.hudPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(HudPath);
            data.jeepPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(JeepPath);
            data.jetPrefab = jet;
            data.helicopterPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(HelicopterPath);
            data.escapeHelicopterPrefab = escape;
            data.parachutePickupPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(ParachutePath);
            data.explosionPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(Effects + "VFX_CarExplosion.prefab");
            data.firePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(BigFirePath);
            data.explosionSound = AssetDatabase.LoadAssetAtPath<AudioClip>(ExplosionSoundPath);
            foreach (var pair in new (Object asset, string what)[] { (data.emelioPrefab, "Emelio"), (data.jeepPrefab, JeepPath), (data.helicopterPrefab, HelicopterPath),
                         (data.parachutePickupPrefab, ParachutePath), (data.explosionPrefab, "VFX_CarExplosion"), (data.firePrefab, BigFirePath) })
                if (pair.asset == null) log.AppendLine("  missing " + pair.what);

            data.callerName = "DON EMELIO";
            data.callLines = new[]
            {
                L("EMELIO", "Jason. I found the rat."),
                L("JASON", "Who?"),
                L("EMELIO", "Lucas Ferro. My accountant. He sold the ledgers to the police."),
                L("EMELIO", "He's at the airport. His plane leaves in minutes. Stop it."),
                L("JASON", "Stop a plane?"),
                L("EMELIO", "Ruiz left you a jeep at the gate. Be creative."),
            };
            data.notificationCaller = "RUIZ";
            data.notificationText = "Jeep's at the airport gate. Ferro's jet is heading for the runway. Move.";

            data.jeepPosition = JeepAtGate;
            data.jeepYaw = JeepYaw;
            data.jetStartPosition = JetStart;
            data.jetStartYaw = JetStartYaw;
            data.taxiPath = TaxiPath;
            data.runwayEnd = RunwayEnd;
            data.crashedJetPosition = CrashedJet;
            data.crashedJetYaw = 20f;
            data.airportLines = new[]
            {
                L("JASON", "There he is. A jet against a jeep. Fair fight."),
            };

            data.revealLines = new[]
            {
                L("FERRO", "Okay! Okay... don't shoot."),
                L("JASON", "Emelio says hello."),
                L("FERRO", "Emelio... You think you're his friend? He has no friends."),
                L("JASON", "The cops. Was it you?"),
                L("FERRO", "Somebody had to. He's moving a full load tonight."),
                L("FERRO", "The cocaine. All of it. It's in a helicopter at the port."),
                L("FERRO", "Police are guarding it. He wants someone else to take the risk."),
                L("JASON", "Then I'll take the helicopter."),
                L("FERRO", "Then you're a dead man. Like me."),
            };
            data.knockOutLine = L("JASON", "Not tonight. Sleep it off.");
            data.afterRevealLines = new[]
            {
                L("EMELIO", "Ferro?"),
                L("JASON", "Sleeping. He talked about a helicopter at the port."),
                L("EMELIO", "...Then bring it to me. The helipad on top of the tallest tower in the city. I'll be waiting."),
            };

            data.sceneHelicopterName = "Helicopter - Yatch_Port";
            data.helicopterPosition = PortHeli;
            data.helicopterYaw = PortHeliYaw;
            var guards = new List<Vector3>();
            for (int i = 0; i < 4; i++)
            {
                float a = (PortHeliYaw + 45f + i * 90f) * Mathf.Deg2Rad;
                guards.Add(Ground(PortHeli + new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a)) * 12f));
            }
            data.guardPositions = guards.ToArray();
            data.policeCars = 2;
            data.alarmRadius = 85f;
            data.alarmStars = 3;
            data.portLines = new[]
            {
                L("POLICE", "Hey! Step away from the helicopter!"),
            };

            data.flightLines = new[]
            {
                L("JASON", "Full load of the Don's money under my feet. Easy, Jason."),
            };

            data.betrayalLines = new[]
            {
                L("EMELIO", "Jason. Right on time. As always."),
                L("JASON", "Ferro said you'd never get your own hands dirty."),
                L("EMELIO", "Ferro talked too much. Like you, soon."),
            };
            data.escapeLines = new[]
            {
                L("DEX", "Hey, hotshot! Look down!"),
                L("EMELIO", "The cops know a driver ran my ledgers, my plane and my helicopter."),
                L("EMELIO", "They will find you here. In pieces."),
                L("EMELIO", "This building goes up in twenty seconds. Nothing personal."),
                L("JASON", "You set me up from the start."),
                L("EMELIO", "From the first race. Goodbye, Jason."),
            };

            data.countdownSeconds = 20f;
            data.endingLines = new[]
            {
                L("JASON", "He gave me twenty seconds."),
                L("JASON", "He should have made it ten."),
            };
            Tower(data, log);
            data.endCaptionTitle = "ALL NIGHT";
            data.endCaptionText = "Emelio got away. Jason didn't run.";
            EditorUtility.SetDirty(data);
            log.AppendLine("  " + DataPath);
            return data;
        }

        // ---------------------------------------------------------------- the tower: helideck, roof scene, leap

        [MenuItem("Tools/OpenworldCrime/Story/Chapter 6: Rebuild Tower Helideck And Roof Scene")]
        public static void TowerMenu() => Debug.Log(BuildTower());

        /// <summary>Only the helicopter deck, the poses and the places on the roof (the rest of the mission's data stays).</summary>
        public static string BuildTower()
        {
            var log = new StringBuilder("[BetrayalMissionBuilder] Tower\n");
            var data = AssetDatabase.LoadAssetAtPath<BetrayalMissionData>(DataPath);
            if (data == null) return "no " + DataPath + ": build the mission first";
            Tower(data, log);
            EditorUtility.SetDirty(data);
            AssetDatabase.SaveAssets();
            return log.ToString();
        }

        private static void Tower(BetrayalMissionData data, StringBuilder log)
        {
            float y = DeckTop.y;
            data.helideckPrefab = Helideck(log);
            data.helideckPosition = DeckTop;
            data.helipadPosition = DeckTop + new Vector3(-10f, 0f, 0f);
            data.landRadius = 9f;
            // Everybody stands east of the pad; Emelio's helicopter faces south, so the shots from the east see the side on
            // which POLICE reads the right way round (the model has it mirrored on the other one).
            data.escapeHelicopterYaw = 180f;
            data.emelioRoofPosition = new Vector3(-24.4f, y, 149.2f);
            data.dexRoofPosition = new Vector3(-24.8f, y, 151.1f);
            data.jasonRoofPosition = new Vector3(-28.6f, y, 149.7f);
            data.roofCamera = new Vector3(-21.4f, y + 3.06f, 157.2f);
            data.roofLookAt = new Vector3(-28.8f, y + 0.96f, 150.1f);
            data.liftOffCamera = new Vector3(-24.9f, y + 1.46f, 145.2f);
            data.escapeTarget = new Vector3(900f, 260f, -700f);
            data.parachutePosition = new Vector3(-15f, y, 154f);
            data.roofRadius = 45f;
            data.roofDrop = 5f;
            data.landedDrop = 12f;
            data.leapPoint = new Vector3(-15f, y, DeckTop.z - DeckSize.z * 0.5f);
            data.leapYaw = 180f;
            data.leapRunUp = 14f;
            data.leapRunSpeed = 8.2f;
            data.guideFallSpeed = 13f;
            // Over the deck first (the ones where he leaps), then down the south wall of the tower.
            data.explosionPoints = new[]
            {
                new Vector3(-18f, y + 0.6f, 146f),
                new Vector3(-10f, y + 0.6f, 143f),
                new Vector3(-26f, y + 0.6f, 142f),
                new Vector3(-20f, y + 0.6f, 158f),
                new Vector3(-38f, y + 0.6f, 150f),
                new Vector3(-48f, y + 0.6f, 141f),
                new Vector3(-12f, 131f, 141f),
                new Vector3(-46f, 131f, 141f),
                new Vector3(-28f, 121f, 139f),
                new Vector3(-16f, 111f, 139f),
                new Vector3(-40f, 101f, 139f),
            };
            data.endingCamera = new Vector3(38f, 118f, 72f);
            data.endingLookAt = new Vector3(-26f, 138f, 148f);

            data.pistolModel = PistolModel(log);
            data.aimArmsClip = Clip(PosesPath, "Aiming@Pistol", log);
            data.aimLegsClip = Clip(AimLegsPath, "AimedIdle", log);
            data.runClip = Clip(RunPath, "Sprint", log);   // he sprints to the edge
        }

        private static AnimationClip Clip(string path, string name, StringBuilder log)
        {
            foreach (Object o in AssetDatabase.LoadAllAssetsAtPath(path))
                if (o is AnimationClip clip && clip.name == name) return clip;
            log.AppendLine("  missing clip " + name + " in " + path);
            return null;
        }

        // The pistol's model only, pivot and barrel as Invector holds it.
        private static GameObject PistolModel(StringBuilder log)
        {
            var source = AssetDatabase.LoadAssetAtPath<GameObject>(PistolDisplayPath);
            if (source == null) { log.AppendLine("  missing " + PistolDisplayPath); return null; }
            GameObject copy = Object.Instantiate(source);
            try
            {
                copy.name = "CutscenePistol";
                foreach (Transform child in copy.GetComponentsInChildren<Transform>(true))
                    if (child != null && child != copy.transform && child.GetComponentInChildren<MeshRenderer>(true) == null) Object.DestroyImmediate(child.gameObject);
                return PrefabUtility.SaveAsPrefabAsset(copy, PistolModelPath);
            }
            finally { Object.DestroyImmediate(copy); }
        }

        // A helicopter deck on top of the tower's walls: slab, steel rim, yellow edge line, the H pad, corner lights, struts. Pivot
        // in the middle of its top.
        private static GameObject Helideck(StringBuilder log)
        {
            ProceduralArt.EnsureFolder(DeckMaterialFolder);
            Material concrete = DeckMaterial("M_Helideck_Concrete", new Color(0.36f, 0.37f, 0.39f), 0.15f, 0f);
            Material steel = DeckMaterial("M_Helideck_Steel", new Color(0.16f, 0.17f, 0.19f), 0.35f, 0f);
            Material yellow = DeckMaterial("M_Helideck_Yellow", new Color(0.95f, 0.72f, 0.08f), 0.2f, 0.25f);
            Material light = DeckMaterial("M_Helideck_Light", new Color(1f, 0.12f, 0.08f), 0.2f, 2.5f);
            var root = new GameObject("TowerHelideck");
            try
            {
                float hx = DeckSize.x * 0.5f, hz = DeckSize.z * 0.5f;
                Box(root, "Slab", new Vector3(0f, -DeckSize.y * 0.5f, 0f), DeckSize, concrete, true);
                foreach (float s in new[] { -1f, 1f })
                {
                    Box(root, "Rim Z", new Vector3(0f, -0.5f, s * (hz + 0.1f)), new Vector3(DeckSize.x + 0.4f, 0.9f, 0.2f), steel, false);
                    Box(root, "Rim X", new Vector3(s * (hx + 0.1f), -0.5f, 0f), new Vector3(0.2f, 0.9f, DeckSize.z), steel, false);
                    Box(root, "Line Z", new Vector3(0f, 0.01f, s * (hz - 0.6f)), new Vector3(DeckSize.x - 0.8f, 0.02f, 0.3f), yellow, false);
                    Box(root, "Line X", new Vector3(s * (hx - 0.6f), 0.01f, 0f), new Vector3(0.3f, 0.02f, DeckSize.z - 0.8f), yellow, false);
                    for (float x = -18f; x <= 18.1f; x += 12f)
                        Box(root, "Beam", new Vector3(x, -0.8f, s * (hz - 4f)), new Vector3(0.4f, 0.6f, 8f), steel, false);
                    foreach (float s2 in new[] { -1f, 1f })
                        Box(root, "Corner Light", new Vector3(s * (hx - 0.25f), 0.12f, s2 * (hz - 0.25f)), new Vector3(0.3f, 0.24f, 0.3f), light, false);
                }
                var pad = new GameObject("Pad H");
                pad.transform.SetParent(root.transform, false);
                pad.transform.localPosition = new Vector3(-10f, 0.03f, 0f);
                pad.transform.localScale = new Vector3(12.64f, 1f, 12.64f);
                pad.AddComponent<MeshFilter>().sharedMesh = AssetDatabase.LoadAssetAtPath<Mesh>(PadMeshPath);
                pad.AddComponent<MeshRenderer>().sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>(PadMaterialPath);
                GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, HelideckPath);
                log.AppendLine("  " + HelideckPath);
                return prefab;
            }
            finally { Object.DestroyImmediate(root); }
        }

        private static void Box(GameObject root, string name, Vector3 at, Vector3 size, Material material, bool solid)
        {
            GameObject box = GameObject.CreatePrimitive(PrimitiveType.Cube);
            box.name = name;
            box.transform.SetParent(root.transform, false);
            box.transform.localPosition = at;
            box.transform.localScale = size;
            box.GetComponent<MeshRenderer>().sharedMaterial = material;
            if (!solid) Object.DestroyImmediate(box.GetComponent<Collider>());
        }

        private static Material DeckMaterial(string name, Color color, float smoothness, float glow)
        {
            string path = DeckMaterialFolder + "/" + name + ".mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                AssetDatabase.CreateAsset(material, path);
            }
            material.SetColor("_BaseColor", color);
            material.SetFloat("_Smoothness", smoothness);
            if (glow > 0f)
            {
                material.EnableKeyword("_EMISSION");
                material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
                material.SetColor("_EmissionColor", color * glow);
            }
            EditorUtility.SetDirty(material);
            return material;
        }

        private static Vector3 Ground(Vector3 p)
        {
            if (Physics.Raycast(p + Vector3.up * 4f, Vector3.down, out RaycastHit hit, 12f, ~((1 << 2) | (1 << 19)), QueryTriggerInteraction.Ignore))
                return hit.point;
            return p;
        }

        private static MissionLine L(string speaker, string line) => new MissionLine { speaker = speaker, line = line };
    }
}
