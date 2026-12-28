using System;
using System.Collections;
using System.Collections.Generic;
using OpenworldCrime.UI.Menu;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace OpenworldCrime.Story
{
    /// <summary>
    /// Plays one <see cref="StoryScene"/> in an interrogation-room scene (scene-level controller under ///Manager///, not a
    /// Singleton): cuts the camera from shot to shot, fires each shot's cues at the room's actors and props, raises the
    /// line events the <see cref="StoryCutsceneView"/> shows, and at the end flashes out, saves the story progress and hands
    /// over to the loading screen for the next scene. The view's SKIP / tap call <see cref="Skip"/> / <see cref="Advance"/>.
    /// </summary>
    [DisallowMultipleComponent]
    public class StoryDirector : MonoBehaviour
    {
        [Header("Story")]
        [Tooltip("The story scene played here. When the story config's next chapter plays in this room, that one wins.")]
        [SerializeField] private StoryScene storyScene;

        [Header("Room")]
        [SerializeField] private Camera storyCamera;
        [Tooltip("Parent of the camera set-ups; each child's name is a camera anchor id (Wide, OTS_Jason, ...).")]
        [SerializeField] private Transform cameraAnchors;
        [Tooltip("Parent of the marks actors and props go to; each child's name is an anchor id.")]
        [SerializeField] private Transform stageAnchors;
        [SerializeField] private StoryCueTarget[] cast = new StoryCueTarget[0];
        [SerializeField] private AudioSource voiceSource;
        [Tooltip("Plays cue sounds of targets without their own source.")]
        [SerializeField] private AudioSource soundSource;

        [Header("UI / leaving")]
        [SerializeField] private StoryCutsceneView view;
        [Tooltip("Loading screen that takes the game to the story scene's Next Scene.")]
        [SerializeField] private LoadingScreen loadingScreen;
        [Tooltip("Taps are ignored this long after a cut (so one tap never skips two lines).")]
        [SerializeField, Min(0f)] private float minShotSeconds = 0.45f;

        [Header("Testing (editor only)")]
        [Tooltip("Editor only: start at this shot (earlier shots' cues are applied instantly). 0 = from the top.")]
        [SerializeField, Min(0)] private int editorStartShot;

        /// <summary>A line starts: speaker, text.</summary>
        public event Action<string, string> OnLineStarted;
        public event Action OnLineCleared;
        /// <summary>The scene starts playing (the bars come in).</summary>
        public event Action OnSceneStarted;
        /// <summary>The last shot is over (skipped or not); the flash follows.</summary>
        public event Action OnSceneFinished;

        public bool IsPlaying { get; private set; }
        public int ShotIndex { get; private set; } = -1;
        public StoryScene Scene => storyScene;
        /// <summary>Plays the shots' recorded lines (the lip sync follows it). Null when the room has none.</summary>
        public AudioSource VoiceSource => voiceSource;
        /// <summary>The actors and props of the room.</summary>
        public IReadOnlyList<StoryCueTarget> Cast => cast;

        private readonly Dictionary<string, Transform> anchors = new Dictionary<string, Transform>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, StoryCueTarget> targets = new Dictionary<string, StoryCueTarget>(StringComparer.OrdinalIgnoreCase);
        private readonly List<StoryCue> pending = new List<StoryCue>();
        private bool skipRequested, advanceRequested;
        private float shotStarted;
        private Coroutine playRoutine;

        private void Awake()
        {
            if (storyCamera == null || cameraAnchors == null || view == null)
            {
                Debug.LogError($"[{nameof(StoryDirector)}] References missing on '{name}'.", this);
                enabled = false;
                return;
            }
            var config = StoryConfig.Load();
            StoryScene next = config != null ? config.NextChapter : null;
            if (next != null && next.roomScene == gameObject.scene.name) storyScene = next;
            if (storyScene == null)
            {
                Debug.LogError($"[{nameof(StoryDirector)}] No story scene to play on '{name}'.", this);
                enabled = false;
                return;
            }
            foreach (Transform t in cameraAnchors) anchors[t.name] = t;
            if (stageAnchors != null) foreach (Transform t in stageAnchors) anchors[t.name] = t;
            foreach (var target in cast)
            {
                if (target == null || string.IsNullOrEmpty(target.Id)) continue;
                if (targets.ContainsKey(target.Id)) Debug.LogWarning($"[{nameof(StoryDirector)}] Two cast members called '{target.Id}'.", this);
                targets[target.Id] = target;
            }
        }

        private void Start()
        {
            if (!enabled) return;
            Time.timeScale = 1f;
            playRoutine = StartCoroutine(Play());
        }

        /// <summary>SKIP: straight to the flash and the next scene.</summary>
        public void Skip()
        {
            if (IsPlaying) skipRequested = true;
        }

        /// <summary>Tap: ends the current line early.</summary>
        public void Advance()
        {
            if (IsPlaying && ShotIndex >= 0 && Time.unscaledTime - shotStarted >= minShotSeconds) advanceRequested = true;
        }

        /// <summary>An anchor, a cast member's focus point, or "Id/hand" for an actor's right hand. Null (with a warning) if unknown.</summary>
        public Transform Resolve(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            if (anchors.TryGetValue(id, out Transform anchor)) return anchor;
            int slash = id.IndexOf('/');
            string name = slash >= 0 ? id.Substring(0, slash) : id;
            if (targets.TryGetValue(name, out StoryCueTarget target))
            {
                if (slash < 0) return target.FocusPoint;
                if (target is StoryActor actor && id.EndsWith("/hand", StringComparison.OrdinalIgnoreCase)) return actor.RightHand;
            }
            Debug.LogWarning($"[{nameof(StoryDirector)}] Unknown anchor '{id}'.", this);
            return null;
        }

        private IEnumerator Play()
        {
            view.SetBlack(1f, Color.black);
            foreach (var cue in storyScene.setup) Fire(cue);
            int first = Application.isEditor ? Mathf.Min(editorStartShot, Mathf.Max(0, storyScene.shots.Count - 1)) : 0;
            for (int i = 0; i < first; i++)
            {
                pending.Clear();
                pending.AddRange(storyScene.shots[i].cues);
                pending.Sort((a, b) => a.delay.CompareTo(b.delay));
                foreach (var cue in pending) Fire(cue);
                foreach (var target in cast) if (target != null) target.Settle();
            }
            pending.Clear();
            foreach (var target in cast) if (target != null) target.Settle();
            // Arriving from the menu, the loading screen stays over the room until it runs smoothly.
            while (LoadingScreen.CoversGame) yield return null;

            IsPlaying = true;
            OnSceneStarted?.Invoke();
            if (storyScene.shots.Count > 0) CutTo(storyScene.shots[first], 0f, 0f);
            StartCoroutine(view.Fade(Color.black, 1f, 0f, storyScene.fadeInSeconds));

            for (int i = first; i < storyScene.shots.Count && !skipRequested; i++)
                yield return PlayShot(i);

            IsPlaying = false;
            OnLineCleared?.Invoke();
            if (voiceSource != null) voiceSource.Stop();
            foreach (var target in cast) if (target != null) target.Settle();
            OnSceneFinished?.Invoke();

            var config = StoryConfig.Load();
            int chapter = config != null ? config.IndexOf(storyScene) : -1;
            if (chapter >= 0) StoryProgress.CompleteChapter(chapter);

            yield return view.Flash(storyScene.flashColor);
            if (!string.IsNullOrEmpty(storyScene.endCaption)) yield return view.Caption(storyScene.endCaption, storyScene.endCaptionSeconds);
            Leave();
        }

        private IEnumerator PlayShot(int index)
        {
            StoryShot shot = storyScene.shots[index];
            ShotIndex = index;
            shotStarted = Time.unscaledTime;
            advanceRequested = false;
            float seconds = storyScene.ShotSeconds(shot);

            pending.Clear();
            pending.AddRange(shot.cues);
            pending.Sort((a, b) => a.delay.CompareTo(b.delay));

            if (shot.HasLine) OnLineStarted?.Invoke(shot.speaker, shot.line);
            else OnLineCleared?.Invoke();
            if (voiceSource != null)
            {
                voiceSource.Stop();
                if (shot.voice != null) { voiceSource.clip = shot.voice; voiceSource.Play(); }
            }

            float t = 0f;
            while (t < seconds && !skipRequested && !advanceRequested)
            {
                while (pending.Count > 0 && pending[0].delay <= t) { Fire(pending[0]); pending.RemoveAt(0); }
                CutTo(shot, Mathf.Clamp01(t / seconds), t);
                yield return null;
                t += Time.deltaTime;
            }
            // Cut short: what was still to happen in this shot happens now (and lands), so the next shot starts from the
            // right state.
            if (!skipRequested)
            {
                foreach (var cue in pending) Fire(cue);
                if (advanceRequested) foreach (var target in cast) if (target != null) target.Settle();
            }
            pending.Clear();
        }

        private void Fire(StoryCue cue)
        {
            if (!targets.TryGetValue(cue.target, out StoryCueTarget target))
            {
                Debug.LogWarning($"[{nameof(StoryDirector)}] Cue for unknown cast member '{cue.target}'.", this);
                return;
            }
            target.Handle(cue, this);
            if (cue.sound != null)
            {
                AudioSource source = target.SoundSource != null ? target.SoundSource : soundSource;
                if (source != null) source.PlayOneShot(cue.sound, cue.soundVolume);
            }
        }

        // Camera at progress k (0..1) of the shot; seconds drives the handheld drift.
        private void CutTo(StoryShot shot, float k, float seconds)
        {
            if (!anchors.TryGetValue(shot.cameraAnchor, out Transform from))
            {
                if (k == 0f) Debug.LogWarning($"[{nameof(StoryDirector)}] Unknown camera anchor '{shot.cameraAnchor}'.", this);
                return;
            }
            float e = k * k * (3f - 2f * k);
            Vector3 position = from.position;
            Quaternion rotation = from.rotation;
            if (!string.IsNullOrEmpty(shot.cameraAnchorEnd) && anchors.TryGetValue(shot.cameraAnchorEnd, out Transform to))
            {
                position = Vector3.Lerp(from.position, to.position, e);
                rotation = Quaternion.Slerp(from.rotation, to.rotation, e);
            }
            position += rotation * Vector3.forward * (shot.pushIn * e);
            if (shot.handheld > 0f)
            {
                float s = seconds * 0.35f;
                float a = shot.handheld;
                rotation *= Quaternion.Euler((Mathf.PerlinNoise(s, 1.3f) - 0.5f) * 1.2f * a,
                                             (Mathf.PerlinNoise(2.7f, s) - 0.5f) * 1.6f * a,
                                             (Mathf.PerlinNoise(s, 5.1f) - 0.5f) * 0.6f * a);
                position += rotation * new Vector3(Mathf.PerlinNoise(s * 0.7f, 8.4f) - 0.5f, Mathf.PerlinNoise(9.9f, s * 0.7f) - 0.5f, 0f) * (0.02f * a);
            }
            storyCamera.transform.SetPositionAndRotation(position, rotation);
            float fovEnd = shot.fieldOfViewEnd > 0f ? shot.fieldOfViewEnd : shot.fieldOfView;
            storyCamera.fieldOfView = Mathf.Lerp(shot.fieldOfView, fovEnd, e);
        }

        private void Leave()
        {
            string next = storyScene.nextScene;
            // The room's voices, sounds and music go with the cutscene: they kept playing over the loading screen. The lines'
            // player stops too, so no voice line can start under it.
            if (leaving) return;
            leaving = true;
            if (playRoutine != null) StopCoroutine(playRoutine);
            playRoutine = null;
            StartCoroutine(FadeOutRoomAudio(0.4f));
            if (loadingScreen != null && LoadingScreenRoute.SetTarget(loadingScreen, next))
            {
                loadingScreen.Begin(null);
                return;
            }
            if (Application.CanStreamedLevelBeLoaded(next)) SceneManager.LoadScene(next);
            else Debug.LogError($"[{nameof(StoryDirector)}] Next scene '{next}' is not in the build settings.", this);
        }

        private bool leaving;

        private IEnumerator FadeOutRoomAudio(float seconds)
        {
            var sources = new List<AudioSource>();
            var volumes = new List<float>();
            foreach (var source in FindObjectsByType<AudioSource>(FindObjectsSortMode.None))
            {
                if (source == null || source.gameObject.scene != gameObject.scene || !source.isPlaying) continue;
                if (loadingScreen != null && source.transform.IsChildOf(loadingScreen.transform)) continue;
                sources.Add(source);
                volumes.Add(source.volume);
            }
            for (float t = 0f; t < seconds; t += Time.unscaledDeltaTime)
            {
                float k = 1f - t / seconds;
                for (int i = 0; i < sources.Count; i++) if (sources[i] != null) sources[i].volume = volumes[i] * k;
                yield return null;
            }
            for (int i = 0; i < sources.Count; i++)
                if (sources[i] != null) { sources[i].Stop(); sources[i].volume = volumes[i]; sources[i].enabled = false; }
        }

        private void OnDisable()
        {
            if (playRoutine != null) StopCoroutine(playRoutine);
            playRoutine = null;
            IsPlaying = false;
        }
    }
}
