using OpenworldCrime.UI;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace OpenworldCrime.Interiors
{
    /// <summary>
    /// Puts the night club on the minimap and the full map once the story has opened it. The maps hide every place until it is
    /// marked as opened (GameMapUI.ShowPlaceIcons); ShopStoryLock marks the shops' MapIcon, but the club's door has a
    /// <see cref="MapBlip"/>, which nothing marked. Starts by itself; runs only on a scene load and when a shop opens or shuts.
    /// </summary>
    public static class ClubMapMarker
    {
        // Before the first scene, and after ShopStoryLock cleared its event (SubsystemRegistration).
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Hook()
        {
            ShopStoryLock.OnUnlocked -= Apply;
            ShopStoryLock.OnUnlocked += Apply;
            SceneManager.sceneLoaded -= HandleSceneLoaded;
            SceneManager.sceneLoaded += HandleSceneLoaded;
        }

        private static void HandleSceneLoaded(Scene scene, LoadSceneMode mode) => Apply();

        private static void Apply()
        {
            bool open = ShopStoryLock.IsOpen(ShopStoryLock.Kind.Club);
            foreach (ShopEntrance door in Object.FindObjectsByType<ShopEntrance>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (door.InteriorSceneName != ShopStoryLock.ClubScene) continue;
                foreach (MapBlip blip in door.GetComponentsInChildren<MapBlip>(true)) blip.StoryUnlocked = open;
            }
        }
    }
}
