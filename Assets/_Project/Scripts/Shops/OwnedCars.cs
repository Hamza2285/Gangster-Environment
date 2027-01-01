using System;
using System.Collections.Generic;
using OpenworldCrime.Player;
using OpenworldCrime.Vehicles;
using UnityEngine;

namespace OpenworldCrime.Shops
{
    /// <summary>
    /// The cars the player has bought at the showroom (saved), and the phone's car delivery (the Cars app, PhoneCarsPage).
    /// One of his cars is out in the city at a time (<see cref="Current"/>: the one he just bought or had brought): asking for
    /// another removes it, but only once <see cref="Cooldown"/> seconds have passed since it came. A car is brought to the
    /// kerb of the nearest road, with a map blip, and nobody else's car is moved away for it but the traffic.
    /// </summary>
    public static class OwnedCars
    {
        public const string PrefKey = "Garage.OwnedCars";
        /// <summary>Seconds after a car came before another can be asked for (while that one is still out).</summary>
        public const float Cooldown = 60f;
        /// <summary>Metres from the player within which a road kerb must be for a delivery.</summary>
        public const float MaxRoadDistance = 70f;

        public struct Car
        {
            public int index;      // in the showroom catalog
            public string name;    // as the showroom showed it
            public int colour;     // its paint (VehiclePaintVariants), -1: the showroom's own
        }

        /// <summary>A car was bought or brought, or the one out went away.</summary>
        public static event Action Changed;

        private static List<Car> cars;
        private static float deliveredAt = -1000f;
        private static int currentIndex = -1;

        /// <summary>The player's car now out in the city (null when none, or when it is gone).</summary>
        public static RCCVehicleAdapter Current { get; private set; }

        public static IReadOnlyList<Car> All
        {
            get
            {
                if (cars == null) Load();
                return cars;
            }
        }

        /// <summary>Seconds left before another car can be brought (0 when none is out or the wait is over).</summary>
        public static float CooldownLeft => Current != null ? Mathf.Max(0f, deliveredAt + Cooldown - Time.time) : 0f;

        public static bool Owns(int index)
        {
            foreach (Car car in All) if (car.index == index) return true;
            return false;
        }

        /// <summary>
        /// Called by the showroom (and Chapter 5, which buys one): a car bought (kept once per catalog car), now standing at the
        /// kerb (<paramref name="car"/>; null: only added to the list). <paramref name="colour"/> &gt;= 0: its paint.
        /// </summary>
        public static void Bought(int index, string name, RCCVehicleAdapter car, int colour = -1)
        {
            if (!Owns(index))
            {
                cars.Add(new Car { index = index, name = name, colour = -1 });
                Save();
            }
            if (colour >= 0) SetColour(index, colour);
            if (car != null) SetCurrent(car, index);
            Changed?.Invoke();
        }

        /// <summary>A car was painted (the garages): when it is the owned car out, it comes in that colour from now on.</summary>
        public static void Painted(RCCVehicleAdapter car, int colour)
        {
            if (car == null || colour < 0 || !ReferenceEquals(car, Current) || currentIndex < 0) return;
            SetColour(currentIndex, colour);
        }

        private static void SetColour(int index, int colour)
        {
            if (cars == null) Load();
            for (int i = 0; i < cars.Count; i++)
            {
                if (cars[i].index != index || cars[i].colour == colour) continue;
                Car changed = cars[i];
                changed.colour = colour;
                cars[i] = changed;
                Save();
            }
        }

