using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace OpenworldCrime.Settings
{
    /// <summary>
    /// Phones only (added by <see cref="GraphicsSettingsManager"/>): watches the real frame rate during play and, when the phone
    /// cannot hold its target (60, or 40 on 4 GB phones: PhoneTier), lowers the load one step at a time: picture resolution, shadow distance, traffic, people
    /// and prop distances. The step is remembered per game version, so the next start is light from the beginning.
    /// </summary>
    [DisallowMultipleComponent]
    public class PhoneFrameRateGuard : MonoBehaviour
    {
        private struct Step
        {
            public float Resolution, Shadows, Traffic, People, Props;
            public Step(float resolution, float shadows, float traffic, float people, float props)
            { Resolution = resolution; Shadows = shadows; Traffic = traffic; People = people; Props = props; }
        }

        private static readonly Step[] Steps =
        {
            new Step(1f, 1f, 1f, 1f, 1f),
            new Step(0.88f, 0.7f, 0.8f, 0.75f, 0.9f),
            new Step(0.76f, 0.5f, 0.6f, 0.55f, 0.8f),
            new Step(0.66f, 0.35f, 0.45f, 0.4f, 0.7f),
        };

        private const float SettleSeconds = 6f;      // after a start or a step: loading and pools
        private const float WindowSeconds = 4f;
        private const float GoodShare = 0.85f;       // of the target rate
        private const int SlowWindows = 2;           // in a row, so one busy moment changes nothing
        private const float LongestFrame = 0.5f;     // a loading hitch, not the frame rate

        private GraphicsSettingsManager manager;
        private UniversalRenderPipelineAsset pipeline;
        private float baseScale, baseShadows;
        private float settle, windowTime;
        private int windowFrames, slowWindows;

        /// <summary>0 = the profile as it is, 3 = the lightest.</summary>
        public int CurrentStep { get; private set; }

        private static string StepKey => "Settings.PhoneStep." + Application.version;

        private void Start()
        {
            manager = GetComponent<GraphicsSettingsManager>();
            if (manager == null || manager.CurrentProfile == null) { enabled = false; return; }
            // A copy: the project's own pipeline asset is never changed.
            var source = QualitySettings.renderPipeline as UniversalRenderPipelineAsset;
            if (source != null)
            {
                pipeline = Instantiate(source);
                baseScale = pipeline.renderScale;
                baseShadows = pipeline.shadowDistance;
                // Always one shadow cascade on a phone: Android builds leave the two-cascade shaders out (AndroidShaderStripper),
                // so a pipeline asset set to two cascades would draw broken shadows.
                pipeline.shadowCascadeCount = 1;
                QualitySettings.renderPipeline = pipeline;
            }
            SetStep(Mathf.Clamp(PlayerPrefs.GetInt(StepKey, 0), 0, Steps.Length - 1));
        }

        private void Update()
        {
            float dt = Time.unscaledDeltaTime;
            if (settle > 0f) { settle -= dt; return; }
            if (Time.timeScale < 0.99f || dt > LongestFrame) return;   // menus, slow motion, loading
            windowTime += dt;
            windowFrames++;
            if (windowTime < WindowSeconds) return;
            float rate = windowFrames / windowTime;
            windowTime = 0f;
            windowFrames = 0;
            slowWindows = rate < manager.CurrentProfile.TargetFrameRate * GoodShare ? slowWindows + 1 : 0;
            if (slowWindows < SlowWindows) return;
            if (CurrentStep >= Steps.Length - 1) { enabled = false; return; }
            SetStep(CurrentStep + 1);
            PlayerPrefs.SetInt(StepKey, CurrentStep);
            Debug.Log($"[{nameof(PhoneFrameRateGuard)}] {rate:F0} fps: step {CurrentStep}.", this);
        }

        private void SetStep(int step)
        {
            CurrentStep = step;
            Step s = Steps[step];
            if (pipeline != null)
            {
                pipeline.renderScale = baseScale * s.Resolution;
                pipeline.shadowDistance = baseShadows * s.Shadows;
            }
            if (step > 0) manager.ScaleLoad(s.Traffic, s.People, s.Props);
            settle = SettleSeconds;
            slowWindows = 0;
        }

        private void OnDestroy()
        {
            if (pipeline != null) Destroy(pipeline);
        }
    }
}
