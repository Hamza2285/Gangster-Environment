using System.Collections.Generic;
using System.IO;
using System.Text;
using OpenworldCrime.Player;
using UnityEditor;
using UnityEngine;

namespace OpenworldCrime.EditorTools
{
    /// <summary>
    /// Builds Jason's clothes from <see cref="JasonWardrobeDesigns"/>: texture import settings (phone sizes), one material per
    /// design in Resources (loaded one at a time by WardrobeLook), the clothing store catalog, its icons (photographed on the
    /// model) and the wardrobe profile that ties them together. Safe to run again: everything is updated in place.
    /// Order for a fresh set-up: Set Up Jason Wardrobe, Set Up Jason Model, Make Jason Wardrobe Icons, Apply Jason Model To
    /// Player Prefab.
    /// </summary>
    public static class JasonWardrobeSetup
    {
        private const string SourceFolder = "Assets/FinalCharacter/";
        private const string ResourcesRoot = "Assets/_Project/Resources/";
        private const string DesignResources = "Characters/JasonClothes";
        private const string ProfilePath = ResourcesRoot + CharacterWardrobeProfile.ResourceFolder + "/Wardrobe_Jason.asset";
        private const string CatalogPath = JasonModelSetup.Folder + "/Jason Final Clothing Catalog.asset";
        private const string IconFolder = JasonModelSetup.Folder + "/ClothingIcons";
        private const int IconSize = 128;

        /// <summary>Meshes that take colour designs.</summary>
        public static string[] GarmentMeshes()
        {
            var names = new List<string>();
            foreach (JasonWardrobeDesigns.Garment g in JasonWardrobeDesigns.All())
                foreach (string mesh in g.meshes) if (!names.Contains(mesh)) names.Add(mesh);
            return names.ToArray();
        }

        /// <summary>Every mesh the store can switch on or off: the garments and the body pieces shown with them.</summary>
        public static string[] WardrobeParts()
        {
            var names = new List<string>(GarmentMeshes());
            foreach (JasonWardrobeDesigns.Garment g in JasonWardrobeDesigns.All())
                foreach (string part in g.skin) if (!names.Contains(part)) names.Add(part);
            if (!names.Contains("TopBody")) names.Add("TopBody");
            return names.ToArray();
        }

        /// <summary>Mesh name -> material of the starting outfit.</summary>
        public static Dictionary<string, Material> StarterMaterials()
        {
            var materials = new Dictionary<string, Material>();
            foreach (JasonWardrobeDesigns.Garment g in JasonWardrobeDesigns.All())
                foreach (JasonWardrobeDesigns.Design d in g.designs)
                    if (d.starter) foreach (string mesh in g.meshes) materials[mesh] = LoadMaterial(d.id);
            return materials;
        }

        public static Material LoadMaterial(string itemId) => AssetDatabase.LoadAssetAtPath<Material>(MaterialPath(itemId));

        private static string MaterialPath(string itemId) => $"{ResourcesRoot}{DesignResources}/{itemId}.mat";

        [MenuItem("Tools/OpenworldCrime/Characters/Set Up Jason Wardrobe")]
        public static void Run() => Debug.Log(SetUp());

