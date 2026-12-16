using System.Collections.Generic;
using OpenworldCrime.Story;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace OpenworldCrime.Interiors
{
    /// <summary>
    /// Keeps a gun shop street door shut until the story opens the gun shops (<see cref="StoryProgress.GunShopUnlocked"/>, set by
    /// Chapter 3 when Jason is sent to buy his first gun; open for good after). While shut: the door cannot be used
    /// (<see cref="ShopEntrance"/> off), it has no map blip (MapBlip / MapIcon off) and no yellow door marker or wanted notice
    /// (those child objects off). Per door (not a Singleton); added at run time to every gun shop door of the gameplay scene by
    /// <see cref="OpenworldCrime.Gameplay.GameplayRuntimeAddons"/>. No Update: it reacts to <see cref="StoryProgress.OnGunShopUnlocked"/>.
    /// Clothing stores, the club and the other doors are not touched.
    /// </summary>
    [DisallowMultipleComponent]
    public class GunShopStoryLock : MonoBehaviour
    {
        public const string GunShopScene = "GunShop_Interior";

        // Children of the door prefab that only show the way in (the wanted notice is added at run time by WantedDoorNotice).
        private static readonly string[] DoorVisuals = { "Marker Column", "Marker Ring", "Entry Marker", "Wanted Notice" };

        private ShopEntrance entrance;
        // How the scene had each part before the lock first touched it (some doors keep their old ring / column off).
        private readonly Dictionary<GameObject, bool> visualsWereOn = new Dictionary<GameObject, bool>();
        private readonly Dictionary<Behaviour, bool> partsWereOn = new Dictionary<Behaviour, bool>();

        /// <summary>Adds the lock to every gun shop door in the scene (doors that already have one are skipped).</summary>
        public static void Install(Scene scene)
        {
            foreach (GameObject root in scene.GetRootGameObjects())
                foreach (ShopEntrance door in root.GetComponentsInChildren<ShopEntrance>(true))
                    if (door.InteriorSceneName == GunShopScene && door.GetComponent<GunShopStoryLock>() == null)
                        door.gameObject.AddComponent<GunShopStoryLock>();
        }

        private void Awake() => entrance = GetComponent<ShopEntrance>();

        private void OnEnable()
        {
            StoryProgress.OnGunShopUnlocked += Apply;
            Apply();
        }

        // Again once every scene start-up step has run (the wanted notice child is added when the scene loads).
        private void Start() => Apply();

        private void OnDisable() => StoryProgress.OnGunShopUnlocked -= Apply;

        private void Apply()
        {
            bool open = StoryProgress.GunShopUnlocked;
            Set(entrance, open);
            Set(GetComponent<OpenworldCrime.UI.MapBlip>(), open);
            MapIcon icon = GetComponent<MapIcon>();
            Set(icon, open);
            // Open: on the minimap and the full map even while the other places are hidden.
            if (icon != null) icon.storyUnlocked = open;
            foreach (string child in DoorVisuals)
            {
                Transform t = transform.Find(child);
                if (t == null) continue;
                GameObject visual = t.gameObject;
                if (!visualsWereOn.TryGetValue(visual, out bool wasOn)) { wasOn = visual.activeSelf; visualsWereOn[visual] = wasOn; }
                bool on = open && wasOn;
                if (visual.activeSelf != on) visual.SetActive(on);
            }
            // Once open it stays open: nothing left to do for this door.
            if (open) enabled = false;
        }

        // Shut: off. Open: back to how the scene had it (a part that was off stays off).
        private void Set(Behaviour part, bool open)
        {
            if (part == null) return;
            if (!partsWereOn.TryGetValue(part, out bool wasOn)) { wasOn = part.enabled; partsWereOn[part] = wasOn; }
            bool on = open && wasOn;
            if (part.enabled != on) part.enabled = on;
        }
    }
}
