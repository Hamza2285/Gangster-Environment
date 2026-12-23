using System;
using System.Collections;
using OpenworldCrime.Police;
using OpenworldCrime.Racing;
using UnityEngine;

namespace OpenworldCrime.Story.Missions
{
    /// <summary>
    /// Event channel between story missions and their screen (<see cref="MissionHudView"/>): a mission says what to show
    /// (objective, counter, banner, phone notification, subtitles, cutscene bars, fades, warnings, a meter bar) and the view shows it;
    /// the view reports the player's taps back (SKIP, tap to advance). Neither holds a reference to the other. Stateless
    /// apart from the subscriptions, the cutscene flag and the objective (cleared on play-mode start).
    /// The police rule of every mission lives here too: while the police chase the player the missions wait (<see cref="PoliceHold"/>).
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

        // ---- The police rule -----------------------------------------------------------------------------------------

        public const string LoseCopsObjective = "Lose the cops.";
        private static string objectiveText;
        private static bool policeInMission;

        /// <summary>Set by a mission while the police are part of it (a fight with them): it does not wait for the stars then.</summary>
        public static bool PoliceInMission
        {
            get => policeInMission;
            set
            {
                if (policeInMission == value) return;
                policeInMission = value;
                ShowObjective();
            }
        }

        /// <summary>The police are after the player: no mission step and no cutscene may start until the stars are gone.</summary>
        public static bool PoliceHold => WantedManager.IsPlayerWanted && !policeInMission;

        /// <summary>Waits until the police have lost the player (and <paramref name="ready"/> is true), with "Lose the cops." up meanwhile.</summary>
        public static IEnumerator WhilePolice(Func<bool> ready = null)
        {
            bool shown = false;
            while (PoliceHold || (ready != null && !ready()))
            {
                if (PoliceHold != shown)
                {
                    shown = !shown;
                    SetObjective(shown ? LoseCopsObjective : "");
                }
                yield return null;
            }
            if (shown) SetObjective("");
        }

        /// <summary>The mission's objective. While the police hold the mission up, "Lose the cops." is shown in its place.</summary>
        public static void SetObjective(string text)
        {
            objectiveText = text;
            ShowObjective();
        }

        private static void ShowObjective()
        {
            bool loseCops = !string.IsNullOrEmpty(objectiveText) && PoliceHold && !RaceManager.IsRaceActive && !IntroMission.Active;
            OnObjective?.Invoke(loseCops ? LoseCopsObjective : objectiveText);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void WatchPolice()
        {
            WantedManager.OnWantedChanged -= HandleWanted;
            WantedManager.OnWantedChanged += HandleWanted;
        }

        private static void HandleWanted(int stars, WantedState state)
        {
            if (!string.IsNullOrEmpty(objectiveText)) ShowObjective();
        }

        // ---- The screen ------------------------------------------------------------------------------------------------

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
            objectiveText = null;
            policeInMission = false;
        }
    }
}
