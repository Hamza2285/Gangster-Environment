using System;
using System.Collections;
using System.Collections.Generic;
using OpenworldCrime.Environment;
using OpenworldCrime.Player;
using OpenworldCrime.Vehicles;
using UnityEngine;

namespace OpenworldCrime.Story.Missions
{
    /// <summary>
    /// Chapter 2, "The Drop" (scene-level mission controller under ///Manager///, not a Singleton). Starts right after Mia's
    /// call at the end of the opening mission (IntroMission is only read: its saved "done" flag and the phone call ending,
    /// PhoneUI.InCall), as Jason:
    /// 1. phone notification from an unknown number and a "?" marker in the city;
    /// 2. Don Emelio's man there: dialogue (the job: a package drop at sea), then a marker at the port;
    /// 3. the boat at the dock with the partner sitting in it: get in;
    /// 4. fade, cutscene: the boat heads out, Jason and the partner talk, a white plane drops five packages into the sea;
    /// 5. collect the five floating packages (the partner leans over and grabs each one), counter 1/5 ... 5/5;
    /// 6. back to the port, out of the boat, back to the contact: dialogue, MISSION COMPLETE, reward, story progress saved.
    /// Failing (death, boat destroyed, leaving the drop zone or the boat) shows MISSION FAILED and restarts from the last
    /// checkpoint (Start / Port / Packages / Return, saved in <see cref="StoryProgress"/>). What it shows goes through
    /// <see cref="MissionHud"/>; everything it spawns comes from <see cref="PackageDropMissionData"/> and is removed again.
    /// Installed at run time by <see cref="OpenworldCrime.Gameplay.GameplayRuntimeAddons"/> from a Resources prefab.
    /// </summary>
    [DisallowMultipleComponent]
    public class PackageDropMission : MonoBehaviour
    {
        /// <summary>Where a (re)start begins.</summary>
        public enum Checkpoint { Start = 0, Port = 1, Packages = 2, Return = 3 }

        public const string ResourcePath = "Story/PackageDropMission";

        [SerializeField] private PackageDropMissionData data;
        [Tooltip("The city's water (the boat and the packages float on it). Set by the installer; looked up once when empty.")]
        [SerializeField] private WaterManager water;
        [Tooltip("PlayableCharacter id of the character who plays this mission.")]
        [SerializeField] private string characterId = "jason";
        [Tooltip("Seconds to wait for Mia's call to start once the opening mission is done (it rings about 5 s later).")]
        [SerializeField, Min(1f)] private float callStartTimeout = 25f;
        [Tooltip("Boat-space point beside the partner where a hooked package is lifted to his hand.")]
        [SerializeField] private Vector3 pickupAnchorLocal = new Vector3(-1.25f, 0.75f, -0.45f);
        [Tooltip("Throttle of the boat heading out in the cutscene (it eases off when the plane comes).")]
        [SerializeField, Range(0f, 1f)] private float cutsceneThrottle = 0.3f;
        [Tooltip("The partner says nothing more after the last package for this many seconds.")]
        [SerializeField, Min(0f)] private float barkSeconds = 2.6f;

        [Header("Plane close shot (boat cutscene)")]
        [Tooltip("Seconds after the plane appears before the cut to the close shot beside it.")]
        [SerializeField, Min(0f)] private float planeShotDelay = 1.6f;
        [SerializeField, Min(0.5f)] private float planeShotSeconds = 3.6f;
        [Tooltip("Camera in the plane's space, on the side away from the city (x is mirrored to that side).")]
        [SerializeField] private Vector3 planeShotOffset = new Vector3(20f, -2f, 9f);
        [Tooltip("Where the close shot looks, in the plane's space (x mirrored like the offset).")]
        [SerializeField] private Vector3 planeShotLook = new Vector3(-2f, -3f, -2f);

        [Header("Boat arrow")]
        [Tooltip("The pink arrow pops up over the boat the first time the player comes this close to it.")]
        [SerializeField, Min(1f)] private float boatArrowDistance = 30f;
        [Tooltip("Size of the small arrows over the floating packages (1 = the boat arrow's size).")]
        [SerializeField, Min(0.1f)] private float packageArrowSize = 0.5f;
        [Tooltip("Metres over the top of a floating package.")]
        [SerializeField, Min(0f)] private float packageArrowHeight = 0.7f;

        public static event Action<PackageDropMission> OnMissionStarted;
        public static event Action<PackageDropMission, string> OnMissionFailed;

        public bool IsRunning { get; private set; }

        private static PackageDropMission current;
        /// <summary>The mission is on and Jason is in its boat or close to it: no taxi there.</summary>
        public static bool AtTheBoat => current != null && current.IsRunning && current.boat != null && current.driver != null
            && Flat(current.driver.transform.position - current.boat.transform.position) < 60f;
        public Checkpoint CurrentCheckpoint { get; private set; }
        public int Collected { get; private set; }

        private const string SwitchBlockedReason = "Finish Don Emelio's job first";

        // Run-time objects (all spawned by this mission and removed in Cleanup).
        private GameObject hud;
        private MissionNpc contact;
        private MissionNpc partner;
        private BoatController boat;
        private VehicleHealth boatHealth;
        private Transform pickupAnchor;
        private GameObject contactMarker;
        private GameObject objectiveMarker;
        private DropPlaneFlyover plane;
        private MissionArrow boatArrow;
        private MapTutorial mapTutorial;
        // Where the contact waits this time (one of the data's contact spots, kept for the debrief).
        private Vector3 contactAt;
        private float contactFacing;
        private string contactPlace = "";
        private bool waypointPinned;
        private readonly List<MissionArrow> packageArrows = new List<MissionArrow>();
        private readonly List<FloatingPackage> packages = new List<FloatingPackage>();
        private readonly MissionShotCamera shots = new MissionShotCamera();

        private PlayerVehicleInteraction driver;
        private OpenworldCrime.Player.PlayerManager playerManager; // qualified: SharedAssets has a global PlayerManager
        private Animator playerAnimator;
        private string failure;
        private Coroutine runRoutine, startRoutine, barkRoutine, trackRoutine;
        private AudioSource voiceSource;
        private bool skipRequested, advanceRequested, closing;

        // ------------------------------------------------------------------ start-up

        private void Start()
        {
            if (data == null)
            {
                Debug.LogError($"[{nameof(PackageDropMission)}] No mission data on '{name}'.", this);
                enabled = false;
                return;
            }
            if (water == null) water = FindFirstObjectByType<WaterManager>();
            // One mission screen for all story missions: made here only when no other mission made one.
            if (data.hudPrefab != null && FindFirstObjectByType<MissionHudView>(FindObjectsInactive.Include) == null) hud = Instantiate(data.hudPrefab);
            startRoutine = StartCoroutine(WaitForStart());
        }

        private void OnEnable()
        {
            MissionHud.OnSkipPressed += HandleSkip;
            MissionHud.OnTapPressed += HandleTap;
        }

