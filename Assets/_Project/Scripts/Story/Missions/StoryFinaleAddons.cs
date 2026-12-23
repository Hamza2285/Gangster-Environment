using OpenworldCrime.Player;
using OpenworldCrime.Shops;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace OpenworldCrime.Story.Missions
{
    /// <summary>
    /// Adds the later story chapters and the shops they open to the gameplay scene at run time (the scene is shared and is not
    /// re-saved), the same way <see cref="OpenworldCrime.Gameplay.GameplayRuntimeAddons"/> adds Chapters 2-4: one "Story Finale
    /// Addons" object under ///Manager/// holding, from Resources, the Chapter 5 mission (<see cref="ShowroomRaceMission"/>),
    /// the Chapter 6 mission (<see cref="BetrayalMission"/>) and the showroom's sales desk (<see cref="ShowroomDealer"/>).
    /// The locks of the car showroom and the garages are Hamza's <c>ShopStoryLock</c>; Chapter 5 opens them. Placing any of these in the scene by hand makes this skip it.
    /// </summary>
    public static class StoryFinaleAddons
    {
        private const string ManagerRootName = "///Manager///";
        private const string HostName = "Story Finale Addons";

        private static readonly string[] ManagerPrefabs = { ShowroomRaceMission.ResourcePath, BetrayalMission.ResourcePath, ShowroomDealer.PrefabResource };

        private static bool hooked;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => hooked = false;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Install()
        {
            if (!hooked)
            {
                SceneManager.sceneLoaded += HandleSceneLoaded;
                hooked = true;
            }
            TryInstall(SceneManager.GetActiveScene());
        }

        private static void HandleSceneLoaded(Scene scene, LoadSceneMode mode) => TryInstall(scene);

        private static void TryInstall(Scene scene)
        {
            if (!scene.IsValid() || !scene.isLoaded || !HasPlayer(scene)) return;
            GameObject manager = null;
            foreach (GameObject root in scene.GetRootGameObjects())
                if (root.name == ManagerRootName) { manager = root; break; }
            if (manager != null && manager.transform.Find(HostName) != null) return;

            var host = new GameObject(HostName);
            SceneManager.MoveGameObjectToScene(host, scene);
            if (manager != null) host.transform.SetParent(manager.transform, false);
            else Debug.LogWarning($"[{nameof(StoryFinaleAddons)}] No '{ManagerRootName}' in '{scene.name}': '{HostName}' is at the scene root.");

            if (Object.FindFirstObjectByType<ShowroomRaceMission>(FindObjectsInactive.Include) == null) Add(ManagerPrefabs[0], host.transform, "Chapter 5");
            if (Object.FindFirstObjectByType<BetrayalMission>(FindObjectsInactive.Include) == null) Add(ManagerPrefabs[1], host.transform, "Chapter 6");
            if (Object.FindFirstObjectByType<ShowroomDealer>(FindObjectsInactive.Include) == null) Add(ManagerPrefabs[2], host.transform, "the showroom sales desk");
            // Mia's ride to the night club (no prefab: its settings are in code).
            if (Object.FindFirstObjectByType<MiaClubMission>(FindObjectsInactive.Include) == null) host.AddComponent<MiaClubMission>();
            // After Mia's first call: eat at a food cart (before the boat mission).
            if (Object.FindFirstObjectByType<FirstMealStep>(FindObjectsInactive.Include) == null) host.AddComponent<FirstMealStep>();
            // Helicopters, rooftop helipads and parachutes: shut until the last mission is passed.
            if (Object.FindFirstObjectByType<AirUnlock>(FindObjectsInactive.Include) == null) host.AddComponent<AirUnlock>();
            // Mia's "M" marker (rides with her), opened in Chapter 3.
            if (Object.FindFirstObjectByType<MiaMissionMarker>(FindObjectsInactive.Include) == null) Add(MiaMissionMarker.ResourcePath, host.transform, "Mia's marker");
        }

        private static GameObject Add(string resourcePath, Transform parent, string label)
        {
            var prefab = Resources.Load<GameObject>(resourcePath);
            if (prefab == null)
            {
                Debug.LogWarning($"[{nameof(StoryFinaleAddons)}] No '{resourcePath}' in Resources: {label} is not installed.");
                return null;
            }
            GameObject instance = parent != null ? Object.Instantiate(prefab, parent, false) : Object.Instantiate(prefab);
            instance.name = prefab.name;
            return instance;
        }

        private static bool HasPlayer(Scene scene)
        {
            foreach (PlayerVehicleInteraction p in Object.FindObjectsByType<PlayerVehicleInteraction>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (p.gameObject.scene == scene) return true;
            return false;
        }
    }
}
