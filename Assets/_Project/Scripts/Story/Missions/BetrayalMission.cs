using System;
using System.Collections;
using System.Collections.Generic;
using OpenworldCrime.Player;
using OpenworldCrime.Police;
using OpenworldCrime.Vehicles;
using UnityEngine;

namespace OpenworldCrime.Story.Missions
{
    /// <summary>
    /// Chapter 6, "The Betrayal", the finale (scene-level mission controller under ///Manager///, not a Singleton). After the
    /// showroom race (Chapter 5) is passed, as Jason:
    /// 1. once he is free, Don Emelio phones: the rat who sold him out (Lucas Ferro) is leaving by jet. A jeep waits at the
    ///    airport gate;
    /// 2. in the jeep the jet starts to taxi and roll (<see cref="RunawayPlane"/>); ram it before it lifts off;
    /// 3. cutscene at the crippled, smoking jet: Ferro crawls out and talks (the Don's cocaine is in a helicopter at the
    ///    port), Jason knocks him out; Emelio on the phone wants the helicopter on the tower's roof;
    /// 4. the helicopter at the port is guarded by the police: stars, officers on foot and cars; fight in and take off;
    /// 5. fly to the rooftop helipad and land slow and level;
    /// 6. cutscene: Emelio and Dex take the helicopter; from the air Emelio says the building blows in twenty seconds;
    /// 7. grab the parachute on the roof, jump, land safely while the roof goes up: MISSION PASSED and the final caption.
    /// Fails (MISSION FAILED, retry at the step): dying, getting busted, the jet getting away, the jeep or the helicopter
    /// destroyed, still on the roof when it blows. Installed at run time by <see cref="StoryFinaleAddons"/>.
    /// </summary>
    [DisallowMultipleComponent]
    public class BetrayalMission : CityStoryMission
    {
        /// <summary>Where a (re)start begins.</summary>
        public enum Checkpoint { Call = 0, Airport = 1, Reveal = 2, Port = 3, Flight = 4, Rooftop = 5 }

        public const string ResourcePath = "Story/BetrayalMission";
        public const string MissionId = "chapter6_betrayal";

        [SerializeField] private BetrayalMissionData data;

        public static event Action<BetrayalMission> OnMissionStarted;
        public static event Action<BetrayalMission, string> OnMissionFailed;

        public Checkpoint CurrentCheckpoint { get; private set; }

        private const string SwitchBlockedReason = "Finish Don Emelio's job first";

        private GameObject hud;
        private MissionNpc emelio, dex, rat;
        private GameObject objectiveMarker, parachutePickup;
        private RCCVehicleAdapter jeep;
        private VehicleHealth jeepHealth;
        private RunawayPlane jet;
        private GameObject heliObject;
        private HelicopterController heli;
        private VehicleHealth heliHealth;
        private ScriptedAircraft escapeHeli;
        private GameObject sceneHeli;
        private bool sceneHeliWasActive;
        private Coroutine runRoutine, startRoutine, escapeRoutine;
        private bool afterMissionJustDone, alarmRaised, exploded;
        private readonly List<GameObject> effects = new List<GameObject>();

        // ------------------------------------------------------------------ start-up

        private void Start()
        {
            if (data == null)
            {
                Debug.LogError($"[{nameof(BetrayalMission)}] No mission data on '{name}'.", this);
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
        }

        protected override void OnDisable()
        {
            base.OnDisable();
            StoryProgress.OnMissionCompleted -= HandleStoryMissionCompleted;
        }

        private void OnDestroy()
        {
            closing = true;
            Cleanup();
            ClearEffects();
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

        /// <summary>(Re)starts at a checkpoint (stops what is running first). Testing: Tools > OpenworldCrime > Story > Chapter 6.</summary>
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
            ClearEffects();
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
                MissionHud.ShowNotification(data.notificationCaller, data.notificationText);
                checkpoint = Checkpoint.Airport;
                Save(checkpoint);
            }

            IsRunning = true;
            CharacterSwitcher.BlockedReason = SwitchBlockedReason;
            Watch();
            OnMissionStarted?.Invoke(this);

            if (checkpoint == Checkpoint.Airport)
            {
                yield return Airport();
                if (failure != null) { yield return Fail(); yield break; }
                checkpoint = Checkpoint.Reveal;
                Save(checkpoint);
            }
            if (checkpoint == Checkpoint.Reveal)
            {
                yield return Reveal();
                checkpoint = Checkpoint.Port;
                Save(checkpoint);
            }
            if (checkpoint == Checkpoint.Port)
            {
                yield return Port();
                if (failure != null) { yield return Fail(); yield break; }
                checkpoint = Checkpoint.Flight;
                Save(checkpoint);
            }
            if (checkpoint == Checkpoint.Flight)
            {
                yield return Flight();
                if (failure != null) { yield return Fail(); yield break; }
                yield return BetrayalCutscene();
                checkpoint = Checkpoint.Rooftop;
                Save(checkpoint);
            }
            yield return Escape();
            if (failure != null) { yield return Fail(); yield break; }
            yield return Ending();
            Complete();
        }