        private void OnDisable()
        {
            MissionHud.OnSkipPressed -= HandleSkip;
            MissionHud.OnTapPressed -= HandleTap;
            Unwatch();
        }

        private void OnDestroy()
        {
            // The scene is closing (or the mission object is removed): no getting the player out of the boat any more.
            closing = true;
            Cleanup();
            if (hud != null) Destroy(hud);
        }

        private void HandleSkip() => skipRequested = true;
        private void HandleTap() => advanceRequested = true;

        // Once Jason has eaten at a food cart (FirstMealStep, right after Mia's call at the end of the opening mission); or, when
        // that was already done before this session, once the city is up.
        private IEnumerator WaitForStart()
        {
            if (StoryProgress.IsMissionDone(data.missionId)) yield break;
            bool mealDoneBefore = StoryProgress.FirstMealDone && StoryProgress.IntroMissionDone;
            var poll = new WaitForSecondsRealtime(0.5f);
            while (OpenworldCrime.UI.Menu.LoadingScreen.CoversGame) yield return poll;
            // (A save part-way through this mission does not wait for the meal.)
            while (StoryProgress.GetMissionCheckpoint(data.missionId) == 0 && !(StoryProgress.IntroMissionDone && StoryProgress.FirstMealDone)) yield return poll;
            yield return new WaitForSecondsRealtime(mealDoneBefore ? 3f : 4f);
            while (!PlayerReady()) yield return poll;
            startRoutine = null;
            Begin((Checkpoint)StoryProgress.GetMissionCheckpoint(data.missionId));
        }

        /// <summary>(Re)starts the mission at a checkpoint (stops what is running first). Testing: Tools > OpenworldCrime > Story.</summary>
        public void Begin(Checkpoint checkpoint)
        {
            if (startRoutine != null) { StopCoroutine(startRoutine); startRoutine = null; }
            if (runRoutine != null) StopCoroutine(runRoutine);
            Cleanup();
            runRoutine = StartCoroutine(Run(checkpoint));
        }

        /// <summary>Stops the mission and removes everything it spawned (testing).</summary>
        public void Abort()
        {
            if (startRoutine != null) { StopCoroutine(startRoutine); startRoutine = null; }
            if (runRoutine != null) { StopCoroutine(runRoutine); runRoutine = null; }
            Cleanup();
        }

        /// <summary>Testing: puts the player at the dock and starts at the boat (Port checkpoint).</summary>
        public void DebugSkipToBoat()
        {
            if (!FindPlayer()) return;
            if (driver.State == VehicleInteractionState.OnFoot)
                GamePlayer.Current.Teleport(data.dockMarkerPosition + Vector3.up * 0.2f, data.dockedBoatYaw - 90f);
            Begin(Checkpoint.Port);
        }

        // ------------------------------------------------------------------ the mission

        private IEnumerator Run(Checkpoint checkpoint)
        {
            yield return MissionHud.WhilePolice(PlayerReady);
            IsRunning = true;
            current = this;
            ObjectivePanel.SetMission(data.title);
            failure = null;
            Collected = 0;
            CharacterSwitcher.BlockedReason = SwitchBlockedReason;
            Watch();
            OnMissionStarted?.Invoke(this);
            Save(checkpoint);
            ChooseContactSpot(checkpoint == Checkpoint.Start);

            if (checkpoint == Checkpoint.Start)
            {
                yield return Notify();
                if (failure != null) { yield return Fail(); yield break; }
                yield return MeetContact(data.objectiveMeet, data.briefingLines, true);
                if (failure != null) { yield return Fail(); yield break; }
                Save(Checkpoint.Port);
                checkpoint = Checkpoint.Port;
            }
            if (checkpoint == Checkpoint.Port)
            {
                yield return GoToBoat();
                if (failure != null) { yield return Fail(); yield break; }
                yield return BoatCutscene();
                if (failure != null) { yield return Fail(); yield break; }
                Save(Checkpoint.Packages);
                checkpoint = Checkpoint.Packages;
            }
            else if (checkpoint == Checkpoint.Packages || checkpoint == Checkpoint.Return)
            {
                yield return StartAtSea(checkpoint == Checkpoint.Return);
                if (failure != null) { yield return Fail(); yield break; }
            }
            if (checkpoint == Checkpoint.Packages)
            {
                yield return CollectPackages();
                if (failure != null) { yield return Fail(); yield break; }
                Save(Checkpoint.Return);
            }
            yield return ReturnToShore();
            if (failure != null) { yield return Fail(); yield break; }
            ChooseReturnSpot();
            yield return MeetContact(data.objectiveReturn, data.debriefLines, false);
            if (failure != null) { yield return Fail(); yield break; }
            Complete();
        }

        // A call from an unknown number (Don Emelio's man); it rings until it is answered (like Mia's first call). Then the place
        // as a notification.
        private IEnumerator Notify()
        {
            yield return new WaitForSeconds(0.5f);
            var phone = PhoneUI.Instance;
            if (phone != null)
            {
                var wait = new WaitForSeconds(1f);
                while (PhoneUI.InCall || !PlayerReady() || OpenworldCrime.Police.WantedManager.IsPlayerWanted) yield return wait;
                bool over = false;
                phone.IncomingCall(new PhoneUI.Contact { name = data.notificationCaller }, UnknownCallLines(), () => over = true, data.notificationVoices);
                while (!over && failure == null) yield return null;   // he died: the call is cut off, it rings again on the retry
                if (failure != null) yield break;
                yield return new WaitForSeconds(1f);
            }
            MissionHud.ShowNotification(data.notificationCaller, AtPlace(data.notificationText));
            yield return new WaitForSeconds(2.5f);
        }

        private string[] UnknownCallLines() => new[]
        {
            "UNKNOWN:  Jason. You don't know me, but I know you. Nice driving tonight.",
            "JASON:  Who is this?",
            "UNKNOWN:  Someone who pays well. Don Emelio has work for you.",
            "UNKNOWN:  A friend of his waits at the meeting place. Come alone.",   // as recorded; the notification after the call names the place
            "JASON:  I'll be there.",
        };

