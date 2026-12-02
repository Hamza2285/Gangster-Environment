using System;
using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace OpenworldCrime.UI.Menu
{
    /// <summary>
    /// GTA-style loading screen (main menu scene; one per scene, not a Singleton). The artwork is an <see cref="ArtSlideshow"/>
    /// that changes every Slide Interval seconds with a crossfade (each slide keeps its own slow scale). The menu music keeps
    /// playing behind the whole load (moved onto the loading canvas, which survives the scene change) and fades out as the game
    /// appears; a bar / spinner / tip show progress, and the game scene loads asynchronously in the background. The screen stays
    /// at least Min Display Seconds: the bar follows the real progress but is held back by the elapsed time, so it only
    /// reaches 100% at the end. Then it fades to black, the scene activates, and the black overlay survives the scene change
    /// to fade into the game, then removes itself.
    /// </summary>
    [DisallowMultipleComponent]
    public class LoadingScreen : MonoBehaviour
    {
        [Header("References")]
        [Tooltip("Root object of the loading canvas (a scene root: it is kept across the scene change for the fade-in).")]
        [SerializeField] private GameObject root;
        [SerializeField] private CanvasGroup screenGroup;
        [SerializeField] private ArtSlideshow slideshow;
        [SerializeField] private Image progressFill;
        [Tooltip("Small bright head riding the end of the progress line (optional).")]
        [SerializeField] private Image progressGlint;
        [SerializeField] private Text percentText;
        [SerializeField] private RectTransform spinner;
        [SerializeField] private Text tipText;
        [SerializeField] private Image blackFade;
        [SerializeField, TextArea] private string[] tips = new string[0];

        [Header("Loading")]
        [SerializeField] private string gameScene = "Gangstar_Gameplay";
        [Tooltip("The loading screen shows for a random time between these (seconds), and longer while the game scene is still loading.")]
        [SerializeField, Min(0f)] private float minDisplaySeconds = 14f;
        [SerializeField, Min(0f)] private float maxDisplaySeconds = 17f;
        [Tooltip("After the switch, the black holds until the game runs smoothly (this many frames in a row under Smooth Frame " +
                 "Seconds), at most Max Settle Seconds, so the city is not seen still spawning in.")]
        [SerializeField, Min(0)] private int settleFrames = 40;
        [SerializeField, Min(0.01f)] private float smoothFrameSeconds = 0.045f;
        [SerializeField, Min(0f)] private float maxSettleSeconds = 12f;
        [Tooltip("A new artwork every this many seconds.")]
        [SerializeField, Min(0.5f)] private float slideInterval = 3f;
        [SerializeField, Min(0.1f)] private float fadeInSeconds = 0.6f;
        [SerializeField, Min(0.1f)] private float fadeToBlackSeconds = 0.6f;
        [SerializeField, Min(0.1f)] private float gameFadeInSeconds = 1f;
        [SerializeField, Min(0.1f)] private float musicFadeOutSeconds = 1.5f;
        [SerializeField, Min(10f)] private float spinnerSpeed = 220f;
        [Tooltip("Editor only: run the slideshow first and load the scene after it, behind the black. In the editor a play-mode " +
                 "scene load blocks the main thread for its whole duration (it reads through the asset database), so loading during " +
                 "the slideshow would only freeze the artwork. Builds always load in the background while the artwork plays.")]
        [SerializeField] private bool editorLoadAfterSlideshow = true;

        /// <summary>The loading screen fully covers the menu (the menu can stop its video).</summary>
        public event Action OnCovered;
        /// <summary>Frame pacing while the artwork was on screen (from the load start to the fade to black), for tests / tuning.</summary>
        public struct FrameStats
        {
            public int Frames;
            public float Seconds;
            public float LongestFrame;
            public int FramesOver50ms;
            public float SecondsInLongFrames; // time spent in frames longer than 50 ms (visibly stuck)
        }

        public FrameStats LastStats { get; private set; }

        /// <summary>A new artwork started (for tests / analytics). Arg: seconds since the load started.</summary>
        public event Action<float> OnSlideChanged;

        public bool IsLoading { get; private set; }

        /// <summary>The loading screen (or its black) is still over the game scene: the opening cutscene waits for it.</summary>
        public static bool CoversGame { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => CoversGame = false;

        private void Awake()
        {
            if (root == null || screenGroup == null || slideshow == null || !slideshow.IsValid || blackFade == null)
            {
                Debug.LogError($"[{nameof(LoadingScreen)}] References missing on '{name}'.", this);
                enabled = false;
                return;
            }
            root.SetActive(false);
        }

        /// <summary>Shows the loading screen and loads the game. music (optional) is faded out.</summary>
        public void Begin(AudioSource music)
        {
            if (IsLoading || !enabled) return;
            IsLoading = true;
            root.SetActive(true);
            StartCoroutine(LoadRoutine(music));
        }

        private void OnDestroy()
        {
            if (IsLoading) CoversGame = false;
        }

        private IEnumerator LoadRoutine(AudioSource music)
        {
            Time.timeScale = 1f;
            screenGroup.alpha = 0f;
            SetBlack(0f);
            SetProgress(0f);
            slideshow.Begin();
            if (tipText != null && tips.Length > 0) tipText.text = tips[UnityEngine.Random.Range(0, tips.Length)];
            AudioSource carriedMusic = CarryMusic(music);

            float started = Time.unscaledTime;
            float displaySeconds = UnityEngine.Random.Range(minDisplaySeconds, Mathf.Max(minDisplaySeconds, maxDisplaySeconds));
            OnSlideChanged?.Invoke(0f);
            for (float t = 0f; t < fadeInSeconds; t += Time.unscaledDeltaTime)
            {
                screenGroup.alpha = Smooth(t / fadeInSeconds);
                yield return null;
            }
            screenGroup.alpha = 1f;
            OnCovered?.Invoke();

            // The loader gets small time slices while the artwork is on screen (Low = ~2 ms of integration per frame), so the
            // slideshow keeps animating; it goes back to High for the activation, which happens behind the black.
            ThreadPriority priorityBefore = Application.backgroundLoadingPriority;
            bool deferLoad = Application.isEditor && editorLoadAfterSlideshow;
            AsyncOperation op = null;
            if (!deferLoad)
            {
                Application.backgroundLoadingPriority = ThreadPriority.Low;
                op = SceneManager.LoadSceneAsync(gameScene, LoadSceneMode.Single);
                if (op == null)
                {
                    Debug.LogError($"[{nameof(LoadingScreen)}] Scene '{gameScene}' is not in the build settings.", this);
                    Application.backgroundLoadingPriority = priorityBefore;
                    yield break;
                }
                op.allowSceneActivation = false;
            }
            float shown = 0f;
            var stats = new FrameStats();
            float statsStart = Time.realtimeSinceStartup;
            float lastFrame = statsStart;
            float nextSlide = started + slideInterval;
            while (true)
            {
                float elapsed = Time.unscaledTime - started;
                // Editor (load deferred): the artwork plays most of its time first, then the load runs with it still on screen
                // (it freezes there while the editor loads, rather than the screen going black for the whole load).
                if (op == null && deferLoad && elapsed >= displaySeconds * 0.7f)
                {
                    Application.backgroundLoadingPriority = ThreadPriority.High;
                    op = SceneManager.LoadSceneAsync(gameScene, LoadSceneMode.Single);
                    if (op == null)
                    {
                        Debug.LogError($"[{nameof(LoadingScreen)}] Scene '{gameScene}' is not in the build settings.", this);
                        Application.backgroundLoadingPriority = priorityBefore;
                        yield break;
                    }
                    op.allowSceneActivation = false;
                }
                // The bar shows the real load: it never runs ahead of it, never goes back, and waits at the time it has reached.
                float real = op != null ? Mathf.Clamp01(op.progress / 0.9f) : 1f;
                if (deferLoad) real = op != null ? 0.7f + 0.3f * real : 0.7f;
                float wanted = Mathf.Min(real, displaySeconds > 0f ? Mathf.Clamp01(elapsed / displaySeconds) : 1f);
                if (wanted > shown) shown = Mathf.MoveTowards(shown, wanted, Time.unscaledDeltaTime * 0.5f);
                SetProgress(shown);
                float nowReal = Time.realtimeSinceStartup;
                float frame = nowReal - lastFrame;
                lastFrame = nowReal;
                stats.Frames++;
                stats.LongestFrame = Mathf.Max(stats.LongestFrame, frame);
                if (frame > 0.05f) { stats.FramesOver50ms++; stats.SecondsInLongFrames += frame; }
                if (Time.unscaledTime >= nextSlide)
                {
                    // On the 3 s beat; after a hitch (a late change) the next one still waits a while, so two never crowd together.
                    nextSlide = Mathf.Max(nextSlide + slideInterval, Time.unscaledTime + slideInterval * 0.6f);
                    slideshow.Next();
                    OnSlideChanged?.Invoke(elapsed);
                }
                // Done only when the time is up AND the scene is loaded: a slow load keeps the loading screen up longer.
                if (op != null && op.progress >= 0.9f && elapsed >= displaySeconds && shown >= 0.999f) break;
                yield return null;
            }

            stats.Seconds = Time.realtimeSinceStartup - statsStart;
            LastStats = stats;
            for (float t = 0f; t < fadeToBlackSeconds; t += Time.unscaledDeltaTime)
            {
                SetBlack(Smooth(t / fadeToBlackSeconds));
                yield return null;
            }
            SetBlack(1f);
            slideshow.Stop();
            // The activation (the unavoidable main-thread hitch) happens now, behind full black.
            Application.backgroundLoadingPriority = ThreadPriority.High;
            if (op == null)
            {
                op = SceneManager.LoadSceneAsync(gameScene, LoadSceneMode.Single);
                if (op == null)
                {
                    Debug.LogError($"[{nameof(LoadingScreen)}] Scene '{gameScene}' is not in the build settings.", this);
                    Application.backgroundLoadingPriority = priorityBefore;
                    yield break;
                }
            }
            // Keep the black overlay through the scene change, then fade into the game.
            DontDestroyOnLoad(root);
            CoversGame = true;
            op.allowSceneActivation = true;
            while (!op.isDone) yield return null;
            Application.backgroundLoadingPriority = priorityBefore;
            screenGroup.alpha = 0f;
            yield return null;
            yield return null;
            // The new scene spawns its traffic, people and lighting over its first frames: stay black until it runs smoothly.
            float settleStart = Time.realtimeSinceStartup, last = settleStart;
            int smooth = 0;
            while (smooth < settleFrames && Time.realtimeSinceStartup - settleStart < maxSettleSeconds)
            {
                yield return null;
                float now = Time.realtimeSinceStartup;
                smooth = now - last <= smoothFrameSeconds ? smooth + 1 : 0;
                last = now;
            }
            CoversGame = false; // the game may start its opening now, as the black lifts
            Coroutine musicFade = carriedMusic != null ? StartCoroutine(FadeOutMusic(carriedMusic)) : null;
            for (float t = 0f; t < gameFadeInSeconds; t += Time.unscaledDeltaTime)
            {
                SetBlack(1f - Smooth(t / gameFadeInSeconds));
                yield return null;
            }
            SetBlack(0f);
            if (musicFade != null) yield return musicFade;
            Destroy(root);
        }

        private void Update()
        {
            if (!IsLoading) return;
            if (spinner != null) spinner.Rotate(0f, 0f, -spinnerSpeed * Time.unscaledDeltaTime);
            if (progressGlint != null)
            {
                Color c = progressGlint.color;
                c.a = 0.55f + 0.45f * Mathf.Sin(Time.unscaledTime * 6f);
                progressGlint.color = c;
            }
        }

        // The menu music, continued on a source of the loading canvas (kept across the scene change) from the same point, so it
        // plays on through the load; the menu's own source stops. Null when there is no music.
        private AudioSource CarryMusic(AudioSource music)
        {
            if (music == null || music.clip == null) return null;
            var go = new GameObject("Loading Music");
            go.transform.SetParent(root.transform, false);
            var source = go.AddComponent<AudioSource>();
            source.clip = music.clip;
            source.loop = true;
            source.volume = music.volume;
            source.pitch = music.pitch;
            source.outputAudioMixerGroup = music.outputAudioMixerGroup;
            source.spatialBlend = 0f;
            source.priority = 0;
            source.ignoreListenerPause = true;
            float time = music.isPlaying ? music.time : 0f;
            source.Play();
            source.time = Mathf.Min(time, music.clip.length - 0.01f);
            music.Stop();
            return source;
        }

        private IEnumerator FadeOutMusic(AudioSource music)
        {
            float from = music.volume;
            for (float t = 0f; t < musicFadeOutSeconds && music != null; t += Time.unscaledDeltaTime)
            {
                music.volume = from * (1f - Smooth(t / musicFadeOutSeconds));
                yield return null;
            }
            if (music != null) music.Stop();
        }

        private void SetProgress(float value)
        {
            if (progressFill != null)
            {
                progressFill.fillAmount = value;
                if (progressGlint != null)
                {
                    var bar = (RectTransform)progressFill.rectTransform.parent;
                    progressGlint.rectTransform.anchoredPosition = new Vector2(bar.rect.width * value, 0f);
                }
            }
            if (percentText != null) percentText.text = Mathf.RoundToInt(value * 100f) + "%";
        }

        private void SetBlack(float alpha)
        {
            Color c = blackFade.color;
            c.a = alpha;
            blackFade.color = c;
            blackFade.raycastTarget = alpha > 0.01f;
        }

        private static float Smooth(float t) => 0.5f - 0.5f * Mathf.Cos(Mathf.Clamp01(t) * Mathf.PI);
    }
}
