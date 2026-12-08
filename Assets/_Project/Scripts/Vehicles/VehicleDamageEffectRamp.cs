using UnityEngine;

namespace OpenworldCrime.Vehicles
{
    /// <summary>
    /// On a pooled car smoke / fire effect (next to <see cref="PooledVehicleEffect"/>): makes it grow as the car it sits on loses
    /// health within the effect's own damage stage (the stage thresholds come from the car's <see cref="VehicleDamageSettings"/>),
    /// and drives the effect's one flickering fire light, which is only on near the camera and dies down when the effect fades out.
    /// Checks the car a few times a second; the light flicker is the only per-frame work, and only while the light is on.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(PooledVehicleEffect))]
    public class VehicleDamageEffectRamp : MonoBehaviour
    {
        public enum DamageRange { LightSmoke, HeavySmoke, Fire }

        [Header("Damage Ramp")]
        [Tooltip("The health window the effect grows over: Light Smoke = Smoke At Health to Heavy Smoke At Health, Heavy Smoke = " +
                 "Heavy Smoke At Health to Fire At Health, Fire = Fire At Health to 0. A wreck counts as full strength.")]
        [SerializeField] private DamageRange range = DamageRange.Fire;
        [Tooltip("Particle systems whose emission rate grows from Start Emission Share (start of the window) to their authored rate (end).")]
        [SerializeField] private ParticleSystem[] rampedSystems = new ParticleSystem[0];
        [SerializeField, Range(0f, 1f)] private float startEmissionShare = 0.45f;
        [Tooltip("Particle systems whose start size grows from Start Size Share to their authored size over the window.")]
        [SerializeField] private ParticleSystem[] sizeRampedSystems = new ParticleSystem[0];
        [SerializeField, Range(0.1f, 1f)] private float startSizeShare = 0.7f;
        [Tooltip("Seconds between two looks at the car's health.")]
        [SerializeField, Min(0.05f)] private float refreshInterval = 0.25f;

        [Header("Fire Light (optional)")]
        [Tooltip("One point light for the whole effect (no shadows). Empty = no light.")]
        [SerializeField] private Light fireLight;
        [SerializeField, Min(0f)] private float lightIntensity = 3.5f;
        [Tooltip("Share of the intensity the flicker takes away at most.")]
        [SerializeField, Range(0f, 1f)] private float flickerAmount = 0.4f;
        [SerializeField, Min(0.1f)] private float flickerSpeed = 9f;
        [Tooltip("The light is switched off when the camera is farther than this (m).")]
        [SerializeField, Min(1f)] private float lightCullDistance = 45f;
        [Tooltip("Seconds the light takes to die down once the effect stops burning (fades out).")]
        [SerializeField, Min(0.05f)] private float lightFadeSeconds = 1.2f;

        private PooledVehicleEffect effect;
        private float[] baseRates = new float[0];
        private float[] baseSizes = new float[0];
        private Transform healthAnchor;
        private VehicleHealth health;
        private float strength;
        private float lightShare;
        private float refreshTimer;
        private bool lightInRange;
        private float noiseSeed;

        private void Awake()
        {
            effect = GetComponent<PooledVehicleEffect>();
            baseRates = new float[rampedSystems.Length];
            for (int i = 0; i < rampedSystems.Length; i++)
                if (rampedSystems[i] != null) baseRates[i] = rampedSystems[i].emission.rateOverTimeMultiplier;
            baseSizes = new float[sizeRampedSystems.Length];
            for (int i = 0; i < sizeRampedSystems.Length; i++)
                if (sizeRampedSystems[i] != null) baseSizes[i] = sizeRampedSystems[i].main.startSizeMultiplier;
            if (fireLight != null)
            {
                fireLight.shadows = LightShadows.None;
                fireLight.enabled = false;
            }
        }

        // Spawned from the pool (moved under the active holder): starts small, light at full once it is near the camera.
        private void OnEnable()
        {
            healthAnchor = null;
            health = null;
            strength = 0f;
            lightShare = 1f;
            refreshTimer = 0f;
            lightInRange = false;
            noiseSeed = Random.value * 100f;
            Apply();
        }

        // Back in the pool: the light goes out and the authored rates come back for the next use.
        private void OnDisable()
        {
            if (fireLight != null) fireLight.enabled = false;
            strength = 1f;
            Apply();
        }

        private void Update()
        {
            Transform anchor = effect.FollowTarget;
            bool burning = effect.InUse && anchor != null;

            refreshTimer -= Time.deltaTime;
            if (refreshTimer <= 0f)
            {
                refreshTimer = refreshInterval;
                if (burning) RefreshStrength(anchor);
                Camera view = Camera.main;
                lightInRange = fireLight != null && view != null
                               && (view.transform.position - transform.position).sqrMagnitude <= lightCullDistance * lightCullDistance;
            }

            if (fireLight == null) return;
            // Fading out where it is (or released): the light dies down with the flames.
            if (!burning) lightShare = Mathf.MoveTowards(lightShare, 0f, Time.deltaTime / lightFadeSeconds);
            bool on = lightInRange && lightShare > 0.01f;
            if (fireLight.enabled != on) fireLight.enabled = on;
            if (!on) return;
            float t = Time.time * flickerSpeed;
            float flicker = Mathf.PerlinNoise(noiseSeed, t) * 0.7f + Mathf.PerlinNoise(noiseSeed + 17f, t * 2.3f) * 0.3f;
            fireLight.intensity = lightIntensity * lightShare * Mathf.Lerp(0.6f, 1f, strength) * (1f - flickerAmount * flicker);
        }

        private void RefreshStrength(Transform anchor)
        {
            if (anchor != healthAnchor)
            {
                healthAnchor = anchor;
                health = anchor.GetComponentInParent<VehicleHealth>();
            }
            float target = 1f;
            if (health != null && health.Settings != null && !health.IsDestroyed)
            {
                VehicleDamageSettings s = health.Settings;
                float share = health.CurrentHealth / Mathf.Max(1f, health.MaxHealth);
                float from = range == DamageRange.LightSmoke ? s.smokeAtHealth : range == DamageRange.HeavySmoke ? s.heavySmokeAtHealth : s.fireAtHealth;
                float to = range == DamageRange.LightSmoke ? s.heavySmokeAtHealth : range == DamageRange.HeavySmoke ? s.fireAtHealth : 0f;
                target = from - to > 0.0001f ? Mathf.Clamp01((from - share) / (from - to)) : 1f;
            }
            if (Mathf.Abs(target - strength) < 0.02f) return;
            strength = target;
            Apply();
        }

        private void Apply()
        {
            float rate = Mathf.Lerp(startEmissionShare, 1f, strength);
            for (int i = 0; i < rampedSystems.Length; i++)
            {
                if (rampedSystems[i] == null) continue;
                ParticleSystem.EmissionModule emission = rampedSystems[i].emission;
                emission.rateOverTimeMultiplier = baseRates[i] * rate;
            }
            float size = Mathf.Lerp(startSizeShare, 1f, strength);
            for (int i = 0; i < sizeRampedSystems.Length; i++)
            {
                if (sizeRampedSystems[i] == null) continue;
                ParticleSystem.MainModule main = sizeRampedSystems[i].main;
                main.startSizeMultiplier = baseSizes[i] * size;
            }
        }
    }
}