        // The contact (Ruiz) at his spot in the city: "?" marker until the player is there on foot, then the dialogue.
        private IEnumerator MeetContact(string objective, MissionLine[] lines, bool briefing)
        {
            objective = AtPlace(objective);
            if (contact == null) contact = SpawnNpc(data.contactPrefab, Ground(contactAt), Quaternion.Euler(0f, contactFacing, 0f), "Mission Contact");
            // The street crowd keeps clear of him (and of the briefing once the player is with him).
            if (contact != null && contact.GetComponent<CrowdKeepClear>() == null) contact.gameObject.AddComponent<CrowdKeepClear>();
            if (contact == null) { failure = "Mission set-up is missing the contact"; yield break; }
            contact.Play(MissionNpc.IdleState);
            Vector3 stand = contact.transform.position + contact.transform.forward * 1.6f;
            contactMarker = ShowMarker(contactMarker, briefing ? data.contactMarkerPrefab : data.objectiveMarkerPrefab, stand);
            MissionHud.SetObjective(objective);
            // The first time: how to open the map and put a waypoint on him.
            if (briefing && !MapTutorial.Done && mapTutorial == null) mapTutorial = MapTutorial.Begin(gameObject, contact.transform.position, "the smuggler");

            while (failure == null)
            {
                Vector3 p = driver.transform.position;
                // The way to him is on the GPS until they talk. The first time the player puts the waypoint there himself (the
                // map tutorial); once he has, or has been near him, the mission holds it: it comes back when he goes away.
                if (!waypointPinned && (!briefing || MapTutorial.Done || Flat(p - contact.transform.position) < 25f)) PinWaypoint(contact.transform.position);
                bool close = Flat(p - contact.transform.position) <= data.contactRadius;
                if (close && driver.State == VehicleInteractionState.OnFoot && playerManager.CurrentState != PlayerState.Dead && !MissionHud.PoliceHold) break;
                if (Flat(p - contact.transform.position) < 9f && driver.State == VehicleInteractionState.InVehicle)
                    MissionHud.SetObjective("Get out and talk to him.");
                else MissionHud.SetObjective(objective);
                contact.LookAt(Flat(p - contact.transform.position) < 12f ? Head(driver.transform) : null);
                yield return null;
            }
            RemoveMapTutorial();
            UnpinWaypoint();
            if (failure != null) yield break;
            HideMarker(contactMarker);
            MissionHud.SetObjective("");
            yield return Dialogue(lines);
        }

        // Face to face: input locked, over-the-shoulder shots, the speaker talks, the other listens. At the end a short fade
        // to black and the contact is gone (he has said his piece; the player is left alone at the spot).
        private IEnumerator Dialogue(MissionLine[] lines)
        {
            playerManager.SetInputLocked(true);
            if (playerManager.Combat != null) playerManager.Combat.SetCombatInputLocked(true);
            Vector3 toContact = contact.transform.position - driver.transform.position;
            toContact.y = 0f;
            if (toContact.sqrMagnitude > 0.01f) GamePlayer.Current.Teleport(driver.transform.position, Quaternion.LookRotation(toContact).eulerAngles.y);
            Vector3 toPlayer = -toContact;
            if (toPlayer.sqrMagnitude > 0.01f) contact.transform.rotation = Quaternion.LookRotation(toPlayer.normalized, Vector3.up);
            Transform playerHead = Head(driver.transform);
            contact.LookAt(playerHead);
            Camera cam = BeginShots();
            MissionHud.SetCutscene(true);
            yield return PlayLines(lines, line =>
            {
                bool contactSpeaks = !line.speaker.Equals("JASON", StringComparison.OrdinalIgnoreCase);
                contact.Play(contactSpeaks ? MissionNpc.TalkState : MissionNpc.ListenState);
                if (cam != null) FrameOverShoulder(cam, contactSpeaks ? driver.transform : contact.transform, contactSpeaks ? contact.transform : driver.transform);
            });
            // Fade out, the contact leaves, fade back in on the game camera.
            MissionHud.Fade(1f, 0.35f);
            yield return new WaitForSecondsRealtime(0.4f);
            if (contact != null) { Destroy(contact.gameObject); contact = null; }
            HideMarker(contactMarker);
            MissionHud.SetCutscene(false);
            EndShots();
            MissionHud.Fade(0f, 0.5f);
            playerManager.SetInputLocked(false);
            if (playerManager.Combat != null) playerManager.Combat.SetCombatInputLocked(false);
        }

        // The boat waits at the dock with the partner in it; the mission goes on once the player is at the wheel.
        private IEnumerator GoToBoat()
        {
            if (contact != null) { Destroy(contact.gameObject); contact = null; }
            SpawnBoat(data.dockedBoatPosition, data.dockedBoatYaw);
            if (boat == null) { failure = "Mission set-up is missing the boat"; yield break; }
            objectiveMarker = ShowMarker(objectiveMarker, data.objectiveMarkerPrefab, data.dockMarkerPosition);
            MissionHud.SetObjective(data.objectivePort);
            PinWaypoint(data.dockMarkerPosition);   // the GPS route on the map and the arrows on the road, to the boat
            bool atBoat = false;
            // (With the police after him he can get into the boat, but the trip starts once he has lost them.)
            while (failure == null && (MissionHud.PoliceHold || !(driver.State == VehicleInteractionState.InVehicle && ReferenceEquals(driver.CurrentVehicle, boat))))
            {
                float distance = Flat(driver.transform.position - boat.transform.position);
                if (boatArrow == null && distance < boatArrowDistance) boatArrow = MissionArrow.Show(boat.transform, 1.4f, 1.1f);
                bool near = distance < 9f;
                if (near != atBoat)
                {
                    atBoat = near;
                    MissionHud.SetObjective(near ? data.objectiveBoard : data.objectivePort);
                    if (near) HideMarker(objectiveMarker); else objectiveMarker = ShowMarker(objectiveMarker, data.objectiveMarkerPrefab, data.dockMarkerPosition);
                }
                partner.LookAt(near ? Head(driver.transform) : null);
                yield return null;
            }
            HideMarker(objectiveMarker);
            RemoveBoatArrow();
            UnpinWaypoint();
            MissionHud.SetObjective("");
            partner.LookAt(null);
        }

        // The game's GPS (WaypointSystem): a pinned destination holds the marker, the route on the map and the road arrows.
        private void PinWaypoint(Vector3 at)
        {
            if (WaypointSystem.Instance == null) return;
            WaypointSystem.Instance.Pin(at);
            waypointPinned = true;
        }

        private string ContactSpotKey => "Mission_" + data.missionId + "_ContactSpot";

        // A fresh start takes the spot about contactDistance from the player (not closer than contactMinDistance), so he has
        // a drive across the city to it; a later checkpoint (the debrief) uses the one saved then.
        private void ChooseContactSpot(bool fresh)
        {
            contactAt = data.contactPosition;
            contactFacing = data.contactYaw;
            contactPlace = "by the old market";
            ContactSpot[] spots = data.contactSpots;
            if (spots == null || spots.Length == 0) return;
            int chosen = PlayerPrefs.GetInt(ContactSpotKey, -1);
            if (fresh || chosen < 0 || chosen >= spots.Length)
            {
                Vector3 from = driver != null ? driver.transform.position : Vector3.zero;
                float best = float.MaxValue;
                chosen = 0;
                for (int i = 0; i < spots.Length; i++)
                {
                    float distance = Flat(spots[i].position - from);
                    float score = Mathf.Abs(distance - data.contactDistance) + (distance < data.contactMinDistance ? 100000f : 0f);
                    if (score < best) { best = score; chosen = i; }
                }
                PlayerPrefs.SetInt(ContactSpotKey, chosen);
                PlayerPrefs.DeleteKey(ReturnSpotKey);
                PlayerPrefs.Save();
            }
            contactAt = spots[chosen].position;
            contactFacing = spots[chosen].yaw;
            contactPlace = spots[chosen].place;
        }

