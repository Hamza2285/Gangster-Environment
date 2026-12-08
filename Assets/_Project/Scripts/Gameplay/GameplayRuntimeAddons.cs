using OpenworldCrime.Interiors;
using OpenworldCrime.Player;
using OpenworldCrime.UI;
using OpenworldCrime.Vehicles;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace OpenworldCrime.Gameplay
{
    /// <summary>
    /// Adds our gameplay-scene components that are not saved in the scene (the scene is shared and cannot be re-saved for
    /// now), as soon as the scene with the playable characters has loaded: one "Runtime Addons" object under ///Manager///
    /// with <see cref="SeatedDriverLook"/> (the car / helicopter / plane driver looks like the character driving),
    /// <see cref="PhoneContactSwap"/> (the phone lists the other character) and <see cref="RooftopStreetDoorRelocator"/>
    /// (parachute towers' street doors on the road side). It also puts the "Touch Controls" canvas back at the scene root when it
    /// was left under a switched-off object (it sits under the disabled "Directional Light" in the saved scene, which hid the
    /// on-foot stick, the vehicle exit button and the helicopter / plane controls), and gives each playable character a
    /// <see cref="RagdollGetUpGuard"/> (gets up after a ragdoll even when Invector's end-of-frame check does not come back).
    /// Placing these components in the scene by hand later makes this skip them (it only adds what is missing).
    /// </summary>
    public static class GameplayRuntimeAddons
    {
        private const string ManagerRootName = "///Manager///";
        private const string HostName = "Runtime Addons";
        private const string TouchControlsName = "Touch Controls";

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

            Transform existing = manager != null ? manager.transform.Find(HostName) : null;
            if (existing == null)
            {
                var host = new GameObject(HostName);
                SceneManager.MoveGameObjectToScene(host, scene);
                if (manager != null) host.transform.SetParent(manager.transform, false);
                AddIfMissing<SeatedDriverLook>(host);
                AddIfMissing<PhoneContactSwap>(host);
                AddIfMissing<RooftopStreetDoorRelocator>(host);
            }
            ShowTouchControls(scene);
            AddGetUpGuards(scene);
        }

        // Every playable character (one per PlayerVehicleInteraction) with an Invector ragdoll gets the get-up guard.
        private static void AddGetUpGuards(Scene scene)
        {
            foreach (PlayerVehicleInteraction p in Object.FindObjectsByType<PlayerVehicleInteraction>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (p.gameObject.scene != scene || p.GetComponent<Invector.vCharacterController.vRagdoll>() == null) continue;
                if (p.GetComponent<RagdollGetUpGuard>() == null) p.gameObject.AddComponent<RagdollGetUpGuard>();
            }
        }

        private static bool HasPlayer(Scene scene)
        {
            foreach (PlayerVehicleInteraction p in Object.FindObjectsByType<PlayerVehicleInteraction>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (p.gameObject.scene == scene) return true;
            return false;
        }

        // One per scene: skipped when the scene already has the component (e.g. placed under ///Manager/// by hand).
        private static void AddIfMissing<T>(GameObject host) where T : Component
        {
            foreach (T existing in Object.FindObjectsByType<T>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (existing.gameObject.scene == host.scene) return;
            host.AddComponent<T>();
        }

        private static void ShowTouchControls(Scene scene)
        {
            foreach (Canvas canvas in Object.FindObjectsByType<Canvas>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (canvas.name != TouchControlsName || canvas.gameObject.scene != scene || !canvas.gameObject.activeSelf) continue;
                Transform parent = canvas.transform.parent;
                if (parent == null || parent.gameObject.activeInHierarchy) continue;
                Debug.LogWarning($"[{nameof(GameplayRuntimeAddons)}] '{TouchControlsName}' is under the switched-off '{parent.name}' in the scene; " +
                                 "moved to the scene root for this session. Move it back to the root in the scene to make this permanent.");
                canvas.transform.SetParent(null, false);
            }
        }
    }
}
