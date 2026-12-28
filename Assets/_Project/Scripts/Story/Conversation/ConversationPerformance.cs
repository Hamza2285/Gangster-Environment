using System;
using System.Collections.Generic;
using System.Text;
using OpenworldCrime.Player;
using OpenworldCrime.Story.Missions;
using OpenworldCrime.Vehicles;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace OpenworldCrime.Story.Conversation
{
    using PlayerManager = OpenworldCrime.Player.PlayerManager; // SharedAssets has a global PlayerManager

    /// <summary>
    /// Makes the people in a conversation act it: for every line, whoever speaks moves the mouth with the words and the
    /// others turn their heads to listen (scene-level system under ///Manager///, one per scene, not a Singleton). It only
    /// listens; no dialogue system calls it:
    /// - the interrogation room: <see cref="StoryDirector.OnLineStarted"/> / OnLineCleared / OnSceneFinished;
    /// - the city story missions: <see cref="MissionHud.OnLine"/> and <see cref="MissionHud.OnCutscene"/>, the speaker being
    ///   the <see cref="MissionNpc"/> its mission put in the Talk state (or the one whose name fits, or the only one there);
    /// - the intro chase, Mia's ride and phone calls (files that are not ours to edit, and that raise no event): the text of
    ///   their subtitle label is watched while they run.
    /// Each character gets a <see cref="ConversationFace"/> and a <see cref="ConversationHead"/> the first time it takes part
    /// (added at run time, so it works on the models installed at load); both switch themselves off between conversations.
    /// </summary>
    [DisallowMultipleComponent]
    public class ConversationPerformance : MonoBehaviour
    {
        private const string ManagerRootName = "///Manager///";
        private const string HostName = "Conversation Performance";

        private enum LineSource { Room, Mission, Subtitle }

        [Header("Room scenes")]
        [Tooltip("The scene's story director (found in the scene when empty; none in the city).")]
        [SerializeField] private StoryDirector director;

        [Header("Who takes part")]
        [Tooltip("Mission characters this close to the speaker (m) listen to the line.")]
        [SerializeField, Min(1f)] private float listenRadius = 12f;
        [Tooltip("With no new line for this long (s), the conversation is over and everybody eases back to normal.")]
        [SerializeField, Min(0f)] private float lingerSeconds = 1.3f;
        [Tooltip("Words in a mission character's object name that say what he is, not who (\"Mission Dock Man A\").")]
        [SerializeField] private string[] roleWords = { "MISSION", "CONTACT", "PARTNER", "DOCK", "MAN", "RIVAL", "RACER", "RAT", "DON", "A", "B" };

        [Header("Heads")]
        [Tooltip("How much a room actor's head turns to the speaker when the scene itself does not direct its look.")]
        [SerializeField, Range(0f, 1f)] private float roomLookWeight = 0.8f;
        [Tooltip("How much of a full turn a speaker makes toward the one he talks to (a listener turns all the way).")]
        [SerializeField, Range(0f, 1f)] private float speakerLookWeight = 0.7f;
        [Tooltip("How much the player's head turns to the speaker while he is in play (1 in a cutscene).")]
        [SerializeField, Range(0f, 1f)] private float playerLookInPlay = 0.3f;

        [Header("Debug")]
        [Tooltip("Logs who speaks and who listens for every line.")]
        [SerializeField] private bool logRoles;

        private sealed class Performer
        {
            public Transform root;
            public ConversationFace face;
            public ConversationHead head;
            public MissionNpc npc;
            public StoryActor actor;
            public bool isPlayer;
            public bool engaged;
            public Transform LookPoint => face != null && face.LookAnchor != null ? face.LookAnchor : root;
        }

        // A subtitle label of a dialogue system that raises no event: read while that system runs.
        private sealed class SubtitleWatch
        {
            public Func<bool> isRunning;
            public Func<Text> findLabel;
            public Func<Transform> findMia;
            public Action<List<AudioSource>> collectVoices;
            public bool overThePhone;
            public Text label;
            public Transform mia;
            public string shown = "";
            public float retryAt;
        }

        private static bool hooked;

        private readonly Dictionary<Transform, Performer> performers = new Dictionary<Transform, Performer>();
        private readonly List<Performer> cast = new List<Performer>();
        private readonly List<Transform> gone = new List<Transform>();
        private readonly List<SubtitleWatch> watches = new List<SubtitleWatch>();
        private readonly List<AudioSource> voiceCandidates = new List<AudioSource>();
        private readonly List<AudioSource> missionVoices = new List<AudioSource>();
        private readonly StringBuilder scratch = new StringBuilder(96);

        private bool conversationOn, lineOn;
        private LineSource lineSource;
        private SubtitleWatch lineWatch;
        private Performer speaker, previousSpeaker;
        private AudioSource lineVoice;
        private float lineStartedAt, lineEndsAt, lingerUntil;
        private bool missionVoicesCollected;
        private PlayerVehicleInteraction playerDriver;
        private PlayerManager playerManager;
        private Transform playerRoot;

        // ------------------------------------------------------------------ installing

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => hooked = false;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Install()
        {
            if (!hooked)
            {
                SceneManager.sceneLoaded += HandleSceneLoaded;
                hooked = true;
            }
            TryInstall(SceneManager.GetActiveScene());
        }

        private static void HandleSceneLoaded(Scene scene, LoadSceneMode mode) => TryInstall(scene);

        // One per scene where people talk (a story room, or the city with its playable characters), under ///Manager///.
        // Skipped when the scene already has one (placed by hand).
        private static void TryInstall(Scene scene)
        {
            if (!scene.IsValid() || !scene.isLoaded) return;
            StoryDirector room = null;
            foreach (StoryDirector d in FindObjectsByType<StoryDirector>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (d.gameObject.scene == scene) { room = d; break; }
            bool city = false;
            if (room == null)
                foreach (PlayableCharacter c in FindObjectsByType<PlayableCharacter>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                    if (c.gameObject.scene == scene) { city = true; break; }
            if (room == null && !city) return;
            foreach (ConversationPerformance existing in FindObjectsByType<ConversationPerformance>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (existing.gameObject.scene == scene) return;

            GameObject manager = null;
            foreach (GameObject root in scene.GetRootGameObjects())
                if (root.name == ManagerRootName) { manager = root; break; }
            var host = new GameObject(HostName);
            host.SetActive(false);                       // the director is handed over before OnEnable subscribes to it
            SceneManager.MoveGameObjectToScene(host, scene);
            if (manager != null) host.transform.SetParent(manager.transform, false);
            host.AddComponent<ConversationPerformance>().director = room;
            host.SetActive(true);
        }

        // ------------------------------------------------------------------ listening

        private void Awake()
        {
            // The dialogue of files that are not ours (and raise no event): their subtitle labels.
            watches.Add(new SubtitleWatch
            {
                isRunning = () => MiaRideMission.Riding,
                findLabel = () => FindLabel(GameObject.Find("Mia Ride HUD"), "Subtitle"),
                findMia = () => { GameObject mia = GameObject.Find("Mia (ride)"); return mia != null ? mia.transform : null; },
                collectVoices = list => { if (MiaRideMission.Instance != null) MiaRideMission.Instance.GetComponents(list); },
            });
            watches.Add(new SubtitleWatch
            {
                isRunning = () => IntroMission.Active,
                findLabel = () => FindLabel(GameObject.Find("Intro Mission HUD"), "Subtitle"),
                findMia = () => { GameObject mia = GameObject.Find("Mia (intro)"); return mia != null ? mia.transform : null; },
                collectVoices = list => { IntroMission intro = FindFirstObjectByType<IntroMission>(); if (intro != null) intro.GetComponents(list); },
            });
            watches.Add(new SubtitleWatch
            {
                isRunning = () => PhoneUI.OnCall,
                findLabel = () => PhoneUI.Instance != null ? FindLabel(PhoneUI.Instance.gameObject, "Call Subtitle") : null,
                collectVoices = list => { if (PhoneUI.Instance != null) PhoneUI.Instance.GetComponentsInChildren(true, list); },
                overThePhone = true,
            });
        }

        private void OnEnable()
        {
            MissionHud.OnLine += HandleMissionLine;
            MissionHud.OnCutscene += HandleMissionCutscene;
            CityStoryMission.OnVoiceStarted += HandleVoiceStarted;
            if (director != null)
            {
                director.OnLineStarted += HandleRoomLine;
                director.OnLineCleared += EndLine;
                director.OnSceneFinished += EndConversation;
            }
        }

        private void OnDisable()
        {
            MissionHud.OnLine -= HandleMissionLine;
            MissionHud.OnCutscene -= HandleMissionCutscene;
            CityStoryMission.OnVoiceStarted -= HandleVoiceStarted;
            if (director != null)
            {
                director.OnLineStarted -= HandleRoomLine;
                director.OnLineCleared -= EndLine;
                director.OnSceneFinished -= EndConversation;
            }
            EndConversation();
        }

        private void HandleRoomLine(string speakerName, string line)
        {
            StoryScene scene = director.Scene;
            int index = director.ShotIndex;
            float seconds = scene != null && index >= 0 && index < scene.shots.Count
                ? Mathf.Max(0.5f, scene.ShotSeconds(scene.shots[index]) - scene.shots[index].holdAfter)
                : EstimateSeconds(line);
            voiceCandidates.Clear();
            if (director.VoiceSource != null) voiceCandidates.Add(director.VoiceSource);
            BeginLine(LineSource.Room, null, speakerName, line, seconds);
        }

        private void HandleMissionLine(string speakerName, string line)
        {
            if (string.IsNullOrEmpty(line)) { if (lineSource == LineSource.Mission) EndLine(); return; }
            // The missions that play their own recordings keep the source to themselves: any voice on their object counts.
            if (!missionVoicesCollected)
            {
                missionVoicesCollected = true;
                foreach (DeliveryMission m in FindObjectsByType<DeliveryMission>(FindObjectsSortMode.None)) AddSources(m, missionVoices);
                foreach (HitListMission m in FindObjectsByType<HitListMission>(FindObjectsSortMode.None)) AddSources(m, missionVoices);
                foreach (PackageDropMission m in FindObjectsByType<PackageDropMission>(FindObjectsSortMode.None)) AddSources(m, missionVoices);
            }
            voiceCandidates.Clear();
            voiceCandidates.AddRange(missionVoices);
            BeginLine(LineSource.Mission, null, speakerName, line, EstimateSeconds(line));
        }

        private void AddSources(Component mission, List<AudioSource> into)
        {
            foreach (AudioSource source in mission.GetComponents<AudioSource>()) if (!into.Contains(source)) into.Add(source);
        }

        private void HandleMissionCutscene(bool on)
        {
            if (!on && lineSource == LineSource.Mission) EndConversation();
        }

        private void HandleVoiceStarted(AudioSource source)
        {
            if (lineOn && lineSource == LineSource.Mission) UseVoice(source);
        }

        // ------------------------------------------------------------------ the frame

        private void Update()
        {
            for (int i = 0; i < watches.Count; i++) Poll(watches[i]);
            if (!conversationOn) return;
            float now = Time.unscaledTime;
            if (lineOn)
            {
                // The recording of a line starts a moment after the line is announced: pick it up when it does.
                if (lineVoice == null && now - lineStartedAt < 0.6f)
                    for (int i = 0; i < voiceCandidates.Count; i++)
                    {
                        AudioSource source = voiceCandidates[i];
                        if (source != null && source.isPlaying && source.clip != null && !source.loop) { UseVoice(source); break; }
                    }
                // Safety net: a line nobody cleared ends when its time (and its recording) is over.
                if (now > lineEndsAt && (lineVoice == null || !lineVoice.isPlaying)) EndLine();
                else if (lineSource == LineSource.Room) ApplyLooks();     // the scene's own look cues come and go during a shot
            }
            else if (now > lingerUntil) EndConversation();
        }

        private void Poll(SubtitleWatch watch)
        {
            if (!watch.isRunning())
            {
                if (watch.shown.Length > 0)
                {
                    watch.shown = "";
                    if (lineOn && lineWatch == watch) EndLine();
                }
                return;
            }
            if (watch.label == null)
            {
                if (Time.unscaledTime < watch.retryAt) return;
                watch.retryAt = Time.unscaledTime + 1f;
                watch.label = watch.findLabel();
                if (watch.label == null) return;
            }
            string text = watch.label.text ?? "";
            if (text == watch.shown) return;
            watch.shown = text;
            if (!ParseSubtitle(text, out string speakerName, out string line))
            {
                if (lineOn && lineWatch == watch) EndLine();
                return;
            }
            voiceCandidates.Clear();
            watch.collectVoices?.Invoke(voiceCandidates);
            BeginLine(LineSource.Subtitle, watch, speakerName, line, EstimateSeconds(line));
        }

        // "MIA:  line", "MIA (phone):  line", "<color=#FF5C9E>MIA:</color>  line"
        private bool ParseSubtitle(string text, out string speakerName, out string line)
        {
            speakerName = line = null;
            scratch.Length = 0;
            bool inTag = false;
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (c == '<') inTag = true;
                else if (c == '>' && inTag) inTag = false;
                else if (!inTag) scratch.Append(c);
            }
            string plain = scratch.ToString();
            int colon = plain.IndexOf(':');
            if (colon <= 0 || colon > 28 || colon >= plain.Length - 1) return false;
            speakerName = plain.Substring(0, colon).Trim();
            line = plain.Substring(colon + 1).Trim();
            return speakerName.Length > 0 && line.Length > 0;
        }

        private static Text FindLabel(GameObject under, string labelName)
        {
            if (under == null) return null;
            foreach (Text text in under.GetComponentsInChildren<Text>(true)) if (text.name == labelName) return text;
            return null;
        }

        private static float EstimateSeconds(string line) => Mathf.Clamp(1.4f + line.Length * 0.055f, 2.2f, 5.5f);

        // ------------------------------------------------------------------ a line

        private void BeginLine(LineSource source, SubtitleWatch watch, string speakerName, string line, float seconds)
        {
            Prune();
            lineSource = source;
            lineWatch = watch;
            lineOn = conversationOn = true;
            lineVoice = null;
            lineStartedAt = Time.unscaledTime;
            lineEndsAt = lineStartedAt + seconds + 0.75f;

            Performer who = ResolveSpeaker(source, watch, speakerName);
            cast.Clear();
            GatherCast(source, watch, who);

            if (speaker != null && speaker != who) Silence(speaker);
            if (speaker != null && speaker != who) previousSpeaker = speaker;
            speaker = who;

            foreach (Performer p in performers.Values) if (p.engaged && !cast.Contains(p)) Disengage(p);
            foreach (Performer p in cast) Engage(p);
            if (who != null)
            {
                who.face.Speak(line, seconds, null);
                if (who.head != null) who.head.SetSpeaking(true, who.face);
            }
            ApplyLooks();
            if (logRoles) LogRoles(source, speakerName, line);
        }

        private void UseVoice(AudioSource source)
        {
            lineVoice = source;
            if (speaker != null) speaker.face.AttachVoice(source);
        }

        private void EndLine()
        {
            if (!lineOn) return;
            lineOn = false;
            lineVoice = null;
            if (speaker != null)
            {
                Silence(speaker);
                previousSpeaker = speaker;
                speaker = null;
            }
            lingerUntil = Time.unscaledTime + lingerSeconds;
        }

        private void EndConversation()
        {
            if (!conversationOn) return;
            conversationOn = lineOn = false;
            lineVoice = null;
            foreach (Performer p in performers.Values) if (p.root != null && p.engaged) Disengage(p);
            speaker = previousSpeaker = null;
            cast.Clear();
            if (logRoles) Debug.Log("[Conversation] over: everybody back to normal.", this);
        }

        private static void Silence(Performer p)
        {
            if (p.face != null) p.face.StopSpeaking();
            if (p.head != null) p.head.SetSpeaking(false, p.face);
        }

        private static void Engage(Performer p)
        {
            p.engaged = true;
            p.face.SetEngaged(true);
            if (p.head != null) p.head.SetEngaged(true);
        }

        private static void Disengage(Performer p)
        {
            p.engaged = false;
            if (p.face != null) p.face.SetEngaged(false);
            if (p.head != null) p.head.SetEngaged(false);
        }

        // Listeners turn to the speaker. The speaker turns to whoever he answers, but only where nothing else already aims
        // his head (a mission aims its characters at Jason; a room scene directs its actors with look cues).
        private void ApplyLooks()
        {
            for (int i = 0; i < cast.Count; i++)
            {
                Performer p = cast[i];
                if (p.head == null) continue;
                Performer at = p == speaker ? Addressee(p) : speaker;
                float weight = at == null ? 0f
                    : p.actor != null ? (p.actor.HasAuthoredLook ? 0f : roomLookWeight)
                    : p.npc != null ? (p == speaker ? 0f : 1f)
                    : p.isPlayer ? PlayerLookWeight()
                    : 1f;
                if (p == speaker) weight *= speakerLookWeight;
                p.head.LookAt(at != null ? at.LookPoint : null, weight);
            }
        }

        private Performer Addressee(Performer of)
        {
            if (previousSpeaker != null && previousSpeaker != of && previousSpeaker.root != null && cast.Contains(previousSpeaker)) return previousSpeaker;
            Performer nearest = null;
            float best = float.MaxValue;
            for (int i = 0; i < cast.Count; i++)
            {
                Performer p = cast[i];
                if (p == of) continue;
                float d = (p.root.position - of.root.position).sqrMagnitude;
                if (d < best) { best = d; nearest = p; }
            }
            return nearest;
        }

        private float PlayerLookWeight()
        {
            if (lineSource == LineSource.Room || MissionHud.IsCutsceneOn) return 1f;
            if (playerManager != null && playerManager.IsInputLocked) return 1f;
            IGamePlayer player = GamePlayer.Current;
            return player != null && !player.ControlEnabled ? 1f : playerLookInPlay;
        }

        // ------------------------------------------------------------------ who

        private Performer ResolveSpeaker(LineSource source, SubtitleWatch watch, string speakerName)
        {
            if (string.IsNullOrEmpty(speakerName)) return null;
            if (source == LineSource.Room) return RoomActor(speakerName);

            string who = speakerName.ToUpperInvariant();
            bool phone = who.Contains("(PHONE)") || (watch != null && watch.overThePhone);
            int bracket = who.IndexOf('(');
            if (bracket >= 0) who = who.Substring(0, bracket);
            who = who.Trim();

            if (IsPlayerName(who)) return PlayerPerformer();
            if (phone) return null;
            if (source == LineSource.Subtitle) return who == "MIA" ? MiaPerformer(watch) : null;
            return MissionSpeaker(who);
        }

        private Performer RoomActor(string id)
        {
            if (director == null) return null;
            IReadOnlyList<StoryCueTarget> room = director.Cast;
            for (int i = 0; i < room.Count; i++)
                if (room[i] is StoryActor actor && string.Equals(actor.Id, id, StringComparison.OrdinalIgnoreCase)) return PerformerFor(actor.transform, actor.GetComponent<Animator>(), null, actor);
            return null;
        }

        private static bool IsPlayerName(string who)
        {
            PlayableCharacter current = PlayableCharacter.Current;
            if (current == null) return who == "JASON";
            if (string.Equals(current.displayName, who, StringComparison.OrdinalIgnoreCase)) return true;
            return current.id == "jason" ? who == "JASON" : current.id == "girl" && who == "MIA";
        }

        // The character on screen for the player: himself on foot, the seated driver figure of the vehicle he drives (the
        // real character is hidden while driving) when that figure has a face.
        private Performer PlayerPerformer()
        {
            IGamePlayer player = GamePlayer.Current;
            if (player == null || player.transform == null) return null;
            if (player.transform != playerRoot)
            {
                playerRoot = player.transform;
                playerDriver = playerRoot.GetComponent<PlayerVehicleInteraction>();
                playerManager = playerRoot.GetComponent<PlayerManager>();
            }
            if (playerDriver != null && playerDriver.State == VehicleInteractionState.InVehicle && playerDriver.CurrentVehicle is Component vehicle && vehicle != null)
            {
                Performer seated = PerformerFor(vehicle.transform, null, null, null);
                if (seated != null && seated.face.HasMouth) { seated.isPlayer = true; return seated; }
            }
            Performer p = PerformerFor(playerRoot, playerRoot.GetComponentInChildren<Animator>(), null, null);
            if (p != null) p.isPlayer = true;
            return p;
        }

        private Performer MiaPerformer(SubtitleWatch watch)
        {
            if (watch == null || watch.findMia == null) return null;
            if (watch.mia == null) watch.mia = watch.findMia();
            return watch.mia != null ? PerformerFor(watch.mia, watch.mia.GetComponentInChildren<Animator>(), null, null) : null;
        }

        // The mission character who says a line: the one its mission put in the Talk state, else the one whose name fits,
        // else the only one there. A character whose name says he is somebody else never gets the line.
        private Performer MissionSpeaker(string who)
        {
            Vector3 around = GamePlayer.Current != null && GamePlayer.Current.transform != null ? GamePlayer.Current.transform.position : transform.position;
            float reach = listenRadius * 2f;
            MissionNpc talking = null, named = null, only = null;
            int talkers = 0, present = 0;
            IReadOnlyList<MissionNpc> npcs = MissionNpc.Active;
            for (int i = 0; i < npcs.Count; i++)
            {
                MissionNpc npc = npcs[i];
                if (npc == null || (npc.transform.position - around).sqrMagnitude > reach * reach) continue;
                int fit = NameFit(npc.name, who);
                if (fit < 0) continue;                       // named as somebody else
                present++;
                only = npc;
                if (fit > 0 && named == null) named = npc;
                if (npc.IsTalking) { talkers++; talking = npc; }
            }
            MissionNpc pick = named != null && (talkers != 1 || named.IsTalking) ? named
                : talkers == 1 ? talking
                : present == 1 ? only
                : named;
            return pick != null ? PerformerFor(pick.transform, pick.GetComponent<Animator>(), pick, null) : null;
        }

        // 1: the object name carries the speaker's name ("Mission Contact (Ruiz)" for RUIZ, "Mission Don Emelio" for DON EMELIO);
        // 0: it names nobody ("Mission Dock Man A"); -1: it names somebody else.
        private int NameFit(string objectName, string who)
        {
            bool namesSomebody = false;
            int start = -1;
            for (int i = 0; i <= objectName.Length; i++)
            {
                bool letter = i < objectName.Length && char.IsLetter(objectName[i]);
                if (letter && start < 0) start = i;
                if (letter || start < 0) continue;
                string word = objectName.Substring(start, i - start).ToUpperInvariant();
                start = -1;
                if (Array.IndexOf(roleWords, word) >= 0) continue;
                namesSomebody = true;
                if (who.Contains(word)) return 1;
            }
            return namesSomebody ? -1 : 0;
        }

        private void GatherCast(LineSource source, SubtitleWatch watch, Performer who)
        {
            if (who != null) cast.Add(who);
            if (source == LineSource.Room)
            {
                IReadOnlyList<StoryCueTarget> room = director.Cast;
                for (int i = 0; i < room.Count; i++)
                    if (room[i] is StoryActor actor) AddToCast(PerformerFor(actor.transform, actor.GetComponent<Animator>(), null, actor));
                return;
            }
            Performer player = PlayerPerformer();
            AddToCast(player);
            if (source == LineSource.Subtitle)
            {
                if (watch != null && !watch.overThePhone) AddToCast(MiaPerformer(watch));
                return;
            }
            Vector3 around = who != null ? who.root.position : player != null ? player.root.position : transform.position;
            IReadOnlyList<MissionNpc> npcs = MissionNpc.Active;
            for (int i = 0; i < npcs.Count; i++)
            {
                MissionNpc npc = npcs[i];
                if (npc == null || (npc.transform.position - around).sqrMagnitude > listenRadius * listenRadius) continue;
                AddToCast(PerformerFor(npc.transform, npc.GetComponent<Animator>(), npc, null));
            }
        }

        private void AddToCast(Performer p)
        {
            if (p != null && !cast.Contains(p)) cast.Add(p);
        }

        // The character's face and head components (added the first time), bound to the model it wears right now.
        private Performer PerformerFor(Transform root, Animator animator, MissionNpc npc, StoryActor actor)
        {
            if (root == null) return null;
            if (!performers.TryGetValue(root, out Performer p))
            {
                p = new Performer { root = root, npc = npc, actor = actor };
                p.face = root.GetComponent<ConversationFace>();
                if (p.face == null) p.face = root.gameObject.AddComponent<ConversationFace>();
                performers[root] = p;
            }
            bool human = animator != null && animator.isHuman;
            if (human && p.head == null)
            {
                p.head = root.GetComponent<ConversationHead>();
                if (p.head == null) p.head = root.gameObject.AddComponent<ConversationHead>();
            }
            p.face.Bind(human ? animator : null);
            if (p.head != null) p.head.Bind(human ? animator : null);
            return p;
        }

        // Characters that were destroyed since the last line (a mission cleans up its people).
        private void Prune()
        {
            gone.Clear();
            foreach (KeyValuePair<Transform, Performer> pair in performers) if (pair.Key == null || pair.Value.face == null) gone.Add(pair.Key);
            if (gone.Count == 0) return;
            // A destroyed Transform cannot be looked up by key any more: rebuild without the dead ones.
            var alive = new List<Performer>();
            foreach (Performer p in performers.Values) if (p.root != null && p.face != null) alive.Add(p);
            performers.Clear();
            foreach (Performer p in alive) performers[p.root] = p;
            if (speaker != null && speaker.root == null) speaker = null;
            if (previousSpeaker != null && previousSpeaker.root == null) previousSpeaker = null;
        }

        private void LogRoles(LineSource source, string speakerName, string line)
        {
            scratch.Length = 0;
            scratch.Append("[Conversation] ").Append(source).Append(" | ").Append(speakerName).Append(": \"").Append(line).Append("\" | speaker = ");
            if (speaker == null) scratch.Append("nobody on screen");
            else scratch.Append('\'').Append(speaker.root.name).Append("' (mouth: ").Append(speaker.face.MouthKind).Append(speaker.head != null ? ", head" : ", no head").Append(')');
            scratch.Append(" | listeners =");
            int listeners = 0;
            for (int i = 0; i < cast.Count; i++)
            {
                if (cast[i] == speaker) continue;
                scratch.Append(listeners++ == 0 ? " '" : ", '").Append(cast[i].root.name).Append('\'');
            }
            if (listeners == 0) scratch.Append(" none");
            Debug.Log(scratch.ToString(), this);
        }
    }
}
