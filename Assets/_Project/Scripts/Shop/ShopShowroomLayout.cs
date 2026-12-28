using System.Collections.Generic;
using OpenworldCrime.Weapons;
using UnityEngine;

namespace OpenworldCrime.Shop
{
    /// <summary>
    /// Where the gun shop interior shows the catalog's weapons: long guns hang on the back wall rack, handguns and melee
    /// stand on the service counter, SMGs and heavy weapons on the island case, each as a <see cref="ShopDisplaySlot"/>.
    /// One layout for both users: the editor's showroom builder writes it into the interior scene, and
    /// <see cref="ShopCounter"/> rebuilds it at runtime when the scene still shows an earlier catalog.
    /// All positions are in metres in the interior root's space (the shop model is already scaled to it).
    /// </summary>
    public static class ShopShowroomLayout
    {
        /// <summary>Makes the display model of a weapon under its slot (the editor keeps the prefab link, the game instantiates).</summary>
        public delegate GameObject ModelFactory(GameObject displayPrefab, Transform parent);

        // Back wall rack: the shop model's four wood panels, front face of the rack and the usable height band.
        private const float WallFrontX = 1.745f;
        private static readonly float[] WallPanelZ = { 5.675f, 7.55f, 9.375f, 11.25f };
        /// <summary>Row heights (bounds centre) of the shop model's own wall guns: its rack hooks sit under these rows.</summary>
        private static readonly float[] WallRowY = { 2.15f, 1.75f, 1.35f };
        /// <summary>Row of a panel that holds a single weapon: eye level.</summary>
        private const int SingleRow = 1;
        private const float WallBandBottom = 1.02f;
        private const float WallBandTop = 2.40f;
        private static readonly Vector3 WallViewDirection = new Vector3(0f, 0.1f, 1f);

        // Service counter glass top: handguns and melee stand on it facing the player, the wall rack behind them.
        private const float CounterTopY = 1.175f;
        private const float CounterX = 3.95f;
        private const float CounterStartZ = 7.35f;
        private const float CounterEndZ = 11.4f;
        private const float CounterGap = 0.18f;
        private static readonly Vector3 StandingViewDirection = new Vector3(0f, 0.3f, 1f);

        // Island display case top (SMGs and heavy weapons stand on it, seen from the counter side).
        private const float IslandX = 7.56f;
        private const float IslandStartZ = 7.75f;
        private const float IslandEndZ = 10.65f;

        private static readonly WeaponCategory[] WallOrder = { WeaponCategory.Shotgun, WeaponCategory.AssaultRifle, WeaponCategory.Sniper };
        private static readonly WeaponCategory[] CounterOrder = { WeaponCategory.Pistol, WeaponCategory.Melee }; // melee only if the catalog sells any
        private static readonly WeaponCategory[] IslandOrder = { WeaponCategory.SMG, WeaponCategory.Heavy };

        /// <summary>True for the weapons the shop sells and can show.</summary>
        public static bool IsDisplayed(WeaponDefinition weapon) => weapon != null && !weapon.hiddenInShop && weapon.displayPrefab != null;

        /// <summary>
        /// Fills <paramref name="displays"/> (child of the interior's gameplay object) with one slot per shop weapon and returns
        /// the slots. <paramref name="root"/> is the interior root the layout is measured in.
        /// </summary>
        public static List<ShopDisplaySlot> Build(Transform displays, Transform root, WeaponCatalog catalog, ModelFactory createModel, out string summary)
        {
            var slots = new List<ShopDisplaySlot>();
            Transform wall = Container(displays, "Wall Rack");
            Transform top = Container(displays, "Counter Top");
            Transform island = Container(displays, "Island Case");

            // Wall: long guns in category order, top to bottom then panel by panel (left to right from the counter).
            List<WeaponDefinition> wallWeapons = Collect(catalog, WallOrder);
            int perPanel = Mathf.CeilToInt(wallWeapons.Count / (float)WallPanelZ.Length);
            for (int panel = 0, index = 0; panel < WallPanelZ.Length && index < wallWeapons.Count; panel++)
            {
                int count = Mathf.Min(perPanel, wallWeapons.Count - index);
                float pitch = (WallBandTop - WallBandBottom) / count;
                float firstY = (WallBandTop + WallBandBottom) * 0.5f + pitch * (count - 1) * 0.5f;
                for (int row = 0; row < count; row++, index++)
                {
                    float y = perPanel == 1 ? WallRowY[SingleRow] : perPanel <= WallRowY.Length ? WallRowY[row] : firstY - row * pitch;
                    // Barrel toward +Z (screen right from the counter), right side facing the room.
                    ShopDisplaySlot slot = NewSlot(wall, root, wallWeapons[index], Quaternion.LookRotation(Vector3.right), Quaternion.identity, WallViewDirection, createModel, out Bounds b);
                    if (slot == null) continue;
                    slot.transform.localPosition = new Vector3(WallFrontX + b.extents.x + 0.012f, y, WallPanelZ[panel]);
                    slots.Add(slot);
                }
            }
            int onWall = slots.Count;

            // Counter (handguns, melee) and island case (SMGs, heavy): standing upright, right side toward the viewer.
            int onCounter = StandInRow(top, root, catalog, CounterOrder, Vector3.right, CounterX, CounterStartZ, CounterEndZ, createModel, slots);
            int onIsland = StandInRow(island, root, catalog, IslandOrder, Vector3.left, IslandX, IslandStartZ, IslandEndZ, createModel, slots);
            summary = $"{onWall} weapons on the wall rack, {onCounter} on the counter, {onIsland} on the island case";
            return slots;
        }

