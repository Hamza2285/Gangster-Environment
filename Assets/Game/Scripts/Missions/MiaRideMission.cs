using System.Collections;
using System.Collections.Generic;
using OpenworldCrime.Pedestrians;
using OpenworldCrime.Player;
using OpenworldCrime.Police;
using OpenworldCrime.Vehicles;
using UnityEngine;
using UnityEngine.UI;

// Switched off for now: randomCalls (Inspector) is false, so she never calls.
// Side mission "Mia's ride". Some minutes into free roam (after the intro, while Jason is playing and nothing else is on) Mia
// phones: she wants a lift to the clothes store. Answered (Enter / tap):
// 1. she waits on a pavement somewhere in the city - marker, route, a time limit to get there in a car;
// 2. stopped near her: a short cutscene, she runs round whatever is in the way to the passenger door, opens it and gets in;
//    they talk on the way;
// 3. stopped at the clothing store: another one, she gets out and walks off, the screen blinks and she is gone: cash, more for
//    a quick ride.
// It fails (her line, she leaves) if he is too late, wrecks the car with her in it, gets the cops on them, or leaves her in the
// car. A missed call (not answered in time) or a failure: she calls again later. Every line has a recording (voices[] by line).
// Built and wired by Game/Mia Ride Mission Setup.
public class MiaRideMission : MonoBehaviour
{
    public static MiaRideMission Instance { get; private set; }
    public static bool Running => Instance != null && Instance.stage != Stage.Idle;
    /// <summary>The ride itself is on (the call has been answered).</summary>
    public static bool Riding => Instance != null && Instance.stage > Stage.Ringing;
    /// <summary>The door of the clothes store of the last ride, and the kerb where she got out.</summary>
    public Vector3 StoreDoor => storeDoor;
    public Vector3 StoreStop => storeStop;

    /// <summary>
    /// A story mission's own drop-off: the next rides end at this door (she gets out at the kerb nearest its exit point) instead of
    /// a clothes store, with this name in "Drop Mia at ...". ClearDestination() goes back to the clothes stores.
    /// </summary>
    public void SetDestination(Transform door, Transform exit, string placeName)
    {
        destinationDoor = door;
        destinationExit = exit;
        destinationName = placeName;
    }

    public void ClearDestination() => SetDestination(null, null, null);

    [Header("When she calls (seconds of free roam)")]
    [Tooltip("Off: Mia never phones on her own, so the ride never starts (Call Now in the component menu still works for testing).")]
    public bool randomCalls = false;
    public Vector2 firstCallAfter = new Vector2(120f, 300f);
    public Vector2 nextCallAfter = new Vector2(420f, 900f);
    [Tooltip("After a missed call or a failed ride.")]
    public Vector2 retryAfter = new Vector2(240f, 480f);
    [Tooltip("Seconds the phone rings before it is a missed call.")]
    public float ringSeconds = 25f;

    [Header("Where")]
    [Tooltip("Pavement spots of the city (the pedestrians' spot data): she waits at one of these.")]
    public AmbientSpotData spots;
    public float pickupMinDistance = 180f, pickupMaxDistance = 520f;
    [Tooltip("The store she goes to is at least this far from where she is picked up (the nearest one beyond it).")]
    public float storeMinDistance = 250f;

    [Header("Rules")]
    [Tooltip("Seconds to reach her: a fixed allowance plus this per metre of the straight distance.")]
    public float pickupBaseSeconds = 50f, pickupSecondsPerMetre = 0.14f;
    [Tooltip("Seconds he may be out of the car with her in it.")]
    public float leftAloneSeconds = 20f;
    [Tooltip("Metres he may walk away from the car with her in it before the ride fails.")]
    public float leaveDistance = 35f;
    /// <summary>A ride ended with Mia dropped off (rides give no money; the story listens for this).</summary>
    public static event System.Action OnRideCompleted;

    [Header("Voices (same order as the lines)")]
    public AudioClip[] voices = new AudioClip[0];

    // Every line of the mission, in the voices' order.
    public static readonly string[] Lines =
    {
        "MIA:  Hey Jason, it's me. You busy?",                                                       // 0  call
        "JASON:  Never too busy for you. What's up?",                                                // 1
        "MIA:  I need a ride to the clothes store. My car's still too hot after last time.",         // 2
        "JASON:  Ha! Fair enough. Where are you?",                                                   // 3
        "MIA:  I'll send you my location. Don't keep me waiting!",                                   // 4
        "MIA:  Took you long enough, handsome.",                                                     // 5  pick-up
        "JASON:  Get in, princess.",                                                                 // 6
        "MIA:  They've got a new collection in! I've been waiting all week.",                        // 7  ride
        "JASON:  So I'm your driver now?",                                                           // 8
        "MIA:  Driver, bodyguard... and you get to carry the bags.",                                 // 9
        "JASON:  Lucky me.",                                                                         // 10
        "MIA:  Thanks, Jason. You're the best.",                                                     // 11 drop-off
        "JASON:  Go on. Don't spend it all in one place.",                                           // 12
        "MIA:  No promises!",                                                                        // 13
        "MIA:  Forget it, Jason, I'll take a cab.",                                                  // 14 fail: late / left alone
        "MIA:  Are you trying to get me killed?! I'm walking!",                                      // 15 fail: wreck
        "MIA:  Cops? Seriously? Let me out, I'll go on my own!",                                     // 16 fail: wanted
    };
    const int CallFirst = 0, CallCount = 5, PickupFirst = 5, RideFirst = 7, DropFirst = 11, FailLate = 14, FailCrash = 15, FailCops = 16;

    enum Stage { Idle, Ringing, ToPickup, Boarding, ToStore, DropOff }
    Stage stage;
    float freeRoam, nextCallAt;
    bool called;

    PlayerVehicleInteraction driver;
    Vector3 pickupSpot, storeDoor, storeStop;
    string storeName;
    Transform destinationDoor, destinationExit;
    string destinationName;
    float pickupDeadline, rideStarted, outOfCarSince = -1f;
    IVehicleController rideVehicle;
    GameObject mia;
    GameObject leaving;      // after a failed ride: walking off on her own, gone once out of sight
    OpenworldCrime.Story.Missions.MissionArrow carArrow;   // over the car while he is out of it with her inside
    CarPassenger passenger;
    AudioSource voice;
    Coroutine talk;

    // HUD
    Canvas hud;
    Text objective, timer, subtitle, banner, bannerSub;
    GameObject objectivePanel;
    Font font;

    void Awake()
    {
        if (Instance != null && Instance != this) { Destroy(this); return; }
        Instance = this;
    }

    void Start()
    {
        ScheduleCall(firstCallAfter);
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
        EndScene();
        HideCarArrow();
        if (leaving != null) Destroy(leaving);
        if (stage != Stage.Idle) { CharacterSwitcher.BlockedReason = null; ClearMarker(); }
    }

