using System;
using System.Collections;
using System.Collections.Generic;
using Invector.vItemManager;
using Invector.vShooter;
using OpenworldCrime.Economy;
using UnityEngine;

namespace OpenworldCrime.Weapons
{
    /// <summary>
    /// The player's weapons and ammo as the game sees them (per-player component on the player root, not a Singleton).
    /// Bridges the <see cref="WeaponCatalog"/> to Invector's vItemManager: the shop grants weapons and ammo through it, and it
    /// saves / restores owned weapons, reserve ammo and loaded ammo through <see cref="SaveManager"/>.
    /// Invector stays the owner of the actual inventory items.
    /// </summary>
    [DisallowMultipleComponent]
    public class PlayerArsenal : MonoBehaviour
    {
        [SerializeField] private WeaponCatalog catalog;
        [SerializeField] private vItemManager itemManager;
        [SerializeField] private vShooterManager shooterManager;
        [Tooltip("A new game (no saved arsenal yet) starts without the inventory's start weapons (ammo is kept); guns are bought in " +
                 "the gun shop. Weapons owned in an existing save are unaffected.")]
        [SerializeField] private bool newGameWithoutWeapons = true;
        [Tooltip("Old saves: a weapon that replaces a retired one comes with at least this many magazines of reserve ammo.")]
        [SerializeField, Min(0)] private int replacementMagazines = 2;

        /// <summary>Raised after the saved arsenal has been applied to the inventory (the wheel / shop can refresh).</summary>
        public event Action OnArsenalReady;
        /// <summary>Raised when a weapon is granted (bought). Arg: the definition.</summary>
        public event Action<WeaponDefinition> OnWeaponGranted;
        /// <summary>Raised when owned weapons or reserve ammo change.</summary>
        public event Action OnArsenalChanged;

        public WeaponCatalog Catalog => catalog;
        public bool IsReady { get; private set; }

        private bool snapshotPending;

        private void Awake()
        {
            if (catalog == null || itemManager == null || shooterManager == null)
            {
                Debug.LogError($"[{nameof(PlayerArsenal)}] Missing references on '{name}' (WeaponCatalog, vItemManager, vShooterManager).", this);
                enabled = false;
            }
        }

        private void OnEnable()
        {
            if (!enabled) return;
            itemManager.onAddItem.AddListener(HandleItemChanged);
            itemManager.onChangeItemAmount.AddListener(HandleItemChanged);
            itemManager.onDestroyItem.AddListener(HandleItemRemoved);
            shooterManager.onUnequipWeapon.AddListener(HandleWeaponUnequipped);
        }

        private void OnDisable()
        {
            if (itemManager != null)
            {
                itemManager.onAddItem.RemoveListener(HandleItemChanged);
                itemManager.onChangeItemAmount.RemoveListener(HandleItemChanged);
                itemManager.onDestroyItem.RemoveListener(HandleItemRemoved);
            }
            if (shooterManager != null) shooterManager.onUnequipWeapon.RemoveListener(HandleWeaponUnequipped);
        }

        private IEnumerator Start()
        {
            // vItemManager.Start waits for the end of the first frame, then REPLACES its item list and adds the start items.
            // Restoring earlier would be wiped, so wait until that end-of-frame step has certainly run.
            // Wait for that list to hold the start items (or ~2 s when there are none).
            bool hasStartItems = itemManager.startItems != null && itemManager.startItems.Count > 0;
            for (int frame = 0; frame < 120; frame++)
            {
                yield return null;
                if (itemManager.items != null && (hasStartItems ? itemManager.items.Count > 0 : frame > 3)) break;
            }
            yield return null;
            RestoreFromSave();
            IsReady = true;
            OnArsenalReady?.Invoke();
        }

        private void LateUpdate()
        {
            if (!snapshotPending) return;
            snapshotPending = false;
            WriteSnapshot();
        }

        private void OnApplicationPause(bool paused)
        {
            if (paused && IsReady) WriteSnapshot();
        }

        public bool OwnsWeapon(WeaponDefinition weapon) => weapon != null && (weapon.itemId < 0 || itemManager.ContainItem(weapon.itemId));

        public int GetReserveAmmo(WeaponDefinition weapon) => weapon != null && weapon.UsesAmmo ? itemManager.GetAllAmount(weapon.ammoItemId) : 0;

        /// <summary>Adds the weapon to the inventory (no equip). Returns false if already owned or unknown.</summary>
        public bool GrantWeapon(WeaponDefinition weapon)
        {
            if (!enabled || weapon == null || weapon.itemId < 0 || OwnsWeapon(weapon)) return false;
            itemManager.AddItem(new ItemReference(weapon.itemId) { amount = 1, addToEquipArea = false }, true);
            OnWeaponGranted?.Invoke(weapon);
            return true;
        }

        /// <summary>Adds reserve rounds for the weapon's ammo type, capped at its max. Returns the rounds actually added.</summary>
        public int AddAmmo(WeaponDefinition weapon, int rounds)
        {
            if (!enabled || weapon == null || !weapon.UsesAmmo || rounds <= 0) return 0;
            int room = Mathf.Max(0, weapon.maxReserveAmmo - GetReserveAmmo(weapon));
            int add = Mathf.Min(room, rounds);
            if (add > 0) AddAmmoItems(weapon.ammoItemId, add);
            return add;
        }