        private string ReturnSpotKey => "Mission_" + data.missionId + "_ReturnSpot";

        // Back with the packages he waits somewhere else: not the spot of the briefing, about contactDistance from
        // where the player lands (the pier). Saved, so a retry from the return checkpoint goes to the same place.
        private void ChooseReturnSpot()
        {
            ContactSpot[] spots = data.contactSpots;
            if (spots == null || spots.Length < 2) return;
            int briefingSpot = PlayerPrefs.GetInt(ContactSpotKey, -1);
            int chosen = PlayerPrefs.GetInt(ReturnSpotKey, -1);
            if (chosen < 0 || chosen >= spots.Length || chosen == briefingSpot)
            {
                Vector3 from = driver != null ? driver.transform.position : data.shoreBoatPosition;
                float best = float.MaxValue;
                chosen = -1;
                for (int i = 0; i < spots.Length; i++)
                {
                    if (i == briefingSpot) continue;
                    float distance = Flat(spots[i].position - from);
                    float score = Mathf.Abs(distance - data.contactDistance) + (distance < data.contactMinDistance ? 100000f : 0f);
                    if (score < best) { best = score; chosen = i; }
                }
                if (chosen < 0) return;
                PlayerPrefs.SetInt(ReturnSpotKey, chosen);
                PlayerPrefs.Save();
            }
            if (contact != null) { Destroy(contact.gameObject); contact = null; }
            contactAt = spots[chosen].position;
            contactFacing = spots[chosen].yaw;
            contactPlace = spots[chosen].place;
        }

        private string AtPlace(string text) => string.IsNullOrEmpty(text) ? text : text.Replace("{0}", contactPlace);

        private void RemoveMapTutorial()
        {
            if (mapTutorial != null) Destroy(mapTutorial);
            mapTutorial = null;
        }

        private void UnpinWaypoint()
        {
            if (!waypointPinned) return;
            waypointPinned = false;
            if (WaypointSystem.Instance != null) WaypointSystem.Instance.Unpin();
        }

        private void RemoveBoatArrow()
        {
            if (boatArrow != null) Destroy(boatArrow.gameObject);
            boatArrow = null;
        }

        // A small pink arrow over every package that has come down and floats on the water, and a package marker on the
        // minimap and the full map; both go when the package is picked up (or removed).
        private void LateUpdate()
        {
            if (packages.Count == 0 && packageArrows.Count == 0 && packageBlips.Count == 0) return;
            while (packageArrows.Count < packages.Count) packageArrows.Add(null);
            while (packageBlips.Count < packages.Count) packageBlips.Add(null);
            for (int i = 0; i < packageArrows.Count; i++)
            {
                FloatingPackage p = i < packages.Count ? packages[i] : null;
                bool show = p != null && p.gameObject.activeInHierarchy && p.IsFloating;
                if (show && packageArrows[i] == null) packageArrows[i] = MissionArrow.Show(p.transform, packageArrowHeight, packageArrowSize);
                else if (!show && packageArrows[i] != null) { Destroy(packageArrows[i].gameObject); packageArrows[i] = null; }
                if (i < packageBlips.Count)
                {
                    if (show && packageBlips[i] == null) packageBlips[i] = AddPackageBlip(p.transform);
                    else if (!show && packageBlips[i] != null) { Destroy(packageBlips[i]); packageBlips[i] = null; }
                }
            }
            if (packages.Count == 0) { packageArrows.Clear(); RemovePackageBlips(); }
        }

        private void RemovePackageArrows()
        {
            foreach (MissionArrow a in packageArrows) if (a != null) Destroy(a.gameObject);
            packageArrows.Clear();
            RemovePackageBlips();
        }

        // ------------------------------------------------------------------ package map markers

        private readonly List<GameObject> packageBlips = new List<GameObject>();
        private static Sprite packageIcon;
        private static readonly Color PackageBlipPink = new Color(1f, 0.25f, 0.62f, 1f);

        private void RemovePackageBlips()
        {
            foreach (GameObject b in packageBlips) if (b != null) Destroy(b);
            packageBlips.Clear();
        }

        // A white crate on a pink disc that follows the package as it drifts ("MissionMarker...": the maps keep it while
        // place icons are switched off).
        private static GameObject AddPackageBlip(Transform package)
        {
            var go = new GameObject("MissionMarker Package");
            go.SetActive(false);
            go.transform.SetParent(package, false);
            go.AddComponent<OpenworldCrime.UI.MapBlip>().Configure(PackageIcon, Color.white, PackageBlipPink, 24f, true);
            go.SetActive(true);
            return go;
        }

        // A crate seen from the front: a square outline with a band across the middle and one down it.
        private static Sprite PackageIcon
        {
            get
            {
                if (packageIcon != null) return packageIcon;
                const int size = 64;
                var texture = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
                var pixels = new Color32[size * size];
                for (int y = 0; y < size; y++)
                    for (int x = 0; x < size; x++)
                    {
                        float u = (x + 0.5f) / size, v = (y + 0.5f) / size;
                        bool inBox = u > 0.14f && u < 0.86f && v > 0.14f && v < 0.86f;
                        bool frame = inBox && (u < 0.25f || u > 0.75f || v < 0.25f || v > 0.75f);
                        bool band = inBox && (Mathf.Abs(u - 0.5f) < 0.07f || Mathf.Abs(v - 0.5f) < 0.07f);
                        float a = frame || band ? 1f : inBox ? 0.45f : 0f;
                        pixels[y * size + x] = new Color32(255, 255, 255, (byte)(a * 255f));
                    }
                texture.SetPixels32(pixels);
                texture.Apply(false, true);
                packageIcon = Sprite.Create(texture, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f));
                return packageIcon;
            }
        }

        // Fade, out at sea; the plane comes over and drops the packages; fade, the player has the wheel.
        // Boat talk shots (boat space): beside the bow looking back at the two men, and high above them looking down.
        private static readonly Vector3 BoatSideShot = new Vector3(3.2f, 1.9f, 5.2f);
        private static readonly Vector3 BoatSideLook = new Vector3(-0.2f, 1.1f, -0.4f);
        private static readonly Vector3 BoatTopShot = new Vector3(0.6f, 7.5f, -1.6f);
        private static readonly Vector3 BoatTopLook = new Vector3(0f, 0.8f, 0.4f);