        // ------------------------------------------------------------------ 2. airport

        private IEnumerator Airport()
        {
            SpawnJeep();
            SpawnJet();
            if (jeep == null || jet == null) { FailWith("Mission set-up is missing the jeep or the jet"); yield break; }
            objectiveMarker = ShowMarker(objectiveMarker, data.objectiveMarkerPrefab, jeep.transform.position);
            objectiveMarker.transform.SetParent(jeep.transform, true);
            SetWaypoint(data.jeepPosition);
            bool jetMoving = false, inJeepOnce = false;
            float sinceEntered = 0f;
            while (failure == null)
            {
                bool inJeep = InVehicle(jeep);
                if (inJeep && !inJeepOnce)
                {
                    inJeepOnce = true;
                    ClearWaypoint();
                    Bark(data.airportLines);
                    MoveMarkerTo(jet.transform);
                }
                if (inJeepOnce && !jetMoving)
                {
                    sinceEntered += Time.deltaTime;
                    if (sinceEntered >= data.jetStartDelay) { jetMoving = true; jet.Begin(data.taxiPath, data.runwayEnd); }
                }
                if (inJeepOnce && !inJeep && driver.State == VehicleInteractionState.OnFoot) MoveMarkerTo(jeep.transform);
                else if (inJeepOnce && inJeep && objectiveMarker != null && objectiveMarker.transform.parent != jet.transform) MoveMarkerTo(jet.transform);
                MissionHud.SetObjective(!inJeepOnce ? data.objectiveJeep : inJeep ? data.objectiveRam : data.objectiveBackInJeep);
                if (jetMoving) MissionHud.SetMeter(data.meterJet, Mathf.Clamp01(jet.Speed / jet.LiftOffSpeed));
                if (jet.State == RunawayPlane.PlaneState.Stopping || jet.State == RunawayPlane.PlaneState.Stopped) break;
                if (jet.State == RunawayPlane.PlaneState.Airborne && jet.Height > data.escapedHeight) FailWith("Ferro got away");
                yield return null;
            }
            MissionHud.HideMeter();
            if (objectiveMarker != null) objectiveMarker.transform.SetParent(null, true);
            HideMarker(objectiveMarker);
            ClearWaypoint();
            MissionHud.SetObjective("");
            if (failure != null) yield break;
            StopBark();
            // It grinds to a halt (a few seconds at most), then the cutscene.
            float waited = 0f;
            while (jet.State != RunawayPlane.PlaneState.Stopped && waited < 6f && failure == null) { waited += Time.deltaTime; yield return null; }
        }

        private void MoveMarkerTo(Transform target)
        {
            if (objectiveMarker == null || target == null) return;
            objectiveMarker = ShowMarker(objectiveMarker, data.objectiveMarkerPrefab, target.position);
            objectiveMarker.transform.SetParent(target, true);
        }

        private void SpawnJeep()
        {
            if (jeep != null || data.jeepPrefab == null) return;
            ClearTraffic(data.jeepPosition, 10f);
            GameObject go = Instantiate(data.jeepPrefab, Ground(data.jeepPosition) + Vector3.up * 0.2f, Quaternion.Euler(0f, data.jeepYaw, 0f));
            go.name = "Mission Jeep";
            jeep = go.GetComponent<RCCVehicleAdapter>();
            jeepHealth = go.GetComponent<VehicleHealth>();
            if (jeep == null) { Destroy(go); return; }
            // A crumpled jeep is no failure; a burnt-out one before the jet is stopped is.
            if (jeepHealth != null) jeepHealth.OnDestroyedWreck += HandleJeepWrecked;
        }

        private void HandleJeepWrecked()
        {
            if (CurrentCheckpoint == Checkpoint.Airport && jet != null && (jet.State == RunawayPlane.PlaneState.Taxiing || jet.State == RunawayPlane.PlaneState.Rolling || jet.State == RunawayPlane.PlaneState.Parked))
                FailWith("The jeep was destroyed");
        }

