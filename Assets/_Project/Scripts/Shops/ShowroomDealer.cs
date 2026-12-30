using System;
using System.Collections;
using OpenworldCrime.Economy;
using OpenworldCrime.Player;
using OpenworldCrime.Vehicles;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace OpenworldCrime.Shops
{
    /// <summary>
    /// Makes the car showroom sell its cars (scene-level system under ///Manager///, not a Singleton). The showroom itself
    /// (Hamza's interior scene, travel, cards, story lock) is not changed: when its interior scene loads, this dresses the bays
    /// named in the <see cref="ShowroomCatalog"/> (the showroom-exclusive cars replace some display models, and their cards'
    /// text), shows a BUY button (touch, or <see cref="buyKey"/>) at the car the player stands at, takes the money
    /// (<see cref="MoneyManager"/>; nothing when a <see cref="Sponsor"/> pays, e.g. Don Emelio in Chapter 5), walks the player
    /// out and puts him at the wheel of the new car on the street outside. Raises <see cref="OnCarBought"/>.
    /// Update only runs while the player is inside the showroom.
    /// </summary>
    [DisallowMultipleComponent]
    public class ShowroomDealer : MonoBehaviour
    {
        public const string PrefabResource = "Shops/ShowroomDealer";

        [SerializeField] private ShowroomCatalog catalog;
        [Tooltip("The BUY button screen (made at start-up).")]
        [SerializeField] private ShowroomBuyView viewPrefab;
        [Tooltip("Name of the showroom interior scene (ShowroomTravel.showroomScene).")]
        [SerializeField] private string interiorScene = "Car Showroom Interior";
        [Tooltip("Keyboard key for BUY (the touch button works too).")]
        [SerializeField] private KeyCode buyKey = KeyCode.Y;
        [Tooltip("Height difference (m) above which a bay is on the other floor.")]
        [SerializeField, Min(0.5f)] private float floorTolerance = 2f;

        /// <summary>A car was bought: its catalog entry, its index in the catalog and the car now at the player's hands.</summary>
        public static event Action<ShowroomCatalog.Entry, int, RCCVehicleAdapter> OnCarBought;

        /// <summary>Who pays for the next car (null: the player pays). Set and cleared by the story (Chapter 5: "THE DON").</summary>
        public static string Sponsor { get; private set; }

        public static void SetSponsor(string who) => Sponsor = string.IsNullOrEmpty(who) ? null : who;

        public ShowroomCatalog Catalog => catalog;

        private ShowroomBuyView view;
        private int nearest = -1;

        /// <summary>Ends the name of every bought car: getting in it is not a theft (CrimeReporter).</summary>
        public const string BoughtSuffix = " (Bought)";

        private bool buying;
        private string lastShown;
        // What the button shows for each catalog entry (from the bay's own card where the catalog does not dress it).
        private string[] shownNames = new string[0];
        private int[] shownPrices = new int[0];

        private void Awake()
        {
            if (catalog == null) Debug.LogError($"[{nameof(ShowroomDealer)}] No catalog on '{name}': the showroom sells nothing.", this);
            if (viewPrefab != null)
            {
                view = Instantiate(viewPrefab, transform);
                view.name = viewPrefab.name;
                view.Hide();
                view.OnBuyPressed += HandleBuyPressed;
            }
            // Subscribed for the object's lifetime: "enabled" only switches Update on while the player is inside.
            SceneManager.sceneLoaded += HandleSceneLoaded;
            SceneManager.sceneUnloaded += HandleSceneUnloaded;
            enabled = false;
        }

        private void OnDestroy()
        {
            SceneManager.sceneLoaded -= HandleSceneLoaded;
            SceneManager.sceneUnloaded -= HandleSceneUnloaded;
            if (view != null) view.OnBuyPressed -= HandleBuyPressed;
        }

        private void HandleSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (scene.name != interiorScene || catalog == null) return;
            DressBays();
            nearest = -1;
            lastShown = null;
            enabled = true;
        }

        private void HandleSceneUnloaded(Scene scene)
        {
            if (scene.name != interiorScene) return;
            enabled = false;
            if (view != null) view.Hide();
        }

        // The catalog's display models and card text on the bays it dresses (the interior is reloaded on every visit). A bay
        // that keeps its own model keeps its own card too: its name and price are read from it.
        private void DressBays()
        {
            int count = catalog.Cars.Count;
            if (shownNames.Length != count) { shownNames = new string[count]; shownPrices = new int[count]; }
            for (int i = 0; i < count; i++) { shownNames[i] = catalog.Cars[i].displayName; shownPrices[i] = catalog.Cars[i].price; }
            foreach (ShowroomCar bay in ShowroomCar.All)
            {
                int index = catalog.IndexOfBay(bay.name);
                ShowroomCatalog.Entry entry = catalog.Get(index);
                if (entry == null) continue;
                if (entry.displayPrefab == null)
                {
                    shownNames[index] = bay.displayName;
                    shownPrices[index] = bay.price;
                    continue;
                }
                bay.displayName = entry.displayName;
                bay.carClass = entry.exclusive ? entry.carClass + "  •  SHOWROOM ONLY" : entry.carClass;
                bay.drive = entry.drive;
                bay.price = entry.price;
                bay.topSpeed = entry.topSpeed;
                bay.zeroToHundred = entry.zeroToHundred;
                bay.speedRating = entry.speedRating;
                bay.acceleration = entry.acceleration;
                bay.handling = entry.handling;
                bay.braking = entry.braking;
                // Its own model hidden, the exclusive car on the turntable in its place.
                foreach (Renderer r in bay.GetComponentsInChildren<Renderer>(true)) r.enabled = false;
                // Solid in the new car's shape, not the hidden one's.
                if (entry.displayPrefab.GetComponentInChildren<Collider>(true) != null)
                    foreach (Collider c in bay.GetComponentsInChildren<Collider>(true)) if (!c.isTrigger) c.enabled = false;
                GameObject model = Instantiate(entry.displayPrefab, bay.transform);
                model.name = entry.displayPrefab.name;
                model.transform.localPosition = Vector3.zero;
                model.transform.localRotation = Quaternion.identity;
                var paint = model.GetComponent<VehiclePaintVariants>();
                if (paint != null && entry.colourIndex >= 0) paint.ApplyVariant(entry.colourIndex);
            }
        }

        private void Update()
        {
            ShowroomTravel travel = ShowroomTravel.Instance;
            if (travel == null || !travel.Inside || buying || view == null) { if (view != null && !buying) view.Hide(); return; }
            IGamePlayer player = GamePlayer.Current;
            int found = player != null ? NearestBay(player.transform.position) : -1;
            if (found != nearest || ShownText(found) != lastShown)
            {
                nearest = found;
                lastShown = ShownText(found);
                ShowroomCatalog.Entry entry = catalog.Get(found);
                if (entry == null) view.Hide();
                else view.Show(shownNames[found], lastShown, Sponsor != null || CanAfford(shownPrices[found]));
            }
            if (nearest >= 0 && !travel.Busy && Input.GetKeyDown(buyKey)) HandleBuyPressed();
        }

        private string ShownText(int index)
        {
            ShowroomCatalog.Entry entry = catalog.Get(index);
            if (entry == null) return null;
            return Sponsor != null ? "PAID BY " + Sponsor : "$" + shownPrices[index].ToString("N0");
        }

        private static bool CanAfford(int price) => MoneyManager.Instance != null && MoneyManager.Instance.CanAfford(price);

        // The bay the player stands at (the same rule as the showroom's info card), only cars the catalog sells.
        private int NearestBay(Vector3 at)
        {
            int best = -1;
            float bestDistance = float.MaxValue;
            foreach (ShowroomCar bay in ShowroomCar.All)
            {
                int index = catalog.IndexOfBay(bay.name);
                ShowroomCatalog.Entry entry = catalog.Get(index);
                if (entry == null || entry.drivablePrefab == null) continue;
                Vector3 centre = bay.BayCentreWorld;
                if (Mathf.Abs(at.y - centre.y) > floorTolerance) continue;
                float d = Vector2.Distance(new Vector2(at.x, at.z), new Vector2(centre.x, centre.z));
                if (d < bay.showRadius && d < bestDistance) { bestDistance = d; best = index; }
            }
            return best;
        }

        private void HandleBuyPressed()
        {
            if (buying || nearest < 0) return;
            ShowroomCatalog.Entry entry = catalog.Get(nearest);
            if (entry == null) return;
            if (Sponsor == null)
            {
                MoneyManager money = MoneyManager.Instance;
                if (money == null || !money.TrySpend(shownPrices[nearest]))
                {
                    OpenworldCrime.Story.Missions.MissionHud.ShowNotice("SHOWROOM", "Not enough money for the " + shownNames[nearest] + ".", 3f);
                    return;
                }
            }
            StartCoroutine(Deliver(entry, nearest));
        }

        // Out through the front door, the new car at the kerb, the player at its wheel.
        private IEnumerator Deliver(ShowroomCatalog.Entry entry, int index)
        {
            buying = true;
            view.Hide();
            ShowroomTravel travel = ShowroomTravel.Instance;
            travel.Exit();
            float waited = 0f;
            while ((travel.Inside || travel.Busy) && waited < 15f) { waited += Time.unscaledDeltaTime; yield return null; }
            yield return null;

            RCCVehicleAdapter car = SpawnOutside(entry, GamePlayer.Current.transform);
            if (car != null)
            {
                yield return new WaitForFixedUpdate();
                var interaction = GamePlayer.Current.transform.GetComponent<PlayerVehicleInteraction>();
                if (interaction != null && interaction.State == VehicleInteractionState.OnFoot) interaction.EnterInstant(car);
                OpenworldCrime.Story.Missions.MissionHud.ShowNotice("SHOWROOM", "The " + shownNames[index] + " is yours. Call it with the phone's Cars app.", 4f);
                // Kept for the phone's Cars app; this is his car out in the city now.
                OwnedCars.Bought(index, shownNames[index], car);
                OnCarBought?.Invoke(entry, index, car);
            }
            buying = false;
            enabled = false;
        }

        /// <summary>
        /// A catalog car on the kerb lane by a point (the showroom door; also used by the story to give the car back on a
        /// retry). Null when the entry has no drivable car.
        /// </summary>
        public static RCCVehicleAdapter SpawnCar(ShowroomCatalog.Entry entry, Vector3 position, float yaw)
        {
            if (entry == null || entry.drivablePrefab == null) return null;
            GameObject go = Instantiate(entry.drivablePrefab, position + Vector3.up * 0.2f, Quaternion.Euler(0f, yaw, 0f));
            go.name = entry.drivablePrefab.name + BoughtSuffix;
            var paint = go.GetComponent<VehiclePaintVariants>();
            if (paint != null && entry.colourIndex >= 0) paint.ApplyVariant(entry.colourIndex);
            var car = go.GetComponent<RCCVehicleAdapter>();
            if (car == null)
            {
                Debug.LogError($"[{nameof(ShowroomDealer)}] '{entry.drivablePrefab.name}' has no RCCVehicleAdapter.");
                Destroy(go);
            }
            return car;
        }

        /// <summary>The kerb-lane spot by a point, facing along the lane (the point itself when there is no road network).</summary>
        public static void KerbSpot(Vector3 near, out Vector3 position, out float yaw)
        {
            position = near;
            yaw = 0f;
            RoadNetwork roads = RoadNetwork.Instance;
            if (roads != null && roads.TryFindCurbStop(near, out RoadNetwork.RoadPoint stop))
            {
                position = stop.position;
                Vector3 d = stop.direction;
                d.y = 0f;
                if (d.sqrMagnitude > 0.001f) yaw = Quaternion.LookRotation(d).eulerAngles.y;
            }
        }

        /// <summary>As <see cref="KerbSpot"/>, but the next free stretch of the kerb when another car (the one the player came
        /// in, a parked one) already stands there.</summary>
        public static void FreeKerbSpot(Vector3 near, RCCVehicleAdapter ignore, out Vector3 position, out float yaw)
        {
            KerbSpot(near, out position, out yaw);
            if (SpotFree(position, yaw, ignore)) return;
            Vector3 along = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
            foreach (float step in new[] { 8f, -8f, 14f, -14f, 21f, -21f })
            {
                KerbSpot(position + along * step, out Vector3 at, out float heading);
                if (!SpotFree(at, heading, ignore)) continue;
                position = at;
                yaw = heading;
                return;
            }
        }

        // No car but the traffic (which is sent away) where a car of about 5 x 2.2 m would stand, with a little room around it.
        private static bool SpotFree(Vector3 at, float yaw, RCCVehicleAdapter ignore)
        {
            foreach (Collider hit in Physics.OverlapBox(at + Vector3.up, new Vector3(1.7f, 0.9f, 3.4f), Quaternion.Euler(0f, yaw, 0f), ~0, QueryTriggerInteraction.Ignore))
            {
                RCCVehicleAdapter other = hit.GetComponentInParent<RCCVehicleAdapter>();
                if (other != null && other != ignore && other.GetComponent<TSTrafficAI>() == null) return false;
            }
            return true;
        }

        private static RCCVehicleAdapter SpawnOutside(ShowroomCatalog.Entry entry, Transform player)
        {
            FreeKerbSpot(player.position, null, out Vector3 at, out float yaw);
            ClearTrafficAround(at, 9f);
            return SpawnCar(entry, at, yaw);
        }

        /// <summary>Sends the traffic away from around a point (a car is about to be put there).</summary>
        public static void ClearTrafficAround(Vector3 around, float radius)
        {
            float sqr = radius * radius;
            foreach (TSTrafficAI ai in FindObjectsByType<TSTrafficAI>(FindObjectsSortMode.None))
            {
                if (ai == null || !ai.gameObject.activeInHierarchy) continue;
                Vector3 d = ai.transform.position - around;
                d.y = 0f;
                if (d.sqrMagnitude <= sqr) ai.Disable(true, true);
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            OnCarBought = null;
            Sponsor = null;
        }

#if UNITY_EDITOR
        public void EditorSetup(ShowroomCatalog showroomCatalog, ShowroomBuyView buyView)
        {
            catalog = showroomCatalog;
            viewPrefab = buyView;
        }
#endif
    }
}
