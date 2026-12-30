using System;
using System.Collections;
using System.Collections.Generic;
using OpenworldCrime.Economy;
using OpenworldCrime.Interiors;
using OpenworldCrime.Player;
using OpenworldCrime.Vehicles;
using OpenworldCrime.Weapons;
using UnityEngine;

namespace OpenworldCrime.Story.Missions
{
    using PlayerManager = OpenworldCrime.Player.PlayerManager; // SharedAssets has a global PlayerManager

    /// <summary>
    /// Chapter 3, "The List" (scene-level mission controller under ///Manager///, not a Singleton). After the boat job
    /// (Chapter 2) is passed, as Jason:
    /// 1. Mia calls and asks for a ride: Hamza's MiaRideMission plays with the story's lines (<see cref="MiaRideStoryCall"/>);
    ///    on the way Jason tells her about the stranger and Don Emelio; she ends with "Take care. We have a lot to do here.";
    /// 2. a phone notification and the "emilioMission" map marker: Ruiz waits there. Cutscene: three men must go, Jason needs a gun
    ///    (Ruiz hands over cash if he cannot afford one);
    /// 3. the gun shops open for good (<see cref="StoryProgress.UnlockGunShop"/>, GPS to the nearest): buy a gun;
    /// 4. three targets at spread-out places, each with a red marker; the third has armed guards who shoot back when alerted;
    ///    targets run when shot at. All three dead: MISSION PASSED, reward, story progress saved.
    /// From the gun shop on, dying fails the mission: MISSION FAILED and a retry from the last checkpoint (Meeting done / Gun bought),
    /// targets already killed stay dead (<see cref="StoryProgress.GetMissionFlags"/>). What it shows goes through
    /// <see cref="MissionHud"/>; everything it spawns comes from <see cref="HitListMissionData"/> and is removed again.
    /// Installed at run time by <see cref="OpenworldCrime.Gameplay.GameplayRuntimeAddons"/> from a Resources prefab.
    /// </summary>
    [DisallowMultipleComponent]
    public class HitListMission : MonoBehaviour
    {
        /// <summary>Where a (re)start begins.</summary>
        public enum Checkpoint { MiaCall = 0, Meeting = 1, GunShop = 2, Targets = 3 }

        public const string ResourcePath = "Story/HitListMission";

        [SerializeField] private HitListMissionData data;
        [Tooltip("PlayableCharacter id of the character who plays this mission.")]
        [SerializeField] private string characterId = "jason";

        public static event Action<HitListMission> OnMissionStarted;
        public static event Action<HitListMission, string> OnMissionFailed;

        public Checkpoint CurrentCheckpoint { get; private set; }
        /// <summary>True from the gun shop step to the end (the part that can fail).</summary>
        public bool IsRunning { get; private set; }
        /// <summary>The player has something of this chapter to do: the meeting too (it cannot fail, so IsRunning is still false).</summary>
        public bool InProgress => IsRunning || (runRoutine != null && CurrentCheckpoint == Checkpoint.Meeting);
        public int Killed { get; private set; }

        private const string SwitchBlockedReason = "Finish Don Emelio's job first";

        private sealed class Group
        {
            public int index;
            public MissionHostile target;
            public readonly List<MissionHostile> guards = new List<MissionHostile>();
            public GameObject marker;
            public readonly List<GameObject> guardBlips = new List<GameObject>();
            public bool alerted;
        }

        private GameObject hud;
        private MissionNpc contact;
        private GameObject meetingMarker;
        private readonly List<Group> groups = new List<Group>();
        private readonly MissionShotCamera shots = new MissionShotCamera();
        private MiaRideStoryCall miaCall;

        private PlayerVehicleInteraction driver;
        private PlayerManager playerManager;
        private PlayerCombatController combat;
        private PlayerArsenal arsenal;
        private Animator playerAnimator;
        private string failure;
        private Coroutine runRoutine, startRoutine;
        private bool skipRequested, advanceRequested, gunBought, waypointSet;
        private bool afterMissionJustDone;

        // ------------------------------------------------------------------ start-up

        private void Start()
        {
            if (data == null)
            {
                Debug.LogError($"[{nameof(HitListMission)}] No mission data on '{name}'.", this);
                enabled = false;
                return;
            }
            // One mission screen for all story missions: made here only when no other mission made one.
            if (data.hudPrefab != null && FindFirstObjectByType<MissionHudView>(FindObjectsInactive.Include) == null) hud = Instantiate(data.hudPrefab);
            miaCall = new MiaRideStoryCall(RideLines());
            startRoutine = StartCoroutine(WaitForStart());
        }

        private void OnEnable()
        {
            MissionHud.OnSkipPressed += HandleSkip;
            MissionHud.OnTapPressed += HandleTap;
            StoryProgress.OnMissionCompleted += HandleStoryMissionCompleted;
        }

        private AudioSource voiceSource;

        private void OnDisable()
        {
            MissionHud.OnSkipPressed -= HandleSkip;
            MissionHud.OnTapPressed -= HandleTap;
            StoryProgress.OnMissionCompleted -= HandleStoryMissionCompleted;
            Unwatch();
        }

