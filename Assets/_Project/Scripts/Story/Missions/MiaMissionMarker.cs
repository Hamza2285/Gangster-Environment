using OpenworldCrime.Player;
using UnityEngine;

namespace OpenworldCrime.Story.Missions
{
    /// <summary>
    /// Mia's place in the city: a pink ground marker with the "M" badge on the maps. Drive up to it and Mia gets in for a ride
    /// (MiaRideMission, no phone call). Opened by Chapter 3 after her first ride (<see cref="StoryProgress.MiaMissionsUnlocked"/>);
    /// out of sight while a mission or a ride is on. On foot, or while a mission holds the GPS, a short message says why not now.
    /// Loaded from Resources at run time by <see cref="StoryFinaleAddons"/>; the marker and its badge are a child ("Marker").
    /// </summary>
    public class MiaMissionMarker : MonoBehaviour
    {
        public const string ResourcePath = "Story/MiaMissionMarker";

        public static MiaMissionMarker Instance { get; private set; }

        /// <summary>Shown even while a mission is on: its map guide is pointing at it (set by the mission that shows the guide).</summary>
        public static bool ShowForGuide { get; set; }

        [Tooltip("The marker with its map badge, shown only while a ride can be started.")]
        [SerializeField] private GameObject marker;
        [Tooltip("Metres from the marker at which Mia gets in.")]
        [SerializeField] private float radius = 7f;

        private bool told;   // the "why not now" message was shown on this visit

        /// <summary>Where Mia waits (the marker's place).</summary>
        public Vector3 Position => transform.position;
        /// <summary>The marker is up, so a ride can be started here.</summary>
        public bool Shown => marker != null && marker.activeSelf;
        /// <summary>Metres from the marker at which Mia gets in.</summary>
        public float Radius => radius;

        private void Awake() => Instance = this;

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        private void Update()
        {
            bool shown = StoryProgress.MiaMissionsUnlocked && (!SideActivityLock.Locked || ShowForGuide) && !MiaRideMission.Running;
            if (marker != null && marker.activeSelf != shown) marker.SetActive(shown);
            if (!shown || PlayableCharacter.CurrentId != "jason") { told = false; return; }

            IGamePlayer player = GamePlayer.Current;
            if (player == null || GamePlayer.MenuOpen) return;
            Vector3 d = player.transform.position - transform.position;
            d.y = 0f;
            if (d.magnitude > radius || Mathf.Abs(player.transform.position.y - transform.position.y) > 6f) { told = false; return; }

            var driver = player.transform.GetComponent<PlayerVehicleInteraction>();
            bool inCar = driver != null && driver.State == VehicleInteractionState.InVehicle
                         && !(driver.CurrentVehicle is OpenworldCrime.Vehicles.IFlyingVehicle);
            var gps = WaypointSystem.Instance;
            if (gps != null && gps.Pinned) Tell("Finish the job you are on first - then Mia needs a ride");
            else if (!inCar) Tell("Come back in a car - Mia needs a ride");
            else if (OpenworldCrime.Police.WantedManager.IsPlayerWanted) Tell("Lose the cops first - then Mia gets in");
            else if (MiaRideMission.Instance != null && MiaRideMission.Instance.StartAt(transform.position)) told = false;
        }

        private void Tell(string text)
        {
            if (told) return;
            told = true;
            if (GameMapUI.Instance != null) GameMapUI.Instance.ShowMessage(text, 3.5f, "MIA");
        }
    }
}