        public static string SetUp()
        {
            var log = new StringBuilder("[JasonWardrobeSetup]\n");
            JasonModelSetup.EnsureFolder(ResourcesRoot + DesignResources);
            JasonModelSetup.EnsureFolder(Path.GetDirectoryName(ProfilePath).Replace('\\', '/'));
            List<JasonWardrobeDesigns.Garment> garments = JasonWardrobeDesigns.All();

            int textures = 0;
            AssetDatabase.StartAssetEditing(); // one import batch
            try
            {
                foreach (JasonWardrobeDesigns.Garment g in garments)
                    foreach (JasonWardrobeDesigns.Design d in g.designs)
                    {
                        if (Configure(g, d.colour, false, log)) textures++;
                        if (d.normal != null && Configure(g, d.normal, true, log)) textures++;
                    }
            }
            finally { AssetDatabase.StopAssetEditing(); }

            var designs = new List<CharacterWardrobeProfile.Design>();
            foreach (JasonWardrobeDesigns.Garment g in garments)
                foreach (JasonWardrobeDesigns.Design d in g.designs)
                {
                    JasonModelSetup.LitMaterial(MaterialPath(d.id), Source(g, d.colour), d.normal != null ? Source(g, d.normal) : null, g.smoothness, g.metallic, g.twoSided);
                    designs.Add(new CharacterWardrobeProfile.Design { itemId = d.id, materialResource = $"{DesignResources}/{d.id}", meshes = g.meshes });
                }

            ClothingCatalog catalog = BuildCatalog(garments);
            var profile = LoadOrCreate<CharacterWardrobeProfile>(ProfilePath);
            profile.EditorSetup(catalog, designs.ToArray());
            EditorUtility.SetDirty(profile);
            AssetDatabase.SaveAssets();
            log.AppendLine($"  {textures} textures, {designs.Count} designs, catalog {CatalogPath}, profile {ProfilePath}");
            return log.ToString();
        }

        private static string Source(JasonWardrobeDesigns.Garment g, string file) =>
            file.StartsWith("Assets/") ? file : SourceFolder + g.folder + "/" + file;

        private static bool Configure(JasonWardrobeDesigns.Garment g, string file, bool normal, StringBuilder log)
        {
            string path = Source(g, file);
            bool found = JasonModelSetup.ConfigureTexture(path, normal ? g.normalSize : g.colourSize, normal, coarse: g.coarse && !normal);
            if (!found) log.AppendLine($"  texture missing: {path}");
            return found;
        }

        private static ClothingCatalog BuildCatalog(List<JasonWardrobeDesigns.Garment> garments)
        {
            var catalog = LoadOrCreate<ClothingCatalog>(CatalogPath);
            catalog.characterId = "jason";
            catalog.storeName = "Miami Clothing Store";
            // Body pieces come with each item's parts instead.
            catalog.armsPart = "";
            catalog.legsPart = "";
            var bare = new ClothingCatalog.Item
            {
                id = JasonWardrobeDesigns.BareTopId, displayName = "Bare Chest", description = "No shirt. Ink out.", starter = true,
                parts = new[] { "TopBody", JasonWardrobeDesigns.Watch }
            };
            catalog.categories = new[]
            {
                Category("tops", "Tops", ClothingCatalog.Focus.Torso, garments, bare),
                Category("bottoms", "Bottoms", ClothingCatalog.Focus.Legs, garments, null),
                Category("shoes", "Shoes", ClothingCatalog.Focus.Feet, garments, null),
                Category("caps", "Caps", ClothingCatalog.Focus.Head, garments, Nothing("caps_none", "No Cap", "Let the hair breathe.")),
                Category("glasses", "Glasses", ClothingCatalog.Focus.Head, garments, Nothing("glasses_none", "No Glasses", "Let them see your eyes.")),
                Category("masks", "Masks", ClothingCatalog.Focus.Head, garments, Nothing("masks_none", "No Mask", "Nothing to hide.")),
            };
            EditorUtility.SetDirty(catalog);
            return catalog;
        }

        private static ClothingCatalog.Item Nothing(string id, string name, string about) =>
            new ClothingCatalog.Item { id = id, displayName = name, description = about, starter = true };

        private static ClothingCatalog.Category Category(string id, string name, ClothingCatalog.Focus focus,
                                                         List<JasonWardrobeDesigns.Garment> garments, ClothingCatalog.Item first)
        {
            var items = new List<ClothingCatalog.Item>();
            if (first != null) items.Add(first);
            foreach (JasonWardrobeDesigns.Garment g in garments)
            {
                if (g.category != id) continue;
                var parts = new List<string>(g.meshes);
                parts.AddRange(g.skin);
                foreach (JasonWardrobeDesigns.Design d in g.designs)
                    items.Add(new ClothingCatalog.Item
                    {
                        id = d.id, displayName = d.name, description = g.about, price = d.starter ? 0 : g.price, starter = d.starter,
                        parts = parts.ToArray()
                    });
            }
            // A garment worn in a new game comes before "nothing": the category's first item is its default.
            var starters = items.FindAll(item => item.starter && item != first);
            items.RemoveAll(item => item.starter && item != first);
            items.InsertRange(0, starters);
            foreach (ClothingCatalog.Item item in items) item.icon = AssetDatabase.LoadAssetAtPath<Sprite>($"{IconFolder}/{item.id}.png");
            return new ClothingCatalog.Category { id = id, displayName = name, focus = focus, defaultItem = items[0].id, items = items.ToArray() };
        }