        private void OnDestroy()
        {
            Cleanup();
            miaCall?.Restore();
            if (hud != null) Destroy(hud);
        }

        private void HandleSkip() => skipRequested = true;
        private void HandleTap() => advanceRequested = true;

        private void HandleStoryMissionCompleted(string missionId)
        {
            if (data != null && missionId == data.afterMissionId) afterMissionJustDone = true;
        }

        public HitListMissionData Data => data;

        private IEnumerator WaitForStart()
        {
            // Saved progress from before the clothes stores opened here: past Mia's ride means they are open.
            if (StoryProgress.IsMissionDone(data.missionId) || StoryProgress.GetMissionCheckpoint(data.missionId) > (int)Checkpoint.MiaCall)
                ShopStoryLock.Unlock(ShopStoryLock.Kind.Clothing);
            if (StoryProgress.IsMissionDone(data.missionId)) yield break;
            var poll = new WaitForSecondsRealtime(1f);
            while (!StoryProgress.IsMissionDone(data.afterMissionId)) yield return poll;
            while (OpenworldCrime.UI.Menu.LoadingScreen.CoversGame) yield return poll;
            while (!PlayerReady()) yield return poll;
            startRoutine = null;
            Begin((Checkpoint)StoryProgress.GetMissionCheckpoint(data.missionId));
        }

        /// <summary>(Re)starts at a checkpoint (stops what is running first). Testing: Tools > OpenworldCrime > Story > Chapter 3.</summary>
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
            Save(checkpoint);

            if (checkpoint == Checkpoint.MiaCall)
            {
                // The "EM" icon where Don Emelio's jobs start, shown on the map (once), then Mia's call.
                yield return EmIconGuide();
                yield return MiaRide();
                Save(Checkpoint.Meeting);
                checkpoint = Checkpoint.Meeting;
            }
            if (checkpoint == Checkpoint.Meeting)
            {
                // After her ride: her own "M" icon for more rides (once), then on to Ruiz at the "EM" icon.
                yield return MiaIconGuide();
                yield return Meeting();
                Save(Checkpoint.GunShop);
                checkpoint = Checkpoint.GunShop;
            }

            // From here on it is a mission that can fail.
            IsRunning = true;
            CharacterSwitcher.BlockedReason = SwitchBlockedReason;
            Watch();
            OnMissionStarted?.Invoke(this);
            if (checkpoint == Checkpoint.GunShop)
            {
                yield return BuyGun();
                if (failure != null) { yield return Fail(); yield break; }
                Save(Checkpoint.Targets);
            }
            yield return Targets();
            if (failure != null) { yield return Fail(); yield break; }
            Complete();
        }

        public const string EmGuideKey = "Tutorial.EmIconSeen", MiaGuideKey = "Tutorial.MiaIconSeen";

        // Where Jason meets Ruiz: in front of him.
        private Vector3 MeetingStand() => Ground(data.meetingPosition) + Quaternion.Euler(0f, data.meetingYaw, 0f) * Vector3.forward * 1.6f;

        // 0. Right after the boat job: the meeting marker is on the map already, and the map is opened on its "EM" icon.
        private IEnumerator EmIconGuide()
        {
            meetingMarker = ShowMarker(meetingMarker, data.meetingMarkerPrefab, MeetingStand());
            if (MapIconGuide.Seen(EmGuideKey)) yield break;
            yield return new WaitForSeconds(afterMissionJustDone ? 6f : 2f);   // after MISSION PASSED
            yield return MapGuide(MeetingStand(), "EM  -  DON EMELIO'S MISSIONS", "More jobs from the Don start at this icon", EmGuideKey);
        }

        // After Mia's ride: her "M" marker opens, and the map is opened on it.
        private IEnumerator MiaIconGuide()
        {
            meetingMarker = ShowMarker(meetingMarker, data.meetingMarkerPrefab, MeetingStand());
            StoryProgress.SetMiaMissionsUnlocked(true);
            MiaMissionMarker mia = MiaMissionMarker.Instance;
            if (mia == null || MapIconGuide.Seen(MiaGuideKey)) yield break;
            yield return new WaitForSeconds(1f);
            // Side activities are off during the mission, her marker too: shown while the map points at it.
            MiaMissionMarker.ShowForGuide = true;
            try { yield return MapGuide(mia.Position, "M  -  MIA'S MISSIONS", "Drive to this icon after jobs to give Mia a ride", MiaGuideKey); }
            finally { MiaMissionMarker.ShowForGuide = false; }
        }

        private IEnumerator MapGuide(Vector3 icon, string title, string text, string key)
        {
            var poll = new WaitForSeconds(0.5f);
            while (!PlayerReady() || PhoneUI.InCall || MissionHud.PoliceHold || MapTutorial.Running) yield return poll;
            MapIconGuide guide = MapIconGuide.Begin(gameObject, icon, title, text, key);
            // Coming to the "EM" marker ends it as well: the job there never waits for a tutorial.
            while (guide != null && !guide.Finished && !AtMeetingMarker()) yield return null;
            if (guide != null) Destroy(guide);
            yield return new WaitForSeconds(0.5f);
        }