    void ScheduleCall(Vector2 range)
    {
        freeRoam = 0f;
        nextCallAt = Random.Range(range.x, range.y);
    }

    /// <summary>
    /// A ride with no call: Jason came to Mia's "M" marker (MiaMissionMarker) and she is waiting right there. False when a ride is
    /// on already or something else is going on (as for a call, except that his own waypoint, not a mission's, is cleared).
    /// </summary>
    public bool StartAt(Vector3 pickup)
    {
        if (stage != Stage.Idle) return false;
        var gps = WaypointSystem.Instance;
        if (gps != null && gps.HasMarker)
        {
            if (gps.Pinned) return false;
            gps.ClearMarker();
        }
        if (!CanStart()) return false;
        driver = GamePlayer.Current.transform.GetComponent<PlayerVehicleInteraction>();
        if (driver == null) return false;
        pickupSpot = Ground(pickup);
        if (!FindStore(pickupSpot)) return false;
        StartCoroutine(Run());
        return true;
    }

    /// <summary>Mia calls now (if nothing else is going on). For testing: right-click the component, Call Now.</summary>
    [ContextMenu("Call Now")]
    public void CallNow()
    {
        if (stage == Stage.Idle && CanStart()) StartCoroutine(Ring());
    }

    /// <summary>
    /// The story's call: rings also while the player has his own route on the map (the story waits for this call, so his route must
    /// not hold it up). His route stays until he answers. True once it is ringing.
    /// </summary>
    public bool CallForStory()
    {
        if (stage == Stage.Idle && CanStart(true)) StartCoroutine(Ring());
        return stage != Stage.Idle;
    }

    // ---------- When ----------

    void Update()
    {
        if (stage != Stage.Idle || !randomCalls) return;
        if (!CanStart()) return;
        freeRoam += Time.deltaTime;
        if (freeRoam >= nextCallAt) StartCoroutine(Ring());
    }

    // Free roam as Jason, after the intro, with nothing else on (no mission, race, chase, menu, interior, call).
    bool CanStart(bool overOwnRoute = false)
    {
        if (PlayerPrefs.GetInt("IntroMissionDone", 0) != 1) return false;
        if (PlayableCharacter.CurrentId != "jason" || GamePlayer.MenuOpen) return false;
        if (PhoneUI.Instance == null || PhoneUI.InCall) return false;
        if (AmbulanceMission.Instance != null && AmbulanceMission.Instance.Running) return false;
        if (OpenworldCrime.Racing.RaceManager.IsRaceActive) return false;
        if (WantedManager.Instance != null && WantedManager.Instance.Stars > 0) return false;
        var interiors = OpenworldCrime.Interiors.InteriorTravelManager.Instance;
        if (interiors != null && interiors.IsInside) return false;
        var gps = WaypointSystem.Instance;
        if (gps != null && gps.HasMarker)   // the player's own route, a mission's (pinned) or a taxi trip's
        {
            var taxi = TaxiService.Instance;
            bool taxiTrip = taxi != null && taxi.CurrentState > TaxiService.State.TaxiWaiting;
            if (!overOwnRoute || gps.Pinned || taxiTrip) return false;
        }
        var player = GamePlayer.Current;
        if (player == null) return false;
        var manager = player.transform.GetComponent<OpenworldCrime.Player.PlayerManager>();
        return manager == null || manager.CurrentState != OpenworldCrime.Player.PlayerState.Dead;
    }

    // ---------- The call ----------

    IEnumerator Ring()
    {
        stage = Stage.Ringing;
        driver = GamePlayer.Current.transform.GetComponent<PlayerVehicleInteraction>();
        if (driver == null || !FindPickup(GamePlayer.Current.transform.position) || !FindStore(pickupSpot))
        {
            stage = Stage.Idle;
            ScheduleCall(retryAfter);
            yield break;
        }
        var phone = PhoneUI.Instance;
        bool answered = false, missed = false;
        var lines = new string[CallCount];
        var clips = new AudioClip[CallCount];
        for (int i = 0; i < CallCount; i++) { lines[i] = Lines[CallFirst + i]; clips[i] = Voice(CallFirst + i); }
        phone.IncomingCall(phone.Mia, lines, () => answered = true, clips, ringSeconds, () => missed = true);
        while (!answered && !missed) yield return null;
        if (missed)
        {
            stage = Stage.Idle;
            Toast("Missed call from Mia");
            ScheduleCall(retryAfter);
            yield break;
        }
        StartCoroutine(Run());
    }

    // ---------- The ride ----------

