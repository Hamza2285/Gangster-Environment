using System.Collections;
using UnityEngine;

namespace OpenworldCrime.Story.Missions
{
    /// <summary>
    /// The step between the opening mission (the chase and Mia's call) and Chapter 2 (the boat): Jason's health is low after the
    /// chase, so he has to eat at a food cart. The food carts appear on the maps, the map guide (<see cref="MapTutorial"/>) shows
    /// how to open the map and put a waypoint on the nearest cart, the GPS leads there, and once he has eaten the boat mission
    /// starts with a call from an unknown number (<see cref="PackageDropMission"/> waits for <see cref="StoryProgress.FirstMealDone"/>).
    /// Saves from past this point (or Mission 1 ticked in the Missions Manager) skip it and just show the food carts. Added to the
    /// gameplay scene at run time by <see cref="StoryFinaleAddons"/>; needs no data asset.
    /// </summary>
    public class FirstMealStep : CityStoryMission
    {
        private const string FoodLabel = "Food";
        private const string Chapter2Id = "chapter2_package_drop";

        [Tooltip("Health (share of the maximum) Jason is down to until he has eaten.")]
        [SerializeField, Range(0.1f, 0.6f)] private float lowHealth = 0.3f;
        [Tooltip("Seconds after Mia's call before the step starts.")]
        [SerializeField] private float afterCall = 2f;
        [Tooltip("Metres from the cart at which the objective turns into 'buy food'.")]
        [SerializeField] private float nearCart = 20f;

        private const string ObjectiveLow = "Your health is low. Eat at a food cart to get it back.";
        private const string ObjectiveMap = "Open the map and find a food cart.";
        private const string ObjectiveGo = "Go to the food cart.";
        private const string ObjectiveBuy = "Buy food at the cart and eat it.";

        private bool eaten;
        private MapTutorial mapTutorial;

        private void Start()
        {
            // Past this point already: the carts are on the map, nothing to play.
            if (!StoryProgress.FirstMealDone && StoryProgress.IsMissionDone(Chapter2Id)) StoryProgress.SetFirstMealDone(true);
            if (StoryProgress.FirstMealDone) { ShowFoodOnMaps(); return; }
            StartCoroutine(Run());
        }

        protected override void OnEnable()
        {
            base.OnEnable();
            FoodStall.OnMealEaten += HandleMealEaten;
        }

        protected override void OnDisable()
        {
            base.OnDisable();
            FoodStall.OnMealEaten -= HandleMealEaten;
        }

        private void OnDestroy()
        {
            closing = true;
            if (mapTutorial != null) Destroy(mapTutorial);
        }

        private void HandleMealEaten(FoodStall stall) => eaten = true;

        /// <summary>The food carts' icons on the minimap and the full map (they are hidden like every place until the story opens them).</summary>
        public static void ShowFoodOnMaps()
        {
            foreach (MapIcon icon in Object.FindObjectsByType<MapIcon>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (icon != null && icon.label == FoodLabel) icon.storyUnlocked = true;
        }

        /// <summary>Testing: plays the step now (from the low health), whatever the saved progress says.</summary>
        [ContextMenu("Begin Now")]
        public void Begin()
        {
            StopAllCoroutines();
            StoryProgress.SetFirstMealDone(false);
            StartCoroutine(Run(true));
        }

        private IEnumerator Run(bool now = false)
        {
            var poll = new WaitForSecondsRealtime(0.5f);
            if (!now)
            {
                while (OpenworldCrime.UI.Menu.LoadingScreen.CoversGame) yield return poll;
                if (!StoryProgress.IntroMissionDone)
                {
                    // The end of the opening mission: Mia's call, then this.
                    while (!StoryProgress.IntroMissionDone) yield return poll;
                    float waited = 0f;
                    while (!PhoneUI.InCall && waited < 20f) { waited += Time.unscaledDeltaTime; yield return null; }
                    while (PhoneUI.InCall) yield return poll;
                }
                yield return new WaitForSecondsRealtime(afterCall);
            }
            yield return MissionHud.WhilePolice(PlayerReady);
            while (!PlayerReady()) yield return poll;

            // 1. Low health after the chase. It stays low (no slow refill) until he has eaten.
            eaten = false;
            HoldHealthLow();
            MissionHud.ShowBanner("HEALTH LOW", "Eat something at a food cart", 3.5f);
            MissionHud.SetObjective(ObjectiveLow);
            ShowFoodOnMaps();
            var money = Economy.MoneyManager.Instance;
            FoodStall cart = NearestCart();
            if (money != null && cart != null && money.Balance < cart.price) money.Add(cart.price - money.Balance);
            yield return new WaitForSeconds(3.5f);

            // 2. The map: open it, put a waypoint on the cart (the guide), then the GPS leads there.
            if (!MapTutorial.Done && cart != null)
                mapTutorial = MapTutorial.Begin(gameObject, cart.transform.position, "the food cart", "food icon", "food refills your health", 0.2f);
            bool pinned = false;
            while (!eaten)
            {
                if (PlayerReady())
                {
                    HoldHealthLow();
                    if (cart == null) cart = NearestCart();   // (the same cart all the way: the guide and the waypoint point at it)
                    if (cart != null)
                    {
                        // The waypoint stays on the cart once the guide is done (or there was none, or he is there already).
                        bool guideDone = mapTutorial == null || MapTutorial.Done;
                        float distance = Flat(driver.transform.position - cart.transform.position);
                        if (guideDone || distance < nearCart * 2f) { KeepWaypoint(cart.transform.position); pinned = true; }
                        MissionHud.SetObjective(!guideDone && distance >= nearCart ? ObjectiveMap
                            : distance < nearCart ? ObjectiveBuy : ObjectiveGo);
                    }
                }
                yield return null;
            }

            // 3. Eaten: the health is back (the cart refilled it), on to the boat mission.
            if (mapTutorial != null) Destroy(mapTutorial);
            mapTutorial = null;
            if (!MapTutorial.Done) { PlayerPrefs.SetInt(MapTutorial.DoneKey, 1); PlayerPrefs.Save(); }
            if (pinned) ClearWaypoint();
            MissionHud.SetObjective("");
            MissionHud.ShowBanner("HEALTH RESTORED", "Food carts are on your map now", 3.5f);
            StoryProgress.SetFirstMealDone(true);
        }

        private void HoldHealthLow()
        {
            var health = driver != null ? driver.GetComponent<OpenworldCrime.Player.PlayerHealth>() : null;
            if (health == null || health.IsDead || health.MaxHealth <= 0f) return;
            float low = Mathf.Round(health.MaxHealth * lowHealth);
            if (health.CurrentHealth > low + 0.5f) health.SetHealth(low);
        }

        // The nearest food cart that is switched on (the cart's order spot carries the FoodStall).
        private FoodStall NearestCart()
        {
            if (!FindPlayer()) return null;
            Vector3 from = driver.transform.position;
            FoodStall best = null;
            float bestDistance = float.MaxValue;
            foreach (FoodStall stall in Object.FindObjectsByType<FoodStall>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            {
                if (!stall.isActiveAndEnabled) continue;
                float d = Flat(stall.transform.position - from);
                if (d < bestDistance) { bestDistance = d; best = stall; }
            }
            return best;
        }
    }
}