        // 1. Mia calls (Hamza's ride with our lines). A missed call or a failed ride: she calls again a bit later.
        private IEnumerator MiaRide()
        {
            if (MiaRideStoryCall.Ride == null)
            {
                Debug.LogWarning($"[{nameof(HitListMission)}] No MiaRideMission in the scene: Mia's ride is skipped, the meeting comes next.", this);
                yield break;
            }
            float delay = afterMissionJustDone ? data.miaCallDelay : Mathf.Min(6f, data.miaCallDelay);
            while (true)
            {
                // Rings after a while, or as soon as he comes to the "EM" marker: his job starts after her ride, so she calls him there.
                for (float t = 0f; t < delay && !(t >= MarkerCallDelay && AtMeetingMarker()); )
                {
                    MiaFirstHint(AtMeetingMarker());
                    if (PlayerReady()) t += Time.deltaTime;
                    yield return null;
                }
                // (Once its own conditions allow: no stars, no other call, no paramedic job, ...)
                while (!PlayerReady() || !miaCall.TryCall())
                    for (float t = 0f; t < 1f; t += Time.deltaTime) { MiaFirstHint(AtMeetingMarker()); yield return null; }
                while (MiaRideStoryCall.Running)
                {
                    MiaFirstHint(PhoneUI.InCall && !PhoneUI.OnCall && AtMeetingMarker());
                    yield return null;
                }
                MiaFirstHint(false);
                bool done = miaCall.Completed;
                miaCall.Restore();
                if (done) break;
                delay = data.miaRetryDelay;
            }
            // She was dropped at a clothes store: the clothes stores open, with a few seconds on that store's door.
            bool opened = !ShopStoryLock.IsOpen(ShopStoryLock.Kind.Clothing);
            ShopStoryLock.Unlock(ShopStoryLock.Kind.Clothing);
            MiaRideMission ride = MiaRideStoryCall.Ride;
            if (opened && ride != null)
            {
                yield return new WaitForSeconds(0.5f);
                yield return ShowDoor(ride.StoreDoor, ride.StoreStop - ride.StoreDoor, "CLOTHES SHOP UNLOCKED", 3f, 4f);
            }
            yield return new WaitForSeconds(3f);
        }

        // Seconds at the "EM" marker before Mia rings (also between two calls there).
        private const float MarkerCallDelay = 2f;
        private bool miaHintShown;

        // On foot on the "EM" marker.
        private bool AtMeetingMarker()
        {
            if (meetingMarker == null || !PlayerReady() || driver.State != VehicleInteractionState.OnFoot) return false;
            Vector3 d = driver.transform.position - meetingMarker.transform.position;
            d.y = 0f;
            return d.sqrMagnitude <= data.contactRadius * data.contactRadius;
        }

        // Tells him why nothing starts at the marker yet.
        private void MiaFirstHint(bool show)
        {
            if (show == miaHintShown) return;
            miaHintShown = show;
            MissionHud.SetObjective(show ? "Answer Mia's call first. This job starts after her ride." : "");
        }

        // 2. The "emilioMission" marker and Ruiz: the briefing, and cash for the gun if Jason is short.
        private IEnumerator Meeting()
        {
            yield return new WaitForSeconds(0.5f);
            MissionHud.ShowNotification(data.notificationCaller, data.notificationText);
            if (contact == null) contact = SpawnNpc(data.contactPrefab, Ground(data.meetingPosition), Quaternion.Euler(0f, data.meetingYaw, 0f), "Mission Contact (Ruiz)");
            // The street crowd keeps clear of him (and of the briefing once the player is with him).
            if (contact != null && contact.GetComponent<CrowdKeepClear>() == null) contact.gameObject.AddComponent<CrowdKeepClear>();
            if (contact != null) contact.Play(MissionNpc.IdleState);
            Vector3 stand = (contact != null ? contact.transform.position + contact.transform.forward * 1.6f : data.meetingPosition);
            meetingMarker = ShowMarker(meetingMarker, data.meetingMarkerPrefab, stand);
            // Ruiz waits at the "EM" icon until Jason comes (no GPS route: he goes when he wants).
            yield return DonJobMeeting.Wait(PlayerReady, () => driver != null ? Head(driver.transform) : null, contact != null ? contact.transform.position : data.meetingPosition, data.contactRadius,
                data.objectiveMeeting, data.objectiveTalk, 9f, contact);
            HideMarker(meetingMarker);

            MissionLine[] lines = data.briefingLines;
            MoneyManager money = MoneyManager.Instance;
            int cheapest = CheapestGunPrice();
            bool shortOfCash = money != null && cheapest > 0 && money.Balance < cheapest && !OwnsAnyGun();
            if (shortOfCash && data.cashLines.Length > 0)
            {
                var all = new MissionLine[lines.Length + data.cashLines.Length];
                lines.CopyTo(all, 0);
                data.cashLines.CopyTo(all, lines.Length);
                lines = all;
            }
            yield return Dialogue(lines);
            if (shortOfCash && money != null) money.Add(Mathf.Max(data.gunMoney, cheapest) - money.Balance);
            yield return new WaitForSeconds(0.3f);
        }