        private IEnumerator BoatCutscene()
        {
            PlayerVehicleInteraction.SetExitLock(this, true, "Finish Don Emelio's job first");
            boatHealth.Invulnerable = true;
            MissionHud.Fade(1f, 0.6f);
            yield return new WaitForSeconds(0.65f);
            PlaceBoat(data.cutsceneBoatStart, data.cutsceneBoatYaw, 5f);
            boat.SetExternalInput(true, cutsceneThrottle, 0f);
            SpawnPackages(false);
            HelicopterCamera cam = boat.ChaseCamera;
            if (cam != null) cam.ShowFixedView(boat.transform, BoatSideShot, BoatSideLook, false);
            MissionHud.SetCutscene(true);
            MissionHud.Fade(0f, 0.8f);
            skipRequested = false;

            bool planeLaunched = false;
            var lines = data.boatLines;
            for (int i = 0; i < lines.Length && !skipRequested && failure == null; i++)
            {
                if (i == data.planeLineIndex && !planeLaunched)
                {
                    // The boat eases off and the camera follows the plane, then the falling packages.
                    planeLaunched = true;
                    LaunchPlane();
                    boat.SetExternalInput(true, 0f, 0f);
                    if (cam != null) trackRoutine = StartCoroutine(TrackDrop(cam));
                }
                // The talk before the plane cuts between the side shot and a shot from straight above the boat.
                if (i > 0 && i < data.planeLineIndex && cam != null)
                {
                    if (i % 2 == 1) cam.ShowFixedView(boat.transform, BoatTopShot, BoatTopLook, false);
                    else cam.ShowFixedView(boat.transform, BoatSideShot, BoatSideLook, false);
                }
                if (i == data.planeLineIndex + 3 && cam != null)
                {
                    StopTracking();
                    cam.ShowFixedView(boat.transform, new Vector3(2.6f, 1.7f, -4.5f), new Vector3(0f, 1f, 1.5f), true);
                }
                yield return ShowLine(lines[i]);
            }
            if (!planeLaunched && !skipRequested) LaunchPlane();
            // The drops land (or the player skipped).
            while (!skipRequested && failure == null && plane != null && (plane.IsFlying || AnyFalling())) yield return null;
            if (!skipRequested) yield return new WaitForSeconds(1.2f);

            MissionHud.ClearLine();
            MissionHud.Fade(1f, 0.5f);
            yield return new WaitForSeconds(0.55f);
            StopTracking();
            if (plane != null) { Destroy(plane.gameObject); plane = null; }
            // Every package still in the air (skipped) goes straight onto its spot.
            for (int i = 0; i < packages.Count; i++)
                if (!packages[i].IsFloating) packages[i].PlaceFloating(water, data.packagePositions[i]);
            boat.SetExternalInput(false);
            PlaceBoat(data.controlBoatPosition, data.controlBoatYaw, 3f);
            if (cam != null) cam.SnapBehind(boat.transform);
            MissionHud.SetCutscene(false);
            boatHealth.Invulnerable = false;
            MissionHud.Fade(0f, 0.7f);
            yield return new WaitForSeconds(0.4f);
        }

        // Cutscene camera: from behind the boat onto the plane coming in, then a close shot flying beside the plane with the city
        // behind it (the first package leaves the cargo door in it), then back on the boat watching the packages come down.
        private IEnumerator TrackDrop(HelicopterCamera cam)
        {
            var from = new Vector3(-1.4f, 2.2f, -5.5f);
            float started = Time.time;
            bool closeShotOver = false;
            float side = 0f;
            while (cam != null && boat != null)
            {
                float t = Time.time - started;
                if (!closeShotOver && plane != null && plane.IsFlying && t >= planeShotDelay)
                {
                    if (t < planeShotDelay + planeShotSeconds)
                    {
                        // On the plane's side away from the city, looking back past it at the skyline. Set every frame (the
                        // camera's own follow eases and would trail a plane this fast).
                        if (side == 0f) side = CitySide(plane.transform) > 0f ? -1f : 1f;
                        // In metres around the plane (its model is scaled, so not in its local units).
                        Transform pt = plane.transform;
                        Vector3 position = pt.position + pt.rotation * new Vector3(planeShotOffset.x * side, planeShotOffset.y, planeShotOffset.z);
                        Vector3 look = pt.position + pt.rotation * new Vector3(planeShotLook.x * side, planeShotLook.y, planeShotLook.z);
                        cam.ShowFixedView(pt, pt.InverseTransformPoint(position), pt.InverseTransformPoint(look), false);
                        yield return null;
                        continue;
                    }
                    closeShotOver = true;
                    if (plane != null) cam.ShowFixedView(boat.transform, from, boat.transform.InverseTransformPoint(plane.transform.position), false);
                }
                Vector3 target;
                if (plane != null && plane.IsFlying) target = plane.transform.position;
                else if (!TryFallingCentre(out target)) break;
                // Aimed a little under the target so the sea and the horizon stay in the shot.
                target.y = Mathf.Lerp(boat.transform.position.y, target.y, 0.7f);
                cam.ShowFixedView(boat.transform, from, boat.transform.InverseTransformPoint(target), true);
                yield return null;
            }
            trackRoutine = null;
        }

        // Which side of the plane the city is on: > 0 its right, < 0 its left (the port stands for the city).
        private float CitySide(Transform planeTransform)
        {
            Vector3 toCity = Flat3(data.shoreBoatPosition - planeTransform.position);
            return Vector3.Dot(planeTransform.right, toCity);
        }

        private void StopTracking()
        {
            if (trackRoutine != null) StopCoroutine(trackRoutine);
            trackRoutine = null;
        }

        private bool TryFallingCentre(out Vector3 centre)
        {
            centre = Vector3.zero;
            int n = 0;
            foreach (FloatingPackage p in packages)
                if (p != null && p.gameObject.activeSelf && !p.IsFloating) { centre += p.transform.position; n++; }
            if (n == 0) return false;
            centre /= n;
            return true;
        }

        // Retry from a checkpoint at sea: the boat is out there with the player at the wheel (and the packages, if still due).
        private IEnumerator StartAtSea(bool packagesAboard)
        {
            MissionHud.Fade(1f, 0.4f);
            yield return new WaitForSeconds(0.45f);
            Vector3 at = packagesAboard ? Vector3.Lerp(data.controlBoatPosition, data.shoreBoatPosition, 0.5f) : data.controlBoatPosition;
            float yaw = packagesAboard ? Quaternion.LookRotation(Flat3(data.shoreBoatPosition - at)).eulerAngles.y : data.controlBoatYaw;
            SpawnBoat(at, yaw);
            if (boat == null) { failure = "Mission set-up is missing the boat"; yield break; }
            yield return new WaitForFixedUpdate();
            if (!driver.EnterInstant(boat)) { failure = "Could not get into the boat"; yield break; }
            PlayerVehicleInteraction.SetExitLock(this, true, "Finish Don Emelio's job first");
            if (!packagesAboard) { SpawnPackages(false); for (int i = 0; i < packages.Count; i++) packages[i].PlaceFloating(water, data.packagePositions[i]); }
            else Collected = data.packagePositions.Length;
            MissionHud.Fade(0f, 0.6f);
        }

