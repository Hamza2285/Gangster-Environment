using System;
using System.Collections;
using OpenworldCrime.Economy;
using OpenworldCrime.Player;
using OpenworldCrime.Police;
using OpenworldCrime.Racing;
using OpenworldCrime.Shops;
using OpenworldCrime.Vehicles;
using UnityEngine;

namespace OpenworldCrime.Story.Missions
{
    /// <summary>
    /// Chapter 5, "The Showroom" (scene-level mission controller under ///Manager///, not a Singleton). After the delivery
    /// (Chapter 4) is passed, as Jason:
    /// 1. once he is free (no stars, no call, no cutscene, no other job), Don Emelio phones; a notification and the Royal
    ///    Aces marker;
    /// 2. the meeting (letterbox cutscene, SKIP): Emelio gives him a car of his choice, wants it painted and a race won; Dex
    ///    sneers;
    /// 3. the car showroom opens for good (<see cref="ShopStoryLock"/>): pick a car, the Don pays (<see cref="ShowroomDealer"/>);
    /// 4. the paint shop opens (<see cref="PaintSprayShop"/>): drive the new car in and pick a colour, the Don pays again;
    /// 5. the race start: a short cutscene with Dex and the rival, then the street race (<see cref="RaceManager"/>);
    ///    1st place: MISSION PASSED, reward, Emelio calls.
    /// From the showroom on, dying, the new car destroyed or losing the race fail the mission (MISSION FAILED) and a retry
    /// starts at the step's checkpoint; once bought, the car (and its colour) is given back on a retry.
    /// Installed at run time by <see cref="StoryFinaleAddons"/> from a Resources prefab.
    /// </summary>
    [DisallowMultipleComponent]
    public class ShowroomRaceMission : CityStoryMission
    {
        /// <summary>Where a (re)start begins.</summary>
        public enum Checkpoint { Call = 0, Meeting = 1, Showroom = 2, Paint = 3, Race = 4 }

        public const string ResourcePath = "Story/ShowroomRaceMission";
        public const string MissionId = "chapter5_showroom_race";

        [SerializeField] private ShowroomRaceMissionData data;

        public static event Action<ShowroomRaceMission> OnMissionStarted;
        public static event Action<ShowroomRaceMission, string> OnMissionFailed;

        public Checkpoint CurrentCheckpoint { get; private set; }
        /// <summary>The car Jason bought for the Don (null before the showroom).</summary>
        public RCCVehicleAdapter Car => car;

        private const string SwitchBlockedReason = "Finish Don Emelio's job first";

        private GameObject hud;
        private MissionNpc emelio, dex, ruiz, rival;
        private GameObject meetingMarker, objectiveMarker;
        private RCCVehicleAdapter car;
        private VehicleHealth carHealth;
        private Coroutine runRoutine, startRoutine;
        private bool afterMissionJustDone, carBought, carPainted;
        private float lastMeter = -2f;
        // Race result of the current race (set by RaceManager's events).
        private bool raceFinished, raceEnded;
        private int racePosition;

        // ------------------------------------------------------------------ start-up

        private void Start()
        {
            if (data == null)
            {
                Debug.LogError($"[{nameof(ShowroomRaceMission)}] No mission data on '{name}'.", this);
                enabled = false;
                return;
            }
            if (data.hudPrefab != null && FindFirstObjectByType<MissionHudView>(FindObjectsInactive.Include) == null) hud = Instantiate(data.hudPrefab);
            startRoutine = StartCoroutine(WaitForStart());
        }

        protected override void OnEnable()
        {
            base.OnEnable();
            StoryProgress.OnMissionCompleted += HandleStoryMissionCompleted;
            ShowroomDealer.OnCarBought += HandleCarBought;
            PaintSprayShop.OnCarPainted += HandleCarPainted;
        }

