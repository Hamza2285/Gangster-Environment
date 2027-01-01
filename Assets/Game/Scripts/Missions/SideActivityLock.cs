using System.Collections.Generic;
using OpenworldCrime.Interiors;
using OpenworldCrime.Parachute;
using OpenworldCrime.Racing;
using OpenworldCrime.Story.Missions;
using UnityEngine;
using UnityEngine.SceneManagement;

// While a mission is on, everything else in the city is switched off: races, the paramedic job, shops, the car showroom, the
// club, food carts, garages, roof doors, parachutes, aircraft and the shooting range. Their markers on the street go too, and
// all of it comes back when the mission ends. What the mission itself needs stays open: the gun shops in Chapters 3 and 6, the
// showroom, the garage (paint) and the Don's race at their steps of Chapter 5, the Don's helicopter in Chapter 6. And so do all the ways out, so a player who is inside somewhere, or up on a roof, when a mission starts can still leave.
// Starts by itself in the gameplay scene. Races, aircraft and the paramedic job ask Locked; the others are switched off here.
public class SideActivityLock : MonoBehaviour
{
    /// <summary>A mission is being played: no side activity can be started.</summary>
    public static bool Locked { get; private set; }

    /// <summary>The race (RaceId) the mission itself is about to start: offered even while locked. Set and cleared by the mission.</summary>
    public static string MissionRace { get; set; }
    /// <summary>The aircraft the mission itself is about: can be entered even while locked. Set by the mission.</summary>
    public static Component MissionAircraft { get; set; }

    public static bool AllowsRace(RaceDefinition race) => !Locked || race != null && MissionRace != null && race.RaceId == MissionRace;
    public static bool AllowsAircraft(Component aircraft) => !Locked || MissionAircraft != null && aircraft == MissionAircraft;

    // Children of a door that only show the way in (and the "lose the cops" notice, which would switch the door back on).
    static readonly string[] Markers = { "Wanted Notice", "Entry Marker", "Marker Column", "Marker Ring", "Visual", "Open" };

    // What is off because of the lock, so only that is switched back on.
    readonly Dictionary<Behaviour, List<GameObject>> shut = new Dictionary<Behaviour, List<GameObject>>();
    readonly List<Behaviour> places = new List<Behaviour>();
    PackageDropMission packageDrop;
    HitListMission hitList;
    DeliveryMission delivery;
    ShowroomRaceMission showroomRace;
    BetrayalMission betrayal;
    float nextCheck;
    Needs openNow;
    bool rescan = true;

    // Places the mission of the moment sends the player to.
    [System.Flags] enum Needs { None = 0, GunShop = 1, Showroom = 2, Garage = 4 }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics()
    {
        Locked = false;
        MissionRace = null;
        MissionAircraft = null;
        SceneManager.sceneLoaded -= HandleSceneLoaded;
        SceneManager.sceneLoaded += HandleSceneLoaded;
    }

