using OpenworldCrime.Controls;
using OpenworldCrime.Vehicles;
using UnityEngine;

namespace OpenworldCrime.UI
{
    /// <summary>
    /// Touch controls while flying a plane: shows the plane controls - GLIDE LEFT / RIGHT, TURN LEFT / RIGHT, THRUST, BRAKE and
    /// the PITCH stick, from the <see cref="TouchLayoutResource"/> prefab - (mobile mode only) while the player
    /// pilots (<see cref="PlaneController.OnPlayerPilotingChanged"/>) and keeps RCC's car pedals / steering hidden meanwhile
    /// (ControlsModeManager shows them for every vehicle; they and the HORN are masked through FlightCarControlsMask; the exit button of the vehicle controls stays). With keyboard and
    /// mouse a short key hint shows instead. Same pattern as <see cref="HelicopterHudView"/>. Visual only: the controls press
    /// virtual inputs that <see cref="PlaneController"/> reads. No Update.
    /// </summary>
    [DisallowMultipleComponent]
    public class PlaneHudView : MonoBehaviour
    {
        [Tooltip("Plane controls root (on the touch controls canvas); holds the Plane Touch Layout prefab.")]
        [SerializeField] private GameObject touchControls;
        [Tooltip("Keyboard hint shown while flying with keyboard and mouse.")]
        [SerializeField] private GameObject keyHint;
        [Tooltip("RCC's mobile car controls, hidden while flying.")]
        [SerializeField] private GameObject rccCanvas;
        [SerializeField] private ControlsModeManager controlsMode;

        /// <summary>Name of the touch layout prefab's root (GLIDE / TURN / THRUST / BRAKE buttons and the PITCH stick).</summary>
        public const string TouchLayoutName = "Plane Touch Layout";
        /// <summary>Resources path of that prefab (built by PlaneTouchControlsBuilder).</summary>
        public const string TouchLayoutResource = "UI/PlaneTouchControls";

        private bool piloting;
        private bool mobile;

        /// <summary>The plane controls root on the touch controls canvas, shown while piloting in mobile mode.</summary>
        public GameObject TouchControls => touchControls;

        private void Awake() => mobile = controlsMode != null && controlsMode.IsMobile;

        private void OnEnable()
        {
            PlaneController.OnPlayerPilotingChanged += HandlePiloting;
            ControlsModeManager.OnControlsModeChanged += HandleControlsMode;
            Refresh();
        }

        private void OnDisable()
        {
            PlaneController.OnPlayerPilotingChanged -= HandlePiloting;
            ControlsModeManager.OnControlsModeChanged -= HandleControlsMode;
            FlightCarControlsMask.Set(this, false, rccCanvas);
        }

        private void HandlePiloting(PlaneController plane, bool isPiloting)
        {
            piloting = isPiloting;
            Refresh();
        }

        private void HandleControlsMode(bool isMobile)
        {
            mobile = isMobile;
            Refresh();
        }

        private void Refresh()
        {
            if (touchControls != null) touchControls.SetActive(piloting && mobile);
            if (keyHint != null) keyHint.SetActive(piloting && !mobile);
            // The car controls are masked (not deactivated): ControlsModeManager re-activates them after this on entering.
            FlightCarControlsMask.Set(this, piloting, rccCanvas);
        }

#if UNITY_EDITOR
        public void EditorSetup(GameObject touch, GameObject hint, GameObject rcc, ControlsModeManager controls)
        {
            touchControls = touch; keyHint = hint; rccCanvas = rcc; controlsMode = controls;
        }
#endif
    }
}