        private void SpawnJet()
        {
            if (jet != null || data.jetPrefab == null) return;
            jet = Instantiate(data.jetPrefab);
            jet.name = "Ferro's Jet";
            jet.Park(data.jetStartPosition, data.jetStartYaw);
            if (jeep != null) jet.Rammer = jeep.GetComponent<Rigidbody>();
        }

        // ------------------------------------------------------------------ 3. reveal

        private IEnumerator Reveal()
        {
            // A retry from here: the crippled jet where it stopped, Jason by it.
            if (jet == null)
            {
                MissionHud.Fade(1f, 0.4f);
                yield return new WaitForSeconds(0.45f);
                SpawnJet();
                if (jet != null) jet.PlaceCrippled(data.crashedJetPosition, data.crashedJetYaw);
            }
            if (jet == null) yield break;
            Transform j = jet.transform;
            Quaternion flatRot = Quaternion.Euler(0f, j.eulerAngles.y, 0f);
            Vector3 ratAt = Ground(j.position + flatRot * data.ratLocalOffset);
            Vector3 jasonAt = Ground(j.position + flatRot * data.jasonLocalOffset);
            MissionHud.Fade(1f, 0.4f);
            yield return new WaitForSeconds(0.45f);
            yield return GetOutAt(jasonAt, Yaw(jasonAt, ratAt));
            if (jeep != null && Flat(jeep.transform.position - jasonAt) < 3f) jeep.transform.position += (jeep.transform.position - jasonAt).normalized * 3f;
            rat = SpawnNpc(data.ratPrefab, ratAt, Yaw(ratAt, jasonAt), "Mission Rat (Ferro)");
            Camera cam = BeginCutscene();
            Transform jason = driver.transform;
            if (rat != null) { rat.Play(MissionNpc.SitState); rat.LookAt(Head(jason)); }
            Frame(cam, j.position + flatRot * data.revealCameraLocal, j.position + flatRot * data.revealLookAtLocal);
            yield return new WaitForSeconds(0.1f);
            MissionHud.Fade(0f, 0.6f);
            // The wide shot of the wreck first, then he crawls out and gets up.
            if (!skipRequested) yield return new WaitForSeconds(1.6f);
            if (rat != null) rat.Play(MissionNpc.IdleState);
            MissionLine[] lines = data.revealLines;
            for (int i = 0; i < lines.Length && !skipRequested; i++)
            {
                MissionLine line = lines[i];
                bool ratSpeaks = IsSpeaker(line, "FERRO");
                if (rat != null) rat.Play(ratSpeaks ? MissionNpc.TalkState : MissionNpc.ListenState);
                if (rat != null)
                {
                    if (ratSpeaks) MissionShotCamera.FrameOverShoulder(cam, jason, rat.transform, Head(rat.transform));
                    else MissionShotCamera.FrameOverShoulder(cam, rat.transform, jason, Head(jason));
                }
                yield return ShowLine(line);
            }
            // Jason knocks him out cold: the line, then black (no blow on screen).
            skipRequested = false;
            if (rat != null) MissionShotCamera.FrameOverShoulder(cam, rat.transform, jason, Head(jason));
            if (!string.IsNullOrEmpty(data.knockOutLine.line)) yield return ShowLine(data.knockOutLine);
            MissionHud.ClearLine();
            MissionHud.Fade(1f, 0.25f);
            yield return new WaitForSeconds(1.2f);
            if (rat != null) Destroy(rat.gameObject);
            rat = null;
            EndCutscene();
            MissionHud.Fade(0f, 0.8f);
            Bark(data.afterRevealLines);
        }

        // ------------------------------------------------------------------ 4. port

        private IEnumerator Port()
        {
            SpawnHelicopter();
            if (heli == null) { FailWith("Mission set-up is missing the helicopter"); yield break; }
            alarmRaised = false;
            objectiveMarker = ShowMarker(objectiveMarker, data.objectiveMarkerPrefab, heliObject.transform.position);
            objectiveMarker.transform.SetParent(heliObject.transform, true);
            SetWaypoint(data.helicopterPosition);
            while (failure == null)
            {
                bool inHeli = InVehicle(heli);
                float distance = driver != null ? Flat(driver.transform.position - data.helicopterPosition) : 999f;
                if (!alarmRaised && distance < data.alarmRadius) RaiseAlarm();
                // The guards keep the heat on until Jason is airborne: the wanted search timer would otherwise clear the
                // stars before the dispatched units arrive, leaving the port quiet.
                if (alarmRaised && !inHeli && distance < data.alarmRadius && WantedManager.Instance != null && WantedManager.Instance.Stars < data.alarmStars)
                    WantedManager.Instance.SetWanted(data.alarmStars, true);
                MissionHud.SetObjective(inHeli ? data.objectiveFly : alarmRaised ? data.objectiveFight : data.objectivePort);
                if (inHeli && heli.HeightAboveGround > 4f) break;
                yield return null;
            }
            if (objectiveMarker != null) objectiveMarker.transform.SetParent(null, true);
            HideMarker(objectiveMarker);
            ClearWaypoint();
        }

