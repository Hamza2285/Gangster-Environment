using UnityEngine;

namespace OpenworldCrime.Story
{
    /// <summary>
    /// A tired hanging lamp: a slow breathing of its light plus an occasional stutter, its bulb's emission following along,
    /// and an electric buzz (synthesised once at start, so it needs no audio file). Cheap: one light, one material property.
    /// </summary>
    [DisallowMultipleComponent]
    public class FlickeringLamp : MonoBehaviour
    {
        [Header("Light")]
        [SerializeField] private Light lampLight;
        [Tooltip("Optional: the bulb's renderer; its emission follows the light.")]
        [SerializeField] private Renderer bulb;
        [SerializeField] private Color bulbEmission = new Color(1f, 0.78f, 0.5f, 1f);
        [SerializeField, Min(0f)] private float bulbEmissionStrength = 3f;

        [Header("Flicker")]
        [SerializeField, Range(0f, 0.5f)] private float breathing = 0.06f;
        [Tooltip("Average seconds between stutters.")]
        [SerializeField, Min(0.5f)] private float stutterEvery = 5f;
        [SerializeField, Range(0f, 1f)] private float stutterDepth = 0.65f;

        [Header("Buzz")]
        [Tooltip("Optional: loops a generated mains hum.")]
        [SerializeField] private AudioSource buzz;
        [SerializeField, Range(40f, 140f)] private float buzzHz = 100f;
        [SerializeField, Range(0f, 1f)] private float buzzVolume = 0.12f;

        private static readonly int EmissionId = Shader.PropertyToID("_EmissionColor");
        private float baseIntensity;
        private float nextStutter;
        private float stutterEnd;
        private MaterialPropertyBlock block;
        private AudioClip buzzClip;

        private void Awake()
        {
            if (lampLight == null)
            {
                Debug.LogError($"[{nameof(FlickeringLamp)}] No light on '{name}'.", this);
                enabled = false;
                return;
            }
            baseIntensity = lampLight.intensity;
            block = new MaterialPropertyBlock();
            nextStutter = Time.time + Random.Range(1.5f, stutterEvery);
            if (buzz != null) StartBuzz();
        }

        private void Update()
        {
            float now = Time.time;
            float k = 1f + (Mathf.PerlinNoise(now * 1.7f, 0.37f) - 0.5f) * 2f * breathing;
            if (now >= nextStutter)
            {
                stutterEnd = now + Random.Range(0.15f, 0.45f);
                nextStutter = now + Random.Range(stutterEvery * 0.5f, stutterEvery * 1.5f);
            }
            if (now < stutterEnd && Mathf.PerlinNoise(now * 40f, 3.1f) > 0.45f) k *= 1f - stutterDepth;
            lampLight.intensity = baseIntensity * k;
            if (bulb != null)
            {
                bulb.GetPropertyBlock(block);
                block.SetColor(EmissionId, bulbEmission * (bulbEmissionStrength * k));
                bulb.SetPropertyBlock(block);
            }
            if (buzz != null) buzz.volume = buzzVolume * Mathf.Lerp(0.5f, 1f, k);
        }

        private void StartBuzz()
        {
            const int rate = 22050;
            int samples = Mathf.RoundToInt(rate / buzzHz) * Mathf.RoundToInt(buzzHz); // a whole number of cycles: loops cleanly
            var data = new float[samples];
            for (int i = 0; i < samples; i++)
            {
                float phase = 2f * Mathf.PI * buzzHz * i / rate;
                // Mains hum: the fundamental plus a few harsh odd harmonics.
                data[i] = 0.5f * Mathf.Sin(phase) + 0.22f * Mathf.Sin(phase * 3f) + 0.12f * Mathf.Sin(phase * 5f) + 0.06f * Mathf.Sin(phase * 7f);
            }
            buzzClip = AudioClip.Create("Lamp Buzz", samples, 1, rate, false);
            buzzClip.SetData(data, 0);
            buzz.clip = buzzClip;
            buzz.loop = true;
            buzz.volume = buzzVolume;
            buzz.Play();
        }

        private void OnDestroy()
        {
            if (buzzClip != null) Destroy(buzzClip);
        }
    }
}
