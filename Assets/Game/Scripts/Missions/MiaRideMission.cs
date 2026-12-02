using System.Collections;
using System.Collections.Generic;
using OpenworldCrime.Pedestrians;
using OpenworldCrime.Player;
using OpenworldCrime.Police;
using OpenworldCrime.Vehicles;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;
using UnityEngine.UI;

// Switched off for now: randomCalls (Inspector) is false, so she never calls.
// Side mission "Mia's ride". Some minutes into free roam (after the intro, while Jason is playing and nothing else is on) Mia
// phones: she wants a lift to the clothes store. Answered (Enter / tap):
// 1. she waits on a pavement somewhere in the city - marker, route, a time limit to get there in a car;
// 2. pulled up beside her (stopped), she walks over and gets in the passenger seat; they talk on the way;
// 3. stopped at the clothing store, she gets out and walks in: cash, more for a quick ride.
// It fails (her line, she leaves) if he is too late, wrecks the car with her in it, gets the cops on them, or leaves her in the
// car. A missed call (not answered in time) or a failure: she calls again later. Every line has a recording (voices[] by line).
// Built and wired by Game/Mia Ride Mission Setup.
public class MiaRideMission : MonoBehaviour
{
    public static MiaRideMission Instance { get; private set; }
    public static bool Running => Instance != null && Instance.stage != Stage.Idle;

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
    public int reward = 400, quickBonus = 300;
    [Tooltip("The quick bonus fades out over this many seconds of the whole ride.")]
    public float quickSeconds = 150f;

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
    float pickupDeadline, rideStarted, outOfCarSince = -1f;
    IVehicleController rideVehicle;
    GameObject mia;
    PlayableGraph seatGraph;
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
        if (seatGraph.IsValid()) seatGraph.Destroy();
        if (stage != Stage.Idle) CharacterSwitcher.BlockedReason = null;
    }

    void ScheduleCall(Vector2 range)
    {
        freeRoam = 0f;
        nextCallAt = Random.Range(range.x, range.y);
    }

    /// <summary>Mia calls now (if nothing else is going on). For testing: right-click the component, Call Now.</summary>
    [ContextMenu("Call Now")]
    public void CallNow()
    {
        if (stage == Stage.Idle && CanStart()) StartCoroutine(Ring());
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
    bool CanStart()
    {
        if (PlayerPrefs.GetInt("IntroMissionDone", 0) != 1) return false;
        if (PlayableCharacter.CurrentId != "jason" || GamePlayer.MenuOpen) return false;
        if (PhoneUI.Instance == null || PhoneUI.InCall) return false;
        if (AmbulanceMission.Instance != null && AmbulanceMission.Instance.Running) return false;
        if (OpenworldCrime.Racing.RaceManager.IsRaceActive) return false;
        if (WantedManager.Instance != null && WantedManager.Instance.Stars > 0) return false;
        var interiors = OpenworldCrime.Interiors.InteriorTravelManager.Instance;
        if (interiors != null && interiors.IsInside) return false;
        if (WaypointSystem.Instance != null && WaypointSystem.Instance.HasMarker) return false;   // the player's own route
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
            float left = pickupDeadline - Time.time;
            if (left <= 0f) { yield return Fail("Too late - Mia took a cab", FailLate); yield break; }
            timer.text = Clock(left);
            var vehicle = InCar();
            bool wanted = WantedManager.Instance != null && WantedManager.Instance.Stars > 0;
            float near = Flat(driver.transform.position - pickupSpot).magnitude;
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
        yield return Board();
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
                float left = leftAloneSeconds - (Time.time - outOfCarSince);
                SetObjective("Get back in the car");
                timer.text = Clock(Mathf.Max(0f, left));
                if (left <= 0f) { yield return Fail("You left Mia waiting", FailLate, true); yield break; }
                yield return null;
                continue;
            }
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
            if (WaypointSystem.Instance != null && !WaypointSystem.Instance.HasMarker) SetMarker(storeStop);
            yield return null;
        }

        // 4. Drop-off.
        stage = Stage.DropOff;
        SetObjective("");
        ClearMarker();
        if (talk != null) { StopCoroutine(talk); talk = null; }
        Say(DropFirst, DropFirst + 2);
        yield return new WaitForSeconds(0.6f);
        yield return GetOut(storeDoor, true);
        int pay = reward + Mathf.RoundToInt(quickBonus * Mathf.Clamp01(1f - (Time.time - rideStarted) / quickSeconds));
        var money = OpenworldCrime.Economy.MoneyManager.Instance;
        if (money != null) money.Add(pay);
        Banner("RIDE COMPLETE", "+$" + pay.ToString("N0"), 4f);
        while (talk != null) yield return null;
        yield return new WaitForSeconds(3f);
        Finish(nextCallAfter);
    }

    IEnumerator Fail(string why, int line, bool sheIsAboard = false)
    {
        ClearMarker();
        SetObjective("");
        if (timer != null) timer.text = "";
        Banner("RIDE FAILED", why, 3.5f);
        // Too late: she says it over the phone (she is gone from her spot). In the car: she gets out and walks off.
        if (line >= 0) Say(line, line, line == FailLate && !sheIsAboard);
        if (mia != null && sheIsAboard) yield return GetOut(Away(), false);
        while (talk != null) yield return null;
        yield return new WaitForSeconds(2f);
        Finish(retryAfter);
    }

    void Finish(Vector2 nextCall)
    {
        if (mia != null) Destroy(mia);
        if (seatGraph.IsValid()) seatGraph.Destroy();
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
        // A spot by a road (she has to be reachable by car), on open pavement.
        for (int tries = 0; tries < 30 && candidates.Count > 0; tries++)
        {
            int i = Random.Range(0, candidates.Count);
            Vector3 c = Ground(candidates[i]);
            candidates.RemoveAt(i);
            if (RoadNetwork.Instance == null || !RoadNetwork.Instance.TryFindNearest(c, out RoadNetwork.RoadPoint road)) continue;
            if (Flat(road.position - c).magnitude > 14f) continue;
            if (Physics.CheckCapsule(c + Vector3.up * 0.4f, c + Vector3.up * 1.6f, 0.35f, ~(1 << 2), QueryTriggerInteraction.Ignore)) continue;
            pickupSpot = c;
            return true;
        }
        return false;
    }

    bool FindStore(Vector3 from)
    {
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

    // Away from the car, on the pavement side, for a walk off.
    Vector3 Away()
    {
        Transform car = RideBody();
        if (car == null) return mia != null ? mia.transform.position + mia.transform.forward * 10f : Vector3.zero;
        return car.position + PassengerSide() * 12f - car.forward * 6f;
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
        sitClip = source.sitClip;
        return puppet;
    }

    AnimationClip sitClip;

    void PlaceStanding(Vector3 at, Vector3 facing)
    {
        if (mia == null) return;
        mia.transform.SetParent(null, true);
        mia.transform.SetPositionAndRotation(at, Quaternion.LookRotation(facing.sqrMagnitude > 0.01f ? facing.normalized : Vector3.forward));
        Walk(false);
    }

    // Her own locomotion controller (no controller script drives it: the parameters are set here).
    void Walk(bool walking)
    {
        var animator = mia != null ? mia.GetComponent<Animator>() : null;
        if (animator == null) return;
        SetFloat(animator, "InputMagnitude", walking ? 0.5f : 0f);
        SetFloat(animator, "InputVertical", walking ? 0.5f : 0f);
        SetBool(animator, "IsGrounded", true);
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

    // She walks to the passenger door and is seated.
    IEnumerator Board()
    {
        if (mia == null || RideBody() == null) yield break;
        Walk(true);
        for (float t = 0f; t < 7f; t += Time.deltaTime)
        {
            Transform car = RideBody();
            if (car == null) yield break;
            Vector3 door = car.position + PassengerSide() * 1.5f + car.forward * 0.1f;
            Vector3 to = Flat(door - mia.transform.position);
            if (to.magnitude < 0.45f) break;
            mia.transform.rotation = Quaternion.Slerp(mia.transform.rotation, Quaternion.LookRotation(to.normalized), Time.deltaTime * 8f);
            mia.transform.position += mia.transform.forward * Mathf.Min(1.45f * Time.deltaTime, to.magnitude);
            Ground(mia.transform);
            yield return null;
        }
        Seat();
    }

    void Seat()
    {
        Transform car = RideBody();
        if (mia == null || car == null) return;
        Transform seat = rideVehicle.GetDriverSeat();
        Vector3 local = seat != null ? car.InverseTransformPoint(seat.position) : new Vector3(-0.4f, 0.4f, 0f);
        local.x = -local.x;
        mia.transform.SetParent(car, false);
        mia.transform.localPosition = local;
        mia.transform.localRotation = seat != null ? Quaternion.Inverse(car.rotation) * seat.rotation : Quaternion.identity;
        var animator = mia.GetComponent<Animator>();
        if (animator != null && sitClip != null)
        {
            if (seatGraph.IsValid()) seatGraph.Destroy();
            seatGraph = PlayableGraph.Create("Mia riding");
            var output = AnimationPlayableOutput.Create(seatGraph, "Seat", animator);
            output.SetSourcePlayable(AnimationClipPlayable.Create(seatGraph, sitClip));
            seatGraph.Play();
        }
        seatHipsLocal = new Vector3(local.x, local.y + 0.55f, local.z);   // until the driver's hips are known
    }

    Vector3 seatHipsLocal;

    // Seated: hips where the driver's are, mirrored (her bench clip sits lower than a driver), legs in the footwell.
    void LateUpdate()
    {
        if (mia == null || RideBody() == null || !mia.transform.IsChildOf(RideBody())) return;
        var animator = mia.GetComponent<Animator>();
        if (animator == null || !animator.isHuman) return;
        // Every frame, after the animation: her hips where the driver's are, mirrored (her clip sits lower than a driver's
        // pose; a one-off move would use whatever pose she had the frame she sat down).
        Transform car = RideBody();
        var driverAnimator = driver != null && driver.State == VehicleInteractionState.InVehicle ? driver.GetComponent<Animator>() : null;
        Transform dh = driverAnimator != null && driverAnimator.isHuman ? driverAnimator.GetBoneTransform(HumanBodyBones.Hips) : null;
        if (dh != null)
        {
            Vector3 d = car.InverseTransformPoint(dh.position);
            if (Mathf.Abs(d.x) > 0.1f) seatHipsLocal = new Vector3(-d.x, d.y, d.z);
        }
        Transform mh = animator.GetBoneTransform(HumanBodyBones.Hips);
        if (mh != null) mia.transform.localPosition += seatHipsLocal - car.InverseTransformPoint(mh.position);
        Transform body = RideBody();
        for (int side = 0; side < 2; side++)
        {
            Transform thigh = animator.GetBoneTransform(side == 0 ? HumanBodyBones.LeftUpperLeg : HumanBodyBones.RightUpperLeg);
            Transform shin = animator.GetBoneTransform(side == 0 ? HumanBodyBones.LeftLowerLeg : HumanBodyBones.RightLowerLeg);
            Transform foot = animator.GetBoneTransform(side == 0 ? HumanBodyBones.LeftFoot : HumanBodyBones.RightFoot);
            if (thigh == null || shin == null || foot == null) continue;
            float spread = side == 0 ? -0.08f : 0.08f;
            Point(thigh, shin, body.TransformDirection(new Vector3(spread, 0.1f, 1f)));
            Point(shin, foot, body.TransformDirection(new Vector3(0f, -0.62f, 0.78f)));
        }
    }

    static void Point(Transform bone, Transform next, Vector3 direction) =>
        bone.rotation = Quaternion.FromToRotation(next.position - bone.position, direction) * bone.rotation;

    // Out of the passenger door onto the pavement side, then a walk (into the store: gone at the door).
    IEnumerator GetOut(Vector3 walkTo, bool intoStore)
    {
        if (mia == null) yield break;
        Transform car = RideBody();
        if (seatGraph.IsValid()) seatGraph.Destroy();
        Vector3 side = car != null ? PassengerSide() : mia.transform.right;
        if (intoStore && car != null && Vector3.Dot(Flat(walkTo - car.position), side) < 0f) side = -side;   // the kerb side
        Vector3 start = (car != null ? car.position : mia.transform.position) + side * 2.1f;
        mia.transform.SetParent(null, true);
        mia.transform.position = start;
        Ground(mia.transform);
        var animator = mia.GetComponent<Animator>();
        if (animator != null) animator.Rebind();
        Walk(true);
        for (float t = 0f; t < 9f && mia != null; t += Time.deltaTime)
        {
            Vector3 to = Flat(walkTo - mia.transform.position);
            if (to.magnitude < 1.2f) break;
            mia.transform.rotation = Quaternion.Slerp(mia.transform.rotation, Quaternion.LookRotation(to.normalized), Time.deltaTime * 6f);
            mia.transform.position += mia.transform.forward * 1.4f * Time.deltaTime;
            Ground(mia.transform);
            yield return null;
        }
        if (mia != null) Destroy(mia);
        mia = null;
    }

    // ---------- Talk ----------

    AudioClip Voice(int line) => voices != null && line >= 0 && line < voices.Length ? voices[line] : null;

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

    static void Ground(Transform t) => t.position = Ground(t.position);

    static Vector3 Flat(Vector3 v) { v.y = 0f; return v; }

    static string Clock(float seconds) => string.Format("{0}:{1:00}", Mathf.FloorToInt(seconds / 60f), Mathf.FloorToInt(seconds) % 60);

    static void SetMarker(Vector3 at) { if (WaypointSystem.Instance != null) WaypointSystem.Instance.SetMarker(at); }
    static void ClearMarker() { if (WaypointSystem.Instance != null) WaypointSystem.Instance.ClearMarker(); }

    static void SetFloat(Animator a, string name, float v) { foreach (var p in a.parameters) if (p.name == name && p.type == AnimatorControllerParameterType.Float) a.SetFloat(name, v); }
    static void SetBool(Animator a, string name, bool v) { foreach (var p in a.parameters) if (p.name == name && p.type == AnimatorControllerParameterType.Bool) a.SetBool(name, v); }

    static void Toast(string text)
    {
        var map = FindFirstObjectByType<GameMapUI>();
        if (map != null) map.ShowMessage(text, 3.5f);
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

    void SetObjective(string text)
    {
        if (objective == null || objective.text == text) return;
        objective.text = text;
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
