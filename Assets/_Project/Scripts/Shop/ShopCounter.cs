using System;
using System.Collections.Generic;
using OpenworldCrime.Player;
using OpenworldCrime.Weapons;
using UnityEngine;

namespace OpenworldCrime.Shop
{
    using PlayerManager = OpenworldCrime.Player.PlayerManager; // SharedAssets has a global PlayerManager

    /// <summary>
    /// Gun shop service counter inside an interior scene. Interacting asks the city's <see cref="WeaponShopController"/>
    /// (through a static event: interiors are separate scenes) to open the shop on this counter's displayed weapons
    /// (wall rack and counter top), which the shop camera then browses.
    /// The displays saved in the scene are laid out for the catalog of that time; when the catalog has changed since, the
    /// counter puts the current weapons on display as the interior loads (<see cref="Restock"/>).
    /// </summary>
    [DisallowMultipleComponent]
    public class ShopCounter : MonoBehaviour, IPlayerInteractable
    {
        [SerializeField] private string prompt = "Browse Weapons";
        [Tooltip("Weapons on display that the shop camera browses (one per catalog weapon).")]
        [SerializeField] private ShopDisplaySlot[] displaySlots = new ShopDisplaySlot[0];
        [Tooltip("Spot light that follows the selected weapon while browsing (disabled otherwise).")]
        [SerializeField] private Light highlightLight;
        [Tooltip("Optional sound played on a purchase (cash register).")]
        [SerializeField] private AudioSource purchaseAudio;

        /// <summary>Raised when the player uses a counter.</summary>
        public static event Action<ShopCounter> OnBrowseRequested;
        /// <summary>Raised when a counter's interior has loaded; the city's shop controller answers with <see cref="Restock"/>.</summary>
        public static event Action<ShopCounter> OnCounterLoaded;

        public string InteractionPrompt => prompt;
        public Light HighlightLight => highlightLight;

        private void Awake()
        {
            if (displaySlots.Length == 0) Debug.LogWarning($"[{nameof(ShopCounter)}] '{name}' has no display slots; the shop cannot open.", this);
            if (highlightLight != null) highlightLight.enabled = false;
        }

        private void Start() => OnCounterLoaded?.Invoke(this);

        /// <summary>
        /// Shows exactly the weapons the catalog sells. Does nothing when the scene's displays already match; otherwise the
        /// old display models are removed and the current ones are laid out (<see cref="ShopShowroomLayout"/>).
        /// </summary>
        public void Restock(WeaponCatalog catalog)
        {
            if (catalog == null || ShowsCatalog(catalog)) return;
            // "Shop Displays" (parent of the wall / counter / island groups) under the interior's gameplay object.
            Transform displays = null;
            for (int i = 0; i < displaySlots.Length && displays == null; i++)
                if (displaySlots[i] != null && displaySlots[i].transform.parent != null) displays = displaySlots[i].transform.parent.parent;
            if (displays == null || displays.parent == null || displays.parent.parent == null)
            {
                Debug.LogWarning($"[{nameof(ShopCounter)}] '{name}' cannot restock: its display slots are not under the interior's 'Shop Displays'.", this);
                return;
            }
            for (int i = 0; i < displaySlots.Length; i++)
            {
                if (displaySlots[i] == null) continue;
                displaySlots[i].gameObject.SetActive(false);
                Destroy(displaySlots[i].gameObject);
            }
            List<ShopDisplaySlot> slots = ShopShowroomLayout.Build(displays, displays.parent.parent, catalog, (prefab, parent) => Instantiate(prefab, parent), out _);
            displaySlots = slots.ToArray();
        }

        // True when the slots show the catalog's shop weapons, all of them and nothing else.
        private bool ShowsCatalog(WeaponCatalog catalog)
        {
            int expected = 0;
            IReadOnlyList<WeaponDefinition> weapons = catalog.Weapons;
            for (int i = 0; i < weapons.Count; i++)
            {
                if (!ShopShowroomLayout.IsDisplayed(weapons[i])) continue;
                expected++;
                if (FindSlot(weapons[i].id) == null) return false;
            }
            int shown = 0;
            for (int i = 0; i < displaySlots.Length; i++) if (displaySlots[i] != null) shown++;
            return shown == expected;
        }

        public bool CanInteract(PlayerManager player) => isActiveAndEnabled && OnBrowseRequested != null && displaySlots.Length > 0;

        public void Interact(PlayerManager player)
        {
            if (CanInteract(player)) OnBrowseRequested?.Invoke(this);
        }

        /// <summary>The display slot showing the weapon with the given catalog id (null when it is not on display).</summary>
        public ShopDisplaySlot FindSlot(string weaponId)
        {
            for (int i = 0; i < displaySlots.Length; i++)
                if (displaySlots[i] != null && displaySlots[i].WeaponId == weaponId) return displaySlots[i];
            return null;
        }

        public void PlayPurchaseSound()
        {
            if (purchaseAudio != null && purchaseAudio.clip != null) purchaseAudio.PlayOneShot(purchaseAudio.clip);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            OnBrowseRequested = null;
            OnCounterLoaded = null;
        }
    }
}
