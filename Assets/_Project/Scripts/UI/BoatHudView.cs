using OpenworldCrime.Controls;
using OpenworldCrime.Vehicles;
using UnityEngine;

namespace OpenworldCrime.UI
{
    /// <summary>
    /// Touch controls while driving a boat: shows the boat layout (THROTTLE / REVERSE on the right, STEER LEFT / RIGHT on the
    /// left, icon buttons from the <see cref="TouchLayoutResource"/> prefab) in mobile mode while the player drives a boat
    /// (<see cref="BoatController.OnPlayerDrivingChanged"/>), and masks RCC's car pedals / steering meanwhile (FlightCarControlsMask,
    /// like the plane and the helicopter; the vehicle exit button stays). Same pattern as <see cref="PlaneHudView"/>. Visual only:
    /// the buttons press virtual inputs that <see cref="BoatController"/> reads. No Update.
    /// Added at run time by <see cref="OpenworldCrime.Gameplay.GameplayRuntimeAddons"/> (the scene cannot be re-saved for now).
    /// </summary>
    [DisallowMultipleComponent]
    public class BoatHudView : MonoBehaviour
    {
        /// <summary>Resources path of the boat touch layout prefab (built by BoatTouchControlsBuilder).</summary>
        public const string TouchLayoutResource = "UI/BoatTouchControls";

        [Tooltip("Boat controls root (on the touch controls canvas), shown while driving in mobile mode.")]
        [SerializeField] private GameObject touchControls;
        [Tooltip("RCC's mobile car controls, masked while driving a boat.")]
        [SerializeField] private GameObject rccCanvas;
        [SerializeField] private ControlsModeManager controlsMode;

        private bool driving;
        private bool mobile;

        /// <summary>Run-time set-up (the references live in the scene).</summary>
        public void Configure(GameObject touch, GameObject rcc, ControlsModeManager controls)
        {
            touchControls = touch;
            rccCanvas = rcc;
            controlsMode = controls;
            mobile = controlsMode != null && controlsMode.IsMobile;
            Refresh();
        }

        private void Awake() => mobile = controlsMode != null && controlsMode.IsMobile;

        private void OnEnable()
        {
            BoatController.OnPlayerDrivingChanged += HandleDriving;
            ControlsModeManager.OnControlsModeChanged += HandleControlsMode;
            Refresh();
        }

        private void OnDisable()
        {
            BoatController.OnPlayerDrivingChanged -= HandleDriving;
            ControlsModeManager.OnControlsModeChanged -= HandleControlsMode;
            FlightCarControlsMask.Set(this, false, rccCanvas);
        }

        private void HandleDriving(BoatController boat, bool isDriving)
        {
            driving = isDriving;
            Refresh();
        }

        private void HandleControlsMode(bool isMobile)
        {
            mobile = isMobile;
            Refresh();
        }

        private void Refresh()
        {
            if (touchControls != null) touchControls.SetActive(driving && mobile);
            FlightCarControlsMask.Set(this, driving, rccCanvas);
        }
    }
}
