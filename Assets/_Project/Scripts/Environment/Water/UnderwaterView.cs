using System;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace OpenworldCrime.Environment
{
    /// <summary>
    /// What the camera sees (and hears) under the water: the full-screen pass "OpenworldCrime/Underwater View" on the URP
    /// renderers (water fog, tint, the surface seen from below, a gentle wobble), a few rising bubbles around the camera and a
    /// muffled sound (a low-pass filter on the camera's AudioListener).
    /// The pass decides per pixel which part of the screen is under the water (a camera half in the water shows a waterline,
    /// not a hard switch), so this script only switches it on while the camera's near plane reaches the water, and feeds it the
    /// surface height (<see cref="WaterManager"/>) and a water colour lit like the scene (day / night / weather keep owning
    /// fog, sky and post: nothing of theirs is overridden, so there is nothing to restore).
    /// Below the water line on dry ground (the sunken underpass roads) nothing is shown (one ray, a few times a second, only
    /// while the camera is under the water line).
    /// Lives under ///Manager/// next to <see cref="WaterManager"/> (not a Singleton).
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(2000)] // after the cameras (Invector, RCC) and the swim camera clamp (1001)
    public class UnderwaterView : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] private WaterManager water;
        [Tooltip("The underwater pass on each URP renderer (filled by the setup; off while the camera is above the water).")]
        [SerializeField] private ScriptableRendererFeature[] features = new ScriptableRendererFeature[0];
        [Tooltip("Bubbles around the camera (world space, emitted from here; no emission of its own).")]
        [SerializeField] private ParticleSystem bubbles;

        [Header("Water Look")]
        [SerializeField] private Color shallowColour = new Color(0.09f, 0.42f, 0.45f, 1f);
        [SerializeField] private Color deepColour = new Color(0.015f, 0.10f, 0.15f, 1f);
        [Tooltip("Depth (m) at which the water colour is fully the deep colour.")]
        [SerializeField, Min(1f)] private float deepAt = 20f;
        [Tooltip("Roughly how far (m) one sees under the water.")]
        [SerializeField, Min(2f)] private float visibility = 30f;
        [Tooltip("The surface seen from below (rgb); alpha = how much of the world above shows through it straight up.")]
        [SerializeField] private Color surfaceColour = new Color(0.62f, 0.9f, 0.88f, 0.55f);
        [SerializeField, Range(0f, 2f)] private float surfaceShimmer = 0.8f;
        [SerializeField, Range(0f, 0.01f)] private float wobble = 0.003f;
        [SerializeField, Range(0f, 1f)] private float vignette = 0.45f;
        [Tooltip("Height (m) of the small waves on the waterline when the camera is half in the water.")]
        [SerializeField, Range(0f, 0.3f)] private float waveHeight = 0.05f;

        [Header("Scene Light")]
        [Tooltip("Ambient brightness (straight up, from the scene's ambient probe) that counts as full daylight.")]
        [SerializeField, Min(0.01f)] private float daylightAmbient = 1f;
        [Tooltip("Water brightness never goes below this share at night.")]
        [SerializeField, Range(0f, 1f)] private float minBrightness = 0.2f;
        [SerializeField, Range(0.5f, 2f)] private float maxBrightness = 1.2f;

        [Header("Bubbles")]
        [SerializeField, Min(0f)] private float bubblesPerSecond = 14f;
        [SerializeField] private Vector2 bubbleSize = new Vector2(0.03f, 0.1f);
        [SerializeField] private Vector2 bubbleRiseSpeed = new Vector2(0.5f, 1.3f);

        [Header("Sound")]
        [Tooltip("Low-pass cutoff (Hz) of everything heard while the camera is under the water.")]
        [SerializeField, Range(200f, 5000f)] private float muffledCutoff = 900f;

        [Header("Dry Ground")]
        [Tooltip("Physics layers searched under the camera for dry ground below the water line (the underpass roads).")]
        [SerializeField] private LayerMask groundLayers = ~0;
        [SerializeField, Min(0.05f)] private float dryCheckInterval = 0.25f;

        /// <summary>True when the camera's view point (its centre) is under the water. Raised on change.</summary>
        public static event Action<bool> OnCameraUnderwaterChanged;

        /// <summary>The camera's view point is under the water right now.</summary>
        public bool IsCameraUnderwater { get; private set; }

        private static readonly int ParamsId = Shader.PropertyToID("_UnderwaterParams");
        private static readonly int Params2Id = Shader.PropertyToID("_UnderwaterParams2");
        private static readonly int FogColourId = Shader.PropertyToID("_UnderwaterFogColor");
        private static readonly int SurfaceColourId = Shader.PropertyToID("_UnderwaterSurfaceColor");
        private static readonly RaycastHit[] Hits = new RaycastHit[16];
        private static readonly Vector3[] Up = { Vector3.up };

        private readonly Color[] ambient = new Color[1];
        private Camera cam;
        private AudioLowPassFilter lowPass;
        private float nextDryCheck, pulse, bubbleDebt;
        private bool dry, passOn;

        private void Awake()
        {
            if (water == null) Debug.LogWarning($"[{nameof(UnderwaterView)}] No WaterManager on '{name}': the underwater view is off.", this);
            if (features.Length == 0) Debug.LogWarning($"[{nameof(UnderwaterView)}] No underwater pass assigned on '{name}' (run Tools > OpenworldCrime > Environment > Set Up Underwater View).", this);
        }

        private void OnEnable() => Switch(false);

        private void OnDisable()
        {
            Switch(false);
            SetUnderwater(false);
        }

        private void LateUpdate()
        {
            Camera current = ViewCamera();
            if (water == null || current == null || !water.TryGetSurface(current.transform.position, out float surface))
            {
                Switch(false);
                SetUnderwater(false);
                return;
            }

            Transform ct = current.transform;
            Vector3 camPos = ct.position;
            float lowest = LowestNearPlaneY(current);
            // Hysteresis: a swimmer's camera hovering just over the surface does not flip the pass on and off.
            bool reachesWater = lowest < surface + waveHeight + (passOn ? 0.08f : 0.03f);
            if (reachesWater && Time.unscaledTime >= nextDryCheck)
            {
                nextDryCheck = Time.unscaledTime + dryCheckInterval;
                dry = OverDryGround(camPos, surface);
            }
            if (!reachesWater)
            {
                dry = false;
                nextDryCheck = 0f; // checked at once the next time the camera reaches the water
            }
            bool on = reachesWater && !dry;
            Switch(on);
            SetUnderwater(on && camPos.y < surface);
            if (!on) return;

            pulse = Mathf.MoveTowards(pulse, 0f, Time.deltaTime * 1.5f);
            float depth = Mathf.Max(0f, surface - camPos.y);
            float light = SceneBrightness();
            Color fog = Color.Lerp(shallowColour, deepColour, depth / deepAt) * light;
            Shader.SetGlobalVector(ParamsId, new Vector4(surface, 3f / visibility, wobble, pulse));
            Shader.SetGlobalVector(Params2Id, new Vector4(waveHeight, vignette, 0.66f, surfaceShimmer));
            Shader.SetGlobalColor(FogColourId, fog);
            Shader.SetGlobalColor(SurfaceColourId, new Color(surfaceColour.r * light, surfaceColour.g * light, surfaceColour.b * light, surfaceColour.a));

            if (IsCameraUnderwater) EmitBubbles(ct, surface);
        }

        // The game camera: Camera.main (cached by Unity), so a switch between the on-foot, car and helicopter cameras is seen at
        // once; the muffle filter moves to the new camera's listener.
        private Camera ViewCamera()
        {
            Camera main = Camera.main;
            if (main == cam) return cam;
            if (lowPass != null) lowPass.enabled = false;
            lowPass = null;
            cam = main;
            if (IsCameraUnderwater) Muffle(true);
            return cam;
        }

        private static float LowestNearPlaneY(Camera c)
        {
            float near = c.nearClipPlane;
            float y = Mathf.Min(c.ViewportToWorldPoint(new Vector3(0f, 0f, near)).y, c.ViewportToWorldPoint(new Vector3(1f, 0f, near)).y);
            y = Mathf.Min(y, c.ViewportToWorldPoint(new Vector3(0f, 1f, near)).y);
            return Mathf.Min(y, c.ViewportToWorldPoint(new Vector3(1f, 1f, near)).y);
        }

        // Dry ground (the underpass roads) under the camera, below the water line.
        private bool OverDryGround(Vector3 position, float surface)
        {
            Vector3 origin = new Vector3(position.x, Mathf.Max(position.y, surface) + 0.5f, position.z);
            int count = Physics.RaycastNonAlloc(origin, Vector3.down, Hits, 80f, groundLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
                if (water.IsDryGround(Hits[i].collider)) return true;
            return false;
        }

        // The water's light follows the scene's ambient light (day / night / storm presets set it).
        private float SceneBrightness()
        {
            RenderSettings.ambientProbe.Evaluate(Up, ambient);
            float lum = ambient[0].r * 0.3f + ambient[0].g * 0.59f + ambient[0].b * 0.11f;
            return Mathf.Clamp(lum / daylightAmbient, minBrightness, maxBrightness);
        }

        private void EmitBubbles(Transform ct, float surface)
        {
            if (bubbles == null || bubblesPerSecond <= 0f) return;
            bubbleDebt += bubblesPerSecond * Time.deltaTime;
            var emit = new ParticleSystem.EmitParams();
            while (bubbleDebt >= 1f)
            {
                bubbleDebt -= 1f;
                Vector3 p = ct.position + ct.forward * UnityEngine.Random.Range(0.8f, 4f) + UnityEngine.Random.insideUnitSphere * 1.6f;
                if (p.y > surface - 0.15f) continue;
                float rise = UnityEngine.Random.Range(bubbleRiseSpeed.x, bubbleRiseSpeed.y);
                emit.position = p;
                emit.velocity = new Vector3(UnityEngine.Random.Range(-0.08f, 0.08f), rise, UnityEngine.Random.Range(-0.08f, 0.08f));
                emit.startSize = UnityEngine.Random.Range(bubbleSize.x, bubbleSize.y);
                emit.startLifetime = Mathf.Min(UnityEngine.Random.Range(1.5f, 3f), (surface - 0.05f - p.y) / rise);
                bubbles.Emit(emit, 1);
            }
        }

        private void SetUnderwater(bool value)
        {
            if (IsCameraUnderwater == value) return;
            IsCameraUnderwater = value;
            pulse = 1f;
            bubbleDebt = value ? 3f : 0f;
            if (!value && bubbles != null) bubbles.Clear();
            Muffle(value);
            OnCameraUnderwaterChanged?.Invoke(value);
        }

        private void Muffle(bool value)
        {
            if (value && lowPass == null && cam != null)
            {
                AudioListener listener = cam.GetComponent<AudioListener>();
                if (listener != null)
                {
                    lowPass = listener.GetComponent<AudioLowPassFilter>();
                    if (lowPass == null) lowPass = listener.gameObject.AddComponent<AudioLowPassFilter>();
                }
            }
            if (lowPass == null) return;
            lowPass.cutoffFrequency = muffledCutoff;
            lowPass.lowpassResonanceQ = 1f;
            lowPass.enabled = value;
        }

        private void Switch(bool value)
        {
            passOn = value;
            for (int i = 0; i < features.Length; i++)
                if (features[i] != null && features[i].isActive != value) features[i].SetActive(value);
        }

#if UNITY_EDITOR
        public void EditorSetup(WaterManager waterManager, ScriptableRendererFeature[] passes, ParticleSystem bubbleSystem, float daylight)
        {
            water = waterManager;
            features = passes;
            bubbles = bubbleSystem;
            daylightAmbient = daylight;
        }
#endif
    }
}
