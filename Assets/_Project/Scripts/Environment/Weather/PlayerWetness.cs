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
        [SerializeField, Range(0.005f, 0.1f)] private float applyStep = 0.02f;

        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int SmoothnessId = Shader.PropertyToID("_Smoothness");

        private struct Slot { public Renderer renderer; public int index; public Material original; public Material wet; public Color baseColor; public float smoothness; }

        private readonly List<Slot> slots = new List<Slot>();
        private readonly List<Material> buffer = new List<Material>(8);
        // Source material -> its wet copy. Kept for the component's lifetime (both characters, character switches).
        private readonly Dictionary<Material, Material> wetCopies = new Dictionary<Material, Material>();
        private bool wetShown;
        private PlayableCharacter player;
        private PlayerVehicleInteractionState vehicleState;
        private float wetness, applied = -1f;
        private float nextLookup;
        private bool swimming;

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

        private void OnEnable() => OpenworldCrime.Player.PlayerSwimController.OnPlayerSwimmingChanged += HandleSwimming;

        private void OnDisable()
        {
            OpenworldCrime.Player.PlayerSwimController.OnPlayerSwimmingChanged -= HandleSwimming;
            swimming = false;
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

            bool sheltered = vehicleState.InVehicle;
            float rain = sheltered ? 0f : weather.Intensity;
            wetness = rain > wetness
                ? Mathf.MoveTowards(wetness, rain, Time.deltaTime / wetSeconds)
                : Mathf.MoveTowards(wetness, rain, Time.deltaTime / drySeconds);
            if (swimming) wetness = 1f;

            if (drips != null)
            {
                var em = drips.emission;
                float rate = sheltered || swimming ? 0f : wetness * maxDripRate;
                em.rateOverTime = rate;
                if (rate > 0.01f && !drips.isPlaying) drips.Play();
                else if (rate <= 0.01f && drips.isPlaying) drips.Stop();
            }

            if (Mathf.Abs(wetness - applied) < applyStep && !(wetness == 0f && applied > 0f)) return;
            applied = wetness;
            Apply(wetness);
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
            player = null;
            foreach (PlayableCharacter c in PlayableCharacter.All)
                if (c != null && c.gameObject.activeInHierarchy) { player = c; break; }
            if (player == null) return;
            vehicleState = new PlayerVehicleInteractionState(player.GetComponent<OpenworldCrime.Player.PlayerVehicleInteraction>());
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
            }
            if (drips != null)
            {
                var animator = player.GetComponent<Animator>();
                Transform anchor = animator != null && animator.isHuman ? animator.GetBoneTransform(HumanBodyBones.Chest) : player.transform;
                drips.transform.SetParent(anchor != null ? anchor : player.transform, false);
                drips.transform.localPosition = Vector3.zero;
            }
            applied = -1f;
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
