using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Invector;
using Invector.vCharacterController;
using OpenworldCrime.Police;
using OpenworldCrime.Story.Missions;
using OpenworldCrime.UI;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using UnityEngine.AI;

namespace OpenworldCrime.EditorTools.Story
{
    /// <summary>
    /// Builds everything Chapter 3 "The List" needs (menu Tools > OpenworldCrime > Story > Build Chapter 3 Mission (The List);
    /// re-runnable, overwrites its own assets only). Needs the Chapter 2 build (mission NPCs, mission HUD) and the police build
    /// (pistol, muzzle flash / tracer materials, officer animator) to exist. Nothing in the open scene is changed or saved.
    /// - Animator MissionHostile.controller: the mission NPC states (Idle / Talk / Listen / Sit) + the officers' Locomotion blend
    ///   ("Speed") + Invector's Death clip, and the officers' upper-body pistol layer (Aim / Shoot);
    /// - hostile prefabs (Assets/_Project/Prefabs/Story/Hostiles): copies of the mission NPC skins with Invector health
    ///   (vHealthController, head hitbox x3, hit particles copied from the street officer), a NavMeshAgent and
    ///   <see cref="MissionHostile"/>; guards also get the officers' pistol;
    /// - art: the "emilioMission" blip (Assets/MissionAssets/emilioMission.png, cut round with a transparent outside), a target glyph;
    /// - prefabs: the "emilioMission" marker (red ground marker + EM blip), the target marker (red arrow + blip, follows him), the
    ///   guard blip;
    /// - data Assets/_Project/Data/Story/Missions/Chapter3_HitList.asset and Resources/Story/HitListMission.prefab, which
    ///   GameplayRuntimeAddons puts under ///Manager/// at run time.
    /// </summary>
    public static class HitListMissionBuilder
    {
        private const string ArtFolder = "Assets/_Project/Art/Story/Missions";
        private const string PrefabFolder = "Assets/_Project/Prefabs/Story/Missions";
        private const string HostileFolder = "Assets/_Project/Prefabs/Story/Hostiles";
        private const string DataFolder = "Assets/_Project/Data/Story/Missions";
        private const string AnimationFolder = "Assets/_Project/Animations/Story";
        private const string DataPath = DataFolder + "/Chapter3_HitList.asset";
        private const string MissionPrefabPath = "Assets/_Project/Resources/" + HitListMission.ResourcePath + ".prefab";
        private const string ControllerPath = AnimationFolder + "/MissionHostile.controller";
        private const string NpcControllerPath = AnimationFolder + "/MissionNpc.controller";
        private const string HudPath = PrefabFolder + "/MissionHud.prefab";
        private const string EmilioSourcePath = "Assets/MissionAssets/emilioMission.png";
        private const string StreetOfficerPath = "Assets/_Project/Prefabs/Pedestrians/Ped_Police_2.prefab";
        private const string DeathClipFile = "Assets/Invector-3rdPersonController/Basic Locomotion/3D Models/Animations/Basic_Actions.fbx";
        private const string UpperBodyMask = "Assets/Invector-3rdPersonController/Basic Locomotion/Animator/AvatarMasks/UpperBody.mask";

        /// <summary>The map marker's name, as the story calls it.</summary>
        public const string MeetingMarkerName = "emilioMission";

        private static readonly Color EmilioRed = new Color(0.93f, 0.08f, 0.08f, 1f);
        private static readonly Color BlipBackground = new Color(0.08f, 0.08f, 0.08f, 0.92f);

        [MenuItem("Tools/OpenworldCrime/Story/Build Chapter 3 Mission (The List)")]
        public static void Menu() => Debug.Log(Build());