        private void SpawnHelicopter()
        {
            if (heliObject != null) return;
            HideSceneHelicopter(true);
            if (data.helicopterPrefab == null) return;
            ClearTraffic(data.helicopterPosition, 12f);
            heliObject = Instantiate(data.helicopterPrefab, data.helicopterPosition + Vector3.up * 0.2f, Quaternion.Euler(0f, data.helicopterYaw, 0f));
            heliObject.name = "Emelio's Helicopter";
            heli = heliObject.GetComponent<HelicopterController>();
            heliHealth = heliObject.GetComponent<VehicleHealth>();
            if (heliHealth != null) heliHealth.OnDestroyedWreck += HandleHeliWrecked;
        }

        private void HandleHeliWrecked() => FailWith("The helicopter was destroyed");

        // The scene's own helicopter on the port pad steps aside while the mission's one stands there.
        private void HideSceneHelicopter(bool hide)
        {
            if (hide)
            {
                if (sceneHeli == null && !string.IsNullOrEmpty(data.sceneHelicopterName))
                    foreach (HelicopterController h in FindObjectsByType<HelicopterController>(FindObjectsSortMode.None))
                        if (h.name == data.sceneHelicopterName && h.gameObject != heliObject) { sceneHeli = h.gameObject; break; }
                if (sceneHeli != null && sceneHeli.activeSelf && !(InVehicle(sceneHeli.GetComponent<HelicopterController>())))
                {
                    sceneHeliWasActive = true;
                    sceneHeli.SetActive(false);
                }
            }
            else if (sceneHeli != null && sceneHeliWasActive)
            {
                sceneHeli.SetActive(true);
                sceneHeliWasActive = false;
            }
        }

        // The police see him by the helicopter: stars, the guards on foot and cars on the road by the port.
        private void RaiseAlarm()
        {
            alarmRaised = true;
            WantedManager wanted = WantedManager.Instance;
            if (wanted != null) wanted.SetWanted(Mathf.Max(wanted.Stars, data.alarmStars), true);
            var dispatcher = FindFirstObjectByType<PoliceDispatcher>();
            if (dispatcher != null)
            {
                foreach (Vector3 at in data.guardPositions)
                    dispatcher.SpawnCrewOfficer(Ground(at), Quaternion.LookRotation(Flat3(driver.transform.position - at).sqrMagnitude > 0.01f ? Flat3(driver.transform.position - at) : Vector3.forward));
                SpawnPortCars(dispatcher);
            }
            else Debug.LogWarning($"[{nameof(BetrayalMission)}] No PoliceDispatcher: the helicopter has no guards.", this);
            Bark(data.portLines);
        }

        private void SpawnPortCars(PoliceDispatcher dispatcher)
        {
            RoadNetwork roads = RoadNetwork.Instance;
            if (roads == null || data.policeCars <= 0) return;
            if (!roads.TryFindNearest(data.helicopterPosition, out RoadNetwork.RoadPoint road)) return;
            Vector3 along = Flat3(road.direction).normalized;
            if (along.sqrMagnitude < 0.01f) along = Vector3.forward;
            for (int n = 0; n < data.policeCars; n++)
            {
                Vector3 at = road.position + along * (n * 9f - 6f);
                dispatcher.SpawnChaseCarUnit(Ground(at) + Vector3.up * 0.3f, Quaternion.LookRotation(n % 2 == 0 ? along : -along), Vector3.zero);
            }
        }

        // ------------------------------------------------------------------ 5. flight

