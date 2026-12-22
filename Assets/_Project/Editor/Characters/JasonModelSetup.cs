using System.Collections.Generic;
using System.Text;
using OpenworldCrime.Player;
using UnityEditor;
using UnityEngine;

namespace OpenworldCrime.EditorTools
{
    /// <summary>
    /// Sets up Jason's final model (Assets/FinalCharacter/T-Pose_Facial_Rig.fbx): humanoid import at Jason's size, URP Lit
    /// materials for skin, head, eyes, hair and the untextured parts, the outfit prefabs (casual for the open world, prison for
    /// the interrogation room) and the PlayerModel_Jason profile. The clothes themselves (designs, store catalog, icons) are
    /// made by <see cref="JasonWardrobeSetup"/>; every garment mesh it sells is kept on the character, hidden until worn.
    /// "Apply Jason Model To Player Prefab" then bakes the casual outfit into Player_Jason.prefab (see BakePlayerPrefab).
    /// Safe to run again: everything is updated in place.
    /// </summary>
    public static class JasonModelSetup
    {
        public const string ModelPath = "Assets/FinalCharacter/T-Pose_Facial_Rig.fbx";
        public const string Folder = "Assets/_Project/Characters/Jason";
        private const string MaterialFolder = Folder + "/Materials";
        public const string CasualPrefabPath = Folder + "/Jason_Casual.prefab";
        public const string PrisonPrefabPath = Folder + "/Jason_Prison.prefab";
        // The fitted character (clothes refitted to the body, seams closed, ring and little fingers rigged) and its avatar.
        // When they are in the project the game wears them instead of Jason_Casual; the prefab itself is never changed.
        public const string FittedPrefabPath = Folder + "/FinalFit/Jason_Casual_Final.prefab";
        private const string FittedAvatarPath = Folder + "/FinalFit/Jason_Complete_Hands_Avatar.asset";
        public const string PlayPrefabPath = Folder + "/Jason_Casual_Play.prefab";
        private const string ProfileFolder = "Assets/_Project/Resources/" + PlayerModelProfile.ResourceFolder;
        private const string ProfilePath = ProfileFolder + "/PlayerModel_Jason.asset";
        private const string SkinFolder = "Assets/JasonTextures/";
        private const string HairFolder = "Assets/FinalCharacter/";
        // FinalCharacter/Hair.png in the strands' brown, with a soft hairline (the delivered picture has no alpha, so the scalp
        // piece ended in a hard edge across the forehead).
        private const string ScalpTexture = Folder + "/Textures/T_Jason_Scalp.png";
        public const string PlayerPrefabPath = "Assets/_Project/Prefabs/Characters/Player_Jason.prefab";
        private const string GarmentMaterial = "Garment";

        // Same in-game height as before: hips 1.17 m up before the player's 0.89 scale.
        private const float ImportScale = 1.12f;

        // Head, face, hair and hands shared by both outfits. Hair_0 is the short hair painted on the scalp, under the strands.
        private static readonly string[] HeadParts = { "Head_1", "Teeth", "Eyes", "Eyelash", "EyeBrown", "MaleHair", "Hair_0", "Hands" };

        /// <summary>Open world, new game: white vest over its skin piece (TopBody_3: neck, shoulders, arms), jeans, runners, watch.</summary>
        public static readonly string[] CasualParts = Join(HeadParts, "HShirt_In_1", "TopBody_3", "HandWatch", "Pant", "Feet", "polySurface24", "polySurface26");

        /// <summary>Interrogation room: the FBX's prison set.</summary>
        public static readonly string[] PrisonParts = Join(HeadParts, "TopBody_P", "Prision_Shirt_in_A", "Prision_Shirt_in_B", "Prison_Shirt_out", "Prision_pant", "FabricShoes_1");
        private const string PrisonShirtDesign = "tops_scrub_teal";

        private struct Look
        {
            public Color color;
            public float smoothness;
            public float metallic;
            public string baseMap;   // texture path (colour, white when textured), or null
            public string normalMap;
            public float cutoff;     // above 0: alpha-tested, two-sided cards (hair, eyelashes)
            public Look(float r, float g, float b, float smoothness, float metallic = 0f)
            {
                color = new Color(r, g, b, 1f);
                this.smoothness = smoothness;
                this.metallic = metallic;
                baseMap = null;
                normalMap = null;
                cutoff = 0f;
            }
            public Look Textured(string baseMap, string normalMap = null, float cutoff = 0f)
            {
                Look look = this;
                look.baseMap = baseMap;
                look.normalMap = normalMap;
                look.cutoff = cutoff;
                return look;
            }
        }

