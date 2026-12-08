using System.Reflection;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace OpenworldCrime.UI.Menu
{
    /// <summary>
    /// Keeps the loading artwork on screen until the game is ready, instead of a long black screen.
    /// <see cref="LoadingScreen"/> (Hamza's) fades to black before the scene switch and stays black through the switch and the
    /// new scene's settling frames (its <see cref="LoadingScreen.CoversGame"/> time, up to its Max Settle Seconds), then fades
    /// the black away over Game Fade In Seconds. Without changing that script, this puts its black overlay underneath the
    /// artwork (it still fades exactly as before, just unseen while the artwork covers it) and keeps the artwork fully shown
    /// while the game is still covered; when the game is ready the artwork fades out over Art Fade Seconds, through the
    /// lifting black, into the game. So the only black is a short dip inside that last second.
    /// Added at run time to every LoadingScreen (menu route and the story route's StoryLoadingScreen) by <see cref="Install"/>.
    /// LateUpdate only does work while a load is running.
    /// </summary>
    [DisallowMultipleComponent]
    public class LoadingScreenArtHold : MonoBehaviour
    {
        [Tooltip("Seconds the artwork takes to fade out once the game is ready (the black under it lifts at the same time).")]
        [SerializeField, Min(0.05f)] private float artFadeSeconds = 0.45f;

        private static readonly FieldInfo ScreenGroupField = typeof(LoadingScreen).GetField("screenGroup", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo BlackFadeField = typeof(LoadingScreen).GetField("blackFade", BindingFlags.Instance | BindingFlags.NonPublic);

        private LoadingScreen screen;
        private CanvasGroup screenGroup;
        private bool coveredGame;
        private float fadeStarted = -1f;

        private void Awake()
        {
            screen = GetComponent<LoadingScreen>();
            screenGroup = screen != null && ScreenGroupField != null ? ScreenGroupField.GetValue(screen) as CanvasGroup : null;
            Image black = screen != null && BlackFadeField != null ? BlackFadeField.GetValue(screen) as Image : null;
            if (screenGroup == null || black == null)
            {
                Debug.LogWarning($"[{nameof(LoadingScreenArtHold)}] LoadingScreen fields 'screenGroup' / 'blackFade' not found on '{name}': " +
                                 "the loading screen keeps its own fade.", this);
                enabled = false;
                return;
            }
            Transform art = screenGroup.transform;
            if (black.transform.parent != art.parent)
            {
                Debug.LogWarning($"[{nameof(LoadingScreenArtHold)}] The black fade is not beside the artwork on '{name}': the loading screen keeps its own fade.", this);
                enabled = false;
                return;
            }
            // Drawn before (under) the artwork.
            if (black.transform.GetSiblingIndex() > art.GetSiblingIndex()) black.transform.SetSiblingIndex(art.GetSiblingIndex());
        }

        private void LateUpdate()
        {
            if (screen == null || !screen.IsLoading) return;
            // Runs after LoadingScreen's coroutine each frame, so its "artwork off" right after the switch never reaches the screen.
            if (LoadingScreen.CoversGame)
            {
                coveredGame = true;
                screenGroup.alpha = 1f;
                return;
            }
            if (!coveredGame) return; // still before the switch: LoadingScreen's own fade-in
            if (fadeStarted < 0f) fadeStarted = Time.unscaledTime;
            float k = Mathf.Clamp01((Time.unscaledTime - fadeStarted) / artFadeSeconds);
            screenGroup.alpha = 1f - (0.5f - 0.5f * Mathf.Cos(k * Mathf.PI));
        }

        // ------------------------------------------------------------------ install

        private static bool hooked;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => hooked = false;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Install()
        {
            if (!hooked)
            {
                SceneManager.sceneLoaded += (scene, mode) => AttachAll();
                hooked = true;
            }
            AttachAll();
        }

        // Every loading screen in the loaded scenes (the menu's and the prologue's); a one-time search per scene load.
        private static void AttachAll()
        {
            foreach (LoadingScreen s in FindObjectsByType<LoadingScreen>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (s.GetComponent<LoadingScreenArtHold>() == null) s.gameObject.AddComponent<LoadingScreenArtHold>();
        }
    }
}
