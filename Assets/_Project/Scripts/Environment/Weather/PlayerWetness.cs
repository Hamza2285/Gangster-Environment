using System.Collections.Generic;
using UnityEngine;

namespace OpenworldCrime.Environment
{
    /// <summary>
    /// The played character gets wet in the rain and dries afterwards (Jason / Mia; follows whichever is active). Wetness rises
    /// with <see cref="WeatherManager.Intensity"/> while on foot (not while sheltered in a vehicle) and falls slowly once out of
    /// the rain. Look: while wet, the character's skinned meshes show runtime copies of their materials (one copy per source
    /// material, made once and shared by both characters) with a slightly darker base colour and a little more smoothness - wet
    /// cloth and skin - and a few drops fall off the body (one small pooled particle system, re-parented on character switch).
    /// Materials on disk are never changed; once dry the original materials are put back.
    /// Material copies rather than MaterialPropertyBlocks: at night CharacterNightFill lights the character through a
    /// renderer-wide property block (custom-provided light probe SH). A per-material property block replaces that block for its
    /// material, so the wet blocks wiped the night fill's probe lighting and the character turned almost black in the night rain.
    /// Swimming soaks the character at once (PlayerSwimController); he drips and dries from there once out of the water.
    /// The drops follow the rain itself, not the slow drying: they ease off as the rain eases off and are gone Drip Fade Seconds
    /// after it stops, after leaving the water, or after getting under cover (a vehicle, a shop / interior). Putting on other
    /// clothes (PlayerWardrobe.Changed) dresses the character dry: wetness and drops start again from zero unless it is raining
    /// on him right then.
    /// Updates only when the wetness changed by a step; nothing per frame while dry.
    /// </summary>
    [DisallowMultipleComponent]
    public class PlayerWetness : MonoBehaviour
    {
        [SerializeField] private WeatherManager weather;
        [SerializeField] private ParticleSystem drips;
        [SerializeField, Min(1f)] private float wetSeconds = 25f;
        [SerializeField, Min(1f)] private float drySeconds = 120f;
        [Tooltip("Base colour multiplier at full wetness is (1 - this). Darker is what reads as wet (cloth soaks up water); " +
                 "keep it around 0.1.")]
        [SerializeField, Range(0f, 0.5f)] private float darken = 0.1f;
        [Tooltip("Smoothness added at full wetness. Keep it small: the character materials are one atlas each (skin, cloth, " +
                 "hair together) with normal maps, so more gloss shows as bright sky-coloured rims on every edge and speckled " +
                 "highlights on the skin, not as wetness.")]
        [SerializeField, Range(0f, 1f)] private float smoothnessBoost = 0.08f;
        [Tooltip("Wet smoothness never goes above this (glossier shows the rim / speckle above, and reflects the dark rain sky).")]
        [SerializeField, Range(0f, 1f)] private float maxWetSmoothness = 0.33f;
        [SerializeField, Min(0f)] private float maxDripRate = 9f;
        [Tooltip("Seconds the drops take to stop once the rain has stopped (or after getting out of the water / under cover).")]
        [SerializeField, Min(0.1f)] private float dripFadeSeconds = 3f;
        [SerializeField, Range(0.005f, 0.1f)] private float applyStep = 0.02f;

        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int SmoothnessId = Shader.PropertyToID("_Smoothness");

        private struct Slot { public Renderer renderer; public int index; public Material original; public Material wet; public Color baseColor; public float smoothness; }

        private readonly List<Slot> slots = new List<Slot>();
        private readonly List<Material> buffer = new List<Material>(8);
        // Clothing parts showing when the slots were built (to tell a clothes change from a cash change).
        private readonly HashSet<Renderer> shownParts = new HashSet<Renderer>();
        // Source material -> its wet copy. Kept for the component's lifetime (both characters, character switches).
        private readonly Dictionary<Material, Material> wetCopies = new Dictionary<Material, Material>();
        private bool wetShown;
        private PlayableCharacter player;
        private PlayerVehicleInteractionState vehicleState;
        private float wetness, applied = -1f;
        private float drip;
        private float nextLookup, nextWardrobeLookup;
        private bool swimming;
        private PlayerWardrobe wardrobe;

        /// <summary>How wet the played character is, 0-1.</summary>
        public float Wetness => wetness;

        private void Awake()
        {
            if (weather == null) { Debug.LogError($"[{nameof(PlayerWetness)}] No WeatherManager on '{name}'.", this); enabled = false; return; }
        }

        private void OnDestroy()
        {
            Clear();
            foreach (Material copy in wetCopies.Values) if (copy != null) Destroy(copy);
            wetCopies.Clear();
        }

