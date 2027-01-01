using OpenworldCrime.Player;
using OpenworldCrime.Vehicles;
using UnityEngine;
using UnityEngine.UI;

namespace OpenworldCrime.UI
{
    /// <summary>
    /// Where the touch buttons sit while driving a car or bike. Gas and brake stay on the right; the handbrake and exit are
    /// in a row above the steering arrows on the left; in the bottom middle is the <see cref="CarQuickBar"/>
    /// with the handling choice, headlights, horn and camera, which takes the place of <see cref="DriveStyleSwitch"/>, of RCC's
    /// lights menu and camera button and of the HORN of MobileGameButtons.
    /// The buttons come from three canvases with different scaling, so they are placed in screen pixels, each frame. The moment he starts getting out, the driving buttons go and the on-foot ones are
    /// there (the shared layout waited until the getting out animation was over). In a boat or aircraft, and on foot, they go back to where they were.
    /// Starts by itself; nothing in the scene, RCC or the other canvases is changed.
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(500)]
    public class CarTouchLayout : MonoBehaviour
    {
        // All in units of a 1080 high screen, from the bottom left.
        private const float RowY = 400f;
        private const float HandbrakeX = 125f, ExitX = 290f, NosX = 640f, NosY = 240f;
        private const float RowButtonSize = 135f;
        private const float ScanSeconds = 1f;

        // A button and where its own canvas had it.
        private sealed class Moved
        {
            public RectTransform rect;
            private readonly Vector2 anchoredPosition;
            private readonly Vector3 scale;

            public Moved(RectTransform target)
            {
                rect = target;
                anchoredPosition = target.anchoredPosition;
                scale = target.localScale;
            }

            public void Place(Vector2 screenPosition, float pixelWidth, float drawnWidth)
            {
                if (rect == null) return;
                rect.position = new Vector3(screenPosition.x, screenPosition.y, rect.position.z);
                float parentScale = rect.parent != null ? rect.parent.lossyScale.x : 1f;
                if (drawnWidth > 0f && parentScale > 0f) rect.localScale = Vector3.one * (pixelWidth / (drawnWidth * parentScale));
            }

            public void Restore()
            {
                if (rect == null) return;
                rect.anchoredPosition = anchoredPosition;
                rect.localScale = scale;
            }
        }

        private Transform rcc;
        private Moved handbrake, nos, exit;
        private CarQuickBar bar;
        private GameObject handling;
        private GameObject lightsMenu, lightsToggle, cameraButton;
        private PlayerVehicleInteraction driver;
        private float nextScan;
        private bool placed;
        private GameObject onFoot;
        private static CarTouchLayout instance;

        /// <summary>In a car or bike (also while getting out of it): the horn is on the quick bar.</summary>
        public static bool HornOnBar => instance != null && instance.bar != null
                                        && (instance.placed || instance.driver != null && instance.driver.CurrentVehicle is RCCVehicleAdapter);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Bootstrap()
        {
            var host = new GameObject("Car Touch Layout");
            DontDestroyOnLoad(host);
            instance = host.AddComponent<CarTouchLayout>();
        }

        private void LateUpdate()
        {
            RCCVehicleAdapter car = CurrentCar();
            bool leaving = GameInput.MobileControls && placed && car == null && driver != null
                           && (driver.State == VehicleInteractionState.Exiting || driver.State == VehicleInteractionState.Bailing);
            ShowOnFootWhileLeaving(leaving);
            if (leaving) return;
            if (car == null || !GameInput.MobileControls)
            {
                if (placed) Restore();
                return;
            }
            if (Time.unscaledTime >= nextScan && !Complete())
            {
                nextScan = Time.unscaledTime + ScanSeconds;
                Find();
            }
            if (rcc == null) return;
            Place();
            if (lightsMenu != null && lightsMenu.activeSelf) lightsMenu.SetActive(false);
            if (lightsToggle != null && lightsToggle.activeSelf) lightsToggle.SetActive(false);
            if (cameraButton != null && bar != null && cameraButton.activeSelf) cameraButton.SetActive(false);
            if (handling != null && bar != null && handling.activeSelf) handling.SetActive(false);
            RCC_CarControllerV3 controller = ActiveCar();
            if (bar != null && controller != null) bar.ShowLights(controller.lowBeamHeadLightsOn);
        }

        private RCCVehicleAdapter CurrentCar()
        {
            if (driver == null || !driver.isActiveAndEnabled)
            {
                if (Time.unscaledTime < nextScan) return null;
                nextScan = Time.unscaledTime + ScanSeconds;
                driver = FindFirstObjectByType<PlayerVehicleInteraction>();
                nextScan = 0f;
            }
            return driver != null && driver.State == VehicleInteractionState.InVehicle ? driver.CurrentVehicle as RCCVehicleAdapter : null;
        }

        private static RCC_CarControllerV3 ActiveCar() => RCC_SceneManager.Instance != null ? RCC_SceneManager.Instance.activePlayerVehicle : null;

        // Getting out: the driving buttons off, the on-foot ones on, each frame until he stands outside. ControlsModeManager
        // then finds its layout as it wants it; when the exit is called off it shows the driving buttons again by itself.
        private void ShowOnFootWhileLeaving(bool leaving)
        {
            if (!leaving) return;
            if (rcc != null && rcc.gameObject.activeSelf) rcc.gameObject.SetActive(false);
            if (onFoot == null) return;
            if (!onFoot.activeSelf) onFoot.SetActive(true);
            // MobileGameButtons fades them while the player is not in control, which he is not until he stands outside.
            if (onFoot.TryGetComponent(out CanvasGroup buttons))
            {
                buttons.alpha = 1f;
                buttons.blocksRaycasts = buttons.interactable = true;
            }
        }

        // ------------------------------------------------------------------ finding the buttons

        private static bool Has(Moved button) => button != null && button.rect != null;

        private bool Complete() => rcc != null && Has(handbrake) && Has(nos) && Has(exit) && handling != null && bar != null;

        private void Find()
        {
            if (rcc == null)
            {
                var buttons = FindFirstObjectByType<RCC_MobileButtons>(FindObjectsInactive.Include);
                if (buttons == null) return;
                rcc = buttons.transform;
                handbrake = nos = null;
            }
            if (!Has(handbrake)) handbrake = Grab(rcc.Find("Controller Buttons/Handbrake"));
            if (!Has(nos)) nos = Grab(rcc.Find("Controller Buttons/NOS"));
            Transform gauges = rcc.Find("Dashboard/RPM");
            if (gauges != null)
            {
                Transform menu = gauges.Find("Light Buttons"), toggle = gauges.Find("Lights Toggle"), view = gauges.Find("Change Camera Button");
                lightsMenu = menu != null ? menu.gameObject : null;
                lightsToggle = toggle != null ? toggle.gameObject : null;
                cameraButton = view != null ? view.gameObject : null;
            }
            if (!Has(exit))
                foreach (Canvas canvas in FindObjectsByType<Canvas>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                    if (canvas.name == "Touch Controls") 
                    {
                        exit = Grab(canvas.transform.Find("VehicleControls/Exit"));
                        Transform walking = canvas.transform.Find("OnFootControls");
                        onFoot = walking != null ? walking.gameObject : null;
                        break;
                    }
            if (handling == null)
            {
                var style = FindFirstObjectByType<DriveStyleSwitch>(FindObjectsInactive.Include);
                handling = style != null ? style.gameObject : null;
            }
            if (bar == null) bar = CarQuickBar.Build(rcc);
        }

        private static Moved Grab(Transform target) => target is RectTransform rect ? new Moved(rect) : null;

        // ------------------------------------------------------------------ placing

        private void Place()
        {
            placed = true;
            float unit = Screen.height / 1080f;
            float left = Screen.safeArea.xMin;
            float size = RowButtonSize * unit;
            Vector2 Row(float x) => new Vector2(left + x * unit, RowY * unit);

            // The handbrake's and NOS's pictures are children of a larger touch area: scaled by the picture's width.
            if (Has(handbrake)) handbrake.Place(Row(HandbrakeX), size, PictureWidth(handbrake.rect));
            if (Has(exit)) exit.Place(Row(ExitX), size, exit.rect.rect.width);
            if (Has(nos)) nos.Place(new Vector2(left + NosX * unit, NosY * unit), size, PictureWidth(nos.rect));

            if (bar != null) bar.Place(Screen.width * 0.5f, unit);
        }

        private static float PictureWidth(RectTransform button)
        {
            return button.childCount > 0 && button.GetChild(0) is RectTransform picture ? picture.rect.width : button.rect.width;
        }

        private void Restore()
        {
            placed = false;
            foreach (Moved button in new[] { handbrake, nos, exit }) button?.Restore();
        }
    }
}
