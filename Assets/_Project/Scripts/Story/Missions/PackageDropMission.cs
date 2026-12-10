using System;
using System.Collections;
using System.Collections.Generic;
using OpenworldCrime.Environment;
using OpenworldCrime.Player;
using OpenworldCrime.Vehicles;
using UnityEngine;
using UnityEngine.Rendering.Universal;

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

        public static event Action<PackageDropMission> OnMissionStarted;
        public static event Action<PackageDropMission, string> OnMissionFailed;

        public bool IsRunning { get; private set; }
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
        private readonly List<FloatingPackage> packages = new List<FloatingPackage>();
        private Camera shotCamera;
        private Camera hiddenMainCamera;

        private PlayerVehicleInteraction driver;
        private OpenworldCrime.Player.PlayerManager playerManager; // qualified: SharedAssets has a global PlayerManager
        private Animator playerAnimator;
        private string failure;
        private Coroutine runRoutine, startRoutine, barkRoutine, trackRoutine;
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
            if (data.hudPrefab != null) hud = Instantiate(data.hudPrefab);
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

        // Right after Mia's call (the opening mission's last step); or, when the opening mission was already done before this
        // session, once the city is up. IntroMission has no event to listen to: its saved flag and the phone are read.
        private IEnumerator WaitForStart()
        {
            if (StoryProgress.IsMissionDone(data.missionId)) yield break;
            bool introDoneBefore = StoryProgress.IntroMissionDone;
            var poll = new WaitForSecondsRealtime(0.5f);
            while (OpenworldCrime.UI.Menu.LoadingScreen.CoversGame) yield return poll;
            if (!introDoneBefore)
            {
                while (!StoryProgress.IntroMissionDone) yield return poll;
                float waited = 0f;
                while (!PhoneUI.InCall && waited < callStartTimeout) { waited += Time.unscaledDeltaTime; yield return null; }
                while (PhoneUI.InCall) yield return poll;
                yield return new WaitForSecondsRealtime(1.5f);
            }
            else yield return new WaitForSecondsRealtime(3f);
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
            while (!PlayerReady()) yield return null;
            IsRunning = true;
            failure = null;
            Collected = 0;
            CharacterSwitcher.BlockedReason = SwitchBlockedReason;
            Watch();
            OnMissionStarted?.Invoke(this);
            Save(checkpoint);

            if (checkpoint == Checkpoint.Start)
            {
                yield return Notify();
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
            yield return MeetContact(data.objectiveReturn, data.debriefLines, false);
            if (failure != null) { yield return Fail(); yield break; }
            Complete();
        }

        private IEnumerator Notify()
        {
            yield return new WaitForSeconds(0.5f);
            MissionHud.ShowNotification(data.notificationCaller, data.notificationText);
            yield return new WaitForSeconds(2.5f);
        }

        // The contact at the old market: "?" marker until the player is there on foot, then the dialogue.
        private IEnumerator MeetContact(string objective, MissionLine[] lines, bool briefing)
        {
            if (contact == null) contact = SpawnNpc(data.contactPrefab, Ground(data.contactPosition), Quaternion.Euler(0f, data.contactYaw, 0f), "Mission Contact");
            if (contact == null) { failure = "Mission set-up is missing the contact"; yield break; }
            contact.Play(MissionNpc.IdleState);
            Vector3 stand = contact.transform.position + contact.transform.forward * 1.6f;
            contactMarker = ShowMarker(contactMarker, briefing ? data.contactMarkerPrefab : data.objectiveMarkerPrefab, stand);
            MissionHud.SetObjective(objective);

            while (failure == null)
            {
                Vector3 p = driver.transform.position;
                bool close = Flat(p - contact.transform.position) <= data.contactRadius;
                if (close && driver.State == VehicleInteractionState.OnFoot && playerManager.CurrentState != PlayerState.Dead) break;
                if (Flat(p - contact.transform.position) < 9f && driver.State == VehicleInteractionState.InVehicle)
                    MissionHud.SetObjective("Get out and talk to him.");
                else MissionHud.SetObjective(objective);
                contact.LookAt(Flat(p - contact.transform.position) < 12f ? Head(driver.transform) : null);
                yield return null;
            }
            if (failure != null) yield break;
            HideMarker(contactMarker);
            MissionHud.SetObjective("");
            yield return Dialogue(lines);
        }

        // Face to face: input locked, over-the-shoulder shots, the speaker talks, the other listens.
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
            MissionHud.SetCutscene(false);
            contact.Play(MissionNpc.IdleState);
            EndShots();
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
            bool atBoat = false;
            while (failure == null && !(driver.State == VehicleInteractionState.InVehicle && ReferenceEquals(driver.CurrentVehicle, boat)))
            {
                bool near = Flat(driver.transform.position - boat.transform.position) < 9f;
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
            MissionHud.SetObjective("");
            partner.LookAt(null);
        }

        // Fade, out at sea; the plane comes over and drops the packages; fade, the player has the wheel.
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
            if (cam != null) cam.ShowFixedView(boat.transform, new Vector3(3.2f, 1.9f, 5.2f), new Vector3(-0.2f, 1.1f, -0.4f), false);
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

        // Cutscene camera: from behind the boat onto the plane while it flies over, then onto the packages coming down.
        private IEnumerator TrackDrop(HelicopterCamera cam)
        {
            var from = new Vector3(-1.4f, 2.2f, -5.5f);
            while (cam != null && boat != null)
            {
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
                float dt = Time.deltaTime;
                bool inBoat = driver.State == VehicleInteractionState.InVehicle && ReferenceEquals(driver.CurrentVehicle, boat);
                bool farAway = Flat(boat.transform.position - zone) > data.dropZoneRadius;
                outOfBoat = inBoat ? 0f : outOfBoat + dt;
                outOfArea = farAway ? outOfArea + dt : 0f;
                MissionHud.SetWarning(!inBoat && driver.State == VehicleInteractionState.OnFoot ? data.warningBoat : farAway ? data.warningArea : null);
                if (outOfBoat > data.abandonBoatSeconds) failure = "You abandoned the boat";
                else if (outOfArea > data.leaveAreaGraceSeconds) failure = "You left the drop zone";

                if (inBoat && !reaching && boat.CurrentSpeed <= data.pickupMaxSpeed)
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
            bool arrived = false;
            while (failure == null)
            {
                bool inBoat = driver.State == VehicleInteractionState.InVehicle && ReferenceEquals(driver.CurrentVehicle, boat);
                float distance = Flat(boat.transform.position - shore);
                if (!arrived && inBoat && distance <= data.shoreRadius)
                {
                    arrived = true;
                    HideMarker(objectiveMarker);
                    PlayerVehicleInteraction.SetExitLock(this, false);
                    MissionHud.SetObjective(data.objectiveLeaveBoat);
                }
                // Out of the boat at the port (or close to it): the packages are delivered.
                if (driver.State == VehicleInteractionState.OnFoot && Flat(driver.transform.position - shore) < 45f) break;
                if (!inBoat && driver.State == VehicleInteractionState.OnFoot)
                {
                    outOfBoat += Time.deltaTime;
                    MissionHud.SetWarning(data.warningBoat);
                    if (outOfBoat > data.abandonBoatSeconds) failure = "You abandoned the boat";
                }
                else { outOfBoat = 0f; MissionHud.SetWarning(null); }
                if (!arrived && distance > data.shoreRadius && inBoat)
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
            if (shotCamera != null) EndShots();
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
            MissionHud.ClearLine();
        }

        // One line on screen for its time; a tap moves on (not in the first moment, so one tap never skips two lines).
        private IEnumerator ShowLine(MissionLine line)
        {
            MissionHud.ShowLine(line.speaker, line.line);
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
            yield return new WaitForSeconds(Mathf.Max(barkSeconds, line.Duration * 0.8f));
            MissionHud.ClearLine();
            barkRoutine = null;
        }

        // A camera for the face-to-face shots, set up like the game camera (the game camera is paused meanwhile).
        private Camera BeginShots()
        {
            Camera main = Camera.main;
            var go = new GameObject("Mission Shot Camera");
            shotCamera = go.AddComponent<Camera>();
            if (main != null)
            {
                shotCamera.CopyFrom(main);
                UniversalAdditionalCameraData source = main.GetUniversalAdditionalCameraData();
                UniversalAdditionalCameraData target = shotCamera.GetUniversalAdditionalCameraData();
                target.renderPostProcessing = source.renderPostProcessing;
                target.antialiasing = source.antialiasing;
                target.renderShadows = source.renderShadows;
                main.enabled = false;
                hiddenMainCamera = main;
            }
            shotCamera.targetTexture = null;
            shotCamera.fieldOfView = 38f;
            return shotCamera;
        }

        private void EndShots()
        {
            if (hiddenMainCamera != null) hiddenMainCamera.enabled = true;
            hiddenMainCamera = null;
            if (shotCamera != null) Destroy(shotCamera.gameObject);
            shotCamera = null;
        }

        // Over the listener's shoulder onto the speaker's face.
        private void FrameOverShoulder(Camera cam, Transform listener, Transform speaker)
        {
            Vector3 toSpeaker = Flat3(speaker.position - listener.position);
            if (toSpeaker.sqrMagnitude < 0.01f) toSpeaker = listener.forward;
            toSpeaker.Normalize();
            Vector3 right = Vector3.Cross(Vector3.up, toSpeaker);
            Vector3 position = listener.position - toSpeaker * 1.25f + right * 0.55f + Vector3.up * 1.7f;
            Transform head = Head(speaker);
            Vector3 look = head != null ? head.position : speaker.position + Vector3.up * 1.6f;
            cam.transform.SetPositionAndRotation(position, Quaternion.LookRotation(look - position));
        }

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
            StopTracking();
            EndShots();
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
