using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

// T: whistle > taxi drives to the curb > walk up and press Enter > map opens > mark a destination
// > Esc closes the map > choose Watch the trip or Skip > arrive on the footpath.
public class TaxiService : MonoBehaviour
{
    public enum State { Idle, Whistling, TaxiComing, TaxiWaiting, ChoosingDestination, ChoosingTrip, Watching, Arriving }

    public static TaxiService Instance { get; private set; }

    [Tooltip("Yellow car without AI or physics.")]
    public GameObject taxiPrefab;
    public float approachDistance = 170f;
    [Tooltip("The lanes are signed 50 km/h, about 13.8 m/s.")]
    public float taxiSpeed = 13.5f;
    public float tripSpeed = 13.5f;
    public float braking = 7f;
    [Tooltip("The player can get in when he is this close (m) to the side of the parked taxi.")]
    public float doorReach = 2.5f;
    [Tooltip("Most the parked taxi moves from the lane centre toward the footpath. It parks this far, or less where the kerb is closer.")]
    public float curbParkOffset = 2.3f;
    [Tooltip("Gap (m) the parked taxi's side keeps from the kerb face: the gutter and the yellow edge line run ~0.9 m inside it.")]
    public float curbGap = 1f;
    [Tooltip("Half the taxi's width (m), for keeping its wheels off the kerb.")]
    public float taxiHalfWidth = 0.95f;
    [Tooltip("A taxi on its way changes course when the player's nearest curb moves this far from where it was heading.")]
    public float followThreshold = 15f;
    [Tooltip("When the drive to the player would be longer than this, a new taxi comes from nearby instead.")]
    public float followRouteLimit = 700f;
    [Tooltip("Seconds a parked taxi waits for the player to get in before it drives away.")]
    public float taxiWaitTime = 30f;

    [Header("Fare")]
    public float baseFare = 3f;
    public float farePerKm = 2.5f;

    public State CurrentState { get; private set; } = State.Idle;

    struct CameraAngle
    {
        public string name;
        public Vector3 offset;
        public float lookHeight;
    }

    // Offsets are relative to the taxi's heading. The side view stays on the road side, away from buildings.
    static readonly CameraAngle[] Angles =
    {
        new CameraAngle { name = "Chase", offset = new Vector3(0f, 3.2f, -8.5f), lookHeight = 1.3f },
        new CameraAngle { name = "High", offset = new Vector3(0f, 11f, -14f), lookHeight = 1f },
        new CameraAngle { name = "Side", offset = new Vector3(7.5f, 2.4f, -1f), lookHeight = 1.1f },
        new CameraAngle { name = "Front", offset = new Vector3(0f, 2.4f, 8.5f), lookHeight = 1.1f },
    };

    AudioSource whistleSource;
    AudioClip whistleClip;
    GameObject taxi;
    readonly RaycastHit[] sensorHits = new RaycastHit[16];
    public TaxiRoadUser RoadUser { get; private set; }
    RoadNetwork.RoadPoint taxiStop;

    // The drive to the player, replaced whenever the player moves somewhere else
    List<Vector3> followPath;
    readonly List<RoadNetwork.Link> followLinks = new List<RoadNetwork.Link>();
    int followLane;
    float followSpeed;
    bool followKeepHeading;
    bool followRerouted;
    bool followRespawn;
    RoadNetwork.RoadPoint followStop;
    float nextFollowCheck;
    float waitLeft;

    // Trip state
    bool tripWatch, tripSkip, tripBack;
    bool skipRequested;
    int cameraIndex;
    bool cameraFollowing;
    Vector3 cameraSavedLocal;
    float tripFare;

    void Awake()
    {
        Instance = this;
        whistleSource = gameObject.AddComponent<AudioSource>();
        whistleSource.spatialBlend = 0f;
        whistleSource.playOnAwake = false;
        whistleClip = MakeWhistle();
    }

