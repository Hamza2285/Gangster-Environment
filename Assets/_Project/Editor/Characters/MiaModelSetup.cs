using System.Collections.Generic;
using System.IO;
using System.Text;
using OpenworldCrime.Player;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace OpenworldCrime.EditorTools
{
    /// <summary>
    /// Sets up Mia's model (Assets/PBR_Female.fbx, an Unreal-style rig with a modular wardrobe): humanoid import, the embedded
    /// textures extracted for phones, URP Lit materials, and the outfit prefab + avatar + PlayerModel_Girl profile that
    /// <see cref="PlayerModelReplacement"/> installs on the "girl" character at load. Player_Girl.prefab is only read.
    ///
    /// Mia's own skeleton (Mixamo names) stays in the game, so the outfit prefab is built on a copy of it: both rigs are put
    /// in their avatar T-pose, Mia's joints are moved onto the new model's joints (her bone rotations are kept), and the worn
    /// meshes are re-bound to her bones with new bind poses. Bones only the new model has (twist, face, breast) are added
    /// under the matching bone. Parts that share a material are merged into one mesh. The FBX is never changed.
    /// Safe to run again: everything is updated in place.
    /// </summary>
    public static class MiaModelSetup
    {
        public const string ModelPath = "Assets/PBR_Female.fbx";
        public const string PlayerPrefabPath = "Assets/_Project/Prefabs/Characters/Player_Girl.prefab";
        public const string Folder = "Assets/_Project/Characters/Mia";
        private const string TextureFolder = Folder + "/Textures";
        private const string MaterialFolder = Folder + "/Materials";
        private const string MeshFolder = Folder + "/Meshes";
        public const string OutfitPrefabPath = Folder + "/Mia_Street.prefab";
        public const string AvatarPath = Folder + "/Mia_Street_Avatar.asset";
        private const string ProfileFolder = "Assets/_Project/Resources/" + PlayerModelProfile.ResourceFolder;
        public const string ProfilePath = ProfileFolder + "/PlayerModel_Girl.asset";
        private const string CharacterId = "girl";
        private const string ExtractFolder = "Temp/MiaTextureExtract";
        private const string HairTexture = TextureFolder + "/T_Mia_Hair.png";
        private const int HairTextureSize = 2048;
        // The delivered hair colour is close to black; the strands are lifted to a dark brown that still reads in shade.
        private const float HairBrightness = 1.4f;

        private struct Source
        {
            public string file;     // name inside the FBX
            public string asset;    // our name in TextureFolder
            public int size;
            public bool alpha;
            public Source(string file, string asset, int size, bool alpha = false) { this.file = file; this.asset = asset; this.size = size; this.alpha = alpha; }
            public string Path => TextureFolder + "/" + asset;
        }

        // Textures of the parts that are worn (the FBX carries base colours only).
        private static readonly Source[] Textures =
        {
            new Source("T_Body_BC.tga", "T_Mia_Body_BC.tga", 2048),
            new Source("T_MU_Head_BC.tga", "T_Mia_MU_Head_BC.tga", 2048),
            new Source("T_Eye_BC.tga", "T_Mia_Eye_BC.tga", 512),
            new Source("T_Teeth_BC.tga", "T_Mia_Teeth_BC.tga", 512),
            new Source("T_Eyelash_BC.TGA", "T_Mia_Eyelash_BC.tga", 512, true),
            new Source("T_Hair_BC.tga", "T_Mia_Hair_BC.tga", 1024),
            new Source("T_Hair_Alpha.tga", "T_Mia_Hair_Alpha.tga", 2048, true),
            new Source("T_JeanCoat_BC.tga", "T_Mia_JeanCoat_BC.tga", 1024),
            new Source("T_JeanShort_BC.tga", "T_Mia_JeanShort_BC.tga", 1024),
            new Source("T_Jean_BC.tga", "T_Mia_Jean_BC.tga", 1024, true),
            new Source("T_ShirtA_BC.tga", "T_Mia_ShirtA_BC.tga", 1024),
            new Source("T_ShirtB_BC.tga", "T_Mia_ShirtB_BC.tga", 1024),
            new Source("T_BoxPant_BC.tga", "T_Mia_BoxPant_BC.tga", 1024),
            new Source("T_Boots_BC.tga", "T_Mia_Boots_BC.tga", 1024),
        };

        private struct Look
        {
            public string texture;  // asset name in TextureFolder, or a full path
            public Color color;
            public float smoothness;
            public float cutoff;    // above 0: alpha-tested, two-sided
            public Look(string texture, float smoothness, float cutoff = 0f) { this.texture = texture; this.smoothness = smoothness; this.cutoff = cutoff; color = Color.white; }
            public Look Tinted(float r, float g, float b) { Look look = this; look.color = new Color(r, g, b, 1f); return look; }
        }

        // FBX material -> our material.
        private static readonly Dictionary<string, Look> Looks = new Dictionary<string, Look>
        {
            { "T_Body_BC", new Look("T_Mia_Body_BC.tga", 0.3f) },
            { "MI_HeadSkin", new Look("T_Mia_MU_Head_BC.tga", 0.3f) },
            { "T_Eye_BC", new Look("T_Mia_Eye_BC.tga", 0.85f) },
            { "T_Teeth_BC", new Look("T_Mia_Teeth_BC.tga", 0.5f) },
            { "T_Eyelash_BC", new Look("T_Mia_Eyelash_BC.tga", 0.1f, 0.3f).Tinted(0.06f, 0.045f, 0.04f) },
            { "T_Hair_BC", new Look("T_Mia_Hair_BC.tga", 0.2f) },
            { "T_Hair_Alpha", new Look(HairTexture, 0.3f, 0.2f) },
            { "T_JeanCoat_BC", new Look("T_Mia_JeanCoat_BC.tga", 0.12f) },
            { "T_JeanShort_BC", new Look("T_Mia_JeanShort_BC.tga", 0.12f) },
            { "T_Jean_BC", new Look("T_Mia_Jean_BC.tga", 0.12f, 0.5f) },
            { "T_ShirtA_BC", new Look("T_Mia_ShirtA_BC.tga", 0.1f) },
            { "T_ShirtB_BC", new Look("T_Mia_ShirtB_BC.tga", 0.1f) },
            { "T_BoxPant_BC", new Look("T_Mia_BoxPant_BC.tga", 0.1f) },
            { "T_Boots_BC", new Look("T_Mia_Boots_BC.tga", 0.25f) },
        };

        /// <summary>FBX parts that become one skinned mesh on the character (they share a material).</summary>
        public struct PartGroup
        {
            public string name;
            public string[] parts;
            public PartGroup(string name, params string[] parts) { this.name = name; this.parts = parts; }
        }

        /// <summary>
        /// The street look: hooded jean jacket over its skin piece, ripped skinny jeans over theirs, boots, long hair.
        /// Every top / bottom comes with the skin piece that closes it (TopBody_*, BotBody_*); they must be worn together.
        /// </summary>
        public static readonly PartGroup[] StreetOutfit =
        {
            new PartGroup("Head", "Head"),
            new PartGroup("Eyes", "Eyes"),
            new PartGroup("Teeth", "Teeth"),
            new PartGroup("Lashes", "Eyelash", "EyesBrown"),
            new PartGroup("Scalp", "Hair_0"),
            new PartGroup("Hair", "Hair_InB", "Hair_InF", "Hair_OutB", "Hair_OutF", "Hair_Top"),
            new PartGroup("Skin", "Hand_L", "Hand_R", "TopBody_JC", "BotBody_JP"),
            new PartGroup("Jacket", "JC_Main", "JC_Hood", "JC_HoodRope"),
            new PartGroup("Jeans", "Jean"),
            new PartGroup("Boots", "Boot_Main"),
        };

        [MenuItem("Tools/OpenworldCrime/Characters/Set Up Mia Model")]
        public static void Run() => Debug.Log(SetUp());

        public static string SetUp() => SetUp(StreetOutfit);

        public static string SetUp(PartGroup[] outfit)
        {
            var log = new StringBuilder("[MiaModelSetup]\n");
            JasonModelSetup.EnsureFolder(TextureFolder);
            JasonModelSetup.EnsureFolder(MaterialFolder);
            JasonModelSetup.EnsureFolder(MeshFolder);
            JasonModelSetup.EnsureFolder(ProfileFolder);
            if (!EnsureTextures(log)) return log.Append("  stopped: textures missing").ToString();
            if (!ConfigureImport(log)) return log.Append("  stopped: no valid humanoid avatar on the model").ToString();
            BuildMaterials();

            Avatar avatar;
            GameObject prefab = BuildOutfit(outfit, log, out avatar);
            if (prefab == null || avatar == null) return log.Append("  stopped: outfit not built").ToString();

            var profile = AssetDatabase.LoadAssetAtPath<PlayerModelProfile>(ProfilePath);
            if (profile == null)
            {
                profile = ScriptableObject.CreateInstance<PlayerModelProfile>();
                AssetDatabase.CreateAsset(profile, ProfilePath);
            }
            profile.EditorSetup(CharacterId, prefab, avatar, new string[0]);
            EditorUtility.SetDirty(profile);
            AssetDatabase.SaveAssets();
            log.AppendLine($"  profile: {ProfilePath} valid {profile.IsValid}");
            return log.ToString();
        }

        // ------------------------------------------------------------------ textures and materials

        // The FBX embeds its textures; the ones that are used are copied out once, under our own names.
        private static bool EnsureTextures(StringBuilder log)
        {
            var missing = new List<Source>();
            foreach (Source source in Textures)
                if (!File.Exists(source.Path) && !(source.asset == "T_Mia_Hair_Alpha.tga" && File.Exists(HairTexture))) missing.Add(source);
            if (missing.Count > 0)
            {
                var importer = AssetImporter.GetAtPath(ModelPath) as ModelImporter;
                if (importer == null) { log.AppendLine($"  {ModelPath} not found"); return false; }
                Directory.CreateDirectory(ExtractFolder);
                importer.ExtractTextures(ExtractFolder);
                foreach (Source source in missing)
                {
                    string from = ExtractFolder + "/" + source.file;
                    if (!File.Exists(from)) { log.AppendLine($"  texture '{source.file}' is not in the FBX"); return false; }
                    File.Copy(from, source.Path, true);
                }
                AssetDatabase.Refresh();
                log.AppendLine($"  textures: {missing.Count} extracted to {TextureFolder}");
            }
            foreach (Source source in Textures) JasonModelSetup.ConfigureTexture(source.Path, source.size, alpha: source.alpha);
            BuildHairTexture(log);
            JasonModelSetup.ConfigureTexture(HairTexture, 1024, alpha: true);
            return true;
        }

        // Hair cards: the FBX has the colour and the strand mask as two pictures; URP Lit wants them in one.
        private static void BuildHairTexture(StringBuilder log)
        {
            if (File.Exists(HairTexture)) return;
            Color32[] colour = ReadPixels(TextureFolder + "/T_Mia_Hair_BC.tga", HairTextureSize);
            Color32[] mask = ReadPixels(TextureFolder + "/T_Mia_Hair_Alpha.tga", HairTextureSize);
            if (colour == null || mask == null) { log.AppendLine("  hair texture: sources missing"); return; }
            for (int i = 0; i < colour.Length; i++)
            {
                colour[i].r = (byte)Mathf.Min(255f, colour[i].r * HairBrightness);
                colour[i].g = (byte)Mathf.Min(255f, colour[i].g * HairBrightness);
                colour[i].b = (byte)Mathf.Min(255f, colour[i].b * HairBrightness);
                colour[i].a = mask[i].a;
            }
            var combined = new Texture2D(HairTextureSize, HairTextureSize, TextureFormat.RGBA32, false);
            combined.SetPixels32(colour);
            combined.Apply();
            File.WriteAllBytes(HairTexture, combined.EncodeToPNG());
            Object.DestroyImmediate(combined);
            AssetDatabase.ImportAsset(HairTexture);
            log.AppendLine($"  hair texture: {HairTexture} built from colour + strand mask");
        }

        private static Color32[] ReadPixels(string path, int size)
        {
            var texture = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            if (texture == null) return null;
            RenderTexture target = RenderTexture.GetTemporary(size, size, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            RenderTexture previous = RenderTexture.active;
            Graphics.Blit(texture, target);
            RenderTexture.active = target;
            var copy = new Texture2D(size, size, TextureFormat.RGBA32, false);
            copy.ReadPixels(new Rect(0, 0, size, size), 0, 0);
            copy.Apply();
            RenderTexture.active = previous;
            RenderTexture.ReleaseTemporary(target);
            Color32[] pixels = copy.GetPixels32();
            Object.DestroyImmediate(copy);
            return pixels;
        }

        private static void BuildMaterials()
        {
            foreach (string key in Looks.Keys) MaterialFor(key);
            AssetDatabase.SaveAssets();
        }

        /// <summary>Our material for one of the FBX's materials, created or updated in place; null when the part is not supported.</summary>
        public static Material MaterialFor(string fbxMaterial)
        {
            if (!Looks.TryGetValue(fbxMaterial, out Look look)) return null;
            bool cutout = look.cutoff > 0f;
            string texture = look.texture.Contains("/") ? look.texture : TextureFolder + "/" + look.texture;
            string name = fbxMaterial.Replace("MI_", "").Replace("T_", "").Replace("_BC", "");
            Material material = JasonModelSetup.LitMaterial($"{MaterialFolder}/Mia_{name}.mat", texture, null, look.smoothness, 0f, cutout);
            material.SetColor("_BaseColor", look.color);
            material.SetFloat("_AlphaClip", cutout ? 1f : 0f);
            material.SetFloat("_Cutoff", cutout ? look.cutoff : 0.5f);
            if (cutout) material.EnableKeyword("_ALPHATEST_ON");
            else material.DisableKeyword("_ALPHATEST_ON");
            material.renderQueue = cutout ? (int)UnityEngine.Rendering.RenderQueue.AlphaTest : -1;
            material.SetOverrideTag("RenderType", cutout ? "TransparentCutout" : "Opaque");
            EditorUtility.SetDirty(material);
            return material;
        }

        // ------------------------------------------------------------------ import

        // Humanoid, so Unity maps the Unreal bone names and gives the T-pose; nothing else of the import is used in game.
        private static bool ConfigureImport(StringBuilder log)
        {
            var importer = AssetImporter.GetAtPath(ModelPath) as ModelImporter;
            if (importer == null) { log.AppendLine($"  {ModelPath} not found"); return false; }
            if (importer.animationType != ModelImporterAnimationType.Human || importer.importAnimation || importer.importBlendShapes
                || importer.importCameras || importer.importLights)
            {
                importer.animationType = ModelImporterAnimationType.Human;
                importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
                importer.importAnimation = false;
                importer.importBlendShapes = false;
                importer.importCameras = false;
                importer.importLights = false;
                importer.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
                importer.materialLocation = ModelImporterMaterialLocation.InPrefab;
                importer.SaveAndReimport();
            }
            Avatar avatar = null;
            foreach (Object o in AssetDatabase.LoadAllAssetsAtPath(ModelPath)) if (o is Avatar a) avatar = a;
            bool ok = avatar != null && avatar.isValid && avatar.isHuman;
            log.AppendLine($"  import: humanoid avatar {(ok ? "ok" : "INVALID")}");
            return ok;
        }

        // ------------------------------------------------------------------ outfit

        private sealed class Rig
        {
            public GameObject root;
            public readonly Dictionary<string, Transform> byName = new Dictionary<string, Transform>();
            public readonly Dictionary<string, Transform> human = new Dictionary<string, Transform>(); // human name -> bone
        }

        private static GameObject BuildOutfit(PartGroup[] outfit, StringBuilder log, out Avatar avatar)
        {
            avatar = null;
            var playerPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrefabPath);
            var playerAnimator = playerPrefab != null ? playerPrefab.GetComponent<Animator>() : null;
            if (playerAnimator == null || playerAnimator.avatar == null) { log.AppendLine($"  {PlayerPrefabPath}: no Animator with an avatar"); return null; }
            var oldImporter = AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(playerAnimator.avatar)) as ModelImporter;
            var newImporter = AssetImporter.GetAtPath(ModelPath) as ModelImporter;
            if (oldImporter == null) { log.AppendLine("  Mia's current avatar does not come from a model file"); return null; }
            HumanDescription oldHuman = oldImporter.humanDescription, newHuman = newImporter.humanDescription;

            Scene scene = EditorSceneManager.NewPreviewScene();
            try
            {
                // Mia's skeleton in player space (the outfit root stands for the player object), in her avatar's T-pose.
                Rig mia = CopyPlayerSkeleton(playerPrefab, oldHuman, scene, log);
                if (mia == null) return null;
                Transform miaHips = mia.human["Hips"];

                // The new model in its T-pose, scaled so the hips are as high as Mia's: same leg length for the animation,
                // the capsule and the car seats.
                var source = new Rig { root = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath)) };
                SceneManager.MoveGameObjectToScene(source.root, scene);
                foreach (Transform t in source.root.GetComponentsInChildren<Transform>(true)) if (!source.byName.ContainsKey(t.name)) source.byName[t.name] = t;
                ApplyPose(source, newHuman);
                foreach (HumanBone bone in newHuman.human) if (source.byName.TryGetValue(bone.boneName, out Transform t)) source.human[bone.humanName] = t;
                if (!source.human.TryGetValue("Hips", out Transform sourceHips)) { log.AppendLine("  the new model has no hips"); return null; }
                float scale = miaHips.position.y / sourceHips.position.y;
                source.root.transform.localScale = Vector3.one * scale;

                // New bone -> Mia's bone, for the human bones both rigs have.
                var pair = new Dictionary<Transform, Transform>();
                var target = new Dictionary<Transform, Transform>(); // Mia's bone -> the joint it moves to
                foreach (KeyValuePair<string, Transform> entry in source.human)
                    if (mia.human.TryGetValue(entry.Key, out Transform bone)) { pair[entry.Value] = bone; target[bone] = entry.Value; }

                // Parents first: Mia's joints onto the new model's, her rotations kept.
                foreach (Transform bone in miaHips.GetComponentsInChildren<Transform>(true))
                    if (target.TryGetValue(bone, out Transform joint)) bone.position = joint.position;

                var materials = new Dictionary<string, Material>();
                var renderers = new Dictionary<string, SkinnedMeshRenderer>();
                foreach (SkinnedMeshRenderer r in source.root.GetComponentsInChildren<SkinnedMeshRenderer>(true)) renderers[r.name] = r;

                int triangles = 0, added = 0;
                var meshes = new List<Mesh>();
                var extraNames = new List<string>();
                foreach (PartGroup group in outfit)
                {
                    Mesh mesh = Combine(group, renderers, pair, miaHips, mia, extraNames, log, out Transform[] bones, out Material material);
                    if (mesh == null) return null;
                    string meshPath = $"{MeshFolder}/Mia_{group.name}.asset";
                    AssetDatabase.CreateAsset(mesh, meshPath);
                    meshes.Add(mesh);

                    var part = new GameObject(group.name);
                    part.transform.SetParent(mia.root.transform, false);
                    var renderer = part.AddComponent<SkinnedMeshRenderer>();
                    renderer.sharedMesh = mesh;
                    renderer.sharedMaterial = material;
                    renderer.bones = bones;
                    renderer.rootBone = miaHips;
                    // Around the hips, roomy enough for any pose: the character is one object to cull.
                    renderer.localBounds = new Bounds(Vector3.zero, Vector3.one * 2.6f / miaHips.lossyScale.x);
                    renderer.updateWhenOffscreen = false;
                    for (int sub = 0; sub < mesh.subMeshCount; sub++) triangles += (int)mesh.GetIndexCount(sub) / 3;
                    added++;
                }

                avatar = BuildAvatar(mia, oldHuman, log);
                if (avatar == null) return null;
                var animator = mia.root.AddComponent<Animator>();
                animator.avatar = avatar;
                animator.applyRootMotion = false;

                GameObject saved = PrefabUtility.SaveAsPrefabAsset(mia.root, OutfitPrefabPath);
                AssetDatabase.SaveAssets();
                // Not kept in memory twice in the build (set once the assets are written, or it does not stick).
                foreach (Mesh mesh in meshes)
                {
                    var serialized = new SerializedObject(mesh);
                    serialized.FindProperty("m_IsReadable").boolValue = false;
                    serialized.ApplyModifiedPropertiesWithoutUndo();
                    EditorUtility.SetDirty(mesh);
                }
                AssetDatabase.SaveAssets();
                // The meshes were reloaded by that; the prefab picks the reloaded ones up on import.
                AssetDatabase.ImportAsset(OutfitPrefabPath, ImportAssetOptions.ForceUpdate);
                saved = AssetDatabase.LoadAssetAtPath<GameObject>(OutfitPrefabPath);
                float top = 0f;
                foreach (SkinnedMeshRenderer r in renderers.Values) if (r.name == "Head") top = r.bounds.max.y;
                log.AppendLine($"  outfit: {OutfitPrefabPath}, {added} skinned meshes, {triangles} triangles, model scale {scale:F3}, hips {miaHips.position.y:F3} m, " +
                               $"head top {top:F3} m (player space), {extraNames.Count} extra bones ({string.Join(", ", extraNames)})");
                return saved;
            }
            finally { EditorSceneManager.ClosePreviewScene(scene); }
        }

        // A bare copy of the bones of Player_Girl (no hit boxes, holders or triggers), under a root that stands for the player.
        private static Rig CopyPlayerSkeleton(GameObject playerPrefab, HumanDescription oldHuman, Scene scene, StringBuilder log)
        {
            var boneNames = new HashSet<string>();
            foreach (SkeletonBone bone in oldHuman.skeleton) boneNames.Add(bone.name);
            string hipsName = null;
            foreach (HumanBone bone in oldHuman.human) if (bone.humanName == "Hips") hipsName = bone.boneName;
            Transform hips = null;
            foreach (Transform t in playerPrefab.GetComponentsInChildren<Transform>(true)) if (t.name == hipsName) { hips = t; break; }
            if (hips == null) { log.AppendLine($"  {PlayerPrefabPath}: hips bone '{hipsName}' not found"); return null; }

            var rig = new Rig { root = new GameObject(Path.GetFileNameWithoutExtension(OutfitPrefabPath)) };
            SceneManager.MoveGameObjectToScene(rig.root, scene);
            // Where the hips' parent sits in the player (identity for Player_Girl, kept general).
            Transform model = hips.parent, player = playerPrefab.transform;
            Matrix4x4 toPlayer = player.worldToLocalMatrix * model.localToWorldMatrix;
            if (!Same(toPlayer, Matrix4x4.identity)) log.AppendLine("  note: the model object inside Player_Girl is not at the player's origin; the outfit assumes it is");
            CopyBone(hips, rig.root.transform, boneNames, rig);
            ApplyPose(rig, oldHuman);
            foreach (HumanBone bone in oldHuman.human) if (rig.byName.TryGetValue(bone.boneName, out Transform t)) rig.human[bone.humanName] = t;
            return rig;
        }

        private static void CopyBone(Transform source, Transform parent, HashSet<string> boneNames, Rig rig)
        {
            var bone = new GameObject(source.name).transform;
            bone.SetParent(parent, false);
            bone.localPosition = source.localPosition;
            bone.localRotation = source.localRotation;
            bone.localScale = source.localScale;
            rig.byName[source.name] = bone;
            foreach (Transform child in source)
                if (boneNames.Contains(child.name) && child.GetComponent<Renderer>() == null) CopyBone(child, bone, boneNames, rig);
        }

        // The avatar's T-pose: rotations from the human description (positions stay the model's).
        private static void ApplyPose(Rig rig, HumanDescription human)
        {
            foreach (SkeletonBone bone in human.skeleton)
                if (rig.byName.TryGetValue(bone.name, out Transform t) && t != rig.root.transform) t.localRotation = bone.rotation;
        }

        // One mesh from the group's parts, bound to Mia's bones. For every bone a part uses:
        // bind' = miaBone.worldToLocal * newBone.localToWorld * bind, with both rigs in the aligned T-pose, so the mesh stands
        // exactly as it does on the new model and then follows Mia's bones.
        private static Mesh Combine(PartGroup group, Dictionary<string, SkinnedMeshRenderer> renderers, Dictionary<Transform, Transform> pair,
                                    Transform miaHips, Rig mia, List<string> extraNames, StringBuilder log, out Transform[] bones, out Material material)
        {
            bones = null;
            material = null;
            var vertices = new List<Vector3>();
            var normals = new List<Vector3>();
            var tangents = new List<Vector4>();
            var uvs = new List<Vector2>();
            var weights = new List<BoneWeight>();
            var indices = new List<int>();
            var boneList = new List<Transform>();
            var bindList = new List<Matrix4x4>();
            var boneIndex = new Dictionary<Transform, List<int>>(); // new bone -> entries in boneList (one per distinct bind pose)
            var partUvs = new List<Vector2>();

            foreach (string partName in group.parts)
            {
                if (!renderers.TryGetValue(partName, out SkinnedMeshRenderer part) || part.sharedMesh == null)
                { log.AppendLine($"  '{group.name}': the model has no part named '{partName}'"); return null; }
                Mesh mesh = part.sharedMesh;
                if (mesh.subMeshCount != 1) { log.AppendLine($"  '{partName}' has {mesh.subMeshCount} materials; only single-material parts are supported"); return null; }
                Material own = part.sharedMaterial != null ? MaterialFor(SourceMaterialName(part.sharedMaterial)) : null;
                if (own == null) { log.AppendLine($"  '{partName}': no material set up for '{(part.sharedMaterial != null ? part.sharedMaterial.name : "none")}'"); return null; }
                if (material == null) material = own;
                else if (material != own) { log.AppendLine($"  '{group.name}': '{partName}' uses another material than the rest of the group"); return null; }

                // This part's bones in the combined list.
                Transform[] partBones = part.bones;
                Matrix4x4[] partBinds = mesh.bindposes;
                var remap = new int[partBones.Length];
                for (int i = 0; i < partBones.Length; i++)
                {
                    Transform newBone = partBones[i];
                    if (newBone == null) { remap[i] = 0; continue; }
                    Transform miaBone = MiaBone(newBone, pair, miaHips, mia, extraNames);
                    Matrix4x4 bind = miaBone.worldToLocalMatrix * newBone.localToWorldMatrix * partBinds[i];
                    if (!boneIndex.TryGetValue(newBone, out List<int> entries)) boneIndex[newBone] = entries = new List<int>();
                    int found = -1;
                    foreach (int entry in entries) if (Same(bindList[entry], bind)) { found = entry; break; }
                    if (found < 0)
                    {
                        found = boneList.Count;
                        boneList.Add(miaBone);
                        bindList.Add(bind);
                        entries.Add(found);
                    }
                    remap[i] = found;
                }

                int offset = vertices.Count;
                Vector3[] partVertices = mesh.vertices;
                Vector3[] partNormals = mesh.normals;
                Vector4[] partTangents = mesh.tangents;
                BoneWeight[] partWeights = mesh.boneWeights;
                mesh.GetUVs(0, partUvs);
                for (int i = 0; i < partVertices.Length; i++)
                {
                    vertices.Add(partVertices[i]);
                    normals.Add(i < partNormals.Length ? partNormals[i] : Vector3.up);
                    tangents.Add(i < partTangents.Length ? partTangents[i] : new Vector4(1f, 0f, 0f, 1f));
                    uvs.Add(i < partUvs.Count ? partUvs[i] : Vector2.zero);
                    BoneWeight w = partWeights[i];
                    w.boneIndex0 = remap[w.boneIndex0];
                    w.boneIndex1 = remap[w.boneIndex1];
                    w.boneIndex2 = remap[w.boneIndex2];
                    w.boneIndex3 = remap[w.boneIndex3];
                    weights.Add(w);
                }
                foreach (int index in mesh.GetTriangles(0)) indices.Add(index + offset);
            }

            var combined = new Mesh { name = "Mia_" + group.name };
            if (vertices.Count > 65535) combined.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            combined.SetVertices(vertices);
            combined.SetNormals(normals);
            combined.SetTangents(tangents);
            combined.SetUVs(0, uvs);
            combined.boneWeights = weights.ToArray();
            combined.bindposes = bindList.ToArray();
            combined.SetTriangles(indices, 0);
            combined.RecalculateBounds();
            bones = boneList.ToArray();
            return combined;
        }

        // Mia's bone for one of the new model's: the paired human bone, or a bone added under the nearest paired ancestor
        // (twist, face and breast bones; Mia's rig has none), standing where the new model's stands.
        private static Transform MiaBone(Transform newBone, Dictionary<Transform, Transform> pair, Transform miaHips, Rig mia, List<string> extraNames)
        {
            if (pair.TryGetValue(newBone, out Transform bone)) return bone;
            Transform parent = newBone.parent != null && newBone.parent.parent != null ? MiaBone(newBone.parent, pair, miaHips, mia, extraNames) : miaHips;
            // Above the hips in the new model (its "root"): carried by the hips.
            if (!newBone.IsChildOf(FirstKey(pair, miaHips))) parent = miaHips;
            string name = mia.byName.ContainsKey(newBone.name) ? newBone.name + "_new" : newBone.name;
            bone = new GameObject(name).transform;
            bone.SetParent(parent, false);
            bone.position = newBone.position;
            bone.rotation = newBone.rotation;
            bone.localScale = Vector3.one;
            mia.byName[name] = bone;
            pair[newBone] = bone;
            extraNames.Add(name);
            return bone;
        }

        private static Transform FirstKey(Dictionary<Transform, Transform> pair, Transform value)
        {
            foreach (KeyValuePair<Transform, Transform> entry in pair) if (entry.Value == value) return entry.Key;
            return null;
        }

        private static bool Same(Matrix4x4 a, Matrix4x4 b)
        {
            for (int i = 0; i < 16; i++) if (Mathf.Abs(a[i] - b[i]) > 1e-4f) return false;
            return true;
        }

        // Remapped or embedded, the importer's material keeps the FBX name (a remapped one is ours: "Mia_x").
        private static string SourceMaterialName(Material material) => material.name;

        // Humanoid avatar for Mia's skeleton with the new joint positions, in the aligned T-pose.
        private static Avatar BuildAvatar(Rig mia, HumanDescription oldHuman, StringBuilder log)
        {
            var human = new List<HumanBone>();
            foreach (HumanBone bone in oldHuman.human) if (mia.byName.ContainsKey(bone.boneName)) human.Add(bone);
            var skeleton = new List<SkeletonBone>();
            foreach (Transform t in mia.root.GetComponentsInChildren<Transform>(true))
            {
                if (t.GetComponent<Renderer>() != null) continue;
                skeleton.Add(new SkeletonBone { name = t.name, position = t.localPosition, rotation = t.localRotation, scale = t.localScale });
            }
            var description = new HumanDescription
            {
                human = human.ToArray(),
                skeleton = skeleton.ToArray(),
                upperArmTwist = oldHuman.upperArmTwist,
                lowerArmTwist = oldHuman.lowerArmTwist,
                upperLegTwist = oldHuman.upperLegTwist,
                lowerLegTwist = oldHuman.lowerLegTwist,
                armStretch = oldHuman.armStretch,
                legStretch = oldHuman.legStretch,
                feetSpacing = oldHuman.feetSpacing,
                hasTranslationDoF = oldHuman.hasTranslationDoF,
            };
            Avatar avatar = AvatarBuilder.BuildHumanAvatar(mia.root, description);
            avatar.name = Path.GetFileNameWithoutExtension(AvatarPath);
            bool ok = avatar.isValid && avatar.isHuman;
            log.AppendLine($"  avatar: {AvatarPath} {(ok ? "valid humanoid" : "INVALID")}, {human.Count} human bones, {skeleton.Count} skeleton bones");
            if (!ok) return null;
            AssetDatabase.CreateAsset(avatar, AvatarPath);
            return avatar;
        }
    }
}
