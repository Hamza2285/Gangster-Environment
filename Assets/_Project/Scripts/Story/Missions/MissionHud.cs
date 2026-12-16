using System;
using UnityEngine;

namespace OpenworldCrime.Story.Missions
{
    /// <summary>
    /// Event channel between story missions and their screen (<see cref="MissionHudView"/>): a mission says what to show
    /// (objective, counter, banner, phone notification, subtitles, cutscene bars, fades, warnings, a meter bar) and the view shows it;
    /// the view reports the player's taps back (SKIP, tap to advance). Neither holds a reference to the other. Stateless
    /// apart from the subscriptions and the cutscene flag (cleared on play-mode start).
    /// </summary>
    public static class MissionHud
    {
        public static event Action<string> OnObjective;
        /// <summary>Counter "LABEL  current / total" (total 0 hides it; a null label keeps the view's default word).</summary>
        public static event Action<int, int, string> OnCounter;
        /// <summary>Big centre banner: title, subtitle, seconds.</summary>
        public static event Action<string, string, float> OnBanner;
        /// <summary>Phone notification: caller, text.</summary>
        public static event Action<string, string> OnNotification;
        /// <summary>Short game notice in the same top-right panel (GPS, taxi, garage...): sender, text, seconds. Never pushes
        /// a story notification off the screen: it waits for it.</summary>
        public static event Action<string, string, float> OnNotice;
        /// <summary>A subtitle line: speaker, line (null / empty clears).</summary>
        public static event Action<string, string> OnLine;
        /// <summary>Cutscene mode (letterbox bars, SKIP, tap area) on / off.</summary>
        public static event Action<bool> OnCutscene;
        /// <summary>Screen fade: target alpha (0..1), seconds.</summary>
        public static event Action<float, float> OnFade;
        /// <summary>Flashing warning (null / empty clears).</summary>
        public static event Action<string> OnWarning;
        /// <summary>A bar with a label (e.g. the car's health): label, value 0..1 (below 0 hides it).</summary>
        public static event Action<string, float> OnMeter;

        /// <summary>True while a mission cutscene is on (letterbox up): other story beats (a phone call) wait for it.</summary>
        public static bool IsCutsceneOn { get; private set; }

        public static event Action OnSkipPressed;
        public static event Action OnTapPressed;

        public static void SetObjective(string text) => OnObjective?.Invoke(text);
        public static void SetCounter(int current, int total, string label = null) => OnCounter?.Invoke(current, total, label);
        public static void ShowBanner(string title, string subtitle, float seconds) => OnBanner?.Invoke(title, subtitle, seconds);
        public static void ShowNotification(string caller, string text) => OnNotification?.Invoke(caller, text);
        public static void ShowNotice(string sender, string text, float seconds) => OnNotice?.Invoke(sender, text, seconds);
        /// <summary>A screen is listening for notices (the gameplay HUD is up).</summary>
        public static bool CanShowNotice => OnNotice != null;
        public static void ShowLine(string speaker, string line) => OnLine?.Invoke(speaker, line);
        public static void ClearLine() => OnLine?.Invoke(null, null);
        public static void SetCutscene(bool on)
        {
            IsCutsceneOn = on;
            OnCutscene?.Invoke(on);
        }
        public static void Fade(float alpha, float seconds) => OnFade?.Invoke(alpha, seconds);
        public static void SetWarning(string text) => OnWarning?.Invoke(text);
        public static void SetMeter(string label, float value) => OnMeter?.Invoke(label, value);
        public static void HideMeter() => OnMeter?.Invoke(null, -1f);

        public static void PressSkip() => OnSkipPressed?.Invoke();
        public static void PressTap() => OnTapPressed?.Invoke();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            OnObjective = null; OnCounter = null; OnBanner = null; OnNotification = null; OnNotice = null; OnLine = null;
            OnCutscene = null; OnFade = null; OnWarning = null; OnMeter = null; OnSkipPressed = null; OnTapPressed = null;
            IsCutsceneOn = false;
        }
    }
}
