using OpenworldCrime.Player;
using OpenworldCrime.Police;
using OpenworldCrime.Racing;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace OpenworldCrime.Interiors
{
    using PlayerManager = OpenworldCrime.Player.PlayerManager; // SharedAssets has a global PlayerManager

    /// <summary>
    /// Keeps the gun shops and clothing stores shut while the player has any stars (searching police count too). Entering
    /// (key or touch button) then shows a message instead. It sits on a child of each street door, with a copy of the
    /// door's trigger, and takes the interaction while the player is wanted; the door gets it back when the stars clear.
    /// - Gun shop doors (<see cref="ShopEntrance"/>) already refuse a wanted player; this only adds the message.
    /// - Clothing store doors (Hamza's ClothingStoreEntrance, not edited) do not, so the door component is off while wanted.
    /// Only the street doors are touched: a player already inside can still shop and leave. Added at runtime to the doors of
    /// every scene that loads, so there is nothing to place in the scene.
    /// </summary>
    [DisallowMultipleComponent]
    public class WantedDoorNotice : MonoBehaviour, IPlayerInteractable
    {
        private const string Message = "Lose the cops first";

        private IPlayerInteractable door;
        private ClothingStoreEntrance clothingDoor;
        private bool switchedOff;
        private RaceHudView messageView;

        public string InteractionPrompt => door.InteractionPrompt;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Bootstrap()
        {
            SceneManager.sceneLoaded -= HandleSceneLoaded;
            SceneManager.sceneLoaded += HandleSceneLoaded;
        }

        private static void HandleSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                foreach (ClothingStoreEntrance entrance in root.GetComponentsInChildren<ClothingStoreEntrance>(true)) AddTo(entrance, entrance);
                foreach (ShowroomEntrance entrance in root.GetComponentsInChildren<ShowroomEntrance>(true)) AddTo(entrance, null);
                foreach (ShopEntrance entrance in root.GetComponentsInChildren<ShopEntrance>(true))
                    if (entrance.InteriorSceneName == "GunShop_Interior") AddTo(entrance, null);
            }
        }

        private static void AddTo(IPlayerInteractable door, ClothingStoreEntrance clothingDoor)
        {
            var source = door.transform.GetComponent<BoxCollider>();
            if (source == null)
            {
                Debug.LogWarning($"[{nameof(WantedDoorNotice)}] '{door.transform.name}' has no box trigger: no wanted message there.", door.transform);
                return;
            }
            var go = new GameObject("Wanted Notice");
            go.SetActive(false); // set up before its first OnEnable
            go.layer = source.gameObject.layer;
            go.transform.SetParent(door.transform, false);
            var box = go.AddComponent<BoxCollider>();
            box.isTrigger = true;
            box.center = source.center;
            box.size = source.size;
            var notice = go.AddComponent<WantedDoorNotice>();
            notice.door = door;
            notice.clothingDoor = clothingDoor;
            go.SetActive(true);
        }

        private void OnEnable()
        {
            if (door == null) return;
            WantedManager.OnWantedChanged += HandleWantedChanged;
            Refresh();
        }

        private void OnDisable()
        {
            WantedManager.OnWantedChanged -= HandleWantedChanged;
            SetClothingDoorOff(false);
        }

        private void HandleWantedChanged(int stars, WantedState state) => Refresh();

        private void Refresh() => SetClothingDoorOff(WantedManager.IsPlayerWanted);

        // Only a door this component switched off is switched back on.
        private void SetClothingDoorOff(bool off)
        {
            if (clothingDoor == null || off == switchedOff) return;
            if (off && !clothingDoor.enabled) return;
            clothingDoor.enabled = !off;
            switchedOff = off;
        }

        // Where the door itself would be usable without the stars.
        public bool CanInteract(PlayerManager player)
        {
            if (!isActiveAndEnabled || door == null || player == null || player.IsInVehicle || !WantedManager.IsPlayerWanted) return false;
            if (clothingDoor != null)
            {
                ClothingStoreTravel store = ClothingStoreTravel.Instance;
                return switchedOff && store != null && !store.Busy && !store.Inside && ClothingStoreTravel.ForCurrentCharacter;
            }
            if (door is ShowroomEntrance)
            {
                ShowroomTravel showroom = ShowroomTravel.Instance;
                return showroom != null && !showroom.Busy && !showroom.Inside && ShopStoryLock.IsOpen(ShopStoryLock.Kind.Showroom);
            }
            InteriorTravelManager travel = InteriorTravelManager.Instance;
            return travel != null && travel.CanTravel && !travel.IsInside;
        }

        public void Interact(PlayerManager player)
        {
            if (!CanInteract(player)) return;
            if (messageView == null) messageView = FindFirstObjectByType<RaceHudView>(); // once: the HUD's message line
            if (messageView != null) messageView.ShowMessage(Message);
        }
    }
}