        protected override void OnDisable()
        {
            base.OnDisable();
            StoryProgress.OnMissionCompleted -= HandleStoryMissionCompleted;
            ShowroomDealer.OnCarBought -= HandleCarBought;
            PaintSprayShop.OnCarPainted -= HandleCarPainted;
            WatchRace(false);
        }

        private void OnDestroy()
        {
            closing = true;
            Cleanup(true);
            if (hud != null) Destroy(hud);
        }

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

        /// <summary>(Re)starts at a checkpoint (stops what is running first). Testing: Tools > OpenworldCrime > Story > Chapter 5.</summary>
        public void Begin(Checkpoint checkpoint)
        {
            if (startRoutine != null) { StopCoroutine(startRoutine); startRoutine = null; }
            if (runRoutine != null) StopCoroutine(runRoutine);
            Cleanup(false);
            runRoutine = StartCoroutine(Run(checkpoint));
        }

        /// <summary>Stops the mission and removes everything it spawned except the bought car (testing).</summary>
        public void Abort()
        {
            if (startRoutine != null) { StopCoroutine(startRoutine); startRoutine = null; }
            if (runRoutine != null) { StopCoroutine(runRoutine); runRoutine = null; }
            Cleanup(true);
        }

        // ------------------------------------------------------------------ the mission

        private IEnumerator Run(Checkpoint checkpoint)
        {
            while (!PlayerReady()) yield return null;
            failure = null;
            Save(checkpoint);

            if (checkpoint == Checkpoint.Call)
            {
                yield return PhoneCall(data.callerName, data.callLines, afterMissionJustDone ? data.callDelay : Mathf.Min(6f, data.callDelay), data.ringSeconds, data.callRetryDelay);
                checkpoint = Checkpoint.Meeting;
                Save(checkpoint);
            }
            if (checkpoint == Checkpoint.Meeting)
            {
                yield return Meeting();
                checkpoint = Checkpoint.Showroom;
                Save(checkpoint);
            }

            // From here on it is a mission that can fail.
            IsRunning = true;
            CharacterSwitcher.BlockedReason = SwitchBlockedReason;
            Watch();
            OnMissionStarted?.Invoke(this);

            if (checkpoint == Checkpoint.Showroom)
            {
                yield return Showroom();
                if (failure != null) { yield return Fail(); yield break; }
                checkpoint = Checkpoint.Paint;
                Save(checkpoint);
            }
            if (checkpoint == Checkpoint.Paint)
            {
                yield return EnsureCar(data.showroomDoor);
                if (failure != null) { yield return Fail(); yield break; }
                yield return Paint();
                if (failure != null) { yield return Fail(); yield break; }
                checkpoint = Checkpoint.Race;
                Save(checkpoint);
            }
            yield return EnsureCar(data.raceCarPosition);
            if (failure != null) { yield return Fail(); yield break; }
            yield return DriveToRace();
            if (failure != null) { yield return Fail(); yield break; }
            yield return RaceStartCutscene();
            yield return Race();
            if (failure != null) { yield return Fail(); yield break; }
            Complete();
        }