        private IEnumerator Flight()
        {
            if (heliObject == null || heli == null || heli.IsWrecked)
            {
                // A retry from here: in the helicopter on the port pad, the police already lost.
                if (heliObject != null) { DropHeli(); }
                MissionHud.Fade(1f, 0.4f);
                yield return new WaitForSeconds(0.45f);
                SpawnHelicopter();
                if (heli == null) { FailWith("Mission set-up is missing the helicopter"); yield break; }
                yield return GetOutAt(Ground(data.helicopterPosition + Vector3.right * 6f), data.helicopterYaw);
                yield return new WaitForFixedUpdate();
                driver.EnterInstant(heli);
                yield return new WaitForSeconds(0.3f);
                MissionHud.Fade(0f, 0.6f);
            }
            Bark(data.flightLines);
            objectiveMarker = ShowMarker(objectiveMarker, data.objectiveMarkerPrefab, data.helipadPosition);
            SetWaypoint(data.helipadPosition);
            bool crewOnRoof = false;
            while (failure == null)
            {
                bool inHeli = InVehicle(heli);
                float distance = Flat(heliObject.transform.position - data.helipadPosition);
                if (!crewOnRoof && distance < 260f) { crewOnRoof = true; SpawnRoofCrew(); }
                if (crewOnRoof && emelio != null)
                {
                    Transform look = Head(driver.transform);
                    emelio.LookAt(look);
                    if (dex != null) dex.LookAt(look);
                }
                MissionHud.SetObjective(!inHeli ? data.objectiveBackInHeli : distance < 40f ? data.objectiveLand : data.objectiveFly);
                if (inHeli && distance <= data.landRadius && heli.IsGrounded && heli.CurrentSpeed <= data.maxLandSpeed && Level(heliObject.transform)) break;
                yield return null;
            }
            HideMarker(objectiveMarker);
            ClearWaypoint();
            MissionHud.SetObjective("");
        }

        private bool Level(Transform t)
        {
            Vector3 up = t.up;
            return Vector3.Angle(up, Vector3.up) <= data.maxLandTilt;
        }

        private void SpawnRoofCrew()
        {
            if (emelio == null) emelio = SpawnNpc(data.emelioPrefab, data.emelioRoofPosition, Yaw(data.emelioRoofPosition, data.helipadPosition), "Mission Don Emelio");
            if (dex == null) dex = SpawnNpc(data.dexPrefab, data.dexRoofPosition, Yaw(data.dexRoofPosition, data.helipadPosition), "Mission Dex");
        }

        // ------------------------------------------------------------------ 6. betrayal

        private IEnumerator BetrayalCutscene()
        {
            SpawnRoofCrew();
            PlayerVehicleInteraction.SetExitLock(this, false);
            MissionHud.Fade(1f, 0.45f);
            yield return new WaitForSeconds(0.5f);
            // Emelio's cops look the other way: no stars on the roof.
            if (WantedManager.Instance != null && !WantedManager.Instance.IsBustInProgress) WantedManager.Instance.ClearWanted();
            Pose heliPose = new Pose(heliObject.transform.position, Quaternion.Euler(0f, heliObject.transform.eulerAngles.y, 0f));
            Vector3 jasonAt = Ground(data.jasonRoofPosition);
            yield return GetOutAt(jasonAt, Yaw(jasonAt, data.emelioRoofPosition));
            // The drivable helicopter makes way for the story-only one (rotor still turning) that Emelio flies off in.
            DropHeli();
            if (data.escapeHelicopterPrefab != null)
            {
                escapeHeli = Instantiate(data.escapeHelicopterPrefab);
                escapeHeli.name = "Emelio's Escape Helicopter";
                escapeHeli.Place(heliPose.position, heliPose.rotation);
                escapeHeli.SetPower(0.8f, true);
            }
            Camera cam = BeginCutscene();
            Transform jason = driver.transform;
            foreach (MissionNpc npc in new[] { emelio, dex })
                if (npc != null) { npc.Play(MissionNpc.IdleState); npc.LookAt(Head(jason)); Face(npc.transform, jasonAt); }
            Frame(cam, data.roofCamera, data.roofLookAt);
            yield return new WaitForSeconds(0.1f);
            MissionHud.Fade(0f, 0.5f);

            MissionLine[] lines = data.betrayalLines;
            for (int i = 0; i < lines.Length && !skipRequested; i++)
            {
                MissionLine line = lines[i];
                MissionNpc speaker = IsSpeaker(line, "EMELIO") ? emelio : IsSpeaker(line, "DEX") ? dex : null;
                foreach (MissionNpc npc in new[] { emelio, dex }) if (npc != null) npc.Play(npc == speaker ? MissionNpc.TalkState : MissionNpc.ListenState);
                if (i == 0) Frame(cam, data.roofCamera, data.roofLookAt);
                else if (speaker != null) MissionShotCamera.FrameOverShoulder(cam, jason, speaker.transform, Head(speaker.transform));
                else if (emelio != null) MissionShotCamera.FrameOverShoulder(cam, emelio.transform, jason, Head(jason));
                yield return ShowLine(line);
            }
            // They board; the helicopter lifts off and the radio talks.
            StopVoice();
            MissionHud.ClearLine();
            MissionHud.Fade(1f, 0.35f);
            yield return new WaitForSeconds(0.4f);
            if (emelio != null) Destroy(emelio.gameObject);
            if (dex != null) Destroy(dex.gameObject);
            emelio = dex = null;
            if (escapeHeli != null)
            {
                escapeHeli.SetPower(1f);
                escapeRoutine = StartCoroutine(FlyAway(escapeHeli));
            }
            MissionHud.Fade(0f, 0.4f);
            // SKIP skips the whole scene (the helicopter still leaves).
            if (escapeHeli != null) Frame(cam, data.liftOffCamera, escapeHeli.transform.position + Vector3.up * 1.5f);
            foreach (MissionLine line in data.escapeLines)
            {
                if (skipRequested) break;
                yield return ShowLineFollowing(line, cam);
            }
            EndCutscene();
        }

