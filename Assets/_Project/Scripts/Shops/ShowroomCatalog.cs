using System;
using System.Collections.Generic;
using UnityEngine;

namespace OpenworldCrime.Shops
{
    /// <summary>
    /// What the car showroom sells (configuration only, never changed at run time): one entry per display bay of the showroom
    /// interior (matched by the bay object's name), with the drivable car a purchase gives, the card text and stats, the price,
    /// and optionally a different display model (the showroom-exclusive cars that never appear in traffic or parked).
    /// Read by <see cref="ShowroomDealer"/>.
    /// </summary>
    [CreateAssetMenu(menuName = "OpenworldCrime/Shops/Showroom Catalog", fileName = "ShowroomCatalog")]
    public class ShowroomCatalog : ScriptableObject
    {
        [Serializable]
        public class Entry
        {
            [Tooltip("Name of the ShowroomCar object in the showroom interior this entry dresses (e.g. \"Talenter (Display)\").")]
            public string bayName = "";
            [Header("Card")]
            public string displayName = "";
            public string carClass = "";
            public string drive = "RWD";
            [Min(0)] public int price;
            [Tooltip("km/h")] public float topSpeed = 250f;
            [Tooltip("Seconds 0-100 km/h")] public float zeroToHundred = 4f;
            [Range(0f, 100f)] public float speedRating = 70f;
            [Range(0f, 100f)] public float acceleration = 70f;
            [Range(0f, 100f)] public float handling = 70f;
            [Range(0f, 100f)] public float braking = 70f;
            [Header("Cars")]
            [Tooltip("The drivable car (RCCVehicleAdapter) a purchase gives.")]
            public GameObject drivablePrefab;
            [Tooltip("Visual-only model put on the bay instead of the showroom's own one (empty: the bay keeps its model and card).")]
            public GameObject displayPrefab;
            [Tooltip("Paint colour index (VehiclePaintVariants) of the display and of the bought car; -1 keeps the random pick.")]
            public int colourIndex = -1;
            [Tooltip("Only sold here: never in traffic, parked or among the race opponents.")]
            public bool exclusive;
        }

        [SerializeField] private Entry[] cars = new Entry[0];

        public IReadOnlyList<Entry> Cars => cars;

        public int IndexOfBay(string bayName)
        {
            for (int i = 0; i < cars.Length; i++)
                if (cars[i] != null && cars[i].bayName == bayName) return i;
            return -1;
        }

        public Entry Get(int index) => index >= 0 && index < cars.Length ? cars[index] : null;

#if UNITY_EDITOR
        public void EditorSetup(Entry[] entries) => cars = entries;
#endif
    }
}
