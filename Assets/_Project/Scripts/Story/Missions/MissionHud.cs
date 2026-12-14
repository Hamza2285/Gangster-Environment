using System;
using UnityEngine;

namespace OpenworldCrime.Story.Missions
{
    /// <summary>
    /// Event channel between story missions and their screen (<see cref="MissionHudView"/>): a mission says what to show
    /// (objective, counter, banner, phone notification, subtitles, cutscene bars, fades, warnings) and the view shows it;
    /// the view reports the player's taps back (SKIP, tap to advance). Neither holds a reference to the other. Stateless
    /// apart from the subscriptions (cleared on play-mode start).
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
        /// <summary>A subtitle line: speaker, line (null / empty clears).</summary>
        public static event Action<string, string> OnLine;
        /// <summary>Cutscene mode (letterbox bars, SKIP, tap area) on / off.</summary>
        public static event Action<bool> OnCutscene;
        /// <summary>Screen fade: target alpha (0..1), seconds.</summary>
        public static event Action<float, float> OnFade;
        /// <summary>Flashing warning (null / empty clears).</summary>
        public static event Action<string> OnWarning;

        public static event Action OnSkipPressed;
        public static event Action OnTapPressed;

        public static void SetObjective(string text) => OnObjective?.Invoke(text);
        public static void SetCounter(int current, int total, string label = null) => OnCounter?.Invoke(current, total, label);
        public static void ShowBanner(string title, string subtitle, float seconds) => OnBanner?.Invoke(title, subtitle, seconds);
        public static void ShowNotification(string caller, string text) => OnNotification?.Invoke(caller, text);
        public static void ShowLine(string speaker, string line) => OnLine?.Invoke(speaker, line);
        public static void ClearLine() => OnLine?.Invoke(null, null);
        public static void SetCutscene(bool on) => OnCutscene?.Invoke(on);
        public static void Fade(float alpha, float seconds) => OnFade?.Invoke(alpha, seconds);
        public static void SetWarning(string text) => OnWarning?.Invoke(text);

        public static void PressSkip() => OnSkipPressed?.Invoke();
        public static void PressTap() => OnTapPressed?.Invoke();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            OnObjective = null; OnCounter = null; OnBanner = null; OnNotification = null; OnLine = null;
            OnCutscene = null; OnFade = null; OnWarning = null; OnSkipPressed = null; OnTapPressed = null;
        }
    }
}