    IEnumerator Run()
    {
        BuildHud();
        CharacterSwitcher.BlockedReason = "Mia is waiting for you";
        stage = Stage.ToPickup;
        if (leaving != null) Destroy(leaving);
        mia = MakeMia();
        PlaceStanding(pickupSpot, Flat(GamePlayer.Current.transform.position - pickupSpot));
        float distance = Flat(pickupSpot - driver.transform.position).magnitude;
        pickupDeadline = Time.time + pickupBaseSeconds + distance * pickupSecondsPerMetre;
        SetMarker(pickupSpot);
        Banner("MIA'S RIDE", "Pick her up", 3f);
        rideStarted = Time.time;

        // 1. To her.
        while (true)
        {
            if (Dead()) { yield return Fail("You died", -1); yield break; }
            bool wanted = WantedManager.IsPlayerWanted;
            if (wanted) pickupDeadline += Time.deltaTime;   // the clock stands while the police chase him
            float left = pickupDeadline - Time.time;
            if (left <= 0f) { yield return Fail("Too late - Mia took a cab", FailLate); yield break; }
            timer.text = Clock(left);
            var vehicle = InCar();
            float near = Flat(driver.transform.position - pickupSpot).magnitude;
            SetMarker(pickupSpot);
            if (wanted) SetObjective("Lose the cops first");
            else if (vehicle == null) SetObjective(driver.State == VehicleInteractionState.InVehicle ? "Mia needs a car, not a bike" : "Get a car");
            else if (near > 14f) SetObjective("Pick up Mia");
            else SetObjective("Stop next to Mia");
            if (!wanted && vehicle != null && near <= 14f && Speed(vehicle) < 1.5f) { rideVehicle = vehicle; break; }
            FaceToward(driver.transform.position);
            yield return null;
        }

        // 2. She gets in.
        stage = Stage.Boarding;
        timer.text = "";
        SetObjective("");
        ClearMarker();
        Say(PickupFirst, PickupFirst + 1);
        yield return BoardScene();
        if (mia == null) { yield return Fail("Mia couldn't get in", -1); yield break; }

        // 3. To the store.
        stage = Stage.ToStore;
        SetMarker(storeStop);
        var health = (rideVehicle as Component) != null ? (rideVehicle as Component).GetComponent<VehicleHealth>() : null;
        float chatAt = Time.time + 7f, chat2At = -1f;
        while (true)
        {
            if (Dead()) { yield return Fail("You died", -1); yield break; }
            if (rideVehicle == null || (rideVehicle as Component) == null || health != null && health.IsDestroyed)
            { yield return Fail("You wrecked the car", FailCrash, true); yield break; }
            if (WantedManager.Instance != null && WantedManager.Instance.Stars > 0)
            { yield return Fail("Mia doesn't want trouble with the cops", FailCops, true); yield break; }

            bool aboard = driver.State == VehicleInteractionState.InVehicle && driver.CurrentVehicle == rideVehicle;
            if (!aboard)
            {
                if (outOfCarSince < 0f) outOfCarSince = Time.time;
                // A pink arrow over the car: get back in.
                if (carArrow == null && RideBody() != null) carArrow = OpenworldCrime.Story.Missions.MissionArrow.Show(RideBody(), 0.9f, 0.9f);
                float left = leftAloneSeconds - (Time.time - outOfCarSince);
                if (RideBody() != null) SetMarker(RideBody().position);   // the way back to the car
                float away = RideBody() != null ? Flat(driver.transform.position - RideBody().position).magnitude : 0f;
                SetObjective(away > leaveDistance * 0.6f ? "Go back to the car - Mia is waiting" : "Get back in the car");
                timer.text = Clock(Mathf.Max(0f, left));
                if (away > leaveDistance) { HideCarArrow(); yield return Fail("You left Mia behind", FailLate, true); yield break; }
                if (left <= 0f) { HideCarArrow(); yield return Fail("You left Mia waiting", FailLate, true); yield break; }
                yield return null;
                continue;
            }
            HideCarArrow();
            outOfCarSince = -1f;
            timer.text = "";
            float near = Flat(RideBody().position - storeStop).magnitude;
            SetObjective(near > 16f ? "Drop Mia at " + storeName : "Stop the car");
            if (near <= 16f && Speed(rideVehicle) < 1.5f) break;

            // A chat on the way (not over the arrival).
            if (talk == null && near > 60f)
            {
                if (chatAt > 0f && Time.time >= chatAt) { Say(RideFirst, RideFirst + 1); chatAt = -1f; chat2At = Time.time + 16f; }
                else if (chat2At > 0f && Time.time >= chat2At) { Say(RideFirst + 2, RideFirst + 3); chat2At = -1f; }
            }
            SetMarker(storeStop);
            yield return null;
        }

        // 4. Drop-off.
        stage = Stage.DropOff;
        SetObjective("");
        ClearMarker();
        if (talk != null) { StopCoroutine(talk); talk = null; }
        Say(DropFirst, DropFirst + 2);
        yield return DropOffScene();
        // No money for a ride: it is a favour for Mia.
        Banner("RIDE COMPLETE", "Mia is happy", 4f);
        OnRideCompleted?.Invoke();
        while (talk != null) yield return null;
        yield return new WaitForSeconds(3f);
        Finish(nextCallAfter);
    }

    IEnumerator Fail(string why, int line, bool sheIsAboard = false)
    {
        HideCarArrow();
        ClearMarker();
        SetObjective("");
        if (timer != null) timer.text = "";
        Banner("RIDE FAILED", why, 3.5f);
        // Too late: she says it over the phone (she is gone from her spot). In the car: she gets out and walks off.
        if (line >= 0) Say(line, line, line == FailLate && !sheIsAboard);
        if (mia != null && sheIsAboard) yield return WalkOut();
        while (talk != null) yield return null;
        yield return new WaitForSeconds(2f);
        // She goes on along the pavement by herself and is only gone once nobody sees her (also when she was still waiting).
        if (mia != null)
        {
            leaving = mia;
            mia = null;
            StartCoroutine(Stroll(leaving));
        }
        Finish(retryAfter);
    }

    void HideCarArrow()
    {
        if (carArrow != null) Destroy(carArrow.gameObject);
        carArrow = null;
    }

    void Finish(Vector2 nextCall)
    {
        EndScene();
        HideCarArrow();
        if (mia != null) Destroy(mia);
        mia = null;
        rideVehicle = null;
        outOfCarSince = -1f;
        CharacterSwitcher.BlockedReason = null;
        if (hud != null) Destroy(hud.gameObject);
        stage = Stage.Idle;
        ScheduleCall(nextCall);
    }

    // ---------- Places ----------

    bool FindPickup(Vector3 from)
    {
        if (spots == null || spots.spots == null) return false;
        var candidates = new List<Vector3>();
        foreach (var s in spots.spots)
        {
            if (s.kind != AmbientSpotKind.Talk) continue;
            float d = Flat(s.position - from).magnitude;
            if (d >= pickupMinDistance && d <= pickupMaxDistance) candidates.Add(s.position);
        }
        // A spot by a road (she has to be reachable by car), on open pavement, from where she can walk to the road: some of the
        // spots are behind a shop front.
        bool found = false;
        int walks = 0;
        for (int tries = 0; tries < 30 && candidates.Count > 0; tries++)
        {
            int i = Random.Range(0, candidates.Count);
            Vector3 c = Ground(candidates[i]);
            candidates.RemoveAt(i);
            if (RoadNetwork.Instance == null || !RoadNetwork.Instance.TryFindNearest(c, out RoadNetwork.RoadPoint road)) continue;
            if (Flat(road.position - c).magnitude > 14f) continue;
            if (Physics.CheckCapsule(c + Vector3.up * 0.4f, c + Vector3.up * 1.6f, 0.35f, ~(1 << 2), QueryTriggerInteraction.Ignore)) continue;
            bool reachable = StreetPath.Find(c, road.position, route);
            if (reachable || !found) pickupSpot = c;
            found = true;
            if (reachable || ++walks >= 8) break;
        }
        return found;
    }