        // A line while the shot keeps the leaving helicopter in frame.
        private IEnumerator ShowLineFollowing(MissionLine line, Camera cam)
        {
            MissionHud.ShowLine(line.speaker, line.line);
            PlayVoice(line);
            advanceRequested = false;
            for (float t = 0f; t < line.Duration && !skipRequested; t += Time.deltaTime)
            {
                if (escapeHeli != null && cam != null)
                {
                    Vector3 look = escapeHeli.transform.position + Vector3.up * 1.5f - cam.transform.position;
                    cam.transform.rotation = Quaternion.Slerp(cam.transform.rotation, Quaternion.LookRotation(look), 1f - Mathf.Exp(-4f * Time.deltaTime));
                }
                if (advanceRequested && t > 0.4f) break;
                advanceRequested = false;
                yield return null;
            }
        }

        // Straight up off the pad, then away over the city, then gone.
        private IEnumerator FlyAway(ScriptedAircraft aircraft)
        {
            Vector3 start = aircraft.transform.position;
            float yaw = aircraft.transform.eulerAngles.y;
            Vector3 hover = start + Vector3.up * 16f;
            for (float t = 0f; t < 4f && aircraft != null; t += Time.deltaTime)
            {
                float k = Mathf.SmoothStep(0f, 1f, t / 4f);
                aircraft.MoveTo(Vector3.Lerp(start, hover, k), Quaternion.Euler(0f, yaw, 0f));
                yield return null;
            }
            Vector3 away = Flat3(data.escapeTarget - hover);
            float targetYaw = away.sqrMagnitude > 1f ? Quaternion.LookRotation(away).eulerAngles.y : yaw;
            Vector3 position = hover;
            float speed = 0f;
            for (float t = 0f; t < 22f && aircraft != null; t += Time.deltaTime)
            {
                yaw = Mathf.MoveTowardsAngle(yaw, targetYaw, 40f * Time.deltaTime);
                speed = Mathf.MoveTowards(speed, 38f, 6f * Time.deltaTime);
                position += Quaternion.Euler(0f, yaw, 0f) * Vector3.forward * (speed * Time.deltaTime) + Vector3.up * (3f * Time.deltaTime);
                aircraft.MoveTo(position, Quaternion.Euler(Mathf.Lerp(0f, 12f, speed / 38f), yaw, 0f));
                yield return null;
            }
            if (aircraft != null) Destroy(aircraft.gameObject);
            escapeRoutine = null;
        }

        // ------------------------------------------------------------------ 7. escape

