using System;
using UnityEngine;

namespace OpenworldCrime.Vehicles
{
    /// <summary>How the player's car handles: the full model with drifts, or a simple one that just goes where it is steered.</summary>
    public enum DriveStyle
    {
        /// <summary>Weight, body roll, slides on hard high-speed turns and the handbrake (<see cref="VehicleDriftAssist"/>).</summary>
        Pro,
        /// <summary>Full grip at all times: no drifts or handbrake slides, no spins, calmer steering at speed.</summary>
        Simple
    }

    /// <summary>
    /// The player's chosen <see cref="DriveStyle"/>, saved between sessions. Switchable at any time, also while driving
    /// (<see cref="OpenworldCrime.UI.DriveStyleSwitch"/>); the car in use follows from its next physics step.
    /// </summary>
    public static class DrivingStyleSetting
    {
        private const string PrefsKey = "DriveStyle";
        private static bool loaded;
        private static DriveStyle current;

        /// <summary>Raised after the style changed.</summary>
        public static event Action<DriveStyle> Changed;

        public static DriveStyle Current
        {
            get
            {
                if (!loaded)
                {
                    current = PlayerPrefs.GetInt(PrefsKey, (int)DriveStyle.Pro) == (int)DriveStyle.Simple ? DriveStyle.Simple : DriveStyle.Pro;
                    loaded = true;
                }
                return current;
            }
        }

        public static bool IsSimple => Current == DriveStyle.Simple;

        public static void Set(DriveStyle style)
        {
            if (Current == style) return;
            current = style;
            PlayerPrefs.SetInt(PrefsKey, (int)style);
            PlayerPrefs.Save();
            Changed?.Invoke(style);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            loaded = false;
            Changed = null;
        }
    }
}
