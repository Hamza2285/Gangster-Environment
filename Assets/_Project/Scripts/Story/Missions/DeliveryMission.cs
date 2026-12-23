using System;
using System.Collections;
using System.Collections.Generic;
using OpenworldCrime.Economy;
using OpenworldCrime.Interiors;
using OpenworldCrime.Player;
using OpenworldCrime.Police;
using OpenworldCrime.Vehicles;
using UnityEngine;

namespace OpenworldCrime.Story.Missions
{
    using PlayerManager = OpenworldCrime.Player.PlayerManager; // SharedAssets has a global PlayerManager

    /// <summary>
    /// Chapter 4, "The Delivery" (scene-level mission controller under ///Manager///, not a Singleton). After the hit list
    /// (Chapter 3) is passed, as Jason:
    /// 1. once he is free (no stars, no call, no cutscene, no other job), Ruiz phones: the Don wants to meet him tonight;
    ///    a phone notification and the Royal Aces (crown) marker outside the club;
    /// 2. the meeting (letterbox cutscene, SKIP): Don Emelio by his black car, Dex behind him, Ruiz. "Drive it to the docks.
    ///    Don't open it. Don't stop.";
    /// 3. the drive to the waterfront warehouse with the car's health on the mission HUD. Part of the way there the police are
    ///    tipped off (stars, plus police cars put on the road ahead) and Ruiz says somebody talked;
    /// 4. the drop-off only takes the car once the stars are gone ("Lose the cops first");
    /// 5. drop-off cutscene: Jason gets out, Emelio's men take the car; MISSION PASSED, reward, then Emelio calls.
    /// From the drive on, dying, the car wrecked, leaving it for too long or getting busted fail the mission: MISSION FAILED
    /// and a retry at the car (Drive checkpoint). What it shows goes through <see cref="MissionHud"/>; everything it spawns
    /// comes from <see cref="DeliveryMissionData"/> and is removed again (except the Royal Aces board on the club wall).
    /// Installed at run time by <see cref="OpenworldCrime.Gameplay.GameplayRuntimeAddons"/> from a Resources prefab.
    /// </summary>
    [DisallowMultipleComponent]
    public class DeliveryMission : MonoBehaviour
    {
        /// <summary>Where a (re)start begins.</summary>
        public enum Checkpoint { Call = 0, Meeting = 1, Drive = 2, DropOff = 3 }

        public const string ResourcePath = "Story/DeliveryMission";

        [SerializeField] private DeliveryMissionData data;
        [Tooltip("PlayableCharacter id of the character who plays this mission.")]
        [SerializeField] private string characterId = "jason";
        [Tooltip("Plays the lines' voice clips (when they have one); made at start-up when empty.")]
        [SerializeField] private AudioSource voiceSource;

        public static event Action<DeliveryMission> OnMissionStarted;
        public static event Action<DeliveryMission, string> OnMissionFailed;

        public Checkpoint CurrentCheckpoint { get; private set; }
        /// <summary>True from the drive to the end (the part that can fail).</summary>
        public bool IsRunning { get; private set; }
        /// <summary>The player has something of this chapter to do: the meeting too (it cannot fail, so IsRunning is still false).</summary>
        public bool InProgress => IsRunning || (runRoutine != null && CurrentCheckpoint == Checkpoint.Meeting);
        /// <summary>True once the police were tipped off on this run.</summary>
        public bool TippedOff { get; private set; }

        private const string SwitchBlockedReason = "Finish Don Emelio's job first";
        private const float MaxDeliverSpeed = 4f;

        // Run-time objects (spawned here, removed in Cleanup; the sign stays for the whole session).
        private GameObject hud;
        private GameObject sign;
        private MissionNpc emelio, dex, ruiz, dockManA, dockManB;
        private GameObject carObject;
        private RCCVehicleAdapter car;
        private VehicleHealth carHealth;
        private GameObject meetingMarker, objectiveMarker;
        private readonly MissionShotCamera shots = new MissionShotCamera();
        private readonly List<Vector3> route = new List<Vector3>();

        private PlayerVehicleInteraction driver;
        private PlayerManager playerManager;
        private Animator playerAnimator;
        private string failure;
        private Coroutine runRoutine, startRoutine, barkRoutine;
        private bool skipRequested, advanceRequested, afterMissionJustDone, waypointSet, closing, inputLocked;
        private float lastMeter = -2f;

        // ------------------------------------------------------------------ start-up

        private void Start()
        {
            if (data == null)
            {
                Debug.LogError($"[{nameof(DeliveryMission)}] No mission data on '{name}'.", this);
                enabled = false;
                return;
            }
            // One mission screen for all story missions: made here only when no other mission made one.
            if (data.hudPrefab != null && FindFirstObjectByType<MissionHudView>(FindObjectsInactive.Include) == null) hud = Instantiate(data.hudPrefab);
            if (voiceSource == null)
            {
                voiceSource = gameObject.AddComponent<AudioSource>();
                voiceSource.playOnAwake = false;
                voiceSource.spatialBlend = 0f;
            }
            // Emelio's place: the board is on the club wall for good.
            if (data.signPrefab != null)
            {
                sign = Instantiate(data.signPrefab, data.signPosition, Quaternion.Euler(0f, data.signYaw, 0f));
                sign.name = data.signPrefab.name;
            }
            startRoutine = StartCoroutine(WaitForStart());
        }

        private void OnEnable()
        {
            MissionHud.OnSkipPressed += HandleSkip;
            MissionHud.OnTapPressed += HandleTap;
            StoryProgress.OnMissionCompleted += HandleStoryMissionCompleted;
        }

