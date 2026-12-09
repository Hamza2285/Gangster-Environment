using System.Collections.Generic;
using System.IO;
using System.Text;
using OpenworldCrime.Story.Missions;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using UnityEngine.Rendering;

namespace OpenworldCrime.EditorTools.Story
{
    /// <summary>
    /// Mission characters from Assets/MissionAssets (menu Tools > OpenworldCrime > Story > Build Mission NPCs; re-runnable).
    /// The FBX files are not changed, only their import settings:
    /// - models "Skin 1", "Skin 2", "Skin_3", "Skin_4", "Skin_5" import as Humanoid (their own avatar, UE-style skeleton);
    /// - textures: base colour and normal at 1024 (Android ASTC 6x6); metallic / mixed AO / roughness are packed into one
    ///   mask per part (R metallic, G occlusion, A smoothness = 1 - roughness) so a URP Lit material reads them from a single
    ///   texture (metallic map + occlusion map slots), saved under Assets/_Project/Art/MissionNpcs;
    /// - skin folders: "Skin N" dresses the matching model (Skin 1 -> Skin 1.fbx, Skin 2 -> Skin 2.fbx, Skin 4 -> Skin_4.fbx,
    ///   Skin 5 -> Skin_5.fbx). Parts a folder does not have (head, hair, sneakers, backpack) come from Skin 1, which has them all.
    ///   Skin_3 has no folder: it wears Skin 1's textures throughout;
    /// - Animator controller MissionNpc.controller: Idle (Mixamo idle), Talk / Listen (the pedestrians' generic talk clips baked
    ///   to Humanoid muscle curves), Sit (the club's humanoid sit clip), IK pass on (look at, pick-up reach);
    /// - one prefab per skin (Assets/_Project/Prefabs/Story/MissionNpcs/MissionNpc_SkinN.prefab) with <see cref="MissionNpc"/>.
    /// </summary>
    public static class MissionNpcBuilder
    {
        private const string SourceFolder = "Assets/MissionAssets";
        private const string ArtFolder = "Assets/_Project/Art/MissionNpcs";
        private const string MaterialFolder = "Assets/_Project/Materials/Characters/MissionNpcs";
        private const string PrefabFolder = "Assets/_Project/Prefabs/Story/MissionNpcs";
        private const string AnimationFolder = "Assets/_Project/Animations/Story";
        private const string ControllerPath = AnimationFolder + "/MissionNpc.controller";
        private const string IdleClipFile = "Assets/Animation/idle.fbx";
        private const string SitClipPath = "Assets/_Project/Animations/Club/ClubSit_Male.anim";
        private const string TalkSourceFile = "Assets/PopulationSystem/Animations/man/man_talk1.FBX";
        private const string ListenSourceFile = "Assets/PopulationSystem/Animations/man/man_listen.FBX";
        // Humanoid model with the pedestrians' Bip01 skeleton: generic pedestrian clips are sampled on it (as the club does).
        private const string SamplingModelPath = "Assets/Player/Models/Female/casual07_f/casual07_f.FBX";
        private const string FallbackFolder = "Skin 1";
        private const int TextureSize = 1024;

        private sealed class Skin
        {
            public string id;          // prefab suffix
            public string model;       // FBX file name
            public string folder;      // texture folder (null: none)
            public string maskPart;    // mask texture prefix in that folder
        }

        private static readonly Skin[] Skins =
        {
            new Skin { id = "Skin1", model = "Skin 1.fbx", folder = "Skin 1", maskPart = "Mask" },
            new Skin { id = "Skin2", model = "Skin 2.fbx", folder = "Skin 2", maskPart = "Mask_V2" },
            new Skin { id = "Skin3", model = "Skin_3.fbx", folder = null, maskPart = "Mask" },
            new Skin { id = "Skin4", model = "Skin_4.fbx", folder = "Skin 4", maskPart = "Mask" },
            new Skin { id = "Skin5", model = "Skin_5.fbx", folder = "Skin 5", maskPart = "Mask" },
        };

        /// <summary>Prefab path of a skin ("Skin1" ... "Skin5").</summary>
        public static string PrefabPath(string skinId) => PrefabFolder + "/MissionNpc_" + skinId + ".prefab";

        [MenuItem("Tools/OpenworldCrime/Story/Build Mission NPCs")]
        public static void Menu() => Debug.Log(Build());

