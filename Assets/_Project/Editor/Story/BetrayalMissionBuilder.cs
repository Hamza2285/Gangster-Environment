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
        private static readonly Vector3 JetStart = new Vector3(-652f, 27.75f, -95f);      // the north end of the taxiway, clear of the parked jet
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
        // Pad 4 of the City 15 rooftop helipads: the roof is at y 71.94, ~24 m north, 26 m south, 10 m west and 38 m east of it.
        private static readonly Vector3 Helipad = new Vector3(-36.7f, 71.94f, -220.4f);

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
                // No colliders: it lifts straight out of Jason's way.
                foreach (Collider c in copy.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(c);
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
                L("EMELIO", "...Then bring it to me. The helipad on the tower downtown. I'll be waiting."),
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

            data.helipadPosition = Helipad;
            data.landRadius = 8f;
            data.flightLines = new[]
            {
                L("JASON", "Full load of the Don's money under my feet. Easy, Jason."),
            };

            data.emelioRoofPosition = new Vector3(-30.2f, 71.94f, -229.5f);
            data.dexRoofPosition = new Vector3(-28.2f, 71.94f, -227.6f);
            data.jasonRoofPosition = new Vector3(-33.6f, 71.94f, -225.6f);
            data.roofCamera = new Vector3(-42.5f, 74.6f, -236.5f);
            data.roofLookAt = new Vector3(-31.2f, 72.9f, -227.2f);
            data.liftOffCamera = new Vector3(-26.5f, 73.4f, -233.5f);
            data.escapeTarget = new Vector3(900f, 180f, -700f);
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
            data.parachutePosition = new Vector3(-38f, 71.94f, -208f); // on the solid top roof, clear of the terrace edge
            data.roofRadius = 45f;
            data.roofDrop = 5f;
            data.landedDrop = 12f;
            // Corners and edges of the roof first, then the lower terrace and down the walls (all measured on the
            // building's colliders so no blast hangs in mid-air).
            float roof = Helipad.y + 0.6f;
            data.explosionPoints = new[]
            {
                new Vector3(-36.7f, roof, -220.4f),
                new Vector3(-44f, roof, -238f),
                new Vector3(-38f, roof, -201f),
                new Vector3(-30f, roof, -228f),
                new Vector3(-45f, roof, -220f),
                new Vector3(-20f, 68.2f, -220f),
                new Vector3(-6f, 69.9f, -214f),
                new Vector3(-47.3f, 62f, -223.2f),
                new Vector3(-19.6f, 58f, -243f),
                new Vector3(-44.9f, 52f, -215.5f),
                new Vector3(-9.6f, 54f, -234.2f),
            };
            data.endingCamera = new Vector3(-70f, 31f, -300f);
            data.endingLookAt = new Vector3(-30f, 62f, -222f);
            data.endingLines = new[]
            {
                L("JASON", "He gave me twenty seconds."),
                L("JASON", "He should have made it ten."),
            };
            data.endCaptionTitle = "ALL NIGHT";
            data.endCaptionText = "Emelio got away. Jason didn't run.";
            EditorUtility.SetDirty(data);
            log.AppendLine("  " + DataPath);
            return data;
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