        private void OnDisable()
        {
            MissionHud.OnSkipPressed -= HandleSkip;
            MissionHud.OnTapPressed -= HandleTap;
            StoryProgress.OnMissionCompleted -= HandleStoryMissionCompleted;
            Unwatch();
        }

        private void OnDestroy()
        {
            // The scene is closing (or the mission object is removed): no getting the player out of the car any more.
            closing = true;
            Cleanup();
            if (sign != null) Destroy(sign);
            if (hud != null) Destroy(hud);
        }

        private void HandleSkip() => skipRequested = true;
        private void HandleTap() => advanceRequested = true;

        private void HandleStoryMissionCompleted(string missionId)
        {
            if (data != null && missionId == data.afterMissionId) afterMissionJustDone = true;
        }

        private IEnumerator WaitForStart()
        {
            if (StoryProgress.IsMissionDone(data.missionId)) yield break;
            var poll = new WaitForSecondsRealtime(1f);
            while (!StoryProgress.IsMissionDone(data.afterMissionId)) yield return poll;
            while (OpenworldCrime.UI.Menu.LoadingScreen.CoversGame) yield return poll;
            while (!PlayerReady()) yield return poll;
            startRoutine = null;
            Begin((Checkpoint)StoryProgress.GetMissionCheckpoint(data.missionId));
        }

        /// <summary>(Re)starts at a checkpoint (stops what is running first). Testing: Tools > OpenworldCrime > Story > Chapter 4.</summary>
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

        // ------------------------------------------------------------------ the mission

        private IEnumerator Run(Checkpoint checkpoint)
        {
            yield return MissionHud.WhilePolice(PlayerReady);
            failure = null;
            TippedOff = false;
            Save(checkpoint);

            if (checkpoint == Checkpoint.Call)
            {
                // No call: the job waits at the Don's place ("EM" on the map) from here on.
                yield return FreeRoamSeconds(afterMissionJustDone ? 8f : 2f);
                Save(Checkpoint.Meeting);
                checkpoint = Checkpoint.Meeting;
            }
            if (checkpoint == Checkpoint.Meeting)
            {
                yield return Meeting();
                Save(Checkpoint.Drive);
                checkpoint = Checkpoint.Drive;
            }

            // From here on it is a mission that can fail.
            IsRunning = true;
            CharacterSwitcher.BlockedReason = SwitchBlockedReason;
            Watch();
            OnMissionStarted?.Invoke(this);
            if (checkpoint == Checkpoint.DropOff) yield return StartNearDocks();
            else yield return StartAtCar();
            if (failure != null) { yield return Fail(); yield break; }
            yield return Drive(checkpoint == Checkpoint.DropOff);
            if (failure != null) { yield return Fail(); yield break; }
            yield return DropOffCutscene();
            Complete();
        }

        // 1. Ruiz rings once Jason is free; a missed call: he rings again a bit later.
        private IEnumerator RuizCall()
        {
            float delay = afterMissionJustDone ? data.callDelay : Mathf.Min(6f, data.callDelay);
            while (true)
            {
                yield return FreeRoamSeconds(delay);
                var retry = new WaitForSeconds(1f);
                while (!CanCall()) yield return retry;
                bool answered = false, missed = false;
                PhoneUI.Instance.IncomingCall(new PhoneUI.Contact { name = data.callerName }, PhoneLines(data.callLines),
                    () => answered = true, Voices(data.callLines), data.ringSeconds, () => missed = true);
                while (!answered && !missed) yield return null;
                if (answered) break;
                delay = data.callRetryDelay;
            }
            yield return new WaitForSeconds(1f);
        }

        // Free roam as Jason with nothing else on: no stars, no call or ride, no cutscene, no race / ambulance job, not inside.
        private bool CanCall()
        {
            if (!PlayerReady() || PhoneUI.Instance == null || PhoneUI.InCall || MiaRideStoryCall.Running) return false;
            if (MissionHud.IsCutsceneOn || WantedManager.IsPlayerWanted) return false;
            if (OpenworldCrime.UI.Menu.LoadingScreen.CoversGame || OpenworldCrime.Racing.RaceManager.IsRaceActive) return false;
            if (AmbulanceMission.Instance != null && AmbulanceMission.Instance.Running) return false;
            InteriorTravelManager interiors = InteriorTravelManager.Instance;
            return interiors == null || !interiors.IsInside;
        }

        // Free-roam seconds as Jason (paused while he is not ready: dead, another character, a menu).
        private IEnumerator FreeRoamSeconds(float seconds)
        {
            float t = 0f;
            while (t < seconds)
            {
                if (PlayerReady()) t += Time.deltaTime;
                yield return null;
            }
        }

        // 2. The Royal Aces marker; Emelio, Dex and Ruiz by the car; the cutscene once Jason walks up.
        private IEnumerator Meeting()
        {
            MissionHud.ShowNotification(data.notificationCaller, data.notificationText);
            SpawnMeeting();
            SpawnCar(data.carPosition, data.carYaw);
            if (car != null) car.SetOccupied(true);   // reserved: nobody drives off with it before the Don has spoken
            StartCoroutine(SettleCar(true));
            meetingMarker = ShowMarker(meetingMarker, data.meetingMarkerPrefab, data.jasonStandPosition);
            yield return DonJobMeeting.Wait(PlayerReady, () => driver != null ? Head(driver.transform) : null, data.emelioPosition, data.meetingRadius, data.objectiveMeeting, data.objectiveTalk, 12f, emelio, dex, ruiz);
            HideMarker(meetingMarker);
            yield return MeetingCutscene();
        }