        public static string Build()
        {
            var log = new StringBuilder("[HitListMissionBuilder]\n");
            ProceduralArt.EnsureFolder(ArtFolder);
            ProceduralArt.EnsureFolder(PrefabFolder);
            ProceduralArt.EnsureFolder(HostileFolder);
            ProceduralArt.EnsureFolder(DataFolder);
            ProceduralArt.EnsureFolder("Assets/_Project/Resources/Story");

            AnimatorController controller = BuildController(log);
            if (controller == null) return log.ToString();
            var settings = AssetDatabase.LoadAssetAtPath<PoliceSettings>(PoliceSystemBuilder.SettingsPath);
            LayerMask blockers = settings != null ? settings.sightBlockers : (LayerMask)1;

            MissionHostile targetA = BuildHostile("Target_Skin3", "Skin3", false, controller, blockers, log);
            MissionHostile targetB = BuildHostile("Target_Skin5", "Skin5", false, controller, blockers, log);
            MissionHostile targetC = BuildHostile("Target_Skin4", "Skin4", true, controller, blockers, log);   // Big Sal fights back
            MissionHostile guardA = BuildHostile("Guard_Skin2", "Skin2", true, controller, blockers, log);
            MissionHostile guardB = BuildHostile("Guard_Skin3", "Skin3", true, controller, blockers, log);

            Sprite emilio = EmilioBlip(log);
            Sprite crosshair = PackageDropMissionBuilder.Glyph("BlipTarget", TargetGlyph);
            GameObject meetingMarker = MeetingMarker(emilio, log);
            GameObject targetMarker = TargetMarker(crosshair, log);
            GameObject guardBlip = GuardBlip(log);

            HitListMissionData data = Data(meetingMarker, targetMarker, guardBlip, targetA, targetB, targetC, guardA, guardB, log);
            var root = new GameObject("Hit List Mission");
            try
            {
                root.AddComponent<HitListMission>().EditorSetup(data);
                PrefabUtility.SaveAsPrefabAsset(root, MissionPrefabPath);
                log.AppendLine("  " + MissionPrefabPath);
            }
            finally { Object.DestroyImmediate(root); }
            AssetDatabase.SaveAssets();
            log.AppendLine(OpenworldCrime.EditorTools.StoryVoiceAssigner.Apply());   // the lines were written anew: their recordings again
            return log.ToString();
        }

        // ---------------------------------------------------------------- data

        private static HitListMissionData Data(GameObject meetingMarker, GameObject targetMarker, GameObject guardBlip,
            MissionHostile targetA, MissionHostile targetB, MissionHostile targetC, MissionHostile guardA, MissionHostile guardB, StringBuilder log)
        {
            var data = AssetDatabase.LoadAssetAtPath<HitListMissionData>(DataPath);
            if (data == null)
            {
                data = ScriptableObject.CreateInstance<HitListMissionData>();
                AssetDatabase.CreateAsset(data, DataPath);
            }
            data.contactPrefab = AssetDatabase.LoadAssetAtPath<MissionNpc>(MissionNpcBuilder.PrefabPath("Skin1"));   // Ruiz, as in Chapter 2
            data.meetingMarkerPrefab = meetingMarker;
            data.targetMarkerPrefab = targetMarker;
            data.guardBlipPrefab = guardBlip;
            data.hudPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(HudPath);
            data.reward = 8000;
            data.gunMoney = 700;

            // Mia's ride: replaces MiaRideMission's lines 0..13 (call, pick-up, two chats, drop-off). Her last line ends it.
            data.rideLines = new[]
            {
                L("MIA", "Jason. You alive?"),                                                      // 0  call
                L("JASON", "Still breathing. What's up?"),                                          // 1
                L("MIA", "I need a ride across town. Pick me up?"),                                 // 2
                L("JASON", "Where are you?"),                                                       // 3
                L("MIA", "Sending my location. Don't keep me waiting."),                            // 4
                L("MIA", "There you are. Drive. You look like hell."),                              // 5  pick-up
                L("JASON", "Get in. I've got news."),                                               // 6
                L("MIA", "So talk. Who's got you this jumpy?"),                                     // 7  chat 1
                L("JASON", "A stranger found me. Knew my name. He works for Don Emelio."),          // 8
                L("MIA", "Emelio? Tell me you said no."),                                           // 9  chat 2
                L("JASON", "I ran one job. Boat, packages, no questions. He paid."),                // 10
                L("MIA", "Jason... people who work for Emelio don't get to quit."),                 // 11 drop-off
                L("JASON", "I know. I'll keep my eyes open."),                                      // 12
                L("MIA", "Take care. We have a lot to do here."),                                   // 13
            };

            data.notificationCaller = "UNKNOWN NUMBER";
            data.notificationText = "Don Emelio has another job. Ruiz is waiting. Look for EM on your map.";
            data.meetingPosition = new Vector3(449f, 27.75f, 352f);
            data.meetingYaw = 180f;
            data.briefingLines = new[]
            {
                L("RUIZ", "Jason. The Don hasn't stopped talking about the boat."),
                L("JASON", "Good for him. What does he want now?"),
                L("RUIZ", "Three men took Emelio's money and sold his name to the cops."),
                L("JASON", "And he wants them... gone."),
                L("RUIZ", "Today. Their faces are on your phone."),
                L("JASON", "I don't even own a gun."),
                L("RUIZ", "Then buy one. The gun shop will open its door for you now. Emelio made a call."),
                L("RUIZ", "The third one, Sal, never walks alone. His boys shoot first."),
                L("JASON", "Anything else?"),
                L("RUIZ", "Yes. Don't miss."),
            };
            data.cashLines = new[]
            {
                L("RUIZ", "And you look broke. Here. Buy something that goes bang."),
            };

            data.targets = new[]
            {
                new HitListTarget
                {
                    name = "Nico Varga", prefab = targetA, activity = MissionHostile.Activity.Sit,
                    position = new Vector3(-355f, 28.05f, 409f), yaw = 91f, seatDrop = 0.45f, health = 70,
                    killedText = "Nico won't talk to anyone again.",
                },
                new HitListTarget
                {
                    name = "Tony Reyes", prefab = targetB, activity = MissionHostile.Activity.Talk,
                    position = new Vector3(265.6f, 27.74f, -688f), yaw = 200f, health = 70,   // east pavement of the corner block
                    killedText = "Tony's last call just ended.",
                },
                new HitListTarget
                {
                    name = "Big Sal", prefab = targetC, activity = MissionHostile.Activity.Talk,
                    // On the pavement in front of building12 (its wall at x 943, the road from x 949): all of them out on it.
                    position = new Vector3(946f, 27.75f, 258f), yaw = 55f, health = 110,
                    killedText = "Sal's boys can go home now.",
                    guards = new[]
                    {
                        new HitListGuard { prefab = guardA, offset = new Vector3(1.3f, 0f, 0.9f), yaw = 235f, activity = MissionHostile.Activity.Listen },
                        new HitListGuard { prefab = guardB, offset = new Vector3(-1.4f, 0f, -1.3f), yaw = 90f, activity = MissionHostile.Activity.Stand },
                        new HitListGuard { prefab = guardA, offset = new Vector3(0.6f, 0f, 2.8f), yaw = 20f, activity = MissionHostile.Activity.Stand },
                    },
                },
            };
            data.targetsText = "Nico Varga - on a bench, west side.\nTony Reyes - on the phone, south side.\nBig Sal - east side, with his boys.";
            data.passedText = "Three for three. The Don is pleased. Keep your phone on. - R";
            EditorUtility.SetDirty(data);
            log.AppendLine("  " + DataPath);
            return data;
        }