        private IEnumerator CollectPackages()
        {
            int total = packages.Count;
            Collected = 0;
            foreach (FloatingPackage p in packages) p.SetWanted(true);
            MissionHud.SetObjective(data.objectiveCollect);
            MissionHud.SetCounter(0, total);
            Vector3 zone = DropZoneCentre();
            float outOfArea = 0f, outOfBoat = 0f;
            bool reaching = false;

            while (failure == null && Collected < total)
            {
                float dt = MissionHud.PoliceHold ? 0f : Time.deltaTime;   // the mission waits while the police chase him
                bool inBoat = driver.State == VehicleInteractionState.InVehicle && ReferenceEquals(driver.CurrentVehicle, boat);
                bool farAway = Flat(boat.transform.position - zone) > data.dropZoneRadius;
                outOfBoat = inBoat ? 0f : outOfBoat + dt;
                outOfArea = farAway ? outOfArea + dt : 0f;
                MissionHud.SetWarning(!inBoat && driver.State == VehicleInteractionState.OnFoot ? data.warningBoat : farAway ? data.warningArea : null);
                if (outOfBoat > data.abandonBoatSeconds) failure = "You abandoned the boat";
                else if (outOfArea > data.leaveAreaGraceSeconds) failure = "You left the drop zone";

                if (inBoat && !reaching && !MissionHud.PoliceHold && boat.CurrentSpeed <= data.pickupMaxSpeed)
                {
                    FloatingPackage target = NearestFloating(boat.transform.position, data.pickupRadius);
                    if (target != null)
                    {
                        reaching = true;
                        target.PullTo(pickupAnchor);
                        yield return new WaitForSeconds(0.35f);
                        bool done = false;
                        partner.ReachFor(target.transform, () => target.AttachTo(partner.RightHand), () => done = true);
                        while (!done) yield return null;
                        target.Hide();
                        Collected++;
                        MissionHud.SetCounter(Collected, total);
                        if (Collected - 1 < data.pickupLines.Length) Bark(data.pickupLines[Collected - 1]);
                        reaching = false;
                    }
                }
                yield return null;
            }
            MissionHud.SetWarning(null);
        }

        private IEnumerator ReturnToShore()
        {
            MissionHud.SetCounter(0, 0);
            Vector3 shore = data.shoreBoatPosition;
            if (water != null && water.TryGetSurface(shore, out float s)) shore.y = s;
            objectiveMarker = ShowMarker(objectiveMarker, data.objectiveMarkerPrefab, shore);
            MissionHud.SetObjective(data.objectiveShore);
            float outOfBoat = 0f;
            while (failure == null)
            {
                bool inBoat = driver.State == VehicleInteractionState.InVehicle && ReferenceEquals(driver.CurrentVehicle, boat);
                float distance = Flat(boat.transform.position - shore);
                // At the marker: no parking. A blink, the player is on the pier and the partner takes the boat away.
                if (inBoat && distance <= data.shoreRadius && !MissionHud.PoliceHold)
                {
                    yield return HandOverBoat();
                    break;
                }
                // Out of the boat at the port (or close to it): the packages are delivered.
                if (driver.State == VehicleInteractionState.OnFoot && Flat(driver.transform.position - shore) < 45f) break;
                if (!inBoat && driver.State == VehicleInteractionState.OnFoot)
                {
                    if (!MissionHud.PoliceHold) outOfBoat += Time.deltaTime;
                    MissionHud.SetWarning(data.warningBoat);
                    if (outOfBoat > data.abandonBoatSeconds) failure = "You abandoned the boat";
                }
                else { outOfBoat = 0f; MissionHud.SetWarning(null); }
                if (distance > data.shoreRadius && inBoat)
                {
                    // Can leave anywhere close to the port once in reach of the dock.
                    PlayerVehicleInteraction.SetExitLock(this, distance > 45f, "Take the packages to the port first");
                }
                yield return null;
            }
            MissionHud.SetWarning(null);
            HideMarker(objectiveMarker);
            PlayerVehicleInteraction.SetExitLock(this, false);
            if (boatHealth != null) boatHealth.Invulnerable = true;   // left at the dock: nothing more happens to it
        }

        // The boat reached the dock marker: blink to black, the player stands on the pier (facing the land), the partner moves
        // to the wheel and drives the boat back out to sea; it is gone once well away.
        private IEnumerator HandOverBoat()
        {
            HideMarker(objectiveMarker);
            MissionHud.SetWarning(null);
            MissionHud.SetObjective("");
            if (boatHealth != null) boatHealth.Invulnerable = true;
            MissionHud.Fade(1f, 0.3f);
            yield return new WaitForSeconds(0.35f);

            PlayerVehicleInteraction.SetExitLock(this, false);
            driver.ForceExitAt(Ground(data.dockMarkerPosition), Quaternion.Euler(0f, data.dockedBoatYaw + 180f, 0f));
            PlaceBoat(data.shoreBoatPosition, data.dockedBoatYaw, 0f);   // alongside the pier, bow to the open sea
            if (partner != null && boat.GetDriverSeat() != null)
            {
                partner.transform.SetParent(boat.GetDriverSeat(), false);
                partner.transform.localPosition = Vector3.zero;
                partner.transform.localRotation = Quaternion.identity;
                partner.LookAt(null);
                partner.Play(MissionNpc.SitState);
            }
            boat.SetOccupied(true);   // nobody else gets in
            yield return new WaitForSeconds(0.3f);
            boat.Autopilot(true, boatAwayThrottle, 0f);
            MissionHud.Fade(0f, 0.5f);
            if (boatAwayRoutine != null) StopCoroutine(boatAwayRoutine);
            boatAwayRoutine = StartCoroutine(BoatAway());
        }

        private const float boatAwayThrottle = 0.75f;
        private Coroutine boatAwayRoutine;

        // The partner's boat heads off; once far from the player (or after a while) it and the partner are gone.
        private IEnumerator BoatAway()
        {
            var wait = new WaitForSeconds(1f);
            for (float t = 0f; t < 40f && boat != null && driver != null && Flat(boat.transform.position - driver.transform.position) < 170f; t += 1f)
                yield return wait;
            if (boat != null) boat.Autopilot(false);
            if (boatHealth != null) boatHealth.OnDestroyedWreck -= HandleBoatWrecked;
            if (partner != null) Destroy(partner.gameObject);
            if (boat != null) Destroy(boat.gameObject);
            partner = null;
            boat = null;
            boatHealth = null;
            boatAwayRoutine = null;
        }

