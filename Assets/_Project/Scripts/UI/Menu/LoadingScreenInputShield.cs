using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace OpenworldCrime.UI.Menu
{
    /// <summary>
    /// Keeps the game's UI off the loading screen. The loading canvas draws at order 100, but the game scene's own canvases
    /// (touch controls, HUD, map, phone, shops...) go up to 1000, so once the game scene had loaded behind the artwork its
    /// buttons drew on top of it and took taps. While a load runs this lifts the loading canvas above every other canvas and
    /// lays an invisible full-screen blocker over it, so nothing underneath can be seen or pressed (all the game's touch
    /// controls and buttons go through the EventSystem). The blocker goes once the artwork has faded into the game.
    /// Added at run time to every LoadingScreen (the menu's and the story route's StoryLoadingScreen) by <see cref="Install"/>.
    /// </summary>
    [DisallowMultipleComponent]
    public class LoadingScreenInputShield : MonoBehaviour
    {
        // Above every canvas the game builds (the highest is 1000).
        private const int ShieldSortingOrder = 30000;
        // A little longer than LoadingScreenArtHold's artwork fade, so input comes back as the game is fully shown.
        private const float ReleaseAfterSeconds = 0.5f;

        private LoadingScreen screen;
        private Canvas canvas;
        private GameObject blocker;
        private bool coveredGame;
        private float uncoveredAt = -1f;

        private void Awake()
        {
            screen = GetComponent<LoadingScreen>();
            canvas = GetComponentInParent<Canvas>(true);
            if (canvas != null) canvas = canvas.rootCanvas;
            if (screen == null || canvas == null) enabled = false;
        }

        private void LateUpdate()
        {
            if (!screen.IsLoading) return;
            if (blocker == null && uncoveredAt < 0f) Raise();

            if (LoadingScreen.CoversGame) { coveredGame = true; return; }
            if (!coveredGame || blocker == null) return;   // still in the menu: keep blocking
            if (uncoveredAt < 0f) uncoveredAt = Time.unscaledTime;
            if (Time.unscaledTime - uncoveredAt >= ReleaseAfterSeconds)
            {
                Destroy(blocker);
                blocker = null;
            }
        }

        private void Raise()
        {
            canvas.sortingOrder = ShieldSortingOrder;
            blocker = new GameObject("Input Blocker", typeof(RectTransform), typeof(Image));
            var rect = (RectTransform)blocker.transform;
            rect.SetParent(canvas.transform, false);
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            rect.SetAsLastSibling();
            var image = blocker.GetComponent<Image>();
            image.color = Color.clear;
            image.raycastTarget = true;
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

        private static void AttachAll()
        {
            foreach (LoadingScreen s in FindObjectsByType<LoadingScreen>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (s.GetComponent<LoadingScreenInputShield>() == null) s.gameObject.AddComponent<LoadingScreenInputShield>();
        }
    }
}
