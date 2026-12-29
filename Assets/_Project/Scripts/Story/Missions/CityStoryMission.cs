using System;
using System.Collections;
using OpenworldCrime.Interiors;
using OpenworldCrime.Player;
using OpenworldCrime.Police;
using OpenworldCrime.Vehicles;
using UnityEngine;

namespace OpenworldCrime.Story.Missions
{
    using PlayerManager = OpenworldCrime.Player.PlayerManager; // SharedAssets has a global PlayerManager

    /// <summary>
    /// What the later story missions played in the city (Chapter 5 "The Showroom", Chapter 6 "The Betrayal") share, so each
    /// mission script only holds its own steps: the played character (Jason) and whether he is free for a call, phone calls,
    /// subtitle lines with their voice slots (SKIP / tap to advance), lines over play, input lock, the pinned GPS waypoint,
    /// markers, NPC spawning and the "you died / you were busted" failure watch. Same behaviour as Chapters 2-4 (which keep
    /// their own copies). Not a Singleton: one component per mission, under ///Manager///.
    /// </summary>
    public abstract class CityStoryMission : MonoBehaviour
    {
        [Header("Player")]
        [Tooltip("PlayableCharacter id of the character who plays this mission.")]
        [SerializeField] protected string characterId = "jason";
        [Tooltip("Plays the lines' voice clips (when they have one); made at start-up when empty.")]
        [SerializeField] protected AudioSource voiceSource;

        /// <summary>True from the first step that can fail to the end.</summary>
        public bool IsRunning { get; protected set; }

        /// <summary>A recorded line starts on this source (the lip sync follows its loudness).</summary>
        public static event Action<AudioSource> OnVoiceStarted;

        protected readonly MissionShotCamera shots = new MissionShotCamera();
        protected PlayerVehicleInteraction driver;
        protected PlayerManager playerManager;
        protected Animator playerAnimator;
        /// <summary>Set by a failure source while <see cref="IsRunning"/>; the mission's run loop shows it and retries.</summary>
        protected string failure;
        protected bool skipRequested, advanceRequested, closing;

        private bool inputLocked, waypointSet, watching;
        private Coroutine barkRoutine;

        protected virtual void Awake()
        {
            if (voiceSource != null) return;
            voiceSource = gameObject.AddComponent<AudioSource>();
            voiceSource.playOnAwake = false;
            voiceSource.spatialBlend = 0f;
        }

        protected virtual void OnEnable()
        {
            MissionHud.OnSkipPressed += HandleSkip;
            MissionHud.OnTapPressed += HandleTap;
        }

        protected virtual void OnDisable()
        {
            MissionHud.OnSkipPressed -= HandleSkip;
            MissionHud.OnTapPressed -= HandleTap;
            Unwatch();
        }

        private void HandleSkip() => skipRequested = true;
        private void HandleTap() => advanceRequested = true;

        // ------------------------------------------------------------------ failure watch

        /// <summary>Dying or getting busted fails the mission while <see cref="IsRunning"/>.</summary>
        protected void Watch()
        {
            Unwatch();
            watching = true;
            if (playerManager != null) playerManager.OnStateChanged += HandlePlayerState;
            WantedManager.OnBusted += HandleBusted;
        }

        protected void Unwatch()
        {
            if (playerManager != null) playerManager.OnStateChanged -= HandlePlayerState;
            WantedManager.OnBusted -= HandleBusted;
            watching = false;
        }

        private void HandlePlayerState(PlayerState state)
        {
            // (A street race just starts again when he dies in it.)
            if (state == PlayerState.Dead && IsRunning && failure == null && !OpenworldCrime.Racing.RaceManager.HandlesDeath) failure = "You died";
        }

        private void HandleBusted()
        {
            if (IsRunning && failure == null) failure = "You were busted";
        }

        /// <summary>Sets the failure reason (first one wins) while the mission can fail.</summary>
        protected void FailWith(string reason)
        {
            if (IsRunning && failure == null) failure = reason;
        }

        /// <summary>The Don's job waits at its meeting (see <see cref="DonJobMeeting"/>).</summary>
        protected IEnumerator WaitAtMeeting(Vector3 meeting, float radius, string objective, string objectiveTalk, float talkRange, params MissionNpc[] crew) =>
            DonJobMeeting.Wait(PlayerReady, () => driver != null ? Head(driver.transform) : null, meeting, radius, objective, objectiveTalk, talkRange, crew);

