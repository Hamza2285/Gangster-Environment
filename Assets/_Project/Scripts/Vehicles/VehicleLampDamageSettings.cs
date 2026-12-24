using System;
using UnityEngine;

namespace OpenworldCrime.Vehicles
{
    /// <summary>
    /// Tuning of breaking car lamps (<see cref="VehicleLampDamage"/> decides, <see cref="VehicleLights"/> shows it): which hits
    /// count, how likely a lamp near the hit breaks, how a broken lamp looks, and the glass burst. Configuration only, never
    /// changed at runtime. Cars without their own reference use the copy in Resources (<see cref="ResourceName"/>), so no car
    /// prefab needs an edit. Built / refreshed by Tools > OpenworldCrime > Vehicles > Lamp Damage > Build.
    /// </summary>
    [CreateAssetMenu(menuName = "OpenworldCrime/Vehicles/Vehicle Lamp Damage Settings", fileName = "VehicleLampDamageSettings")]
    public class VehicleLampDamageSettings : ScriptableObject
    {
        /// <summary>Resources path of the shared settings.</summary>
        public const string ResourceName = "VehicleLampDamageSettings";

        [Serializable]
        public struct BrokenShader
        {
            [Tooltip("Shader of the lamp material (URP Lit, a mobile car atlas...).")]
            public Shader source;
            [Tooltip("Its broken-lamp copy (OpenworldCrime/Vehicles/Broken Lamp ...).")]
            public Shader broken;
        }

        [Header("Hits That Count")]
        [Tooltip("Layers whose colliders break lamps (world, traffic, RCC cars, vehicles, vehicle parts). Characters never do.")]
        [SerializeField] private LayerMask impactLayers = (1 << 0) | (1 << 8) | (1 << 13) | (1 << 19) | (1 << 20);
        [Tooltip("Impacts slower than this (m/s, along the contact normal) break nothing. 5 m/s = 18 km/h, RCC's crash threshold.")]
        [SerializeField, Min(0f)] private float minImpactSpeed = 5f;
        [Tooltip("Impact speed (m/s) of a hard hit: from here a lamp near the hit breaks at Hard Hit Chance.")]
        [SerializeField, Min(0.1f)] private float hardImpactSpeed = 14f;
        [Tooltip("Share of the impact speed that counts for contacts along the car's up axis (landings, kerbs).")]
        [SerializeField, Range(0f, 1f)] private float verticalContactScale = 0.3f;
        [Tooltip("Seconds after a hit during which further contacts are ignored, unless clearly harder (one crash, one roll).")]
        [SerializeField, Min(0f)] private float hitCooldown = 0.3f;

        [Header("Which Lamps Break")]
        [Tooltip("Chance that a lamp right at the hit breaks in a light hit (Min Impact Speed).")]
        [SerializeField, Range(0f, 1f)] private float lightHitChance = 0.3f;
        [Tooltip("Chance that a lamp right at the hit breaks in a hard hit (Hard Impact Speed and over).")]
        [SerializeField, Range(0f, 1f)] private float hardHitChance = 1f;
        [Tooltip("Lamps within this distance (m) of the hit count as right at it.")]
        [SerializeField, Min(0f)] private float lampInnerRadius = 0.6f;
        [Tooltip("Beyond the inner radius the chance falls to 0 over this distance (m).")]
        [SerializeField, Min(0.05f)] private float lampReach = 1f;
        [Tooltip("Auto lamp corners: share of the lamp geometry's half width.")]
        [SerializeField, Range(0.3f, 1f)] private float lampSpread = 0.75f;

        [Header("Broken Look")]
        [Tooltip("Broken-lamp copy of each lamp shader. A lamp material with another shader simply goes dark when all its lamps are broken.")]
        [SerializeField] private BrokenShader[] brokenShaders = new BrokenShader[0];
        [Tooltip("Albedo multiplier of a broken lens (lower = darker).")]
        [SerializeField, Range(0f, 1f)] private float lensDarkness = 0.28f;
        [Tooltip("Brightness of the crack lines on a broken lens.")]
        [SerializeField, Range(0f, 1f)] private float crackBrightness = 0.55f;
        [Tooltip("Intensity share of the player car's real-time headlight spot with one headlight left.")]
        [SerializeField, Range(0f, 1f)] private float oneHeadlightSpotShare = 0.55f;

        [Header("Glass Burst (pooled, see VehicleEffectPool)")]
        [Tooltip("Small glass shards and glints (VehicleHitDebrisBurst + PooledVehicleEffect with a one-shot AudioSource).")]
        [SerializeField] private GameObject shardEffect;
        [Tooltip("Sound of a lamp breaking, one picked per hit. The project uses RCC's crash clips, not a glass shatter.")]
        [SerializeField] private AudioClip[] glassClips = new AudioClip[0];
        [Tooltip("Seconds a burst stays out before it goes back to the pool (longest particle life).")]
        [SerializeField, Min(0.2f)] private float shardLifetime = 1.4f;
        [Tooltip("Glass bursts at once in the whole scene. Over this a lamp breaks without one.")]
        [SerializeField, Min(1)] private int maxShardEffects = 6;
        [Tooltip("Instances created while the scene loads, so the first break does not hitch.")]
        [SerializeField, Min(0)] private int prewarmCount = 2;

        public LayerMask ImpactLayers => impactLayers;
        public float MinImpactSpeed => minImpactSpeed;
        public float HardImpactSpeed => Mathf.Max(hardImpactSpeed, minImpactSpeed + 0.1f);
        public float VerticalContactScale => verticalContactScale;
        public float HitCooldown => hitCooldown;
        public float LightHitChance => lightHitChance;
        public float HardHitChance => hardHitChance;
        public float LampInnerRadius => lampInnerRadius;
        public float LampReach => lampReach;
        public float LampSpread => lampSpread;
        public float LensDarkness => lensDarkness;
        public float CrackBrightness => crackBrightness;
        public float OneHeadlightSpotShare => oneHeadlightSpotShare;
        public GameObject ShardEffect => shardEffect;
        public float ShardLifetime => shardLifetime;
        public int MaxShardEffects => maxShardEffects;
        public int PrewarmCount => prewarmCount;

        /// <summary>A random glass clip, or null without any.</summary>
        public AudioClip PickGlassClip() => glassClips != null && glassClips.Length > 0 ? glassClips[UnityEngine.Random.Range(0, glassClips.Length)] : null;

        /// <summary>The broken-lamp copy of a lamp shader, or null when there is none.</summary>
        public Shader GetBrokenShader(Shader source)
        {
            if (source == null || brokenShaders == null) return null;
            for (int i = 0; i < brokenShaders.Length; i++)
            {
                if (brokenShaders[i].source == source) return brokenShaders[i].broken;
            }
            return null;
        }

        /// <summary>Loads the shared copy (Resources). Null when it is missing.</summary>
        public static VehicleLampDamageSettings LoadShared() => Resources.Load<VehicleLampDamageSettings>(ResourceName);

#if UNITY_EDITOR
        public void EditorSetup(BrokenShader[] shaders, GameObject effect, AudioClip[] clips)
        {
            brokenShaders = shaders;
            if (effect != null) shardEffect = effect;
            if (clips != null && clips.Length > 0) glassClips = clips;
        }
#endif
    }
}
