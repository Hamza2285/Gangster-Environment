using UnityEngine;
using UnityEngine.SceneManagement;

namespace OpenworldCrime.Player
{
    /// <summary>
    /// Gives each playable character the clothes made for its current model (<see cref="CharacterWardrobeProfile"/> in
    /// Resources) when a scene with playable characters has loaded, before any Start runs: the clothing store sells the
    /// profile's catalog instead of the one saved in the scene, and the character gets a <see cref="WardrobeLook"/>.
    /// Characters without a profile (Mia) are left alone. The scene and the store's own assets are not changed.
    /// </summary>
    public static class CharacterWardrobeInstaller
    {
        private static bool hooked;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            SceneManager.sceneLoaded -= HandleSceneLoaded;
            hooked = false;
        }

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
            if (!scene.IsValid() || !scene.isLoaded) return;
            PlayableCharacter[] characters = Object.FindObjectsByType<PlayableCharacter>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            if (!AnyIn(scene, characters)) return;

            foreach (CharacterWardrobeProfile profile in Resources.LoadAll<CharacterWardrobeProfile>(CharacterWardrobeProfile.ResourceFolder))
            {
                if (profile.Catalog == null)
                {
                    Debug.LogWarning($"[{nameof(CharacterWardrobeInstaller)}] Wardrobe profile '{profile.name}' has no catalog; skipped.", profile);
                    continue;
                }
                foreach (PlayableCharacter character in characters)
                {
                    if (character.gameObject.scene != scene || character.id != profile.CharacterId || character.GetComponent<WardrobeLook>() != null) continue;
                    character.gameObject.AddComponent<WardrobeLook>().Configure(profile);
                }
                foreach (ClothingStoreTravel store in Object.FindObjectsByType<ClothingStoreTravel>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                    UseCatalog(store, profile.Catalog);
            }
        }

        private static bool AnyIn(Scene scene, PlayableCharacter[] characters)
        {
            foreach (PlayableCharacter character in characters) if (character.gameObject.scene == scene) return true;
            return false;
        }

        private static void UseCatalog(ClothingStoreTravel store, ClothingCatalog catalog)
        {
            if (store.catalog == null || store.catalog.characterId == catalog.characterId) store.catalog = catalog;
            for (int i = 0; i < store.catalogs.Length; i++)
                if (store.catalogs[i] != null && store.catalogs[i].characterId == catalog.characterId) store.catalogs[i] = catalog;
        }
    }
}