        // ------------------------------------------------------------------ the player

        /// <summary>Jason is played, alive, on foot or driving, with no menu up.</summary>
        protected bool PlayerReady()
        {
            if (!FindPlayer()) return false;
            if (PlayableCharacter.CurrentId != characterId || GamePlayer.MenuOpen) return false;
            if (playerManager.CurrentState == PlayerState.Dead) return false;
            // Being arrested: the police still move him to the station.
            if (OpenworldCrime.Police.WantedManager.Instance != null && OpenworldCrime.Police.WantedManager.Instance.IsBustInProgress) return false;
            return driver.State == VehicleInteractionState.OnFoot || driver.State == VehicleInteractionState.InVehicle;
        }

        /// <summary>Jason is played and alive (also inside a menu-like place such as the showroom, or falling).</summary>
        protected bool PlayerAlive() => FindPlayer() && PlayableCharacter.CurrentId == characterId && playerManager.CurrentState != PlayerState.Dead;

        // The played character's components (looked up again after a character switch).
        protected bool FindPlayer()
        {
            IGamePlayer current = GamePlayer.Current;
            if (current == null) return false;
            Transform t = current.transform;
            if (driver != null && driver.transform == t) return true;
            if (watching && playerManager != null) playerManager.OnStateChanged -= HandlePlayerState;
            driver = t.GetComponent<PlayerVehicleInteraction>();
            playerManager = t.GetComponent<PlayerManager>();
            playerAnimator = t.GetComponentInChildren<Animator>();
            if (watching && playerManager != null) playerManager.OnStateChanged += HandlePlayerState;
            return driver != null && playerManager != null;
        }

        /// <summary>The vehicle Jason drives now (null on foot).</summary>
        protected IVehicleController PlayerVehicle => driver != null && driver.State == VehicleInteractionState.InVehicle ? driver.CurrentVehicle : null;

        // Free roam as Jason with nothing else on: no stars, no call or ride, no cutscene, no race / ambulance job, not inside.
        protected bool CanCall()
        {
            if (!PlayerReady() || PhoneUI.Instance == null || PhoneUI.InCall || MiaRideStoryCall.Running) return false;
            if (MissionHud.IsCutsceneOn || WantedManager.IsPlayerWanted) return false;
            if (OpenworldCrime.UI.Menu.LoadingScreen.CoversGame || OpenworldCrime.Racing.RaceManager.IsRaceActive) return false;
            if (AmbulanceMission.Instance != null && AmbulanceMission.Instance.Running) return false;
            InteriorTravelManager interiors = InteriorTravelManager.Instance;
            return interiors == null || !interiors.IsInside;
        }

        // Free-roam seconds as Jason (paused while he is not ready: dead, another character, a menu).
        protected IEnumerator FreeRoamSeconds(float seconds)
        {
            float t = 0f;
            while (t < seconds)
            {
                if (PlayerReady()) t += Time.deltaTime;
                yield return null;
            }
        }

        protected void LockPlayer(bool locked)
        {
            inputLocked = locked;
            if (playerManager == null) return;
            playerManager.SetInputLocked(locked);
            if (playerManager.Combat != null) playerManager.Combat.SetCombatInputLocked(locked);
        }

        protected bool InputLocked => inputLocked;

        /// <summary>Out of the vehicle at a spot (instant), then on his feet there.</summary>
        protected IEnumerator GetOutAt(Vector3 feet, float yaw)
        {
            if (driver != null && driver.State == VehicleInteractionState.InVehicle)
            {
                driver.ForceExitAt(feet, Quaternion.Euler(0f, yaw, 0f));
                float waited = 0f;
                while (driver.State != VehicleInteractionState.OnFoot && waited < 3f) { waited += Time.deltaTime; yield return null; }
            }
            GamePlayer.Current.Teleport(feet, yaw);
        }

        // ------------------------------------------------------------------ phone

