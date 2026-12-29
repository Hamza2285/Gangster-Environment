using System.IO;
using System.Text;
using OpenworldCrime.Story.Missions;
using OpenworldCrime.UI;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;

namespace OpenworldCrime.EditorTools.Story
{
    /// <summary>
    /// Builds everything Chapter 4 "The Delivery" needs (menu Tools > OpenworldCrime > Story > Build Chapter 4 Mission (The Delivery);
    /// re-runnable, overwrites its own assets only). Needs the Chapter 2 build (mission NPCs, markers, mission HUD). Reads the open
    /// gameplay scene's colliders for the club wall (the sign), nothing in the scene is changed or saved.
    /// - Don Emelio: the Skin_3 mission NPC (face uncovered) in a black outfit (tinted copies of its body / shorts materials);
    ///   Dex is the Skin 4 NPC, Emelio's men at the docks Skin 5 and Skin 2, Ruiz Skin 1 as before;
    /// - art from the user's Assets/MissionAssets/Royal Aces and Golden Crown.png (the file itself is not re-imported): the round
    ///   map blip of the meeting and the board on the club wall (unlit, 512 px);
    /// - prefabs: the Royal Aces meeting marker (gold ground marker + crown blip), the club board, the meter bar on the mission HUD;
    /// - data Assets/_Project/Data/Story/Missions/Chapter4_Delivery.asset and Resources/Story/DeliveryMission.prefab, which
    ///   GameplayRuntimeAddons puts under ///Manager/// at run time.
    /// </summary>
    public static class DeliveryMissionBuilder
    {
        private const string ArtFolder = "Assets/_Project/Art/Story/Missions";
        private const string MaterialFolder = "Assets/_Project/Materials/Story";
        private const string NpcMaterialFolder = "Assets/_Project/Materials/Characters/MissionNpcs";
        private const string PrefabFolder = "Assets/_Project/Prefabs/Story/Missions";
        private const string DataFolder = "Assets/_Project/Data/Story/Missions";
        private const string DataPath = DataFolder + "/Chapter4_Delivery.asset";
        private const string MissionPrefabPath = "Assets/_Project/Resources/" + DeliveryMission.ResourcePath + ".prefab";
        private const string HudPath = PrefabFolder + "/MissionHud.prefab";
        private const string ObjectiveMarkerPath = PrefabFolder + "/MissionMarker_Objective.prefab";
        private const string CarPath = "Assets/_Project/Prefabs/Vehicles/Drivable/Drivable_GWagon.prefab";
        private const string LogoSourcePath = "Assets/MissionAssets/Royal Aces and Golden Crown.png";
        private const string EmelioPrefabPath = PrefabFolder + "/MissionNpc_Emelio.prefab";
        private const string SignPrefabPath = PrefabFolder + "/RoyalAcesSign.prefab";

        private static readonly Color Gold = new Color(1f, 0.76f, 0.2f, 1f);
        private static readonly Color SuitBlack = new Color(0.13f, 0.13f, 0.14f, 1f);

        // Places measured in the city.
        // The roads there carry traffic southbound on the kerb lane: both cars face south (yaw 180).
        private static readonly Vector3 ClubCar = new Vector3(749.2f, 27.67f, 172.5f);   // kerb lane south of the club entrance
        private static readonly Vector3 Emelio = new Vector3(753.4f, 27.74f, 167.6f);
        private static readonly Vector3 Dex = new Vector3(754.0f, 27.74f, 169.8f);   // street side of the railing (x 755), behind Emelio
        private static readonly Vector3 Ruiz = new Vector3(751.4f, 27.74f, 160.4f);
        private static readonly Vector3 JasonAtMeeting = new Vector3(753.8f, 27.74f, 164.0f);   // clear of the street light at (751.9, 164.2)
        private static readonly Vector3 DropOff = new Vector3(-299.5f, 27.67f, 296.0f);   // beach road beside the waterfront warehouse
        private static readonly Vector3 JasonAtDocks = new Vector3(-293.0f, 27.74f, 293.6f);
        private static readonly Vector3 DockManA = new Vector3(-292.6f, 27.74f, 289.6f);
        private static readonly Vector3 DockManB = new Vector3(-290.9f, 27.74f, 291.1f);

        [MenuItem("Tools/OpenworldCrime/Story/Build Chapter 4 Mission (The Delivery)")]
        public static void Menu() => Debug.Log(Build());

