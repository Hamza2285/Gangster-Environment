using System;
using System.Collections.Generic;
using UnityEngine;

namespace OpenworldCrime.Player
{
    /// <summary>
    /// Puts the colour designs on a character's clothes. The store's <see cref="PlayerWardrobe"/> decides what is worn, saves it
    /// and switches the meshes on and off; this component follows it, loads the worn (or tried on) item's material from
    /// Resources, puts it on the garment's meshes, and unloads the textures of designs that are no longer worn or shown. Checks for changes when the
    /// wardrobe reports one, when the character is switched on, and every frame only while the store menu is open (the wardrobe
    /// has no event for trying things on).
    /// Added at run time by <see cref="CharacterWardrobeInstaller"/>.
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(-50)] // before CharacterNightFill, which then lights the new clothes in the same frame
    public class WardrobeLook : MonoBehaviour
    {
        private static readonly int BaseMapId = Shader.PropertyToID("_BaseMap");
        private static readonly int BumpMapId = Shader.PropertyToID("_BumpMap");

        [SerializeField] private CharacterWardrobeProfile profile;

        private readonly Dictionary<string, SkinnedMeshRenderer> meshes = new Dictionary<string, SkinnedMeshRenderer>();
        private readonly Dictionary<string, CharacterWardrobeProfile.Design> designs = new Dictionary<string, CharacterWardrobeProfile.Design>();
        private readonly Dictionary<string, Material> loaded = new Dictionary<string, Material>();
        private readonly List<string> unused = new List<string>();
        private string[] shown = new string[0];   // item id per catalog category, as last applied
        private PlayerWardrobe wardrobe;
        private CharacterNightFill nightFill;
        private bool menuWasOpen;
        private bool wornLookApplied;

        /// <summary>Raised after a character's worn clothes changed on the model (not while only trying things on).</summary>
        public static event Action<WardrobeLook> WornLookChanged;
        /// <summary>
        /// Raised just before a design's material and textures are unloaded. Whoever holds a copy of the material must drop it:
        /// the copy would keep pointing at the unloaded textures, even after the design is loaded again.
        /// </summary>
        public static event Action<Material> DesignUnloading;

        public CharacterWardrobeProfile Profile => profile;
        /// <summary>Designs whose textures are in memory now.</summary>
        public int LoadedDesigns => loaded.Count;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            WornLookChanged = null;
            DesignUnloading = null;
        }

        public void Configure(CharacterWardrobeProfile wardrobeProfile) => profile = wardrobeProfile;

        private void Start()
        {
            if (profile == null || profile.Catalog == null)
            {
                Debug.LogError($"[{nameof(WardrobeLook)}] No wardrobe profile or catalog on '{name}'; clothes keep their plain look.", this);
                enabled = false;
                return;
            }
            foreach (SkinnedMeshRenderer r in GetComponentsInChildren<SkinnedMeshRenderer>(true))
                if (!meshes.ContainsKey(r.name)) meshes[r.name] = r;
            foreach (CharacterWardrobeProfile.Design design in profile.Designs) designs[design.itemId] = design;
            shown = new string[profile.Catalog.categories.Length];

            wardrobe = PlayerWardrobe.Attach(gameObject, profile.Catalog);
            wardrobe.Changed += ApplyLook;
            nightFill = GetComponentInChildren<CharacterNightFill>(true);
            ApplyLook();
        }

        private void OnEnable()
        {
            if (wardrobe != null) ApplyLook();
        }

        private void OnDestroy()
        {
            if (wardrobe != null) wardrobe.Changed -= ApplyLook;
        }

        private void LateUpdate()
        {
            bool menuOpen = ClothingStoreMenu.IsOpen;
            if (menuOpen || menuWasOpen) ApplyLook();   // once more after closing: what was only tried on is taken off
            menuWasOpen = menuOpen;
        }

        private void ApplyLook()
        {
            ClothingCatalog.Category[] categories = profile.Catalog.categories;
            bool changed = false, worn = true;
            for (int i = 0; i < categories.Length; i++)
            {
                string itemId = wardrobe.ShowingId(categories[i].id);
                if (itemId != wardrobe.EquippedId(categories[i].id)) worn = false;
                if (itemId == shown[i]) continue;
                shown[i] = itemId;
                changed = true;
                PutOn(itemId);
            }
            if (changed)
            {
                UnloadUnused(categories);
                wornLookApplied = false;
                RefreshNightFill();
            }
            if (!worn || wornLookApplied) return;
            wornLookApplied = true;
            WornLookChanged?.Invoke(this);
        }

        // The character's night light looks for new clothes only every 1.5 seconds, and until then they show almost black.
        // Switching it off and on makes it look again at once.
        private void RefreshNightFill()
        {
            if (nightFill == null || !nightFill.isActiveAndEnabled) return;
            nightFill.enabled = false;
            nightFill.enabled = true;
        }

        private void PutOn(string itemId)
        {
            if (string.IsNullOrEmpty(itemId) || !designs.TryGetValue(itemId, out CharacterWardrobeProfile.Design design)) return;
            if (string.IsNullOrEmpty(design.materialResource)) return;
            if (!loaded.TryGetValue(itemId, out Material material))
            {
                material = Resources.Load<Material>(design.materialResource);
                if (material == null)
                {
                    Debug.LogWarning($"[{nameof(WardrobeLook)}] No material '{design.materialResource}' in Resources for '{itemId}'.", this);
                    return;
                }
                loaded[itemId] = material;
            }
            foreach (string part in design.meshes)
            {
                if (meshes.TryGetValue(part, out SkinnedMeshRenderer r)) r.sharedMaterial = material;
                else Debug.LogWarning($"[{nameof(WardrobeLook)}] '{name}' has no mesh '{part}' for '{itemId}'.", this);
            }
        }

        // Designs neither showing nor worn leave memory. The worn one stays loaded while something else is tried on.
        private void UnloadUnused(ClothingCatalog.Category[] categories)
        {
            unused.Clear();
            foreach (string itemId in loaded.Keys)
            {
                if (Array.IndexOf(shown, itemId) >= 0) continue;
                bool worn = false;
                foreach (ClothingCatalog.Category category in categories) if (wardrobe.EquippedId(category.id) == itemId) { worn = true; break; }
                if (!worn) unused.Add(itemId);
            }
            foreach (string itemId in unused)
            {
                Material material = loaded[itemId];
                loaded.Remove(itemId);
                DesignUnloading?.Invoke(material);
                Texture colour = material.GetTexture(BaseMapId), normal = material.GetTexture(BumpMapId);
                // The garment's hidden meshes must not point at an unloaded material.
                foreach (string part in designs[itemId].meshes)
                    if (meshes.TryGetValue(part, out SkinnedMeshRenderer r) && r.sharedMaterial == material) r.sharedMaterial = null;
                if (colour != null) Resources.UnloadAsset(colour);
                if (normal != null) Resources.UnloadAsset(normal);
                Resources.UnloadAsset(material);
            }
        }
    }
}