        // 3. The gun shops open; GPS to the nearest; done once he owns a gun.
        private IEnumerator BuyGun()
        {
            StoryProgress.UnlockGunShop();
            if (contact != null) StartCoroutine(RemoveWhenAway(contact.gameObject));
            contact = null;
            gunBought = OwnsAnyGun();
            if (arsenal != null) arsenal.OnWeaponGranted += HandleWeaponGranted;
            ShopEntrance shop = NearestGunShop();
            if (!gunBought && shop != null) yield return ShowShop(shop);
            var interiors = InteriorTravelManager.Instance;
            while (failure == null && !gunBought)
            {
                bool inside = interiors != null && interiors.IsInside;
                MissionHud.SetObjective(inside ? data.objectiveBuy : data.objectiveGunShop);
                // Out again without a gun: the way to the shop is shown again.
                if (inside) ClearWaypoint();
                else if (shop != null) KeepWaypoint(shop.transform.position);
                yield return null;
            }
            if (arsenal != null) arsenal.OnWeaponGranted -= HandleWeaponGranted;
            ClearWaypoint();
            // The targets come once he is back on the street.
            while (failure == null && interiors != null && (interiors.IsInside || !PlayerReady()))
            {
                MissionHud.SetObjective(interiors.IsInside ? data.objectiveLeaveShop : "");
                yield return null;
            }
            MissionHud.SetObjective("");
            // His first gun: where his weapons are kept on the phone (once).
            if (failure == null)
                yield return PhoneAppGuide.Show(gameObject, PhoneAppGuide.InventoryApp, "INVENTORY  -  YOUR WEAPONS",
                    "Every gun you buy is here. Tap one to put it on your weapon circle (3 at most)", WeaponsGuideKey, () => failure != null);
        }

        public const string WeaponsGuideKey = "Tutorial.WeaponsAppSeen";

        // The gun shop has just opened: a few seconds on its door from the street, with its blip now on the map.
        private IEnumerator ShowShop(ShopEntrance shop)
        {
            yield return MissionHud.WhilePolice();
            if (!PlayerReady() || driver.State != VehicleInteractionState.OnFoot) yield break;
            Vector3 street = shop.ExitPoint.position - shop.transform.position;
            street.y = 0f;
            if (street.sqrMagnitude < 0.25f) street = shop.ExitPoint.forward;
            yield return ShowDoor(shop.transform.position, street, "GUN SHOP UNLOCKED", 2.2f, data.shopShotSeconds);
        }

        // A few seconds on a door that has just opened, from the street (a slow push in), on foot or in a car (held still).
        private IEnumerator ShowDoor(Vector3 door, Vector3 street, string title, float lookHeight, float seconds)
        {
            yield return MissionHud.WhilePolice();
            if (seconds <= 0f || !PlayerReady()) yield break;
            street.y = 0f;
            street = street.sqrMagnitude > 0.01f ? street.normalized : Vector3.forward;
            Vector3 look = door + Vector3.up * lookHeight;
            Vector3 from = MissionShotCamera.DoorPosition(door, street, look);

            var vehicle = driver != null && driver.State == VehicleInteractionState.InVehicle ? driver.CurrentVehicle as Component : null;
            var controller = vehicle != null ? vehicle.GetComponent<RCC_CarControllerV3>() : null;
            var body = vehicle != null ? vehicle.GetComponent<Rigidbody>() : null;
            bool wasKinematic = body != null && body.isKinematic;
            if (vehicle != null)
            {
                PlayerVehicleInteraction.SetExitLock(this, true, "");
                if (controller != null) controller.canControl = false;
                if (body != null && !wasKinematic)
                {
                    body.linearVelocity = Vector3.zero;
                    body.angularVelocity = Vector3.zero;
                    body.isKinematic = true;
                }
                holdingCar = true;
                heldCar = vehicle;
                heldBody = body != null && !wasKinematic ? body : null;
            }
            else
            {
                playerManager.SetInputLocked(true);
                if (playerManager.Combat != null) playerManager.Combat.SetCombatInputLocked(true);
            }
            MissionHud.SetObjective("");
            MissionHud.SetCutscene(true);
            Camera cam = shots.Begin(45f);
            MissionHud.ShowBanner(title, "It's on your map now", seconds);
            skipRequested = false;
            Vector3 end = Vector3.Lerp(from, look, 0.2f);
            for (float t = 0f; t < seconds && !skipRequested; t += Time.deltaTime)
            {
                cam.transform.position = Vector3.Lerp(from, end, Mathf.SmoothStep(0f, 1f, t / seconds));
                cam.transform.rotation = Quaternion.LookRotation(look - cam.transform.position, Vector3.up);
                yield return null;
            }
            shots.End();
            MissionHud.SetCutscene(false);
            if (vehicle == null)
            {
                playerManager.SetInputLocked(false);
                if (playerManager.Combat != null) playerManager.Combat.SetCombatInputLocked(false);
            }
            ReleaseHeldCar();
        }