        /// <summary>
        /// Brings an owned car to the nearest road. Returns what to tell the player; <paramref name="done"/> is true when the car
        /// is there.
        /// </summary>
        public static string Deliver(Car car, out bool done)
        {
            done = false;
            IGamePlayer player = GamePlayer.Current;
            if (player == null || GamePlayer.MenuOpen) return "Not right now";
            var manager = player.transform.GetComponent<OpenworldCrime.Player.PlayerManager>();
            if (manager != null && manager.CurrentState == OpenworldCrime.Player.PlayerState.Dead) return "Not right now";
            if (Racing.RaceManager.IsRaceActive) return "Not during a race";
            if (SideActivityLock.Locked) return "Finish the job you are on first";
            var interiors = Interiors.InteriorTravelManager.Instance;
            if (interiors != null && interiors.IsInside) return "Go outside first";
            var travel = ShowroomTravel.Instance;
            if (travel != null && (travel.Inside || travel.Busy)) return "Go outside first";
            var driver = player.transform.GetComponent<PlayerVehicleInteraction>();
            if (driver != null && driver.State != VehicleInteractionState.OnFoot)
                return Current != null && ReferenceEquals(driver.CurrentVehicle, Current) ? "You are in your car already" : "Get out of the vehicle first";
            float wait = CooldownLeft;
            if (wait > 0f) return "Your next car is ready in " + Mathf.CeilToInt(wait) + " s";

            ShowroomCatalog catalog = Catalog();
            ShowroomCatalog.Entry entry = catalog != null ? catalog.Get(car.index) : null;
            if (entry == null || entry.drivablePrefab == null) return "This car can't be brought";

            Vector3 from = player.transform.position;
            if (!KerbNear(from, out Vector3 at, out float yaw)) return "No road nearby";

            if (Current != null) UnityEngine.Object.Destroy(Current.gameObject);
            Current = null;
            ShowroomDealer.ClearTrafficAround(at, 9f);
            RCCVehicleAdapter spawned = ShowroomDealer.SpawnCar(entry, at, yaw);
            if (spawned == null) return "This car can't be brought";
            var paint = car.colour >= 0 ? spawned.GetComponent<Vehicles.VehiclePaintVariants>() : null;
            if (paint != null && car.colour < paint.Count) paint.ApplyVariant(car.colour);
            SetCurrent(spawned, car.index);
            AddBlip(spawned);
            Changed?.Invoke();
            done = true;
            return "Your " + car.name + " is parked by the road";
        }

        // ------------------------------------------------------------------ inside

        private static void SetCurrent(RCCVehicleAdapter car, int index)
        {
            Current = car;
            currentIndex = index;
            deliveredAt = Time.time;
        }

        private static ShowroomCatalog Catalog()
        {
            var dealer = UnityEngine.Object.FindFirstObjectByType<ShowroomDealer>(FindObjectsInactive.Include);
            return dealer != null ? dealer.Catalog : null;
        }

        // The kerb lane of the nearest road, not right on top of the player and clear of other cars.
        private static bool KerbNear(Vector3 from, out Vector3 at, out float yaw)
        {
            ShowroomDealer.FreeKerbSpot(from, null, out at, out yaw);
            if (RoadNetwork.Instance == null || Flat(at - from) > MaxRoadDistance) return false;
            if (Flat(at - from) >= 3.5f) return true;
            Vector3 along = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
            foreach (float step in new[] { 7f, -7f, 12f, -12f })
            {
                ShowroomDealer.FreeKerbSpot(at + along * step, null, out Vector3 other, out float heading);
                if (Flat(other - from) < 3.5f) continue;
                at = other;
                yaw = heading;
                return true;
            }
            return false;
        }

        private static float Flat(Vector3 v)
        {
            v.y = 0f;
            return v.magnitude;
        }

        // A white car on a blue disc on the maps, following the car.
        private static void AddBlip(RCCVehicleAdapter car)
        {
            var holder = new GameObject("Owned Car Blip");
            holder.SetActive(false);
            holder.transform.SetParent(car.transform, false);
            var blip = holder.AddComponent<UI.MapBlip>();
            blip.Configure(PhoneArt.Car, Color.white, new Color(0.15f, 0.55f, 1f, 1f), 30f, true);
            holder.SetActive(true);
        }

        /// <summary>A new game: no cars owned.</summary>
        public static void Forget()
        {
            PlayerPrefs.DeleteKey(PrefKey);
            cars = null;
            Current = null;
            currentIndex = -1;
            deliveredAt = -1000f;
        }

        private static void Load()
        {
            cars = new List<Car>();
            string saved = PlayerPrefs.GetString(PrefKey, "");
            foreach (string part in saved.Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries))
            {
                // "index:name" or "index:name:colour"
                string[] bits = part.Split(':');
                if (bits.Length < 2 || !int.TryParse(bits[0], out int index)) continue;
                int colour = bits.Length > 2 && int.TryParse(bits[2], out int c) ? c : -1;
                cars.Add(new Car { index = index, name = bits[1], colour = colour });
            }
        }

        private static void Save()
        {
            var parts = new List<string>();
            foreach (Car car in cars)
                parts.Add(car.index + ":" + car.name.Replace(";", " ").Replace(":", " ") + (car.colour >= 0 ? ":" + car.colour : ""));
            PlayerPrefs.SetString(PrefKey, string.Join(";", parts));
            PlayerPrefs.Save();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            cars = null;
            Current = null;
            currentIndex = -1;
            deliveredAt = -1000f;
            Changed = null;
        }
    }
}