        private static MissionLine L(string speaker, string line) => new MissionLine { speaker = speaker, line = line };

        // ---------------------------------------------------------------- animator

        private static AnimatorController BuildController(StringBuilder log)
        {
            var npc = AssetDatabase.LoadAssetAtPath<AnimatorController>(NpcControllerPath);
            var police = AssetDatabase.LoadAssetAtPath<AnimatorController>(PoliceSystemBuilder.ControllerPath);
            AnimationClip death = AssetDatabase.LoadAllAssetsAtPath(DeathClipFile).OfType<AnimationClip>().FirstOrDefault(c => c.name == "Death");
            if (npc == null || police == null || death == null)
            {
                log.AppendLine($"  MISSING: mission NPC controller {npc != null}, police controller {police != null}, Death clip {death != null}");
                return null;
            }
            var npcMotions = new Dictionary<string, Motion>();
            foreach (ChildAnimatorState s in npc.layers[0].stateMachine.states) npcMotions[s.state.name] = s.state.motion;
            BlendTree policeTree = null;
            foreach (ChildAnimatorState s in police.layers[0].stateMachine.states) if (s.state.name == "Locomotion") policeTree = s.state.motion as BlendTree;
            Motion aim = null, shot = null;
            foreach (ChildAnimatorState s in police.layers[1].stateMachine.states)
            {
                if (s.state.name == "Aim") aim = s.state.motion;
                else if (s.state.name == "Shoot") shot = s.state.motion;
            }

            if (AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath) == null) AnimatorController.CreateAnimatorControllerAtPath(ControllerPath);
            var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);
            while (controller.layers.Length > 0) controller.RemoveLayer(0);
            foreach (AnimatorControllerParameter p in controller.parameters.ToArray()) controller.RemoveParameter(p);
            foreach (Object sub in AssetDatabase.LoadAllAssetsAtPath(ControllerPath))
                if (sub is BlendTree || sub is AnimatorState || sub is AnimatorStateMachine || sub is AnimatorStateTransition) Object.DestroyImmediate(sub, true);

