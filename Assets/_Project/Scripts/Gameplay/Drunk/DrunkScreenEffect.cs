using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace OpenworldCrime.Gameplay
{
    /// <summary>
    /// The look of being drunk, driven by <see cref="DrunkManager.Intensity"/>:
    /// - a global URP volume (weight = intensity) with a breathing lens distortion, chromatic aberration, a slow hue drift, a
    ///   warm tint and a vignette. All of these run in URP's single uber post pass, so the cost on mobile is the same as the
    ///   grading already in use;
    /// - a slow rolling camera sway (roll / pitch / yaw wobble plus a small positional drift and a FOV pulse) applied to
    ///   whichever MainCamera renders (on-foot, car, boat, aircraft), just for its render: the transform is put back right
    ///   after, so the camera rigs and aiming never see the offset.
    /// Sits on the DrunkSystem prefab next to the <see cref="DrunkManager"/>.
    /// </summary>
    [DisallowMultipleComponent]
    public class DrunkScreenEffect : MonoBehaviour
    {
        [Header("Volume")]
        [Tooltip("Global volume with the drunk profile (Lens Distortion, Chromatic Aberration, Color Adjustments, Vignette). Its weight follows the intensity.")]
        [SerializeField] private Volume volume;
        [SerializeField, Range(0f, 1f)] private float lensDistortion = 0.32f;
        [SerializeField, Range(0f, 1f)] private float chromaticAberration = 0.7f;
        [SerializeField, Range(0f, 90f)] private float hueDriftDegrees = 10f;

        [Header("Camera sway (at full intensity)")]
        [SerializeField, Range(0f, 15f)] private float rollDegrees = 5f;
        [SerializeField, Range(0f, 10f)] private float pitchDegrees = 1.8f;
        [SerializeField, Range(0f, 10f)] private float yawDegrees = 2.6f;
        [Tooltip("Positional drift in metres (camera space).")]
        [SerializeField, Range(0f, 0.5f)] private float positionDrift = 0.12f;
        [SerializeField, Range(0f, 10f)] private float fovPulseDegrees = 2.5f;
        [Tooltip("Overall wobble speed; around 1 gives the slow, rolling sway of a drunk walk.")]
        [SerializeField, Range(0.1f, 3f)] private float swaySpeed = 1f;

        private LensDistortion lens;
        private ChromaticAberration chromatic;
        private ColorAdjustments colorAdjustments;
        private float baseHue;
        private float time;
        private float intensity;
        private Quaternion swayRotation = Quaternion.identity;
        private Vector3 swayOffset;
        private float fovOffset;

        private Camera swayedCamera;
        private Vector3 savedPosition;
        private Quaternion savedRotation;
        private float savedFov;

        private void Awake()
        {
            if (volume == null)
            {
                Debug.LogError($"[{nameof(DrunkScreenEffect)}] No volume assigned on '{name}'; the drunk screen effect is off.", this);
                enabled = false;
                return;
            }
            // Runtime copy of the profile: animating it never touches the asset.
            VolumeProfile profile = volume.profile;
            profile.TryGet(out lens);
            profile.TryGet(out chromatic);
            profile.TryGet(out colorAdjustments);
            if (colorAdjustments != null) baseHue = colorAdjustments.hueShift.value;
            volume.weight = 0f;
            volume.enabled = false;
        }

        private void OnEnable()
        {
            RenderPipelineManager.beginCameraRendering += HandleBeginCamera;
            RenderPipelineManager.endCameraRendering += HandleEndCamera;
        }

        private void OnDisable()
        {
            RenderPipelineManager.beginCameraRendering -= HandleBeginCamera;
            RenderPipelineManager.endCameraRendering -= HandleEndCamera;
            RestoreCamera();
            intensity = 0f;
            if (volume != null)
            {
                volume.weight = 0f;
                volume.enabled = false;
            }
        }

        // Per frame: the effect animates continuously while the player is drunk (returns at once while sober).
        private void Update()
        {
            DrunkManager manager = DrunkManager.Instance;
            intensity = manager != null ? manager.Intensity : 0f;
            bool on = intensity > 0.001f;
            if (volume.enabled != on) volume.enabled = on;
            if (!on)
            {
                time = 0f;
                return;
            }

            time += Time.deltaTime * swaySpeed;
            float t = time;
            volume.weight = intensity;
            if (lens != null)
            {
                // Breathing barrel distortion whose axes drift apart: the wavy, swimming look.
                lens.intensity.value = -lensDistortion * (0.55f + 0.45f * Mathf.Sin(t * 0.83f));
                lens.xMultiplier.value = 0.65f + 0.35f * Mathf.Sin(t * 1.27f);
                lens.yMultiplier.value = 0.65f + 0.35f * Mathf.Cos(t * 1.05f);
                lens.center.value = new Vector2(0.5f + 0.04f * Mathf.Sin(t * 0.61f), 0.5f + 0.03f * Mathf.Cos(t * 0.47f));
            }
            if (chromatic != null) chromatic.intensity.value = chromaticAberration * (0.6f + 0.4f * Mathf.Sin(t * 1.7f));
            if (colorAdjustments != null) colorAdjustments.hueShift.value = baseHue + hueDriftDegrees * Mathf.Sin(t * 0.37f);

            // Layered slow sines: a rolling wobble, never a jitter.
            float roll = rollDegrees * (Mathf.Sin(t * 0.71f) * 0.75f + Mathf.Sin(t * 1.63f) * 0.25f);
            float pitch = pitchDegrees * (Mathf.Sin(t * 0.53f + 1.3f) * 0.8f + Mathf.Sin(t * 1.21f) * 0.2f);
            float yaw = yawDegrees * Mathf.Sin(t * 0.43f + 0.7f);
            swayRotation = Quaternion.Euler(pitch * intensity, yaw * intensity, roll * intensity);
            swayOffset = new Vector3(Mathf.Sin(t * 0.59f), Mathf.Sin(t * 0.83f + 2f) * 0.6f, 0f) * (positionDrift * intensity);
            fovOffset = fovPulseDegrees * intensity * Mathf.Sin(t * 0.9f);
        }

        private void HandleBeginCamera(ScriptableRenderContext context, Camera camera)
        {
            if (intensity <= 0.001f || swayedCamera != null || camera.cameraType != CameraType.Game
                || camera.targetTexture != null || !camera.CompareTag("MainCamera")) return;
            Transform t = camera.transform;
            swayedCamera = camera;
            savedPosition = t.position;
            savedRotation = t.rotation;
            savedFov = camera.fieldOfView;
            t.SetPositionAndRotation(savedPosition + savedRotation * swayOffset, savedRotation * swayRotation);
            if (!camera.orthographic) camera.fieldOfView = savedFov + fovOffset;
        }

        private void HandleEndCamera(ScriptableRenderContext context, Camera camera)
        {
            if (camera == swayedCamera) RestoreCamera();
        }

        private void RestoreCamera()
        {
            if (swayedCamera == null) return;
            swayedCamera.transform.SetPositionAndRotation(savedPosition, savedRotation);
            if (!swayedCamera.orthographic) swayedCamera.fieldOfView = savedFov;
            swayedCamera = null;
        }
    }
}