        // 2. The Royal Aces marker; Emelio, Dex and Ruiz on the pavement; the cutscene once Jason walks up.
        private IEnumerator Meeting()
        {
            MissionHud.ShowNotification(data.notificationCaller, data.notificationText);
            if (emelio == null) emelio = SpawnNpc(data.emelioPrefab, data.emelioPosition, data.emelioYaw, "Mission Don Emelio");
            if (dex == null) dex = SpawnNpc(data.dexPrefab, data.dexPosition, data.dexYaw, "Mission Dex");
            if (ruiz == null) ruiz = SpawnNpc(data.ruizPrefab, data.ruizPosition, data.ruizYaw, "Mission Contact (Ruiz)");
            meetingMarker = ShowMarker(meetingMarker, data.meetingMarkerPrefab, data.jasonStandPosition);
            SetWaypoint(data.jasonStandPosition);
            MissionHud.SetObjective(data.objectiveMeeting);
            while (true)
            {
                if (!PlayerReady()) { yield return null; continue; }
                float distance = Flat(driver.transform.position - data.emelioPosition);
                if (distance <= data.meetingRadius && driver.State == VehicleInteractionState.OnFoot) break;
                MissionHud.SetObjective(distance < 12f && driver.State == VehicleInteractionState.InVehicle ? data.objectiveTalk : data.objectiveMeeting);
                Transform look = distance < 14f ? Head(driver.transform) : null;
                foreach (MissionNpc npc in Crew) if (npc != null) npc.LookAt(look);
                yield return null;
            }
            HideMarker(meetingMarker);
            ClearWaypoint();
            MissionHud.SetObjective("");

            Vector3 stand = Ground(data.jasonStandPosition);
            GamePlayer.Current.Teleport(stand, Yaw(stand, data.emelioPosition));
            Camera cam = BeginCutscene();
            Transform jason = driver.transform;
            foreach (MissionNpc npc in Crew) if (npc != null) { npc.Play(MissionNpc.IdleState); npc.LookAt(Head(jason)); }
            if (emelio != null) Face(emelio.transform, stand);
            yield return PlayLines(data.meetingLines, cam, jason, data.establishingCamera, data.establishingLookAt, Crew);
            EndCutscene();
            foreach (MissionNpc npc in Crew) if (npc != null) { npc.Play(MissionNpc.IdleState); npc.LookAt(null); }
            // They stay at the club until Jason has gone.
            if (emelio != null) StartCoroutine(RemoveWhenAway(emelio.gameObject));
            if (dex != null) StartCoroutine(RemoveWhenAway(dex.gameObject));
            if (ruiz != null) StartCoroutine(RemoveWhenAway(ruiz.gameObject));
            emelio = dex = ruiz = null;
            yield return new WaitForSeconds(0.3f);
        }

        private MissionNpc[] Crew => new[] { emelio, dex, ruiz, rival };

        // 3. The showroom opens; the Don pays for one car.
        private IEnumerator Showroom()
        {
            ShopStoryLock.Unlock(ShopStoryLock.Kind.Showroom);
            ShowroomDealer.SetSponsor(data.sponsorName);
            carBought = false;
            objectiveMarker = ShowMarker(objectiveMarker, data.objectiveMarkerPrefab, data.showroomDoor);
            SetWaypoint(data.showroomDoor);
            bool wasInside = false;
            while (failure == null && !carBought)
            {
                ShowroomTravel travel = ShowroomTravel.Instance;
                bool inside = travel != null && travel.Inside;
                if (inside != wasInside)
                {
                    wasInside = inside;
                    MissionHud.SetObjective(inside ? data.objectivePickCar : data.objectiveShowroom);
                    if (inside) { HideMarker(objectiveMarker); ClearWaypoint(); }
                    else { objectiveMarker = ShowMarker(objectiveMarker, data.objectiveMarkerPrefab, data.showroomDoor); SetWaypoint(data.showroomDoor); }
                }
                else if (!inside) MissionHud.SetObjective(data.objectiveShowroom);
                yield return null;
            }
            ShowroomDealer.SetSponsor(null);
            HideMarker(objectiveMarker);
            ClearWaypoint();
            MissionHud.SetObjective("");
            if (failure != null) yield break;
            // Let the delivery finish (blink back, at the wheel) before the next step.
            float waited = 0f;
            while (PlayerVehicle == null && waited < 3f) { waited += Time.deltaTime; yield return null; }
            Bark(data.boughtLines);
        }

        private void HandleCarBought(ShowroomCatalog.Entry entry, int index, RCCVehicleAdapter bought)
        {
            if (CurrentCheckpoint != Checkpoint.Showroom || !IsRunning) return;
            SaveCar(index, -1);
            TakeCar(bought);
            carBought = true;
        }

