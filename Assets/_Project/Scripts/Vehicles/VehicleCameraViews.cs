using UnityEngine;

namespace OpenworldCrime.Vehicles
{
    /// <summary>
    /// The two views while driving: the normal chase view and a wider one from behind (further back, a little higher, wider lens).
    /// V or the camera button on the touch controls switches between them; the choice is remembered. RCC's other views (bonnet,
    /// wheel, fixed, cinematic, top) are left out of its own switching, so its camera key and button never leave the chase view.
    /// The wide view is added to where RCC put its camera this frame, so its reverse view, bike distance and focus keep
    /// working, and <see cref="VehicleCameraOcclusion"/> (which runs after this) still keeps the camera out of walls.
    /// Starts by itself once per session; RCC's code is not changed.
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(20)] // LateUpdate after RCC_Camera's (0), before VehicleCameraOcclusion's.
    public class VehicleCameraViews : MonoBehaviour
    {
        private const string PrefKey = "Driving.WideCamera";
        private const KeyCode SwitchKey = KeyCode.V;
        // The wide view: this many times further from the car, raised this much (m), and this much more field of view (degrees).
        private const float DistanceScale = 1.35f;
        private const float ExtraHeight = 0.35f;
        private const float ExtraFieldOfView = 7f;
        private const float BlendSeconds = 0.35f;
        private const float FocusHeight = 0.8f;
        private const float CameraScanSeconds = 1f;

        private static VehicleCameraViews instance;

        private RCC_Camera chaseCamera;
        private float nextScan;
        private float minimumFov, maximumFov;
        private bool wide;
        private float blend;

        /// <summary>The wider of the two views is chosen.</summary>
        public static bool IsWide => instance != null && instance.wide;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Bootstrap()
        {
            if (instance != null) return;
            var host = new GameObject("Vehicle Camera Views");
            DontDestroyOnLoad(host);
            instance = host.AddComponent<VehicleCameraViews>();
        }

        private void Awake()
        {
            wide = PlayerPrefs.GetInt(PrefKey, 0) == 1;
            blend = wide ? 1f : 0f;
        }

        /// <summary>Changes to the other view (camera button).</summary>
        public static void Switch()
        {
            if (instance == null || !instance.Driving) return;
            instance.wide = !instance.wide;
            PlayerPrefs.SetInt(PrefKey, instance.wide ? 1 : 0);
        }

        private bool Driving => chaseCamera != null && chaseCamera.isActiveAndEnabled && chaseCamera.playerCar != null;

        private void Update()
        {
            if (Driving && Time.timeScale > 0f && Input.GetKeyDown(SwitchKey)) Switch();
        }

        private void LateUpdate()
        {
            if (chaseCamera == null)
            {
                if (Time.unscaledTime < nextScan) return;
                nextScan = Time.unscaledTime + CameraScanSeconds;
                chaseCamera = FindFirstObjectByType<RCC_Camera>(FindObjectsInactive.Include);
                if (chaseCamera == null) return;
                chaseCamera.useHoodCameraMode = chaseCamera.useWheelCameraMode = chaseCamera.useFixedCameraMode = false;
                chaseCamera.useCinematicCameraMode = chaseCamera.useTopCameraMode = false;
                minimumFov = chaseCamera.TPSMinimumFOV;
                maximumFov = chaseCamera.TPSMaximumFOV;
            }
            float target = wide ? 1f : 0f;
            if (!Driving) { blend = target; return; }

            blend = Mathf.MoveTowards(blend, target, Time.deltaTime / BlendSeconds);
            float amount = Mathf.SmoothStep(0f, 1f, blend);
            chaseCamera.TPSMinimumFOV = minimumFov + ExtraFieldOfView * amount;   // RCC eases its lens to these
            chaseCamera.TPSMaximumFOV = maximumFov + ExtraFieldOfView * amount;
            if (amount <= 0f || chaseCamera.cameraMode != RCC_Camera.CameraMode.TPS) return;

            Transform view = chaseCamera.transform;
            Vector3 focus = chaseCamera.playerCar.transform.position + Vector3.up * FocusHeight;
            Vector3 wideOffset = (view.position - focus) * DistanceScale + Vector3.up * ExtraHeight;
            view.position = Vector3.Lerp(view.position, focus + wideOffset, amount);
        }
    }
}