        private IEnumerator MeetingCutscene()
        {
            LockPlayer(true);
            Vector3 stand = Ground(data.jasonStandPosition);
            Vector3 toEmelio = Flat3(data.emelioPosition - stand);
            GamePlayer.Current.Teleport(stand, toEmelio.sqrMagnitude > 0.01f ? Quaternion.LookRotation(toEmelio).eulerAngles.y : 0f);
            Transform jason = driver.transform;
            Transform jasonHead = Head(jason);
            foreach (MissionNpc npc in new[] { emelio, dex, ruiz })
                if (npc != null) { npc.Play(MissionNpc.IdleState); npc.LookAt(jasonHead); }
            if (emelio != null) Face(emelio.transform, stand);
            Camera cam = shots.Begin();
            MissionHud.SetCutscene(true);
            skipRequested = false;

            MissionLine[] lines = data.meetingLines;
            for (int i = 0; i < lines.Length && !skipRequested; i++)
            {
                MissionLine line = lines[i];
                MissionNpc speaker = NpcFor(line.speaker);
                foreach (MissionNpc npc in new[] { emelio, dex, ruiz })
                    if (npc != null) npc.Play(npc == speaker ? MissionNpc.TalkState : MissionNpc.ListenState);
                if (i == 0) Frame(cam, data.establishingCamera, data.establishingLookAt);
                else if (i == data.trunkShotLine) Frame(cam, data.trunkCamera, data.trunkLookAt);
                else if (speaker != null) MissionShotCamera.FrameOverShoulder(cam, jason, speaker.transform, Head(speaker.transform));
                else if (emelio != null) MissionShotCamera.FrameOverShoulder(cam, emelio.transform, jason, jasonHead);
                yield return ShowLine(line);
            }
            StopVoice();
            MissionHud.ClearLine();
            MissionHud.SetCutscene(false);
            shots.End();
            foreach (MissionNpc npc in new[] { emelio, dex, ruiz })
                if (npc != null) { npc.Play(MissionNpc.IdleState); npc.LookAt(null); }
            LockPlayer(false);
            yield return new WaitForSeconds(0.3f);
        }

        // 3a. Straight after the meeting he is beside the car; a retry puts him there (behind a fade) when he is elsewhere.
        private IEnumerator StartAtCar()
        {
            bool fresh = car == null;
            if (fresh) SpawnCar(data.carPosition, data.carYaw);
            if (car == null) { failure = "Mission set-up is missing the car"; yield break; }
            HoldCar(false);
            car.SetOccupied(false);
            // Asleep (kinematic) until Jason gets in, which wakes it: parked on a live kerb lane, a traffic car that came round
            // the corner too fast shoved it 13 m down the road and up onto the pavement.
            StartCoroutine(SettleCar(false));
            if (emelio != null) StartCoroutine(RemoveWhenAway(emelio.gameObject));
            if (dex != null) StartCoroutine(RemoveWhenAway(dex.gameObject));
            if (ruiz != null) StartCoroutine(RemoveWhenAway(ruiz.gameObject));
            emelio = dex = ruiz = null;
            if (!PlayerReady()) yield return new WaitUntil(PlayerReady);
            if (Flat(driver.transform.position - car.transform.position) < 25f) yield break;

            MissionHud.Fade(1f, 0.5f);
            yield return new WaitForSeconds(0.55f);
            if (driver.State == VehicleInteractionState.InVehicle)
            {
                Transform exit = driver.CurrentVehicle.GetExitPoint();
                driver.ForceExitAt(exit.position, exit.rotation);
                float waited = 0f;
                while (driver.State != VehicleInteractionState.OnFoot && waited < 3f) { waited += Time.deltaTime; yield return null; }
            }
            Vector3 beside = Ground(car.transform.position - car.transform.right * 2.4f);
            GamePlayer.Current.Teleport(beside, car.transform.eulerAngles.y + 90f);
            yield return new WaitForSeconds(0.3f);
            MissionHud.Fade(0f, 0.6f);
        }

        // 3b. Testing (and only reachable from the menu): at the wheel a short drive from the warehouse, the cops already lost.
        private IEnumerator StartNearDocks()
        {
            MissionHud.Fade(1f, 0.4f);
            yield return new WaitForSeconds(0.45f);
            Vector3 at;
            Quaternion facing;
            NearDocksSpot(out at, out facing);
            SpawnCar(at, facing.eulerAngles.y);
            if (car == null) { failure = "Mission set-up is missing the car"; yield break; }
            if (driver.State == VehicleInteractionState.InVehicle)
            {
                driver.ForceExitAt(at + Vector3.up, facing);
                float waited = 0f;
                while (driver.State != VehicleInteractionState.OnFoot && waited < 3f) { waited += Time.deltaTime; yield return null; }
            }
            yield return new WaitForFixedUpdate();
            if (!driver.EnterInstant(car)) { failure = "Could not get into the car"; yield break; }
            MissionHud.Fade(0f, 0.6f);
        }

        // 140 m before the drop-off along the road (straight back from it when the road network is not there).
        private void NearDocksSpot(out Vector3 at, out Quaternion facing)
        {
            Quaternion dropFacing = Quaternion.Euler(0f, data.dropOffYaw, 0f);
            at = data.dropOffPosition - dropFacing * Vector3.forward * 140f;
            facing = dropFacing;
            RoadNetwork roads = RoadNetwork.Instance;
            route.Clear();
            if (roads == null || !roads.TryFindRoute(data.carPosition, data.dropOffPosition, route, 4f) || route.Count < 3) return;
            float walked = 0f;
            for (int i = route.Count - 1; i > 0; i--)
            {
                walked += Vector3.Distance(route[i], route[i - 1]);
                if (walked < 140f) continue;
                at = route[i - 1];
                Vector3 d = Flat3(route[i] - route[i - 1]);
                if (d.sqrMagnitude > 0.01f) facing = Quaternion.LookRotation(d);
                return;
            }
        }