        // 4. The paint shop: drive in, pick a colour, the Don pays.
        private IEnumerator Paint()
        {
            PaintSprayShop.RefreshAll();
            PaintSprayShop.SetSponsor(data.sponsorName);
            carPainted = false;
            bool markerAtShop = true;
            objectiveMarker = ShowMarker(objectiveMarker, data.objectiveMarkerPrefab, data.paintShopPosition);
            SetWaypoint(data.paintShopPosition);
            float outOfCar = 0f;
            while (failure == null && !carPainted)
            {
                bool inCar = InMissionCar();
                bool atShop = inCar && Flat(car.transform.position - data.paintShopPosition) < 9f;
                MissionHud.SetObjective(!inCar ? data.objectiveBackInCar : atShop ? data.objectivePaintPick : data.objectivePaint);
                MissionHud.SetWarning(!inCar && PlayerVehicle != null ? data.warningOwnCar : null);
                // The marker shows the car while he is out of it.
                if (inCar != markerAtShop)
                {
                    markerAtShop = inCar;
                    objectiveMarker = ShowMarker(objectiveMarker, data.objectiveMarkerPrefab, inCar ? data.paintShopPosition : car.transform.position);
                    if (!inCar) objectiveMarker.transform.SetParent(car.transform, true);
                }
                outOfCar = inCar ? 0f : outOfCar + Time.deltaTime;
                yield return null;
            }
            PaintSprayShop.SetSponsor(null);
            MissionHud.SetWarning(null);
            if (objectiveMarker != null) objectiveMarker.transform.SetParent(null, true);
            HideMarker(objectiveMarker);
            ClearWaypoint();
            MissionHud.SetObjective("");
            if (failure == null) Bark(data.paintedLines);
        }

        private void HandleCarPainted(RCCVehicleAdapter painted, int colour)
        {
            if (CurrentCheckpoint != Checkpoint.Paint || !IsRunning || painted == null || painted != car) return;
            SaveCar(CarIndex, colour);
            carPainted = true;
        }

        // 5a. To the start line in the new car (no stars).
        private IEnumerator DriveToRace()
        {
            objectiveMarker = ShowMarker(objectiveMarker, data.objectiveMarkerPrefab, data.raceCarPosition);
            SetWaypoint(data.raceCarPosition);
            while (failure == null)
            {
                bool inCar = InMissionCar();
                bool wanted = WantedManager.IsPlayerWanted;
                bool near = inCar && Flat(car.transform.position - data.raceCarPosition) <= data.raceArriveRadius;
                MissionHud.SetObjective(!inCar ? data.objectiveBackInCar : data.objectiveRace);
                MissionHud.SetWarning(near && wanted ? data.warningLoseCopsFirst : !inCar && PlayerVehicle != null ? data.warningOwnCar : null);
                if (near && !wanted && car.CurrentSpeed < 8f && !RaceManager.IsRaceActive) break;
                yield return null;
            }
            MissionHud.SetWarning(null);
            HideMarker(objectiveMarker);
            ClearWaypoint();
            MissionHud.SetObjective("");
        }