        // The car held still for a door shot (let go at its end, or when the mission is stopped during it).
        private Component heldCar;
        private Rigidbody heldBody;
        private bool holdingCar;

        private void ReleaseHeldCar()
        {
            if (!holdingCar) return;
            holdingCar = false;
            if (heldBody != null) heldBody.isKinematic = false;
            var controller = heldCar != null ? heldCar.GetComponent<RCC_CarControllerV3>() : null;
            if (controller != null) controller.canControl = true;
            PlayerVehicleInteraction.SetExitLock(this, false);
            heldCar = null;
            heldBody = null;
        }

        private void HandleWeaponGranted(WeaponDefinition weapon) => gunBought = true;

        // 4. The three targets (the ones still alive), their guards and markers.
        private IEnumerator Targets()
        {
            if (!PlayerReady()) yield return new WaitUntil(PlayerReady);
            int flags = StoryProgress.GetMissionFlags(data.missionId);
            Killed = 0;
            for (int i = 0; i < data.targets.Length; i++)
            {
                if ((flags & (1 << i)) != 0) { Killed++; continue; }
                SpawnGroup(i);
            }
            if (combat != null) combat.OnShot += HandlePlayerShot;
            yield return new WaitForSeconds(0.8f);
            if (!string.IsNullOrEmpty(data.targetsText)) MissionHud.ShowNotification(data.notificationCaller, data.targetsText);
            MissionHud.SetObjective(data.objectiveTargets);
            MissionHud.SetCounter(Killed, data.targets.Length, data.counterLabel);

            float nextGuide = 0f;
            while (failure == null && Killed < data.targets.Length)
            {
                // GPS to one target at a time, in list order (Big Sal, the main one, last); again when he has run far.
                if (Time.time >= nextGuide)
                {
                    nextGuide = Time.time + 1f;
                    MissionHostile next = NextTarget();
                    if (next != null) KeepWaypoint(next.transform.position, 15f);
                }
                if (driver != null)
                {
                    Vector3 p = driver.transform.position;
                    bool slow = driver.State == VehicleInteractionState.OnFoot || PlayerSpeed() < 6f;
                    foreach (Group g in groups)
                    {
                        if (g.alerted || g.target == null || g.target.IsDead || !slow) continue;
                        // The target sees him coming (he runs, or fights when armed) ...
                        if (Flat(p - g.target.transform.position) < data.targetNoticeRadius) { AlertGroup(g, p); continue; }
                        // ... and guards spot him when he walks (or rolls) right up to them.
                        foreach (MissionHostile guard in g.guards)
                            if (guard != null && !guard.IsDead && Flat(p - guard.transform.position) < data.guardNoticeRadius) { AlertGroup(g, p); break; }
                    }
                }
                yield return null;
            }
            if (combat != null) combat.OnShot -= HandlePlayerShot;
            ClearWaypoint();
            if (failure != null || !MissionHud.PoliceHold) yield break;
            // All dead but the police are on him: passed once he has lost them. The job is done, so nothing fails it any more.
            Unwatch();
            MissionHud.SetCounter(0, 0);
            yield return MissionHud.WhilePolice(PlayerReady);
        }

        // The first target on the list still alive.
        private MissionHostile NextTarget()
        {
            foreach (Group g in groups)
                if (g.target != null && !g.target.IsDead) return g.target;
            return null;
        }

        private void SpawnGroup(int index)
        {
            HitListTarget spec = data.targets[index];
            if (spec.prefab == null) { Debug.LogWarning($"[{nameof(HitListMission)}] Target {index + 1} has no prefab.", this); return; }
            var g = new Group { index = index };
            Vector3 feet = spec.activity == MissionHostile.Activity.Sit ? spec.position - Vector3.up * spec.seatDrop : Ground(spec.position);
            g.target = Instantiate(spec.prefab, feet, Quaternion.Euler(0f, spec.yaw, 0f));
            g.target.name = "Target " + (index + 1) + " (" + spec.name + ")";
            g.target.Setup(MissionHostile.Role.Target, spec.activity, spec.health);
            g.target.SetPlayer(driver != null ? driver.transform : null);
            g.target.OnDied += HandleHostileDied;
            g.target.OnAttacked += HandleHostileAttacked;
            if (data.targetMarkerPrefab != null)
            {
                g.marker = Instantiate(data.targetMarkerPrefab, g.target.transform, false);
                g.marker.name = data.targetMarkerPrefab.name;
                g.marker.transform.localPosition = Vector3.up * (spec.activity == MissionHostile.Activity.Sit ? 0.1f : 0.35f);
            }
            foreach (HitListGuard gs in spec.guards)
            {
                if (gs.prefab == null) continue;
                MissionHostile guard = Instantiate(gs.prefab, Ground(OutsideWalls(spec.position, spec.position + gs.offset)), Quaternion.Euler(0f, gs.yaw, 0f));
                guard.name = "Guard " + (g.guards.Count + 1) + " of " + spec.name;
                guard.Setup(MissionHostile.Role.Guard, gs.activity, 0);
                guard.SetPlayer(driver != null ? driver.transform : null);
                guard.OnAttacked += HandleHostileAttacked;
                guard.OnDied += HandleGuardDied;
                g.guards.Add(guard);
                if (data.guardBlipPrefab != null)
                {
                    GameObject blip = Instantiate(data.guardBlipPrefab, guard.transform, false);
                    blip.name = data.guardBlipPrefab.name;
                    g.guardBlips.Add(blip);
                }
            }
            groups.Add(g);
        }

