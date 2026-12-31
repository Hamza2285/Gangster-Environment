using System;
using UnityEngine;

namespace OpenworldCrime.Shop
{
    /// <summary>
    /// Pictures and words of the full-screen gun shop menu (<see cref="WeaponShopView"/>). Loaded from
    /// Resources/Shops/GunShopScreenSet.
    /// </summary>
    [CreateAssetMenu(fileName = "GunShopScreenSet", menuName = "OpenworldCrime/Shops/Gun Shop Screen Set")]
    public class GunShopScreenSet : ScriptableObject
    {
        public const string ResourcePath = "Shops/GunShopScreenSet";

        [Serializable]
        public class WeaponWords
        {
            [Tooltip("WeaponDefinition.id in the WeaponCatalog.")]
            public string weaponId;
            [Tooltip("One line at the bottom left.")]
            public string description;
            [Tooltip("What the seller says about it.")]
            public string sellerLine;
        }

        public Texture background;
        public Font headingFont;
        public string title = "GANGFIRE GUNS & AMMO";
        public string sellerName = "Seller";
        public string greeting = "Take your time. Everything on the wall shoots straight.";
        public string thanks = "Pleasure doing business.";
        public string ammoLine = "Never leave home with an empty mag.";
        public string noGunsYet = "Buy a gun first, then come back for ammo.";

        public WeaponWords[] words =
        {
            new WeaponWords { weaponId = "mark23", description = "Heavy handgun. Accurate and easy to carry.", sellerLine = "Small enough to hide, big enough to matter." },
            new WeaponWords { weaponId = "smg45", description = "Compact submachine gun with a steady rate of fire.", sellerLine = "Forty-five calibre. They go down and stay down." },
            new WeaponWords { weaponId = "vector", description = "Very fast submachine gun for close range.", sellerLine = "Barely kicks. You'll run dry before you miss." },
            new WeaponWords { weaponId = "m4", description = "All-round assault rifle.", sellerLine = "Can't go wrong with a classic." },
            new WeaponWords { weaponId = "scar_l", description = "Assault rifle with a sight. Strong at medium range.", sellerLine = "That one came with the sight. No extra charge." },
            new WeaponWords { weaponId = "fal", description = "Hard-hitting battle rifle for longer range.", sellerLine = "Old school. One round does the work of three." },
            new WeaponWords { weaponId = "sniper", description = "Scoped rifle for very long range.", sellerLine = "If you can see them, you can reach them." },
            new WeaponWords { weaponId = "minigun", description = "Six barrels. Clears a whole street.", sellerLine = "Please don't test it in here." },
        };

        public WeaponWords Find(string weaponId)
        {
            for (int i = 0; i < words.Length; i++) if (words[i].weaponId == weaponId) return words[i];
            return null;
        }
    }
}