        // 3c. In the car to the docks; the tip-off on the way; delivered once there, slow and with no stars.
        private IEnumerator Drive(bool alreadyTipped)
        {
            TippedOff = alreadyTipped;
            bool copsLostSaid = alreadyTipped, copsSeen = false, entered = false, markerOnCar = false;
            float outOfCar = 0f, atWheel = 0f;
            float startDistance = Mathf.Max(50f, Flat(data.carPosition - data.dropOffPosition));
            carHealth.Invulnerable = false;
            carHealth.OnDamaged += HandleCarDamaged;
            carHealth.OnStageChanged += HandleCarStage;
            carHealth.OnDestroyedWreck += HandleCarWrecked;
            objectiveMarker = ShowMarker(objectiveMarker, data.objectiveMarkerPrefab, car.transform.position);
            objectiveMarker.transform.SetParent(car.transform, true);

            while (failure == null)
            {
                float dt = Time.deltaTime;
                bool inCar = driver.State == VehicleInteractionState.InVehicle && ReferenceEquals(driver.CurrentVehicle, car);
                if (!entered)
                {
                    MissionHud.SetObjective(data.objectiveGetIn);
                    if (!inCar) KeepWaypoint(car.transform.position);   // he may wander off before he ever gets in
                    if (inCar)
                    {
                        entered = true;
                        objectiveMarker.transform.SetParent(null, true);
                        objectiveMarker = ShowMarker(objectiveMarker, data.objectiveMarkerPrefab, data.dropOffPosition);
                        SetWaypoint(data.dropOffPosition);
                        lastMeter = -2f;
                        UpdateMeter();
                    }
                    yield return null;
                    continue;
                }

                // Out of the car (or off in another one): back in within the time; the marker and the GPS lead to the car meanwhile.
                bool outOnFoot = !inCar && (driver.State == VehicleInteractionState.OnFoot || driver.State == VehicleInteractionState.InVehicle);
                if (inCar || outOnFoot) KeepWaypoint(inCar ? data.dropOffPosition : car.transform.position);
                if (outOnFoot != markerOnCar)
                {
                    markerOnCar = outOnFoot;
                    if (objectiveMarker != null) objectiveMarker.transform.SetParent(null, true);
                    objectiveMarker = ShowMarker(objectiveMarker, data.objectiveMarkerPrefab, outOnFoot ? car.transform.position : data.dropOffPosition);
                    if (outOnFoot && objectiveMarker != null) objectiveMarker.transform.SetParent(car.transform, true);
                }
                if (outOnFoot)
                {
                    // (In another car the time stands still: he may be on his way back to this one.)
                    bool walking = driver.State == VehicleInteractionState.OnFoot;
                    if (walking) outOfCar += dt;
                    int left = Mathf.CeilToInt(data.abandonSeconds - outOfCar);
                    MissionHud.SetWarning(walking ? data.warningGetBackIn + "  " + Mathf.Max(0, left) : data.warningGetBackIn);
                    if (outOfCar > data.abandonSeconds) failure = "You abandoned the car";
                }
                else if (inCar) outOfCar = 0f;

                bool near = Flat(car.transform.position - data.dropOffPosition) <= data.dropOffRadius;
                bool wanted = WantedManager.IsPlayerWanted;
                if (inCar && !wanted) atWheel += dt;
                if (!TippedOff && inCar && !wanted && !near && (Flat(car.transform.position - data.dropOffPosition) < startDistance * (1f - data.tipOffAtShare) || atWheel > data.tipOffMaxSeconds))
                {
                    TipOff();
                    wanted = WantedManager.IsPlayerWanted;
                }
                // "Clean" once the stars the tip-off brought are gone again.
                if (TippedOff && wanted) copsSeen = true;
                if (copsSeen && !copsLostSaid && !wanted)
                {
                    copsLostSaid = true;
                    Bark(data.lostCopsLines);
                }

                MissionHud.SetObjective(wanted ? data.objectiveLoseCops : data.objectiveDrive);
                if (inCar)
                {
                    if (near && wanted) MissionHud.SetWarning(data.warningLoseCopsFirst);
                    else MissionHud.SetWarning(null);
                    if (near && !wanted && car.CurrentSpeed <= MaxDeliverSpeed) break;
                }
                yield return null;
            }
            MissionHud.SetWarning(null);
            if (objectiveMarker != null) objectiveMarker.transform.SetParent(null, true);
            if (failure != null) yield break;
            MissionHud.SetObjective("");
            ClearWaypoint();
            HideMarker(objectiveMarker);
            MissionHud.HideMeter();
            carHealth.Invulnerable = true;
        }

        // Somebody talked: stars, police cars on the road ahead and Ruiz on the phone.
        private void TipOff()
        {
            TippedOff = true;
            WantedManager wanted = WantedManager.Instance;
            if (wanted != null) wanted.SetWanted(Mathf.Max(wanted.Stars, data.tipOffStars), false);
            else Debug.LogWarning($"[{nameof(DeliveryMission)}] No WantedManager in the scene: the tip-off brings no police.", this);
            SpawnAmbush();
            Bark(data.tipOffLines);
        }

