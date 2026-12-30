using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace OpenworldCrime.Story.Missions
{
    /// <summary>
    /// The story missions' screen (local view script on its own canvas, not a manager): objective line, package counter, the big
    /// MISSION COMPLETE / FAILED banner, the phone notification that slides in from the top right (with its alert sound), the
    /// cutscene letterbox with "SPEAKER:  line" subtitles, SKIP and a tap-to-advance area, a black fade, a flashing warning and
    /// a labelled meter bar (the delivery car's health).
    /// Listens to <see cref="MissionHud"/> and sends SKIP / taps back through it; it owns no mission state.
    /// Styled like the story cutscene (game font, yellow speaker names, dark outlines). Update only flashes an active warning.
    /// </summary>
    [DisallowMultipleComponent]
    public class MissionHudView : MonoBehaviour
    {
        [Header("Objective")]
        [SerializeField] private Text objective;
        [SerializeField] private Text counter;
        [Tooltip("Word in front of the counter (\"PACKAGES  2 / 5\").")]
        [SerializeField] private string counterLabel = "PACKAGES";
        [SerializeField] private Text warning;

        [Header("Meter (e.g. the car's health)")]
        [SerializeField] private GameObject meter;
        [SerializeField] private Text meterLabel;
        [Tooltip("Fill bar: its right anchor follows the value.")]
        [SerializeField] private RectTransform meterFill;
        [SerializeField] private Image meterFillImage;
        [SerializeField] private Color meterFull = new Color(0.3f, 0.9f, 0.35f, 1f);
        [SerializeField] private Color meterHalf = new Color(1f, 0.8f, 0.15f, 1f);
        [SerializeField] private Color meterLow = new Color(1f, 0.25f, 0.2f, 1f);

        [Header("Banner")]
        [SerializeField] private GameObject banner;
        [SerializeField] private Text bannerTitle;
        [SerializeField] private Text bannerSubtitle;
        [SerializeField] private AudioSource bannerAudio;

        [Header("Notification")]
        [SerializeField] private RectTransform notification;
        [SerializeField] private Text notificationCaller;
        [SerializeField] private Text notificationText;
        [SerializeField] private AudioSource notificationAudio;
        [SerializeField, Min(1f)] private float notificationSeconds = 6f;

        [Header("Cutscene")]
        [SerializeField] private RectTransform barTop;
        [SerializeField] private RectTransform barBottom;
        [SerializeField, Min(0f)] private float barHeight = 120f;
        [SerializeField] private Text subtitle;
        [SerializeField] private Button skipButton;
        [SerializeField] private Button tapArea;
        [SerializeField] private Image fade;

        [Tooltip("Subtitle height (from the bottom) during a cutscene (inside the letterbox bar) and for lines in play (above the hints).")]
        [SerializeField] private float cutsceneSubtitleY = 20f;
        [SerializeField] private float playSubtitleY = 150f;
        [Tooltip("Root canvases of the game HUD (minimap, money, touch buttons, prompts) hidden during a cutscene, by name. Only their " +
                 "Canvas component is switched off and back on (their own logic keeps running).")]
        [SerializeField] private string[] hiddenDuringCutscene =
        {
            "Game HUD", "Gameplay UI", "Touch Controls", "RCC Mobile Controls", "Mobile Game Buttons Canvas", "AimCanvas", "UI",
            "Inventory", "Day Night Buttons", "Interaction Prompt Canvas", "Taxi HUD", "Phone Canvas", "Ambulance Mission Canvas",
        };

        [Header("Look")]
        [SerializeField] private Color speakerColor = new Color(1f, 0.82f, 0.25f, 1f);

        private string speakerHex;
        private Coroutine bannerRoutine, notificationRoutine, fadeRoutine, barsRoutine;
        private Vector2 notificationShown;
        private bool showingStory;
        private string[] pendingNotice;
        private float pendingSeconds;
        private bool valid;
        private float meterValue = -1f;
        private bool cutsceneOn;
        private readonly List<Canvas> hiddenCanvases = new List<Canvas>();

        private void Awake()
        {
            valid = objective != null && banner != null && notification != null && barTop != null && barBottom != null && subtitle != null && fade != null;
            if (!valid)
            {
                Debug.LogError($"[{nameof(MissionHudView)}] References missing on '{name}'.", this);
                enabled = false;
                return;
            }
            Font font = GameButtonStyle.Font;
            if (font != null)
                foreach (Text t in GetComponentsInChildren<Text>(true)) t.font = font;
            speakerHex = ColorUtility.ToHtmlStringRGB(speakerColor);
            notificationShown = notification.anchoredPosition;
            objective.text = "";
            if (counter != null) counter.gameObject.SetActive(false);
            if (warning != null) warning.gameObject.SetActive(false);
            if (meter != null) meter.SetActive(false);
            banner.SetActive(false);
            notification.gameObject.SetActive(false);
            subtitle.text = "";
            SetBars(0f);
            subtitle.rectTransform.anchoredPosition = new Vector2(subtitle.rectTransform.anchoredPosition.x, playSubtitleY);
            if (skipButton != null) skipButton.gameObject.SetActive(false);
            if (tapArea != null) tapArea.gameObject.SetActive(false);
            SetFade(0f);
        }

        private void OnEnable()
        {
            if (!valid) return;
            MissionHud.OnObjective += HandleObjective;
            MissionHud.OnCounter += HandleCounter;
            MissionHud.OnBanner += HandleBanner;
            MissionHud.OnNotification += HandleNotification;
            MissionHud.OnNotice += HandleNotice;
            MissionHud.OnLine += HandleLine;
            MissionHud.OnCutscene += HandleCutscene;
            MissionHud.OnFade += HandleFade;
            MissionHud.OnWarning += HandleWarning;
            MissionHud.OnMeter += HandleMeter;
            if (skipButton != null) skipButton.onClick.AddListener(MissionHud.PressSkip);
            if (tapArea != null) tapArea.onClick.AddListener(MissionHud.PressTap);
        }

        private void OnDisable()
        {
            MissionHud.OnObjective -= HandleObjective;
            MissionHud.OnCounter -= HandleCounter;
            MissionHud.OnBanner -= HandleBanner;
            MissionHud.OnNotification -= HandleNotification;
            MissionHud.OnNotice -= HandleNotice;
            pendingNotice = null;
            MissionHud.OnLine -= HandleLine;
            MissionHud.OnCutscene -= HandleCutscene;
            MissionHud.OnFade -= HandleFade;
            MissionHud.OnWarning -= HandleWarning;
            MissionHud.OnMeter -= HandleMeter;
            if (skipButton != null) skipButton.onClick.RemoveListener(MissionHud.PressSkip);
            if (tapArea != null) tapArea.onClick.RemoveListener(MissionHud.PressTap);
            ShowGameHud(true);
        }

        private void Update()
        {
            // Keyboard / Android back skips a cutscene; Enter / Space advance the line.
            if (tapArea != null && tapArea.gameObject.activeSelf)
            {
                if (Input.GetKeyDown(KeyCode.Escape)) MissionHud.PressSkip();
                else if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.Space)) MissionHud.PressTap();
            }
            if (warning != null && warning.gameObject.activeSelf)
            {
                Color c = warning.color;
                c.a = 0.55f + 0.45f * Mathf.Abs(Mathf.Sin(Time.unscaledTime * 4f));
                warning.color = c;
            }
        }

        // The objective is shown in the panel under the health bars (ObjectivePanel) when there is one; this line stays empty.
        private void HandleObjective(string text) => objective.text = ObjectivePanel.Instance != null ? "" : text ?? "";

        private void HandleCounter(int current, int total, string label)
        {
            if (counter == null) return;
            counter.gameObject.SetActive(total > 0);
            counter.text = (string.IsNullOrEmpty(label) ? counterLabel : label) + "  " + current + " / " + total;
        }

        // The warning is shown in the panel under the health bars (ObjectivePanel) when there is one; this line stays empty.
        private void HandleWarning(string text)
        {
            if (warning == null) return;
            if (ObjectivePanel.Instance != null) text = null;
            warning.text = text ?? "";
            warning.gameObject.SetActive(!string.IsNullOrEmpty(text));
        }

        // Shown while a value is set (hidden during a cutscene and back after it).
        private void HandleMeter(string label, float value)
        {
            if (meter == null) return;
            meterValue = value;
            if (value < 0f) { meter.SetActive(false); return; }
            value = Mathf.Clamp01(value);
            if (meterLabel != null && label != null) meterLabel.text = label;
            if (meterFill != null) meterFill.anchorMax = new Vector2(value, 1f);
            if (meterFillImage != null)
                meterFillImage.color = value > 0.5f ? Color.Lerp(meterHalf, meterFull, (value - 0.5f) * 2f) : Color.Lerp(meterLow, meterHalf, value * 2f);
            meter.SetActive(!cutsceneOn);
        }

        private void HandleBanner(string title, string sub, float seconds)
        {
            if (bannerRoutine != null) StopCoroutine(bannerRoutine);
            bannerRoutine = StartCoroutine(Banner(title, sub, seconds));
        }

        private static bool PlayerDown()
        {
            var wanted = OpenworldCrime.Police.WantedManager.Instance;
            if (wanted != null && wanted.IsBustInProgress) return true;
            IGamePlayer player = GamePlayer.Current;
            return player != null && player.transform != null && player.transform.TryGetComponent(out OpenworldCrime.Player.PlayerHealth health) && health.IsDead;
        }

        private IEnumerator Banner(string title, string sub, float seconds)
        {
            // Not on top of the WASTED / BUSTED screen: it waits until he is back on his feet.
            float waited = 0f;
            if (PlayerDown())
            {
                banner.SetActive(false);
                while (PlayerDown() && waited < 20f) { waited += Time.unscaledDeltaTime; yield return null; }
                yield return new WaitForSecondsRealtime(0.8f);
            }
            bannerTitle.text = title;
            bannerSubtitle.text = sub ?? "";
            banner.SetActive(true);
            if (bannerAudio != null) bannerAudio.Play();
            var rect = (RectTransform)banner.transform;
            for (float t = 0f; t < 0.25f; t += Time.unscaledDeltaTime)
            {
                rect.localScale = Vector3.one * Mathf.Lerp(1.3f, 1f, t / 0.25f);
                yield return null;
            }
            rect.localScale = Vector3.one;
            yield return new WaitForSecondsRealtime(Mathf.Max(0.5f, seconds));
            banner.SetActive(false);
            bannerRoutine = null;
        }

        private void HandleNotification(string caller, string text)
        {
            if (notificationRoutine != null) StopCoroutine(notificationRoutine);
            showingStory = true;
            notificationRoutine = StartCoroutine(Notification(caller, text, notificationSeconds));
        }

        // A game notice: replaces another notice at once, but waits for a story notification to finish (the latest one waits).
        private void HandleNotice(string sender, string text, float seconds)
        {
            if (string.IsNullOrEmpty(text)) return;
            if (notificationRoutine != null && showingStory) { pendingNotice = new[] { sender ?? "", text }; pendingSeconds = seconds; return; }
            if (notificationRoutine != null) StopCoroutine(notificationRoutine);
            showingStory = false;
            notificationRoutine = StartCoroutine(Notification(sender ?? "", text, seconds));
        }

        // Slides down from above the screen edge, holds, slides back up.
        private IEnumerator Notification(string caller, string text, float seconds)
        {
            notificationCaller.text = caller;
            notificationText.text = text;
            notification.gameObject.SetActive(true);
            if (notificationAudio != null) notificationAudio.Play();
            Vector2 hidden = notificationShown + new Vector2(0f, notification.rect.height + 60f);
            yield return Slide(hidden, notificationShown, 0.35f);
            yield return new WaitForSecondsRealtime(Mathf.Max(1.5f, seconds));
            yield return Slide(notificationShown, hidden, 0.3f);
            notification.gameObject.SetActive(false);
            notificationRoutine = null;
            if (pendingNotice != null)
            {
                string[] next = pendingNotice;
                pendingNotice = null;
                showingStory = false;
                notificationRoutine = StartCoroutine(Notification(next[0], next[1], pendingSeconds));
            }
        }

        private IEnumerator Slide(Vector2 from, Vector2 to, float seconds)
        {
            for (float t = 0f; t < seconds; t += Time.unscaledDeltaTime)
            {
                notification.anchoredPosition = Vector2.Lerp(from, to, Mathf.SmoothStep(0f, 1f, t / seconds));
                yield return null;
            }
            notification.anchoredPosition = to;
        }

        private void HandleLine(string speaker, string line)
        {
            if (string.IsNullOrEmpty(line)) { subtitle.text = ""; return; }
            subtitle.text = string.IsNullOrEmpty(speaker)
                ? line
                : "<color=#" + speakerHex + ">" + speaker.ToUpperInvariant() + ":</color>  " + line;
        }

        private void HandleCutscene(bool on)
        {
            if (skipButton != null) skipButton.gameObject.SetActive(on);
            if (tapArea != null) tapArea.gameObject.SetActive(on);
            objective.gameObject.SetActive(!on);
            if (counter != null && on) counter.gameObject.SetActive(false);
            if (warning != null && on) warning.gameObject.SetActive(false);
            cutsceneOn = on;
            if (meter != null) meter.SetActive(!on && meterValue >= 0f);
            subtitle.rectTransform.anchoredPosition = new Vector2(subtitle.rectTransform.anchoredPosition.x, on ? cutsceneSubtitleY : playSubtitleY);
            ShowGameHud(!on);
            if (barsRoutine != null) StopCoroutine(barsRoutine);
            barsRoutine = StartCoroutine(Bars(on ? 1f : 0f));
        }

        // Some HUD owners switch their canvas back on every frame (the map keeps its canvas on unless a menu is open): kept off
        // after their Update while a cutscene runs.
        private void LateUpdate()
        {
            for (int i = 0; i < hiddenCanvases.Count; i++)
                if (hiddenCanvases[i] != null && hiddenCanvases[i].enabled) hiddenCanvases[i].enabled = false;
        }

        // The game HUD steps aside for a cutscene (looked up by name when it starts: the HUD belongs to other systems).
        private void ShowGameHud(bool show)
        {
            if (show)
            {
                foreach (Canvas c in hiddenCanvases) if (c != null) c.enabled = true;
                hiddenCanvases.Clear();
                return;
            }
            if (hiddenCanvases.Count > 0) return;
            foreach (Canvas c in FindObjectsByType<Canvas>(FindObjectsSortMode.None))
            {
                if (!c.isRootCanvas || !c.enabled) continue;
                if (System.Array.IndexOf(hiddenDuringCutscene, c.name) < 0) continue;
                c.enabled = false;
                hiddenCanvases.Add(c);
            }
        }

        private IEnumerator Bars(float target)
        {
            float from = barTop.sizeDelta.y / Mathf.Max(1f, barHeight);
            for (float t = 0f; t < 0.4f; t += Time.unscaledDeltaTime)
            {
                SetBars(Mathf.Lerp(from, target, t / 0.4f));
                yield return null;
            }
            SetBars(target);
            barsRoutine = null;
        }

        private void SetBars(float k) => barTop.sizeDelta = barBottom.sizeDelta = new Vector2(0f, barHeight * k);

        private void HandleFade(float alpha, float seconds)
        {
            if (fadeRoutine != null) StopCoroutine(fadeRoutine);
            fadeRoutine = StartCoroutine(Fade(alpha, seconds));
        }

        private IEnumerator Fade(float target, float seconds)
        {
            float from = fade.gameObject.activeSelf ? fade.color.a : 0f;
            for (float t = 0f; t < seconds; t += Time.unscaledDeltaTime)
            {
                SetFade(Mathf.Lerp(from, target, t / seconds));
                yield return null;
            }
            SetFade(target);
            fadeRoutine = null;
        }

        private void SetFade(float alpha)
        {
            Color c = fade.color;
            c.a = alpha;
            fade.color = c;
            fade.gameObject.SetActive(alpha > 0.001f);
        }

#if UNITY_EDITOR
        public void EditorSetup(Text objectiveText, Text counterText, Text warningText, GameObject bannerRoot, Text title, Text sub, AudioSource bannerSound,
            RectTransform notificationRoot, Text caller, Text body, AudioSource notificationSound, RectTransform top, RectTransform bottom,
            Text subtitleText, Button skip, Button tap, Image fadeImage)
        {
            objective = objectiveText; counter = counterText; warning = warningText;
            banner = bannerRoot; bannerTitle = title; bannerSubtitle = sub; bannerAudio = bannerSound;
            notification = notificationRoot; notificationCaller = caller; notificationText = body; notificationAudio = notificationSound;
            barTop = top; barBottom = bottom; subtitle = subtitleText; skipButton = skip; tapArea = tap; fade = fadeImage;
        }

        public void EditorSetupMeter(GameObject meterRoot, Text label, RectTransform fill, Image fillImage)
        {
            meter = meterRoot; meterLabel = label; meterFill = fill; meterFillImage = fillImage;
        }
#endif
    }
}