        private void Complete()
        {
            MissionHud.SetObjective("");
            StoryProgress.CompleteMission(data.missionId);
            var money = OpenworldCrime.Economy.MoneyManager.Instance;
            if (money != null) money.Add(data.reward);
            MissionHud.ShowBanner("MISSION COMPLETE", data.title + "   +$" + data.reward.ToString("N0"), 4.5f);
            Unwatch();
            IsRunning = false;
            CharacterSwitcher.BlockedReason = null;
            runRoutine = StartCoroutine(TidyUpWhenAway());
        }

        // The contact, the boat and the partner stay until the player has moved on.
        private IEnumerator TidyUpWhenAway()
        {
            var wait = new WaitForSeconds(2f);
            while (driver != null && contact != null && Flat(driver.transform.position - contact.transform.position) < 60f) yield return wait;
            if (contact != null) { Destroy(contact.gameObject); contact = null; }
            while (driver != null && boat != null && (ReferenceEquals(driver.CurrentVehicle, boat) || Flat(driver.transform.position - boat.transform.position) < 150f))
                yield return wait;
            Cleanup();
            runRoutine = null;
        }

        private IEnumerator Fail()
        {
            string reason = failure;
            OnMissionFailed?.Invoke(this, reason);
            EndShots();
            if (playerManager != null) playerManager.SetInputLocked(false);
            if (playerManager != null && playerManager.Combat != null) playerManager.Combat.SetCombatInputLocked(false);
            MissionHud.ClearLine();
            MissionHud.SetCutscene(false);
            MissionHud.SetWarning(null);
            MissionHud.SetObjective("");
            MissionHud.SetCounter(0, 0);
            MissionHud.Fade(0f, 0.3f);
            MissionHud.ShowBanner("MISSION FAILED", reason, 4f);
            PlayerVehicleInteraction.SetExitLock(this, false);
            yield return new WaitForSeconds(4.5f);
            // Dead: the hospital brings him back first (HospitalRespawn); the retry waits for him on his feet.
            float waited = 0f;
            while (!PlayerReady() && waited < 60f) { waited += Time.deltaTime; yield return null; }
            Cleanup();
            yield return new WaitForSeconds(1f);
            Begin((Checkpoint)StoryProgress.GetMissionCheckpoint(data.missionId));
        }

        // ------------------------------------------------------------------ failure sources

        private void Watch()
        {
            if (playerManager != null) playerManager.OnStateChanged += HandlePlayerState;
        }

        private void Unwatch()
        {
            if (playerManager != null) playerManager.OnStateChanged -= HandlePlayerState;
            if (boatHealth != null) boatHealth.OnDestroyedWreck -= HandleBoatWrecked;
        }

        private void HandlePlayerState(PlayerState state)
        {
            if (state == PlayerState.Dead && IsRunning && failure == null) failure = "You died";
        }

        private void HandleBoatWrecked()
        {
            if (IsRunning && failure == null) failure = "The boat was destroyed";
        }

        // ------------------------------------------------------------------ dialogue / lines

        private IEnumerator PlayLines(MissionLine[] lines, Action<MissionLine> onLine)
        {
            skipRequested = false;
            for (int i = 0; i < lines.Length && !skipRequested && failure == null; i++)
            {
                onLine?.Invoke(lines[i]);
                yield return ShowLine(lines[i]);
            }
            MissionVoice.Stop(voiceSource);
            MissionHud.ClearLine();
        }

        // One line on screen for its time; a tap moves on (not in the first moment, so one tap never skips two lines).
        private IEnumerator ShowLine(MissionLine line)
        {
            MissionHud.ShowLine(line.speaker, line.line);
            MissionVoice.Play(this, ref voiceSource, line);
            advanceRequested = false;
            for (float t = 0f; t < line.Duration && !skipRequested && failure == null; t += Time.deltaTime)
            {
                if (advanceRequested && t > 0.4f) break;
                advanceRequested = false;
                yield return null;
            }
        }

        private void Bark(MissionLine line)
        {
            if (barkRoutine != null) StopCoroutine(barkRoutine);
            barkRoutine = StartCoroutine(BarkRoutine(line));
        }

        private IEnumerator BarkRoutine(MissionLine line)
        {
            MissionHud.ShowLine(line.speaker, line.line);
            MissionVoice.Play(this, ref voiceSource, line);
            yield return new WaitForSeconds(line.voice != null ? line.Duration : Mathf.Max(barkSeconds, line.Duration * 0.8f));
            MissionHud.ClearLine();
            barkRoutine = null;
        }

        private Camera BeginShots() => shots.Begin();

        private void EndShots() => shots.End();

        private void FrameOverShoulder(Camera cam, Transform listener, Transform speaker) =>
            MissionShotCamera.FrameOverShoulder(cam, listener, speaker, Head(speaker));

        // ------------------------------------------------------------------ spawning

        private MissionNpc SpawnNpc(MissionNpc prefab, Vector3 position, Quaternion rotation, string label)
        {
            if (prefab == null) return null;
            MissionNpc npc = Instantiate(prefab, position, rotation);
            npc.name = label;
            return npc;
        }

        private void SpawnBoat(Vector3 position, float yaw)
        {
            if (boat == null)
            {
                if (data.boatPrefab == null) return;
                GameObject go = Instantiate(data.boatPrefab);
                go.name = "Mission Boat";
                boat = go.GetComponent<BoatController>();
                boatHealth = go.GetComponent<VehicleHealth>();
                if (boat == null) { Destroy(go); return; }
                boat.SetWater(water);
                if (boatHealth != null) boatHealth.OnDestroyedWreck += HandleBoatWrecked;
                pickupAnchor = new GameObject("Pickup Anchor").transform;
                pickupAnchor.SetParent(boat.transform, false);
                pickupAnchor.localPosition = pickupAnchorLocal;
                partner = SpawnNpc(data.partnerPrefab, boat.transform.position, boat.transform.rotation, "Mission Partner");
                if (partner != null && boat.PassengerSeat != null)
                {
                    foreach (Collider c in partner.GetComponentsInChildren<Collider>(true)) c.enabled = false;
                    partner.transform.SetParent(boat.PassengerSeat, false);
                    partner.transform.localPosition = Vector3.zero;
                    partner.transform.localRotation = Quaternion.identity;
                }
            }
            PlaceBoat(position, yaw, 0f);
            if (partner != null) partner.Play(MissionNpc.SitState);
        }

        private void PlaceBoat(Vector3 position, float yaw, float speed)
        {
            if (water != null && water.TryGetSurface(position, out float surface)) position.y = surface;
            Quaternion rotation = Quaternion.Euler(0f, yaw, 0f);
            var body = boat.GetComponent<Rigidbody>();
            boat.transform.SetPositionAndRotation(position, rotation);
            if (body != null)
            {
                body.position = position;
                body.rotation = rotation;
                body.linearVelocity = rotation * Vector3.forward * speed;
                body.angularVelocity = Vector3.zero;
            }
        }

