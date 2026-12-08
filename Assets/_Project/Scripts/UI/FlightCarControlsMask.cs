using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace OpenworldCrime.UI
{
    /// <summary>
    /// Hides the car-only touch controls while the player flies (<see cref="HelicopterHudView"/>, <see cref="PlaneHudView"/>):
    /// RCC's mobile canvas (steering, pedals, handbrake, lights, camera) and the HORN button of Hamza's MobileGameButtons.
    /// Both are switched on by their owners for every vehicle (ControlsModeManager re-activates the RCC canvas whenever the
    /// player's vehicle state changes, which happens right after the flight HUD hid it - the controls came back on top of the
    /// helicopter / plane stick). Here they are masked without touching their active state: the RCC Canvas component is turned
    /// off, the HORN gets a transparent, non-blocking CanvasGroup. Their owners can switch them on and off as they like
    /// meanwhile; the mask is lifted when the last flight HUD lets go. Static helper, no Update.
    /// </summary>
    public static class FlightCarControlsMask
    {
        private const string HornButtonName = "HORN";

        private static readonly HashSet<Object> Holders = new HashSet<Object>();
        private static Canvas rccCanvas;
        private static GraphicRaycaster rccRaycaster;
        private static CanvasGroup hornGroup;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            Holders.Clear();
            rccCanvas = null;
            rccRaycaster = null;
            hornGroup = null;
        }

        /// <summary>Masks (true) or releases (false) the car controls for <paramref name="holder"/>.</summary>
        public static void Set(Object holder, bool masked, GameObject rccRoot)
        {
            bool changed = masked ? Holders.Add(holder) : Holders.Remove(holder);
            if (!changed) return;
            if (rccRoot != null && rccCanvas == null)
            {
                rccCanvas = rccRoot.GetComponent<Canvas>();
                rccRaycaster = rccRoot.GetComponent<GraphicRaycaster>();
            }
            Apply(Holders.Count > 0);
        }

        private static void Apply(bool mask)
        {
            if (rccCanvas != null) rccCanvas.enabled = !mask;
            if (rccRaycaster != null) rccRaycaster.enabled = !mask;
            if (mask && hornGroup == null) hornGroup = FindHorn();
            if (hornGroup != null)
            {
                hornGroup.alpha = mask ? 0f : 1f;
                hornGroup.blocksRaycasts = hornGroup.interactable = !mask;
            }
        }

        // MobileGameButtons builds its buttons at run time (no reference to hold): looked up once, when first flying.
        private static CanvasGroup FindHorn()
        {
            foreach (MobileGameButtons.TapButton button in Object.FindObjectsByType<MobileGameButtons.TapButton>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (button.name != HornButtonName) continue;
                CanvasGroup group = button.GetComponent<CanvasGroup>();
                return group != null ? group : button.gameObject.AddComponent<CanvasGroup>();
            }
            return null;
        }
    }
}