        private void AddAmmoItems(int ammoItemId, int amount)
        {
            if (amount <= 0) return;
            itemManager.AddItem(new ItemReference(ammoItemId) { amount = amount, addToEquipArea = false }, true);
            shooterManager.UpdateTotalAmmo();
        }

        private void RestoreFromSave()
        {
            MigrateWeaponCircle();
            SaveManager save = SaveManager.Instance;
            GameSaveData data = save != null ? save.Data : null;
            ReplaceRetiredStartWeapons(!newGameWithoutWeapons && (data == null || !data.hasArsenal));
            if (save == null) return;
            if (!data.hasArsenal)
            {
                if (newGameWithoutWeapons) RemoveWeaponsNotIn(null);
                WriteSnapshot();
                return;
            }

            if (MigrateRetiredWeapons(data)) snapshotPending = true;

            for (int i = 0; i < data.ownedWeapons.Count; i++)
            {
                int id = data.ownedWeapons[i];
                if (!itemManager.ContainItem(id) && itemManager.itemListData.items.Exists(it => it.id == id))
                    itemManager.AddItem(new ItemReference(id) { amount = 1, addToEquipArea = false }, true);
            }
            // The inventory adds its start weapons every session; a save that never had them (a new game) must not get them back.
            if (newGameWithoutWeapons) RemoveWeaponsNotIn(data.ownedWeapons);

            for (int i = 0; i < data.reserveAmmo.Count; i++)
            {
                IntPair pair = data.reserveAmmo[i];
                int current = itemManager.GetAllAmount(pair.key);
                if (pair.value > current) AddAmmoItems(pair.key, pair.value - current);
                else if (pair.value < current) RemoveAmmo(pair.key, current - pair.value);
            }

            for (int i = 0; i < data.clipAmmo.Count; i++)
            {
                vItem item = itemManager.GetItem(data.clipAmmo[i].key);
                vItemAttribute attribute = item != null ? item.GetItemAttribute(vItemAttributes.AmmoCount) : null;
                if (attribute != null) attribute.value = data.clipAmmo[i].value;
            }
            shooterManager.UpdateTotalAmmo();
        }

        // ---------------------------------------------------------------- retired weapons (catalog.RetiredWeapons)

        // Old saves: an owned weapon that left the game becomes the weapon that replaced it. Its loaded rounds are kept (up
        // to the new clip), the replacement gets a few magazines when the reserve of its ammo type is lower, and ammo no
        // weapon of the game uses any more is dropped. Returns true when the save was changed.
        private bool MigrateRetiredWeapons(GameSaveData data)
        {
            bool changed = false;
            for (int i = data.ownedWeapons.Count - 1; i >= 0; i--)
            {
                int retiredItemId = data.ownedWeapons[i];
                WeaponDefinition replacement = catalog.FindReplacement(retiredItemId);
                if (replacement == null) continue;
                changed = true;
                data.ownedWeapons.RemoveAt(i);
                int loaded = replacement.clipSize;
                int clipIndex = IndexOfKey(data.clipAmmo, retiredItemId);
                if (clipIndex >= 0)
                {
                    loaded = Mathf.Clamp(data.clipAmmo[clipIndex].value, 0, replacement.clipSize);
                    data.clipAmmo.RemoveAt(clipIndex);
                }
                if (data.ownedWeapons.Contains(replacement.itemId)) continue; // already owned, or two old guns became one
                data.ownedWeapons.Add(replacement.itemId);
                if (IndexOfKey(data.clipAmmo, replacement.itemId) < 0) data.clipAmmo.Add(new IntPair(replacement.itemId, loaded));
                if (!replacement.UsesAmmo) continue;
                int minimum = Mathf.Min(replacement.maxReserveAmmo, replacement.AmmoPerPurchase * replacementMagazines);
                int reserveIndex = IndexOfKey(data.reserveAmmo, replacement.ammoItemId);
                if (reserveIndex < 0) data.reserveAmmo.Add(new IntPair(replacement.ammoItemId, minimum));
                else if (data.reserveAmmo[reserveIndex].value < minimum) data.reserveAmmo[reserveIndex] = new IntPair(replacement.ammoItemId, minimum);
            }
            if (!changed) return false;

            for (int i = data.reserveAmmo.Count - 1; i >= 0; i--)
                if (!IsAmmoOfCatalogWeapon(data.reserveAmmo[i].key)) data.reserveAmmo.RemoveAt(i);
            Debug.Log($"[{nameof(PlayerArsenal)}] Saved weapons that left the game were replaced by their successors.", this);
            return true;
        }