        // Police cars put on the route ahead (the dispatcher sends more for the stars on its own).
        private void SpawnAmbush()
        {
            if (data.ambushCars <= 0) return;
            var dispatcher = FindFirstObjectByType<PoliceDispatcher>();
            RoadNetwork roads = RoadNetwork.Instance;
            if (dispatcher == null || roads == null) return;
            route.Clear();
            if (!roads.TryFindRoute(car.transform.position, data.dropOffPosition, route, 4f) || route.Count < 3) return;
            float walked = 0f;
            int i = 1;
            for (; i < route.Count - 1; i++)
            {
                walked += Vector3.Distance(route[i - 1], route[i]);
                if (walked >= data.ambushDistance) break;
            }
            Vector3 ahead = Flat3(route[i] - route[i - 1]);
            if (ahead.sqrMagnitude < 0.01f) ahead = Flat3(route[i] - car.transform.position);
            ahead.Normalize();
            Vector3 left = -Vector3.Cross(Vector3.up, ahead);
            Quaternion towardPlayer = Quaternion.LookRotation(-ahead);
            for (int n = 0; n < data.ambushCars; n++)
            {
                // Side by side across the road (the second on the other lane), a third a little further back.
                Vector3 at = route[i] + left * (n == 1 ? 3.4f : 0f) + ahead * (n == 2 ? 9f : 0f);
                PoliceCarUnit unit = dispatcher.SpawnChaseCarUnit(Ground(at) + Vector3.up * 0.3f, towardPlayer, -ahead * 4f);
                if (unit == null) break;
            }
        }

        // 5. Out of the car; Emelio's men take it.
        private IEnumerator DropOffCutscene()
        {
            PlayerVehicleInteraction.SetExitLock(this, false);
            MissionHud.Fade(1f, 0.5f);
            yield return new WaitForSeconds(0.55f);
            PlaceCar(data.dropOffPosition, data.dropOffYaw);
            Vector3 jasonFeet = Ground(data.dropJasonPosition);
            if (driver.State == VehicleInteractionState.InVehicle)
            {
                driver.ForceExitAt(jasonFeet, Quaternion.Euler(0f, data.dropJasonYaw, 0f));
                float waited = 0f;
                while (driver.State != VehicleInteractionState.OnFoot && waited < 3f) { waited += Time.deltaTime; yield return null; }
            }
            car.SetOccupied(true);
            GamePlayer.Current.Teleport(jasonFeet, data.dropJasonYaw);
            dockManA = SpawnNpc(data.dockManPrefabA, data.dockManAPosition, data.dockManAYaw, "Mission Dock Man A");
            dockManB = SpawnNpc(data.dockManPrefabB, data.dockManBPosition, data.dockManBYaw, "Mission Dock Man B");
            LockPlayer(true);
            Transform jason = driver.transform;
            Transform jasonHead = Head(jason);
            foreach (MissionNpc npc in new[] { dockManA, dockManB })
                if (npc != null) { npc.Play(MissionNpc.IdleState); npc.LookAt(jasonHead); }
            yield return new WaitForSeconds(0.15f);
            Camera cam = shots.Begin();
            MissionHud.SetCutscene(true);
            MissionHud.Fade(0f, 0.5f);
            skipRequested = false;

            yield return PlayDockLines(data.dropOffLines, cam, jason, jasonHead);
            if (!skipRequested && data.trunkLines.Length > 0)
            {
                // Jason walks off; the men open the trunk behind him.
                MissionHud.ClearLine();
                MissionHud.Fade(1f, 0.35f);
                yield return new WaitForSeconds(0.4f);
                GamePlayer.Current.Teleport(Ground(data.dropJasonAwayPosition), data.dropJasonYaw);
                Vector3 trunk = data.dropTrunkLookAt;
                if (dockManA != null) { dockManA.transform.position = Ground(data.dockManATrunkPosition); Face(dockManA.transform, trunk); dockManA.LookAt(null); }
                if (dockManB != null) { dockManB.transform.position = Ground(data.dockManBTrunkPosition); Face(dockManB.transform, trunk); dockManB.LookAt(null); }
                Frame(cam, data.dropTrunkCamera, data.dropTrunkLookAt);
                MissionHud.Fade(0f, 0.35f);
                yield return PlayDockLines(data.trunkLines, cam, null, null);
            }
            StopVoice();
            MissionHud.ClearLine();
            MissionHud.Fade(1f, 0.5f);
            yield return new WaitForSeconds(0.55f);
            // The car is gone with them.
            DestroyCar();
            if (dockManA != null) Destroy(dockManA.gameObject);
            if (dockManB != null) Destroy(dockManB.gameObject);
            dockManA = dockManB = null;
            GamePlayer.Current.Teleport(jasonFeet, data.dropJasonYaw);
            shots.End();
            MissionHud.SetCutscene(false);
            LockPlayer(false);
            yield return new WaitForSeconds(0.2f);
            MissionHud.Fade(0f, 0.7f);
        }

        // Lines at the docks: over Jason's shoulder onto the man who speaks (fixed shot when there is no Jason in it).
        private IEnumerator PlayDockLines(MissionLine[] lines, Camera cam, Transform jason, Transform jasonHead)
        {
            for (int i = 0; i < lines.Length && !skipRequested; i++)
            {
                MissionLine line = lines[i];
                MissionNpc speaker = NpcFor(line.speaker);
                foreach (MissionNpc npc in new[] { dockManA, dockManB })
                    if (npc != null) npc.Play(npc == speaker ? MissionNpc.TalkState : MissionNpc.ListenState);
                if (jason != null)
                {
                    if (speaker != null) MissionShotCamera.FrameOverShoulder(cam, jason, speaker.transform, Head(speaker.transform));
                    else if (dockManA != null) MissionShotCamera.FrameOverShoulder(cam, dockManA.transform, jason, jasonHead);
                }
                yield return ShowLine(line);
            }
        }

