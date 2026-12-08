using System.Collections;
using UnityEngine;
using UnityEngine.UI;

namespace OpenworldCrime.Story
{
    /// <summary>
    /// The cutscene's screen (local UI script, not a manager): letterbox bars, "SPEAKER:  line" subtitles, SKIP, a full-screen
    /// tap area that advances the line, a colour overlay for fades / the flash, and the end caption card. Styled like the
    /// opening mission's cutscene (Anton, white with a dark outline, 130 px bars, pink SKIP bottom right). It listens to the
    /// <see cref="StoryDirector"/>'s events and sends the player's taps back to it.
    /// </summary>
    [DisallowMultipleComponent]
    public class StoryCutsceneView : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] private StoryDirector director;
        [SerializeField] private RectTransform barTop;
        [SerializeField] private RectTransform barBottom;
        [SerializeField] private Text subtitle;
        [SerializeField] private Button skipButton;
        [SerializeField] private Text skipLabel;
        [SerializeField] private Button tapArea;
        [SerializeField] private Image overlay;
        [SerializeField] private Text caption;

        [Header("Look")]
        [SerializeField, Min(0f)] private float barHeight = 130f;
        [SerializeField] private Color speakerColor = new Color(1f, 0.82f, 0.25f, 1f);
        [SerializeField, Min(0.05f)] private float subtitleFadeSeconds = 0.15f;

        private Coroutine subtitleFade;
        private string speakerHex;

        private void Awake()
        {
            if (director == null || barTop == null || barBottom == null || subtitle == null || overlay == null)
            {
                Debug.LogError($"[{nameof(StoryCutsceneView)}] References missing on '{name}'.", this);
                enabled = false;
                return;
            }
            // The game's own look (shared style asset; nothing here when it is missing).
            Font font = GameButtonStyle.Font;
            if (font != null)
            {
                subtitle.font = font;
                if (caption != null) caption.font = font;
                if (skipLabel != null) skipLabel.font = font;
            }
            if (skipButton != null) GameButtonStyle.Button(skipButton.GetComponent<Image>());
            speakerHex = ColorUtility.ToHtmlStringRGB(speakerColor);
            subtitle.text = "";
            if (caption != null) caption.gameObject.SetActive(false);
            SetBars(0f);
            if (skipButton != null) skipButton.gameObject.SetActive(false);
        }

        private void OnEnable()
        {
            if (director == null) return;
            director.OnSceneStarted += HandleSceneStarted;
            director.OnSceneFinished += HandleSceneFinished;
            director.OnLineStarted += HandleLineStarted;
            director.OnLineCleared += HandleLineCleared;
            if (skipButton != null) skipButton.onClick.AddListener(director.Skip);
            if (tapArea != null) tapArea.onClick.AddListener(director.Advance);
        }

        private void OnDisable()
        {
            if (director == null) return;
            director.OnSceneStarted -= HandleSceneStarted;
            director.OnSceneFinished -= HandleSceneFinished;
            director.OnLineStarted -= HandleLineStarted;
            director.OnLineCleared -= HandleLineCleared;
            if (skipButton != null) skipButton.onClick.RemoveListener(director.Skip);
            if (tapArea != null) tapArea.onClick.RemoveListener(director.Advance);
        }

        private void Update()
        {
            // Keyboard / gamepad back (editor, Android back button) skips too.
            if (director.IsPlaying && Input.GetKeyDown(KeyCode.Escape)) director.Skip();
        }

        private void HandleSceneStarted()
        {
            SetBars(1f);   // the bars are there from the first frame, like the opening mission's
            if (skipButton != null) skipButton.gameObject.SetActive(true);
        }

        private void HandleSceneFinished()
        {
            if (skipButton != null) skipButton.gameObject.SetActive(false);
            if (tapArea != null) tapArea.gameObject.SetActive(false);
        }

        private void HandleLineStarted(string speaker, string line)
        {
            subtitle.text = string.IsNullOrEmpty(speaker)
                ? line
                : "<color=#" + speakerHex + ">" + speaker.ToUpperInvariant() + ":</color>  " + line;
            if (subtitleFade != null) StopCoroutine(subtitleFade);
            subtitleFade = StartCoroutine(FadeSubtitle());
        }

        private void HandleLineCleared()
        {
            if (subtitleFade != null) StopCoroutine(subtitleFade);
            subtitleFade = null;
            subtitle.text = "";
        }

        private IEnumerator FadeSubtitle()
        {
            Color c = subtitle.color;
            for (float t = 0f; t < subtitleFadeSeconds; t += Time.unscaledDeltaTime)
            {
                c.a = t / subtitleFadeSeconds;
                subtitle.color = c;
                yield return null;
            }
            c.a = 1f;
            subtitle.color = c;
            subtitleFade = null;
        }

        private void SetBars(float k)
        {
            barTop.sizeDelta = barBottom.sizeDelta = new Vector2(0f, barHeight * k);
        }

        /// <summary>Overlay straight to <paramref name="alpha"/> of <paramref name="color"/>.</summary>
        public void SetBlack(float alpha, Color color)
        {
            color.a = alpha;
            overlay.color = color;
            overlay.raycastTarget = false;
        }

        /// <summary>Overlay from one alpha to another over <paramref name="seconds"/>.</summary>
        public IEnumerator Fade(Color color, float from, float to, float seconds)
        {
            for (float t = 0f; t < seconds; t += Time.unscaledDeltaTime)
            {
                SetBlack(Mathf.Lerp(from, to, t / seconds), color);
                yield return null;
            }
            SetBlack(to, color);
        }

        /// <summary>The flash into the flashback: a hard bloom of <paramref name="color"/> that settles to black.</summary>
        public IEnumerator Flash(Color color)
        {
            subtitle.text = "";
            yield return Fade(color, 0f, 1f, 0.12f);
            yield return new WaitForSecondsRealtime(0.35f);
            for (float t = 0f; t < 0.7f; t += Time.unscaledDeltaTime)
            {
                SetBlack(1f, Color.Lerp(color, Color.black, t / 0.7f));
                yield return null;
            }
            SetBlack(1f, Color.black);
            SetBars(0f);
        }

        /// <summary>A caption on black (e.g. THREE YEARS EARLIER), faded in and out.</summary>
        public IEnumerator Caption(string text, float seconds)
        {
            if (caption == null) yield break;
            caption.text = text;
            caption.gameObject.SetActive(true);
            Color c = caption.color;
            float fade = Mathf.Min(0.5f, seconds * 0.3f);
            for (float t = 0f; t < seconds; t += Time.unscaledDeltaTime)
            {
                c.a = Mathf.Clamp01(t / fade) * Mathf.Clamp01((seconds - t) / fade);
                caption.color = c;
                yield return null;
            }
            caption.gameObject.SetActive(false);
        }
    }
}