        // The inventory's start items can still be retired weapons: they are taken out, and (only when the game starts with
        // weapons) their replacements are put in.
        private void ReplaceRetiredStartWeapons(bool grantReplacements)
        {
            IReadOnlyList<RetiredWeapon> retired = catalog.RetiredWeapons;
            List<vItem> items = itemManager.items;
            for (int r = 0; r < retired.Count; r++)
            {
                bool had = false;
                for (int i = items.Count - 1; i >= 0; i--)
                {
                    if (items[i] == null || items[i].id != retired[r].itemId) continue;
                    itemManager.DestroyItem(items[i], items[i].amount);
                    had = true;
                }
                WeaponDefinition replacement = had && grantReplacements ? catalog.FindById(retired[r].replacementId) : null;
                if (replacement != null && !itemManager.ContainItem(replacement.itemId))
                    itemManager.AddItem(new ItemReference(replacement.itemId) { amount = 1, addToEquipArea = false }, true);
            }
        }

        // Weapon-circle picks (WeaponLoadout, kept by weapon id) of retired weapons move to the replacement.
        private void MigrateWeaponCircle()
        {
            for (int i = 0; i < WeaponLoadout.Size; i++)
            {
                RetiredWeapon retired = catalog.FindRetired(WeaponLoadout.Get(i));
                if (retired == null) continue;
                WeaponLoadout.Set(i, WeaponLoadout.Contains(retired.replacementId) ? string.Empty : retired.replacementId);
            }
        }

        private bool IsAmmoOfCatalogWeapon(int ammoItemId)
        {
            IReadOnlyList<WeaponDefinition> weapons = catalog.Weapons;
            for (int i = 0; i < weapons.Count; i++) if (weapons[i].ammoItemId == ammoItemId) return true;
            return false;
        }

        private static int IndexOfKey(List<IntPair> list, int key)
        {
            for (int i = 0; i < list.Count; i++) if (list[i].key == key) return i;
            return -1;
        }

        // Catalog weapons in the inventory that are not in <paramref name="owned"/> (null: none are owned) are taken out.
        private void RemoveWeaponsNotIn(List<int> owned)
        {
            IReadOnlyList<WeaponDefinition> weapons = catalog.Weapons;
            List<vItem> items = itemManager.items;
            for (int w = 0; w < weapons.Count; w++)
            {
                int id = weapons[w].itemId;
                if (id < 0 || (owned != null && owned.Contains(id))) continue;
                for (int i = items.Count - 1; i >= 0; i--)
                    if (items[i] != null && items[i].id == id) itemManager.DestroyItem(items[i], items[i].amount);
            }
        }

        private void RemoveAmmo(int ammoItemId, int amount)
        {
            List<vItem> items = itemManager.items;
            for (int i = items.Count - 1; i >= 0 && amount > 0; i--)
            {
                vItem item = items[i];
                if (item == null || item.id != ammoItemId) continue;
                int take = Mathf.Min(item.amount, amount);
                itemManager.DestroyItem(item, take);
                amount -= take;
            }
        }

        private void WriteSnapshot()
        {
            SaveManager save = SaveManager.Instance;
            if (save == null) return;
            GameSaveData data = save.Data;
            data.hasArsenal = true;
            data.ownedWeapons.Clear();
            data.reserveAmmo.Clear();
            data.clipAmmo.Clear();

            vShooterWeapon current = shooterManager.CurrentWeapon;
            IReadOnlyList<WeaponDefinition> weapons = catalog.Weapons;
            for (int i = 0; i < weapons.Count; i++)
            {
                WeaponDefinition weapon = weapons[i];
                if (weapon.itemId < 0) continue;
                vItem item = itemManager.GetItem(weapon.itemId);
                if (item == null) continue;
                data.ownedWeapons.Add(weapon.itemId);
                vItemAttribute attribute = item.GetItemAttribute(vItemAttributes.AmmoCount);
                int loaded = attribute != null ? attribute.value : 0;
                if (current != null && IsEquippedItem(item)) loaded = current.ammoCount;
                data.clipAmmo.Add(new IntPair(weapon.itemId, loaded));
                if (weapon.UsesAmmo && !ContainsKey(data.reserveAmmo, weapon.ammoItemId))
                    data.reserveAmmo.Add(new IntPair(weapon.ammoItemId, itemManager.GetAllAmount(weapon.ammoItemId)));
            }
            save.RequestSave();
        }

        private bool IsEquippedItem(vItem item)
        {
            vEquipArea[] areas = itemManager.inventory != null ? itemManager.inventory.equipAreas : null;
            if (areas == null) return false;
            for (int i = 0; i < areas.Length; i++) if (areas[i] != null && areas[i].currentEquippedItem == item) return true;
            return false;
        }

        private static bool ContainsKey(List<IntPair> list, int key)
        {
            for (int i = 0; i < list.Count; i++) if (list[i].key == key) return true;
            return false;
        }

        private void HandleItemChanged(vItem item)
        {
            if (!IsReady) return;
            snapshotPending = true;
            OnArsenalChanged?.Invoke();
        }

        private void HandleItemRemoved(vItem item, int amount) => HandleItemChanged(item);

        private void HandleWeaponUnequipped(vShooterWeapon weapon, bool isLeftHand)
        {
            if (IsReady) snapshotPending = true;
        }
    }
}