        // FBX material (without the trailing "1") -> our material.
        private static readonly Dictionary<string, Look> Looks = new Dictionary<string, Look>
        {
            { "MI_BodySkin_MU", new Look(1f, 1f, 1f, 0.3f).Textured(SkinFolder + "T_MU_Body_BC.tga", SkinFolder + "T_MU_Body_N.tga") },
            { "MI_HeadSkin_MU", new Look(1f, 1f, 1f, 0.3f).Textured(SkinFolder + "T_MU_Head_BC.tga", SkinFolder + "T_MU_Head_N.tga") },
            { "MI_Teeth", new Look(0.85f, 0.82f, 0.74f, 0.5f) },
            { "MI_Eyes", new Look(1f, 1f, 1f, 0.85f).Textured(SkinFolder + "T_Eye_BC.tga") },
            { "MI_Eyelash", new Look(0.05f, 0.04f, 0.035f, 0.1f).Textured(SkinFolder + "T_Eyelash_BC.TGA", null, 0.35f) },
            { "MI_EyeBrows", new Look(1f, 1f, 1f, 0.1f).Textured(HairFolder + "T_Hair_BC_Realistic_HD.png", null, 0.25f) },
            { "MI_Hairs", new Look(1f, 1f, 1f, 0.28f).Textured(HairFolder + "T_Hair_BC_Realistic_HD.png", null, 0.15f) },
            { "MI_Hair", new Look(1f, 1f, 1f, 0.15f).Textured(ScalpTexture, null, 0.5f) },
            // No textures were delivered for these: plain colours.
            { "MI_HandWatch", new Look(0.62f, 0.6f, 0.56f, 0.75f, 0.85f) },
            { "MI_PShirt_in", new Look(0.86f, 0.86f, 0.84f, 0.12f) },
            { "MI_PPant", new Look(0.42f, 0.6f, 0.66f, 0.12f) },
            { "MI_FabricShoes", new Look(0.82f, 0.82f, 0.8f, 0.2f) },
            // Every garment mesh until a design is put on it.
            { GarmentMaterial, new Look(0.5f, 0.5f, 0.5f, 0.1f) },
        };

        [MenuItem("Tools/OpenworldCrime/Characters/Set Up Jason Model")]
        public static void Run() => Debug.Log(SetUp());

        public static string SetUp()
        {
            var log = new StringBuilder("[JasonModelSetup]\n");
            EnsureFolder(MaterialFolder);
            EnsureFolder(ProfileFolder);
            ConfigureTextures();
            Avatar avatar = ConfigureImport(log);
            if (avatar == null) return log.Append("  stopped: no valid humanoid avatar").ToString();

            string[] wardrobe = JasonWardrobeSetup.WardrobeParts();
            GameObject casual = BuildOutfit(CasualPrefabPath, CasualParts, wardrobe, JasonWardrobeSetup.StarterMaterials(), log);
            var prisonShirt = new Dictionary<string, Material> { { "Prison_Shirt_out", JasonWardrobeSetup.LoadMaterial(PrisonShirtDesign) } };
            BuildOutfit(PrisonPrefabPath, PrisonParts, new string[0], prisonShirt, log);

            var profile = AssetDatabase.LoadAssetAtPath<PlayerModelProfile>(ProfilePath);
            if (profile == null)
            {
                profile = ScriptableObject.CreateInstance<PlayerModelProfile>();
                AssetDatabase.CreateAsset(profile, ProfilePath);
            }
            profile.EditorSetup("jason", casual, avatar, wardrobe);
            EditorUtility.SetDirty(profile);
            AssetDatabase.SaveAssets();
            log.AppendLine($"  profile: {ProfilePath}, {wardrobe.Length} wardrobe parts");
            UseFitted(log);
            return log.ToString();
        }

        [MenuItem("Tools/OpenworldCrime/Characters/Use Fitted Jason Model")]
        public static void UseFittedMenu()
        {
            var log = new StringBuilder("[JasonModelSetup]\n");
            UseFitted(log);
            Debug.Log(log.ToString());
        }