        private void HandleHostileAttacked(MissionHostile who, Vector3 from)
        {
            Group g = GroupOf(who);
            if (g != null) AlertGroup(g, from);
        }

        private void HandlePlayerShot(Invector.vShooter.vShooterWeapon weapon)
        {
            if (driver == null) return;
            Vector3 p = driver.transform.position;
            foreach (Group g in groups)
                if (!g.alerted && g.target != null && Flat(p - g.target.transform.position) < data.hearShotRadius) AlertGroup(g, p);
        }

        private void AlertGroup(Group g, Vector3 from)
        {
            g.alerted = true;
            if (g.target != null && !g.target.IsDead) g.target.Alert(from);
            foreach (MissionHostile guard in g.guards) if (guard != null && !guard.IsDead) guard.Alert(from);
        }

        private void HandleHostileDied(MissionHostile who)
        {
            Group g = GroupOf(who);
            if (g == null) return;
            if (g.marker != null) { Destroy(g.marker); g.marker = null; }
            // The guards fight on (they were alerted by the shot), the kill counts at once.
            AlertGroup(g, driver != null ? driver.transform.position : who.transform.position);
            int flags = StoryProgress.GetMissionFlags(data.missionId) | (1 << g.index);
            StoryProgress.SetMissionFlags(data.missionId, flags);
            Killed++;
            MissionHud.SetCounter(Killed, data.targets.Length, data.counterLabel);
            string text = data.targets[g.index].killedText;
            if (Killed < data.targets.Length && !string.IsNullOrEmpty(text)) MissionHud.ShowNotification(data.notificationCaller, text);
        }

        private void HandleGuardDied(MissionHostile who)
        {
            Group g = GroupOf(who);
            if (g == null) return;
            int i = g.guards.IndexOf(who);
            if (i >= 0 && i < g.guardBlips.Count && g.guardBlips[i] != null) { Destroy(g.guardBlips[i]); g.guardBlips[i] = null; }
        }

        private Group GroupOf(MissionHostile who)
        {
            foreach (Group g in groups) if (g.target == who || g.guards.Contains(who)) return g;
            return null;
        }

        private void Complete()
        {
            MissionHud.SetObjective("");
            MissionHud.SetCounter(0, 0);
            StoryProgress.CompleteMission(data.missionId);
            var money = MoneyManager.Instance;
            if (money != null) money.Add(data.reward);
            MissionHud.ShowBanner("MISSION PASSED", data.title + "   +$" + data.reward.ToString("N0"), 4.5f);
            if (!string.IsNullOrEmpty(data.passedText)) StartCoroutine(NotifyLater(data.passedText, 5f));
            Unwatch();
            IsRunning = false;
            CharacterSwitcher.BlockedReason = null;
            runRoutine = StartCoroutine(TidyUpWhenAway());
        }

        private IEnumerator NotifyLater(string text, float seconds)
        {
            yield return new WaitForSeconds(seconds);
            MissionHud.ShowNotification(data.notificationCaller, text);
        }

        // The bodies stay until the player has moved on.
        private IEnumerator TidyUpWhenAway()
        {
            var wait = new WaitForSeconds(2f);
            float waited = 0f;
            while (driver != null && waited < 240f && AnyBodyWithin(driver.transform.position, 120f)) { waited += 2f; yield return wait; }
            Cleanup();
            runRoutine = null;
        }

        private bool AnyBodyWithin(Vector3 p, float radius)
        {
            foreach (Group g in groups)
            {
                if (g.target != null && Flat(p - g.target.transform.position) < radius) return true;
                foreach (MissionHostile guard in g.guards) if (guard != null && Flat(p - guard.transform.position) < radius) return true;
            }
            return false;
        }

        private IEnumerator RemoveWhenAway(GameObject go)
        {
            var wait = new WaitForSeconds(2f);
            while (go != null && driver != null && Flat(driver.transform.position - go.transform.position) < 60f) yield return wait;
            if (go != null) Destroy(go);
        }

        private IEnumerator Fail()
        {
            string reason = failure;
            OnMissionFailed?.Invoke(this, reason);
            shots.End();
            if (playerManager != null) playerManager.SetInputLocked(false);
            if (playerManager != null && playerManager.Combat != null) playerManager.Combat.SetCombatInputLocked(false);
            if (combat != null) combat.OnShot -= HandlePlayerShot;
            if (arsenal != null) arsenal.OnWeaponGranted -= HandleWeaponGranted;
            ClearWaypoint();
            MissionHud.ClearLine();
            MissionHud.SetCutscene(false);
            MissionHud.SetObjective("");
            MissionHud.SetCounter(0, 0);
            MissionHud.ShowBanner("MISSION FAILED", reason, 4f);
            yield return new WaitForSeconds(4.5f);
            // Dead: the hospital brings him back first (HospitalRespawn); the retry waits for him on his feet.
            float waited = 0f;
            while (!PlayerReady() && waited < 60f) { waited += Time.deltaTime; yield return null; }
            Cleanup();
            yield return new WaitForSeconds(1f);
            Begin((Checkpoint)StoryProgress.GetMissionCheckpoint(data.missionId));
        }