        /// <summary>A call that rings until it is answered (a missed call rings again after <paramref name="retryDelay"/>).</summary>
        protected IEnumerator PhoneCall(string caller, MissionLine[] lines, float firstDelay, float ringSeconds, float retryDelay)
        {
            float delay = firstDelay;
            while (true)
            {
                yield return FreeRoamSeconds(delay);
                var retry = new WaitForSeconds(1f);
                while (!CanCall()) yield return retry;
                bool answered = false, missed = false;
                PhoneUI.Instance.IncomingCall(new PhoneUI.Contact { name = caller }, PhoneLines(lines), () => answered = true, Voices(lines), ringSeconds, () => missed = true);
                while (!answered && !missed) yield return null;
                if (answered) break;
                delay = retryDelay;
            }
            yield return new WaitForSeconds(1f);
        }

        /// <summary>A call after the mission (missed: its first line stays as a phone notification).</summary>
        protected IEnumerator CallOnce(string caller, MissionLine[] lines, float delay, float ringSeconds)
        {
            yield return new WaitForSeconds(delay);
            float waited = 0f;
            while ((PhoneUI.Instance == null || PhoneUI.InCall || MissionHud.PoliceHold || !PlayerReady()) && waited < 60f) { waited += 1f; yield return new WaitForSeconds(1f); }
            if (PhoneUI.Instance == null || lines == null || lines.Length == 0) yield break;
            bool over = false, missed = false;
            PhoneUI.Instance.IncomingCall(new PhoneUI.Contact { name = caller }, PhoneLines(lines), () => over = true, Voices(lines), ringSeconds, () => missed = true);
            while (!over && !missed) yield return null;
            if (missed) MissionHud.ShowNotification(caller, lines[0].line);
        }

        // The phone's format: "NAME:  line".
        protected static string[] PhoneLines(MissionLine[] lines)
        {
            var result = new string[lines.Length];
            for (int i = 0; i < lines.Length; i++) result[i] = lines[i].speaker.ToUpperInvariant() + ":  " + lines[i].line;
            return result;
        }

        protected static AudioClip[] Voices(MissionLine[] lines)
        {
            var result = new AudioClip[lines.Length];
            bool any = false;
            for (int i = 0; i < lines.Length; i++) { result[i] = lines[i].voice; any |= result[i] != null; }
            return any ? result : null;
        }

        // ------------------------------------------------------------------ lines

        /// <summary>One line on screen (and its voice, if recorded) for its time; a tap moves on (not in the first moment).</summary>
        protected IEnumerator ShowLine(MissionLine line)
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

        /// <summary>Lines over play (the phone on speaker, a shout): one after the other, play goes on.</summary>
        protected void Bark(MissionLine[] lines)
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

        protected bool IsBarking => barkRoutine != null;

        protected void StopBark()
        {
            if (barkRoutine == null) return;
            StopCoroutine(barkRoutine);
            barkRoutine = null;
            StopVoice();
            MissionHud.ClearLine();
        }

        protected void PlayVoice(MissionLine line)
        {
            MissionVoice.Play(this, ref voiceSource, line);
        }

        /// <summary>Every mission's recordings come through <see cref="MissionVoice"/>, which reports them here.</summary>
        internal static void VoiceStarted(AudioSource source) => OnVoiceStarted?.Invoke(source);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetVoiceEvent() => OnVoiceStarted = null;

        protected void StopVoice()
        {
            if (voiceSource != null) voiceSource.Stop();
        }

        // ------------------------------------------------------------------ cutscene / HUD

        /// <summary>Letterbox on (gameplay HUD hidden by the mission screen), player locked, the film camera up.</summary>
        protected Camera BeginCutscene()
        {
            LockPlayer(true);
            Camera cam = shots.Begin();
            MissionHud.SetCutscene(true);
            skipRequested = false;
            return cam;
        }

        protected void EndCutscene()
        {
            StopVoice();
            MissionHud.ClearLine();
            MissionHud.SetCutscene(false);
            shots.End();
            LockPlayer(false);
        }

        /// <summary>A place in the city has just opened (like the gun shop in Chapter 3): a few seconds on its door from the street
        /// and an "UNLOCKED" banner. Skippable. On foot or in a car, which is held still meanwhile.</summary>
        protected IEnumerator ShowUnlocked(string title, Vector3 door, Vector3 street, float seconds)
        {
            street = Flat3(street);
            street = street.sqrMagnitude > 0.01f ? street.normalized : Vector3.forward;
            Vector3 look = door + Vector3.up * 3f;   // the sign over the door too
            Vector3 from = MissionShotCamera.DoorPosition(door, street, look);
            yield return ShowUnlockedShot(title, "It's on your map now", from, Vector3.Lerp(from, look, 0.2f), look, seconds);
        }