        // 5b. Dex and the rival at the start line; the Don's money is on Jason.
        private IEnumerator RaceStartCutscene()
        {
            MissionHud.Fade(1f, 0.45f);
            yield return new WaitForSeconds(0.5f);
            ClearTraffic(data.raceCarPosition, 12f);
            PlaceCar(data.raceCarPosition, data.raceCarYaw);
            Vector3 feet = Ground(data.raceJasonPosition);
            yield return GetOutAt(feet, Yaw(feet, data.raceDexPosition));
            dex = SpawnNpc(data.dexPrefab, data.raceDexPosition, data.raceDexYaw, "Mission Dex");
            rival = SpawnNpc(data.rivalPrefab, data.raceRivalPosition, data.raceRivalYaw, "Mission Rival Racer");
            Camera cam = BeginCutscene();
            Transform jason = driver.transform;
            foreach (MissionNpc npc in Crew) if (npc != null) npc.LookAt(Head(jason));
            yield return new WaitForSeconds(0.1f);
            MissionHud.Fade(0f, 0.5f);
            yield return PlayLines(data.raceLines, cam, jason, data.raceEstablishingCamera, data.raceEstablishingLookAt, Crew);
            StopVoice();
            MissionHud.ClearLine();
            MissionHud.Fade(1f, 0.4f);
            yield return new WaitForSeconds(0.45f);
            if (dex != null) Destroy(dex.gameObject);
            if (rival != null) Destroy(rival.gameObject);
            dex = rival = null;
            EndCutscene();
            // Back at the wheel on the start line (RaceManager fades to the grid itself).
            PlaceCar(data.raceCarPosition, data.raceCarYaw);
            yield return new WaitForFixedUpdate();
            if (driver.State == VehicleInteractionState.OnFoot) driver.EnterInstant(car);
            yield return new WaitForSeconds(0.2f);
            MissionHud.Fade(0f, 0.4f);
        }

        // 5c. The race: started from the start line the car stands at; 1st place wins.
        private IEnumerator Race()
        {
            RaceManager races = RaceManager.Instance;
            if (races == null) { FailWith("No race in this city"); yield break; }
            raceFinished = raceEnded = false;
            racePosition = 0;
            WatchRace(true);
            MissionHud.SetObjective(data.objectiveWin);
            // The race manager offers the start once the car is in the start trigger (checked a few times a second).
            float waited = 0f;
            while (races.State == RaceState.Idle && failure == null && waited < 6f)
            {
                if (races.PromptPoint != null && races.PromptPoint.Race != null && races.PromptPoint.Race.RaceId == data.raceId && races.PromptBlockedReason == null)
                    races.RequestStart();
                waited += Time.deltaTime;
                yield return null;
            }
            if (races.State == RaceState.Idle && failure == null)
            {
                WatchRace(false);
                Debug.LogWarning($"[{nameof(ShowroomRaceMission)}] The race '{data.raceId}' did not start (prompt: {(races.PromptPoint != null ? races.PromptPoint.name : "none")}, blocked: {races.PromptBlockedReason}).", this);
                FailWith("The race did not start");
                yield break;
            }
            while (failure == null && !raceEnded && !raceFinished) yield return null;
            if (raceFinished)
            {
                // The results stay up a moment, then the mission carries on.
                float shown = 0f;
                while (shown < data.resultsSeconds && races.State == RaceState.Results) { shown += Time.deltaTime; yield return null; }
                if (races.State == RaceState.Results) races.CloseResults();
            }
            WatchRace(false);
            MissionHud.SetObjective("");
            if (failure != null) yield break;
            if (!raceFinished || racePosition != 1) failure = "You lost the race";
        }

        private void WatchRace(bool on)
        {
            RaceManager races = RaceManager.Instance;
            if (races == null) return;
            races.OnFinished -= HandleRaceFinished;
            races.OnStateChanged -= HandleRaceState;
            if (!on) return;
            races.OnFinished += HandleRaceFinished;
            races.OnStateChanged += HandleRaceState;
        }

        private void HandleRaceFinished(RaceResult result)
        {
            if (result.race == null || result.race.RaceId != data.raceId) return;
            raceFinished = true;
            racePosition = result.position;
        }

        private void HandleRaceState(RaceState state)
        {
            // Back to idle without a finish: the race failed (wrecked, left the car, abandoned...).
            if (state == RaceState.Idle) raceEnded = true;
        }

