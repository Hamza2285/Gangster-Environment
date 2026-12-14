using System.Collections.Generic;
using System.Text;
using OpenworldCrime.Player;
using UnityEditor;
using UnityEngine;

namespace OpenworldCrime.EditorTools
{
    /// <summary>
    /// Sets up the finalC model as Jason: humanoid import at Jason's size, URP Lit materials (skin, head, eyes and eyelashes
    /// use the textures in Assets/jasonTextures; the clothes' textures were never delivered, so they are tuned solid colours),
    /// the outfit prefabs (casual for the open world, prison for the interrogation room) and the PlayerModel_Jason profile.
    /// "Apply Jason Model To Player Prefab" then bakes the casual outfit into Player_Jason.prefab (see BakePlayerPrefab).
    /// Safe to run again: everything is updated in place.
    /// </summary>
    public static class JasonModelSetup
    {
        public const string ModelPath = "Assets/finalC.fbx";
        private const string Folder = "Assets/_Project/Characters/Jason";
        private const string MaterialFolder = Folder + "/Materials";
        public const string CasualPrefabPath = Folder + "/Jason_Casual.prefab";
        public const string PrisonPrefabPath = Folder + "/Jason_Prison.prefab";
        private const string ProfileFolder = "Assets/_Project/Resources/" + PlayerModelProfile.ResourceFolder;
        private const string ProfilePath = ProfileFolder + "/PlayerModel_Jason.asset";
        private const string TextureFolder = "Assets/jasonTextures";
        public const string PlayerPrefabPath = "Assets/_Project/Prefabs/Characters/Player_Jason.prefab";

        // Same in-game height as the old Jason model: hips at the same height (1.17 m before the player's 0.89 scale).
        private const float ImportScale = 1.12f;

        // Head, face and hands shared by both outfits.
        private static readonly string[] HeadParts = { "Head_1", "Teeth", "Eyes", "Eyelash", "EyeBrown", "MaleHair", "Hands" };

        /// <summary>Open world: bare torso (TopBody is the full chest / back / arms skin piece, with his tattoos), jeans,
        /// sneakers, watch. The shirt pieces (HShirt_1 open shirt + HShirt_In tee, worn over TopBody_2) are left off.</summary>
        public static readonly string[] CasualParts = Join(HeadParts, "TopBody", "HPant", "FabricShoes", "HandWatch");

        /// <summary>Interrogation room: prison shirt and trousers.</summary>
        public static readonly string[] PrisonParts = Join(HeadParts, "TopBody_P", "PShirt_In_A", "Prison_Shirt_out", "Prision_pant", "FabricShoes");

        private struct Look
        {
            public Color color;
            public float smoothness;
            public float metallic;
            public string baseMap;   // texture file in TextureFolder (colour, white when textured), or null
            public string normalMap;
            public bool cutout;      // alpha-tested, two-sided cards (eyelashes)
            public Look(float r, float g, float b, float smoothness, float metallic = 0f)
            {
                color = new Color(r, g, b, 1f);
                this.smoothness = smoothness;
                this.metallic = metallic;
                baseMap = null;
                normalMap = null;
                cutout = false;
            }
            public Look Textured(string baseMap, string normalMap = null, bool cutout = false)
            {
                Look look = this;
                look.baseMap = baseMap;
                look.normalMap = normalMap;
                look.cutout = cutout;
                return look;
            }
        }

        private struct TextureRule
        {
            public bool normal;
            public bool alpha;
            public int maxSize;        // editor / default platform
            public int androidMaxSize;
            public TextureRule(bool normal, bool alpha, int maxSize, int androidMaxSize)
            {
                this.normal = normal;
                this.alpha = alpha;
                this.maxSize = maxSize;
                this.androidMaxSize = androidMaxSize;
            }
        }

        // Import settings for the delivered textures; phones get ASTC at a size that fits a character close to the camera.
        private static readonly Dictionary<string, TextureRule> Textures = new Dictionary<string, TextureRule>
        {
            { "T_MU_Body_BC.tga", new TextureRule(false, false, 2048, 2048) },
            { "T_MU_Body_N.tga", new TextureRule(true, false, 2048, 2048) },
            { "T_MU_Head_BC.tga", new TextureRule(false, false, 2048, 2048) },
            { "T_MU_Head_N.tga", new TextureRule(true, false, 2048, 2048) },
            { "T_Eye_BC.tga", new TextureRule(false, false, 512, 512) },
            { "T_Eyelash_BC.TGA", new TextureRule(false, true, 512, 512) },
        };