        /// <summary>
        /// Points the player profile at the fitted character: a prefab variant of it wearing exactly the starting outfit
        /// (every other part switched off), with the fitted avatar. Does nothing when the fitted character is not there or
        /// lacks a part the wardrobe sells. Returns whether the profile now uses it.
        /// </summary>
        public static bool UseFitted(StringBuilder log)
        {
            var fitted = AssetDatabase.LoadAssetAtPath<GameObject>(FittedPrefabPath);
            var avatar = AssetDatabase.LoadAssetAtPath<Avatar>(FittedAvatarPath);
            var profile = AssetDatabase.LoadAssetAtPath<PlayerModelProfile>(ProfilePath);
            if (fitted == null || avatar == null || profile == null) { log.AppendLine("  fitted model: not in the project, Jason_Casual is used"); return false; }
            if (!avatar.isValid || !avatar.isHuman) { log.AppendLine("  fitted model: avatar is not a valid humanoid, Jason_Casual is used"); return false; }

            string[] wardrobe = JasonWardrobeSetup.WardrobeParts();
            UnityEngine.SceneManagement.Scene scene = UnityEditor.SceneManagement.EditorSceneManager.NewPreviewScene();
            try
            {
                var instance = (GameObject)PrefabUtility.InstantiatePrefab(fitted, scene);
                var worn = new HashSet<string>(CasualParts);
                var needed = new HashSet<string>(CasualParts);
                needed.UnionWith(wardrobe);
                int shown = 0, hidden = 0;
                foreach (SkinnedMeshRenderer r in instance.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                {
                    needed.Remove(r.name);
                    bool on = worn.Contains(r.name);
                    r.gameObject.SetActive(on);
                    if (on) shown++; else hidden++;
                }
                if (needed.Count > 0)
                {
                    log.AppendLine($"  fitted model: lacks {string.Join(", ", needed)}; Jason_Casual is used");
                    return false;
                }
                GameObject play = PrefabUtility.SaveAsPrefabAsset(instance, PlayPrefabPath);
                profile.EditorSetup("jason", play, avatar, wardrobe);
                EditorUtility.SetDirty(profile);
                AssetDatabase.SaveAssets();
                log.AppendLine($"  fitted model: profile uses {PlayPrefabPath} ({shown} parts worn, {hidden} hidden) with {avatar.name}");
                return true;
            }
            finally { UnityEditor.SceneManagement.EditorSceneManager.ClosePreviewScene(scene); }
        }

        // Humanoid avatar from the model, Jason's size, no animation clips, our materials on every part that is used.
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

            var materials = new Dictionary<string, Material>();
            foreach (KeyValuePair<string, Look> pair in Looks) materials[pair.Key] = GetMaterial(pair.Key, pair.Value);
            // Names as they are in the file (the garments' are long generated ones). Already remapped ones keep their remap.
            int remapped = 0;
            foreach (Object o in AssetDatabase.LoadAllAssetsAtPath(ModelPath))
            {
                if (!(o is Material source)) continue;
                string key = source.name.EndsWith("1") ? source.name.Substring(0, source.name.Length - 1) : source.name;
                if (!materials.TryGetValue(key, out Material ours))
                {
                    if (!source.name.StartsWith("tripo_")) continue; // clothes that are not used
                    ours = materials[GarmentMaterial];
                }
                importer.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), source.name), ours);
                remapped++;
            }
            importer.SaveAndReimport();
            int fixedBones = FixSkeletonUnits(importer);

            Avatar avatar = null;
            foreach (Object o in AssetDatabase.LoadAllAssetsAtPath(ModelPath)) if (o is Avatar a) avatar = a;
            bool ok = avatar != null && avatar.isValid && avatar.isHuman;
            log.AppendLine($"  import: humanoid avatar {(ok ? "ok" : "INVALID")}, scale {ImportScale}, {remapped} materials newly remapped, {fixedBones} avatar bones corrected");
            return ok ? avatar : null;
        }

        // The FBX is in centimetres and Unity builds this model's avatar skeleton from the unconverted bone offsets (100x too
        // long), so a humanoid Animator would stretch the skeleton a hundredfold. The avatar's bone positions are set to the
        // imported (metre) bone positions; rotations (the avatar's T-pose) are kept, except for the arms (JasonNaturalShoulders).
        // Always worked out from the imported model, so running it again changes nothing. Returns how many bones were corrected.
        private static int FixSkeletonUnits(ModelImporter importer)
        {
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath);
            var byName = new Dictionary<string, Transform>();
            foreach (Transform t in model.GetComponentsInChildren<Transform>(true)) byName[t.name] = t;

            var positions = new Dictionary<string, Vector3>();
            var rotations = new Dictionary<string, Quaternion>();
            foreach (KeyValuePair<string, Transform> pair in byName) positions[pair.Key] = pair.Value.localPosition;

            HumanDescription description = importer.humanDescription;
            SkeletonBone[] skeleton = description.skeleton;
            new JasonNaturalShoulders().AvatarArms(skeleton, positions, rotations);
            int changed = 0;
            for (int i = 0; i < skeleton.Length; i++)
            {
                if (!positions.TryGetValue(skeleton[i].name, out Vector3 position)) continue;
                bool turned = rotations.TryGetValue(skeleton[i].name, out Quaternion rotation) && Quaternion.Angle(skeleton[i].rotation, rotation) > 0.1f;
                if (!turned && (skeleton[i].position - position).sqrMagnitude < 1e-8f) continue;
                skeleton[i].position = position;
                if (turned) skeleton[i].rotation = rotation;
                changed++;
            }
            if (changed == 0) return 0;
            description.skeleton = skeleton;
            importer.humanDescription = description;
            importer.SaveAndReimport();
            return changed;
        }

        // Phones get ASTC at a size that fits a character close to the camera.
        private static void ConfigureTextures()
        {
            ConfigureTexture(SkinFolder + "T_MU_Body_BC.tga", 2048);
            ConfigureTexture(SkinFolder + "T_MU_Body_N.tga", 2048, normal: true);
            ConfigureTexture(SkinFolder + "T_MU_Head_BC.tga", 2048);
            ConfigureTexture(SkinFolder + "T_MU_Head_N.tga", 2048, normal: true);
            ConfigureTexture(SkinFolder + "T_Eye_BC.tga", 512);
            ConfigureTexture(SkinFolder + "T_Eyelash_BC.TGA", 512, alpha: true);
            ConfigureTexture(HairFolder + "T_Hair_BC_Realistic_HD.png", 1024, alpha: true);
            ConfigureTexture(ScalpTexture, 512, alpha: true);
        }

        /// <summary>Import settings of one character texture; reimports only when something changes. Returns false when missing.</summary>
        public static bool ConfigureTexture(string path, int size, bool normal = false, bool alpha = false, bool coarse = false)
        {
            var importer = AssetImporter.GetAtPath(path) as TextureImporter;
            if (importer == null) return false;
            TextureImporterFormat format = alpha ? TextureImporterFormat.ASTC_4x4 : coarse ? TextureImporterFormat.ASTC_8x8 : TextureImporterFormat.ASTC_6x6;
            TextureImporterType type = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            TextureImporterAlphaSource alphaSource = alpha ? TextureImporterAlphaSource.FromInput : TextureImporterAlphaSource.None;
            TextureImporterPlatformSettings android = importer.GetPlatformTextureSettings("Android");
            if (importer.textureType == type && importer.maxTextureSize == size && importer.alphaSource == alphaSource
                && android.overridden && android.maxTextureSize == size && android.format == format) return true;
            importer.textureType = type;
            importer.sRGBTexture = !normal;
            importer.alphaSource = alphaSource;
            importer.alphaIsTransparency = alpha;
            importer.mipmapEnabled = true;
            importer.mipMapsPreserveCoverage = alpha; // thin hair cards stay as dense further away
            importer.alphaTestReferenceValue = 0.3f;
            importer.isReadable = false;
            importer.maxTextureSize = size;
            importer.textureCompression = TextureImporterCompression.Compressed;
            android.overridden = true;
            android.maxTextureSize = size;
            android.format = format;
            android.compressionQuality = (int)TextureCompressionQuality.Normal;
            importer.SetPlatformTextureSettings(android);
            importer.SaveAndReimport();
            return true;
        }

        private static Material GetMaterial(string sourceName, Look look)
        {
            bool cutout = look.cutoff > 0f;
            Material material = LitMaterial($"{MaterialFolder}/Jason_{sourceName.Replace("MI_", "")}.mat", look.baseMap, look.normalMap, look.smoothness, look.metallic, cutout);
            material.SetColor("_BaseColor", look.color);
            material.SetFloat("_AlphaClip", cutout ? 1f : 0f);
            material.SetFloat("_Cutoff", cutout ? look.cutoff : 0.5f);
            if (cutout) material.EnableKeyword("_ALPHATEST_ON");
            else material.DisableKeyword("_ALPHATEST_ON");
            material.renderQueue = cutout ? (int)UnityEngine.Rendering.RenderQueue.AlphaTest : -1;
            material.SetOverrideTag("RenderType", cutout ? "TransparentCutout" : "Opaque");
            return material;
        }

        /// <summary>An opaque URP Lit material asset with these maps, created or updated in place.</summary>
        public static Material LitMaterial(string path, string baseMap, string normalMap, float smoothness, float metallic, bool twoSided)
        {
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                AssetDatabase.CreateAsset(material, path);
            }
            material.SetColor("_BaseColor", Color.white);
            material.SetFloat("_Smoothness", smoothness);
            material.SetFloat("_Metallic", metallic);
            material.SetTexture("_BaseMap", string.IsNullOrEmpty(baseMap) ? null : AssetDatabase.LoadAssetAtPath<Texture2D>(baseMap));
            Texture2D normal = string.IsNullOrEmpty(normalMap) ? null : AssetDatabase.LoadAssetAtPath<Texture2D>(normalMap);
            material.SetTexture("_BumpMap", normal);
            material.SetFloat("_BumpScale", 1f);
            if (normal != null) material.EnableKeyword("_NORMALMAP");
            else material.DisableKeyword("_NORMALMAP");
            material.SetFloat("_Cull", (float)(twoSided ? UnityEngine.Rendering.CullMode.Off : UnityEngine.Rendering.CullMode.Back));
            material.doubleSidedGI = twoSided;
            material.enableInstancing = true;
            EditorUtility.SetDirty(material);
            return material;
        }

        /// <summary>
        /// Puts the casual outfit into Player_Jason.prefab itself (same re-skin the run-time install does: Jason's bones are
        /// kept, the old meshes are removed, the new ones are bound to the bones, the model's avatar, ragdoll anchors refitted),
        /// so the Scene view shows the new model and the run-time install finds the marker and skips.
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
                int worn = 0, hidden = 0;
                foreach (SkinnedMeshRenderer r in root.GetComponentsInChildren<SkinnedMeshRenderer>(true)) if (r.gameObject.activeSelf) worn++; else hidden++;
                return $"[JasonModelSetup] {PlayerPrefabPath} now wears {profile.Model.name} ({worn} visible skinned meshes, {hidden} hidden wardrobe parts)";
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }

        // A prefab variant of the model with the outfit's parts switched on, the spare ones kept switched off and all others
        // removed (so builds do not carry their meshes).
        private static GameObject BuildOutfit(string path, string[] parts, string[] spare, Dictionary<string, Material> materials, StringBuilder log)
        {
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath);
            // Built in a preview scene so the open scene is never touched.
            UnityEngine.SceneManagement.Scene scene = UnityEditor.SceneManagement.EditorSceneManager.NewPreviewScene();
            var instance = (GameObject)PrefabUtility.InstantiatePrefab(model, scene);
            try
            {
                var shoulders = new JasonNaturalShoulders();
                var wanted = new HashSet<string>(parts);
                int shown = 0, kept = 0, triangles = 0;
                foreach (SkinnedMeshRenderer r in instance.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                {
                    bool on = wanted.Remove(r.name);
                    if (!on && System.Array.IndexOf(spare, r.name) < 0) { Object.DestroyImmediate(r.gameObject); continue; }
                    r.gameObject.SetActive(on);
                    shoulders.Apply(r, log);
                    if (materials.TryGetValue(r.name, out Material material)) r.sharedMaterial = material;
                    if (!on) { kept++; continue; }
                    shown++;
                    for (int sub = 0; sub < r.sharedMesh.subMeshCount; sub++) triangles += (int)r.sharedMesh.GetIndexCount(sub) / 3;
                }
                shoulders.PoseArms(instance); // after every part was read in the model's own pose
                foreach (string missing in wanted) log.AppendLine($"  {System.IO.Path.GetFileName(path)}: no part named '{missing}'");
                GameObject saved = PrefabUtility.SaveAsPrefabAsset(instance, path);
                log.AppendLine($"  {System.IO.Path.GetFileName(path)}: {shown} parts worn, {triangles} triangles; {kept} spare parts");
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

        public static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = System.IO.Path.GetDirectoryName(path).Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, System.IO.Path.GetFileName(path));
        }
    }
}
