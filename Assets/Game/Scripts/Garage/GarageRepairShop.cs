using System.Collections;
using OpenworldCrime.Economy;
using OpenworldCrime.Player;
using OpenworldCrime.Shops;
using OpenworldCrime.UI;
using OpenworldCrime.Vehicles;
using UnityEngine;

// The garage at a petrol station (the Garage model's service bay): repairs and paint. A glowing ring with a wrench marks the spot in
// front of the shutter while the player drives a car nearby. Stopping the car in it starts the repair: the car lines up,
// the shutter rolls up, the car drives itself in, the shutter comes down, the damage is fixed (health, smoke and fire,
// dents) and paid for, the shutter rolls up again and the car drives out nose first; then the player has it back.
// A car with no damage gets a new colour instead: a panel with the colours, then the same trip through the bay, and it comes
// out in the new paint. In Chapter 5 the Don pays for that (SetPaintSponsor). Shut, with no ring or map icon, until Chapter 5
// opens it (ShopStoryLock). The player cannot get out during it, and a fixed camera outside shows it. Set up by Game >
// Garages > Set Up Petrol Station Garages.
[DisallowMultipleComponent]
public class GarageRepairShop : MonoBehaviour
{
    [Tooltip("The roller shutter (rolls up into its box above the door).")]
    public Transform shutter;
    [Tooltip("The building, used to tell which side of the shutter is outside. Empty = the largest renderer here.")]
    public Renderer building;

    [Tooltip("What a repair costs ($). Only a damaged car is taken in; without the cash the shutter stays down.")]
    public int repairPrice = 500;
    [Tooltip("What a new colour costs ($).")]
    public int paintPrice = 500;

    [Header("Entry marker")]
    [Tooltip("Distance of the marker's centre from the shutter, outside (m).")]
    public float markerDistance = 7.5f;
    [Tooltip("Radius of the marker ring (m): the car must stop inside it.")]
    public float markerRadius = 3f;
    [Tooltip("The marker shows while the player drives within this distance (m).")]
    public float showDistance = 140f;
    public Color markerColor = new Color(1f, 0.62f, 0.1f, 0.9f);
    public Color markerReadyColor = new Color(0.2f, 1f, 0.45f, 0.95f);
    public Sprite wrenchSprite;
    [Tooltip("Seconds the car must stand still in the ring.")]
    public float stopSeconds = 0.6f;
    [Tooltip("Speed (m/s) under which the car counts as stopped.")]
    public float stoppedSpeed = 1.5f;

    [Header("Sequence")]
    [Tooltip("How far past the shutter the car parks inside (its centre, m).")]
    public float insideDepth = 3.8f;
    public float lineUpSeconds = 1.3f;
    public float shutterSeconds = 1.6f;
    [Tooltip("Speed of the car driving itself in and out (m/s).")]
    public float driveSpeed = 3.2f;
    public float repairSeconds = 2.5f;
    [Tooltip("Share of the shutter's height left showing when it is rolled up.")]
    [Range(0.02f, 0.3f)] public float rolledShare = 0.08f;

    [Header("Sounds (optional)")]
    public AudioClip shutterSound;
    public AudioClip repairSound;

    public static bool Busy { get; private set; }

    /// <summary>A car has come out in a new colour: the car and the colour index.</summary>
    public static event System.Action<RCCVehicleAdapter, int> OnCarPainted;

    // Who pays for the paint of one car, set and cleared by the story (nobody: the player pays).
    static string paintSponsor;
    static RCCVehicleAdapter sponsoredCar;

    /// <summary>Somebody else pays for painting this car (and for any dents), until cleared with null.</summary>
    public static void SetPaintSponsor(string who, RCCVehicleAdapter car)
    {
        paintSponsor = string.IsNullOrEmpty(who) ? null : who;
        sponsoredCar = paintSponsor != null ? car : null;
    }

    static bool PoliceHold(RCCVehicleAdapter car) => Sponsored(car) && OpenworldCrime.Police.WantedManager.IsPlayerWanted;

    static bool Sponsored(RCCVehicleAdapter car) => paintSponsor != null && car != null && car == sponsoredCar;

