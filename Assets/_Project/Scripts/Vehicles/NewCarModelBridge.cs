using System.Collections.Generic;
using System.Reflection;
using OpenworldCrime.Police;
using OpenworldCrime.Racing;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace OpenworldCrime.Vehicles
{
    /// <summary>
    /// TEMPORARY bridge while the gameplay scene still holds only the older car references (the scene is shared and is not re-saved by
    /// the car work): when a scene loads, after Awake and before Start, it points the car references at the cars of the
    /// <see cref="NewCarModelSet"/> (Resources/NewCarModelSet), the older and the new models together:
    /// - iTS traffic spawner car list (bike entries kept), takeover pre-warm list (bike entries kept), race opponents,
    ///   intro mission cars, police pursuit car, taxi service car (each left as the scene has it when the set leaves it empty);
    /// - of the older drivable cars placed in the scene, every Nth instance of the listed models gets its new counterpart at the same
    ///   spot (the hospital ambulance and other unlisted cars stay).
    /// Once the scene references are updated (Tools > OpenworldCrime > Vehicles > Swap Scene Cars To New Models, then save), set
    /// the set's Active off or delete this file and the set. One-time work per scene load; nothing runs per frame.
    /// </summary>
    public static class NewCarModelBridge
    {
        private const string SetResource = "NewCarModelSet";
        private const BindingFlags Field = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Register()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            var set = Resources.Load<NewCarModelSet>(SetResource);
            if (set == null || !set.active) return;
            int changed = 0;
            changed += ApplyTraffic(set);
            changed += ApplyPrewarm(set);
            changed += ApplyRace(set);
            changed += ApplyMissionAndServices(set);
            if (set.replacePlacedCars) changed += ReplacePlacedCars(scene, set);
            if (changed > 0) Debug.Log($"[{nameof(NewCarModelBridge)}] {changed} car references in '{scene.name}' now use the car model set (older and new models).");
        }

        private static int ApplyTraffic(NewCarModelSet set)
        {
            int n = 0;
            foreach (TSTrafficSpawner spawner in Object.FindObjectsByType<TSTrafficSpawner>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                var list = new List<TSTrafficSpawner.TSSpawnVehicles>();
                if (spawner.cars != null)
                    foreach (var entry in spawner.cars)
                        if (entry != null && entry.cars != null && entry.cars.name.Contains("Bike")) list.Add(entry);
                foreach (NewCarModelSet.TrafficCar car in set.traffic)
                    if (car.prefab != null) list.Add(new TSTrafficSpawner.TSSpawnVehicles { cars = car.prefab, frequency = Mathf.Max(1, car.frequency) });
                spawner.cars = list.ToArray();
                n++;
            }
            return n;
        }

        private static int ApplyPrewarm(NewCarModelSet set)
        {
            int n = 0;
            FieldInfo field = typeof(TrafficTakeoverManager).GetField("prewarmedPrefabs", Field);
            if (field == null) return 0;
            foreach (TrafficTakeoverManager manager in Object.FindObjectsByType<TrafficTakeoverManager>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                var list = new List<RCCVehicleAdapter>();
                if (field.GetValue(manager) is RCCVehicleAdapter[] old)
                    foreach (RCCVehicleAdapter prefab in old)
                        if (prefab != null && prefab.name.Contains("Bike")) list.Add(prefab);
                foreach (RCCVehicleAdapter prefab in set.prewarmed) if (prefab != null) list.Add(prefab);
                field.SetValue(manager, list.ToArray());
                n++;
            }
            return n;
        }

        private static int ApplyRace(NewCarModelSet set)
        {
            if (set.raceOpponents.Length == 0) return 0;
            int n = 0;
            FieldInfo field = typeof(RaceManager).GetField("opponentPrefabs", Field);
            if (field == null) return 0;
            foreach (RaceManager race in Object.FindObjectsByType<RaceManager>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                field.SetValue(race, set.raceOpponents.Clone());
                n++;
            }
            return n;
        }

        private static int ApplyMissionAndServices(NewCarModelSet set)
        {
            int n = 0;
            foreach (IntroMission intro in Object.FindObjectsByType<IntroMission>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (set.introCar != null) intro.carPrefab = set.introCar;
                if (set.introMiaCar != null) intro.miaCarPrefab = set.introMiaCar;
                n++;
            }
            foreach (TaxiService taxi in Object.FindObjectsByType<TaxiService>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (set.taxiServiceCar != null) taxi.taxiPrefab = set.taxiServiceCar;
                n++;
            }
            FieldInfo carField = typeof(PoliceDispatcher).GetField("carPrefab", Field);
            if (carField != null && set.policeCar != null)
                foreach (PoliceDispatcher dispatcher in Object.FindObjectsByType<PoliceDispatcher>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                {
                    carField.SetValue(dispatcher, set.policeCar);
                    n++;
                }
            return n;
        }

        // Older drivable cars placed in the scene: of each older model's instances (ordered by position, so the choice is the same on
        // every load) every Nth gets the new car at the same spot, under the same parent; the others stay.
        private static int ReplacePlacedCars(Scene scene, NewCarModelSet set)
        {
            var map = new Dictionary<string, RCCVehicleAdapter>();
            foreach (NewCarModelSet.PlacedReplacement r in set.placed)
                if (!string.IsNullOrEmpty(r.oldPrefabName) && r.newPrefab != null) map[r.oldPrefabName] = r.newPrefab;
            if (map.Count == 0) return 0;
            var byModel = new Dictionary<string, List<RCCVehicleAdapter>>();
            foreach (RCCVehicleAdapter car in Object.FindObjectsByType<RCCVehicleAdapter>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (car.gameObject.scene != scene) continue;
                string baseName = car.name;
                int cut = baseName.IndexOf(" (");
                if (cut > 0) baseName = baseName.Substring(0, cut);
                if (!map.ContainsKey(baseName)) continue;
                if (!byModel.TryGetValue(baseName, out List<RCCVehicleAdapter> list)) byModel[baseName] = list = new List<RCCVehicleAdapter>();
                list.Add(car);
            }
            int every = Mathf.Max(1, set.placedEvery);
            int n = 0;
            foreach (KeyValuePair<string, List<RCCVehicleAdapter>> model in byModel)
            {
                List<RCCVehicleAdapter> cars = model.Value;
                cars.Sort(ByPosition);
                RCCVehicleAdapter prefab = map[model.Key];
                for (int i = every - 1; i < cars.Count; i += every) n += Replace(cars[i], prefab);
            }
            return n;
        }

        private static int ByPosition(RCCVehicleAdapter a, RCCVehicleAdapter b)
        {
            Vector3 p = a.transform.position, q = b.transform.position;
            int x = p.x.CompareTo(q.x);
            return x != 0 ? x : p.z.CompareTo(q.z);
        }

        private static int Replace(RCCVehicleAdapter car, RCCVehicleAdapter prefab)
        {
            Transform old = car.transform;
            RCCVehicleAdapter replacement = Object.Instantiate(prefab, old.position, old.rotation, old.parent);
            replacement.name = prefab.name;
            replacement.gameObject.SetActive(car.gameObject.activeSelf);
            car.gameObject.SetActive(false); // no Start for the old car (Destroy happens at the end of the frame)
            Object.Destroy(car.gameObject);
            return 1;
        }
    }
}