        private void SpawnPackages(bool wanted)
        {
            foreach (FloatingPackage p in packages) if (p != null) Destroy(p.gameObject);
            packages.Clear();
            if (data.packagePrefab == null) return;
            for (int i = 0; i < data.packagePositions.Length; i++)
            {
                FloatingPackage p = Instantiate(data.packagePrefab);
                p.name = "Mission Package " + (i + 1);
                p.SetWanted(wanted);
                p.gameObject.SetActive(false);
                packages.Add(p);
            }
        }

        private void LaunchPlane()
        {
            if (data.planePrefab == null) return;
            plane = Instantiate(data.planePrefab);
            plane.name = "Drop Plane";
            plane.OnDrop += HandleDrop;
            plane.Fly(data.planeFrom, data.planeTo, data.packagePositions);
        }

        private void HandleDrop(int index, Vector3 from, Vector3 velocity)
        {
            if (index >= 0 && index < packages.Count && packages[index] != null) packages[index].Drop(water, from, velocity);
        }

        private bool AnyFalling()
        {
            foreach (FloatingPackage p in packages) if (p != null && p.gameObject.activeSelf && !p.IsFloating) return true;
            return false;
        }

        private FloatingPackage NearestFloating(Vector3 from, float radius)
        {
            FloatingPackage best = null;
            float bestSqr = radius * radius;
            foreach (FloatingPackage p in packages)
            {
                if (p == null || !p.IsFloating) continue;
                Vector3 d = p.transform.position - from;
                d.y = 0f;
                if (d.sqrMagnitude < bestSqr) { bestSqr = d.sqrMagnitude; best = p; }
            }
            return best;
        }

        private Vector3 DropZoneCentre()
        {
            Vector3 sum = Vector3.zero;
            foreach (Vector3 p in data.packagePositions) sum += p;
            return data.packagePositions.Length > 0 ? sum / data.packagePositions.Length : data.controlBoatPosition;
        }

        private static GameObject ShowMarker(GameObject existing, GameObject prefab, Vector3 position)
        {
            if (prefab == null) return existing;
            if (existing != null && existing.name != prefab.name) { Destroy(existing); existing = null; }
            if (existing == null)
            {
                existing = Instantiate(prefab);
                existing.name = prefab.name;
            }
            existing.transform.SetPositionAndRotation(position, Quaternion.identity);
            // Re-enabled so the map blip registers at the new place.
            existing.SetActive(false);
            existing.SetActive(true);
            return existing;
        }

        private static void HideMarker(GameObject marker)
        {
            if (marker != null) marker.SetActive(false);
        }

        private void Cleanup()
        {
            if (barkRoutine != null) { StopCoroutine(barkRoutine); barkRoutine = null; }
            MissionVoice.Stop(voiceSource);
            StopTracking();
            EndShots();
            RemoveBoatArrow();
            RemovePackageArrows();
            RemoveMapTutorial();
            if (!closing) UnpinWaypoint();
            if (!closing) ObjectivePanel.SetMission(null);
            if (!closing && boat != null && driver != null && ReferenceEquals(driver.CurrentVehicle, boat) && driver.State == VehicleInteractionState.InVehicle)
            {
                Transform exit = boat.GetExitPoint();
                driver.ForceExitAt(exit.position, exit.rotation);
            }
            PlayerVehicleInteraction.SetExitLock(this, false);
            if (boatHealth != null) boatHealth.OnDestroyedWreck -= HandleBoatWrecked;
            if (plane != null) { plane.OnDrop -= HandleDrop; Destroy(plane.gameObject); plane = null; }
            foreach (FloatingPackage p in packages) if (p != null) Destroy(p.gameObject);
            packages.Clear();
            if (contact != null) Destroy(contact.gameObject);
            if (partner != null) Destroy(partner.gameObject);
            if (boat != null) Destroy(boat.gameObject);
            if (contactMarker != null) Destroy(contactMarker);
            if (objectiveMarker != null) Destroy(objectiveMarker);
            contact = partner = null;
            boat = null;
            boatHealth = null;
            contactMarker = objectiveMarker = null;
            if (IsRunning)
            {
                MissionHud.ClearLine();
                MissionHud.SetCutscene(false);
                MissionHud.SetWarning(null);
                MissionHud.SetObjective("");
                MissionHud.SetCounter(0, 0);
                CharacterSwitcher.BlockedReason = null;
            }
            Unwatch();
            IsRunning = false;
        }

        // ------------------------------------------------------------------ helpers

        private void Save(Checkpoint checkpoint)
        {
            CurrentCheckpoint = checkpoint;
            StoryProgress.SetMissionCheckpoint(data.missionId, (int)checkpoint);
        }

        // Jason is played, alive, on foot or driving, with no menu up.
        private bool PlayerReady()
        {
            if (!FindPlayer()) return false;
            if (PlayableCharacter.CurrentId != characterId || GamePlayer.MenuOpen) return false;
            if (playerManager.CurrentState == PlayerState.Dead) return false;
            // Being arrested: the police still move him to the station.
            if (OpenworldCrime.Police.WantedManager.Instance != null && OpenworldCrime.Police.WantedManager.Instance.IsBustInProgress) return false;
            return driver.State == VehicleInteractionState.OnFoot || driver.State == VehicleInteractionState.InVehicle;
        }

        // The played character's components (looked up again after a character switch).
        private bool FindPlayer()
        {
            IGamePlayer current = GamePlayer.Current;
            if (current == null) return false;
            Transform t = current.transform;
            if (driver != null && driver.transform == t) return true;
            if (IsRunning && playerManager != null) playerManager.OnStateChanged -= HandlePlayerState;
            driver = t.GetComponent<PlayerVehicleInteraction>();
            playerManager = t.GetComponent<OpenworldCrime.Player.PlayerManager>();
            playerAnimator = t.GetComponentInChildren<Animator>();
            if (IsRunning && playerManager != null) playerManager.OnStateChanged += HandlePlayerState;
            return driver != null && playerManager != null;
        }

        private Transform Head(Transform character)
        {
            Animator animator = character == driver.transform ? playerAnimator : character.GetComponentInChildren<Animator>();
            Transform head = animator != null && animator.isHuman ? animator.GetBoneTransform(HumanBodyBones.Head) : null;
            return head != null ? head : character;
        }

        // Feet on the ground under a point (the mission positions are authored at about street level).
        private static Vector3 Ground(Vector3 point)
        {
            const int groundMask = ~((1 << 2) | (1 << 19));   // not Ignore Raycast, not vehicles
            return Physics.Raycast(point + Vector3.up * 3f, Vector3.down, out RaycastHit hit, 10f, groundMask, QueryTriggerInteraction.Ignore) ? hit.point : point;
        }

        private static float Flat(Vector3 v) { v.y = 0f; return v.magnitude; }
        private static Vector3 Flat3(Vector3 v) { v.y = 0f; return v; }

#if UNITY_EDITOR
        public void EditorSetup(PackageDropMissionData missionData) => data = missionData;
#endif
    }
}