        /// <summary><see cref="ShowUnlocked"/> with the camera given: it moves from <paramref name="from"/> to <paramref name="end"/>
        /// looking at <paramref name="look"/>.</summary>
        protected IEnumerator ShowUnlockedShot(string title, string subtitle, Vector3 from, Vector3 end, Vector3 look, float seconds)
        {
            yield return MissionHud.WhilePolice();
            if (seconds <= 0f || !PlayerReady()) yield break;

            var vehicle = PlayerVehicle as Component;
            var controller = vehicle != null ? vehicle.GetComponent<RCC_CarControllerV3>() : null;
            var body = vehicle != null ? vehicle.GetComponent<Rigidbody>() : null;
            bool wasKinematic = body != null && body.isKinematic;
            if (vehicle == null) LockPlayer(true);
            else PlayerVehicleInteraction.SetExitLock(this, true, "");
            if (controller != null) controller.canControl = false;
            if (body != null && !wasKinematic)
            {
                body.linearVelocity = Vector3.zero;
                body.angularVelocity = Vector3.zero;
                body.isKinematic = true;
            }

            MissionHud.SetObjective("");
            MissionHud.SetCutscene(true);
            Camera cam = shots.Begin(58f);
            MissionHud.ShowBanner(title, subtitle, seconds);
            skipRequested = false;
            for (float t = 0f; t < seconds && !skipRequested && failure == null; t += Time.deltaTime)
            {
                // A slow push in towards the door.
                Frame(cam, Vector3.Lerp(from, end, Mathf.SmoothStep(0f, 1f, t / seconds)), look);
                yield return null;
            }
            shots.End();
            MissionHud.SetCutscene(false);
            if (body != null && !wasKinematic) body.isKinematic = false;
            if (controller != null) controller.canControl = true;
            if (vehicle == null) LockPlayer(false);
            else PlayerVehicleInteraction.SetExitLock(this, false);
        }

        /// <summary>Clears what the mission shows (objective, warning, meter, lines, letterbox).</summary>
        protected void ClearHud()
        {
            StopBark();
            MissionHud.ClearLine();
            MissionHud.SetCutscene(false);
            MissionHud.SetWarning(null);
            MissionHud.SetObjective("");
            MissionHud.HideMeter();
        }

        protected void SetWaypoint(Vector3 point)
        {
            // Pinned: the GPS neither snaps it to the road nor clears it on arrival.
            if (WaypointSystem.Instance == null) return;
            WaypointSystem.Instance.Pin(point);
            waypointSet = true;
        }

        /// <summary>SetWaypoint for every frame, on something that can move (a parked car that gets shoved).</summary>
        protected void KeepWaypoint(Vector3 point, float moved = 6f)
        {
            if (WaypointSystem.Instance == null) return;
            WaypointSystem.Instance.KeepPinned(point, moved);
            waypointSet = true;
        }

        protected void ClearWaypoint()
        {
            if (waypointSet && WaypointSystem.Instance != null) WaypointSystem.Instance.Unpin();
            waypointSet = false;
        }

        /// <summary>Releases what every mission holds (lock, waypoint, camera, exit lock). Safe to call any time.</summary>
        protected void ReleaseCommon()
        {
            StopBark();
            shots.End();
            ClearWaypoint();
            PlayerVehicleInteraction.SetExitLock(this, false);
            if (!closing && inputLocked) LockPlayer(false);
            Unwatch();
        }

        // ------------------------------------------------------------------ helpers

        protected Transform Head(Transform character)
        {
            if (character == null) return null;
            Animator animator = driver != null && character == driver.transform ? playerAnimator : character.GetComponentInChildren<Animator>();
            Transform head = animator != null && animator.isHuman ? animator.GetBoneTransform(HumanBodyBones.Head) : null;
            return head != null ? head : character;
        }

        protected static void Frame(Camera cam, Vector3 position, Vector3 lookAt)
        {
            if (cam == null) return;
            Vector3 d = lookAt - position;
            if (d.sqrMagnitude < 0.0001f) return;
            cam.transform.SetPositionAndRotation(position, Quaternion.LookRotation(d));
        }