        private static T LoadOrCreate<T>(string path) where T : ScriptableObject
        {
            var asset = AssetDatabase.LoadAssetAtPath<T>(path);
            if (asset != null) return asset;
            asset = ScriptableObject.CreateInstance<T>();
            AssetDatabase.CreateAsset(asset, path);
            return asset;
        }

        // ------------------------------------------------------------------ icons

        /// <summary>Photographs every item on the model (only the garment, clear background) and puts the pictures in the catalog.</summary>
        [MenuItem("Tools/OpenworldCrime/Characters/Make Jason Wardrobe Icons")]
        public static void MakeIcons()
        {
            JasonModelSetup.EnsureFolder(IconFolder);
            var catalog = AssetDatabase.LoadAssetAtPath<ClothingCatalog>(CatalogPath);
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(JasonModelSetup.CasualPrefabPath);
            if (catalog == null || model == null) { Debug.LogError("[JasonWardrobeSetup] Run Set Up Jason Wardrobe and Set Up Jason Model first."); return; }

            var paths = new List<string>();
            using (var studio = new CharacterStudio(model))
            {
                foreach (ClothingCatalog.Category category in catalog.categories)
                    foreach (ClothingCatalog.Item item in category.items)
                    {
                        if (item.parts.Length == 0) continue;
                        JasonWardrobeDesigns.Garment garment = FindGarment(item.id);
                        string[] meshes = garment != null ? garment.meshes : new[] { "TopBody" };
                        studio.Show(meshes, meshes, LoadMaterial(item.id));
                        Texture2D picture = studio.Photograph(IconView(category.id, studio.Bounds()), category.id == "glasses" ? 25f : 15f, IconSize);
                        string path = $"{IconFolder}/{item.id}.png";
                        File.WriteAllBytes(path, picture.EncodeToPNG());
                        Object.DestroyImmediate(picture);
                        paths.Add(path);
                    }
            }
            AssetDatabase.Refresh();
            AssetDatabase.StartAssetEditing();
            try { foreach (string path in paths) ConfigureIcon(path); }
            finally { AssetDatabase.StopAssetEditing(); }
            foreach (ClothingCatalog.Category category in catalog.categories)
                foreach (ClothingCatalog.Item item in category.items) item.icon = AssetDatabase.LoadAssetAtPath<Sprite>($"{IconFolder}/{item.id}.png");
            EditorUtility.SetDirty(catalog);
            AssetDatabase.SaveAssets();
            Debug.Log($"[JasonWardrobeSetup] {paths.Count} icons in {IconFolder}");
        }

        private static JasonWardrobeDesigns.Garment FindGarment(string itemId)
        {
            foreach (JasonWardrobeDesigns.Garment g in JasonWardrobeDesigns.All())
                foreach (JasonWardrobeDesigns.Design d in g.designs) if (d.id == itemId) return g;
            return null;
        }

        // Tops are framed on the chest (the model's arms are stretched out); everything else on the whole item.
        private static Bounds IconView(string category, Bounds bounds) =>
            category == "tops" ? new Bounds(bounds.center, new Vector3(0.85f, 0.85f, 0.4f)) : bounds;

        private static void ConfigureIcon(string path)
        {
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single;
            importer.mipmapEnabled = false;
            importer.alphaIsTransparency = true;
            importer.maxTextureSize = IconSize;
            TextureImporterPlatformSettings android = importer.GetPlatformTextureSettings("Android");
            android.overridden = true;
            android.maxTextureSize = IconSize;
            android.format = TextureImporterFormat.ASTC_6x6;
            importer.SetPlatformTextureSettings(android);
            importer.SaveAndReimport();
        }
    }
}