        private static Transform Container(Transform displays, string name)
        {
            Transform container = displays.Find(name);
            if (container != null) return container;
            container = new GameObject(name).transform;
            container.SetParent(displays, false);
            return container;
        }

        /// <summary>
        /// Stands the weapons of <paramref name="order"/> on a glass top (height <see cref="CounterTopY"/>) in a row along Z at
        /// <paramref name="x"/>, centred between the two Z limits. <paramref name="towardViewer"/> is the horizontal side the
        /// camera looks from: guns show their right side with the barrel to the viewer's right; melee weapons stand on their
        /// handle with the head up.
        /// </summary>
        private static int StandInRow(Transform parent, Transform root, WeaponCatalog catalog, WeaponCategory[] order, Vector3 towardViewer, float x, float startZ, float endZ, ModelFactory createModel, List<ShopDisplaySlot> slots)
        {
            Vector3 barrel = Vector3.Cross(towardViewer, Vector3.up); // viewer's right
            Quaternion standing = Quaternion.LookRotation(barrel, Vector3.up);
            // Melee (modelled lying: handle along Z, blade along X, flat side Y): handle up, blade toward the viewer's right,
            // flat side facing the viewer.
            Quaternion melee = Quaternion.LookRotation(Vector3.up, towardViewer);
            Quaternion slotRotation = Quaternion.LookRotation(towardViewer);
            var pending = new List<KeyValuePair<ShopDisplaySlot, Bounds>>();
            float run = 0f;
            foreach (WeaponDefinition weapon in Collect(catalog, order))
            {
                Quaternion modelRotation = weapon.category == WeaponCategory.Melee ? melee : standing;
                ShopDisplaySlot slot = NewSlot(parent, root, weapon, slotRotation, modelRotation, StandingViewDirection, createModel, out Bounds b);
                if (slot == null) continue;
                pending.Add(new KeyValuePair<ShopDisplaySlot, Bounds>(slot, b));
                run += b.size.z + CounterGap;
            }
            float direction = Mathf.Sign(barrel.z); // lay out toward the viewer's right
            float z = (startZ + endZ) * 0.5f - direction * (run - CounterGap) * 0.5f;
            foreach (KeyValuePair<ShopDisplaySlot, Bounds> entry in pending)
            {
                Bounds b = entry.Value;
                entry.Key.transform.localPosition = new Vector3(x, CounterTopY + b.extents.y + 0.004f, z + direction * b.extents.z);
                z += direction * (b.size.z + CounterGap);
                slots.Add(entry.Key);
            }
            return pending.Count;
        }

        private static List<WeaponDefinition> Collect(WeaponCatalog catalog, WeaponCategory[] order)
        {
            var result = new List<WeaponDefinition>();
            var buffer = new List<WeaponDefinition>();
            foreach (WeaponCategory category in order)
            {
                catalog.GetCategory(category, buffer);
                foreach (WeaponDefinition weapon in buffer)
                    if (IsDisplayed(weapon)) result.Add(weapon);
            }
            return result;
        }

        /// <summary>
        /// New slot (rotation <paramref name="slotRotation"/> in root space, forward = toward the viewer) holding the display
        /// model at <paramref name="modelRotation"/> (root space), its bounds centred on the slot. <paramref name="bounds"/>
        /// is the model's size in root space, centred at the origin.
        /// </summary>
        private static ShopDisplaySlot NewSlot(Transform parent, Transform root, WeaponDefinition weapon, Quaternion slotRotation, Quaternion modelRotation, Vector3 viewDirection, ModelFactory createModel, out Bounds bounds)
        {
            bounds = new Bounds();
            var slotGo = new GameObject("Slot - " + weapon.id);
            slotGo.transform.SetParent(parent, false);
            slotGo.transform.rotation = root.rotation * slotRotation;

            GameObject model = createModel(weapon.displayPrefab, slotGo.transform);
            model.transform.rotation = root.rotation * modelRotation;
            model.transform.localPosition = Vector3.zero;
            Renderer[] renderers = model.GetComponentsInChildren<Renderer>(true);
            if (renderers.Length == 0)
            {
                if (Application.isPlaying) Object.Destroy(slotGo);
                else Object.DestroyImmediate(slotGo);
                return null;
            }
            Bounds world = renderers[0].bounds;
            foreach (Renderer r in renderers)
            {
                world.Encapsulate(r.bounds);
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            model.transform.position += slotGo.transform.position - world.center;
            bounds = new Bounds(Vector3.zero, root.InverseTransformVector(world.size));
            bounds.extents = new Vector3(Mathf.Abs(bounds.extents.x), Mathf.Abs(bounds.extents.y), Mathf.Abs(bounds.extents.z));

            // Added while inactive so the slot wakes up already configured.
            slotGo.SetActive(false);
            var slot = slotGo.AddComponent<ShopDisplaySlot>();
            slot.Configure(weapon.id, model.transform, viewDirection);
            slotGo.SetActive(true);
            return slot;
        }
    }
}