        private void OnEnable()
        {
            OpenworldCrime.Player.PlayerSwimController.OnPlayerSwimmingChanged += HandleSwimming;
            OpenworldCrime.Player.WardrobeLook.WornLookChanged += HandleWornLookChanged;
            OpenworldCrime.Player.WardrobeLook.DesignUnloading += HandleDesignUnloading;
        }

        private void OnDisable()
        {
            OpenworldCrime.Player.PlayerSwimController.OnPlayerSwimmingChanged -= HandleSwimming;
            OpenworldCrime.Player.WardrobeLook.WornLookChanged -= HandleWornLookChanged;
            OpenworldCrime.Player.WardrobeLook.DesignUnloading -= HandleDesignUnloading;
            WatchWardrobe(null);
            swimming = false;
            drip = 0f;
            if (drips != null) drips.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            Clear();
            applied = -1f;
        }

        private void LateUpdate()
        {
            if (Time.unscaledTime >= nextLookup && (player == null || !player.gameObject.activeInHierarchy))
            {
                nextLookup = Time.unscaledTime + 0.5f;
                FindPlayer();
            }
            if (player == null) return;
            // The clothing store puts its wardrobe on the character when it is needed: picked up once it is there.
            if (wardrobe == null && Time.unscaledTime >= nextWardrobeLookup)
            {
                nextWardrobeLookup = Time.unscaledTime + 1f;
                WatchWardrobe(player.GetComponent<PlayerWardrobe>());
            }

            bool sheltered = vehicleState.InVehicle || IsIndoors();
            float rain = sheltered ? 0f : weather.Intensity;
            wetness = rain > wetness
                ? Mathf.MoveTowards(wetness, rain, Time.deltaTime / wetSeconds)
                : Mathf.MoveTowards(wetness, rain, Time.deltaTime / drySeconds);
            if (swimming) wetness = 1f;
            UpdateDrips(swimming ? 0f : Mathf.Min(wetness, rain), swimming);

            if (Mathf.Abs(wetness - applied) < applyStep && !(wetness == 0f && applied > 0f)) return;
            applied = wetness;
            Apply(wetness);
        }

        // Drops while it rains on the character (as heavy as the rain, never more than he is wet), and for a few seconds after.
        // Out of the water he comes out dripping fully and stops within the fade as well.
        private void UpdateDrips(float target, bool inWater)
        {
            if (inWater) drip = 1f;
            else drip = target >= drip ? target : Mathf.MoveTowards(drip, target, Time.deltaTime / dripFadeSeconds);
            if (drips == null) return;
            float rate = inWater ? 0f : drip * maxDripRate;
            var em = drips.emission;
            em.rateOverTime = rate;
            if (rate > 0.01f && !drips.isPlaying) drips.Play();
            else if (rate <= 0.01f && drips.isPlaying) drips.Stop();
        }

        // Under a roof: inside the clothing store (Hamza's, loaded into the city scene) or one of our interiors.
        private static bool IsIndoors()
        {
            var store = ClothingStoreTravel.Instance;
            if (store != null && store.Inside) return true;
            var interiors = OpenworldCrime.Interiors.InteriorTravelManager.Instance;
            return interiors != null && interiors.IsInside;
        }

        private void WatchWardrobe(PlayerWardrobe next)
        {
            if (wardrobe == next) return;
            if (wardrobe != null) wardrobe.Changed -= HandleOutfitChanged;
            wardrobe = next;
            if (wardrobe != null) wardrobe.Changed += HandleOutfitChanged;
        }

        // Fresh clothes are dry clothes: no wet look and no drops (unless it is raining on him right now, which wets them again
        // from zero). Changed is also raised for cash changes: only an actual look change resets anything.
        private void HandleOutfitChanged()
        {
            if (player == null || !IsOutfitDifferent()) return;
            StartDry();
        }

        // Same garment in another colour: other materials on the same parts, which the wardrobe's event alone does not show.
        private void HandleWornLookChanged(OpenworldCrime.Player.WardrobeLook look)
        {
            if (player != null && look.gameObject == player.gameObject) StartDry();
        }

        private void StartDry()
        {
            wetness = 0f;
            drip = 0f;
            if (drips != null) drips.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            RebuildSlots();
        }

        private void Apply(float w)
        {
            if (w <= 0.001f) { Clear(); return; }
            float k = w * w * (3f - 2f * w);
            foreach (Slot s in slots)
            {
                if (s.wet == null) continue;
                Color c = s.baseColor * (1f - darken * k);
                c.a = s.baseColor.a; // alpha untouched (cut-out hair, glass)
                s.wet.SetColor(BaseColorId, c);
                float wetSmooth = Mathf.Max(s.smoothness, Mathf.Min(s.smoothness + smoothnessBoost, maxWetSmoothness));
                s.wet.SetFloat(SmoothnessId, Mathf.Lerp(s.smoothness, wetSmooth, k));
            }
            if (!wetShown) Swap(true);
        }