        private void Complete()
        {
            MissionHud.SetObjective("");
            MissionHud.HideMeter();
            StoryProgress.CompleteMission(data.missionId);
            var money = MoneyManager.Instance;
            if (money != null) money.Add(data.reward);
            MissionHud.ShowBanner("MISSION PASSED", data.title + "   +$" + data.reward.ToString("N0"), 4.5f);
            Unwatch();
            IsRunning = false;
            CharacterSwitcher.BlockedReason = null;
            runRoutine = StartCoroutine(BossCall());
        }

        // Emelio on the phone; a missed call leaves his words as a message.
        private IEnumerator BossCall()
        {
            yield return new WaitForSeconds(data.passedCallDelay);
            float waited = 0f;
            while ((PhoneUI.Instance == null || PhoneUI.InCall || MissionHud.PoliceHold || !PlayerReady()) && waited < 60f) { waited += 1f; yield return new WaitForSeconds(1f); }
            if (PhoneUI.Instance != null && data.passedCallLines.Length > 0)
            {
                bool over = false, missed = false;
                PhoneUI.Instance.IncomingCall(new PhoneUI.Contact { name = data.bossCallerName }, PhoneLines(data.passedCallLines),
                    () => over = true, Voices(data.passedCallLines), data.ringSeconds, () => missed = true);
                while (!over && !missed) yield return null;
                if (missed) MissionHud.ShowNotification(data.bossCallerName, data.passedCallLines[0].line);
            }
            if (!string.IsNullOrEmpty(data.passedText))
            {
                yield return new WaitForSeconds(4f);
                MissionHud.ShowNotification(data.notificationCaller, data.passedText);
            }
            Cleanup();
            runRoutine = null;
        }

        private IEnumerator Fail()
        {
            string reason = failure;
            OnMissionFailed?.Invoke(this, reason);
            shots.End();
            StopBark();
            LockPlayer(false);
            ClearWaypoint();
            PlayerVehicleInteraction.SetExitLock(this, false);
            MissionHud.ClearLine();
            MissionHud.SetCutscene(false);
            MissionHud.SetWarning(null);
            MissionHud.SetObjective("");
            MissionHud.HideMeter();
            MissionHud.Fade(0f, 0.3f);
            MissionHud.ShowBanner("MISSION FAILED", reason, 4f);
            // The tip-off was the mission's: a retry starts clean.
            if (TippedOff && WantedManager.Instance != null && !WantedManager.Instance.IsBustInProgress) WantedManager.Instance.ClearWanted();
            yield return new WaitForSeconds(4.5f);
            // Dead: the hospital brings him back first (HospitalRespawn); busted: the police release him. The retry waits for him.
            float waited = 0f;
            while (!PlayerReady() && waited < 60f) { waited += Time.deltaTime; yield return null; }
            Cleanup();
            yield return new WaitForSeconds(1f);
            Begin((Checkpoint)StoryProgress.GetMissionCheckpoint(data.missionId));
        }

        // ------------------------------------------------------------------ failure sources

        private void Watch()
        {
            Unwatch();
            if (playerManager != null) playerManager.OnStateChanged += HandlePlayerState;
            WantedManager.OnBusted += HandleBusted;
        }

        private void Unwatch()
        {
            if (playerManager != null) playerManager.OnStateChanged -= HandlePlayerState;
            WantedManager.OnBusted -= HandleBusted;
        }

        private void HandlePlayerState(PlayerState state)
        {
            if (state == PlayerState.Dead && IsRunning && failure == null) failure = "You died";
        }

        private void HandleBusted()
        {
            if (IsRunning && failure == null) failure = "You were busted";
        }

        private void HandleCarDamaged(float amount, Transform from) => UpdateMeter();

        private void HandleCarStage(VehicleDamageStage stage)
        {
            if (stage >= VehicleDamageStage.Burning && IsRunning && failure == null) failure = "The car is wrecked";
        }

        private void HandleCarWrecked()
        {
            if (IsRunning && failure == null) failure = "The car was destroyed";
        }

        // The car's health on the mission screen: full down to the point where it catches fire (that fails the mission).
        private void UpdateMeter()
        {
            if (carHealth == null) return;
            float fire = carHealth.Settings != null ? carHealth.Settings.fireAtHealth : 0f;
            float value = Mathf.InverseLerp(fire, 1f, carHealth.CurrentHealth / Mathf.Max(1f, carHealth.MaxHealth));
            if (Mathf.Abs(value - lastMeter) < 0.005f) return;
            lastMeter = value;
            MissionHud.SetMeter(data.meterLabel, value);
        }

        // ------------------------------------------------------------------ lines

        // One line on screen (and its voice, if recorded) for its time; a tap moves on (not in the first moment).
        private IEnumerator ShowLine(MissionLine line)
        {
            MissionHud.ShowLine(line.speaker, line.line);
            PlayVoice(line);
            advanceRequested = false;
            for (float t = 0f; t < line.Duration && !skipRequested; t += Time.deltaTime)
            {
                if (advanceRequested && t > 0.4f) break;
                advanceRequested = false;
                yield return null;
            }
        }

        // Lines over the driving (the phone on speaker): one after the other, play goes on.
        private void Bark(MissionLine[] lines)
        {
            StopBark();
            if (lines != null && lines.Length > 0) barkRoutine = StartCoroutine(BarkRoutine(lines));
        }

        private IEnumerator BarkRoutine(MissionLine[] lines)
        {
            foreach (MissionLine line in lines)
            {
                MissionHud.ShowLine(line.speaker, line.line);
                PlayVoice(line);
                yield return new WaitForSeconds(line.Duration);
            }
            MissionHud.ClearLine();
            barkRoutine = null;
        }

        private void StopBark()
        {
            if (barkRoutine == null) return;
            StopCoroutine(barkRoutine);
            barkRoutine = null;
            StopVoice();
            MissionHud.ClearLine();
        }