        private void Complete()
        {
            ClearHud();
            StoryProgress.CompleteMission(data.missionId);
            PaintSprayShop.RefreshAll();
            MoneyManager money = MoneyManager.Instance;
            if (money != null) money.Add(data.reward);
            MissionHud.ShowBanner("MISSION PASSED", data.title + "   +$" + data.reward.ToString("N0"), 4.5f);
            Unwatch();
            IsRunning = false;
            CharacterSwitcher.BlockedReason = null;
            ReleaseCar();
            runRoutine = StartCoroutine(AfterPassed());
        }

        private IEnumerator AfterPassed()
        {
            yield return CallOnce(data.bossCallerName, data.passedCallLines, data.passedCallDelay, data.ringSeconds);
            if (!string.IsNullOrEmpty(data.passedText))
            {
                yield return new WaitForSeconds(4f);
                MissionHud.ShowNotification(data.notificationCaller, data.passedText);
            }
            Cleanup(true);
            runRoutine = null;
        }

        private IEnumerator Fail()
        {
            string reason = failure;
            OnMissionFailed?.Invoke(this, reason);
            WatchRace(false);
            ShowroomDealer.SetSponsor(null);
            PaintSprayShop.SetSponsor(null);
            shots.End();
            LockPlayer(false);
            ClearWaypoint();
            ClearHud();
            MissionHud.Fade(0f, 0.3f);
            MissionHud.ShowBanner("MISSION FAILED", reason, 4f);
            RaceManager races = RaceManager.Instance;
            if (races != null && (races.State == RaceState.Countdown || races.State == RaceState.Racing)) races.RequestQuit();
            yield return new WaitForSeconds(4.5f);
            // Dead: the hospital brings him back first; busted: the police release him. The retry waits for him.
            float waited = 0f;
            while (!PlayerReady() && waited < 60f) { waited += Time.deltaTime; yield return null; }
            yield return new WaitForSeconds(1f);
            Begin((Checkpoint)StoryProgress.GetMissionCheckpoint(data.missionId));
        }

        // ------------------------------------------------------------------ the car

        private bool InMissionCar() => car != null && driver != null && driver.State == VehicleInteractionState.InVehicle && ReferenceEquals(driver.CurrentVehicle, car);

        private int CarIndex => (StoryProgress.GetMissionFlags(data.missionId) & 0xFF) - 1;
        private int CarColour => ((StoryProgress.GetMissionFlags(data.missionId) >> 8) & 0xFF) - 1;

        private void SaveCar(int index, int colour)
        {
            StoryProgress.SetMissionFlags(data.missionId, (index + 1) | ((colour + 1) << 8));
        }

        private void TakeCar(RCCVehicleAdapter bought)
        {
            if (car == bought) return;
            ReleaseCar();
            car = bought;
            carHealth = car != null ? car.GetComponent<VehicleHealth>() : null;
            if (carHealth == null) return;
            carHealth.OnDamaged += HandleCarDamaged;
            carHealth.OnStageChanged += HandleCarStage;
            carHealth.OnDestroyedWreck += HandleCarWrecked;
            lastMeter = -2f;
            UpdateMeter();
        }

        // The mission lets go of the car (it stays in the city as Jason's).
        private void ReleaseCar()
        {
            if (carHealth != null)
            {
                carHealth.OnDamaged -= HandleCarDamaged;
                carHealth.OnStageChanged -= HandleCarStage;
                carHealth.OnDestroyedWreck -= HandleCarWrecked;
            }
            if (objectiveMarker != null && car != null && objectiveMarker.transform.IsChildOf(car.transform)) objectiveMarker.transform.SetParent(null, true);
            car = null;
            carHealth = null;
            MissionHud.HideMeter();
        }