        public static string Build()
        {
            var log = new StringBuilder("[MissionNpcBuilder]\n");
            ProceduralArt.EnsureFolder(ArtFolder);
            ProceduralArt.EnsureFolder(MaterialFolder);
            ProceduralArt.EnsureFolder(PrefabFolder);
            ProceduralArt.EnsureFolder(AnimationFolder);

            AnimatorController controller = BuildController(log);
            var materials = new Dictionary<string, Material>();
            foreach (Skin skin in Skins)
            {
                string modelPath = SourceFolder + "/" + skin.model;
                if (!ImportHumanoid(modelPath, log)) continue;
                BuildPrefab(skin, modelPath, controller, materials, log);
            }
            AssetDatabase.SaveAssets();
            return log.ToString();
        }

        // ---------------------------------------------------------------- model import

        private static bool ImportHumanoid(string path, StringBuilder log)
        {
            if (!(AssetImporter.GetAtPath(path) is ModelImporter importer)) { log.AppendLine("  missing " + path); return false; }
            bool changed = false;
            if (importer.animationType != ModelImporterAnimationType.Human)
            {
                importer.animationType = ModelImporterAnimationType.Human;
                importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
                changed = true;
            }
            if (importer.importAnimation) { importer.importAnimation = false; changed = true; }
            if (importer.materialImportMode != ModelImporterMaterialImportMode.None) { importer.materialImportMode = ModelImporterMaterialImportMode.None; changed = true; }
            if (importer.importCameras || importer.importLights) { importer.importCameras = false; importer.importLights = false; changed = true; }
            if (changed) importer.SaveAndReimport();
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            Avatar avatar = null;
            foreach (Object o in AssetDatabase.LoadAllAssetsAtPath(path)) if (o is Avatar a) avatar = a;
            bool human = avatar != null && avatar.isValid && avatar.isHuman;
            log.AppendLine($"  {Path.GetFileName(path)}: humanoid avatar {(human ? "OK" : "FAILED")}");
            return model != null && human;
        }

        // ---------------------------------------------------------------- prefab

