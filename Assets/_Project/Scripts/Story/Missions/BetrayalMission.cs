using System;
using System.Collections;
using System.Collections.Generic;
using OpenworldCrime.Interiors;
using OpenworldCrime.Player;
using OpenworldCrime.Police;
using OpenworldCrime.UI;
using OpenworldCrime.Vehicles;
using UnityEngine;

namespace OpenworldCrime.Story.Missions
{
    /// <summary>
    /// Chapter 6, "The Betrayal", the finale (scene-level mission controller under ///Manager///, not a Singleton). After the
    /// showroom race (Chapter 5) is passed, as Jason:
    /// 1. once he is free, Don Emelio phones: the rat who sold him out (Lucas Ferro) is leaving by jet. A jeep waits at the
    ///    airport gate;
    /// 2. driving up to the jet: a short cutscene of it taxiing off with the jeep after it (<see cref="RunawayPlane"/>), then a
    ///    red arrow over it: ram it before it lifts off;
    /// 3. cutscene at the crippled, smoking jet: Jason holds a pistol on Ferro, who talks (the Don's cocaine is in a helicopter at the
    ///    port), Jason knocks him out; Emelio on the phone wants the helicopter on the tower's roof;
    /// 4. the helicopter at the port is guarded by the police: stars, officers on foot and cars; fight in and take off;
    /// 5. fly to the helicopter deck on top of the city's tallest tower (put there for the mission) and land slow and level;
    /// 6. cutscene: Emelio and Dex take the helicopter; from the air Emelio says the building blows in twenty seconds;
    /// 7. grab the parachute on the roof (pink arrow): a cutscene of Jason running and leaping off as it blows, then the player
    ///    falls and is shown how to open it; land safely: MISSION PASSED and the final caption.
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
        private MissionNpc meetDon, meetDex;   // at the Royal Aces, before the job
        private GameObject meetMarker;
        private GameObject objectiveMarker, parachutePickup, helideck;
        private MissionArrow jetArrow, parachuteArrow;
        private TutorialOverlay guide;
        private bool slowMotion;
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
        private bool afterMissionJustDone, alarmRaised, exploded, retrying;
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
            // (A save already part-way through this mission does not wait for the one before it.)
            while (!StoryProgress.IsMissionDone(data.afterMissionId) && StoryProgress.GetMissionCheckpoint(data.missionId) == 0) yield return poll;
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
            yield return MissionHud.WhilePolice(PlayerReady);
            failure = null;
            Save(checkpoint);

            if (checkpoint == Checkpoint.Call)
            {
                yield return DonMeeting();
                MissionHud.ShowNotification(data.notificationCaller, data.notificationText);
                checkpoint = Checkpoint.Airport;
                Save(checkpoint);
            }