        private IEnumerator Escape()
        {
            // A retry from here: back on the roof (the helicopter long gone).
            Vector3 start = driver.transform.position;
            bool startOnRoof = Flat(start - data.helipadPosition) < data.roofRadius && Mathf.Abs(start.y - data.helipadPosition.y) < data.roofDrop;
            if (!startOnRoof || driver.State != VehicleInteractionState.OnFoot)
            {
                MissionHud.Fade(1f, 0.4f);
                yield return new WaitForSeconds(0.45f);
                Vector3 at = Ground(data.jasonRoofPosition);
                if (driver.State == VehicleInteractionState.InVehicle) yield return GetOutAt(at, Yaw(at, data.parachutePosition));
                GamePlayer.Current.Teleport(at, Yaw(at, data.parachutePosition));
                yield return new WaitForSeconds(0.3f);
                MissionHud.Fade(0f, 0.5f);
            }
            exploded = false;
            ClearEffects();
            if (parachutePickup == null && data.parachutePickupPrefab != null)
            {
                parachutePickup = Instantiate(data.parachutePickupPrefab, Ground(data.parachutePosition), Quaternion.identity);
                parachutePickup.name = "Mission Parachute Pickup";
            }
            PlayerParachute parachute = driver.GetComponent<PlayerParachute>();
            PlayerFreeFall freeFall = driver.GetComponent<PlayerFreeFall>();
            float roofY = data.helipadPosition.y;
            float left = data.countdownSeconds;
            float landedFor = 0f, lastY = driver.transform.position.y;
            bool landed = false, leftRoof = false;
            while (failure == null)
            {
                float dt = Time.deltaTime;
                Vector3 p = driver.transform.position;
                // Standing on the roof: near roof height (a parachute gliding high over the roof is already clear of it).
                bool onRoof = p.y > roofY - data.roofDrop && p.y < roofY + 4f && Flat(p - data.helipadPosition) < data.roofRadius;
                if (!onRoof) leftRoof = true;
                bool hasChute = parachute != null && parachute.HasParachute;
                if (!exploded)
                {
                    left -= dt;
                    MissionHud.SetMeter(data.meterBomb + "  0:" + Mathf.Max(0, Mathf.CeilToInt(left)).ToString("00"), Mathf.Clamp01(left / data.countdownSeconds));
                    MissionHud.SetWarning(onRoof && hasChute ? data.warningJump : null);
                    if (left <= 0f)
                    {
                        exploded = true;
                        StartCoroutine(Explode());
                        MissionHud.HideMeter();
                        MissionHud.SetWarning(null);
                        if (onRoof) { FailWith("The bomb went off with you on the roof"); break; }
                    }
                }
                MissionHud.SetObjective(onRoof ? (hasChute ? data.objectiveJump : data.objectiveParachute) : data.objectiveLand2);
                // Landed: well below the roof, on foot, not falling or gliding, and still for a moment.
                bool falling = (freeFall != null && freeFall.IsRagdollFalling) || (parachute != null && parachute.IsGliding);
                bool still = Mathf.Abs(p.y - lastY) < 0.05f;
                lastY = p.y;
                if (leftRoof && p.y < roofY - data.landedDrop && PlayerReady() && driver.State == VehicleInteractionState.OnFoot && !falling && still) landedFor += dt;
                else landedFor = 0f;
                if (landedFor > 0.6f) landed = true;
                if (landed && exploded) break;
                yield return null;
            }
            MissionHud.HideMeter();
            MissionHud.SetWarning(null);
            MissionHud.SetObjective("");
            if (parachutePickup != null) { Destroy(parachutePickup); parachutePickup = null; }
            if (failure != null && !exploded) { exploded = true; StartCoroutine(Explode()); }
        }

        // The roof goes up (visual only): a chain of explosions over the roof and down the walls, then fires that keep burning.
        private IEnumerator Explode()
        {
            for (int i = 0; i < data.explosionPoints.Length; i++)
            {
                Vector3 at = data.explosionPoints[i];
                PooledVehicleEffect blast = data.explosionPrefab != null ? VehicleEffectPool.Spawn(data.explosionPrefab, at, 12) : null;
                if (blast != null) blast.ReleaseAfter(6f);
                if (data.firePrefab != null && i % 2 == 0) effects.Add(Instantiate(data.firePrefab, at, Quaternion.identity));
                if (data.explosionSound != null && i % 2 == 0) AudioSource.PlayClipAtPoint(data.explosionSound, at, 1f);
                yield return new WaitForSeconds(0.28f);
            }
        }

        private void ClearEffects()
        {
            foreach (GameObject go in effects) if (go != null) Destroy(go);
            effects.Clear();
        }

        // ------------------------------------------------------------------ the end

        private IEnumerator Ending()
        {
            yield return new WaitForSeconds(1.2f);
            Camera cam = BeginCutscene();
            Frame(cam, data.endingCamera, data.endingLookAt);
            foreach (MissionLine line in data.endingLines)
            {
                if (skipRequested) break;
                yield return ShowLine(line);
            }
            if (!skipRequested) yield return new WaitForSeconds(0.8f);
            EndCutscene();
        }

        private void Complete()
        {
            ClearHud();
            StoryProgress.CompleteMission(data.missionId);
            MissionHud.ShowBanner("MISSION PASSED", data.title, 5f);
            Unwatch();
            IsRunning = false;
            CharacterSwitcher.BlockedReason = null;
            runRoutine = StartCoroutine(AfterPassed());
        }

        private IEnumerator AfterPassed()
        {
            yield return new WaitForSeconds(5.5f);
            MissionHud.ShowBanner(data.endCaptionTitle, data.endCaptionText, 6f);
            yield return new WaitForSeconds(40f);
            Cleanup();
            ClearEffects();
            runRoutine = null;
        }