    void Start()
    {
        var hud = TaxiHud.Instance;
        hud.WatchChosen = () => tripWatch = true;
        hud.SkipChosen = () => tripSkip = true;
        hud.RideSkip = () => skipRequested = true;
        hud.RideCamera = NextCamera;
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    void NextCamera()
    {
        cameraIndex = (cameraIndex + 1) % Angles.Length;
    }

    void Update()
    {
        var map = GameMapUI.Instance;
        var player = GamePlayer.Current;
        var hud = TaxiHud.Instance;
        if (map == null || player == null || hud == null) return;
        if (CurrentState != State.Idle && PlayerDown()) CallOff(map);

        switch (CurrentState)
        {
            case State.Idle:
                bool canWhistle = CanWhistle;
                map.SetHint((canWhistle ? "T: whistle for a taxi     " : "") + "M: map" + GamePlayer.ExtraKeysHint);
                if (canWhistle && GameInput.WhistleDown && !map.IsMapOpen && !GamePlayer.MenuOpen) StartCoroutine(CallTaxi());
                break;
            case State.Whistling:
                map.SetHint("");
                break;
            case State.TaxiComing:
                map.SetHint("");
                hud.SetTaxiLabel(taxi != null ? taxi.transform : null, "TAXI ON ITS WAY");
                break;
            case State.TaxiWaiting:
                hud.SetTaxiLabel(taxi != null ? taxi.transform : null, "YOUR TAXI");
                UpdateWaiting(map, player);
                break;
            case State.ChoosingTrip:
                if (GameInput.WatchOptionDown) tripWatch = true;
                else if (GameInput.SkipOptionDown || GameInput.EnterDown) tripSkip = true;
                else if (GameInput.CancelDown) tripBack = true;
                break;
            case State.Watching:
                if (GameInput.EnterDown) skipRequested = true;
                if (GameInput.CameraDown) NextCamera();
                break;
        }
    }

    void LateUpdate()
    {
        if (!cameraFollowing || taxi == null) return;
        var player = GamePlayer.Current;
        var cameraTransform = player.CameraPivot;
        Transform car = taxi.transform;

        // The player has no body in the car; it comes along so traffic and the minimap follow the trip.
        player.SetRidingPose(car.position, car.eulerAngles.y);

        var angle = Angles[cameraIndex];
        Quaternion heading = Quaternion.Euler(0f, car.eulerAngles.y, 0f);
        Vector3 look = car.position + Vector3.up * angle.lookHeight;
        Vector3 desired = car.position + heading * angle.offset;

        // Pull in rather than clip through a wall.
        Vector3 toCamera = desired - look;
        if (Physics.Raycast(look, toCamera.normalized, out RaycastHit hit, toCamera.magnitude, ~LayerMask.GetMask("Traffic AI"), QueryTriggerInteraction.Ignore))
        {
            desired = hit.point - toCamera.normalized * 0.4f;
        }

        float smoothing = 1f - Mathf.Exp(-6f * Time.deltaTime);
        cameraTransform.position = Vector3.Lerp(cameraTransform.position, desired, smoothing);
        cameraTransform.rotation = Quaternion.LookRotation(look - cameraTransform.position);
    }

    /// <summary>A taxi is of use now: on foot and dry, and not during a mission (off then like every other side activity).</summary>
    public static bool CanWhistle
    {
        get
        {
            var player = GamePlayer.Current;
            if (player == null || GamePlayer.InVehicle || PlayerDown()) return false;
            if (SideActivityLock.Locked || OpenworldCrime.Story.Missions.PackageDropMission.AtTheBoat) return false;
            var manager = player.transform.GetComponent<OpenworldCrime.Player.PlayerManager>();
            return manager == null || manager.CurrentState != OpenworldCrime.Player.PlayerState.Swim;
        }
    }

    static bool PlayerDown()
    {
        var player = GamePlayer.Current;
        var body = player != null ? player.transform.GetComponent<Invector.vCharacterController.vThirdPersonController>() : null;
        return body != null && (body.isDead || body.currentHealth <= 0f);
    }

    // The player died: he comes back at the hospital, so the taxi here is of no use to him and he can call another one there.
    void CallOff(GameMapUI map)
    {
        switch (CurrentState)
        {
            case State.TaxiComing:
                map.TrackedTaxi = null;
                if (taxi != null) Destroy(taxi);
                taxi = null;   // CallTaxi sees it is gone and ends
                break;
            case State.TaxiWaiting:
                TaxiLeaves(map, null);
                break;
            case State.ChoosingDestination:
                map.CloseFullMap();   // EnterTaxi goes on from here
                break;
        }
    }

    /// <summary>The taxi is parked and the player stands beside it (the GET IN button and Enter).</summary>
    public bool PlayerAtTaxi
    {
        get
        {
            var player = GamePlayer.Current;
            if (CurrentState != State.TaxiWaiting || taxi == null || player == null) return false;
            Vector3 to = player.transform.position - taxi.transform.position;
            if (Mathf.Abs(to.y) > 3f) return false;
            // Distance to the car's outline, not to its middle.
            float side = Mathf.Max(0f, Mathf.Abs(Vector3.Dot(to, taxi.transform.right)) - taxiHalfWidth);
            float along = Mathf.Max(0f, Mathf.Abs(Vector3.Dot(to, taxi.transform.forward)) - 2.3f);
            return side * side + along * along <= doorReach * doorReach;
        }
    }

    /// <summary>A taxi is parked but the player is not at it: another whistle brings it to him.</summary>
    public bool CanWhistleAgain => CurrentState == State.TaxiWaiting && !PlayerAtTaxi && CanWhistle;

    void UpdateWaiting(GameMapUI map, IGamePlayer player)
    {
        if (map.IsMapOpen) return;
        if (taxi == null)
        {
            CurrentState = State.Idle;
            return;
        }
        waitLeft -= Time.deltaTime;
        if (waitLeft <= 0f)
        {
            TaxiLeaves(map, "Your taxi got tired of waiting");
            return;
        }
        bool inRange = PlayerAtTaxi;
        string leaving = "     Leaving in " + Mathf.CeilToInt(waitLeft) + "s";
        bool canWhistle = CanWhistleAgain;
        map.SetHint((inRange ? "Enter: get in the taxi" : canWhistle ? "Walk to the taxi     T: whistle again" : "Walk to the taxi") + leaving);
        if (inRange && GameInput.EnterDown) StartCoroutine(EnterTaxi());
        else if (canWhistle && GameInput.WhistleDown && !GamePlayer.MenuOpen) StartCoroutine(CallTaxi());
    }

    // It pulls out and drives off down the road.
    void TaxiLeaves(GameMapUI map, string message)
    {
        TaxiHud.Instance.SetTaxiLabel(null, null);
        map.TrackedTaxi = null;
        if (message != null) map.ShowMessage(message, 3.5f, "TAXI");
        var departLinks = new List<RoadNetwork.Link>();
        var departure = RoadNetwork.Instance.BuildDepartPath(taxiStop, 110f, departLinks);
        RoadNetwork.OffsetToCurb(departure, ParkOffset(taxiStop), 20f, 0f);
        StartCoroutine(DriveAwayAndRemove(taxi, departure, departLinks, taxiStop.lane));
        taxi = null;
        CurrentState = State.Idle;
    }

    IEnumerator CallTaxi()
    {
        CurrentState = State.Whistling;
        var map = GameMapUI.Instance;
        var player = GamePlayer.Current;
        TaxiHud.Instance.SetTaxiLabel(null, null);
        whistleSource.PlayOneShot(whistleClip);
        map.ShowMessage("*whistle*", 1.5f, "TAXI");
        yield return new WaitForSeconds(whistleClip.length + 0.2f);
        if (PlayerDown())
        {
            if (taxi != null) TaxiLeaves(map, null);
            CurrentState = State.Idle;
            yield break;
        }

        var network = RoadNetwork.Instance;
        if (network == null || !network.TryFindCurbStop(player.transform.position, out RoadNetwork.RoadPoint stop))
        {
            map.ShowMessage("No road nearby for a taxi", 3.5f, "TAXI");
            CurrentState = taxi != null ? State.TaxiWaiting : State.Idle;
            yield break;
        }

        // Parked at his nearest kerb already: it just waits for him again.
        if (taxi != null && FlatDistance(stop.position, taxiStop.position) < followThreshold)
        {
            map.ShowMessage("Your taxi is right here", 3.5f, "TAXI");
            waitLeft = taxiWaitTime;
            CurrentState = State.TaxiWaiting;
            yield break;
        }

        // A taxi already out there drives over; otherwise one comes from down the road.
        if (taxi == null || !TryRouteFromTaxi(stop, 0f, out bool _)) SpawnTaxiBehind(stop);
        CurrentState = State.TaxiComing;

        while (true)
        {
            followRerouted = followRespawn = false;
            nextFollowCheck = Time.time + 1f;
            yield return DriveAlong(taxi.transform, followPath, taxiSpeed, true, PlayerLeftStop, followLinks, followLane, null, followSpeed, followKeepHeading);
            if (taxi == null)
            {
                CurrentState = State.Idle;
                yield break;
            }
            if (stuckCar == taxi.transform)
            {
                stuckCar = null;
                TaxiHud.Instance.SetTaxiLabel(null, null);
                map.TrackedTaxi = null;
                map.ShowMessage("Your taxi couldn't get through", 3.5f, "TAXI");
                Destroy(taxi);
                taxi = null;
                CurrentState = State.Idle;
                yield break;
            }
            if (followRespawn) SpawnTaxiBehind(followStop);
            if (followRerouted || followRespawn) continue;

            // Reached the stop, but the player may have kept walking during the last stretch.
            network.TryFindCurbStop(player.transform.position, out stop);
            if (FlatDistance(stop.position, taxiStop.position) < followThreshold) break;
            if (!TryRouteFromTaxi(stop, 0f, out bool _)) SpawnTaxiBehind(stop);
        }

        map.ShowMessage("Your taxi is here", 3.5f, "TAXI");
        waitLeft = taxiWaitTime;
        CurrentState = State.TaxiWaiting;
    }

    void SpawnTaxiBehind(RoadNetwork.RoadPoint stop)
    {
        followPath = RoadNetwork.Instance.BuildApproachPath(stop, approachDistance, followLinks, out followLane);
        RoadNetwork.OffsetToCurb(followPath, ParkOffset(stop), 0f, 30f);
        if (taxi != null) Destroy(taxi);
        taxi = Instantiate(taxiPrefab, followPath[0], Quaternion.identity);
        taxi.name = "Taxi";
        GameMapUI.Instance.TrackedTaxi = taxi.transform;
        taxiStop = stop;
        followSpeed = 0f;
        followKeepHeading = false;
    }

    // Plans a drive from wherever the taxi is now, without stopping or turning around on the spot.
    // tooFar means there is no sensible route; otherwise false only means "not from here, try again shortly".
    bool TryRouteFromTaxi(RoadNetwork.RoadPoint stop, float speed, out bool tooFar)
    {
        tooFar = false;
        var network = RoadNetwork.Instance;
        Transform car = taxi.transform;
        float stoppingDistance = speed * speed / (2f * braking);
        RoadNetwork.RoadPoint start;
        if (!network.TryFindLaneAhead(car.position, car.forward, stoppingDistance + 8f, out start)
            && (speed > 1f || !network.TryFindLaneAhead(car.position, car.forward, 3f, out start))) return false;

        // The stop is just ahead, too close to reach from here: carry on until the current drive ends.
        Vector3 toStop = stop.position - car.position;
        if (start.lane == stop.lane && start.index > stop.index && Vector3.Dot(toStop, car.forward) > 0f) return false;

        var route = new List<Vector3>();
        var links = new List<RoadNetwork.Link>();
        if (!network.TryFindRoute(start, stop, route, links) || PathLength(route) > followRouteLimit)
        {
            tooFar = true;
            return false;
        }
        RoadNetwork.OffsetToCurb(route, ParkOffset(stop), 0f, 30f);
        route.Insert(0, car.position);

        followPath = route;
        followLinks.Clear();
        followLinks.AddRange(links);
        followLane = start.lane;
        followSpeed = speed;
        followKeepHeading = true;
        taxiStop = stop;
        return true;
    }

    // Checked while the taxi drives over. True ends the current drive so CallTaxi can start the new one.
    bool PlayerLeftStop(float speed)
    {
        if (taxi == null) return true;    // called off
        if (passingCar == taxi.transform || Time.time < nextFollowCheck) return false;
        nextFollowCheck = Time.time + 0.5f;
        var network = RoadNetwork.Instance;
        if (!network.TryFindCurbStop(GamePlayer.Current.transform.position, out followStop)) return false;
        if (FlatDistance(followStop.position, taxiStop.position) < followThreshold) return false;

        followRerouted = TryRouteFromTaxi(followStop, speed, out followRespawn);
        return followRerouted || followRespawn;
    }

    static float FlatDistance(Vector3 a, Vector3 b)
    {
        a.y = b.y;
        return Vector3.Distance(a, b);
    }

    IEnumerator EnterTaxi()
    {
        var player = GamePlayer.Current;
        var map = GameMapUI.Instance;
        var hud = TaxiHud.Instance;
        var waypoints = WaypointSystem.Instance;
        var network = RoadNetwork.Instance;
        player.SetControl(false);
        hud.SetTaxiLabel(null, null);

        var tripPath = new List<Vector3>();
        var tripLinks = new List<RoadNetwork.Link>();
        RoadNetwork.RoadPoint destination;

        while (true)
        {
            CurrentState = State.ChoosingDestination;
            map.SetHint("");
            map.OpenToChooseDestination();
            while (map.IsMapOpen) yield return null;
            if (PlayerDown())
            {
                TaxiLeaves(map, null);
                yield break;
            }

            if (!waypoints.HasMarker)
            {
                // Closed the map without choosing: the taxi keeps waiting.
                player.SetControl(true);
                map.ShowMessage("No destination chosen", 3.5f, "TAXI");
                waitLeft = taxiWaitTime;
                CurrentState = State.TaxiWaiting;
                yield break;
            }

            network.TryFindCurbStop(waypoints.MarkerPosition, out destination);
            bool hasRoute = network.TryFindRoute(taxiStop, destination, tripPath, tripLinks);
            if (!hasRoute)
            {
                tripPath.Clear();
                tripPath.Add(taxiStop.position);
                tripPath.Add(destination.position);
            }
            RoadNetwork.OffsetToCurb(tripPath, ParkOffset(destination), 25f, 30f);
            float length = PathLength(tripPath);
            tripFare = FareFor(length);
            var money = OpenworldCrime.Economy.MoneyManager.Instance;
            if (money != null && !money.CanAfford(Mathf.RoundToInt(tripFare)))
            {
                // Not enough cash for this trip: the taxi keeps waiting, a nearer place may do.
                player.SetControl(true);
                map.ShowMessage("You need " + TaxiHud.FormatFare(tripFare) + " for this trip", 3.5f, "TAXI");
                waitLeft = taxiWaitTime;
                CurrentState = State.TaxiWaiting;
                yield break;
            }

            // Let the player choose how to get there.
            tripWatch = tripSkip = tripBack = false;
            CurrentState = State.ChoosingTrip;
            player.LockCursor(false);
            hud.ShowOptions((length / 1000f).ToString("0.0") + " km     " + FormatTime(length / AverageSpeed()) + "     Fare " + TaxiHud.FormatFare(tripFare));
            yield return null;
            while (!tripWatch && !tripSkip && !tripBack && !PlayerDown()) yield return null;
            hud.HideOptions();
            if (PlayerDown())
            {
                TaxiLeaves(map, null);
                yield break;
            }
            if (tripBack) continue;

            // Without a drivable route there is nothing to watch.
            if (tripWatch && hasRoute) yield return WatchTrip(tripPath, tripLinks, destination);
            else yield return FinishTrip(destination, false);
            yield break;
        }
    }

    float AverageSpeed()
    {
        // Turns and slowing down keep the real average below top speed.
        return tripSpeed * 0.8f;
    }

    // Whole dollars, like every price in the game: what the meter shows is what is paid.
    float FareFor(float metres)
    {
        return Mathf.Ceil(baseFare + farePerKm * metres / 1000f);
    }

    static float PathLength(List<Vector3> path)
    {
        float total = 0f;
        for (int i = 1; i < path.Count; i++) total += Vector3.Distance(path[i - 1], path[i]);
        return total;
    }

    static string FormatTime(float seconds)
    {
        int s = Mathf.CeilToInt(seconds);
        return (s / 60).ToString("00") + ":" + (s % 60).ToString("00");
    }

    IEnumerator WatchTrip(List<Vector3> path, List<RoadNetwork.Link> links, RoadNetwork.RoadPoint destination)
    {
        CurrentState = State.Watching;
        var player = GamePlayer.Current;
        var hud = TaxiHud.Instance;
        var waypoints = WaypointSystem.Instance;
        var blink = ScreenBlink.Instance;
        var cameraTransform = player.CameraPivot;

        skipRequested = false;
        cameraIndex = 0;
        waypoints.UseRoute(path);

        // Third person: free the camera from the player and cut to the chase view behind a blink.
        yield return blink.Close(0.2f);
        cameraSavedLocal = cameraTransform.localPosition;
        cameraTransform.SetParent(null, true);
        Transform car = taxi.transform;
        Quaternion heading = Quaternion.Euler(0f, car.eulerAngles.y, 0f);
        cameraTransform.position = car.position + heading * Angles[0].offset;
        cameraFollowing = true;
        player.LockCursor(false);
        hud.ShowRideBox(true);
        hud.UpdateRideBox(baseFare, PathLength(path) / AverageSpeed(), Angles[cameraIndex].name);
        SetRadio(true);
        yield return blink.Open(0.3f);

        yield return DriveAlong(car, path, tripSpeed, true,
            _ => skipRequested,
            links, taxiStop.lane,
            (travelled, total) => hud.UpdateRideBox(FareFor(travelled), (total - travelled) / AverageSpeed(), Angles[cameraIndex].name));

        hud.ShowRideBox(false);
        yield return FinishTrip(destination, !skipRequested);
    }

    // Blink, then the player is standing on the footpath. A taxi that really drove there pulls away.
    IEnumerator FinishTrip(RoadNetwork.RoadPoint destination, bool taxiDroveThere)
    {
        CurrentState = State.Arriving;
        var player = GamePlayer.Current;
        var waypoints = WaypointSystem.Instance;
        var map = GameMapUI.Instance;
        var blink = ScreenBlink.Instance;
        var network = RoadNetwork.Instance;
        var cameraTransform = player.CameraPivot;

        yield return blink.Blink(0.18f, 0.14f);
        yield return new WaitForSeconds(0.1f);
        yield return blink.Close(0.3f);

        cameraFollowing = false;
        SetRadio(false);
        if (cameraTransform.parent != player.transform)
        {
            cameraTransform.SetParent(player.transform, false);
            cameraTransform.localPosition = cameraSavedLocal;
            cameraTransform.localRotation = Quaternion.identity;
        }
        player.Teleport(FindFootpath(destination), Quaternion.LookRotation(destination.direction).eulerAngles.y);
        player.ResetLook();
        waypoints.EndTrip();
        map.TrackedTaxi = null;

        var leaving = taxi;
        taxi = null;
        if (taxiDroveThere && leaving != null)
        {
            var departLinks = new List<RoadNetwork.Link>();
            var departure = network.BuildDepartPath(destination, 110f, departLinks);
            RoadNetwork.OffsetToCurb(departure, ParkOffset(destination), 20f, 0f);
            StartCoroutine(DriveAwayAndRemove(leaving, departure, departLinks, destination.lane));
        }
        else if (leaving != null)
        {
            Destroy(leaving);
        }

        yield return new WaitForSeconds(0.4f);
        player.SetControl(true);
        player.LockCursor(true);
        yield return blink.Open(0.45f);
        var money = OpenworldCrime.Economy.MoneyManager.Instance;
        if (money != null) money.TrySpend(Mathf.Min(Mathf.RoundToInt(tripFare), money.Balance));
        map.ShowMessage("You have arrived     Fare " + TaxiHud.FormatFare(tripFare), 3.5f, "TAXI");
        CurrentState = State.Idle;
    }

    // The car radio plays during the ride, as if the player were in a car.
    OpenworldCrime.Audio.RadioManager radio;
    void SetRadio(bool riding)
    {
        if (radio == null) radio = FindFirstObjectByType<OpenworldCrime.Audio.RadioManager>(FindObjectsInactive.Include);
        if (radio != null) radio.SetPassenger(riding);
    }

    IEnumerator DriveAwayAndRemove(GameObject car, List<Vector3> path, List<RoadNetwork.Link> links, int lane)
    {
        yield return DriveAlong(car.transform, path, taxiSpeed, false, null, links, lane);
        if (car != null) Destroy(car);
    }

    // How far from the lane centre the taxi parks at this stop: up to the kerb (where the road colliders end, or the ground
    // steps up) less half the car and a small gap, so its wheels stay on the road. A fixed offset put it up on the kerb on
    // narrower roads.
    static readonly RaycastHit[] groundHits = new RaycastHit[8];
    Transform roadColliders;

    float ParkOffset(RoadNetwork.RoadPoint stop)
    {
        if (roadColliders == null)
        {
            var go = GameObject.Find("Traffic Road Colliders");
            if (go != null) roadColliders = go.transform;
        }
        Vector3 left = new Vector3(-stop.direction.z, 0f, stop.direction.x);
        if (left.sqrMagnitude < 0.0001f) return curbParkOffset;
        left.Normalize();
        float limit = curbParkOffset + taxiHalfWidth + curbGap;
        bool? byColliders = null;
        for (float d = 0.2f; d <= limit; d += 0.1f)
        {
            if (!GroundAt(stop.position + left * d, stop.position.y, out Collider ground, out float height)) continue;
            bool road = roadColliders != null && ground.transform.IsChildOf(roadColliders);
            if (byColliders == null) byColliders = road; // lane centre on a road collider: its edge is the kerb
            bool kerb = height - stop.position.y > 0.05f || (byColliders.Value && !road);
            if (kerb) return Mathf.Clamp(d - taxiHalfWidth - curbGap, 0.2f, curbParkOffset);
        }
        return curbParkOffset;
    }

    // The static ground under a point (cars, people and the taxi itself are skipped).
    bool GroundAt(Vector3 point, float roadY, out Collider ground, out float height)
    {
        ground = null;
        height = 0f;
        int n = Physics.RaycastNonAlloc(new Vector3(point.x, roadY + 2f, point.z), Vector3.down, groundHits, 4f, ~(1 << 2), QueryTriggerInteraction.Ignore);
        float best = float.MaxValue;
        for (int i = 0; i < n; i++)
        {
            Collider c = groundHits[i].collider;
            if (c.attachedRigidbody != null || c is CharacterController) continue;
            if (taxi != null && c.transform.IsChildOf(taxi.transform)) continue;
            if (groundHits[i].point.y > roadY + 1f) continue; // awnings, bridges overhead
            if (groundHits[i].distance < best) { best = groundHits[i].distance; ground = c; height = groundHits[i].point.y; }
        }
        return ground != null;
    }

    // A spot on the footpath beside the stop, with ground under it and room to stand.
    // Bridges have no wide footpath, so it tries closer spots until one fits.
    Vector3 FindFootpath(RoadNetwork.RoadPoint stop)
    {
        int mask = ~LayerMask.GetMask("Traffic AI");
        Vector3 curb = new Vector3(-stop.direction.z, 0f, stop.direction.x);
        foreach (float distance in new[] { 5.5f, 4.8f, 4f, 3.2f, 2.4f })
        {
            Vector3 spot = stop.position + curb * distance;
            if (!Physics.Raycast(spot + Vector3.up * 2.5f, Vector3.down, out RaycastHit hit, 6f, mask, QueryTriggerInteraction.Ignore)) continue;
            if (Mathf.Abs(hit.point.y - stop.position.y) > 1.2f) continue;
            Vector3 feet = hit.point + Vector3.up * 0.05f;
            if (Physics.CheckCapsule(feet + Vector3.up * 0.5f, feet + Vector3.up * 1.5f, 0.3f, mask, QueryTriggerInteraction.Ignore)) continue;
            return feet;
        }
        return stop.position + curb * curbParkOffset + Vector3.up * 0.05f;
    }

    IEnumerator DriveAlong(Transform car, List<Vector3> path, float topSpeed, bool stopAtEnd,
        Func<float, bool> cancel, List<RoadNetwork.Link> links, int firstLane, Action<float, float> progress = null,
        float startSpeed = 0f, bool keepHeading = false)
    {
        if (path.Count < 2) yield break;
        // Parked a little short of the stop (someone stood there): drive on from where it is, no jump.
        if (Vector3.Dot(path[0] - car.position, car.forward) > 1f && FlatDistance(path[0], car.position) < 12f) path.Insert(0, car.position);
        var distance = new float[path.Count];
        for (int i = 1; i < path.Count; i++) distance[i] = distance[i - 1] + Vector3.Distance(path[i - 1], path[i]);
        float total = distance[path.Count - 1];
        var roadUser = new TaxiRoadUser(path, distance, RoadNetwork.Instance, firstLane, links);
        RoadUser = roadUser;
        float travelled = 0f, speed = startSpeed;
        int segment = 0;
        float side = 0f, sideTarget = 0f;       // metres right of the path while it goes round something
        float passedAt = 0f, blockedFor = 0f, stuckFor = 0f;
        car.position = path[0];
        Vector3 startAhead = SampleFrom(path, distance, 3f, 0);
        if (!keepHeading && (startAhead - path[0]).sqrMagnitude > 0.01f) car.rotation = Quaternion.LookRotation(startAhead - path[0]);

        while (travelled < total)
        {
            if (car == null || (cancel != null && cancel(speed)))
            {
                roadUser.ReleaseAll();
                yield break;
            }
            float dt = Time.deltaTime;

            float target = topSpeed;
            if (stopAtEnd) target = Mathf.Min(target, Mathf.Sqrt(2f * braking * Mathf.Max(total - travelled, 0f)) + 0.4f);

            // Slow for bends: compare the direction now with the direction a little further on.
            Vector3 here = SampleFrom(path, distance, travelled, segment);
            Vector3 near = SampleFrom(path, distance, travelled + 5f, segment);
            Vector3 far = SampleFrom(path, distance, travelled + 22f, segment);
            float bend = Vector3.Angle(near - here, far - near);
            target = Mathf.Min(target, Mathf.Lerp(topSpeed, 7f, Mathf.Clamp01(bend / 55f)));

            // Junction right of way and the queue ahead, through the same reservations traffic uses.
            target = Mathf.Min(target, roadUser.Tick(travelled, speed, braking, dt));

            // Stop for anyone actually in the way: cars, people and the player. While going round something, look along that line.
            Vector3 along = near - here;
            along = along.sqrMagnitude > 0.01f ? along.normalized : car.forward;
            Vector3 right = new Vector3(along.z, 0f, -along.x).normalized;
            bool passing = sideTarget != 0f || Mathf.Abs(side) > 0.05f;
            float look = speed < 0.5f ? 5.5f : 4f + speed;   // once stopped it looks a little further, or it creeps at the edge of its sight
            Ahead ahead = passing
                ? LookAhead(car, here + right * sideTarget, along, look, out float gap)
                : LookAhead(car, car.position, car.forward, look, out gap);
            if (ahead != Ahead.Clear && !(ahead == Ahead.Traffic && roadUser.GaveUpWaiting)) target = 0f;

            // A parked car or someone standing in the lane doesn't move on like traffic does: go round when there is room.
            bool standing = speed < 0.5f && (ahead == Ahead.Person || ahead == Ahead.Vehicle);
            blockedFor = standing ? blockedFor + dt : 0f;
            stuckFor = standing ? stuckFor + dt : speed > 1f ? 0f : stuckFor;
            if (blockedFor > PassAfter)
            {
                // As good as there: park behind whoever stands at the stop.
                float left = total - travelled;
                if (stopAtEnd && !passing && left < (ahead == Ahead.Person ? 8f : 5f)) break;
                bool tooClose = gap < 3f;
                if (tooClose && !passing && stuckFor < StuckAfter && travelled > 0f && LineClear(car, here, along, 0f, -6f, -2.7f, false))
                {
                    // No room to swing out: back up a little first.
                    travelled = Mathf.Max(0f, travelled - 1.2f * dt);
                    segment = 0;
                }
                else blockedFor -= 0.5f;   // no room now: look again in half a second
                if (!tooClose && TryFindWayRound(car, here, along, right, 2.5f + gap + 8f, out float way))
                {
                    sideTarget = way;
                    passedAt = travelled + 2.5f + gap + 7f;
                    blockedFor = 0f;
                }
                else if (stuckFor > StuckAfter && progress == null)
                {
                    // Boxed in (a ride just waits: the player can skip it).
                    stuckCar = car;
                    roadUser.ReleaseAll();
                    yield break;
                }
            }
            if (sideTarget != 0f && travelled > passedAt && LineClear(car, here, along, 0f, -5f, 9f, false)) sideTarget = 0f;
            if (passing) target = Mathf.Min(target, 5f);
            if (taxi != null && car == taxi.transform) passingCar = passing ? car : null;
            side = Mathf.MoveTowards(side, sideTarget, speed * 0.6f * dt);

            speed = Mathf.MoveTowards(speed, target, (target < speed ? braking * 2f : 5f) * dt);
            travelled = Mathf.Min(total, travelled + speed * dt);

            while (segment < path.Count - 2 && distance[segment + 1] < travelled) segment++;
            Vector3 position = SampleFrom(path, distance, travelled, segment) + right * side;
            car.position = position;
            Vector3 next = passing
                ? position + along * 3f + right * (Mathf.MoveTowards(side, sideTarget, 1.8f) - side)
                : SampleFrom(path, distance, travelled + 3f, segment);
            if ((next - position).sqrMagnitude > 0.01f)
            {
                car.rotation = Quaternion.Slerp(car.rotation, Quaternion.LookRotation(next - position), 1f - Mathf.Exp(-8f * dt));
            }
            progress?.Invoke(travelled, total);
            yield return null;
        }
        // Parked: other cars may pass, or use the lane again once it has gone.
        if (passingCar == car) passingCar = null;
        roadUser.ReleaseAll();
        if (stopAtEnd) yield return SettleAtKerb(car);
    }

    // The planned curb offset is measured at the stop's lane point; on bends the car ends up a little off it. Measured again
    // from where the car really stands, it eases sideways (and straightens) so its left wheels keep Curb Gap off the kerb.
    IEnumerator SettleAtKerb(Transform car)
    {
        if (car == null) yield break;
        Vector3 forward = Vector3.ProjectOnPlane(car.forward, Vector3.up).normalized;
        Vector3 left = new Vector3(-forward.z, 0f, forward.x);
        float kerb = -1f;
        bool? byColliders = null;
        if (roadColliders == null)
        {
            var go = GameObject.Find("Traffic Road Colliders");
            if (go != null) roadColliders = go.transform;
        }
        float roadY = car.position.y;
        for (float d = 0f; d <= 4.5f; d += 0.1f)
        {
            if (!GroundAt(car.position + left * d, roadY, out Collider ground, out float height)) continue;
            bool road = roadColliders != null && ground.transform.IsChildOf(roadColliders);
            if (byColliders == null) { byColliders = road; roadY = height; }
            if (height - roadY > 0.05f || (byColliders.Value && !road)) { kerb = d; break; }
        }
        if (kerb < 0f) yield break; // no kerb in reach (open road edge): stay where it stopped
        float shift = Mathf.Clamp(kerb - taxiHalfWidth - curbGap, -2f, 2f);
        shift = ShiftClearOfPlayer(car, left, shift);
        if (Mathf.Abs(shift) < 0.1f) yield break;
        Vector3 from = car.position, to = car.position + left * shift;
        if (VehicleAt(car, to, forward)) yield break;   // a parked car has that spot
        Quaternion fromRotation = car.rotation;
        for (float t = 0f; t < 1f && car != null; t += Time.deltaTime / 0.6f)
        {
            float k = Mathf.SmoothStep(0f, 1f, t);
            car.position = Vector3.Lerp(from, to, k);
            car.rotation = Quaternion.Slerp(fromRotation, Quaternion.LookRotation(forward), k);
            yield return null;
        }
        if (car != null) car.SetPositionAndRotation(to, Quaternion.LookRotation(forward));
    }

    enum Ahead { Clear, Traffic, Person, Vehicle }

    // Seconds the taxi stands behind a parked car or a person before it goes round.
    const float PassAfter = 2.5f;
    // Boxed in for this long on its way to the player, it gives up.
    const float StuckAfter = 45f;
    readonly Collider[] lineHits = new Collider[24];
    Transform passingCar;   // the player's taxi while it goes round something: no new route until it is past
    Transform stuckCar;

    // The nearest thing in the way along a line, and how far off it is.
    Ahead LookAhead(Transform car, Vector3 from, Vector3 direction, float range, out float gap)
    {
        // People are looked for across the taxi's full width, vehicles only inside its lane.
        Vector3 start = from + direction * 2.5f + Vector3.up * 1.4f;
        Vector3 across = new Vector3(direction.z, 0f, -direction.x).normalized;
        int count = Physics.SphereCastNonAlloc(start, 1.2f, direction, sensorHits, range, ~0, QueryTriggerInteraction.Ignore);
        var found = Ahead.Clear;
        gap = range;
        for (int i = 0; i < count; i++)
        {
            if (sensorHits[i].distance > gap) continue;
            var kind = KindOf(car, sensorHits[i].collider);
            if (kind == Ahead.Clear) continue;
            if (kind != Ahead.Person)
            {
                // Already touching at the start of the sweep there is no hit point: take the collider's nearest one.
                var hit = sensorHits[i].collider;
                Vector3 point = sensorHits[i].distance > 0f ? sensorHits[i].point
                    : hit is MeshCollider mesh && !mesh.convex ? hit.bounds.ClosestPoint(start) : hit.ClosestPoint(start);
                if (Mathf.Abs(Vector3.Dot(point - start, across)) > 0.9f) continue;
            }
            found = kind;
            gap = sensorHits[i].distance;
        }
        return found;
    }

    static Ahead KindOf(Transform car, Collider hit)
    {
        if (hit.transform.IsChildOf(car)) return Ahead.Clear;
        // The player (Invector: a capsule on a rigidbody, no CharacterController): the taxi drove into him.
        if (IsPlayer(hit) || hit is CharacterController || hit.GetComponentInParent<PedestrianWalker>() != null) return Ahead.Person;
        var body = hit.attachedRigidbody;
        if (body == null) return Ahead.Clear;
        var traffic = hit.GetComponentInParent<TSTrafficAI>();
        if (traffic != null && traffic.enabled) return Ahead.Traffic;
        // The player's cars, parked or abandoned ones and wrecks; not bins, cones and other loose things.
        return traffic != null || body.mass >= 100f || hit.GetComponentInParent<OpenworldCrime.Vehicles.IVehicleController>() != null
            ? Ahead.Vehicle : Ahead.Clear;
    }

    // Room to pass on the right (away from the kerb), else on the left: free of cars, people and walls, and on the road.
    bool TryFindWayRound(Transform car, Vector3 here, Vector3 along, Vector3 right, float length, out float way)
    {
        for (int direction = 1; direction >= -1; direction -= 2)
        {
            for (float offset = 2.2f; offset < 4.1f; offset += 0.6f)
            {
                way = offset * direction;
                if (RoadUnder(here, along, right, way, length) && LineClear(car, here, along, way, -8f, length, true)) return true;
            }
        }
        way = 0f;
        return false;
    }

    // The outer wheels stay on the road all along the line: no kerb, footpath or drop.
    bool RoadUnder(Vector3 here, Vector3 along, Vector3 right, float offset, float length)
    {
        float edge = offset + Mathf.Sign(offset) * taxiHalfWidth;
        for (int i = 0; i <= 4; i++)
        {
            Vector3 middle = here + along * (length * i / 4f);
            if (!GroundAt(middle, middle.y, out Collider lane, out float laneHeight)) return false;
            if (!GroundAt(middle + right * edge, middle.y, out Collider ground, out float height)) return false;
            if (Mathf.Abs(height - laneHeight) > 0.12f) return false;
            if (roadColliders != null && lane.transform.IsChildOf(roadColliders) && !ground.transform.IsChildOf(roadColliders)) return false;
        }
        return true;
    }

    // Nothing stands in a car-wide strip beside the path, from "back" to "front" metres ahead.
    bool LineClear(Transform car, Vector3 here, Vector3 along, float offset, float back, float front, bool walls)
    {
        Vector3 right = new Vector3(along.z, 0f, -along.x).normalized;
        Vector3 centre = here + right * offset + along * ((front + back) * 0.5f) + Vector3.up * 1.1f;
        int count = Physics.OverlapBoxNonAlloc(centre, new Vector3(taxiHalfWidth + 0.15f, 0.5f, (front - back) * 0.5f), lineHits,
            Quaternion.LookRotation(along), ~0, QueryTriggerInteraction.Ignore);
        if (count == lineHits.Length) return false;
        for (int i = 0; i < count; i++)
        {
            var hit = lineHits[i];
            if (KindOf(car, hit) != Ahead.Clear) return false;
            if (walls && hit.attachedRigidbody == null && !hit.transform.IsChildOf(car)) return false;
        }
        return true;
    }

    bool VehicleAt(Transform car, Vector3 position, Vector3 forward)
    {
        int count = Physics.OverlapBoxNonAlloc(position + Vector3.up * 1f, new Vector3(taxiHalfWidth, 0.5f, 2.3f), lineHits,
            Quaternion.LookRotation(forward), ~0, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < count; i++)
        {
            var kind = KindOf(car, lineHits[i]);
            if (kind == Ahead.Vehicle || kind == Ahead.Traffic) return true;
        }
        return false;
    }

    static bool IsPlayer(Collider hit)
    {
        var player = GamePlayer.Current;
        return player != null && hit.transform.IsChildOf(player.transform);
    }

    // The player standing in the spot the taxi is about to ease into (beside the kerb): how far it may still move sideways.
    float ShiftClearOfPlayer(Transform car, Vector3 left, float shift)
    {
        var player = GamePlayer.Current;
        if (player == null || Mathf.Abs(shift) < 0.01f) return shift;
        Vector3 to = player.transform.position - car.position;
        if (Mathf.Abs(to.y) > 2.5f) return shift;
        Vector3 forward = Vector3.ProjectOnPlane(car.forward, Vector3.up).normalized;
        if (Mathf.Abs(Vector3.Dot(to, forward)) > 3f) return shift;   // in front of or behind the car
        float side = Vector3.Dot(to, left);                        // + : on the kerb side
        float room = Mathf.Abs(side) - taxiHalfWidth - 0.6f;       // free space between the car's side and him
        if (Mathf.Sign(side) != Mathf.Sign(shift) || room >= Mathf.Abs(shift)) return shift;
        return Mathf.Sign(shift) * Mathf.Max(0f, room);
    }

    static Vector3 SampleFrom(List<Vector3> path, float[] distance, float at, int segment)
    {
        at = Mathf.Min(at, distance[distance.Length - 1]);
        while (segment < path.Count - 2 && distance[segment + 1] < at) segment++;
        float length = distance[segment + 1] - distance[segment];
        float k = length > 0.0001f ? (at - distance[segment]) / length : 0f;
        return Vector3.Lerp(path[segment], path[segment + 1], Mathf.Clamp01(k));
    }

    // Generated in code so the project needs no audio file: rising then falling two-finger whistle.
    static AudioClip MakeWhistle()
    {
        const int rate = 44100;
        const float duration = 0.95f;
        var samples = new float[(int)(rate * duration)];
        float phase = 0f;
        var random = new System.Random(7);
        for (int i = 0; i < samples.Length; i++)
        {
            float t = i / (float)rate;
            float frequency, volume;
            if (t < 0.28f)
            {
                frequency = Mathf.Lerp(1500f, 2900f, t / 0.28f);
                volume = Mathf.Clamp01(t / 0.03f) * Mathf.Clamp01((0.28f - t) / 0.03f);
            }
            else if (t < 0.36f)
            {
                frequency = 2200f;
                volume = 0f;
            }
            else
            {
                float k = (t - 0.36f) / (duration - 0.36f);
                frequency = Mathf.Lerp(2900f, 1500f, k * k);
                volume = Mathf.Clamp01((t - 0.36f) / 0.03f) * Mathf.Clamp01((duration - t) / 0.12f);
            }
            frequency += Mathf.Sin(t * 2f * Mathf.PI * 7f) * 25f;
            phase += 2f * Mathf.PI * frequency / rate;
            float breath = (float)(random.NextDouble() * 2.0 - 1.0) * 0.05f;
            samples[i] = (Mathf.Sin(phase) + breath) * volume * 0.5f;
        }
        var clip = AudioClip.Create("Whistle", samples.Length, 1, rate, false);
        clip.SetData(samples, 0);
        return clip;
    }
}