            IsRunning = true;
            if (checkpoint == Checkpoint.Reveal || checkpoint == Checkpoint.Flight) retrying = false;   // the others use it and clear it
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
            MissionHud.PoliceInMission = true;   // the bomb does not wait
            yield return Escape();
            MissionHud.PoliceInMission = false;
            if (failure != null) { yield return Fail(); yield break; }
            if (MissionHud.PoliceHold)
            {
                // Down alive, but the police are on him: the ending once he has lost them. Nothing fails it any more.
                Unwatch();
                yield return MissionHud.WhilePolice(PlayerReady);
            }
            yield return Ending();
            Complete();
        }

        // ------------------------------------------------------------------ 2. airport

        private IEnumerator Airport()
        {
            SpawnJeep();
            SpawnJet();
            if (jeep == null || jet == null) { FailWith("Mission set-up is missing the jeep or the jet"); yield break; }
            // A retry: Jason is by the jeep again (he may be far down the runway, in the sea or at the hospital).
            yield return RetryAt(jeep.transform.position - jeep.transform.right * 2.6f, data.jeepPosition);
            objectiveMarker = ShowMarker(objectiveMarker, data.objectiveMarkerPrefab, jeep.transform.position);
            objectiveMarker.transform.SetParent(jeep.transform, true);
            SetWaypoint(data.jeepPosition);
            bool jetMoving = false, inJeepOnce = false;
            while (failure == null)
            {
                bool inJeep = InVehicle(jeep);
                if (inJeep && !inJeepOnce && !MissionHud.PoliceHold)
                {
                    inJeepOnce = true;
                    MoveMarkerTo(jet.transform);
                }
                // Close to the jet in the jeep: it makes a run for it (the chase cutscene), then the player has to hit it.
                if (inJeep && !jetMoving && !MissionHud.PoliceHold && Flat(jet.transform.position - driver.transform.position) < data.chaseStartDistance)
                {
                    jetMoving = true;
                    MissionHud.PoliceInMission = true;   // the jet waits for nobody
                    yield return ChaseCutscene();
                    if (failure != null) break;
                    // Behind its tail: that is where he comes from, and over the jet it would hide under the top of the screen.
                    jetArrow = MissionArrow.Show(jet.transform, 2.2f, 1.7f, MissionArrow.Red, true);
                    jetArrow.Offset = new Vector3(0f, 0f, -9f);
                }
                if (inJeepOnce && !inJeep && driver.State == VehicleInteractionState.OnFoot) MoveMarkerTo(jeep.transform);
                else if (inJeepOnce && inJeep && objectiveMarker != null && objectiveMarker.transform.parent != jet.transform) MoveMarkerTo(jet.transform);
                // Over the moving jet only the red arrow (the marker stays as its dot on the map).
                if (jetMoving) ShowMarkerModel(objectiveMarker.transform.parent != jet.transform);
                // The GPS: to the jeep while he is out of it; in it, to the jet when he is far behind (close up he can see it).
                float behind = Flat(jet.transform.position - driver.transform.position);
                if (!inJeep) KeepWaypoint(jeep.transform.position);
                else if ((behind > 110f || !jetMoving) && jet.State != RunawayPlane.PlaneState.Airborne) { KeepWaypoint(jet.transform.position, 20f); }
                else if (behind < 80f || jet.State == RunawayPlane.PlaneState.Airborne) ClearWaypoint();
                MissionHud.SetObjective(!inJeepOnce ? data.objectiveJeep : !inJeep ? data.objectiveBackInJeep : jetMoving ? data.objectiveRam : data.objectiveReachJet);
                if (jetMoving) MissionHud.SetMeter(data.meterJet, Mathf.Clamp01(jet.Speed / jet.LiftOffSpeed));
                if (jet.State == RunawayPlane.PlaneState.Stopping || jet.State == RunawayPlane.PlaneState.Stopped) break;
                if (jet.State == RunawayPlane.PlaneState.Airborne && jet.Height > data.escapedHeight) FailWith("Ferro got away");
                yield return null;
            }
            MissionHud.PoliceInMission = false;
            MissionHud.HideMeter();
            RemoveArrows();
            ShowMarkerModel(true);
            if (objectiveMarker != null) objectiveMarker.transform.SetParent(null, true);
            HideMarker(objectiveMarker);
            ClearWaypoint();
            MissionHud.SetObjective("");
            if (failure != null) yield break;
            StopBark();
            // It grinds to a halt (a few seconds at most), then the cutscene.
            float waited = 0f;
            while (jet.State != RunawayPlane.PlaneState.Stopped && waited < 6f && failure == null) { waited += Time.deltaTime; yield return null; }
            if (failure != null || !MissionHud.PoliceHold) yield break;
            // The police got involved: he loses them first, then comes back to the jet.
            while (failure == null && (MissionHud.PoliceHold || !PlayerReady() || Flat(jet.transform.position - driver.transform.position) > 30f))
            {
                MissionHud.SetObjective(data.objectiveBackToJet);
                if (MissionHud.PoliceHold) ClearWaypoint(); else KeepWaypoint(jet.transform.position, 20f);
                yield return null;
            }
            ClearWaypoint();
            MissionHud.SetObjective("");
        }

        // The jet taxis off with the jeep right behind it: from in front of the jet, over the jeep's roof, from the side. Both
        // really drive (the jeep is held on the jet's tail), so the player gets the wheel back in the middle of the chase.
        private IEnumerator ChaseCutscene()
        {
            var car = jeep.GetComponent<RCC_CarControllerV3>();
            var body = jeep.GetComponent<Rigidbody>();
            PlayerVehicleInteraction.SetExitLock(this, true, "");
            ClearWaypoint();
            MissionHud.SetObjective("");
            MissionHud.SetCutscene(true);
            skipRequested = false;
            Camera cam = shots.Begin(46f);
            RemoveArrows();
            ShowMarkerModel(false);

            jet.Begin(data.taxiPath, data.runwayEnd, data.chaseJetSpeed);
            Transform plane = jet.transform, car4 = jeep.transform;
            Vector3 ahead = Flat3(plane.forward).normalized;
            Vector3 behind = Ground(plane.position - ahead * data.chaseGapStart) + Vector3.up * RideHeight(car4);
            Quaternion heading = Quaternion.LookRotation(ahead);
            if (body != null)
            {
                body.position = behind;
                body.rotation = heading;
                body.angularVelocity = Vector3.zero;
            }
            car4.SetPositionAndRotation(behind, heading);
            if (car != null)
            {
                car.externalController = true;   // no player input, no handbrake
                car.throttleInput = 0.6f;
                car.brakeInput = car.steerInput = car.handbrakeInput = car.boostInput = 0f;
            }
            Bark(data.airportLines);

            float total = data.chaseSeconds, shotLength = total / 3f;
            for (float t = 0f; t < total && !skipRequested && failure == null && jet.State == RunawayPlane.PlaneState.Taxiing; t += Time.deltaTime)
            {
                ahead = Flat3(plane.forward).normalized;
                Vector3 right = Vector3.Cross(Vector3.up, ahead);
                if (body != null)
                {
                    // Held on the jet's line, closing in.
                    Vector3 off = car4.position - plane.position;
                    float gap = -Vector3.Dot(off, ahead), side = Vector3.Dot(off, right);
                    float want = Mathf.Lerp(data.chaseGapStart, data.chaseGapEnd, Mathf.SmoothStep(0f, 1f, t / total));
                    float speed = Mathf.Clamp(jet.Speed + (gap - want) * 1.2f, 6f, 30f);
                    Vector3 v = ahead * speed - right * Mathf.Clamp(side, -3f, 3f);
                    body.linearVelocity = new Vector3(v.x, body.linearVelocity.y, v.z);
                    body.angularVelocity = new Vector3(0f, Mathf.DeltaAngle(car4.eulerAngles.y, Quaternion.LookRotation(ahead).eulerAngles.y) * Mathf.Deg2Rad * 3f, 0f);
                    if (car != null) { car.throttleInput = 0.6f; car.steerInput = 0f; car.brakeInput = 0f; car.handbrakeInput = 0f; }
                }
                float k = Mathf.Repeat(t, shotLength) / shotLength;
                Vector3 jetAt = plane.position + Vector3.up * 2f, jeepAt = car4.position + Vector3.up * 0.6f;
                if (t < shotLength)
                    Frame(cam, plane.position + ahead * Mathf.Lerp(23f, 15f, k) + right * 8.5f + Vector3.up * 1.5f, Vector3.Lerp(jetAt, jeepAt, 0.25f));
                else if (t < shotLength * 2f)
                    Frame(cam, car4.position - ahead * Mathf.Lerp(7.5f, 6f, k) + right * 1.9f + Vector3.up * 2.1f, Vector3.Lerp(jeepAt, jetAt, 0.6f));
                else
                    Frame(cam, Vector3.Lerp(jetAt, jeepAt, 0.5f) + right * Mathf.Lerp(27f, 21f, k) - ahead * 3f + Vector3.up * Mathf.Lerp(8f, 4f, k), Vector3.Lerp(jetAt, jeepAt, 0.45f));
                yield return null;
            }
            if (car != null) { car.externalController = false; car.throttleInput = 0f; }
            if (body != null)
            {
                Vector3 go = Flat3(plane.forward).normalized * Mathf.Max(jet.Speed, 8f);
                body.linearVelocity = new Vector3(go.x, body.linearVelocity.y, go.z);
                body.angularVelocity = Vector3.zero;
            }
            StopBark();
            shots.End();
            MissionHud.SetCutscene(false);
            PlayerVehicleInteraction.SetExitLock(this, false);
            advanceRequested = skipRequested = false;
        }

        // How high the jeep's pivot is over the ground it stands on.
        private static float RideHeight(Transform vehicle) => Mathf.Clamp(vehicle.position.y - Ground(vehicle.position).y, 0.05f, 2f);

        // The marker's ring, column and arrow (its dot on the map stays).
        private void ShowMarkerModel(bool show)
        {
            EntryMarker marker = objectiveMarker != null ? objectiveMarker.GetComponentInChildren<EntryMarker>(true) : null;
            if (marker != null) marker.Hidden = !show;
        }

        private void RemoveArrows()
        {
            if (jetArrow != null) Destroy(jetArrow.gameObject);
            if (parachuteArrow != null) Destroy(parachuteArrow.gameObject);
            jetArrow = parachuteArrow = null;
        }

        // After a failure: the screen blinks and Jason stands at the start of the step. Nothing on a first try.
        private IEnumerator RetryAt(Vector3 position, Vector3 facing)
        {
            if (!retrying) yield break;
            retrying = false;
            MissionHud.Fade(1f, 0.4f);
            yield return new WaitForSeconds(0.45f);
            Vector3 feet = Ground(position);
            yield return GetOutAt(feet, Yaw(feet, facing));
            yield return new WaitForSeconds(0.2f);
            MissionHud.Fade(0f, 0.5f);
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
            // Jason has his pistol on Ferro the whole time.
            CutscenePose aim = data.pistolModel != null && rat != null ? CutscenePose.On(jason) : null;
            var weapons = jason.GetComponent<PlayerWeaponController>();
            if (aim != null)
            {
                if (weapons != null && weapons.HasWeapon) weapons.Unarm(true);
                aim.AimPistol(data.aimArmsClip, data.aimLegsClip, data.pistolModel, Chest(rat.transform));
            }
            Frame(cam, j.position + flatRot * data.revealCameraLocal, j.position + flatRot * data.revealLookAtLocal);
            yield return new WaitForSeconds(0.1f);
            MissionHud.Fade(0f, 0.6f);
            // The wide shot of the wreck first, then he crawls out and gets up.
            if (!skipRequested) yield return new WaitForSeconds(1.6f);
            if (rat != null) rat.Play(MissionNpc.IdleState);
            CutscenePose hands = aim != null ? CutscenePose.On(rat.transform) : null;
            if (hands != null) hands.HandsUp();
            MissionLine[] lines = data.revealLines;
            for (int i = 0; i < lines.Length && !skipRequested; i++)
            {
                MissionLine line = lines[i];
                bool ratSpeaks = IsSpeaker(line, "FERRO");
                if (rat != null) rat.Play(ratSpeaks ? MissionNpc.TalkState : MissionNpc.ListenState);
                if (rat != null)
                {
                    // The first line from the side: the pistol, and Ferro at the end of it.
                    if (i == 0 && aim != null) FrameStandoff(cam, jason, rat.transform);
                    else if (ratSpeaks && aim != null) FrameBehindGun(cam, jason, rat.transform);
                    else if (ratSpeaks) MissionShotCamera.FrameOverShoulder(cam, jason, rat.transform, Head(rat.transform));
                    else if (aim != null) FrameDownTheBarrel(cam, rat.transform, jason, Head(jason));
                    else MissionShotCamera.FrameOverShoulder(cam, rat.transform, jason, Head(jason));
                }
                yield return ShowLine(line);
            }
            // Jason knocks him out cold: the line, then black (no blow on screen).
            skipRequested = false;
            if (rat != null && aim != null) FrameDownTheBarrel(cam, rat.transform, jason, Head(jason));
            else if (rat != null) MissionShotCamera.FrameOverShoulder(cam, rat.transform, jason, Head(jason));
            if (!string.IsNullOrEmpty(data.knockOutLine.line)) yield return ShowLine(data.knockOutLine);
            MissionHud.ClearLine();
            MissionHud.Fade(1f, 0.25f);
            yield return new WaitForSeconds(1.2f);
            if (aim != null) aim.Stop(true);
            if (rat != null) Destroy(rat.gameObject);
            rat = null;
            EndCutscene();
            MissionHud.Fade(0f, 0.8f);
            Bark(data.afterRevealLines);
        }

        // Both of them from the side, gun hand nearest, from whichever side has a clear view.
        private static void FrameStandoff(Camera cam, Transform gunman, Transform other)
        {
            Vector3 along = Flat3(other.position - gunman.position);
            float distance = along.magnitude;
            if (distance < 0.1f) return;
            along /= distance;
            Vector3 right = Vector3.Cross(Vector3.up, along);
            Vector3 middle = Vector3.Lerp(gunman.position, other.position, 0.55f) + Vector3.up * 1.35f;
            Vector3 best = middle + right * 3.2f - along * 0.9f + Vector3.up * 0.25f;
            foreach (float side in new[] { 1f, -1f })
            {
                Vector3 at = middle + right * (3.2f * side) - along * 0.9f + Vector3.up * 0.25f;
                if (Physics.Linecast(at, middle, ~(1 << 2), QueryTriggerInteraction.Ignore)) continue;
                best = at;
                break;
            }
            Frame(cam, best, middle);
        }

        // From behind the gunman on his gun side, a step back and at head height: his arm and the pistol out towards the other one.
        private static void FrameBehindGun(Camera cam, Transform gunman, Transform other)
        {
            Vector3 along = Flat3(other.position - gunman.position);
            if (along.sqrMagnitude < 0.01f) return;
            along.Normalize();
            Vector3 right = Vector3.Cross(Vector3.up, along);
            Vector3 look = other.position + Vector3.up * 1.35f;
            Vector3 at = gunman.position - along * 2.3f + right * 1.15f + Vector3.up * 1.8f;
            if (Physics.Linecast(gunman.position + Vector3.up * 1.6f, at, ~(1 << 2), QueryTriggerInteraction.Ignore))
                at = gunman.position - along * 1.6f + right * 0.8f + Vector3.up * 1.75f;
            Frame(cam, at, look);
        }

        // Jason from beside the other one's head: his face over the pistol.
        private static void FrameDownTheBarrel(Camera cam, Transform other, Transform gunman, Transform head)
        {
            Vector3 toOther = Flat3(other.position - gunman.position);
            if (toOther.sqrMagnitude < 0.01f) return;
            toOther.Normalize();
            Vector3 right = Vector3.Cross(Vector3.up, toOther);
            Vector3 look = (head != null ? head.position : gunman.position + Vector3.up * 1.6f) - Vector3.up * 0.12f;
            Frame(cam, gunman.position + toOther * 2.5f + right * 0.75f + Vector3.up * 1.5f, look);
        }

        private static Transform Chest(Transform character)
        {
            Animator animator = character != null ? character.GetComponentInChildren<Animator>() : null;
            if (animator == null || !animator.isHuman) return character;
            Transform chest = animator.GetBoneTransform(HumanBodyBones.Chest);
            return chest != null ? chest : animator.GetBoneTransform(HumanBodyBones.Spine);
        }

        // ------------------------------------------------------------------ 4. port

        private IEnumerator Port()
        {
            SpawnHelicopter();
            if (heli == null) { FailWith("Mission set-up is missing the helicopter"); yield break; }
            alarmRaised = false;
            // A retry: back on the pavement up the road, just outside the guards' sight.
            yield return RetryAt(data.portRetryPosition, data.helicopterPosition);
            objectiveMarker = ShowMarker(objectiveMarker, data.objectiveMarkerPrefab, heliObject.transform.position);
            objectiveMarker.transform.SetParent(heliObject.transform, true);
            SetWaypoint(data.helicopterPosition);
            while (failure == null)
            {
                bool inHeli = InVehicle(heli);
                if (!inHeli) KeepWaypoint(heliObject.transform.position);
                float distance = driver != null ? Flat(driver.transform.position - data.helicopterPosition) : 999f;
                // Already chased by the police: the guards join in only once he is right at the helicopter.
                if (!alarmRaised && distance < (MissionHud.PoliceHold ? 15f : data.alarmRadius)) RaiseAlarm();
                // The guards keep the heat on until Jason is airborne: the wanted search timer would otherwise clear the
                // stars before the dispatched units arrive, leaving the port quiet.
                if (alarmRaised && !inHeli && distance < data.alarmRadius && WantedManager.Instance != null && WantedManager.Instance.Stars < data.alarmStars)
                    WantedManager.Instance.SetWanted(data.alarmStars, true);
                MissionHud.SetObjective(inHeli ? data.objectiveFly : alarmRaised ? data.objectiveFight : data.objectivePort);
                if (inHeli && heli.HeightAboveGround > 4f) break;
                yield return null;
            }
            MissionHud.PoliceInMission = false;   // from here on he has to lose them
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
            SideActivityLock.MissionAircraft = heli;   // the one aircraft that can be entered during the mission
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
            MissionHud.PoliceInMission = true;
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
            PutHelideck();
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
            bool crewOnRoof = false, markerAtPad = true;
            while (failure == null)
            {
                bool inHeli = InVehicle(heli);
                GuideTo(ref markerAtPad, inHeli, ref objectiveMarker, data.objectiveMarkerPrefab, data.helipadPosition, heliObject.transform);
                float distance = Flat(heliObject.transform.position - data.helipadPosition);
                if (!crewOnRoof && distance < 260f) { crewOnRoof = true; SpawnRoofCrew(); }
                if (crewOnRoof && emelio != null)
                {
                    Transform look = Head(driver.transform);
                    emelio.LookAt(look);
                    if (dex != null) dex.LookAt(look);
                }
                MissionHud.SetObjective(!inHeli ? data.objectiveBackInHeli : distance < 40f ? data.objectiveLand : data.objectiveFly);
                if (inHeli && distance <= data.landRadius && heli.IsGrounded && heli.CurrentSpeed <= data.maxLandSpeed && Level(heliObject.transform) && !MissionHud.PoliceHold) break;
                yield return null;
            }
            if (objectiveMarker != null) objectiveMarker.transform.SetParent(null, true);
            HideMarker(objectiveMarker);
            ClearWaypoint();
            MissionHud.SetObjective("");
        }

        // The helicopter deck on the roof of the tallest tower: there from the flight until the mission is cleaned up.
        private void PutHelideck()
        {
            if (helideck != null || data.helideckPrefab == null) return;
            helideck = Instantiate(data.helideckPrefab, data.helideckPosition, Quaternion.identity);
            helideck.name = "Tower Helideck";
            Physics.SyncTransforms();
        }

        private bool Level(Transform t)
        {
            Vector3 up = t.up;
            return Vector3.Angle(up, Vector3.up) <= data.maxLandTilt;
        }

        private void SpawnRoofCrew()
        {
            PutHelideck();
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
            // On the middle of the pad, at a set heading: clear of the people wherever he put it down, and the shots see
            // the side on which POLICE reads the right way round (the model has it mirrored on the other one).
            Pose heliPose = new Pose(new Vector3(data.helipadPosition.x, heliObject.transform.position.y, data.helipadPosition.z), Quaternion.Euler(0f, data.escapeHelicopterYaw, 0f));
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
            FrameWide(cam, data.roofCamera, data.roofLookAt, jason, At(emelio), At(dex));
            yield return new WaitForSeconds(0.1f);
            MissionHud.Fade(0f, 0.5f);

            MissionLine[] lines = data.betrayalLines;
            for (int i = 0; i < lines.Length && !skipRequested; i++)
            {
                MissionLine line = lines[i];
                MissionNpc speaker = IsSpeaker(line, "EMELIO") ? emelio : IsSpeaker(line, "DEX") ? dex : null;
                foreach (MissionNpc npc in new[] { emelio, dex }) if (npc != null) npc.Play(npc == speaker ? MissionNpc.TalkState : MissionNpc.ListenState);
                if (i == 0) FrameWide(cam, data.roofCamera, data.roofLookAt, jason, At(emelio), At(dex));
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
            PutHelideck();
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
            if (retrying) driver.GetComponent<PlayerParachute>()?.TakeOff();   // the bag of the last try: he picks up a new one
            retrying = false;
            if (parachutePickup == null && data.parachutePickupPrefab != null)
            {
                parachutePickup = Instantiate(data.parachutePickupPrefab, Ground(data.parachutePosition), Quaternion.identity);
                parachutePickup.name = "Mission Parachute Pickup";
            }
            RemoveArrows();
            PlayerParachute parachute = driver.GetComponent<PlayerParachute>();
            PlayerFreeFall freeFall = driver.GetComponent<PlayerFreeFall>();
            float roofY = data.helipadPosition.y;
            float left = data.countdownSeconds;
            float landedFor = 0f, lastY = driver.transform.position.y;
            bool landed = false, leftRoof = false, leapt = false, opened = false;
            float steerGuide = 0f;
            while (failure == null)
            {
                float dt = Time.deltaTime;
                Vector3 p = driver.transform.position;
                // Standing on the roof: near roof height (a parachute gliding high over the roof is already clear of it).
                bool onRoof = p.y > roofY - data.roofDrop && p.y < roofY + 4f && Flat(p - data.helipadPosition) < data.roofRadius;
                if (!onRoof) leftRoof = true;
                bool hasChute = parachute != null && parachute.HasParachute;
                // A pink arrow over the bag until he has it.
                if (!hasChute && !leapt && parachutePickup != null) { if (parachuteArrow == null) parachuteArrow = MissionArrow.Show(parachutePickup.transform, 2.1f, 1.1f, null, true); }
                else if (parachuteArrow != null) RemoveArrows();
                // The bag is on: he runs for the edge and leaps as the roof goes up (cutscene), then the player has the fall.
                if (hasChute && onRoof && !leapt && driver.State == VehicleInteractionState.OnFoot && PlayerReady())
                {
                    leapt = true;
                    yield return LeapCutscene();
                    if (freeFall != null) freeFall.SlowFall = data.guideFallSpeed;
                    lastY = driver.transform.position.y;
                    continue;
                }
                if (leapt) GuideParachute(parachute, ref opened, ref steerGuide, dt);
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
                MissionHud.SetObjective(onRoof && !leapt ? (hasChute ? data.objectiveJump : data.objectiveParachute) : leapt && !opened && hasChute ? data.objectiveOpen : data.objectiveLand2);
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
            if (freeFall != null) freeFall.SlowFall = 0f;
            CloseGuide();
            RemoveArrows();
            if (parachutePickup != null) { Destroy(parachutePickup); parachutePickup = null; }
            if (failure != null && !exploded) { exploded = true; StartCoroutine(Explode()); }
        }

        // Jason sprints across the roof and leaps off the edge, and the roof goes up behind him: beside him, at the edge, then from
        // out in the air in slow motion. The player gets him back in the middle of the fall.
        private IEnumerator LeapCutscene()
        {
            MissionHud.SetWarning(null);
            MissionHud.HideMeter();
            MissionHud.SetObjective("");
            Transform jason = driver.transform;
            Vector3 dir = Quaternion.Euler(0f, data.leapYaw, 0f) * Vector3.forward, right = Vector3.Cross(Vector3.up, dir);
            Vector3 edge = data.leapPoint;
            Vector3 from = Ground(edge - dir * data.leapRunUp);
            Camera cam = BeginCutscene();
            cam.fieldOfView = 50f;
            GamePlayer.Current.Teleport(from, data.leapYaw);
            CutscenePose pose = data.runClip != null ? CutscenePose.On(jason) : null;
            if (pose != null) pose.Loop(data.runClip, 0.05f);
            CutsceneRunner runner = CutsceneRunner.On(jason);
            runner.Run(dir, data.leapRunSpeed);

            // The run: alongside and a little ahead of him, then past him at the edge.
            float limit = data.leapRunUp / data.leapRunSpeed + 1.5f;
            Vector3 edgeCam = edge - dir * 1.5f + right * 5.5f + Vector3.up * 0.7f;
            for (float t = 0f; t < limit; t += Time.deltaTime)
            {
                float toEdge = Vector3.Dot(edge - jason.position, dir);
                if (toEdge < 0.45f || !PlayerAlive()) break;
                Vector3 chest = jason.position + Vector3.up * 1.15f;
                if (toEdge > data.leapRunUp * 0.42f) Frame(cam, jason.position + dir * 4.2f + right * 2.6f + Vector3.up * 0.9f, chest);
                else Frame(cam, edgeCam, chest);
                yield return null;
            }
            if (pose != null) pose.Stop();
            runner.Leap(data.leapRunSpeed + 1f, 5.5f);
            exploded = true;
            StartCoroutine(Explode());

            // The leap, from out in front of the edge and a little below it.
            Vector3 airCam = edge + dir * 15f + right * 5f - Vector3.up * 1.5f;
            SetSlowMotion(true);
            for (float t = 0f; t < LeapShotSeconds && !skipRequested && PlayerAlive(); t += Time.unscaledDeltaTime)
            {
                if (t > LeapShotSeconds * 0.62f) SetSlowMotion(false);
                Frame(cam, airCam + dir * t, jason.position + Vector3.up * 0.8f);
                yield return null;
            }
            SetSlowMotion(false);
            // Well clear of the building before he is the player's.
            for (float t = 0f; t < 1.5f && PlayerAlive() && Vector3.Dot(jason.position - edge, dir) < 7f; t += Time.deltaTime)
            {
                Frame(cam, airCam + dir * LeapShotSeconds, jason.position + Vector3.up * 0.8f);
                yield return null;
            }
            runner.Stop();
            EndCutscene();
        }

        private const float LeapShotSeconds = 2.6f;
        private const float SlowMotionScale = 0.4f;

        private void SetSlowMotion(bool on)
        {
            if (on == slowMotion) return;
            if (on)
            {
                if (!Mathf.Approximately(Time.timeScale, 1f)) return;   // a menu or something else has it
                Time.timeScale = SlowMotionScale;
            }
            else if (Mathf.Approximately(Time.timeScale, SlowMotionScale)) Time.timeScale = 1f;
            slowMotion = on;
        }

        // How to open the parachute (the button glows, or the key on a PC), then how to steer it.
        private void GuideParachute(PlayerParachute parachute, ref bool opened, ref float steerGuide, float dt)
        {
            if (parachute == null) return;
            bool touch = GameInput.MobileControls;
            if (!opened)
            {
                if (parachute.IsGliding)
                {
                    opened = true;
                    steerGuide = SteerGuideSeconds;
                    if (guide != null) guide.ClearHints();
                    Guide().Prompt(data.guideSteer, touch ? data.guideSteerTouch : data.guideSteerKey);
                }
                else if (!parachute.HasParachute) CloseGuide();
                else if (guide == null)
                {
                    Guide().Prompt(data.guideOpen, touch ? data.guideOpenTouch : data.guideOpenKey);
                    // The game's own button (or its key hint on a PC) glows.
                    var view = FindFirstObjectByType<ParachuteButtonView>(FindObjectsInactive.Include);
                    if (view != null && touch) guide.GlowOn(view.TouchButton);
                    else if (view != null) guide.GlowOn(view.KeyHint, null, TutorialOverlay.GlowShape.Box);
                }
            }
            else if (guide != null)
            {
                steerGuide -= dt;
                if (steerGuide <= 0f || !parachute.IsGliding) CloseGuide();
            }
            if (guide != null) guide.SetShown(!GamePlayer.MenuOpen);
        }

        private const float SteerGuideSeconds = 12f;

        private TutorialOverlay Guide()
        {
            if (guide == null) guide = TutorialOverlay.Create(transform, "Parachute Guide");
            return guide;
        }

        private void CloseGuide()
        {
            if (guide != null) Destroy(guide.gameObject);
            guide = null;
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

        // 1. No phone call: the Don waits at the Royal Aces (the "EM" icon, like his other jobs) and tells Jason in person.
        private IEnumerator DonMeeting()
        {
            var club = FindFirstObjectByType<ShowroomRaceMission>(FindObjectsInactive.Include);
            ShowroomRaceMissionData at = club != null ? club.Data : null;
            var chapter3 = FindFirstObjectByType<HitListMission>(FindObjectsInactive.Include);
            GameObject em = chapter3 != null && chapter3.Data != null ? chapter3.Data.meetingMarkerPrefab : null;
            if (at == null)
            {
                Debug.LogWarning($"[{nameof(BetrayalMission)}] No Chapter 5 (Royal Aces positions): the Don phones instead.", this);
                yield return PhoneCall(data.callerName, data.callLines, afterMissionJustDone ? data.callDelay : Mathf.Min(6f, data.callDelay), data.ringSeconds, data.callRetryDelay);
                yield break;
            }
            yield return FreeRoamSeconds(afterMissionJustDone ? 8f : 2f);
            MissionHud.ShowNotification(data.notificationCaller, MeetingNotice);
            if (meetDon == null) meetDon = SpawnNpc(data.emelioPrefab, at.emelioPosition, at.emelioYaw, "Mission Don Emelio (Royal Aces)");
            if (meetDex == null) meetDex = SpawnNpc(data.dexPrefab, at.dexPosition, at.dexYaw, "Mission Dex (Royal Aces)");
            KeepCrowdAway(meetDon);
            meetMarker = ShowMarker(meetMarker, em, at.jasonStandPosition);
            yield return WaitAtMeeting(at.emelioPosition, at.meetingRadius, at.objectiveMeeting, at.objectiveTalk, 12f, meetDon, meetDex);
            HideMarker(meetMarker);

            Vector3 stand = Ground(at.jasonStandPosition);
            GamePlayer.Current.Teleport(stand, Yaw(stand, at.emelioPosition));
            Camera cam = BeginCutscene();
            Transform jason = driver.transform;
            Transform jasonHead = Head(jason);
            MissionNpc[] cast = { meetDon, meetDex };
            foreach (MissionNpc npc in cast) if (npc != null) { npc.Play(MissionNpc.IdleState); npc.LookAt(jasonHead); }
            if (meetDon != null) Face(meetDon.transform, stand);
            skipRequested = false;
            for (int i = 0; i < data.callLines.Length && !skipRequested; i++)
            {
                MissionLine line = data.callLines[i];
                MissionNpc speaker = IsSpeaker(line, "EMELIO") ? meetDon : IsSpeaker(line, "DEX") ? meetDex : null;
                foreach (MissionNpc npc in cast) if (npc != null) npc.Play(npc == speaker ? MissionNpc.TalkState : MissionNpc.ListenState);
                if (i == 0) FrameWide(cam, at.establishingCamera, at.establishingLookAt, jason, At(meetDon), At(meetDex));
                else if (speaker != null) MissionShotCamera.FrameOverShoulder(cam, jason, speaker.transform, Head(speaker.transform));
                else if (meetDon != null) MissionShotCamera.FrameOverShoulder(cam, meetDon.transform, jason, jasonHead);
                yield return ShowLine(line);
            }
            StopVoice();
            MissionHud.ClearLine();
            EndCutscene();
            // They stay at the club until Jason has gone.
            foreach (MissionNpc npc in cast)
                if (npc != null) { npc.Play(MissionNpc.IdleState); npc.LookAt(null); StartCoroutine(RemoveWhenAway(npc.gameObject)); }
            meetDon = meetDex = null;
            if (meetMarker != null) Destroy(meetMarker);
            meetMarker = null;
        }

        private const string MeetingNotice = "The Don wants you at the Royal Aces. Look for EM on your map.";

        private IEnumerator RemoveWhenAway(GameObject go)
        {
            var wait = new WaitForSeconds(2f);
            while (go != null && driver != null && Flat(driver.transform.position - go.transform.position) < 60f) yield return wait;
            if (go != null) Destroy(go);
        }

        private IEnumerator Ending()
        {
            yield return new WaitForSeconds(1.2f);
            Camera cam = BeginCutscene();
            Frame(cam, data.endingCamera, data.endingLookAt);
            StartCoroutine(Explode());   // he was still landing when it went up: the shot shows more of it
            foreach (MissionLine line in data.endingLines)
            {
                if (skipRequested) break;
                yield return ShowLine(line);
            }
            if (!skipRequested) yield return new WaitForSeconds(0.8f);
            // A blink, and he is back on his feet on a footpath somewhere in the city, far from the tower.
            MissionHud.ClearLine();
            MissionHud.Fade(1f, 0.35f);
            yield return new WaitForSeconds(0.45f);
            if (PlayerAlive() && driver.State == VehicleInteractionState.OnFoot && TryFindFootpath(out Vector3 spot, out float yaw))
            {
                driver.GetComponent<PlayerParachute>()?.TakeOff();
                GamePlayer.Current.Teleport(spot, yaw);
            }
            yield return new WaitForSeconds(0.5f);
            EndCutscene();
            MissionHud.Fade(0f, 0.6f);
        }

        // A random open spot on a pavement beside a road (the city's "people stand and talk" spots), well away from the tower.
        private bool TryFindFootpath(out Vector3 spot, out float yaw)
        {
            spot = Vector3.zero;
            yaw = 0f;
            var spots = MiaRideMission.Instance != null ? MiaRideMission.Instance.spots : null;
            if (spots == null || spots.spots == null || RoadNetwork.Instance == null) return false;
            var candidates = new List<Vector3>();
            foreach (var s in spots.spots)
                if (s.kind == OpenworldCrime.Pedestrians.AmbientSpotKind.Talk && Flat(s.position - data.leapPoint) > 250f) candidates.Add(s.position);
            for (int tries = 0; tries < 40 && candidates.Count > 0; tries++)
            {
                int i = UnityEngine.Random.Range(0, candidates.Count);
                Vector3 c = Ground(candidates[i]);
                candidates.RemoveAt(i);
                if (!RoadNetwork.Instance.TryFindNearest(c, out RoadNetwork.RoadPoint road)) continue;
                float toRoad = Flat(road.position - c);
                if (toRoad < 3f || toRoad > 12f) continue;
                if (Physics.CheckCapsule(c + Vector3.up * 0.4f, c + Vector3.up * 1.6f, 0.4f, ~(1 << 2), QueryTriggerInteraction.Ignore)) continue;
                spot = c;
                yaw = Yaw(c, road.position);   // facing the street
                return true;
            }
            return false;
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
            retrying = true;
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
            MissionHud.PoliceInMission = false;
            ReleaseCommon();
            SetSlowMotion(false);
            CloseGuide();
            RemoveArrows();
            if (!closing && driver != null)
            {
                // A restart in the middle of a cutscene: Jason is himself again.
                var pose = driver.GetComponentInChildren<CutscenePose>();
                if (pose != null) pose.Stop(true);
                var runner = driver.GetComponent<CutsceneRunner>();
                if (runner != null) runner.Stop();
                var fall = driver.GetComponent<PlayerFreeFall>();
                if (fall != null) fall.SlowFall = 0f;
            }
            if (jeep != null && jeep.TryGetComponent(out RCC_CarControllerV3 car)) car.externalController = false;
            if (escapeRoutine != null) { StopCoroutine(escapeRoutine); escapeRoutine = null; }
            if (objectiveMarker != null) objectiveMarker.transform.SetParent(null, true);
            DropJeep();
            DropHeli();
            if (jet != null) Destroy(jet.gameObject);
            jet = null;
            if (escapeHeli != null) Destroy(escapeHeli.gameObject);
            escapeHeli = null;
            HideSceneHelicopter(false);
            foreach (MissionNpc npc in new[] { emelio, dex, rat, meetDon, meetDex }) if (npc != null) Destroy(npc.gameObject);
            emelio = dex = rat = meetDon = meetDex = null;
            if (meetMarker != null) Destroy(meetMarker);
            meetMarker = null;
            if (objectiveMarker != null) Destroy(objectiveMarker);
            objectiveMarker = null;
            if (helideck != null) Destroy(helideck);
            helideck = null;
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

        /// <summary>This chapter's data (the air unlock borrows its helicopter prefab). In builds too.</summary>
        public BetrayalMissionData Data => data;

#if UNITY_EDITOR
        public void EditorSetup(BetrayalMissionData missionData) => data = missionData;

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