        // A retry from the paint shop or the race: the bought car (in its colour) is at hand, Jason at its wheel.
        private IEnumerator EnsureCar(Vector3 near)
        {
            if (car != null && !car.IsWrecked)
            {
                if (car != null && carHealth != null && carHealth.Invulnerable) carHealth.Invulnerable = false;
                if (Flat(car.transform.position - driver.transform.position) < 40f) yield break;
            }
            ShowroomCatalog.Entry entry = data.catalog != null ? data.catalog.Get(CarIndex) : null;
            if (entry == null && (car == null || car.IsWrecked)) { failure = "No car was bought"; yield break; }
            MissionHud.Fade(1f, 0.45f);
            yield return new WaitForSeconds(0.5f);
            ShowroomDealer.KerbSpot(near, out Vector3 at, out float yaw);
            if (car == null || car.IsWrecked)
            {
                if (car != null) { RCCVehicleAdapter old = car; ReleaseCar(); Destroy(old.gameObject); }
                ClearTraffic(at, 9f);
                TakeCar(ShowroomDealer.SpawnCar(entry, at, yaw));
                var paint = car != null ? car.GetComponent<VehiclePaintVariants>() : null;
                if (paint != null && CarColour >= 0) paint.ApplyVariant(CarColour);
            }
            else
            {
                ClearTraffic(at, 9f);
                PlaceCar(at, yaw);
            }
            if (car == null) { failure = "No car was bought"; yield break; }
            if (driver.State == VehicleInteractionState.InVehicle && !ReferenceEquals(driver.CurrentVehicle, car))
            {
                Transform exit = driver.CurrentVehicle.GetExitPoint();
                driver.ForceExitAt(exit.position, exit.rotation);
                float waited = 0f;
                while (driver.State != VehicleInteractionState.OnFoot && waited < 3f) { waited += Time.deltaTime; yield return null; }
            }
            if (driver.State == VehicleInteractionState.OnFoot)
            {
                GamePlayer.Current.Teleport(Ground(car.transform.position - car.transform.right * 2.4f), car.transform.eulerAngles.y);
                yield return new WaitForFixedUpdate();
                driver.EnterInstant(car);
            }
            yield return new WaitForSeconds(0.3f);
            MissionHud.Fade(0f, 0.6f);
        }

        private void PlaceCar(Vector3 position, float yaw)
        {
            if (car == null) return;
            Vector3 at = Ground(position) + Vector3.up * 0.15f;
            Quaternion rotation = Quaternion.Euler(0f, yaw, 0f);
            var body = car.GetComponent<Rigidbody>();
            car.transform.SetPositionAndRotation(at, rotation);
            if (body == null) return;
            body.position = at;
            body.rotation = rotation;
            if (!body.isKinematic) { body.linearVelocity = Vector3.zero; body.angularVelocity = Vector3.zero; }
        }

        private void HandleCarDamaged(float amount, Transform from) => UpdateMeter();

        private void HandleCarStage(VehicleDamageStage stage)
        {
            if (stage >= VehicleDamageStage.Burning) FailWith("Your new car is wrecked");
        }

        private void HandleCarWrecked() => FailWith("Your new car was destroyed");

        // The car's health on the mission screen: full down to the point where it catches fire.
        private void UpdateMeter()
        {
            if (carHealth == null || !IsRunning) return;
            float fire = carHealth.Settings != null ? carHealth.Settings.fireAtHealth : 0f;
            float value = Mathf.InverseLerp(fire, 1f, carHealth.CurrentHealth / Mathf.Max(1f, carHealth.MaxHealth));
            if (Mathf.Abs(value - lastMeter) < 0.005f) return;
            lastMeter = value;
            MissionHud.SetMeter(data.meterLabel, value);
        }

        // ------------------------------------------------------------------ lines