        public static string Build()
        {
            var log = new StringBuilder("[DeliveryMissionBuilder]\n");
            ProceduralArt.EnsureFolder(ArtFolder);
            ProceduralArt.EnsureFolder(MaterialFolder);
            ProceduralArt.EnsureFolder(PrefabFolder);
            ProceduralArt.EnsureFolder(DataFolder);
            ProceduralArt.EnsureFolder("Assets/_Project/Resources/Story");

            EnsureHudMeter(log);
            MissionNpc emelio = EmelioPrefab(log);
            Texture2D logo = LogoTexture(log);
            Sprite crown = CrownBlip(log);
            GameObject meetingMarker = MeetingMarker(crown, log);
            GameObject sign = Sign(logo, log);

            DeliveryMissionData data = Data(emelio, meetingMarker, sign, log);
            var root = new GameObject("Delivery Mission");
            try
            {
                root.AddComponent<DeliveryMission>().EditorSetup(data);
                PrefabUtility.SaveAsPrefabAsset(root, MissionPrefabPath);
                log.AppendLine("  " + MissionPrefabPath);
            }
            finally { Object.DestroyImmediate(root); }
            AssetDatabase.SaveAssets();
            log.AppendLine(OpenworldCrime.EditorTools.StoryVoiceAssigner.Apply());   // the lines were written anew: their recordings again
            return log.ToString();
        }

        // ---------------------------------------------------------------- data