        private IEnumerator Fail()
        {
            string reason = failure;
            OnMissionFailed?.Invoke(this, reason);
            shots.End();
            LockPlayer(false);
            ClearWaypoint();
            ClearHud();
            MissionHud.Fade(0f, 0.3f);
            MissionHud.ShowBanner("MISSION FAILED", reason, 4f);
            yield return new WaitForSeconds(4.5f);
            // The mission's police go home with the retry.
            if (WantedManager.Instance != null && !WantedManager.Instance.IsBustInProgress) WantedManager.Instance.ClearWanted();
            float waited = 0f;
            while (!PlayerReady() && waited < 60f) { waited += Time.deltaTime; yield return null; }
            yield return new WaitForSeconds(1f);
            ClearEffects();
            Begin((Checkpoint)StoryProgress.GetMissionCheckpoint(data.missionId));
        }

        // ------------------------------------------------------------------ helpers

        private bool InVehicle(IVehicleController vehicle) =>
            vehicle != null && driver != null && driver.State == VehicleInteractionState.InVehicle && ReferenceEquals(driver.CurrentVehicle, vehicle);

        private static bool IsSpeaker(MissionLine line, string name) =>
            line != null && !string.IsNullOrEmpty(line.speaker) && line.speaker.ToUpperInvariant().Contains(name);

        private void DropHeli()
        {
            if (heliHealth != null) heliHealth.OnDestroyedWreck -= HandleHeliWrecked;
            if (heliObject != null)
            {
                if (!closing && heli != null && InVehicle(heli))
                {
                    Transform exit = heli.GetExitPoint();
                    driver.ForceExitAt(exit.position, exit.rotation);
                }
                Destroy(heliObject);
            }
            heliObject = null;
            heli = null;
            heliHealth = null;
        }

        private void DropJeep()
        {
            if (jeepHealth != null) jeepHealth.OnDestroyedWreck -= HandleJeepWrecked;
            if (jeep != null)
            {
                if (!closing && InVehicle(jeep))
                {
                    Transform exit = jeep.GetExitPoint();
                    driver.ForceExitAt(exit.position, exit.rotation);
                }
                Destroy(jeep.gameObject);
            }
            jeep = null;
            jeepHealth = null;
        }

        private void Cleanup()
        {
            ReleaseCommon();
            if (escapeRoutine != null) { StopCoroutine(escapeRoutine); escapeRoutine = null; }
            if (objectiveMarker != null) objectiveMarker.transform.SetParent(null, true);
            DropJeep();
            DropHeli();
            if (jet != null) Destroy(jet.gameObject);
            jet = null;
            if (escapeHeli != null) Destroy(escapeHeli.gameObject);
            escapeHeli = null;
            HideSceneHelicopter(false);
            foreach (MissionNpc npc in new[] { emelio, dex, rat }) if (npc != null) Destroy(npc.gameObject);
            emelio = dex = rat = null;
            if (objectiveMarker != null) Destroy(objectiveMarker);
            objectiveMarker = null;
            if (parachutePickup != null) Destroy(parachutePickup);
            parachutePickup = null;
            if (IsRunning)
            {
                ClearHud();
                CharacterSwitcher.BlockedReason = null;
            }
            IsRunning = false;
        }

        private void Save(Checkpoint checkpoint)
        {
            CurrentCheckpoint = checkpoint;
            StoryProgress.SetMissionCheckpoint(data.missionId, (int)checkpoint);
        }

#if UNITY_EDITOR
        public void EditorSetup(BetrayalMissionData missionData) => data = missionData;
        public BetrayalMissionData Data => data;

        /// <summary>Testing: Jason (on foot) by the jeep at the airport gate.</summary>
        public void DebugTeleportToAirport()
        {
            if (!FindPlayer() || data == null || driver.State != VehicleInteractionState.OnFoot) return;
            GamePlayer.Current.Teleport(Ground(data.jeepPosition + Quaternion.Euler(0f, data.jeepYaw, 0f) * Vector3.left * 3f), data.jeepYaw);
        }

        /// <summary>Testing: Jason (on foot) a short walk from the port helicopter.</summary>
        public void DebugTeleportToPort()
        {
            if (!FindPlayer() || data == null || driver.State != VehicleInteractionState.OnFoot) return;
            Vector3 at = data.helicopterPosition + Vector3.right * 30f;
            GamePlayer.Current.Teleport(Ground(at), Yaw(at, data.helicopterPosition));
        }

        public RunawayPlane Jet => jet;
        public RCCVehicleAdapter Jeep => jeep;
        public HelicopterController Helicopter => heli;
#endif
    }
}