        private void PlayVoice(MissionLine line)
        {
            if (voiceSource == null) return;
            voiceSource.Stop();
            if (line.voice == null) return;
            voiceSource.clip = line.voice;
            voiceSource.Play();
        }

        private void StopVoice()
        {
            if (voiceSource != null) voiceSource.Stop();
        }

        // The phone's format: "NAME:  line".
        private static string[] PhoneLines(MissionLine[] lines)
        {
            var result = new string[lines.Length];
            for (int i = 0; i < lines.Length; i++) result[i] = lines[i].speaker.ToUpperInvariant() + ":  " + lines[i].line;
            return result;
        }

        private static AudioClip[] Voices(MissionLine[] lines)
        {
            var result = new AudioClip[lines.Length];
            bool any = false;
            for (int i = 0; i < lines.Length; i++) { result[i] = lines[i].voice; any |= result[i] != null; }
            return any ? result : null;
        }

        private MissionNpc NpcFor(string speaker)
        {
            if (string.IsNullOrEmpty(speaker)) return null;
            switch (speaker.ToUpperInvariant())
            {
                case "EMELIO": case "DON EMELIO": return emelio;
                case "DEX": return dex;
                case "RUIZ": return ruiz;
                case "MARCO": return dockManA;
                case "TITO": return dockManB;
                default: return null;
            }
        }

        // ------------------------------------------------------------------ spawning

        private void SpawnMeeting()
        {
            if (emelio == null) emelio = SpawnNpc(data.emelioPrefab, data.emelioPosition, data.emelioYaw, "Mission Don Emelio");
            if (dex == null) dex = SpawnNpc(data.dexPrefab, data.dexPosition, data.dexYaw, "Mission Dex");
            if (ruiz == null) ruiz = SpawnNpc(data.ruizPrefab, data.ruizPosition, data.ruizYaw, "Mission Contact (Ruiz)");
            foreach (MissionNpc npc in new[] { emelio, dex, ruiz }) if (npc != null) npc.Play(MissionNpc.IdleState);
        }

        private static MissionNpc SpawnNpc(MissionNpc prefab, Vector3 position, float yaw, string label)
        {
            if (prefab == null) return null;
            MissionNpc npc = Instantiate(prefab, Ground(position), Quaternion.Euler(0f, yaw, 0f));
            npc.name = label;
            return npc;
        }

        private void SpawnCar(Vector3 position, float yaw)
        {
            if (car == null)
            {
                if (data.carPrefab == null) return;
                ClearTraffic(position);
                carObject = Instantiate(data.carPrefab, Ground(position) + Vector3.up * 0.15f, Quaternion.Euler(0f, yaw, 0f));
                carObject.name = "Don Emelio's Car";
                car = carObject.GetComponent<RCCVehicleAdapter>();
                carHealth = carObject.GetComponent<VehicleHealth>();
                if (car == null || carHealth == null)
                {
                    Debug.LogError($"[{nameof(DeliveryMission)}] The car prefab needs RCCVehicleAdapter and VehicleHealth.", this);
                    Destroy(carObject);
                    car = null;
                    carHealth = null;
                    return;
                }
                var paint = carObject.GetComponent<VehiclePaintVariants>();
                if (paint != null && data.carColourIndex >= 0) paint.ApplyVariant(data.carColourIndex);
                carHealth.Invulnerable = true;
            }
            PlaceCar(position, yaw);
        }

        private void PlaceCar(Vector3 position, float yaw)
        {
            if (car == null) return;
            ClearTraffic(position);
            Vector3 at = Ground(position) + Vector3.up * 0.15f;
            Quaternion rotation = Quaternion.Euler(0f, yaw, 0f);
            var body = car.GetComponent<Rigidbody>();
            car.transform.SetPositionAndRotation(at, rotation);
            if (body != null)
            {
                body.position = at;
                body.rotation = rotation;
                if (!body.isKinematic) { body.linearVelocity = Vector3.zero; body.angularVelocity = Vector3.zero; }
            }
        }

        // Once it has dropped onto its wheels: held (meeting, reserved) or put to sleep (waiting for Jason, not yet taken).
        private IEnumerator SettleCar(bool reserved)
        {
            RCCVehicleAdapter settling = car;
            yield return new WaitForSeconds(1.5f);
            if (settling == null || settling != car) yield break;
            if (reserved) { if (car.IsOccupied && !IsRunning) HoldCar(true); }
            else if (!car.IsOccupied) car.SetDormant(true);
        }

        // Through the meeting the reserved car (occupied, so it cannot sleep) is held in place by its rigidbody.
        private void HoldCar(bool hold)
        {
            if (car == null) return;
            var body = car.GetComponent<Rigidbody>();
            if (body == null || body.isKinematic == hold) return;
            if (hold) { body.linearVelocity = Vector3.zero; body.angularVelocity = Vector3.zero; }
            body.isKinematic = hold;
            // RCC's steer helper sets the velocity every physics step, which a kinematic body does not take.
            var controller = car.GetComponent<RCC_CarControllerV3>();
            if (controller != null) controller.enabled = !hold;
            if (!hold) body.WakeUp();
        }

        // The car is put on a live kerb lane: a traffic car or bike already there overlapped it and shoved it up onto the
        // pavement (seen at the club, 13 m down the road by the end of the meeting). Those go back to the iTS pool first.
        private static void ClearTraffic(Vector3 around, float radius = 8f)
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