        // One plain material per FBX material (named after the texture each should have had).
        private static readonly Dictionary<string, Look> Looks = new Dictionary<string, Look>
        {
            { "MI_BodySkin_MU", new Look(1f, 1f, 1f, 0.3f).Textured("T_MU_Body_BC.tga", "T_MU_Body_N.tga") },
            { "MI_HeadSkin_MU", new Look(1f, 1f, 1f, 0.3f).Textured("T_MU_Head_BC.tga", "T_MU_Head_N.tga") },
            { "MI_Teeth", new Look(0.85f, 0.82f, 0.74f, 0.5f) },
            { "MI_Eyes", new Look(1f, 1f, 1f, 0.85f).Textured("T_Eye_BC.tga") },
            { "MI_EyesGradian", new Look(0.9f, 0.9f, 0.9f, 0.9f) },
            { "MI_Eyelash", new Look(0.05f, 0.04f, 0.035f, 0.1f).Textured("T_Eyelash_BC.TGA", null, true) },
            { "MI_EyeBrows", new Look(0.07f, 0.055f, 0.045f, 0.1f) },
            { "MI_Hairs", new Look(0.07f, 0.055f, 0.045f, 0.28f) },
            { "MI_Hair0", new Look(0.09f, 0.07f, 0.055f, 0.2f) },
            { "MI_Beard", new Look(0.09f, 0.07f, 0.055f, 0.15f) },
            { "MI_HShirt", new Look(0.16f, 0.36f, 0.42f, 0.18f) },
            { "MI_HShirtB", new Look(0.11f, 0.12f, 0.14f, 0.18f) },
            { "MI_PShirt_in", new Look(0.86f, 0.86f, 0.84f, 0.12f) },
            { "MI_PShirt_out", new Look(0.85f, 0.38f, 0.1f, 0.12f) },
            { "MI_PPant", new Look(0.85f, 0.38f, 0.1f, 0.12f) },
            { "MI_JeanPant", new Look(0.15f, 0.21f, 0.33f, 0.15f) },
            { "MI_FabricShoes", new Look(0.82f, 0.82f, 0.8f, 0.2f) },
            { "MI_HandWatch", new Look(0.62f, 0.6f, 0.56f, 0.75f, 0.85f) },
            { "MI_Necklace", new Look(0.83f, 0.66f, 0.3f, 0.75f, 0.9f) },
            { "MI_SunGlasses", new Look(0.03f, 0.03f, 0.035f, 0.9f) },
            { "MI_JShirt", new Look(0.88f, 0.88f, 0.86f, 0.15f) },
            { "MI_Vest", new Look(0.16f, 0.16f, 0.17f, 0.2f) },
            { "MI_JPant", new Look(0.14f, 0.14f, 0.15f, 0.2f) },
            { "MI_Cravat", new Look(0.42f, 0.07f, 0.08f, 0.35f) },
            { "MI_GreatCoat", new Look(0.2f, 0.17f, 0.14f, 0.15f) },
            { "MI_Gloves", new Look(0.06f, 0.06f, 0.06f, 0.45f) },
            { "MI_LeatherShoes", new Look(0.05f, 0.045f, 0.04f, 0.65f) },
            { "MI_MAUnderWear", new Look(0.25f, 0.25f, 0.27f, 0.1f) },
            { "MI_Cyber", new Look(0.3f, 0.32f, 0.35f, 0.6f, 0.7f) },
        };

        [MenuItem("Tools/OpenworldCrime/Characters/Set Up Jason Model (finalC)")]
        public static void Run() => Debug.Log(SetUp());

        public static string SetUp()
        {
            var log = new StringBuilder("[JasonModelSetup]\n");
            EnsureFolder(MaterialFolder);
            EnsureFolder(ProfileFolder);
            ConfigureTextures(log);
            Avatar avatar = ConfigureImport(log);
            if (avatar == null) return log.Append("  stopped: no valid humanoid avatar").ToString();

            GameObject casual = BuildOutfit(CasualPrefabPath, CasualParts, log);
            BuildOutfit(PrisonPrefabPath, PrisonParts, log);

            var profile = AssetDatabase.LoadAssetAtPath<PlayerModelProfile>(ProfilePath);
            if (profile == null)
            {
                profile = ScriptableObject.CreateInstance<PlayerModelProfile>();
                AssetDatabase.CreateAsset(profile, ProfilePath);
            }
            profile.EditorSetup("jason", casual, avatar);
            EditorUtility.SetDirty(profile);
            AssetDatabase.SaveAssets();
            log.AppendLine($"  profile: {ProfilePath}");
            return log.ToString();
        }

