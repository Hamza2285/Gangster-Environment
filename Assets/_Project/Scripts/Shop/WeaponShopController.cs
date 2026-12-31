using System;
using System.Collections.Generic;
using Invector.vCamera;
using OpenworldCrime.Economy;
using OpenworldCrime.Player;
using OpenworldCrime.Weapons;
using UnityEngine;

namespace OpenworldCrime.Shop
{
    using PlayerManager = OpenworldCrime.Player.PlayerManager; // SharedAssets has a global PlayerManager

    /// <summary>Tabs of the gun shop menu, left to right.</summary>
    public enum ShopTab { Sidearms, LongArms, Ammo }

    /// <summary>
    /// Gun shop logic (city scene, under ///Manager///; not a Singleton). Opens when a <see cref="ShopCounter"/> is used, owns the
    /// purchase rules (money via <see cref="MoneyManager"/>, weapons / ammo via <see cref="PlayerArsenal"/>) and the browsing:
    /// three tabs (sidearms, long arms, ammo for the guns the player owns) and the weapons of the open tab.
    /// The full-screen menu (<see cref="WeaponShopView"/>) only displays state and forwards presses here.
    /// </summary>
    [DisallowMultipleComponent]
    public class WeaponShopController : MonoBehaviour
    {
        [Header("Player")]
        [SerializeField] private PlayerManager playerManager;
        [SerializeField] private PlayerArsenal arsenal;
        [SerializeField] private PlayerWeaponController weaponController;
        [SerializeField] private InvectorGamePlayer gamePlayer;
        [SerializeField] private vThirdPersonCamera thirdPersonCamera;
        [SerializeField] private Camera playerCamera;

        [Header("Rules")]
        [Tooltip("Magazines of reserve ammo included with a new weapon.")]
        [SerializeField, Min(0)] private int freeMagazinesWithWeapon = 2;

        private const int TabCount = 3;
        private static readonly WeaponCategory[] Sidearms = { WeaponCategory.Pistol, WeaponCategory.SMG, WeaponCategory.Melee };
        private static readonly WeaponCategory[] LongArms = { WeaponCategory.Shotgun, WeaponCategory.AssaultRifle, WeaponCategory.Sniper, WeaponCategory.Heavy };

        /// <summary>Raised when the shop opens (true) or closes (false).</summary>
        public static event Action<bool> OnShopOpenChanged;
        /// <summary>Raised when the selected weapon changes (also when the tab changes; null on an empty tab).</summary>
        public event Action<WeaponDefinition> OnSelectionChanged;
        /// <summary>Raised after any purchase attempt. Args: message, success.</summary>
        public event Action<string, bool> OnPurchaseResult;

        public bool IsOpen { get; private set; }
        public WeaponDefinition Selected { get; private set; }
        public WeaponCatalog Catalog => arsenal != null ? arsenal.Catalog : null;
        public PlayerArsenal Arsenal => arsenal;
        public Camera PlayerCamera => playerCamera;
        public ShopTab Tab { get; private set; }
        /// <summary>Weapons of the open tab, in catalog order.</summary>
        public IReadOnlyList<WeaponDefinition> TabWeapons => tabWeapons;

        private readonly List<WeaponDefinition> tabWeapons = new List<WeaponDefinition>();
        private readonly List<WeaponDefinition> buffer = new List<WeaponDefinition>();

        private ShopCounter counter;
        private CursorLockMode cursorLockBefore;
        private bool cursorVisibleBefore;

        private void Awake()
        {
            if (playerManager == null || arsenal == null || weaponController == null || gamePlayer == null || thirdPersonCamera == null || playerCamera == null)
            {
                Debug.LogError($"[{nameof(WeaponShopController)}] Missing references on '{name}'.", this);
                enabled = false;
            }
        }

        private void OnEnable()
        {
            ShopCounter.OnBrowseRequested += Open;
            ShopCounter.OnCounterLoaded += HandleCounterLoaded;
        }

        // The interior's displays are saved in its scene; the counter swaps them when the catalog sells other weapons now.
        private void HandleCounterLoaded(ShopCounter shopCounter)
        {
            if (shopCounter != null && Catalog != null) shopCounter.Restock(Catalog);
        }

        private void OnDisable()
        {
            ShopCounter.OnBrowseRequested -= Open;
            ShopCounter.OnCounterLoaded -= HandleCounterLoaded;
            Close();
        }

        // Per-frame only while the shop is open: keys.
        private void Update()
        {
            if (!IsOpen) return;
            if (counter == null) Close(); // the interior was unloaded
            else HandleKeys();
        }

        public void Open(ShopCounter shopCounter)
        {
            if (!enabled || IsOpen || shopCounter == null || Catalog == null || playerManager.IsInputLocked) return;
            counter = shopCounter;
            IsOpen = true;
            playerManager.SetInputLocked(true);

            cursorLockBefore = Cursor.lockState;
            cursorVisibleBefore = Cursor.visible;
            gamePlayer.LockCursor(false);
            thirdPersonCamera.enabled = false; // it would turn with the mouse behind the menu

            OnShopOpenChanged?.Invoke(true);
            ShowTab(ShopTab.Sidearms);
        }

        /// <summary>Closes the menu and gives the player control again.</summary>
        public void Close()
        {
            if (!IsOpen) return;
            IsOpen = false;
            counter = null;
            Selected = null;
            thirdPersonCamera.enabled = true;
            Cursor.lockState = cursorLockBefore;
            Cursor.visible = cursorVisibleBefore;
            playerManager.SetInputLocked(false);
            OnShopOpenChanged?.Invoke(false);
        }

