using OpenworldCrime.UI.Menu;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace OpenworldCrime.Story
{
    /// <summary>
    /// Slots the prologue into the existing start flow without touching the menu: when the main menu scene loads and the
    /// prologue is due (<see cref="StoryConfig.IsPrologueDue"/>), the menu's loading screen is pointed at the prologue's room
    /// scene instead of the city. ENTER GAME then goes Menu -> loading screen -> interrogation room; the room's director
    /// sends the game on to the city through its own loading screen. When the prologue is not due nothing changes.
    /// </summary>
    public static class StoryLaunchRouter
    {
        private const string MenuScene = "MainMenu";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Install()
        {
            SceneManager.sceneLoaded -= HandleSceneLoaded;
            SceneManager.sceneLoaded += HandleSceneLoaded;
        }

        private static void HandleSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (scene.name == MenuScene) Route(scene);
        }

        /// <summary>Points the menu's loading screen at the prologue when that is due (again after NEW GAME cleared the story).</summary>
        public static void Route(Scene scene)
        {
            var config = StoryConfig.Load();
            if (config == null || !config.IsPrologueDue) return;
            string room = config.Chapters[0].roomScene;

            // One look-up per menu load (the menu is not ours to wire); the loading canvas starts inactive.
            LoadingScreen screen = null;
            foreach (var root in scene.GetRootGameObjects())
            {
                screen = root.GetComponentInChildren<LoadingScreen>(true);
                if (screen != null) break;
            }
            if (screen == null)
            {
                Debug.LogWarning($"[{nameof(StoryLaunchRouter)}] No LoadingScreen in '{MenuScene}': the prologue is skipped.");
                return;
            }
            if (LoadingScreenRoute.SetTarget(screen, room))
                Debug.Log($"[{nameof(StoryLaunchRouter)}] New story: ENTER GAME plays the prologue ('{room}') first.");
        }
    }
}