        // Humanoid avatar from the model, Jason's size, no animation clips, every FBX material remapped to a plain one.
        private static Avatar ConfigureImport(StringBuilder log)
        {
            var importer = (ModelImporter)AssetImporter.GetAtPath(ModelPath);
            if (importer == null) { log.AppendLine($"  {ModelPath} not found"); return null; }
            importer.animationType = ModelImporterAnimationType.Human;
            importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            importer.importAnimation = false;
            importer.globalScale = ImportScale;
            importer.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
            importer.materialLocation = ModelImporterMaterialLocation.InPrefab;

            int remapped = 0;
            foreach (KeyValuePair<string, Look> pair in Looks)
            {
                Material material = GetMaterial(pair.Key, pair.Value);
                importer.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), pair.Key), material);
                remapped++;
            }
            importer.SaveAndReimport();
            int fixedBones = FixSkeletonUnits(importer);

            Avatar avatar = null;
            foreach (Object o in AssetDatabase.LoadAllAssetsAtPath(ModelPath)) if (o is Avatar a) avatar = a;
            bool ok = avatar != null && avatar.isValid && avatar.isHuman;
            log.AppendLine($"  import: humanoid avatar {(ok ? "ok" : "INVALID")}, scale {ImportScale}, {remapped} materials remapped, {fixedBones} avatar bone positions fixed");
            return ok ? avatar : null;
        }

        // The FBX is in centimetres and Unity builds this model's avatar skeleton from the unconverted bone offsets (100x too
        // long), so a humanoid Animator would stretch the skeleton a hundredfold. The avatar's bone positions are set to the
        // imported (metre) bone positions; rotations (the avatar's T-pose) are kept. Returns how many bones were corrected.
        private static int FixSkeletonUnits(ModelImporter importer)
        {
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath);
            var byName = new Dictionary<string, Transform>();
            foreach (Transform t in model.GetComponentsInChildren<Transform>(true)) byName[t.name] = t;

            HumanDescription description = importer.humanDescription;
            SkeletonBone[] skeleton = description.skeleton;
            int changed = 0;
            for (int i = 0; i < skeleton.Length; i++)
            {
                if (!byName.TryGetValue(skeleton[i].name, out Transform t)) continue;
                if ((skeleton[i].position - t.localPosition).sqrMagnitude < 1e-8f) continue;
                skeleton[i].position = t.localPosition;
                changed++;
            }
            if (changed == 0) return 0;
            description.skeleton = skeleton;
            importer.humanDescription = description;
            importer.SaveAndReimport();
            return changed;
        }

        private static void ConfigureTextures(StringBuilder log)
        {
            int done = 0;
            foreach (KeyValuePair<string, TextureRule> pair in Textures)
            {
                string path = $"{TextureFolder}/{pair.Key}";
                var importer = AssetImporter.GetAtPath(path) as TextureImporter;
                if (importer == null) { log.AppendLine($"  texture missing: {path}"); continue; }
                TextureRule rule = pair.Value;
                importer.textureType = rule.normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
                importer.sRGBTexture = !rule.normal;
                importer.alphaSource = rule.alpha ? TextureImporterAlphaSource.FromInput : TextureImporterAlphaSource.None;
                importer.alphaIsTransparency = rule.alpha;
                importer.mipmapEnabled = true;
                importer.maxTextureSize = rule.maxSize;
                importer.textureCompression = TextureImporterCompression.Compressed;
                var android = importer.GetPlatformTextureSettings("Android");
                android.overridden = true;
                android.maxTextureSize = rule.androidMaxSize;
                android.format = rule.normal || !rule.alpha ? TextureImporterFormat.ASTC_6x6 : TextureImporterFormat.ASTC_4x4;
                android.compressionQuality = (int)TextureCompressionQuality.Normal;
                importer.SetPlatformTextureSettings(android);
                importer.SaveAndReimport();
                done++;
            }
            log.AppendLine($"  textures: {done} configured (Android ASTC)");
        }

        private static Texture2D LoadTexture(string file) =>
            string.IsNullOrEmpty(file) ? null : AssetDatabase.LoadAssetAtPath<Texture2D>($"{TextureFolder}/{file}");

        private static Material GetMaterial(string sourceName, Look look)
        {
            string path = $"{MaterialFolder}/Jason_{sourceName.Replace("MI_", "")}.mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                AssetDatabase.CreateAsset(material, path);
            }
            material.SetColor("_BaseColor", look.color);
            material.SetFloat("_Smoothness", look.smoothness);
            material.SetFloat("_Metallic", look.metallic);

            Texture2D baseMap = LoadTexture(look.baseMap);
            material.SetTexture("_BaseMap", baseMap);
            Texture2D normalMap = LoadTexture(look.normalMap);
            material.SetTexture("_BumpMap", normalMap);
            material.SetFloat("_BumpScale", 1f);
            if (normalMap != null) material.EnableKeyword("_NORMALMAP");
            else material.DisableKeyword("_NORMALMAP");

            bool cutout = look.cutout && baseMap != null;
            material.SetFloat("_AlphaClip", cutout ? 1f : 0f);
            material.SetFloat("_Cutoff", 0.35f);
            material.SetFloat("_Cull", cutout ? (float)UnityEngine.Rendering.CullMode.Off : (float)UnityEngine.Rendering.CullMode.Back);
            if (cutout) material.EnableKeyword("_ALPHATEST_ON");
            else material.DisableKeyword("_ALPHATEST_ON");
            material.renderQueue = cutout ? (int)UnityEngine.Rendering.RenderQueue.AlphaTest : -1;
            material.SetOverrideTag("RenderType", cutout ? "TransparentCutout" : "Opaque");

            material.enableInstancing = true;
            EditorUtility.SetDirty(material);
            return material;
        }

        /// <summary>
        /// Puts the casual outfit into Player_Jason.prefab itself (same re-skin the run-time install does: Jason's bones are
        /// kept, the old meshes are removed, the new ones are bound to the bones, finalC avatar, ragdoll anchors refitted), so the
        /// Scene view shows the new model and the run-time install finds the marker and skips.
        /// </summary>
        [MenuItem("Tools/OpenworldCrime/Characters/Apply Jason Model To Player Prefab")]
        public static void BakeMenu() => Debug.Log(BakePlayerPrefab());

        public static string BakePlayerPrefab()
        {
            var profile = AssetDatabase.LoadAssetAtPath<PlayerModelProfile>(ProfilePath);
            if (profile == null || !profile.IsValid) return $"[JasonModelSetup] no valid profile at {ProfilePath}; run Set Up Jason Model first";
            GameObject root = PrefabUtility.LoadPrefabContents(PlayerPrefabPath);
            try
            {
                // Baked before: the marker goes so the install runs again and swaps the previous parts for the current outfit.
                var existing = root.GetComponent<PlayerModelReplacement>();
                if (existing != null) Object.DestroyImmediate(existing, true);
                if (!PlayerModelReplacement.Install(root, profile, true)) return $"[JasonModelSetup] {PlayerPrefabPath}: model not swapped (see warnings)";
                PrefabUtility.SaveAsPrefabAsset(root, PlayerPrefabPath);
                int parts = 0;
                foreach (SkinnedMeshRenderer r in root.GetComponentsInChildren<SkinnedMeshRenderer>(true)) if (r.gameObject.activeInHierarchy) parts++;
                return $"[JasonModelSetup] {PlayerPrefabPath} now wears {profile.Model.name} ({parts} visible skinned meshes)";
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }

        // A prefab variant of the model with only the outfit's parts switched on.
        private static GameObject BuildOutfit(string path, string[] parts, StringBuilder log)
        {
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath);
            // Built in a preview scene so the open scene is never touched.
            UnityEngine.SceneManagement.Scene scene = UnityEditor.SceneManagement.EditorSceneManager.NewPreviewScene();
            var instance = (GameObject)PrefabUtility.InstantiatePrefab(model, scene);
            try
            {
                var wanted = new HashSet<string>(parts);
                int shown = 0, triangles = 0;
                foreach (SkinnedMeshRenderer r in instance.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                {
                    bool on = wanted.Remove(r.name);
                    r.gameObject.SetActive(on);
                    if (!on) continue;
                    shown++;
                    if (r.sharedMesh != null)
                        for (int sub = 0; sub < r.sharedMesh.subMeshCount; sub++) triangles += (int)r.sharedMesh.GetIndexCount(sub) / 3;
                }
                foreach (string missing in wanted) log.AppendLine($"  {System.IO.Path.GetFileName(path)}: no part named '{missing}'");
                GameObject saved = PrefabUtility.SaveAsPrefabAsset(instance, path);
                log.AppendLine($"  {System.IO.Path.GetFileName(path)}: {shown} parts, {triangles} triangles");
                return saved;
            }
            finally { UnityEditor.SceneManagement.EditorSceneManager.ClosePreviewScene(scene); }
        }

        private static string[] Join(string[] head, params string[] rest)
        {
            var all = new List<string>(head);
            all.AddRange(rest);
            return all.ToArray();
        }

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = System.IO.Path.GetDirectoryName(path).Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, System.IO.Path.GetFileName(path));
        }
    }
}