        public void ShowTab(ShopTab tab)
        {
            if (!IsOpen) return;
            Tab = tab;
            tabWeapons.Clear();
            if (tab != ShopTab.LongArms) AddWeapons(Sidearms, tab == ShopTab.Ammo);
            if (tab != ShopTab.Sidearms) AddWeapons(LongArms, tab == ShopTab.Ammo);
            Select(tabWeapons.Count > 0 ? tabWeapons[0] : null);
        }

        public void ChangeTab(int direction) => ShowTab((ShopTab)(((int)Tab + direction + TabCount) % TabCount));

        public void ChangeWeapon(int direction)
        {
            if (!IsOpen || tabWeapons.Count == 0) return;
            int index = Mathf.Max(0, tabWeapons.IndexOf(Selected));
            Select(tabWeapons[(index + direction + tabWeapons.Count) % tabWeapons.Count]);
        }

        public void Select(WeaponDefinition weapon)
        {
            if (!IsOpen) return;
            Selected = weapon;
            OnSelectionChanged?.Invoke(weapon);
        }

        private void AddWeapons(WeaponCategory[] categories, bool ammoOnly)
        {
            foreach (WeaponCategory category in categories)
            {
                Catalog.GetCategory(category, buffer);
                foreach (WeaponDefinition weapon in buffer)
                    if (ammoOnly ? weapon.UsesAmmo && IsOwned(weapon) : !weapon.hiddenInShop) tabWeapons.Add(weapon);
            }
        }

        public bool IsOwned(WeaponDefinition weapon) => arsenal.OwnsWeapon(weapon);
        public int GetReserve(WeaponDefinition weapon) => arsenal.GetReserveAmmo(weapon);
        public bool IsAmmoFull(WeaponDefinition weapon) => weapon != null && weapon.UsesAmmo && GetReserve(weapon) >= weapon.maxReserveAmmo;

        public void BuySelectedWeapon()
        {
            WeaponDefinition weapon = Selected;
            if (weapon == null) return;
            if (IsOwned(weapon)) { Report("Already owned", false); return; }
            MoneyManager money = MoneyManager.Instance;
            if (money == null || !money.TrySpend(weapon.price)) { Report("Not enough cash", false); return; }
            arsenal.GrantWeapon(weapon);
            if (weapon.UsesAmmo) arsenal.AddAmmo(weapon, weapon.AmmoPerPurchase * freeMagazinesWithWeapon);
            weaponController.EquipWeapon(weapon); // becomes its group's wheel choice (drawn later; weapons are holstered in the shop)
            counter.PlayPurchaseSound();
            Report(weapon.displayName + " purchased", true);
        }

        public void BuySelectedAmmo() => BuyAmmo(1);

        public void FillSelectedAmmo()
        {
            WeaponDefinition weapon = Selected;
            if (weapon == null || !weapon.UsesAmmo) return;
            int missing = weapon.maxReserveAmmo - GetReserve(weapon);
            BuyAmmo(Mathf.CeilToInt(missing / (float)weapon.AmmoPerPurchase));
        }

        public int GetFillCost(WeaponDefinition weapon)
        {
            if (weapon == null || !weapon.UsesAmmo) return 0;
            int missing = Mathf.Max(0, weapon.maxReserveAmmo - GetReserve(weapon));
            return Mathf.CeilToInt(missing / (float)weapon.AmmoPerPurchase) * weapon.ammoPrice;
        }

        private void BuyAmmo(int magazines)
        {
            WeaponDefinition weapon = Selected;
            if (weapon == null || !weapon.UsesAmmo || magazines <= 0) { Report("Ammo full", false); return; }
            if (!IsOwned(weapon)) { Report("Buy the weapon first", false); return; }
            if (IsAmmoFull(weapon)) { Report("Ammo full", false); return; }
            MoneyManager money = MoneyManager.Instance;
            if (money == null) return;
            int affordable = weapon.ammoPrice > 0 ? Mathf.Min(magazines, money.Balance / weapon.ammoPrice) : magazines;
            if (affordable <= 0) { Report("Not enough cash", false); return; }
            int added = arsenal.AddAmmo(weapon, affordable * weapon.AmmoPerPurchase);
            int paidMagazines = Mathf.CeilToInt(added / (float)weapon.AmmoPerPurchase);
            money.TrySpend(paidMagazines * weapon.ammoPrice);
            counter.PlayPurchaseSound();
            Report("+" + added + " rounds", true);
        }

        private void Report(string message, bool success) => OnPurchaseResult?.Invoke(message, success);

        private void HandleKeys()
        {
            if (Input.GetKeyDown(KeyCode.Escape)) Close();
            else if (Input.GetKeyDown(KeyCode.LeftArrow) || Input.GetKeyDown(KeyCode.A) || Input.GetKeyDown(KeyCode.Q)) ChangeTab(-1);
            else if (Input.GetKeyDown(KeyCode.RightArrow) || Input.GetKeyDown(KeyCode.D) || Input.GetKeyDown(KeyCode.E)) ChangeTab(1);
            else if (Input.GetKeyDown(KeyCode.UpArrow) || Input.GetKeyDown(KeyCode.W)) ChangeWeapon(-1);
            else if (Input.GetKeyDown(KeyCode.DownArrow) || Input.GetKeyDown(KeyCode.S)) ChangeWeapon(1);
            else if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter))
            {
                if (Tab == ShopTab.Ammo) BuySelectedAmmo();
                else BuySelectedWeapon();
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => OnShopOpenChanged = null;
    }
}