        /// <summary>A wide shot at <paramref name="lookAt"/> from <paramref name="position"/>, or from the nearest place beside,
        /// above or in front of it that sees everybody in <paramref name="cast"/> (a parked car or van may stand in the way).</summary>
        protected static void FrameWide(Camera cam, Vector3 position, Vector3 lookAt, params Transform[] cast)
        {
            if (cam == null) return;
            Frame(cam, MissionShotCamera.ClearPosition(position, lookAt, cast), lookAt);
        }

        protected static Transform At(Component who) => who != null ? who.transform : null;

        /// <summary>The street crowd keeps away from the scene around him.</summary>
        protected static void KeepCrowdAway(MissionNpc npc)
        {
            if (npc != null && npc.GetComponent<CrowdKeepClear>() == null) npc.gameObject.AddComponent<CrowdKeepClear>();
        }

        protected static void Face(Transform who, Vector3 point)
        {
            if (who == null) return;
            Vector3 d = Flat3(point - who.position);
            if (d.sqrMagnitude > 0.01f) who.rotation = Quaternion.LookRotation(d);
        }

        protected static GameObject ShowMarker(GameObject existing, GameObject prefab, Vector3 position)
        {
            if (prefab == null) return existing;
            if (existing == null)
            {
                existing = Instantiate(prefab);
                existing.name = prefab.name;
            }
            existing.transform.SetParent(null, true);
            existing.transform.SetPositionAndRotation(position, Quaternion.identity);
            // Re-enabled so the map blip registers at the new place.
            existing.SetActive(false);
            existing.SetActive(true);
            return existing;
        }

        /// <summary>The marker and the GPS show the goal while he is in the vehicle, and the vehicle itself while he is out of it.</summary>
        protected void GuideTo(ref bool showsGoal, bool aboard, ref GameObject marker, GameObject prefab, Vector3 goal, Transform vehicle)
        {
            if (vehicle == null) return;
            KeepWaypoint(aboard ? goal : vehicle.position);
            if (aboard == showsGoal) return;
            showsGoal = aboard;
            marker = ShowMarker(marker, prefab, aboard ? goal : vehicle.position);
            if (!aboard && marker != null) marker.transform.SetParent(vehicle, true);
        }

        protected static void HideMarker(GameObject marker)
        {
            if (marker != null) marker.SetActive(false);
        }

        protected static MissionNpc SpawnNpc(MissionNpc prefab, Vector3 position, float yaw, string label)
        {
            if (prefab == null) return null;
            MissionNpc npc = Instantiate(prefab, Ground(position), Quaternion.Euler(0f, yaw, 0f));
            npc.name = label;
            npc.Play(MissionNpc.IdleState);
            return npc;
        }

        // Traffic cars / bikes overlapping a spot go back to the iTS pool (a car put on a live lane gets shoved otherwise).
        protected static void ClearTraffic(Vector3 around, float radius = 8f)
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

        /// <summary>Feet on the ground under a point (positions are authored at about ground level).</summary>
        protected static Vector3 Ground(Vector3 point)
        {
            const int groundMask = ~((1 << 2) | (1 << 19));   // not Ignore Raycast, not vehicles
            int count = Physics.RaycastNonAlloc(point + Vector3.up * 3f, Vector3.down, GroundHits, 10f, groundMask, QueryTriggerInteraction.Ignore);
            float best = float.MaxValue;
            for (int i = 0; i < count; i++)
            {
                RaycastHit hit = GroundHits[i];
                // Somebody standing there (a passer-by, Jason himself) is not the ground.
                if (hit.distance >= best || hit.rigidbody != null || hit.collider is CapsuleCollider || hit.collider is CharacterController) continue;
                best = hit.distance;
                point = hit.point;
            }
            return point;
        }

        private static readonly RaycastHit[] GroundHits = new RaycastHit[16];

        protected static float Flat(Vector3 v) { v.y = 0f; return v.magnitude; }
        protected static Vector3 Flat3(Vector3 v) { v.y = 0f; return v; }

        protected static float Yaw(Vector3 from, Vector3 to)
        {
            Vector3 d = Flat3(to - from);
            return d.sqrMagnitude < 0.0001f ? 0f : Quaternion.LookRotation(d).eulerAngles.y;
        }
    }
}