    static void HandleSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        var current = FindFirstObjectByType<SideActivityLock>();
        if (current != null) { current.rescan = true; return; }   // an interior came in: the range is in one
        if (FindFirstObjectByType<RaceManager>(FindObjectsInactive.Include) != null || FindFirstObjectByType<MiaRideMission>(FindObjectsInactive.Include) != null)
            new GameObject("Side Activity Lock").AddComponent<SideActivityLock>();
    }

    void OnDestroy() => Locked = false;

    void Update()
    {
        if (Time.unscaledTime < nextCheck) return;
        nextCheck = Time.unscaledTime + 0.25f;

        bool on = MissionOn();
        Needs needs = on ? MissionNeeds() : Needs.None;
        if (on == Locked && needs == openNow && !rescan) return;
        Locked = on;
        openNow = needs;
        if (rescan) { rescan = false; FindPlaces(); }
        foreach (var place in places)
            if (place != null) Set(place, on && (needs & NeedOf(place)) == 0);
        if (!RaceManager.IsRaceActive)
            foreach (var race in FindObjectsByType<RaceStartPoint>(FindObjectsSortMode.None)) race.SetMarkerShown(!on);
    }

    bool MissionOn()
    {
        if (packageDrop == null) packageDrop = FindFirstObjectByType<PackageDropMission>();
        if (hitList == null) hitList = FindFirstObjectByType<HitListMission>();
        if (delivery == null) delivery = FindFirstObjectByType<DeliveryMission>();
        if (showroomRace == null) showroomRace = FindFirstObjectByType<ShowroomRaceMission>();
        if (betrayal == null) betrayal = FindFirstObjectByType<BetrayalMission>();
        if (IntroMission.Active || MiaRideMission.Riding || AmbulanceMission.Instance != null && AmbulanceMission.Instance.Running) return true;
        // One of the Don's jobs waiting at its "EM" marker has not started: the city stays open until the player goes there.
        // (Waiting is part of its run, so without this the shops stayed shut nearly all the time between two jobs.)
        if (DonJobMeeting.WaitingAt.HasValue) return false;
        return packageDrop != null && packageDrop.IsRunning
            || hitList != null && hitList.InProgress
            || delivery != null && delivery.InProgress
            || showroomRace != null && showroomRace.InProgress
            || betrayal != null && betrayal.IsRunning;
    }

    Needs MissionNeeds()
    {
        var needs = Needs.None;
        if (hitList != null && hitList.IsRunning) needs |= Needs.GunShop;     // Chapter 3: buying the gun is the mission
        if (betrayal != null && betrayal.IsRunning) needs |= Needs.GunShop;   // Chapter 6: a fight with the police, maybe with no bullets left
        if (showroomRace != null && showroomRace.IsRunning)
        {
            if (showroomRace.CurrentCheckpoint == ShowroomRaceMission.Checkpoint.Showroom) needs |= Needs.Showroom;
            if (showroomRace.CurrentCheckpoint == ShowroomRaceMission.Checkpoint.Paint) needs |= Needs.Garage;
        }
        return needs;
    }

    static Needs NeedOf(Behaviour place)
    {
        if (place is ShowroomEntrance) return Needs.Showroom;
        if (place is GarageRepairShop) return Needs.Garage;
        return place is ShopEntrance shop && shop.InteriorSceneName == GunShopStoryLock.GunShopScene ? Needs.GunShop : Needs.None;
    }

    void FindPlaces()
    {
        places.Clear();
        Add<ShopEntrance>();
        Add<ClothingStoreEntrance>();
        Add<ShowroomEntrance>();
        Add<FoodStall>();
        Add<GarageRepairShop>();
        Add<ParachutePickup>();
        Add<OpenworldCrime.Range.RangeLane>();
        // Roof doors: the way up only, so nobody is stuck on a roof.
        foreach (var door in FindObjectsByType<RooftopDoor>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            if (door.Destination != null && door.Destination.position.y > door.transform.position.y) places.Add(door);
    }

    void Add<T>() where T : Behaviour => places.AddRange(FindObjectsByType<T>(FindObjectsInactive.Include, FindObjectsSortMode.None));

    void Set(Behaviour place, bool off)
    {
        if (off == shut.ContainsKey(place)) return;
        List<GameObject> markers;
        if (off)
        {
            markers = new List<GameObject>();
            // The markers first: the wanted notice hands the door back as it goes off.
            foreach (string name in Markers)
            {
                var child = place.transform.Find(name);
                if (child == null || !child.gameObject.activeSelf) continue;
                child.gameObject.SetActive(false);
                markers.Add(child.gameObject);
            }
            if (place.enabled)
            {
                place.enabled = false;
                shut.Add(place, markers);
                return;
            }
            // Shut already (the story's own gun shop lock): not ours to open later, so it is left as it was.
        }
        else
        {
            markers = shut[place];
            shut.Remove(place);
            place.enabled = true;
        }
        foreach (var marker in markers) if (marker != null) marker.SetActive(true);
    }
}