        private void Clear()
        {
            if (wetShown) Swap(false);
        }

        // Puts the wet copies on (or the originals back). Only slots still showing the material we expect are touched, so a
        // material another system put on meanwhile is left alone. Allocates a little, but only when the look switches.
        private void Swap(bool wet)
        {
            wetShown = wet;
            Renderer current = null;
            Material[] materials = null;
            bool changed = false;
            foreach (Slot s in slots)
            {
                if (s.renderer == null || s.wet == null) continue;
                if (s.renderer != current)
                {
                    if (changed) current.sharedMaterials = materials;
                    current = s.renderer;
                    materials = current.sharedMaterials;
                    changed = false;
                }
                if (s.index >= materials.Length) continue;
                Material from = wet ? s.original : s.wet, to = wet ? s.wet : s.original;
                if (materials[s.index] != from) continue;
                materials[s.index] = to;
                changed = true;
            }
            if (changed && current != null) current.sharedMaterials = materials;
        }

        private void FindPlayer()
        {
            Clear();
            slots.Clear();
            WatchWardrobe(null);
            player = null;
            drip = 0f;
            if (drips != null) drips.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            foreach (PlayableCharacter c in PlayableCharacter.All)
                if (c != null && c.gameObject.activeInHierarchy) { player = c; break; }
            if (player == null) return;
            vehicleState = new PlayerVehicleInteractionState(player.GetComponent<OpenworldCrime.Player.PlayerVehicleInteraction>());
            WatchWardrobe(player.GetComponent<PlayerWardrobe>());
            nextWardrobeLookup = Time.unscaledTime + 1f;
            RebuildSlots();
            if (drips != null)
            {
                var animator = player.GetComponent<Animator>();
                Transform anchor = animator != null && animator.isHuman ? animator.GetBoneTransform(HumanBodyBones.Chest) : player.transform;
                drips.transform.SetParent(anchor != null ? anchor : player.transform, false);
                drips.transform.localPosition = Vector3.zero;
            }
        }

        // The played character's material slots (the wet look puts copies on them), the originals back on first.
        private void RebuildSlots()
        {
            Clear();
            slots.Clear();
            shownParts.Clear();
            if (player == null) return;
            foreach (SkinnedMeshRenderer r in player.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                r.GetSharedMaterials(buffer);
                for (int i = 0; i < buffer.Count; i++)
                {
                    Material m = buffer[i];
                    if (m == null || !m.HasProperty(BaseColorId) || !m.HasProperty(SmoothnessId) || wetCopies.ContainsValue(m)) continue;
                    if (!wetCopies.TryGetValue(m, out Material copy))
                    {
                        copy = new Material(m) { name = m.name + " (Wet)" };
                        wetCopies.Add(m, copy);
                    }
                    slots.Add(new Slot { renderer = r, index = i, original = m, wet = copy, baseColor = m.GetColor(BaseColorId), smoothness = m.GetFloat(SmoothnessId) });
                }
                if (r.gameObject.activeInHierarchy && r.enabled) shownParts.Add(r);
            }
            applied = -1f;
        }

        // A garment taken off for good leaves memory: its wet copy goes with it, or the copy would show without its textures
        // when the garment is put on again.
        private void HandleDesignUnloading(Material source)
        {
            if (!wetCopies.TryGetValue(source, out Material copy)) return;
            Clear();
            wetCopies.Remove(source);
            Destroy(copy);
        }

        // True when other clothing parts show than when the slots were last built (a purchase, not just cash).
        private bool IsOutfitDifferent()
        {
            int shown = 0;
            foreach (SkinnedMeshRenderer r in player.GetComponentsInChildren<SkinnedMeshRenderer>(false))
            {
                if (!r.enabled) continue;
                if (!shownParts.Contains(r)) return true;
                shown++;
            }
            return shown != shownParts.Count;
        }

        private void HandleSwimming(bool isSwimming) => swimming = isSwimming;

        // Small wrapper so the vehicle check is a field read (no lookup per frame).
        private readonly struct PlayerVehicleInteractionState
        {
            private readonly OpenworldCrime.Player.PlayerVehicleInteraction interaction;
            public PlayerVehicleInteractionState(OpenworldCrime.Player.PlayerVehicleInteraction i) { interaction = i; }
            public bool InVehicle => interaction != null && interaction.State != OpenworldCrime.Player.VehicleInteractionState.OnFoot;
        }

#if UNITY_EDITOR
        public void EditorSetup(WeatherManager manager, ParticleSystem dripSystem)
        {
            weather = manager;
            drips = dripSystem;
        }
#endif
    }
}
