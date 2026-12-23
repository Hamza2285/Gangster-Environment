using System.Collections;
using OpenworldCrime.Interiors;
using UnityEngine;

namespace OpenworldCrime.Story.Missions
{
    /// <summary>
    /// "Mia's Night Out", the story mission between Chapter 5 (the showroom race) and Chapter 6 (the betrayal): Mia calls, Jason
    /// picks her up and drops her at the night club (Hamza's MiaRideMission with the story's lines and the club's door as the
    /// drop-off, see <see cref="MiaRideStoryCall"/>), and the club opens to the player: a short shot of its door with
    /// "CLUB UNLOCKED". A missed call or a failed ride: she calls again a little later. Added to the gameplay scene at run time by
    /// <see cref="StoryFinaleAddons"/>; needs no data asset. (Chapter 3's ride with her opens the clothes stores.)
    /// </summary>
    public class MiaClubMission : CityStoryMission
    {
        public const string MissionId = StoryProgress.MiaClubMissionId;

        [Header("Timing")]
        [Tooltip("Seconds of free roam after Chapter 5 before Mia calls (shorter when the game was started again).")]
        [SerializeField] private float callDelay = 25f;
        [Tooltip("Seconds before she calls again after a missed call or a failed ride.")]
        [SerializeField] private float retryDelay = 45f;
        [Tooltip("Seconds on the club's door once it opens.")]
        [SerializeField] private float unlockShotSeconds = 4f;

        private const string ClubName = "the night club";

        // The ride's call, pick-up, chat and drop-off lines (the ride's order: 5 call, 2 pick-up, 4 chat, 3 drop-off).
        private static readonly string[] RideLines =
        {
            "MIA:  Jason! Are you free tonight?",
            "JASON:  Depends. What did you have in mind?",
            "MIA:  The night club. A friend put us on the list. Come and get me?",
            "JASON:  On my way. Where are you?",
            "MIA:  I'm sending you my location. Don't be late!",
            "MIA:  Look at you. Ready for a night out?",
            "JASON:  Get in. Let's go.",
            "MIA:  You've been working for Emelio day and night. You need one night off.",
            "JASON:  One night off is how people get caught.",
            "MIA:  Or how they stay sane. Trust me.",
            "JASON:  Fine. One drink.",
            "MIA:  Here we are! I told the owner about you. You can come in any time now.",
            "JASON:  Thanks, Mia. I'll come by.",
            "MIA:  You'd better! See you inside.",
        };

        private MiaRideStoryCall miaCall;
        private ShopEntrance club;
        private Coroutine runRoutine;
        private bool afterMissionJustDone;

        private void Start()
        {
            miaCall = new MiaRideStoryCall(RideLines);
            // Saved progress, or the Missions Manager: done means the club is open.
            if (StoryProgress.IsMissionDone(MissionId))
            {
                ShopStoryLock.Unlock(ShopStoryLock.Kind.Club);
                return;
            }
            runRoutine = StartCoroutine(Run());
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
            miaCall?.Restore();
            shots.End();
        }

        private void HandleStoryMissionCompleted(string missionId)
        {
            if (missionId == StoryProgress.ShowroomMissionId) afterMissionJustDone = true;
        }

        /// <summary>Testing: Mia calls now (whether or not the mission is done).</summary>
        [ContextMenu("Begin Now")]
        public void Begin()
        {
            if (runRoutine != null) StopCoroutine(runRoutine);
            miaCall?.Restore();
            afterMissionJustDone = false;
            callDelay = Mathf.Min(callDelay, 2f);
            runRoutine = StartCoroutine(Run(true));
        }

        private IEnumerator Run(bool now = false)
        {
            var poll = new WaitForSecondsRealtime(1f);
            if (!now)
            {
                while (!StoryProgress.IsMissionDone(StoryProgress.ShowroomMissionId)) yield return poll;
                while (OpenworldCrime.UI.Menu.LoadingScreen.CoversGame) yield return poll;
                while (!PlayerReady()) yield return poll;
            }
            if (MiaRideStoryCall.Ride == null)
            {
                Debug.LogWarning($"[{nameof(MiaClubMission)}] No MiaRideMission in the scene: the club just opens.", this);
                Finish(false);
                yield break;
            }
            club = FindClubDoor();
            if (club != null)
            {
                miaCall.DestinationDoor = club.transform;
                miaCall.DestinationExit = club.ExitPoint;
                miaCall.DestinationName = ClubName;
            }
            else Debug.LogWarning($"[{nameof(MiaClubMission)}] No club door in the scene: Mia goes to a clothes store, the club still opens.", this);

            // Right after Chapter 5 its phone guide to the Cars app comes first (at most two minutes).
            if (afterMissionJustDone)
                for (float t = 0f; t < 120f && (PhoneAppGuide.Running || !PhoneAppGuide.Seen(ShowroomRaceMission.CarsGuideKey)); t += 1f)
                    yield return poll;
            float delay = afterMissionJustDone ? callDelay : Mathf.Min(6f, callDelay);
            while (true)
            {
                yield return FreeRoamSeconds(delay);
                // Rings once its own conditions allow (no stars, no route of his own, no call, ...).
                var retry = new WaitForSeconds(2f);
                while (PhoneAppGuide.Running || !CanCall() || !miaCall.TryCall()) { yield return retry; while (!PlayerReady()) yield return retry; }
                while (MiaRideStoryCall.Running) yield return null;
                bool done = miaCall.Completed;
                miaCall.Restore();
                if (done) break;
                delay = retryDelay;
            }
            Finish(true);
            runRoutine = null;
        }

        private static ShopEntrance FindClubDoor()
        {
            foreach (var door in FindObjectsByType<ShopEntrance>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (door.InteriorSceneName == ShopStoryLock.ClubScene) return door;
            return null;
        }

        // The club opens: its door for a few seconds, then the mission is passed.
        private void Finish(bool showDoor)
        {
            ShopStoryLock.Unlock(ShopStoryLock.Kind.Club);
            StartCoroutine(Passed(showDoor));
        }

        private IEnumerator Passed(bool showDoor)
        {
            var ride = MiaRideStoryCall.Ride;
            if (showDoor && ride != null)
            {
                yield return new WaitForSeconds(0.5f);
                Vector3 door = ride.StoreDoor, street = ride.StoreStop - ride.StoreDoor;
                // Seen from the street in front of the club's door (the kerb she got out at can be a little way along).
                if (club != null) { door = club.transform.position; street = club.ExitPoint.position - door; }
                yield return ShowUnlocked("CLUB UNLOCKED", door, street, unlockShotSeconds);
            }
            StoryProgress.CompleteMission(MissionId);
            MissionHud.ShowBanner("MISSION PASSED", "MIA'S NIGHT OUT", 5f);
        }
    }
}