        private static DeliveryMissionData Data(MissionNpc emelio, GameObject meetingMarker, GameObject sign, StringBuilder log)
        {
            var data = AssetDatabase.LoadAssetAtPath<DeliveryMissionData>(DataPath);
            if (data == null)
            {
                data = ScriptableObject.CreateInstance<DeliveryMissionData>();
                AssetDatabase.CreateAsset(data, DataPath);
            }
            data.emelioPrefab = emelio;
            data.dexPrefab = AssetDatabase.LoadAssetAtPath<MissionNpc>(MissionNpcBuilder.PrefabPath("Skin4"));
            data.ruizPrefab = AssetDatabase.LoadAssetAtPath<MissionNpc>(MissionNpcBuilder.PrefabPath("Skin1"));
            data.dockManPrefabA = AssetDatabase.LoadAssetAtPath<MissionNpc>(MissionNpcBuilder.PrefabPath("Skin5"));
            data.dockManPrefabB = AssetDatabase.LoadAssetAtPath<MissionNpc>(MissionNpcBuilder.PrefabPath("Skin2"));
            data.carPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(CarPath);
            data.carColourIndex = PaintIndex(data.carPrefab, "Black");
            data.meetingMarkerPrefab = meetingMarker;
            data.objectiveMarkerPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(ObjectiveMarkerPath);
            data.signPrefab = sign;
            data.hudPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(HudPath);
            data.reward = 10000;

            data.callerName = "RUIZ";
            data.callLines = new[]
            {
                L("RUIZ", "Jason. The Don wants to meet you. Tonight."),
                L("JASON", "Tonight I was planning to sleep."),
                L("RUIZ", "Sleep tomorrow. Royal Aces, by the club. Don't make him wait."),
            };
            data.notificationCaller = "RUIZ";
            data.notificationText = "Royal Aces, next to the club. The Don is waiting. Look for the crown on your map.";

            // The meeting: Emelio on the pavement by his car, Dex at his back, Ruiz at the car's nose; Jason walks up from the road.
            data.carPosition = ClubCar;
            data.carYaw = 180f;
            data.emelioPosition = Emelio;
            data.emelioYaw = Yaw(Emelio, JasonAtMeeting);
            data.dexPosition = Dex;
            data.dexYaw = Yaw(Dex, JasonAtMeeting);
            data.ruizPosition = Ruiz;
            data.ruizYaw = Yaw(Ruiz, JasonAtMeeting);
            data.jasonStandPosition = JasonAtMeeting;
            Vector3 wall = ClubWall(new Vector3(745f, 31f, 163.5f), log);
            data.signPosition = wall;
            data.signYaw = 90f;   // the board's face looks west, onto the street
            data.establishingCamera = new Vector3(742.6f, 29.9f, 157.4f);
            data.establishingLookAt = new Vector3(752.4f, 28.8f, 167.4f);
            // From the pavement: low over the road the lit drain grate filled the bottom of the shot.
            data.trunkCamera = new Vector3(752.8f, 29.5f, 179.0f);
            data.trunkLookAt = new Vector3(749.4f, 28.4f, 174.3f);
            data.meetingRadius = 4.6f;
            data.meetingLines = new[]
            {
                L("EMELIO", "Jason. Three names, three graves. You work clean."),          // 0 wide shot
                L("JASON", "You pay on time. I like that."),
                L("DEX", "He got lucky, Don. Lucky runs out."),
                L("EMELIO", "Dex doesn't like you. Dex doesn't like anybody."),
                L("EMELIO", "This car has a locked trunk. Drive it to the docks."),
                L("EMELIO", "Don't open it. Don't stop."),                                 // 5 trunk shot
                L("JASON", "What's in it?"),
                L("EMELIO", "Nothing a driver needs to know."),
                L("DEX", "Scratch the paint and I bury you in it."),
                L("RUIZ", "Keys are in it. Our people wait at the warehouse on the water."),
            };
            data.trunkShotLine = 5;

            // The drive.
            data.dropOffPosition = DropOff;
            data.dropOffYaw = 180f;
            data.dropOffRadius = 7f;
            data.tipOffAtShare = 0.45f;
            data.tipOffMaxSeconds = 80f;
            data.tipOffStars = 3;
            data.ambushCars = 2;
            data.ambushDistance = 220f;
            data.abandonSeconds = 30f;
            data.tipOffLines = new[]
            {
                L("RUIZ (PHONE)", "Jason! Somebody talked. The cops know about the car."),
                L("JASON", "Somebody? Four people knew."),
                L("RUIZ (PHONE)", "Ask later. Lose them. Don't bring them to the docks."),
            };
            data.lostCopsLines = new[] { L("RUIZ (PHONE)", "Clean. Now get that car to the water.") };

            // The drop-off: Jason out on the pavement, Marco and Tito come to him, then go round to the trunk.
            data.dropJasonPosition = JasonAtDocks;
            data.dropJasonYaw = Yaw(JasonAtDocks, Vector3.Lerp(DockManA, DockManB, 0.5f));
            data.dockManAPosition = DockManA;
            data.dockManAYaw = Yaw(DockManA, JasonAtDocks);
            data.dockManBPosition = DockManB;
            data.dockManBYaw = Yaw(DockManB, JasonAtDocks);
            data.dockManATrunkPosition = new Vector3(-298.0f, 27.67f, 299.4f);
            data.dockManBTrunkPosition = new Vector3(-301.1f, 27.67f, 299.4f);
            data.dropTrunkLookAt = new Vector3(-299.5f, 28.5f, 298.4f);
            data.dropTrunkCamera = new Vector3(-305.4f, 29.6f, 302.6f);
            data.dropJasonAwayPosition = new Vector3(-292.2f, 27.74f, 279.0f);
            data.dropOffLines = new[]
            {
                L("MARCO", "You're late."),
                L("JASON", "Traffic. Blue lights, sirens. You know how it is."),
                L("TITO", "Trunk still shut?"),
                L("JASON", "Never touched it."),
                L("MARCO", "Good. Leave the keys. Walk away, don't look back."),
            };
            data.trunkLines = new[]
            {
                L("TITO", "Easy with those. Half the precinct is in these books."),
                L("MARCO", "Then don't drop them."),
            };

            data.bossCallerName = "DON EMELIO";
            data.passedCallLines = new[]
            {
                L("DON EMELIO", "You didn't open it. Good."),
                L("JASON", "Somebody tipped off the cops."),
                L("DON EMELIO", "I know. I will find out who. Your money is waiting for you."),
            };
            data.passedText = "The Don is happy with you. Keep your phone on. - R";
            EditorUtility.SetDirty(data);
            log.AppendLine($"  {DataPath}: car colour {data.carColourIndex}, sign at {data.signPosition:F2}");
            return data;
        }

        private static MissionLine L(string speaker, string line) => new MissionLine { speaker = speaker, line = line };

        private static float Yaw(Vector3 from, Vector3 to)
        {
            Vector3 d = to - from;
            d.y = 0f;
            return d.sqrMagnitude < 0.0001f ? 0f : Quaternion.LookRotation(d).eulerAngles.y;
        }