        private static void BuildPrefab(Skin skin, string modelPath, AnimatorController controller, Dictionary<string, Material> materials, StringBuilder log)
        {
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(modelPath);
            Avatar avatar = null;
            foreach (Object o in AssetDatabase.LoadAllAssetsAtPath(modelPath)) if (o is Avatar a) avatar = a;

            var instance = (GameObject)PrefabUtility.InstantiatePrefab(model);
            try
            {
                instance.name = "MissionNpc_" + skin.id;
                var parts = new StringBuilder();
                foreach (SkinnedMeshRenderer r in instance.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                {
                    string part = PartOf(r.name, skin);
                    Material m = part != null ? MaterialFor(skin, part, materials, log) : null;
                    if (m != null) r.sharedMaterial = m;
                    r.shadowCastingMode = ShadowCastingMode.On;
                    r.skinnedMotionVectors = false;
                    r.updateWhenOffscreen = false;
                    parts.Append(r.name).Append("=").Append(m != null ? m.name : "(none)").Append(", ");
                }

                Animator animator = instance.GetComponent<Animator>();
                if (animator == null) animator = instance.AddComponent<Animator>();
                animator.avatar = avatar;
                animator.runtimeAnimatorController = controller;
                animator.applyRootMotion = false;
                animator.cullingMode = AnimatorCullingMode.CullUpdateTransforms;

                var capsule = instance.GetComponent<CapsuleCollider>();
                if (capsule == null) capsule = instance.AddComponent<CapsuleCollider>();
                capsule.center = new Vector3(0f, 0.9f, 0f);
                capsule.height = 1.8f;
                capsule.radius = 0.3f;

                MissionNpc npc = instance.GetComponent<MissionNpc>();
                if (npc == null) npc = instance.AddComponent<MissionNpc>();
                npc.EditorSetup(animator);

                string path = PrefabPath(skin.id);
                PrefabUtility.SaveAsPrefabAsset(instance, path);
                log.AppendLine($"  {path}: {parts}");
            }
            finally { Object.DestroyImmediate(instance); }
        }

        // Renderer name -> texture part name.
        private static string PartOf(string rendererName, Skin skin)
        {
            string n = rendererName.ToLowerInvariant();
            if (n.StartsWith("backpack")) return "backpack";
            if (n.StartsWith("body")) return "body";
            if (n.StartsWith("boots")) return "sneakers";
            if (n.StartsWith("hair")) return "Hair3";
            if (n.StartsWith("head")) return "Head";
            if (n.StartsWith("mask")) return skin.maskPart;
            if (n.StartsWith("shorts")) return "shorts";
            return null;
        }

        // ---------------------------------------------------------------- materials / textures

        private static Material MaterialFor(Skin skin, string part, Dictionary<string, Material> cache, StringBuilder log)
        {
            string folder = skin.folder != null && File.Exists(TexturePath(skin.folder, part, "Base_Color")) ? skin.folder : FallbackFolder;
            if (!File.Exists(TexturePath(folder, part, "Base_Color"))) { log.AppendLine($"  no textures for {part} ({skin.id})"); return null; }
            string key = folder + "/" + part;
            if (cache.TryGetValue(key, out Material cached)) return cached;

            string tag = folder.Replace(" ", "");
            Texture2D baseMap = PrepareTexture(TexturePath(folder, part, "Base_Color"), TextureKind.Color);
            Texture2D normal = PrepareTexture(TexturePath(folder, part, "Normal_OpenGL"), TextureKind.Normal);
            Texture2D mask = PackMask(folder, part, tag);
            bool cutout = part == "Hair3" && (AssetImporter.GetAtPath(TexturePath(folder, part, "Base_Color")) as TextureImporter).DoesSourceTextureHaveAlpha();

            Material m = ProceduralArt.Material($"{MaterialFolder}/M_MissionNpc_{tag}_{part}.mat", ProceduralArt.LitShader);
            m.SetColor("_BaseColor", Color.white);
            m.SetTexture("_BaseMap", baseMap);
            m.SetTexture("_BumpMap", normal);
            m.SetFloat("_BumpScale", 1f);
            SetKeyword(m, "_NORMALMAP", normal != null);
            // One packed mask: metallic (R) + smoothness (A) through the metallic map, occlusion (G) through the occlusion map.
            m.SetTexture("_MetallicGlossMap", mask);
            m.SetTexture("_OcclusionMap", mask);
            m.SetFloat("_Smoothness", 1f);
            m.SetFloat("_SmoothnessTextureChannel", 0f);
            m.SetFloat("_OcclusionStrength", 1f);
            m.SetFloat("_WorkflowMode", 1f);
            SetKeyword(m, "_METALLICSPECGLOSSMAP", mask != null);
            SetKeyword(m, "_OCCLUSIONMAP", mask != null);
            m.SetFloat("_AlphaClip", cutout ? 1f : 0f);
            m.SetFloat("_Cutoff", 0.45f);
            SetKeyword(m, "_ALPHATEST_ON", cutout);
            m.SetFloat("_Cull", cutout ? (float)CullMode.Off : (float)CullMode.Back);
            m.renderQueue = cutout ? (int)RenderQueue.AlphaTest : (int)RenderQueue.Geometry;
            m.SetOverrideTag("RenderType", cutout ? "TransparentCutout" : "Opaque");
            m.SetFloat("_ReceiveShadows", 1f);
            m.SetFloat("_SpecularHighlights", 1f);
            m.SetFloat("_EnvironmentReflections", 1f);
            m.enableInstancing = true;
            EditorUtility.SetDirty(m);
            cache[key] = m;
            return m;
        }

        private static void SetKeyword(Material m, string keyword, bool on)
        {
            if (on) m.EnableKeyword(keyword); else m.DisableKeyword(keyword);
        }

        private static string TexturePath(string folder, string part, string map) => $"{SourceFolder}/{folder}/{part}_{map}.tga";

        private enum TextureKind { Color, Normal, Data }

        // Import settings for mobile: 1024, mipmaps, ASTC 6x6 on Android (data maps linear; they are only read when packing).
        private static Texture2D PrepareTexture(string path, TextureKind kind)
        {
            if (!(AssetImporter.GetAtPath(path) is TextureImporter importer)) return null;
            bool changed = false;
            TextureImporterType type = kind == TextureKind.Normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            if (importer.textureType != type) { importer.textureType = type; changed = true; }
            bool srgb = kind == TextureKind.Color;
            if (importer.sRGBTexture != srgb) { importer.sRGBTexture = srgb; changed = true; }
            if (importer.maxTextureSize != TextureSize) { importer.maxTextureSize = TextureSize; changed = true; }
            if (!importer.mipmapEnabled) { importer.mipmapEnabled = true; changed = true; }
            changed |= SetAndroid(importer, TextureSize);
            if (changed) importer.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        private static bool SetAndroid(TextureImporter importer, int size)
        {
            TextureImporterPlatformSettings android = importer.GetPlatformTextureSettings("Android");
            if (android.overridden && android.maxTextureSize == size && android.format == TextureImporterFormat.ASTC_6x6) return false;
            android.overridden = true;
            android.maxTextureSize = size;
            android.format = TextureImporterFormat.ASTC_6x6;
            importer.SetPlatformTextureSettings(android);
            return true;
        }

        private static Texture2D PackMask(string folder, string part, string tag)
        {
            string outFolder = ArtFolder + "/" + tag;
            ProceduralArt.EnsureFolder(outFolder);
            string outPath = $"{outFolder}/{part}_Mask.png";
            Texture2D metallic = PrepareTexture(TexturePath(folder, part, "Metallic"), TextureKind.Data);
            Texture2D occlusion = PrepareTexture(TexturePath(folder, part, "Mixed_AO"), TextureKind.Data);
            Texture2D roughness = PrepareTexture(TexturePath(folder, part, "Roughness"), TextureKind.Data);
            if (metallic == null && occlusion == null && roughness == null) return null;

            Color[] m = ReadBack(metallic, Color.black), ao = ReadBack(occlusion, Color.white), r = ReadBack(roughness, new Color(0.7f, 0.7f, 0.7f));
            var packed = new Color[m.Length];
            for (int i = 0; i < packed.Length; i++) packed[i] = new Color(m[i].r, ao[i].r, 0f, 1f - r[i].r);
            var tex = new Texture2D(TextureSize, TextureSize, TextureFormat.RGBA32, false, true);
            tex.SetPixels(packed);
            tex.Apply();
            File.WriteAllBytes(outPath, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(outPath, ImportAssetOptions.ForceUpdate);
            var importer = (TextureImporter)AssetImporter.GetAtPath(outPath);
            importer.textureType = TextureImporterType.Default;
            importer.sRGBTexture = false;
            importer.alphaSource = TextureImporterAlphaSource.FromInput;
            importer.alphaIsTransparency = false;
            importer.mipmapEnabled = true;
            importer.maxTextureSize = TextureSize;
            SetAndroid(importer, TextureSize);
            importer.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(outPath);
        }

        // GPU read-back at the packing size (the sources need not be readable).
        private static Color[] ReadBack(Texture2D source, Color fallback)
        {
            var result = new Color[TextureSize * TextureSize];
            if (source == null)
            {
                for (int i = 0; i < result.Length; i++) result[i] = fallback;
                return result;
            }
            RenderTexture rt = RenderTexture.GetTemporary(TextureSize, TextureSize, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear);
            RenderTexture previous = RenderTexture.active;
            Graphics.Blit(source, rt);
            RenderTexture.active = rt;
            var read = new Texture2D(TextureSize, TextureSize, TextureFormat.RGBA32, false, true);
            read.ReadPixels(new Rect(0, 0, TextureSize, TextureSize), 0, 0);
            read.Apply();
            RenderTexture.active = previous;
            RenderTexture.ReleaseTemporary(rt);
            result = read.GetPixels();
            Object.DestroyImmediate(read);
            return result;
        }

        // ---------------------------------------------------------------- animation

        private static AnimatorController BuildController(StringBuilder log)
        {
            AnimationClip idle = FindClip(IdleClipFile);
            AnimationClip sit = AssetDatabase.LoadAssetAtPath<AnimationClip>(SitClipPath);
            AnimationClip talk = BakeHumanoid(FindClip(TalkSourceFile), AnimationFolder + "/MissionNpc_Talk.anim", log);
            AnimationClip listen = BakeHumanoid(FindClip(ListenSourceFile), AnimationFolder + "/MissionNpc_Listen.anim", log);

            AnimatorController controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);
            if (controller == null) controller = AnimatorController.CreateAnimatorControllerAtPath(ControllerPath);
            AnimatorControllerLayer[] layers = controller.layers;
            layers[0].iKPass = true;
            controller.layers = layers;
            AnimatorStateMachine machine = controller.layers[0].stateMachine;
            foreach (ChildAnimatorState s in machine.states) machine.RemoveState(s.state);
            AnimatorState idleState = AddState(machine, MissionNpc.IdleState, idle, new Vector3(300f, 0f));
            AddState(machine, MissionNpc.TalkState, talk != null ? talk : idle, new Vector3(300f, 80f));
            AddState(machine, MissionNpc.ListenState, listen != null ? listen : idle, new Vector3(300f, 160f));
            AddState(machine, MissionNpc.SitState, sit, new Vector3(300f, 240f));
            machine.defaultState = idleState;
            EditorUtility.SetDirty(controller);
            log.AppendLine($"  {ControllerPath}: idle {(idle != null)}, talk {(talk != null)}, listen {(listen != null)}, sit {(sit != null)}");
            return controller;
        }

        private static AnimatorState AddState(AnimatorStateMachine machine, string name, Motion motion, Vector3 position)
        {
            AnimatorState state = machine.AddState(name, position);
            state.motion = motion;
            state.writeDefaultValues = true;
            state.iKOnFeet = false;
            return state;
        }

        private static AnimationClip FindClip(string file)
        {
            foreach (Object o in AssetDatabase.LoadAllAssetsAtPath(file))
                if (o is AnimationClip clip && !clip.name.StartsWith("__preview__")) return clip;
            return null;
        }

        /// <summary>
        /// Samples a Generic clip of the pedestrians' Bip01 skeleton onto a Humanoid model of that skeleton and stores Humanoid
        /// muscle curves (loops; retargets to any Humanoid), like the club's sit clips. Body stays in place, its yaw is dropped.
        /// </summary>
        private static AnimationClip BakeHumanoid(AnimationClip source, string outPath, StringBuilder log)
        {
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(SamplingModelPath);
            Animator modelAnimator = model != null ? model.GetComponent<Animator>() : null;
            if (source == null || modelAnimator == null || modelAnimator.avatar == null) { log.AppendLine("  missing bake source for " + outPath); return AssetDatabase.LoadAssetAtPath<AnimationClip>(outPath); }
            Avatar avatar = modelAnimator.avatar;
            var go = Object.Instantiate(model, Vector3.zero, Quaternion.identity);
            go.name = model.name;
            go.hideFlags = HideFlags.HideAndDontSave;
            Object.DestroyImmediate(go.GetComponent<Animator>());
            try
            {
                var handler = new HumanPoseHandler(avatar, go.transform);
                var pose = new HumanPose();
                int muscles = HumanTrait.MuscleCount;
                var curves = new AnimationCurve[muscles];
                for (int i = 0; i < muscles; i++) curves[i] = new AnimationCurve();
                var root = new AnimationCurve[7];
                for (int i = 0; i < 7; i++) root[i] = new AnimationCurve();
                const float step = 1f / 15f;
                for (float t = 0f; t <= source.length + 0.001f; t += step)
                {
                    float time = Mathf.Min(t, source.length);
                    source.SampleAnimation(go, time);
                    handler.GetHumanPose(ref pose);
                    for (int i = 0; i < muscles; i++) curves[i].AddKey(time, pose.muscles[i]);
                    root[0].AddKey(time, 0f);
                    root[1].AddKey(time, pose.bodyPosition.y);
                    root[2].AddKey(time, 0f);
                    Quaternion q = Quaternion.Euler(pose.bodyRotation.eulerAngles.x, 0f, pose.bodyRotation.eulerAngles.z);
                    root[3].AddKey(time, q.x);
                    root[4].AddKey(time, q.y);
                    root[5].AddKey(time, q.z);
                    root[6].AddKey(time, q.w);
                }
                handler.Dispose();

                var clip = new AnimationClip { name = Path.GetFileNameWithoutExtension(outPath) };
                for (int i = 0; i < muscles; i++)
                    AnimationUtility.SetEditorCurve(clip, EditorCurveBinding.FloatCurve("", typeof(Animator), MuscleBinding(HumanTrait.MuscleName[i])), curves[i]);
                string[] rootNames = { "RootT.x", "RootT.y", "RootT.z", "RootQ.x", "RootQ.y", "RootQ.z", "RootQ.w" };
                for (int i = 0; i < 7; i++) AnimationUtility.SetEditorCurve(clip, EditorCurveBinding.FloatCurve("", typeof(Animator), rootNames[i]), root[i]);
                AnimationClipSettings settings = AnimationUtility.GetAnimationClipSettings(clip);
                settings.loopTime = true;
                AnimationUtility.SetAnimationClipSettings(clip, settings);

                var existing = AssetDatabase.LoadAssetAtPath<AnimationClip>(outPath);
                if (existing != null)
                {
                    EditorUtility.CopySerialized(clip, existing);
                    Object.DestroyImmediate(clip);
                    clip = existing;
                }
                else AssetDatabase.CreateAsset(clip, outPath);
                EditorUtility.SetDirty(clip);
                log.AppendLine($"  {outPath}: humanoid {clip.humanMotion}, {source.length:F1}s from {source.name}");
                return clip;
            }
            finally { Object.DestroyImmediate(go); }
        }

        // HumanTrait finger muscle names ("Left Index 1 Stretched") use another binding name ("LeftHand.Index.1 Stretched").
        private static string MuscleBinding(string muscle)
        {
            string[] fingers = { "Thumb", "Index", "Middle", "Ring", "Little" };
            foreach (string side in new[] { "Left", "Right" })
                foreach (string finger in fingers)
                {
                    string prefix = side + " " + finger + " ";
                    if (muscle.StartsWith(prefix)) return side + "Hand." + finger + "." + muscle.Substring(prefix.Length);
                }
            return muscle;
        }
    }
}