            controller.AddParameter("Speed", AnimatorControllerParameterType.Float);
            controller.AddLayer("Base");
            AnimatorControllerLayer[] layers = controller.layers;
            layers[0].iKPass = true;   // look at the player
            controller.layers = layers;
            AnimatorStateMachine machine = controller.layers[0].stateMachine;
            AnimatorState idle = null;
            foreach (string name in new[] { MissionNpc.IdleState, MissionNpc.TalkState, MissionNpc.ListenState, MissionNpc.SitState })
            {
                AnimatorState state = machine.AddState(name);
                state.motion = npcMotions.TryGetValue(name, out Motion m) ? m : null;
                if (name == MissionNpc.IdleState) idle = state;
            }
            AnimatorState locomotion = controller.CreateBlendTreeInController("Locomotion", out BlendTree tree, 0);
            tree.blendType = BlendTreeType.Simple1D;
            tree.blendParameter = "Speed";
            tree.useAutomaticThresholds = false;
            if (policeTree != null) foreach (ChildMotion child in policeTree.children) tree.AddChild(child.motion, child.threshold);
            AnimatorState dying = machine.AddState("Death");
            dying.motion = death;
            machine.defaultState = idle;

            var armsMachine = new AnimatorStateMachine { name = "Arms", hideFlags = HideFlags.HideInHierarchy };
            AssetDatabase.AddObjectToAsset(armsMachine, controller);
            controller.AddLayer(new AnimatorControllerLayer
            {
                name = "Arms",
                avatarMask = AssetDatabase.LoadAssetAtPath<AvatarMask>(UpperBodyMask),
                blendingMode = AnimatorLayerBlendingMode.Override,
                defaultWeight = 0f,
                stateMachine = armsMachine
            });
            AnimatorState aimState = armsMachine.AddState("Aim");
            aimState.motion = aim;
            AnimatorState shootState = armsMachine.AddState("Shoot");
            shootState.motion = shot;
            AnimatorStateTransition back = shootState.AddTransition(aimState);
            back.hasExitTime = true;
            back.exitTime = 0.85f;
            back.duration = 0.08f;
            armsMachine.defaultState = aimState;
            EditorUtility.SetDirty(controller);
            log.AppendLine("  " + ControllerPath);
            return controller;
        }

        // ---------------------------------------------------------------- hostile prefabs

        private static MissionHostile BuildHostile(string id, string skin, bool armed, AnimatorController controller, LayerMask blockers, StringBuilder log)
        {
            var source = AssetDatabase.LoadAssetAtPath<GameObject>(MissionNpcBuilder.PrefabPath(skin));
            if (source == null) { log.AppendLine("  missing " + MissionNpcBuilder.PrefabPath(skin)); return null; }
            GameObject instance = Object.Instantiate(source);
            try
            {
                instance.name = "MissionHostile_" + id;
                var npc = instance.GetComponent<MissionNpc>();
                if (npc != null) Object.DestroyImmediate(npc);
                var animator = instance.GetComponent<Animator>();
                animator.runtimeAnimatorController = controller;
                animator.applyRootMotion = false;
                animator.cullingMode = AnimatorCullingMode.CullUpdateTransforms;

                // Body: the head stays out of the capsule so a shot there reaches the head hitbox.
                var capsule = instance.GetComponent<CapsuleCollider>();
                if (capsule == null) capsule = instance.AddComponent<CapsuleCollider>();
                capsule.center = new Vector3(0f, 0.74f, 0f);
                capsule.height = 1.48f;
                capsule.radius = 0.3f;
                var body = instance.GetComponent<Rigidbody>();
                if (body == null) body = instance.AddComponent<Rigidbody>();
                body.isKinematic = true;
                body.useGravity = false;

                var health = instance.AddComponent<vHealthController>();
                var healthSo = new SerializedObject(health);
                healthSo.FindProperty("_maxHealth").intValue = 100;
                healthSo.ApplyModifiedPropertiesWithoutUndo();

                Transform headBone = animator.GetBoneTransform(HumanBodyBones.Head);
                var head = new GameObject("Head Hitbox");
                head.layer = LayerMask.NameToLayer("BodyPart") >= 0 ? LayerMask.NameToLayer("BodyPart") : 0;
                head.transform.SetParent(headBone != null ? headBone : instance.transform, false);
                head.transform.position = (headBone != null ? headBone.position : instance.transform.position + Vector3.up * 1.6f) + Vector3.up * 0.07f;
                var sphere = head.AddComponent<SphereCollider>();
                sphere.radius = 0.13f;
                var receiver = head.AddComponent<vDamageReceiver>();
                receiver.damageMultiplier = 3f;
                receiver.targetReceiver = instance;

                // Blood on hits: the street officer's Invector hit particles.
                var officer = AssetDatabase.LoadAssetAtPath<GameObject>(StreetOfficerPath);
                var particles = officer != null ? officer.GetComponent<vHitDamageParticle>() : null;
                if (particles != null) EditorUtility.CopySerialized(particles, instance.AddComponent<vHitDamageParticle>());

                var agent = instance.AddComponent<NavMeshAgent>();
                agent.radius = 0.35f;
                agent.height = 1.8f;
                agent.baseOffset = 0f;
                agent.angularSpeed = 540f;
                agent.acceleration = 14f;
                agent.obstacleAvoidanceType = ObstacleAvoidanceType.LowQualityObstacleAvoidance;
                agent.avoidancePriority = 45;
                agent.enabled = false;

                PoliceSidearm sidearm = null;
                GameObject weaponModel = null;
                if (armed)
                {
                    var flash = AssetDatabase.LoadAssetAtPath<Material>(PoliceSystemBuilder.FlashMaterialPath);
                    var tracer = AssetDatabase.LoadAssetAtPath<Material>(PoliceSystemBuilder.TracerMaterialPath);
                    sidearm = PoliceSystemBuilder.BuildPistol(instance, animator, flash, tracer, out weaponModel);
                    weaponModel.name = "Pistol";
                }

                var hostile = instance.AddComponent<MissionHostile>();
                hostile.EditorSetup(animator, health, capsule, sphere, agent, sidearm, weaponModel, blockers);
                string path = HostileFolder + "/MissionHostile_" + id + ".prefab";
                GameObject prefab = PrefabUtility.SaveAsPrefabAsset(instance, path);
                log.AppendLine("  " + path);
                return prefab.GetComponent<MissionHostile>();
            }
            finally { Object.DestroyImmediate(instance); }
        }

        // ---------------------------------------------------------------- markers / blips

        // The user's EM badge: the red disc cut out of its black square, 128 px with a soft transparent edge.
        private static Sprite EmilioBlip(StringBuilder log)
        {
            string path = ArtFolder + "/BlipEmilioMission.png";
            if (!File.Exists(EmilioSourcePath)) { log.AppendLine("  missing " + EmilioSourcePath); return null; }
            var source = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            source.LoadImage(File.ReadAllBytes(EmilioSourcePath));
            // The disc: bounding box of the red pixels.
            int minX = source.width, maxX = 0, minY = source.height, maxY = 0;
            Color32[] px = source.GetPixels32();
            for (int y = 0; y < source.height; y += 2)
                for (int x = 0; x < source.width; x += 2)
                {
                    Color32 c = px[y * source.width + x];
                    if (c.r > 150 && c.g < 90 && c.b < 90)
                    {
                        if (x < minX) minX = x; if (x > maxX) maxX = x;
                        if (y < minY) minY = y; if (y > maxY) maxY = y;
                    }
                }
            float cx = (minX + maxX) * 0.5f, cy = (minY + maxY) * 0.5f;
            float radius = Mathf.Max(maxX - minX, maxY - minY) * 0.5f;
            ProceduralArt.SaveTexture(path, 128, 128, (u, v) =>
            {
                float dx = (u - 0.5f) * 2f, dy = (v - 0.5f) * 2f;
                float r = Mathf.Sqrt(dx * dx + dy * dy);
                Color c = source.GetPixelBilinear((cx + dx * radius) / source.width, (cy + dy * radius) / source.height);
                // A thin white rim so the badge reads on the dark map.
                float rim = Mathf.Clamp01((r - 0.9f) / 0.03f);
                c = Color.Lerp(c, Color.white, rim);
                c.a = Mathf.Clamp01((1f - r) / 0.03f);
                return c;
            }, sprite: true, maxSize: 128);
            Object.DestroyImmediate(source);
            log.AppendLine("  " + path + $" (disc at {cx:F0},{cy:F0} r {radius:F0})");
            return AssetDatabase.LoadAssetAtPath<Sprite>(path);
        }

        // Red ground marker (copy of the shop marker) whose map blip is the EM badge, named "emilioMission".
        private static GameObject MeetingMarker(Sprite emilio, StringBuilder log)
        {
            GameObject prefab = PackageDropMissionBuilder.Marker(MeetingMarkerName, null, 36f, 1f, EmilioRed, "MissionMarker_Red_", log);
            if (prefab == null) return null;
            string path = AssetDatabase.GetAssetPath(prefab);
            GameObject root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                var so = new SerializedObject(root.GetComponent<MapBlip>());
                so.FindProperty("icon").objectReferenceValue = null;
                so.FindProperty("backgroundSprite").objectReferenceValue = emilio;
                so.FindProperty("backgroundColour").colorValue = Color.white;
                so.FindProperty("size").floatValue = 36f;
                so.ApplyModifiedPropertiesWithoutUndo();
                return PrefabUtility.SaveAsPrefabAsset(root, path);
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }

        // Over a target's head: only the red bobbing arrow of the marker, and a red blip that follows him.
        private static GameObject TargetMarker(Sprite crosshair, StringBuilder log)
        {
            GameObject prefab = PackageDropMissionBuilder.Marker("MissionMarker_Target", crosshair, 24f, 0.8f, EmilioRed, "MissionMarker_Red_", log);
            if (prefab == null) return null;
            string path = AssetDatabase.GetAssetPath(prefab);
            GameObject root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                foreach (string part in new[] { "Ring", "Column", "Marker Ring", "Marker Column" })
                {
                    Transform t = root.transform.Find(part);
                    if (t != null) Object.DestroyImmediate(t.gameObject);
                }
                var so = new SerializedObject(root.GetComponent<MapBlip>());
                so.FindProperty("backgroundColour").colorValue = EmilioRed;
                so.FindProperty("iconColour").colorValue = Color.white;
                so.FindProperty("tracksMovement").boolValue = true;
                so.ApplyModifiedPropertiesWithoutUndo();
                // The marker's own "hide when the player stands on it" would hide the arrow over a target he walks up to.
                var marker = root.GetComponent<OpenworldCrime.Interiors.EntryMarker>();
                if (marker != null)
                {
                    var m = new SerializedObject(marker);
                    m.FindProperty("hideWhenPlayerWithin").floatValue = 0f;
                    m.FindProperty("arrowHeight").floatValue = 2.3f;
                    m.ApplyModifiedPropertiesWithoutUndo();
                }
                string children = string.Join(", ", root.GetComponentsInChildren<Transform>(true).Where(t => t.parent == root.transform).Select(t => t.name));
                log.AppendLine("    target marker parts: " + children);
                return PrefabUtility.SaveAsPrefabAsset(root, path);
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }

        private static GameObject GuardBlip(StringBuilder log)
        {
            var root = new GameObject("MissionBlip_Guard");
            try
            {
                var blip = root.AddComponent<MapBlip>();
                var so = new SerializedObject(blip);
                so.FindProperty("icon").objectReferenceValue = null;
                so.FindProperty("backgroundColour").colorValue = new Color(0.85f, 0.1f, 0.1f, 0.95f);
                so.FindProperty("size").floatValue = 11f;
                so.FindProperty("tracksMovement").boolValue = true;
                so.ApplyModifiedPropertiesWithoutUndo();
                string path = PrefabFolder + "/MissionBlip_Guard.prefab";
                GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, path);
                log.AppendLine("  " + path);
                return prefab;
            }
            finally { Object.DestroyImmediate(root); }
        }

        // A crosshair: ring and four ticks.
        private static float TargetGlyph(float x, float y)
        {
            float r = Mathf.Sqrt(x * x + y * y);
            float ring = Mathf.Clamp01((0.1f - Mathf.Abs(r - 0.52f)) / 0.03f);
            float ticks = Mathf.Max(
                Mathf.Max(ProceduralArt.Segment(x, y, new Vector2(0f, 0.3f), new Vector2(0f, 0.85f), 0.08f), ProceduralArt.Segment(x, y, new Vector2(0f, -0.3f), new Vector2(0f, -0.85f), 0.08f)),
                Mathf.Max(ProceduralArt.Segment(x, y, new Vector2(0.3f, 0f), new Vector2(0.85f, 0f), 0.08f), ProceduralArt.Segment(x, y, new Vector2(-0.3f, 0f), new Vector2(-0.85f, 0f), 0.08f)));
            float dot = Mathf.Clamp01((0.1f - r) / 0.03f);
            return Mathf.Max(ring, Mathf.Max(ticks, dot));
        }
    }
}