        private static int PaintIndex(GameObject car, string colour)
        {
            var paint = car != null ? car.GetComponent<OpenworldCrime.Vehicles.VehiclePaintVariants>() : null;
            if (paint == null) return -1;
            SerializedProperty names = new SerializedObject(paint).FindProperty("colourNames");
            for (int i = 0; names != null && i < names.arraySize; i++)
                if (names.GetArrayElementAtIndex(i).stringValue == colour) return i;
            return -1;
        }

        // The club's street wall south of the entrance (the open scene's colliders): the board hangs 5 cm off it.
        private static Vector3 ClubWall(Vector3 from, StringBuilder log)
        {
            if (Physics.Raycast(from, Vector3.right, out RaycastHit hit, 25f, ~((1 << 2) | (1 << 19)), QueryTriggerInteraction.Ignore))
                return new Vector3(hit.point.x - 0.06f, from.y, from.z);
            log.AppendLine("  club wall not found (is the gameplay scene open?): sign at a default spot");
            return new Vector3(756.13f, from.y, from.z);
        }

        // ---------------------------------------------------------------- HUD

        private static void EnsureHudMeter(StringBuilder log)
        {
            if (AssetDatabase.LoadAssetAtPath<GameObject>(HudPath) == null) { log.AppendLine("  missing " + HudPath + " (build Chapter 2 first)"); return; }
            GameObject root = PrefabUtility.LoadPrefabContents(HudPath);
            try
            {
                var view = root.GetComponent<MissionHudView>();
                if (view == null) return;
                // Rebuilt every time so a layout change in AddMeter reaches the existing HUD.
                Transform old = root.transform.Find("Meter");
                if (old != null) Object.DestroyImmediate(old.gameObject);
                PackageDropMissionBuilder.AddMeter((RectTransform)root.transform, view, Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"));
                Transform fade = root.transform.Find("Fade");
                if (fade != null) fade.SetAsLastSibling();
                PrefabUtility.SaveAsPrefabAsset(root, HudPath);
                log.AppendLine("  " + HudPath + ": meter (re)built");
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }

        // ---------------------------------------------------------------- Don Emelio

        // Skin_3 (no mask, the face shows) in black: the boss among the mission skins.
        private static MissionNpc EmelioPrefab(StringBuilder log)
        {
            var source = AssetDatabase.LoadAssetAtPath<GameObject>(MissionNpcBuilder.PrefabPath("Skin3"));
            if (source == null) { log.AppendLine("  missing " + MissionNpcBuilder.PrefabPath("Skin3")); return null; }
            GameObject instance = Object.Instantiate(source);
            try
            {
                instance.name = "MissionNpc_Emelio";
                foreach (Renderer r in instance.GetComponentsInChildren<Renderer>(true))
                {
                    Material[] materials = r.sharedMaterials;
                    for (int i = 0; i < materials.Length; i++)
                    {
                        Material m = materials[i];
                        if (m == null || !(m.name.EndsWith("_body") || m.name.EndsWith("_shorts"))) continue;
                        string part = m.name.EndsWith("_body") ? "body" : "shorts";
                        string path = NpcMaterialFolder + "/M_MissionNpc_Emelio_" + part + ".mat";
                        var dark = AssetDatabase.LoadAssetAtPath<Material>(path);
                        if (dark == null) { dark = new Material(m); AssetDatabase.CreateAsset(dark, path); }
                        else dark.CopyPropertiesFromMaterial(m);
                        dark.SetColor("_BaseColor", SuitBlack);
                        if (dark.HasProperty("_Smoothness")) dark.SetFloat("_Smoothness", 0.45f);
                        EditorUtility.SetDirty(dark);
                        materials[i] = dark;
                    }
                    r.sharedMaterials = materials;
                }
                GameObject prefab = PrefabUtility.SaveAsPrefabAsset(instance, EmelioPrefabPath);
                log.AppendLine("  " + EmelioPrefabPath);
                return prefab.GetComponent<MissionNpc>();
            }
            finally { Object.DestroyImmediate(instance); }
        }

        // ---------------------------------------------------------------- Royal Aces art

        private static Texture2D LoadLogo(StringBuilder log)
        {
            if (!File.Exists(LogoSourcePath)) { log.AppendLine("  missing " + LogoSourcePath); return null; }
            var source = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            source.LoadImage(File.ReadAllBytes(LogoSourcePath));
            return source;
        }

        // The whole logo at 512 px for the board (the user's file stays as it is).
        private static Texture2D LogoTexture(StringBuilder log)
        {
            Texture2D source = LoadLogo(log);
            if (source == null) return null;
            string path = ArtFolder + "/RoyalAcesSign.png";
            ProceduralArt.SaveTexture(path, 512, 512, (u, v) => source.GetPixelBilinear(u, v), sprite: false, maxSize: 512);
            Object.DestroyImmediate(source);
            log.AppendLine("  " + path);
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        // Round map blip: the crown and the aces cut out of the logo, with a thin gold rim.
        private static Sprite CrownBlip(StringBuilder log)
        {
            Texture2D source = LoadLogo(log);
            if (source == null) return null;
            string path = ArtFolder + "/BlipRoyalAces.png";
            const float centreU = 0.5f, centreV = 0.56f, radius = 0.4f;
            ProceduralArt.SaveTexture(path, 128, 128, (u, v) =>
            {
                float dx = (u - 0.5f) * 2f, dy = (v - 0.5f) * 2f;
                float r = Mathf.Sqrt(dx * dx + dy * dy);
                Color c = source.GetPixelBilinear(centreU + dx * radius, centreV + dy * radius);
                c = Color.Lerp(c, Gold, Mathf.Clamp01((r - 0.88f) / 0.03f));
                c.a = Mathf.Clamp01((1f - r) / 0.03f);
                return c;
            }, sprite: true, maxSize: 128);
            Object.DestroyImmediate(source);
            log.AppendLine("  " + path);
            return AssetDatabase.LoadAssetAtPath<Sprite>(path);
        }

        // Gold ground marker whose map blip is the Royal Aces badge.
        private static GameObject MeetingMarker(Sprite crown, StringBuilder log)
        {
            GameObject prefab = PackageDropMissionBuilder.Marker("MissionMarker_RoyalAces", null, 38f, 1f, Gold, "MissionMarker_Gold_", log);
            if (prefab == null) return null;
            string path = AssetDatabase.GetAssetPath(prefab);
            GameObject root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                var so = new SerializedObject(root.GetComponent<MapBlip>());
                so.FindProperty("icon").objectReferenceValue = null;
                so.FindProperty("backgroundSprite").objectReferenceValue = crown;
                so.FindProperty("backgroundColour").colorValue = Color.white;
                so.FindProperty("size").floatValue = 38f;
                so.ApplyModifiedPropertiesWithoutUndo();
                return PrefabUtility.SaveAsPrefabAsset(root, path);
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }

        // A 2.4 m board in a dark gold frame (no colliders, no shadows), its face toward the root's -z (the data's yaw turns it to the street).
        private static GameObject Sign(Texture2D logo, StringBuilder log)
        {
            Material face = ProceduralArt.Unlit(MaterialFolder + "/M_RoyalAcesSign.mat", Color.white, logo);
            Material frame = ProceduralArt.Lit(MaterialFolder + "/M_RoyalAcesSignFrame.mat", new Color(0.32f, 0.22f, 0.06f, 1f), null, 0.6f, 0.8f);
            var root = new GameObject("RoyalAcesSign");
            try
            {
                GameObject board = GameObject.CreatePrimitive(PrimitiveType.Quad);
                board.name = "Board";
                Object.DestroyImmediate(board.GetComponent<Collider>());
                board.transform.SetParent(root.transform, false);
                board.transform.localScale = new Vector3(2.4f, 2.4f, 1f);
                SetRenderer(board, face);

                GameObject back = GameObject.CreatePrimitive(PrimitiveType.Cube);
                back.name = "Frame";
                Object.DestroyImmediate(back.GetComponent<Collider>());
                back.transform.SetParent(root.transform, false);
                back.transform.localPosition = new Vector3(0f, 0f, 0.05f);
                back.transform.localScale = new Vector3(2.62f, 2.62f, 0.08f);
                SetRenderer(back, frame);

                GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, SignPrefabPath);
                log.AppendLine("  " + SignPrefabPath);
                return prefab;
            }
            finally { Object.DestroyImmediate(root); }
        }

        private static void SetRenderer(GameObject go, Material material)
        {
            var r = go.GetComponent<MeshRenderer>();
            r.sharedMaterial = material;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.lightProbeUsage = LightProbeUsage.Off;
            r.reflectionProbeUsage = ReflectionProbeUsage.Off;
        }
    }
}