        // ------------------------------------------------------------------ failure

        private void Watch()
        {
            if (playerManager != null) { playerManager.OnStateChanged -= HandlePlayerState; playerManager.OnStateChanged += HandlePlayerState; }
        }

        private void Unwatch()
        {
            if (playerManager != null) playerManager.OnStateChanged -= HandlePlayerState;
        }

        private void HandlePlayerState(PlayerState state)
        {
            if (state == PlayerState.Dead && IsRunning && failure == null) failure = "You died";
        }

        // ------------------------------------------------------------------ dialogue

        private IEnumerator Dialogue(MissionLine[] lines)
        {
            if (contact == null || lines == null || lines.Length == 0) yield break;
            playerManager.SetInputLocked(true);
            if (playerManager.Combat != null) playerManager.Combat.SetCombatInputLocked(true);
            Vector3 toContact = contact.transform.position - driver.transform.position;
            toContact.y = 0f;
            if (toContact.sqrMagnitude > 0.01f) GamePlayer.Current.Teleport(driver.transform.position, Quaternion.LookRotation(toContact).eulerAngles.y);
            Vector3 toPlayer = -toContact;
            if (toPlayer.sqrMagnitude > 0.01f) contact.transform.rotation = Quaternion.LookRotation(toPlayer.normalized, Vector3.up);
            contact.LookAt(Head(driver.transform));
            Camera cam = shots.Begin();
            MissionHud.SetCutscene(true);
            skipRequested = false;
            for (int i = 0; i < lines.Length && !skipRequested; i++)
            {
                MissionLine line = lines[i];
                bool contactSpeaks = !line.speaker.Equals("JASON", StringComparison.OrdinalIgnoreCase);
                contact.Play(contactSpeaks ? MissionNpc.TalkState : MissionNpc.ListenState);
                Transform listener = contactSpeaks ? driver.transform : contact.transform;
                Transform speaker = contactSpeaks ? contact.transform : driver.transform;
                MissionShotCamera.FrameOverShoulder(cam, listener, speaker, Head(speaker));
                yield return ShowLine(line);
            }
            MissionVoice.Stop(voiceSource);
            MissionHud.ClearLine();
            MissionHud.SetCutscene(false);
            contact.Play(MissionNpc.IdleState);
            contact.LookAt(null);
            shots.End();
            playerManager.SetInputLocked(false);
            if (playerManager.Combat != null) playerManager.Combat.SetCombatInputLocked(false);
        }

        // One line on screen for its time; a tap moves on (not in the first moment, so one tap never skips two lines).
        private IEnumerator ShowLine(MissionLine line)
        {
            MissionHud.ShowLine(line.speaker, line.line);
            MissionVoice.Play(this, ref voiceSource, line);
            advanceRequested = false;
            for (float t = 0f; t < line.Duration && !skipRequested; t += Time.deltaTime)
            {
                if (advanceRequested && t > 0.4f) break;
                advanceRequested = false;
                yield return null;
            }
        }

        private string[] RideLines()
        {
            var lines = new string[data.rideLines.Length];
            for (int i = 0; i < lines.Length; i++) lines[i] = data.rideLines[i].speaker + ":  " + data.rideLines[i].line;
            return lines;
        }

        // ------------------------------------------------------------------ helpers

        private void Cleanup()
        {
            MissionVoice.Stop(voiceSource);
            shots.End();
            MiaFirstHint(false);
            ReleaseHeldCar();
            if (combat != null) combat.OnShot -= HandlePlayerShot;
            if (arsenal != null) arsenal.OnWeaponGranted -= HandleWeaponGranted;
            ClearWaypoint();
            foreach (Group g in groups)
            {
                if (g.target != null) { g.target.OnDied -= HandleHostileDied; g.target.OnAttacked -= HandleHostileAttacked; Destroy(g.target.gameObject); }
                foreach (MissionHostile guard in g.guards)
                    if (guard != null) { guard.OnAttacked -= HandleHostileAttacked; guard.OnDied -= HandleGuardDied; Destroy(guard.gameObject); }
            }
            groups.Clear();
            if (contact != null) Destroy(contact.gameObject);
            contact = null;
            if (meetingMarker != null) Destroy(meetingMarker);
            meetingMarker = null;
            if (IsRunning)
            {
                MissionHud.ClearLine();
                MissionHud.SetCutscene(false);
                MissionHud.SetObjective("");
                MissionHud.SetCounter(0, 0);
                CharacterSwitcher.BlockedReason = null;
            }
            Unwatch();
            IsRunning = false;
        }

