using OpenworldCrime.Environment;
using OpenworldCrime.Interiors;
using OpenworldCrime.Controls;
using OpenworldCrime.Player;
using OpenworldCrime.Story.Missions;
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
    /// (parachute towers' street doors on the road side) and <see cref="RoadBlockerClearance"/> (stray invisible colliders off
    /// the airport causeway). It also fills the plane's touch controls from the Plane Touch Layout prefab, puts the "Touch Controls" canvas back at the scene root when it
    /// was left under a switched-off object (it sits under the disabled "Directional Light" in the saved scene, which hid the
    /// on-foot stick, the vehicle exit button and the helicopter / plane controls), and gives each playable character a
    /// <see cref="RagdollGetUpGuard"/> (gets up after a ragdoll even when Invector's end-of-frame check does not come back), the story
    /// missions (Chapter 2 / 3 / 4, from Resources), the PRO / SIMPLE car handling buttons (<see cref="DriveStyleSwitch"/>), the drunk system (<see cref="DrunkManager"/> and its effects, from Resources) and a
    /// <see cref="GunShopStoryLock"/> on every gun shop door (shut until Chapter 3). Before all of that each playable character
    /// gets the model its <see cref="PlayerModelProfile"/> names (Resources/Characters/PlayerModels) via
    /// <see cref="PlayerModelReplacement"/>.
    /// Placing these components in the scene by hand later makes this skip them (it only adds what is missing).
    /// </summary>
    public static class GameplayRuntimeAddons
    {
        private const string ManagerRootName = "///Manager///";
        private const string HostName = "Runtime Addons";
        private const string TouchControlsName = "Touch Controls";
        private const string RccControlsName = "RCC Mobile Controls";
        private const string VehicleControlsName = "VehicleControls";
        private const string DrunkSystemResource = "Gameplay/DrunkSystem";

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
            InstallPlayerModels(scene);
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
                AddIfMissing<RoadBlockerClearance>(host);
                InstallBoatHud(scene, host);
                InstallStoryMissions(scene, host);
                InstallDrunkSystem(host);
            }
            ShowTouchControls(scene);
            InstallDriveStyleSwitch(scene);
            GunShopStoryLock.Install(scene);
            InstallPlaneTouchLayout(scene);
            AddGetUpGuards(scene);
        }

        // PRO / SIMPLE car handling buttons, on the in-vehicle touch controls (shown in mobile mode while driving).
        private static void InstallDriveStyleSwitch(Scene scene)
        {
            if (Object.FindFirstObjectByType<DriveStyleSwitch>(FindObjectsInactive.Include) != null) return;
            Transform vehicleControls = null;
            foreach (Canvas c in Object.FindObjectsByType<Canvas>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (c.name == TouchControlsName && c.gameObject.scene == scene) { vehicleControls = c.transform.Find(VehicleControlsName); break; }
            var prefab = Resources.Load<GameObject>(DriveStyleSwitch.PrefabResource);
            if (prefab == null || vehicleControls == null)
            {
                Debug.LogWarning($"[{nameof(GameplayRuntimeAddons)}] Drive style switch not installed (prefab: {prefab != null}, '{VehicleControlsName}': {vehicleControls != null}).");
                return;
            }
            GameObject instance = Object.Instantiate(prefab, vehicleControls, false);
            instance.name = prefab.name;
        }

        // The scene's plane controls (stick + THR + / THR -) are replaced by the Plane Touch Layout prefab (GLIDE / TURN / THRUST /
        // BRAKE with labels, PITCH stick). Skipped once the scene's plane controls hold the prefab.
        private static void InstallPlaneTouchLayout(Scene scene)
        {
            foreach (PlaneHudView view in Object.FindObjectsByType<PlaneHudView>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                GameObject controls = view.TouchControls;
                if (view.gameObject.scene != scene || controls == null || controls.transform.Find(PlaneHudView.TouchLayoutName) != null) continue;
                var prefab = Resources.Load<GameObject>(PlaneHudView.TouchLayoutResource);
                if (prefab == null)
                {
                    Debug.LogWarning($"[{nameof(GameplayRuntimeAddons)}] No '{PlaneHudView.TouchLayoutResource}' prefab in Resources; the plane keeps its old touch controls.");
                    return;
                }
                for (int i = controls.transform.childCount - 1; i >= 0; i--) Object.Destroy(controls.transform.GetChild(i).gameObject);
                GameObject layout = Object.Instantiate(prefab, controls.transform, false);
                layout.name = PlaneHudView.TouchLayoutName;
            }
        }

        // The boat's touch layout (on the touch controls canvas, hidden until a boat is driven) and the view that shows it.
        private static void InstallBoatHud(Scene scene, GameObject host)
        {
            if (Object.FindFirstObjectByType<BoatHudView>(FindObjectsInactive.Include) != null) return;
            var prefab = Resources.Load<GameObject>(BoatHudView.TouchLayoutResource);
            Canvas canvas = null;
            foreach (Canvas c in Object.FindObjectsByType<Canvas>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (c.name == TouchControlsName && c.gameObject.scene == scene) { canvas = c; break; }
            GameObject layout = null;
            if (prefab != null && canvas != null)
            {
                layout = Object.Instantiate(prefab, canvas.transform, false);
                layout.name = prefab.name;
                layout.SetActive(false);
            }
            else Debug.LogWarning($"[{nameof(GameplayRuntimeAddons)}] Boat touch controls not installed (prefab: {prefab != null}, '{TouchControlsName}' canvas: {canvas != null}).");
            GameObject rcc = null;
            foreach (GameObject root in scene.GetRootGameObjects())
                if (root.name == RccControlsName) { rcc = root; break; }
            host.AddComponent<BoatHudView>().Configure(layout, rcc, Object.FindFirstObjectByType<ControlsModeManager>(FindObjectsInactive.Include));
        }

        // Story missions played in the city (Chapter 2 "The Drop", Chapter 3 "The List", Chapter 4 "The Delivery"); each waits for its own start condition.
        private static void InstallStoryMissions(Scene scene, GameObject host)
        {
            InstallMission<PackageDropMission>(PackageDropMission.ResourcePath, "Chapter 2", host);
            InstallMission<HitListMission>(HitListMission.ResourcePath, "Chapter 3", host);
            InstallMission<DeliveryMission>(DeliveryMission.ResourcePath, "Chapter 4", host);
        }

        // Drink count, drunk timer and the drunk screen / camera / motion effects (one per scene).
        private static void InstallDrunkSystem(GameObject host)
        {
            if (Object.FindFirstObjectByType<DrunkManager>(FindObjectsInactive.Include) != null) return;
            var prefab = Resources.Load<DrunkManager>(DrunkSystemResource);
            if (prefab == null) { Debug.LogWarning($"[{nameof(GameplayRuntimeAddons)}] No '{DrunkSystemResource}' in Resources: drinks never make the player drunk."); return; }
            DrunkManager system = Object.Instantiate(prefab, host.transform, false);
            system.name = prefab.name;
        }

        private static void InstallMission<T>(string resourcePath, string label, GameObject host) where T : MonoBehaviour
        {
            if (Object.FindFirstObjectByType<T>(FindObjectsInactive.Include) != null) return;
            var prefab = Resources.Load<T>(resourcePath);
            if (prefab == null) { Debug.LogWarning($"[{nameof(GameplayRuntimeAddons)}] No '{resourcePath}' in Resources: {label} is not installed."); return; }
            T mission = Object.Instantiate(prefab, host.transform, false);
            mission.name = prefab.name;
        }

        // Playable characters wear the model their PlayerModelProfile names (Jason: the finalC model), swapped before any Start
        // runs so Invector, the ragdoll and the clothing / wetness / seat scripts only ever see the new model.
        private static void InstallPlayerModels(Scene scene)
        {
            PlayerModelProfile[] profiles = Resources.LoadAll<PlayerModelProfile>(PlayerModelProfile.ResourceFolder);
            if (profiles.Length == 0) return;
            foreach (PlayableCharacter character in Object.FindObjectsByType<PlayableCharacter>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (character.gameObject.scene != scene) continue;
                foreach (PlayerModelProfile profile in profiles)
                    if (profile.CharacterId == character.id) PlayerModelReplacement.Install(character.gameObject, profile);
            }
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