        // Line 0 on the wide shot, then over Jason's shoulder onto whoever speaks (onto Jason over the first NPC's when he speaks).
        private IEnumerator PlayLines(MissionLine[] lines, Camera cam, Transform jason, Vector3 wideCamera, Vector3 wideLookAt, MissionNpc[] cast)
        {
            Transform jasonHead = Head(jason);
            MissionNpc anchor = null;
            foreach (MissionNpc npc in cast) if (npc != null) { anchor = npc; break; }
            for (int i = 0; i < lines.Length && !skipRequested; i++)
            {
                MissionLine line = lines[i];
                MissionNpc speaker = NpcFor(line.speaker);
                foreach (MissionNpc npc in cast) if (npc != null) npc.Play(npc == speaker ? MissionNpc.TalkState : MissionNpc.ListenState);
                if (i == 0) Frame(cam, wideCamera, wideLookAt);
                else if (speaker != null) MissionShotCamera.FrameOverShoulder(cam, jason, speaker.transform, Head(speaker.transform));
                else if (anchor != null) MissionShotCamera.FrameOverShoulder(cam, anchor.transform, jason, jasonHead);
                yield return ShowLine(line);
            }
        }

        private MissionNpc NpcFor(string speaker)
        {
            if (string.IsNullOrEmpty(speaker)) return null;
            switch (speaker.ToUpperInvariant())
            {
                case "EMELIO": case "DON EMELIO": return emelio;
                case "DEX": return dex;
                case "RUIZ": return ruiz;
                case "VINNIE": return rival;
                default: return null;
            }
        }

        private IEnumerator RemoveWhenAway(GameObject go)
        {
            var wait = new WaitForSeconds(2f);
            while (go != null && driver != null && Flat(driver.transform.position - go.transform.position) < 60f) yield return wait;
            if (go != null) Destroy(go);
        }

        // ------------------------------------------------------------------ helpers

        private void Cleanup(bool releaseCar)
        {
            ReleaseCommon();
            WatchRace(false);
            ShowroomDealer.SetSponsor(null);
            PaintSprayShop.SetSponsor(null);
            foreach (MissionNpc npc in new[] { emelio, dex, ruiz, rival }) if (npc != null) Destroy(npc.gameObject);
            emelio = dex = ruiz = rival = null;
            if (objectiveMarker != null) objectiveMarker.transform.SetParent(null, true);
            if (meetingMarker != null) Destroy(meetingMarker);
            if (objectiveMarker != null) Destroy(objectiveMarker);
            meetingMarker = objectiveMarker = null;
            if (IsRunning)
            {
                ClearHud();
                CharacterSwitcher.BlockedReason = null;
            }
            if (releaseCar) ReleaseCar();
            IsRunning = false;
        }

        private void Save(Checkpoint checkpoint)
        {
            CurrentCheckpoint = checkpoint;
            StoryProgress.SetMissionCheckpoint(data.missionId, (int)checkpoint);
            PaintSprayShop.RefreshAll();
        }

#if UNITY_EDITOR
        public void EditorSetup(ShowroomRaceMissionData missionData) => data = missionData;

        /// <summary>Testing: Jason on foot a short walk from the meeting.</summary>
        public void DebugTeleportNearMeeting()
        {
            if (!FindPlayer() || driver.State != VehicleInteractionState.OnFoot || data == null) return;
            Vector3 toward = Flat3(data.emelioPosition - data.establishingCamera).normalized;
            GamePlayer.Current.Teleport(Ground(data.emelioPosition - toward * 14f), Quaternion.LookRotation(toward).eulerAngles.y);
        }

        /// <summary>Testing: a car "bought" (the given catalog entry, its display colour) for the paint / race skips.</summary>
        public void DebugGiveCar(int catalogIndex)
        {
            if (data == null || data.catalog == null) return;
            ShowroomCatalog.Entry entry = data.catalog.Get(catalogIndex);
            if (entry == null) return;
            SaveCar(catalogIndex, entry.colourIndex);
        }

        /// <summary>Testing: the car at the start line, then the race is lost on purpose (quit) to see the fail / retry.</summary>
        public void DebugQuitRace()
        {
            RaceManager races = RaceManager.Instance;
            if (races != null) races.RequestQuit();
        }

        public ShowroomRaceMissionData Data => data;
#endif
    }
}