        // Pinned: the GPS does not drop it on arrival, so the arrows are there again when he goes away. Again only when it moved.
        private void KeepWaypoint(Vector3 point, float moved = 6f)
        {
            if (WaypointSystem.Instance == null) return;
            WaypointSystem.Instance.KeepPinned(point, moved);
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

        private bool OwnsAnyGun()
        {
            if (arsenal == null || arsenal.Catalog == null) return false;
            foreach (WeaponDefinition w in arsenal.Catalog.Weapons)
                if (w.itemId >= 0 && w.category != WeaponCategory.Melee && arsenal.OwnsWeapon(w)) return true;
            return false;
        }

        private int CheapestGunPrice()
        {
            if (arsenal == null || arsenal.Catalog == null) return 0;
            int best = int.MaxValue;
            foreach (WeaponDefinition w in arsenal.Catalog.Weapons)
                if (w.itemId >= 0 && !w.hiddenInShop && w.category != WeaponCategory.Melee && w.price < best) best = w.price;
            return best == int.MaxValue ? 0 : best;
        }

        // Once, when the gun objective starts (no per-frame search).
        private ShopEntrance NearestGunShop()
        {
            ShopEntrance best = null;
            float bestDistance = float.MaxValue;
            Vector3 p = driver != null ? driver.transform.position : Vector3.zero;
            foreach (ShopEntrance e in FindObjectsByType<ShopEntrance>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            {
                if (e.InteriorSceneName != GunShopStoryLock.GunShopScene) continue;
                float d = Flat(e.transform.position - p);
                if (d < bestDistance) { bestDistance = d; best = e; }
            }
            return best;
        }

        private float PlayerSpeed()
        {
            if (driver == null || driver.State != VehicleInteractionState.InVehicle || !(driver.CurrentVehicle is Component c) || c == null) return 0f;
            var body = c.GetComponent<Rigidbody>();
            return body != null ? body.linearVelocity.magnitude : 0f;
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
            if (combat != null) combat.OnShot -= HandlePlayerShot;
            driver = t.GetComponent<PlayerVehicleInteraction>();
            playerManager = t.GetComponent<PlayerManager>();
            combat = t.GetComponent<PlayerCombatController>();
            arsenal = t.GetComponent<PlayerArsenal>();
            playerAnimator = t.GetComponentInChildren<Animator>();
            if (watching && playerManager != null) playerManager.OnStateChanged += HandlePlayerState;
            foreach (Group g in groups)
            {
                if (g.target != null) g.target.SetPlayer(t);
                foreach (MissionHostile guard in g.guards) if (guard != null) guard.SetPlayer(t);
            }
            return driver != null && playerManager != null;
        }

        private Transform Head(Transform character)
        {
            Animator animator = driver != null && character == driver.transform ? playerAnimator : character.GetComponentInChildren<Animator>();
            Transform head = animator != null && animator.isHuman ? animator.GetBoneTransform(HumanBodyBones.Head) : null;
            return head != null ? head : character;
        }

        private static MissionNpc SpawnNpc(MissionNpc prefab, Vector3 position, Quaternion rotation, string label)
        {
            if (prefab == null) return null;
            MissionNpc npc = Instantiate(prefab, position, rotation);
            npc.name = label;
            return npc;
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

        // A guard's spot seen from his boss at chest height: a wall in between (a building he would stand inside) brings him
        // back to this side of it, half a metre off the wall.
        private static Vector3 OutsideWalls(Vector3 from, Vector3 spot)
        {
            const int wallMask = ~((1 << 2) | (1 << 19));   // not Ignore Raycast, not vehicles
            Vector3 a = from + Vector3.up * 1.2f, b = spot + Vector3.up * 1.2f;
            Vector3 along = b - a;
            float length = along.magnitude;
            if (length < 0.01f || !Physics.Raycast(a, along / length, out RaycastHit hit, length + 0.4f, wallMask, QueryTriggerInteraction.Ignore))
                return spot;
            Vector3 safe = a + along / length * Mathf.Max(0f, hit.distance - 0.5f);
            return new Vector3(safe.x, spot.y, safe.z);
        }

#if UNITY_EDITOR
        public void EditorSetup(HitListMissionData missionData) => data = missionData;

        /// <summary>Testing: the player owns the cheapest gun (as if bought).</summary>
        public void DebugGrantCheapestGun()
        {
            if (!FindPlayer() || arsenal == null || arsenal.Catalog == null) return;
            WeaponDefinition cheapest = null;
            foreach (WeaponDefinition w in arsenal.Catalog.Weapons)
                if (w.itemId >= 0 && !w.hiddenInShop && w.category != WeaponCategory.Melee && (cheapest == null || w.price < cheapest.price)) cheapest = w;
            if (cheapest != null) arsenal.GrantWeapon(cheapest);
        }

        /// <summary>Testing: puts the player a short walk from a target (index 0..2).</summary>
        public void DebugTeleportNear(Vector3 point)
        {
            if (!FindPlayer() || driver.State != VehicleInteractionState.OnFoot) return;
            GamePlayer.Current.Teleport(Ground(point), 0f);
        }
#endif
    }
}
