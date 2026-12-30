using OpenworldCrime.Player;
using OpenworldCrime.Vehicles;
using UnityEngine;
using UnityEngine.UI;

namespace OpenworldCrime.UI
{
    /// <summary>
    /// Where the touch buttons sit while driving a car or bike. Gas and brake stay on the right; the handbrake, horn and exit are
    /// in a row above the steering arrows on the left; along the bottom middle are the headlights button, the handling choice
    /// (PRO / SIMPLE) and the camera button. RCC's lights menu with the hazard and indicator buttons is replaced by the one
    /// headlights button (lit while they are on), and its camera button switches <see cref="VehicleCameraViews"/>.
    /// The buttons come from three canvases with different scaling, so they are placed in screen pixels, each frame after
    /// MobileGameButtons has placed the horn. The moment he starts getting out, the driving buttons go and the on-foot ones are
    /// there (the shared layout waited until the getting out animation was over). In a boat or aircraft, and on foot, they go back to where they were.
    /// Starts by itself; nothing in the scene, RCC or the other canvases is changed.
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(500)]
    public class CarTouchLayout : MonoBehaviour
    {
        // All in units of a 1080 high screen, from the bottom left (x) or the bottom middle (Bottom* x).
        private const float RowY = 400f;
        private const float HandbrakeX = 125f, HornX = 290f, ExitX = 455f, NosX = 640f, NosY = 175f;
        private const float RowButtonSize = 135f;
        private const float BottomY = 72f;
        private const float BottomIconY = 55f; // level with the PRO / SIMPLE buttons, which sit under their caption
        private const float BottomButtonSize = 96f;
        private const float HandlingWidth = 330f;
        private const float BottomGap = 26f;
        private const float ScanSeconds = 1f;

        private static readonly Color LightsOnColour = new Color(0.55f, 1f, 0.25f, 1f);
        private static readonly Color LightsOffColour = new Color(1f, 1f, 1f, 0.55f);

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
        private Moved handbrake, nos, exit, horn, handling, cameraButton, lights;
        private GameObject handlingContent;
        private GameObject lightsMenu, lightsToggle;
        private Image lightsIcon;
        private PlayerVehicleInteraction driver;
        private float nextScan;
        private bool placed;
        private GameObject onFoot;
        private bool hornHidden;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Bootstrap()
        {
            var host = new GameObject("Car Touch Layout");
            DontDestroyOnLoad(host);
            host.AddComponent<CarTouchLayout>();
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
            RCC_CarControllerV3 controller = ActiveCar();
            if (lightsIcon != null && controller != null)
            {
                Color colour = controller.lowBeamHeadLightsOn ? LightsOnColour : LightsOffColour;
                if (lightsIcon.color != colour) lightsIcon.color = colour;
            }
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
            if (Has(horn) && (leaving || hornHidden))
            {
                CanvasGroup group = horn.rect.GetComponent<CanvasGroup>();
                if (group == null) group = horn.rect.gameObject.AddComponent<CanvasGroup>();
                group.alpha = leaving ? 0f : 1f;
                group.blocksRaycasts = group.interactable = !leaving;
                hornHidden = leaving;
            }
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

        private bool Complete() => rcc != null && Has(handbrake) && Has(nos) && Has(exit) && Has(horn) && Has(handling) && Has(cameraButton) && Has(lights);

        private void Find()
        {
            if (rcc == null)
            {
                var buttons = FindFirstObjectByType<RCC_MobileButtons>(FindObjectsInactive.Include);
                if (buttons == null) return;
                rcc = buttons.transform;
                handbrake = nos = cameraButton = lights = null;
            }
            if (!Has(handbrake)) handbrake = Grab(rcc.Find("Controller Buttons/Handbrake"));
            if (!Has(nos)) nos = Grab(rcc.Find("Controller Buttons/NOS"));
            Transform gauges = rcc.Find("Dashboard/RPM");
            if (gauges != null)
            {
                Transform menu = gauges.Find("Light Buttons"), toggle = gauges.Find("Lights Toggle"), view = gauges.Find("Change Camera Button");
                lightsMenu = menu != null ? menu.gameObject : null;
                lightsToggle = toggle != null ? toggle.gameObject : null;
                if (!Has(cameraButton) && view != null)
                {
                    cameraButton = Grab(view);
                    var button = view.GetComponent<Button>();
                    if (button != null) button.onClick.AddListener(VehicleCameraViews.Switch);
                }
                if (!Has(lights) && toggle != null) lights = Grab(BuildLightsButton(gauges, toggle));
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
            if (!Has(handling))
            {
                var style = FindFirstObjectByType<DriveStyleSwitch>(FindObjectsInactive.Include);
                if (style != null)
                {
                    handling = Grab(style.transform);
                    Transform content = style.transform.Find("Content");
                    handlingContent = content != null ? content.gameObject : null;
                }
            }
            if (!Has(horn))
                foreach (MobileGameButtons.TapButton button in FindObjectsByType<MobileGameButtons.TapButton>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                    if (button.name == "HORN") { horn = Grab(button.transform); break; }
        }

        private static Moved Grab(Transform target) => target is RectTransform rect ? new Moved(rect) : null;

        // Headlights on / off in one tap, with RCC's own headlights icon.
        private Transform BuildLightsButton(Transform parent, Transform toggle)
        {
            var go = new GameObject("Headlights Button", typeof(RectTransform), typeof(Image), typeof(Button));
            var rect = (RectTransform)go.transform;
            rect.SetParent(parent, false);
            rect.sizeDelta = ((RectTransform)toggle).sizeDelta;
            lightsIcon = go.GetComponent<Image>();
            var icon = toggle.GetComponent<Image>();
            if (icon != null) lightsIcon.sprite = icon.sprite;
            lightsIcon.preserveAspect = true;
            var button = go.GetComponent<Button>();
            button.transition = Selectable.Transition.None;
            button.onClick.AddListener(ToggleHeadlights);
            return rect;
        }

        private static void ToggleHeadlights()
        {
            RCC_CarControllerV3 car = ActiveCar();
            if (car == null) return;
            car.lowBeamHeadLightsOn = !car.lowBeamHeadLightsOn;
            car.highBeamHeadLightsOn = false;
        }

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
            if (Has(horn)) horn.Place(Row(HornX), size, horn.rect.rect.width);
            if (Has(exit)) exit.Place(Row(ExitX), size, exit.rect.rect.width);
            if (Has(nos)) nos.Place(new Vector2(left + NosX * unit, NosY * unit), size, PictureWidth(nos.rect));

            float middle = Screen.width * 0.5f;
            bool choice = Has(handling) && handlingContent != null && handlingContent.activeInHierarchy;
            float side = ((choice ? HandlingWidth * 0.5f : 0f) + BottomGap + BottomButtonSize * 0.5f) * unit;
            if (Has(handling)) handling.Place(new Vector2(middle, BottomY * unit), HandlingWidth * unit, handling.rect.rect.width);
            if (Has(lights)) lights.Place(new Vector2(middle - side, BottomIconY * unit), BottomButtonSize * unit, lights.rect.rect.width);
            if (Has(cameraButton)) cameraButton.Place(new Vector2(middle + side, BottomIconY * unit), BottomButtonSize * unit, cameraButton.rect.rect.width);
        }

        private static float PictureWidth(RectTransform button)
        {
            return button.childCount > 0 && button.GetChild(0) is RectTransform picture ? picture.rect.width : button.rect.width;
        }

        private void Restore()
        {
            placed = false;
            foreach (Moved button in new[] { handbrake, nos, exit, handling, cameraButton, horn }) button?.Restore();
        }
    }
}