    /// <summary>The garage nearest to a point (null when the scene has none).</summary>
    public static GarageRepairShop Nearest(Vector3 point)
    {
        GarageRepairShop best = null;
        foreach (var garage in FindObjectsByType<GarageRepairShop>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            if (garage.ready && (best == null || Flat(garage.doorCenter - point) < Flat(best.doorCenter - point))) best = garage;
        return best;
    }

    /// <summary>The middle of the shutter, and the way out from it to the forecourt.</summary>
    public Vector3 DoorCenter => doorCenter;
    public Vector3 Outward => outward;
    /// <summary>The colour panel is up.</summary>
    public bool Choosing => paintKit != null && paintKit.View != null && paintKit.View.IsShown;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics()
    {
        Busy = false;
        OnCarPainted = null;
        paintSponsor = null;
        sponsoredCar = null;
    }

    GaragePaintKit paintKit;         // colour panel, spray mist and sound; made the first time they are needed
    RCCVehicleAdapter panelCar;
    bool freedCursor;

    Vector3 doorCenter, outward, side;
    float doorWidth, doorHeight, doorBottom;
    Vector3 shutterScale, shutterPosition;
    Vector3 shutterUpAxis;           // the shutter's local axis that points up
    Bounds shutterMesh;
    float shutterTop;
    BoxCollider blocker;
    bool ready, armed = true, running, wasInside;
    float stoppedFor;

    LineRenderer ring;
    Material ringMaterial;
    Transform wrench;
    AudioSource audioSource;

    // Camera taken over during the sequence (RCC's car camera).
    RCC_Camera carCamera;
    Transform cameraTransform;
    Vector3 cameraLocalPosition;
    Quaternion cameraLocalRotation;
    bool cinematic;
    Vector3 shotPosition;

    // Wheels rolled by hand while the car is moved (its physics wheels do not turn then).
    RCC_WheelCollider[] wheels;
    Transform rollingCar;
    Vector3 rollingFrom;
    float rolled;
    Vector3 shotTarget;

    void Awake()
    {
        if (shutter == null) return;
        var shutterRenderer = shutter.GetComponent<Renderer>();
        var filter = shutter.GetComponent<MeshFilter>();
        if (shutterRenderer == null || filter == null || filter.sharedMesh == null) return;
        if (building == null)
        {
            float biggest = 0f;
            foreach (var r in GetComponentsInChildren<Renderer>())
            {
                float extent = r.bounds.size.sqrMagnitude;
                if (r.transform != shutter && extent > biggest) { biggest = extent; building = r; }
            }
        }

        // The shutter is a thin panel: its thinnest local axis is the way through the door.
        shutterMesh = filter.sharedMesh.bounds;
        Vector3 size = shutterMesh.size;
        Vector3 thinLocal = size.x <= size.y && size.x <= size.z ? Vector3.right : size.y <= size.z ? Vector3.up : Vector3.forward;
        outward = Vector3.ProjectOnPlane(shutter.TransformDirection(thinLocal), Vector3.up).normalized;
        Bounds world = shutterRenderer.bounds;
        doorCenter = world.center;
        if (building != null && Vector3.Dot(doorCenter - building.bounds.center, outward) < 0f) outward = -outward;
        side = Vector3.Cross(Vector3.up, outward);
        doorHeight = world.size.y;
        doorBottom = world.min.y;
        doorWidth = Mathf.Abs(Vector3.Dot(world.size, side));
        if (doorWidth < 1f) doorWidth = Mathf.Max(world.size.x, world.size.z);

        Vector3 up = shutter.InverseTransformDirection(Vector3.up);
        shutterUpAxis = new Vector3(Mathf.Abs(up.x), Mathf.Abs(up.y), Mathf.Abs(up.z));
        shutterUpAxis = shutterUpAxis.x >= shutterUpAxis.y && shutterUpAxis.x >= shutterUpAxis.z ? Vector3.right
            : shutterUpAxis.y >= shutterUpAxis.z ? Vector3.up : Vector3.forward;
        shutterScale = shutter.localScale;
        shutterPosition = shutter.position;
        shutterTop = world.max.y;

        // Closed, the shutter is solid: a box across the doorway (the panel itself is paper thin).
        var block = new GameObject("Shutter Blocker");
        block.layer = gameObject.layer;
        block.transform.SetParent(transform, false);
        block.transform.SetPositionAndRotation(doorCenter, Quaternion.LookRotation(outward));
        blocker = block.AddComponent<BoxCollider>();
        blocker.size = new Vector3(doorWidth, doorHeight, 0.5f);

        audioSource = gameObject.AddComponent<AudioSource>();
        audioSource.spatialBlend = 1f;
        audioSource.minDistance = 6f;
        audioSource.maxDistance = 60f;
        audioSource.playOnAwake = false;

        ready = true;
    }

    Vector3 markerCenter;
    bool markerPlaced;

    public Vector3 MarkerCenter
    {
        get
        {
            if (!markerPlaced) { markerCenter = Ground(doorCenter + outward * markerDistance); markerPlaced = true; }
            return markerCenter;
        }
    }

    void OnDisable()
    {
        if (running) Release(null, null, null, false, false);
        HidePanel();
        if (ring != null) ring.gameObject.SetActive(false);
        if (wrench != null) wrench.gameObject.SetActive(false);
    }

    void Update()
    {
        if (!ready || running) return;
        var car = PlayerCar(out var rcc);
        Vector3 marker = MarkerCenter;
        bool near = car != null && !Busy && Flat(car.transform.position - marker) < showDistance && ShopStoryLock.IsOpen(ShopStoryLock.Kind.Garage);
        UpdateMarker(near, marker);
        if (!near) { stoppedFor = 0f; HidePanel(); return; }

        float distance = Flat(rcc.transform.position - marker);
        if (distance > markerRadius + 3f) armed = true;
        bool inside = distance < markerRadius;
        if (inside && wrench != null) wrench.gameObject.SetActive(false);   // it would fill the screen
        if (inside && !wasInside && armed)
            Message(Sponsored(car) ? "Garage: stop here to paint your car" : "Garage: stop here for repairs ($" + repairPrice + ") or a new colour ($" + paintPrice + ")", 3f);
        // The panel stays up while the car is in the ring (rolling a little does not close it).
        // A mission's paint job waits while the police chase him.
        if (Choosing && PoliceHold(car)) { HidePanel(); armed = true; }
        if (Choosing && (car != panelCar || distance > markerRadius + 1f || GamePlayer.MenuOpen)) HidePanel();
        wasInside = inside;
        var body = rcc.GetComponent<Rigidbody>();
        float speed = body != null ? body.linearVelocity.magnitude : Mathf.Abs(rcc.speed) / 3.6f;
        stoppedFor = inside && armed && speed < stoppedSpeed ? stoppedFor + Time.deltaTime : 0f;
        if (ring != null) ring.sharedMaterial.SetColor("_BaseColor", Pulse(inside ? markerReadyColor : markerColor));
        if (stoppedFor >= stopSeconds) TryStart(car, rcc);
    }

    void LateUpdate()
    {
        RollWheels();
        if (!cinematic || cameraTransform == null) return;
        cameraTransform.SetPositionAndRotation(shotPosition, Quaternion.LookRotation(shotTarget - shotPosition));
    }

    // After RCC has placed the wheel models (its Update): all four turn together by the distance the car moved, straight
    // ahead (RCC would spin them from their physics wheels, which stand still or slip while the car is carried).
    void RollWheels()
    {
        if (rollingCar == null || wheels == null) return;
        Vector3 moved = rollingCar.position - rollingFrom;
        rollingFrom = rollingCar.position;
        rolled += Vector3.Dot(moved, rollingCar.forward);
        foreach (var wheel in wheels)
        {
            if (wheel == null || wheel.wheelModel == null) continue;
            float radius = Mathf.Max(0.1f, wheel.wheelCollider.radius);
            wheel.wheelModel.rotation = wheel.transform.rotation * Quaternion.Euler(rolled / radius * Mathf.Rad2Deg, 0f, 0f);
        }
    }

    // ---- The sequence -------------------------------------------------------------------------------------------------

    // Stopped in the ring: a damaged car is taken in once paid for, any other gets the colour panel. Either way the ring needs
    // leaving before the next go.
    void TryStart(RCCVehicleAdapter car, RCC_CarControllerV3 rcc)
    {
        stoppedFor = 0f;
        if (PoliceHold(car)) { Message("Lose the cops first", 2f); return; }
        armed = false;
        if (Sponsored(car) || !NeedsRepair(rcc))
        {
            if (!ShowPanel(car)) Message("Your car doesn't need any repairs", 2.5f);
            return;
        }
        var money = MoneyManager.Instance;
        if (money == null || !money.TrySpend(repairPrice))
        {
            Message("Not enough cash: repairs cost $" + repairPrice, 3f);
            return;
        }
        FoodStall.MoneyPopup.Show("-$" + repairPrice);
        StartCoroutine(Repair(car, rcc, -1));
    }

    // The colours this car can wear. False when it has none.
    bool ShowPanel(RCCVehicleAdapter car)
    {
        var paint = car.GetComponent<VehiclePaintVariants>();
        if (paint == null || paint.Count < 2) return false;
        if (paintKit == null)
        {
            var prefab = Resources.Load<GaragePaintKit>(GaragePaintKit.PrefabResource);
            if (prefab == null) { Debug.LogWarning("[GarageRepairShop] No '" + GaragePaintKit.PrefabResource + "' in Resources: cars cannot be painted."); return false; }
            paintKit = Instantiate(prefab, transform);
            paintKit.name = prefab.name;
            paintKit.View.OnColourChosen += HandleColourChosen;
            paintKit.View.OnClosed += HidePanel;
        }
        panelCar = car;
        // With a mouse the colours need the cursor.
        if (Cursor.lockState == CursorLockMode.Locked) { GamePlayer.Current.LockCursor(false); freedCursor = true; }
        paintKit.View.Show(paint, Sponsored(car) ? "PAID BY " + paintSponsor : "$" + paintPrice.ToString("N0") + " A COAT");
        return true;
    }

    void HidePanel()
    {
        if (Choosing) paintKit.View.Hide();
        panelCar = null;
        if (!freedCursor) return;
        freedCursor = false;
        if (GamePlayer.Current != null && !GamePlayer.MenuOpen) GamePlayer.Current.LockCursor(true);
    }

    void HandleColourChosen(int colour)
    {
        var car = panelCar;
        if (running || Busy || car == null) return;
        if (!Sponsored(car))
        {
            var money = MoneyManager.Instance;
            if (money == null || !money.TrySpend(paintPrice))
            {
                Message("Not enough cash: a coat of paint costs $" + paintPrice, 3f);
                return;
            }
            FoodStall.MoneyPopup.Show("-$" + paintPrice);
        }
        HidePanel();
        StartCoroutine(Repair(car, car.GetComponent<RCC_CarControllerV3>(), colour));
    }

    static bool NeedsRepair(RCC_CarControllerV3 rcc)
    {
        var health = rcc.GetComponent<VehicleHealth>();
        if (health != null && health.CurrentHealth < health.MaxHealth - 0.5f) return true;
        foreach (var deformer in rcc.GetComponentsInChildren<VehicleDamageDeformer>()) if (deformer.IsDamaged) return true;
        return health == null;   // nothing to tell by: repair anyway
    }

    // Through the bay: repaired, and in a new colour when one was chosen (colour >= 0).
    IEnumerator Repair(RCCVehicleAdapter car, RCC_CarControllerV3 rcc, int colour)
    {
        bool painting = colour >= 0;
        running = true;
        Busy = true;
        armed = false;
        stoppedFor = 0f;
        UpdateMarker(false, Vector3.zero);
        PlayerVehicleInteraction.SetExitLock(this, true, painting ? "Wait for the paint to dry" : "Wait for the repair to finish");

        // Poses first (the ground under them, before the car stops being a moving body).
        float lift = Mathf.Clamp(rcc.transform.position.y - GroundHeight(rcc.transform.position, rcc.transform.position.y + 1f, 4f), 0f, 2f);
        Quaternion facingIn = Quaternion.LookRotation(-outward);
        Quaternion facingOut = Quaternion.LookRotation(outward);
        Vector3 lineUp = MarkerCenter + Vector3.up * lift;
        Vector3 parked = Ground(doorCenter - outward * insideDepth) + Vector3.up * lift;
        Vector3 outside = Ground(doorCenter + outward * (markerDistance + markerRadius + 2.5f)) + Vector3.up * lift;

        var body = rcc.GetComponent<Rigidbody>();
        var health = rcc.GetComponent<VehicleHealth>();
        bool wasKinematic = body != null && body.isKinematic;
        bool wasInvulnerable = health != null && health.Invulnerable;
        rcc.canControl = false;
        if (body != null)
        {
            body.linearVelocity = Vector3.zero;
            body.angularVelocity = Vector3.zero;
            body.isKinematic = true;
        }
        if (health != null) health.Invulnerable = true;
        wheels = rcc.GetComponentsInChildren<RCC_WheelCollider>();
        rollingCar = rcc.transform;
        rollingFrom = rollingCar.position;
        rolled = 0f;

        TakeCamera();
        Message(painting ? "Garage: painting your car" : "Garage: repairing your car  -$" + repairPrice, 3f);
        VehicleSpeedReadout.Suppressed = true;

        yield return Move(rcc.transform, body, lineUp, facingIn, lineUpSeconds);
        yield return Shutter(true);
        yield return Move(rcc.transform, body, parked, facingIn, Vector3.Distance(lineUp, parked) / driveSpeed);
        yield return Shutter(false);

        // Behind the closed shutter: fixed, and turned round to drive out nose first.
        if (painting) paintKit.Spray(parked + Vector3.up * 1.2f);
        else Play(repairSound);
        float until = Time.time + repairSeconds;
        while (Time.time < until) yield return null;
        FixCar(rcc, health);
        Place(rcc.transform, body, parked, facingOut);
        if (painting)
        {
            var paint = car.GetComponent<VehiclePaintVariants>();
            if (paint != null) paint.ApplyVariant(colour);
            OpenworldCrime.Shops.OwnedCars.Painted(car, colour);   // the phone's Cars app brings it in this colour
        }
        Message(painting ? "Fresh paint. Looks fast." : "Car repaired", 2.5f);

        yield return Shutter(true);
        yield return Move(rcc.transform, body, outside, facingOut, Vector3.Distance(parked, outside) / driveSpeed);
        Release(rcc, body, health, wasKinematic, wasInvulnerable);
        yield return Shutter(false);
        running = false;
        Busy = false;
        if (painting && car != null) OnCarPainted?.Invoke(car, colour);
    }

    void Release(RCC_CarControllerV3 rcc, Rigidbody body, VehicleHealth health, bool wasKinematic, bool wasInvulnerable)
    {
        rollingCar = null;
        wheels = null;
        if (rcc != null) rcc.canControl = true;
        if (body != null)
        {
            body.isKinematic = wasKinematic;
            if (!wasKinematic)
            {
                body.linearVelocity = Vector3.zero;
                body.angularVelocity = Vector3.zero;
            }
        }
        if (health != null) health.Invulnerable = wasInvulnerable;
        PlayerVehicleInteraction.SetExitLock(this, false);
        VehicleSpeedReadout.Suppressed = false;
        GiveCameraBack();
        if (!isActiveAndEnabled) { running = false; Busy = false; SetShutter(0f); }
    }

    static void FixCar(RCC_CarControllerV3 rcc, VehicleHealth health)
    {
        if (health != null) health.Repair();
        foreach (var deformer in rcc.GetComponentsInChildren<VehicleDamageDeformer>(true)) deformer.ResetDamage();
        if (rcc.useDamage) rcc.repairNow = true;
    }

    // Smooth (eased) move of the car to a pose: the body is kinematic, so it goes exactly where it is put.
    IEnumerator Move(Transform car, Rigidbody body, Vector3 position, Quaternion rotation, float seconds)
    {
        Vector3 fromPosition = car.position;
        Quaternion fromRotation = car.rotation;
        seconds = Mathf.Max(0.1f, seconds);
        for (float t = 0f; t < 1f;)
        {
            yield return new WaitForFixedUpdate();
            t = Mathf.Min(1f, t + Time.fixedDeltaTime / seconds);
            float k = Mathf.SmoothStep(0f, 1f, t);
            Vector3 p = Vector3.Lerp(fromPosition, position, k);
            Quaternion r = Quaternion.Slerp(fromRotation, rotation, k);
            if (body != null) { body.MovePosition(p); body.MoveRotation(r); }
            else car.SetPositionAndRotation(p, r);
        }
    }

    static void Place(Transform car, Rigidbody body, Vector3 position, Quaternion rotation)
    {
        car.SetPositionAndRotation(position, rotation);
        if (body != null) { body.position = position; body.rotation = rotation; }
    }

    // Rolls the shutter up (open) or down over the given time.
    IEnumerator Shutter(bool open)
    {
        Play(shutterSound);
        float from = open ? 0f : 1f, to = open ? 1f : 0f;
        if (open && blocker != null) blocker.enabled = false;
        for (float t = 0f; t < 1f;)
        {
            t = Mathf.Min(1f, t + Time.deltaTime / Mathf.Max(0.1f, shutterSeconds));
            SetShutter(Mathf.Lerp(from, to, Mathf.SmoothStep(0f, 1f, t)));
            yield return null;
        }
        if (!open && blocker != null) blocker.enabled = true;
    }

    // 0 = down, 1 = rolled up: the panel shortens upward into its box, its top edge staying put.
    void SetShutter(float open)
    {
        if (shutter == null) return;
        Vector3 scale = shutterScale;
        float share = Mathf.Lerp(1f, rolledShare, open);
        scale = Vector3.Scale(scale, Vector3.one + shutterUpAxis * (share - 1f));
        shutter.localScale = scale;
        shutter.position = shutterPosition;
        float top = float.MinValue;
        Vector3 c = shutterMesh.center, e = shutterMesh.extents;
        for (int i = 0; i < 8; i++)
        {
            Vector3 corner = c + Vector3.Scale(e, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
            top = Mathf.Max(top, shutter.TransformPoint(corner).y);
        }
        shutter.position = shutterPosition + Vector3.up * (shutterTop - top);
    }

    // ---- Camera ---------------------------------------------------------------------------------------------------------

    // A fixed shot from outside, to one side of the door, looking at the bay.
    void TakeCamera()
    {
        carCamera = FindFirstObjectByType<RCC_Camera>();
        Camera view = carCamera != null ? carCamera.GetComponentInChildren<Camera>() : Camera.main;
        if (view == null) return;
        cameraTransform = view.transform;
        cameraLocalPosition = cameraTransform.localPosition;
        cameraLocalRotation = cameraTransform.localRotation;
        if (carCamera != null) carCamera.enabled = false;

        shotTarget = doorCenter - outward * 1.5f + Vector3.up * 0.2f;
        shotPosition = ShotFrom(1f);
        Vector3 other = ShotFrom(-1f);
        // The side with the clearer view of the door.
        if (Blocked(shotPosition) && !Blocked(other)) shotPosition = other;
        cinematic = true;
    }

    Vector3 ShotFrom(float sideSign) => Ground(doorCenter + outward * 14f + side * (7f * sideSign)) + Vector3.up * 3.2f;

    bool Blocked(Vector3 from)
    {
        Vector3 to = doorCenter + outward * 0.6f;
        return Physics.Linecast(from, to, ~0, QueryTriggerInteraction.Ignore);
    }

    void GiveCameraBack()
    {
        if (!cinematic) return;
        cinematic = false;
        if (cameraTransform != null) cameraTransform.SetLocalPositionAndRotation(cameraLocalPosition, cameraLocalRotation);
        if (carCamera != null) carCamera.enabled = true;
        carCamera = null;
        cameraTransform = null;
    }

    // ---- Marker ---------------------------------------------------------------------------------------------------------

    void UpdateMarker(bool show, Vector3 at)
    {
        if (!show)
        {
            if (ring != null && ring.gameObject.activeSelf) ring.gameObject.SetActive(false);
            if (wrench != null && wrench.gameObject.activeSelf) wrench.gameObject.SetActive(false);
            return;
        }
        if (ring == null) BuildMarker();
        if (ring == null) return;
        if (!ring.gameObject.activeSelf)
        {
            ring.gameObject.SetActive(true);
            const int points = 64;
            for (int i = 0; i < points; i++)
            {
                float a = i * Mathf.PI * 2f / points;
                ring.SetPosition(i, at + new Vector3(Mathf.Cos(a) * markerRadius, 0.12f, Mathf.Sin(a) * markerRadius));
            }
        }
        if (wrench != null)
        {
            if (!wrench.gameObject.activeSelf) wrench.gameObject.SetActive(true);
            wrench.position = at + Vector3.up * (2.2f + 0.15f * Mathf.Sin(Time.time * 2f));
            var view = Camera.main;
            if (view != null) wrench.rotation = Quaternion.LookRotation(Vector3.ProjectOnPlane(wrench.position - view.transform.position, Vector3.up));
        }
    }

    void BuildMarker()
    {
        var waypoints = WaypointSystem.Instance;
        if (waypoints == null || waypoints.beamMaterial == null) return;
        var go = new GameObject("Garage Entry Ring");
        go.transform.SetParent(transform, false);
        go.transform.rotation = Quaternion.Euler(90f, 0f, 0f);   // lies on the ground
        ring = go.AddComponent<LineRenderer>();
        ring.alignment = LineAlignment.TransformZ;
        ring.useWorldSpace = true;
        ring.loop = true;
        ring.widthMultiplier = 0.45f;
        ring.positionCount = 64;
        ring.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        ring.receiveShadows = false;
        ringMaterial = new Material(waypoints.beamMaterial);
        ringMaterial.SetColor("_BaseColor", markerColor);
        ring.sharedMaterial = ringMaterial;
        go.SetActive(false);

        if (wrenchSprite != null)
        {
            var icon = new GameObject("Garage Wrench");
            icon.transform.SetParent(transform, false);
            icon.transform.localScale = Vector3.one * 1.6f;
            var sprite = icon.AddComponent<SpriteRenderer>();
            sprite.sprite = wrenchSprite;
            sprite.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            wrench = icon.transform;
            icon.SetActive(false);
        }
    }

    Color Pulse(Color color)
    {
        color.a *= 0.7f + 0.3f * Mathf.Sin(Time.time * 4f);
        return color;
    }

    // ---- Helpers --------------------------------------------------------------------------------------------------------

    // The player's car (an RCC car, not a bike, a helicopter or a plane), or null.
    static RCCVehicleAdapter PlayerCar(out RCC_CarControllerV3 rcc)
    {
        rcc = null;
        var player = GamePlayer.Current;
        if (player == null) return null;
        var interaction = player.transform.GetComponent<PlayerVehicleInteraction>();
        if (interaction == null || !interaction.IsInVehicle) return null;
        var car = interaction.CurrentVehicle as RCCVehicleAdapter;
        if (car == null || car is IFlyingVehicle) return null;
        rcc = car.GetComponent<RCC_CarControllerV3>();
        return rcc != null ? car : null;
    }

    static readonly RaycastHit[] hits = new RaycastHit[16];

    // Height of the ground under a point: the first thing below that is not a car or a character (no rigidbody) and not
    // the shutter's blocker.
    float GroundHeight(Vector3 at, float from, float reach)
    {
        int count = Physics.RaycastNonAlloc(new Vector3(at.x, from, at.z), Vector3.down, hits, reach, ~0, QueryTriggerInteraction.Ignore);
        float best = float.MinValue;
        for (int i = 0; i < count; i++)
        {
            if (hits[i].collider.attachedRigidbody != null || hits[i].collider == blocker) continue;
            if (hits[i].point.y > best) best = hits[i].point.y;
        }
        return best > float.MinValue ? best : at.y;
    }

    // The point on the ground (outside, or the garage floor) at the door's level.
    Vector3 Ground(Vector3 at)
    {
        at.y = GroundHeight(at, doorBottom + 2.5f, 6f);
        return at;
    }

    void Play(AudioClip clip)
    {
        if (clip != null && audioSource != null) audioSource.PlayOneShot(clip);
    }

    static void Message(string text, float seconds)
    {
        if (GameMapUI.Instance != null) GameMapUI.Instance.ShowMessage(text, seconds, "GARAGE");
    }

    static float Flat(Vector3 v) => new Vector2(v.x, v.z).magnitude;
}
