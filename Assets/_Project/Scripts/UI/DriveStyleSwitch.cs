using OpenworldCrime.Player;
using OpenworldCrime.Vehicles;
using UnityEngine;
using UnityEngine.UI;

namespace OpenworldCrime.UI
{
    /// <summary>
    /// DRIFT / SIMPLE buttons, used only when the CarQuickBar (which has its own pair) could not be built: picks the car handling (<see cref="DrivingStyleSetting"/>), also
    /// while driving. The chosen one is lit. Shown only while the player sits in a car (not on a bike, boat or aircraft, which
    /// handle on their own). Lives on the in-vehicle touch controls, so only in mobile mode; added at run time by
    /// <see cref="OpenworldCrime.Gameplay.GameplayRuntimeAddons"/> from the Resources prefab (built by DriveStyleSwitchBuilder).
    /// </summary>
    [DisallowMultipleComponent]
    public class DriveStyleSwitch : MonoBehaviour
    {
        /// <summary>Resources path of the prefab.</summary>
        public const string PrefabResource = "UI/DriveStyleSwitch";

        [SerializeField] private GameObject content;
        [SerializeField] private Button proButton;
        [SerializeField] private Button simpleButton;
        [SerializeField] private Image proBackground;
        [SerializeField] private Image simpleBackground;
        [SerializeField] private Text proLabel;
        [SerializeField] private Text simpleLabel;
        [SerializeField] private Color selectedColor = new Color(1f, 0.76f, 0.1f, 0.95f);
        [SerializeField] private Color idleColor = new Color(0.08f, 0.08f, 0.08f, 0.7f);
        [SerializeField] private Color selectedTextColor = new Color(0.1f, 0.08f, 0.02f, 1f);
        [SerializeField] private Color idleTextColor = new Color(1f, 1f, 1f, 0.85f);

        private PlayerVehicleInteraction driver;

        private void Awake()
        {
            if (proLabel != null) proLabel.text = "DRIFT";
            if (proButton != null) proButton.onClick.AddListener(() => DrivingStyleSetting.Set(DriveStyle.Pro));
            if (simpleButton != null) simpleButton.onClick.AddListener(() => DrivingStyleSetting.Set(DriveStyle.Simple));
        }

        private void OnEnable()
        {
            DrivingStyleSetting.Changed += Show;
            Show(DrivingStyleSetting.Current);
            Refresh();
        }

        private void OnDisable() => DrivingStyleSetting.Changed -= Show;

        private void Update() => Refresh();

        // In a car only.
        private void Refresh()
        {
            if (driver == null || !driver.isActiveAndEnabled) driver = FindFirstObjectByType<PlayerVehicleInteraction>();
            bool inCar = driver != null && driver.State == VehicleInteractionState.InVehicle && driver.CurrentVehicle is RCCVehicleAdapter;
            if (content != null && content.activeSelf != inCar) content.SetActive(inCar);
        }

        private void Show(DriveStyle style)
        {
            bool simple = style == DriveStyle.Simple;
            Paint(proBackground, proLabel, !simple);
            Paint(simpleBackground, simpleLabel, simple);
        }

        private void Paint(Image background, Text label, bool selected)
        {
            if (background != null) background.color = selected ? selectedColor : idleColor;
            if (label != null) label.color = selected ? selectedTextColor : idleTextColor;
        }

#if UNITY_EDITOR
        public void EditorSetup(GameObject root, Button pro, Button simple, Image proImage, Image simpleImage, Text proText, Text simpleText)
        {
            content = root;
            proButton = pro;
            simpleButton = simple;
            proBackground = proImage;
            simpleBackground = simpleImage;
            proLabel = proText;
            simpleLabel = simpleText;
        }
#endif
    }
}