        private void DestroyCar()
        {
            if (carHealth != null)
            {
                carHealth.OnDamaged -= HandleCarDamaged;
                carHealth.OnStageChanged -= HandleCarStage;
                carHealth.OnDestroyedWreck -= HandleCarWrecked;
            }
            if (!closing && car != null && driver != null && driver.State == VehicleInteractionState.InVehicle && ReferenceEquals(driver.CurrentVehicle, car))
            {
                Transform exit = car.GetExitPoint();
                driver.ForceExitAt(exit.position, exit.rotation);
            }
            if (objectiveMarker != null && carObject != null && objectiveMarker.transform.IsChildOf(carObject.transform)) objectiveMarker.transform.SetParent(null, true);
            if (carObject != null) Destroy(carObject);
            carObject = null;
            car = null;
            carHealth = null;
        }

        private IEnumerator RemoveWhenAway(GameObject go)
        {
            var wait = new WaitForSeconds(2f);
            while (go != null && driver != null && Flat(driver.transform.position - go.transform.position) < 60f) yield return wait;
            if (go != null) Destroy(go);
        }

        // ------------------------------------------------------------------ helpers

        private void Cleanup()
        {
            StopBark();
            shots.End();
            ClearWaypoint();
            PlayerVehicleInteraction.SetExitLock(this, false);
            DestroyCar();
            foreach (MissionNpc npc in new[] { emelio, dex, ruiz, dockManA, dockManB }) if (npc != null) Destroy(npc.gameObject);
            emelio = dex = ruiz = dockManA = dockManB = null;
            if (meetingMarker != null) Destroy(meetingMarker);
            if (objectiveMarker != null) Destroy(objectiveMarker);
            meetingMarker = objectiveMarker = null;
            if (IsRunning)
            {
                MissionHud.ClearLine();
                MissionHud.SetCutscene(false);
                MissionHud.SetWarning(null);
                MissionHud.SetObjective("");
                MissionHud.HideMeter();
                CharacterSwitcher.BlockedReason = null;
            }
            if (!closing && inputLocked) LockPlayer(false);
            Unwatch();
            IsRunning = false;
        }

        private void LockPlayer(bool locked)
        {
            inputLocked = locked;
            if (playerManager == null) return;
            playerManager.SetInputLocked(locked);
            if (playerManager.Combat != null) playerManager.Combat.SetCombatInputLocked(locked);
        }

        private void SetWaypoint(Vector3 point)
        {
            // Pinned: the GPS neither snaps it to the road nor clears it with "You have reached your destination" on arrival
            // (that popped up over the meeting cutscene, and at the docks while the stars were still on).
            if (WaypointSystem.Instance == null) return;
            WaypointSystem.Instance.Pin(point);
            waypointSet = true;
        }

        // SetWaypoint for every frame: again only when the place has changed or moved.
        private void KeepWaypoint(Vector3 point)
        {
            if (WaypointSystem.Instance == null) return;
            WaypointSystem.Instance.KeepPinned(point);
            waypointSet = true;
        }

        private void ClearWaypoint()
        {
            if (waypointSet && WaypointSystem.Instance != null) WaypointSystem.Instance.Unpin();
            waypointSet = false;
        }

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
            bool watching = IsRunning && playerManager != null;
            if (watching) playerManager.OnStateChanged -= HandlePlayerState;
            driver = t.GetComponent<PlayerVehicleInteraction>();
            playerManager = t.GetComponent<PlayerManager>();
            playerAnimator = t.GetComponentInChildren<Animator>();
            if (watching && playerManager != null) playerManager.OnStateChanged += HandlePlayerState;
            return driver != null && playerManager != null;
        }

        private Transform Head(Transform character)
        {
            Animator animator = driver != null && character == driver.transform ? playerAnimator : character.GetComponentInChildren<Animator>();
            Transform head = animator != null && animator.isHuman ? animator.GetBoneTransform(HumanBodyBones.Head) : null;
            return head != null ? head : character;
        }

        private static void Frame(Camera cam, Vector3 position, Vector3 lookAt)
        {
            if (cam == null) return;
            cam.transform.SetPositionAndRotation(position, Quaternion.LookRotation(lookAt - position));
        }

        private static void Face(Transform who, Vector3 point)
        {
            Vector3 d = Flat3(point - who.position);
            if (d.sqrMagnitude > 0.01f) who.rotation = Quaternion.LookRotation(d);
        }

        private static GameObject ShowMarker(GameObject existing, GameObject prefab, Vector3 position)
        {
            if (prefab == null) return existing;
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

        // Feet on the ground under a point (the mission positions are authored at about street level).
        private static Vector3 Ground(Vector3 point)
        {
            const int groundMask = ~((1 << 2) | (1 << 19));   // not Ignore Raycast, not vehicles
            return Physics.Raycast(point + Vector3.up * 3f, Vector3.down, out RaycastHit hit, 10f, groundMask, QueryTriggerInteraction.Ignore) ? hit.point : point;
        }

        private static float Flat(Vector3 v) { v.y = 0f; return v.magnitude; }
        private static Vector3 Flat3(Vector3 v) { v.y = 0f; return v; }

#if UNITY_EDITOR
        public void EditorSetup(DeliveryMissionData missionData) => data = missionData;

        /// <summary>Testing: Jason on foot a short walk from the meeting.</summary>
        public void DebugTeleportNearMeeting()
        {
            if (!FindPlayer() || driver.State != VehicleInteractionState.OnFoot || data == null) return;
            Vector3 toward = Flat3(data.emelioPosition - data.establishingCamera).normalized;
            GamePlayer.Current.Teleport(Ground(data.emelioPosition - toward * 14f), Quaternion.LookRotation(toward).eulerAngles.y);
        }

        /// <summary>Testing: damages the delivery car (share of its max health).</summary>
        public void DebugDamageCar(float share)
        {
            if (carHealth != null) carHealth.ApplyDamage(carHealth.MaxHealth * share, null);
        }
#endif
    }
}