    bool FindStore(Vector3 from)
    {
        if (destinationDoor != null)
        {
            storeDoor = destinationDoor.position;
            Vector3 exit = destinationExit != null ? destinationExit.position : storeDoor;
            storeStop = exit;
            var roads = RoadNetwork.Instance;
            if (roads != null)
            {
                // The kerb stop, or the plain nearest lane point when that is closer (a door by a crossing: the kerb search
                // can jump to the far side of it).
                float kerbDistance = float.MaxValue;
                if (roads.TryFindCurbStop(exit, out RoadNetwork.RoadPoint kerb)) { storeStop = kerb.position; kerbDistance = Flat(kerb.position - exit).magnitude; }
                if (roads.TryFindNearest(exit, out RoadNetwork.RoadPoint lane) && Flat(lane.position - exit).magnitude < kerbDistance) storeStop = lane.position;
            }
            storeName = string.IsNullOrEmpty(destinationName) ? "the drop-off" : destinationName;
            return true;
        }
        ClothingStoreEntrance best = null, farthest = null;
        float bestD = float.MaxValue, farD = -1f;
        foreach (var e in FindObjectsByType<ClothingStoreEntrance>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
        {
            float d = Flat(e.transform.position - from).magnitude;
            if (d > farD) { farD = d; farthest = e; }
            if (d >= storeMinDistance && d < bestD) { bestD = d; best = e; }
        }
        var store = best != null ? best : farthest;
        if (store == null) return false;
        storeDoor = store.transform.position;
        Vector3 near = store.exitPoint != null ? store.exitPoint.position : store.transform.position;
        storeStop = RoadNetwork.Instance != null && RoadNetwork.Instance.TryFindCurbStop(near, out RoadNetwork.RoadPoint stop) ? stop.position : near;
        storeName = StoreName(store.name);
        return true;
    }

    // "Miami Clothing Store Entrance (Miami Clothing Store (1))" -> "the Miami Clothing Store"
    static string StoreName(string entrance)
    {
        string n = entrance;
        int cut = n.IndexOf(" Entrance");
        if (cut > 0) n = n.Substring(0, cut);
        return "the " + n.Trim();
    }

    // ---------- Mia ----------

    GameObject MakeMia()
    {
        PlayableCharacter source = null;
        foreach (var c in Resources.FindObjectsOfTypeAll<PlayableCharacter>())
            if (c != null && c.gameObject.scene.IsValid() && c.id == "girl") source = c;
        if (source == null) return null;
        bool wasActive = source.gameObject.activeSelf;
        source.gameObject.SetActive(false);              // the copy starts inactive: none of its scripts wake up
        var puppet = Instantiate(source.gameObject);
        source.gameObject.SetActive(wasActive);
        puppet.name = "Mia (ride)";
        var invector = puppet.transform.Find("Invector Components");
        if (invector != null) DestroyImmediate(invector.gameObject);
        StripToBody(puppet);
        puppet.SetActive(true);
        var animator = puppet.GetComponent<Animator>();
        if (animator != null)
        {
            animator.applyRootMotion = false;
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
        }
        // What traffic brakes for while she is in the road (TrafficObstacleSensor); off while she sits in the car.
        var body = puppet.AddComponent<CapsuleCollider>();
        body.center = new Vector3(0f, 0.85f, 0f);
        body.height = 1.7f;
        body.radius = 0.25f;
        body.enabled = false;
        passenger = puppet.AddComponent<CarPassenger>();
        passenger.Setup(driver, Resources.Load<AnimationClip>("Mia/Passenger_GetIn"), source.sitClip, Resources.Load<AnimationClip>("Mia/Passenger_GetOut"));
        return puppet;
    }

    void PlaceStanding(Vector3 at, Vector3 facing)
    {
        if (mia == null) return;
        mia.transform.SetParent(null, true);
        mia.transform.SetPositionAndRotation(at, Quaternion.LookRotation(facing.sqrMagnitude > 0.01f ? facing.normalized : Vector3.forward));
        Walk(false);
    }

    float gait;

    // Her own locomotion controller (no controller script drives it: the parameters are set here). 0 stands, 0.5 walks, 1 runs.
    void Gait(float target, float perSecond = 4f)
    {
        var animator = mia != null ? mia.GetComponent<Animator>() : null;
        if (animator == null) return;
        gait = Mathf.MoveTowards(gait, target, perSecond * Time.deltaTime);
        animator.SetFloat("InputMagnitude", gait);
        animator.SetFloat("InputVertical", gait);
        animator.SetBool("IsGrounded", true);
    }

    void Walk(bool walking)
    {
        gait = walking ? 0.5f : 0f;
        Gait(gait);
    }

    void FaceToward(Vector3 target)
    {
        if (mia == null) return;
        Vector3 to = Flat(target - mia.transform.position);
        if (to.sqrMagnitude < 4f) return;
        mia.transform.rotation = Quaternion.Slerp(mia.transform.rotation, Quaternion.LookRotation(to.normalized), Time.deltaTime * 2f);
    }

    Transform RideBody() => (rideVehicle as Component) != null ? (rideVehicle as Component).transform : null;

    // The side of the car away from the driver's seat.
    Vector3 PassengerSide()
    {
        Transform car = RideBody();
        if (car == null) return Vector3.right;
        Transform seat = rideVehicle.GetDriverSeat();
        float x = seat != null ? car.InverseTransformPoint(seat.position).x : -0.4f;
        return car.right * (x > 0f ? -1f : 1f);
    }

    // ---------- On foot ----------

    const float RunSpeed = 3.9f, WalkSpeed = 1.45f;
    readonly List<Vector3> route = new List<Vector3>();

    // She runs (or walks) there round cars, posts, walls and people. The way is looked for again as things move, and she lets
    // a moving car pass. Ends there, after the time limit, or when the scene is skipped. Check arrived.
    IEnumerator GoTo(Vector3 goal, bool run, float seconds)
    {
        arrived = false;
        float lookAgain = 0f, speed = 0f;
        for (float t = 0f; t < seconds && mia != null && !skip; t += Time.deltaTime)
        {
            if (t >= lookAgain)
            {
                // No way there costs a full search: not so often then.
                lookAgain = t + (StreetPath.Find(mia.transform.position, goal, route) ? 0.4f : 1.2f);
                if (route.Count > 0) route.RemoveAt(0);   // where she is
            }
            float left = Flat(goal - mia.transform.position).magnitude;
            if (left < 0.35f) { arrived = true; break; }
            while (route.Count > 0 && Flat(route[0] - mia.transform.position).magnitude < 0.3f) route.RemoveAt(0);
            if (route.Count == 0) { Gait(0f); speed = 0f; yield return null; continue; }   // as close as she can get for now

            Vector3 to = Flat(route[0] - mia.transform.position).normalized;
            mia.transform.rotation = Quaternion.RotateTowards(mia.transform.rotation, Quaternion.LookRotation(to), 520f * Time.deltaTime);
            float ahead = Mathf.Clamp01(Vector3.Dot(mia.transform.forward, to));
            bool wait = CarComing(to);
            // Out of the run for the last steps.
            float wanted = wait ? 0f : run ? Mathf.Lerp(WalkSpeed, RunSpeed, Mathf.InverseLerp(0.5f, 2f, left)) : WalkSpeed;
            speed = Mathf.MoveTowards(speed, wanted * Mathf.Lerp(0.2f, 1f, ahead), 9f * Time.deltaTime);
            Gait(speed < 0.1f ? 0f : speed <= WalkSpeed ? 0.5f * speed / WalkSpeed : Mathf.Lerp(0.5f, 1f, Mathf.InverseLerp(WalkSpeed, RunSpeed, speed)), 6f);
            Vector3 step = mia.transform.position + to * (speed * Time.deltaTime);
            if (StreetPath.Ground(step, out Vector3 ground)) step.y = Mathf.MoveTowards(mia.transform.position.y, ground.y, 2.5f * Time.deltaTime);
            mia.transform.position = step;
            yield return null;
        }
        // Out of the walk (no walking on the spot while she stands there).
        while (mia != null && gait > 0.01f) { Gait(0f, 4f); yield return null; }
    }

    bool arrived;
    static readonly Collider[] near = new Collider[16];

    // Something is driving across just in front of her.
    bool CarComing(Vector3 way)
    {
        int count = Physics.OverlapSphereNonAlloc(mia.transform.position + way * 2.2f + Vector3.up * 0.8f, 2f, near, LayerMask.GetMask("Vehicle"), QueryTriggerInteraction.Ignore);
        Transform own = RideBody();
        for (int i = 0; i < count; i++)
        {
            var body = near[i].attachedRigidbody;
            if (body != null && body.transform != own && body.linearVelocity.sqrMagnitude > 1.5f) return true;
        }
        return false;
    }

    void Solid(bool on)
    {
        var body = mia != null ? mia.GetComponent<CapsuleCollider>() : null;
        if (body != null) body.enabled = on;
    }

    // ---------- The two scenes ----------

    // The car stands still, the game's camera and HUD step aside. Tap SKIP (or Esc) to end it.
    readonly OpenworldCrime.Story.Missions.MissionShotCamera shots = new OpenworldCrime.Story.Missions.MissionShotCamera();
    bool inScene, skip, carWasKinematic, carWasInvulnerable;
    Transform shotLook;
    Vector3 shotAt, shotPoint;
    float sceneStarted;

    void BeginScene()
    {
        if (inScene) return;
        inScene = true;
        sceneStarted = Time.time;
        skip = passenger.Skip = false;
        GamePlayer.MenuOpen = true;
        OpenworldCrime.Story.Missions.MissionHud.SetCutscene(true);
        OpenworldCrime.Story.Missions.MissionHud.OnSkipPressed += SkipScene;
        PlayerVehicleInteraction.SetExitLock(this, true);
        if (subtitle != null) subtitle.rectTransform.anchoredPosition = new Vector2(0f, 60f);
        shots.Begin(42f);
        HoldCar(true);
    }

    void EndScene()
    {
        if (!inScene) return;
        inScene = false;
        rideStarted += Time.time - sceneStarted;   // the scenes do not count as ride time
        shotLook = null;
        GamePlayer.MenuOpen = false;
        OpenworldCrime.Story.Missions.MissionHud.SetCutscene(false);
        OpenworldCrime.Story.Missions.MissionHud.OnSkipPressed -= SkipScene;
        PlayerVehicleInteraction.SetExitLock(this, false);
        if (subtitle != null) subtitle.rectTransform.anchoredPosition = new Vector2(0f, 400f);
        shots.End();
        HoldCar(false);
    }

    void SkipScene()
    {
        skip = true;
        if (passenger != null) passenger.Skip = true;
    }

    void HoldCar(bool hold)
    {
        Transform car = RideBody();
        if (car == null) return;
        var rcc = car.GetComponent<RCC_CarControllerV3>();
        var body = car.GetComponent<Rigidbody>();
        var health = car.GetComponent<VehicleHealth>();
        if (hold)
        {
            carWasKinematic = body != null && body.isKinematic;
            carWasInvulnerable = health != null && health.Invulnerable;
        }
        if (rcc != null) rcc.canControl = !hold;
        if (body != null)
        {
            if (!body.isKinematic) { body.linearVelocity = Vector3.zero; body.angularVelocity = Vector3.zero; }
            body.isKinematic = hold || carWasKinematic;
        }
        if (health != null) health.Invulnerable = hold || carWasInvulnerable;
    }

    // She runs to the passenger door and gets in.
    IEnumerator BoardScene()
    {
        if (mia == null || RideBody() == null) yield break;
        BeginScene();
        Solid(true);
        Vector3 door = CarPassenger.DoorSpot(rideVehicle, out Vector3 outward);
        Vector3 goal = door + outward * 0.45f;
        DoorShot(door, outward);
        bool way = StreetPath.Clear(goal) && StreetPath.Find(mia.transform.position, goal, route);
        if (way)
        {
            float distance = Flat(goal - mia.transform.position).magnitude;
            if (distance > 3f)
            {
                RunShot(mia.transform.position, goal);
                yield return GoTo(goal, true, 12f);
            }
            else yield return GoTo(goal, false, 5f);
            way = arrived;
        }
        if (!way && !skip)
        {
            // No room at the door (parked against a wall): the screen blinks and she is in.
            yield return Blink(true);
            skip = true;
        }
        Solid(false);
        gait = 0f;
        Gait(0f);
        DoorShot(door, outward);
        bool blinked = skip;
        yield return passenger.GetInOrSit(rideVehicle, skip);
        if (!skip) { yield return new WaitForSeconds(0.5f); yield return Blink(true); blinked = true; }
        EndScene();
        if (blinked) yield return Blink(false);
    }

    // She gets out, walks off towards the store, and is gone when the screen blinks.
    IEnumerator DropOffScene()
    {
        if (mia == null || RideBody() == null) yield break;
        BeginScene();
        Vector3 door = CarPassenger.DoorSpot(rideVehicle, out Vector3 outward);
        DoorShot(door, outward);
        for (float t = 0f; t < 0.7f && !skip; t += Time.deltaTime) yield return null;
        if (!skip) yield return passenger.GetOut();
        if (!skip)
        {
            Solid(true);
            Vector3 goal = WalkOffGoal(outward);
            WalkShot(mia.transform.position, goal);
            yield return GoTo(goal, false, 5.5f);
        }
        yield return Blink(true);
        if (mia != null) Destroy(mia);
        mia = null;
        EndScene();
        yield return new WaitForSecondsRealtime(0.15f);
        yield return Blink(false);
    }

    // Trouble on the way: no scene, she gets out once the car stands (at once when it is wrecked) and walks off.
    IEnumerator WalkOut()
    {
        Transform car = RideBody();
        var health = car != null ? car.GetComponent<VehicleHealth>() : null;
        bool wrecked = car == null || health != null && health.IsDestroyed;
        Vector3 outward = mia.transform.right;
        if (!wrecked)
        {
            for (float t = 0f; t < 30f && RideBody() != null && Speed(rideVehicle) > 1.5f && !CarDestroyed(); t += Time.deltaTime) yield return null;
            if (RideBody() == null || CarDestroyed()) wrecked = true;
            else if (Speed(rideVehicle) > 1.5f)
            {
                // Still driving off (a chase): she does not jump out of a moving car; she is simply gone.
                if (mia != null) Destroy(mia);
                mia = null;
                yield break;
            }
        }
        if (mia == null) yield break;
        skip = passenger.Skip = false;
        if (!wrecked)
        {
            CarPassenger.DoorSpot(rideVehicle, out outward);
            yield return passenger.GetOut();
        }
        else
        {
            passenger.Leave();
            if (car != null) mia.transform.position = car.position + PassengerSide() * 2.1f;
            mia.transform.position = Ground(mia.transform.position);
            mia.transform.rotation = Quaternion.LookRotation(Flat(outward).normalized);
        }
        Solid(true);
        yield return GoTo(WalkOffGoal(outward), false, 7f);
    }

    bool CarDestroyed()
    {
        Transform car = RideBody();
        var health = car != null ? car.GetComponent<VehicleHealth>() : null;
        return health != null && health.IsDestroyed;
    }

    // Where she walks off to: the store's door, else onto the pavement (away from the lanes, not out across the road).
    Vector3 WalkOffGoal(Vector3 outward)
    {
        Vector3 from = mia.transform.position;
        if (stage == Stage.DropOff)
        {
            Vector3 to = storeDoor;
            Vector3 way = Flat(to - from);
            if (way.magnitude > 14f) to = from + way.normalized * 14f;   // she is out of sight before that
            if (way.magnitude > 2f)
            {
                StreetPath.Find(from, to, route);
                if (route.Count > 1 && Flat(route[route.Count - 1] - from).magnitude > 4f) return route[route.Count - 1];
            }
        }
        Vector3 best = from;
        float bestScore = float.MinValue;
        foreach (float angle in new[] { 0f, 60f, -60f, 120f, -120f, 180f })
        {
            StreetPath.Find(from, from + Quaternion.Euler(0f, angle, 0f) * outward * 10f, route);
            if (route.Count < 2) continue;
            Vector3 end = route[route.Count - 1];
            float length = Flat(end - from).magnitude;
            if (length < 2f) continue;
            // Away from the traffic counts most, then how far she gets.
            float score = Mathf.Min(FromRoad(end), 8f) * 2f + length * 0.5f;
            if (score > bestScore + 0.5f) { bestScore = score; best = end; }
        }
        return best;
    }

    static float FromRoad(Vector3 p) =>
        RoadNetwork.Instance != null && RoadNetwork.Instance.TryFindNearest(p, out RoadNetwork.RoadPoint road) ? Flat(road.position - p).magnitude : 0f;

    // After a failed ride: she walks on along the pavement, away from the camera, and is taken away only once she is out of
    // sight (or far off), never in front of the player. Stops where the way is blocked and waits to be out of sight there.
    IEnumerator Stroll(GameObject who)
    {
        var animator = who.GetComponent<Animator>();
        Vector3 way = who.transform.forward;
        if (RoadNetwork.Instance != null && RoadNetwork.Instance.TryFindNearest(who.transform.position, out RoadNetwork.RoadPoint road)) way = road.direction;
        way = Flat(way);
        way = way.sqrMagnitude > 0.01f ? way.normalized : Vector3.forward;
        Camera cam = Camera.main;
        if (cam != null && Vector3.Dot(way, Flat(who.transform.position - cam.transform.position)) < 0f) way = -way;
        float speed = 0f, unseen = 0f, look = 0f;
        Vector3 go = Vector3.zero;
        for (float t = 0f; t < 45f && who != null; t += Time.deltaTime)
        {
            if (Seen(who, Camera.main)) unseen = 0f;
            else if ((unseen += Time.deltaTime) > 1f) break;

            Vector3 at = who.transform.position;
            if (t >= look)
            {
                // A clear step ahead that does not lead her (closer) into the road.
                look = t + 0.2f;
                go = Vector3.zero;
                float here = Mathf.Min(FromRoad(at), 3.5f) - 0.1f;
                foreach (float angle in new[] { 0f, 25f, -25f, 50f, -50f })
                {
                    Vector3 d = Quaternion.Euler(0f, angle, 0f) * way;
                    if (StreetPath.Ground(at + d * 0.7f, out Vector3 g) && StreetPath.Clear(g) && FromRoad(g) >= here) { go = d; break; }
                }
            }
            speed = Mathf.MoveTowards(speed, go == Vector3.zero ? 0f : WalkSpeed, 3f * Time.deltaTime);
            if (go != Vector3.zero)
            {
                who.transform.rotation = Quaternion.RotateTowards(who.transform.rotation, Quaternion.LookRotation(go), 240f * Time.deltaTime);
                Vector3 step = at + who.transform.forward * (speed * Time.deltaTime);
                if (StreetPath.Ground(step, out Vector3 ground)) step.y = Mathf.MoveTowards(at.y, ground.y, 2.5f * Time.deltaTime);
                who.transform.position = step;
            }
            if (animator != null)
            {
                float g = speed < 0.1f ? 0f : 0.5f * Mathf.Clamp01(speed / WalkSpeed);
                animator.SetFloat("InputMagnitude", g);
                animator.SetFloat("InputVertical", g);
                animator.SetBool("IsGrounded", true);
            }
            yield return null;
        }
        if (who != null) Destroy(who);
        if (leaving == who) leaving = null;
    }

    // In the picture: her head or chest in front of the camera, not too far, not behind a wall (a car roof hides only her body).
    static bool Seen(GameObject who, Camera cam)
    {
        if (cam == null) return false;
        foreach (float height in new[] { 1.6f, 1.1f })
        {
            Vector3 point = who.transform.position + Vector3.up * height;
            Vector3 v = cam.WorldToViewportPoint(point);
            if (v.z <= 0f || v.z > 45f || v.x < -0.05f || v.x > 1.05f || v.y < -0.05f || v.y > 1.05f) continue;
            if (!Blocked(cam.transform.position, point, who.transform)) return true;
        }
        return false;
    }

    static readonly RaycastHit[] sight = new RaycastHit[8];

    // Something solid between the camera and her: not the player (his hit boxes), not her own body, not triggers.
    static bool Blocked(Vector3 from, Vector3 to, Transform who)
    {
        int mask = ~(1 << 2 | 1 << LayerMask.NameToLayer("Player") | 1 << LayerMask.NameToLayer("BodyPart"));
        Vector3 way = to - from;
        float length = way.magnitude;
        int count = Physics.RaycastNonAlloc(from, way / Mathf.Max(length, 0.001f), sight, length, mask, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < count; i++)
        {
            Transform hit = sight[i].collider.transform;
            if (hit.IsChildOf(who) || sight[i].distance > length - 0.4f) continue;
            return true;
        }
        return false;
    }

    static IEnumerator Blink(bool close)
    {
        var blink = ScreenBlink.Instance;
        if (blink == null) yield break;
        if (close) yield return blink.Close(0.28f);
        else yield return blink.Open(0.4f);
    }

    // ---------- Shots ----------

    // The run from the side, the car and her in the picture.
    void RunShot(Vector3 from, Vector3 to)
    {
        Vector3 way = Flat(to - from), side = Vector3.Cross(Vector3.up, way.normalized);
        Vector3 middle = (from + to) * 0.5f;
        float back = Mathf.Clamp(way.magnitude * 0.75f, 4.5f, 9f);
        Transform car = RideBody();
        // The side with less of the car in the way first.
        if (car != null && Vector3.Dot(side, car.position - middle) > 0f) side = -side;
        Vector3 ahead = way.normalized;
        Film(mia.transform, 1.05f, to + Vector3.up * 0.4f, from,
            middle + side * back + Vector3.up * 1.7f,
            middle - side * back + Vector3.up * 1.7f,
            middle + side * back * 0.8f + Vector3.up * 2.6f,
            middle - side * back * 0.8f + Vector3.up * 2.6f,
            to + ahead * 2f + side * 3.5f + Vector3.up * 2.2f,
            to + ahead * 2f - side * 3.5f + Vector3.up * 2.2f,
            from - ahead * 3f + side * 2f + Vector3.up * 2.4f,
            from - ahead * 3f - side * 2f + Vector3.up * 2.4f,
            middle + side * back * 0.6f + Vector3.up * 4f,
            middle - side * back * 0.6f + Vector3.up * 4f);
    }

    // The passenger door from outside, a little ahead of it or behind it.
    void DoorShot(Vector3 door, Vector3 outward)
    {
        Transform car = RideBody();
        if (car == null) return;
        Vector3 ahead = Flat(car.forward).normalized;
        Film(null, 0f, door + Vector3.up * 0.95f - outward * 0.3f, door,
            door + outward * 2.6f + ahead * 2.9f + Vector3.up * 1.55f,
            door + outward * 2.6f - ahead * 3f + Vector3.up * 1.55f,
            door + outward * 1.6f + ahead * 3.4f + Vector3.up * 1.9f,
            door + outward * 1.6f - ahead * 3.6f + Vector3.up * 2.1f,
            door + outward * 0.8f + ahead * 3f + Vector3.up * 3.2f,
            door + outward * 0.8f - ahead * 3f + Vector3.up * 3.2f);
    }

    // Walking away: from behind her, over the car if it is in between.
    void WalkShot(Vector3 from, Vector3 to)
    {
        Vector3 way = Flat(to - from);
        way = way.sqrMagnitude > 0.1f ? way.normalized : mia.transform.forward;
        Vector3 side = Vector3.Cross(Vector3.up, way);
        Film(mia.transform, 1.1f, to + Vector3.up * 0.5f, from,
            from - way * 3f + side * 2.2f + Vector3.up * 2.2f,
            from - way * 3f - side * 2.2f + Vector3.up * 2.2f,
            from - way * 2.2f + side * 3.2f + Vector3.up * 2f,
            from - way * 2.2f - side * 3.2f + Vector3.up * 2f,
            from + way * 2.5f + side * 5f + Vector3.up * 1.7f,
            from + way * 2.5f - side * 5f + Vector3.up * 1.7f,
            from - way * 1.5f + Vector3.up * 3.6f);
    }

    // Cuts to the first of the places that is free and sees both points (else one of them); follows her, or stays on the first point.
    void Film(Transform follow, float height, Vector3 point, Vector3 other, params Vector3[] places)
    {
        if (shots.Camera == null) return;
        shotLook = follow;
        shotAt = places[places.Length - 1];
        shotPoint = follow != null ? Vector3.up * height : point;
        Vector3 a = follow != null ? point + Vector3.up * height : point, b = other + Vector3.up * 1.1f;
        int best = -1;
        foreach (Vector3 place in places)
        {
            if (Physics.CheckSphere(place, 0.35f, ~(1 << 2), QueryTriggerInteraction.Ignore)) continue;
            // Where she starts counts for more: she has to be in the picture.
            int seen = (Hidden(place, a) ? 0 : 1) + (Hidden(place, b) ? 0 : 2);
            if (seen <= best) continue;
            best = seen;
            shotAt = place;
            if (seen == 3) break;
        }
        Aim(1f);
    }

    static bool Hidden(Vector3 from, Vector3 to) =>
        Physics.Linecast(from, to, out RaycastHit hit, ~(1 << 2 | 1 << LayerMask.NameToLayer("Player")), QueryTriggerInteraction.Ignore) && hit.distance < (to - from).magnitude - 0.6f;

    void Aim(float share)
    {
        if (shots.Camera == null) return;
        Vector3 look = shotLook != null ? shotLook.position + shotPoint : shotPoint;
        Quaternion to = Quaternion.LookRotation(look - shotAt);
        Transform cam = shots.Camera.transform;
        cam.SetPositionAndRotation(shotAt, Quaternion.Slerp(cam.rotation, to, share));
    }

    void LateUpdate()
    {
        if (inScene) Aim(1f - Mathf.Exp(-7f * Time.deltaTime));
    }

    // ---------- Talk ----------

    // The scene's recording of a line, else the story recordings' (the call, and a story's own lines for this ride).
    AudioClip Voice(int line)
    {
        AudioClip clip = voices != null && line >= 0 && line < voices.Length ? voices[line] : null;
        return clip != null || line < 0 || line >= Lines.Length ? clip : OpenworldCrime.Story.Missions.StoryVoices.Find(Lines[line]);
    }

    // Lines first..last one after the other, each shown while it is said (a recording's length, or a reading time).
    void Say(int first, int last, bool overThePhone = false)
    {
        if (talk != null) StopCoroutine(talk);
        talk = StartCoroutine(SayRoutine(first, last, overThePhone));
    }

    IEnumerator SayRoutine(int first, int last, bool overThePhone)
    {
        if (voice == null)
        {
            voice = gameObject.AddComponent<AudioSource>();
            voice.playOnAwake = false;
            voice.spatialBlend = 0f;
            voice.priority = 0;
        }
        VoiceDucker.Speak(voice);
        for (int i = first; i <= last; i++)
        {
            string line = Lines[i];
            if (subtitle != null) subtitle.text = overThePhone ? line.Replace("MIA:", "MIA (phone):") : line;
            AudioClip clip = Voice(i);
            float seconds = Mathf.Clamp(1.2f + line.Length * 0.055f, 2f, 5f);
            if (clip != null) { voice.Stop(); voice.clip = clip; voice.Play(); seconds = clip.length + 0.35f; }
            yield return new WaitForSecondsRealtime(seconds);
        }
        if (subtitle != null) subtitle.text = "";
        talk = null;
    }

    // ---------- Helpers ----------

    IVehicleController InCar()
    {
        if (driver == null || driver.State != VehicleInteractionState.InVehicle || driver.CurrentVehicle == null) return null;
        var c = driver.CurrentVehicle as Component;
        if (c == null || c.name.IndexOf("Bike", System.StringComparison.OrdinalIgnoreCase) >= 0) return null;   // no passenger seat
        return driver.CurrentVehicle;
    }

    static float Speed(IVehicleController v)
    {
        var c = v as Component;
        var body = c != null ? c.GetComponent<Rigidbody>() : null;
        return body != null ? body.linearVelocity.magnitude : 0f;
    }

    bool Dead()
    {
        var manager = driver != null ? driver.GetComponent<OpenworldCrime.Player.PlayerManager>() : null;
        return manager != null && manager.CurrentState == OpenworldCrime.Player.PlayerState.Dead;
    }

    static Vector3 Ground(Vector3 p)
    {
        return Physics.Raycast(p + Vector3.up * 3f, Vector3.down, out RaycastHit hit, 8f, ~(1 << 2), QueryTriggerInteraction.Ignore) ? hit.point : p;
    }

    static Vector3 Flat(Vector3 v) { v.y = 0f; return v; }

    static string Clock(float seconds) => string.Format("{0}:{1:00}", Mathf.FloorToInt(seconds / 60f), Mathf.FloorToInt(seconds) % 60);

    // Pinned: it stays until she is in (or out), also when he gets there and goes away again. Fine to call every frame.
    static void SetMarker(Vector3 at) { if (WaypointSystem.Instance != null) WaypointSystem.Instance.KeepPinned(at); }
    static void ClearMarker() { if (WaypointSystem.Instance != null) WaypointSystem.Instance.Unpin(); }


    static void Toast(string text)
    {
        var map = FindFirstObjectByType<GameMapUI>();
        if (map != null) map.ShowMessage(text, 3.5f, "PHONE");
    }

    // Everything but the body (transforms, animator, renderers), in an order Unity accepts (RequireComponent, joints).
    static void StripToBody(GameObject root)
    {
        var left = new List<Component>();
        foreach (var c in root.GetComponentsInChildren<Component>(true))
            if (c != null && !(c is Transform) && !(c is Animator) && !(c is Renderer) && !(c is MeshFilter) && !(c is LODGroup)) left.Add(c);
        for (int pass = 0; pass < 12 && left.Count > 0; pass++)
            for (int i = left.Count - 1; i >= 0; i--)
            {
                Component c = left[i];
                if (c == null) { left.RemoveAt(i); continue; }
                if (NeededByOthers(c, left)) continue;
                DestroyImmediate(c);
                left.RemoveAt(i);
            }
    }

    static bool NeededByOthers(Component target, List<Component> left)
    {
        var type = target.GetType();
        foreach (var other in left)
        {
            if (other == null || other == target || other.gameObject != target.gameObject) continue;
            if (target is Rigidbody && other is Joint) return true;
            foreach (RequireComponent require in other.GetType().GetCustomAttributes(typeof(RequireComponent), true))
                if (require.m_Type0 != null && require.m_Type0.IsAssignableFrom(type) ||
                    require.m_Type1 != null && require.m_Type1.IsAssignableFrom(type) ||
                    require.m_Type2 != null && require.m_Type2.IsAssignableFrom(type)) return true;
        }
        return false;
    }

    // ---------- HUD ----------

    // Shown in the objective panel under the health bars (ObjectivePanel, through the story missions' HUD channel); this
    // mission's own box in the middle only when there is no panel.
    void SetObjective(string text)
    {
        if (objective == null || objective.text == text) return;
        objective.text = text;
        OpenworldCrime.Story.Missions.MissionHud.SetObjective(text);
        if (ObjectivePanel.Instance != null) text = "";
        objectivePanel.SetActive(!string.IsNullOrEmpty(text));
    }

    Coroutine bannerRoutine;

    void Banner(string title, string sub, float seconds)
    {
        if (banner == null) BuildHud();
        if (bannerRoutine != null) StopCoroutine(bannerRoutine);
        banner.text = title;
        bannerSub.text = sub;
        bannerRoutine = StartCoroutine(BannerRoutine(seconds));
    }

    IEnumerator BannerRoutine(float seconds)
    {
        for (float t = 0f; t < seconds; t += Time.unscaledDeltaTime)
        {
            if (banner == null || bannerSub == null) yield break;
            float a = Mathf.Clamp01(t / 0.3f) * Mathf.Clamp01((seconds - t) / 0.5f);
            banner.color = new Color(1f, 0.82f, 0.25f, a);
            bannerSub.color = new Color(0.45f, 1f, 0.55f, a);
            yield return null;
        }
        if (banner != null) banner.text = "";
        if (bannerSub != null) bannerSub.text = "";
        bannerRoutine = null;
    }

    void BuildHud()
    {
        if (hud != null) return;
        font = GameButtonStyle.Font != null ? GameButtonStyle.Font : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        var go = new GameObject("Mia Ride HUD");
        go.transform.SetParent(transform, false);
        hud = go.AddComponent<Canvas>();
        hud.renderMode = RenderMode.ScreenSpaceOverlay;
        hud.sortingOrder = 120;
        var scaler = go.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;

        var panel = new GameObject("Objective", typeof(RectTransform)).GetComponent<RectTransform>();
        panel.SetParent(go.transform, false);
        panel.anchorMin = panel.anchorMax = new Vector2(0.5f, 1f);
        panel.pivot = new Vector2(0.5f, 1f);
        panel.anchoredPosition = new Vector2(0f, -150f);
        panel.sizeDelta = new Vector2(760f, 74f);
        var image = panel.gameObject.AddComponent<Image>();
        image.color = new Color(0.05f, 0.03f, 0.08f, 0.8f);
        GameButtonStyle.Panel(image);
        image.raycastTarget = false;
        objectivePanel = panel.gameObject;
        objective = NewText("Text", panel, 32, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(740f, 70f), Color.white);
        objectivePanel.SetActive(false);
        timer = NewText("Timer", go.transform, 40, new Vector2(0.5f, 1f), new Vector2(0f, -255f), new Vector2(300f, 60f), new Color(1f, 0.85f, 0.3f));
        subtitle = NewText("Subtitle", go.transform, 34, new Vector2(0.5f, 0f), new Vector2(0f, 400f), new Vector2(1400f, 60f), Color.white);
        banner = NewText("Banner", go.transform, 84, new Vector2(0.5f, 0.5f), new Vector2(0f, 120f), new Vector2(1600f, 120f), new Color(1f, 0.82f, 0.25f, 0f));
        bannerSub = NewText("Banner Sub", go.transform, 48, new Vector2(0.5f, 0.5f), new Vector2(0f, 40f), new Vector2(1400f, 70f), new Color(0.45f, 1f, 0.55f, 0f));
    }

    Text NewText(string name, Transform parent, int size, Vector2 anchor, Vector2 position, Vector2 box, Color colour)
    {
        var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
        rect.SetParent(parent, false);
        rect.anchorMin = rect.anchorMax = anchor;
        rect.anchoredPosition = position;
        rect.sizeDelta = box;
        var text = rect.gameObject.AddComponent<Text>();
        text.font = font;
        text.fontSize = size;
        text.alignment = TextAnchor.MiddleCenter;
        text.color = colour;
        text.raycastTarget = false;
        text.horizontalOverflow = HorizontalWrapMode.Overflow;
        text.verticalOverflow = VerticalWrapMode.Overflow;
        var outline = text.gameObject.AddComponent<Outline>();
        outline.effectColor = new Color(0f, 0f, 0f, 0.85f);
        outline.effectDistance = new Vector2(2f, -2f);
        return text;
    }
}
