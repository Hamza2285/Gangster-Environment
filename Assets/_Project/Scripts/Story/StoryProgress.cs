using UnityEngine;

namespace OpenworldCrime.Story
{
    /// <summary>
    /// The one owner of the story's saved progress (PlayerPrefs, so it is readable from the menu and the interrogation room,
    /// which have no SaveManager). <see cref="ChapterIndex"/> is the number of story scenes (interrogation-room scenes listed
    /// in <see cref="StoryConfig.Chapters"/>) already seen: 0 = the prologue is next, 1 = the first interlude is next, ...
    /// Story missions played in the city (e.g. Chapter 2, the package drop) save here too: done or not, and the checkpoint
    /// a retry starts from (<see cref="IsMissionDone"/>, <see cref="GetMissionCheckpoint"/>).
    /// </summary>
    public static class StoryProgress
    {
        private const string ChapterKey = "Story.ChapterIndex";

        /// <summary>
        /// Read only: the opening mission's own "done" flag (owned by IntroMission). The prologue leads into that mission, so
        /// it is only due while the mission has not been played yet.
        /// </summary>
        public const string IntroMissionDoneKey = "IntroMissionDone";

        /// <summary>Raised when a story scene is completed. Arg: the new chapter index.</summary>
        public static event System.Action<int> OnChapterCompleted;

        public static int ChapterIndex => PlayerPrefs.GetInt(ChapterKey, 0);

        public static bool IntroMissionDone => PlayerPrefs.GetInt(IntroMissionDoneKey, 0) == 1;

        /// <summary>Marks story scene <paramref name="index"/> as seen (progress never goes backwards).</summary>
        public static void CompleteChapter(int index)
        {
            int next = index + 1;
            if (next <= ChapterIndex) return;
            PlayerPrefs.SetInt(ChapterKey, next);
            PlayerPrefs.Save();
            OnChapterCompleted?.Invoke(next);
        }

        /// <summary>No story scene seen yet: the prologue is next (testing).</summary>
        public static void ResetChapters()
        {
            PlayerPrefs.DeleteKey(ChapterKey);
            PlayerPrefs.Save();
        }

        /// <summary>Marks the opening mission as done, or to be played (testing: the mission saves its own flag when it is won).</summary>
        public const string MiaMissionsKey = "Story.MiaMissionsUnlocked";

        /// <summary>Mia's "M" marker is on the maps (rides with her from there): after her ride in Chapter 3.</summary>
        public static bool MiaMissionsUnlocked => PlayerPrefs.GetInt(MiaMissionsKey, 0) == 1;

        public static void SetMiaMissionsUnlocked(bool open)
        {
            if (open) PlayerPrefs.SetInt(MiaMissionsKey, 1);
            else PlayerPrefs.DeleteKey(MiaMissionsKey);
            PlayerPrefs.Save();
        }

        public const string FirstMealDoneKey = "Story.FirstMealDone";

        /// <summary>After Mia's first call: Jason has eaten at a food cart (the food carts are on the maps from then on).</summary>
        public static bool FirstMealDone => PlayerPrefs.GetInt(FirstMealDoneKey, 0) == 1;

        public static void SetFirstMealDone(bool done)
        {
            if (done) PlayerPrefs.SetInt(FirstMealDoneKey, 1);
            else PlayerPrefs.DeleteKey(FirstMealDoneKey);
            PlayerPrefs.Save();
        }

        public static void SetIntroMissionDone(bool done)
        {
            if (done) PlayerPrefs.SetInt(IntroMissionDoneKey, 1);
            else PlayerPrefs.DeleteKey(IntroMissionDoneKey);
            PlayerPrefs.Save();
        }

        /// <summary>Raised when a story mission is completed. Arg: the mission id.</summary>
        public static event System.Action<string> OnMissionCompleted;

        private const string MissionDonePrefix = "Story.Mission.Done.";
        private const string MissionCheckpointPrefix = "Story.Mission.Checkpoint.";
        private const string MissionFlagsPrefix = "Story.Mission.Flags.";
        private const string GunShopUnlockedKey = "Story.GunShopUnlocked";

        /// <summary>Raised when the gun shops open for good (Chapter 3 sends Jason there).</summary>
        public static event System.Action OnGunShopUnlocked;

        /// <summary>The gun shops are shut (no door, no map blip) until Chapter 3 sends Jason to buy a gun; open for good after.</summary>
        public static bool GunShopUnlocked => PlayerPrefs.GetInt(GunShopUnlockedKey, 0) == 1;

        public static void UnlockGunShop()
        {
            if (GunShopUnlocked) return;
            PlayerPrefs.SetInt(GunShopUnlockedKey, 1);
            PlayerPrefs.Save();
            OnGunShopUnlocked?.Invoke();
        }

        /// <summary>Mission-specific progress bits kept across a retry (e.g. which targets are already dead). Cleared with the checkpoint.</summary>
        public static int GetMissionFlags(string missionId) => PlayerPrefs.GetInt(MissionFlagsPrefix + missionId, 0);

        public static void SetMissionFlags(string missionId, int flags)
        {
            if (GetMissionFlags(missionId) == flags) return;
            PlayerPrefs.SetInt(MissionFlagsPrefix + missionId, flags);
            PlayerPrefs.Save();
        }

        /// <summary>Ids of the story missions played in the city, so a full reset clears them all.</summary>
        public static readonly string[] MissionIds = { "chapter2_package_drop", GunShopMissionId, "chapter4_delivery", ShowroomMissionId, MiaClubMissionId, "chapter6_betrayal" };

        /// <summary>The mission that opens the gun shops (Chapter 3).</summary>
        public const string GunShopMissionId = "chapter3_hit_list";
        /// <summary>The mission that opens the car showroom (Chapter 5).</summary>
        public const string ShowroomMissionId = "chapter5_showroom_race";
        /// <summary>
        /// Mia's ride to the night club, which opens the club (between Chapters 5 and 6). The id is from when this ride went to the
        /// clothes store (Chapter 3's ride opens those now): kept so saved games still know it was played.
        /// </summary>
        public const string MiaClubMissionId = "mia_clothes_shop";

        public static bool IsMissionDone(string missionId) => PlayerPrefs.GetInt(MissionDonePrefix + missionId, 0) == 1;

        /// <summary>The checkpoint a (re)started mission begins at (0 = the start).</summary>
        public static int GetMissionCheckpoint(string missionId) => PlayerPrefs.GetInt(MissionCheckpointPrefix + missionId, 0);

        public static void SetMissionCheckpoint(string missionId, int checkpoint)
        {
            if (GetMissionCheckpoint(missionId) == checkpoint) return;
            PlayerPrefs.SetInt(MissionCheckpointPrefix + missionId, checkpoint);
            PlayerPrefs.Save();
        }

        /// <summary>Marks a story mission as done (its checkpoint is cleared).</summary>
        public static void CompleteMission(string missionId)
        {
            PlayerPrefs.SetInt(MissionDonePrefix + missionId, 1);
            PlayerPrefs.DeleteKey(MissionCheckpointPrefix + missionId);
            PlayerPrefs.DeleteKey(MissionFlagsPrefix + missionId);
            PlayerPrefs.Save();
            OnMissionCompleted?.Invoke(missionId);
        }

        /// <summary>The mission plays again from its start (testing).</summary>
        public static void ResetMission(string missionId)
        {
            PlayerPrefs.DeleteKey(MissionDonePrefix + missionId);
            PlayerPrefs.DeleteKey(MissionCheckpointPrefix + missionId);
            PlayerPrefs.DeleteKey(MissionFlagsPrefix + missionId);
            PlayerPrefs.Save();
        }

        /// <summary>The gun shops are shut again (testing; open scenes pick it up on their next load).</summary>
        public static void ResetGunShopLock()
        {
            PlayerPrefs.DeleteKey(GunShopUnlockedKey);
            PlayerPrefs.Save();
        }

        /// <summary>Back to a brand new story: the prologue, the opening mission and the story missions play again.</summary>
        public static void ResetAll()
        {
            PlayerPrefs.DeleteKey(ChapterKey);
            PlayerPrefs.DeleteKey(IntroMissionDoneKey);
            foreach (string id in MissionIds) ResetMission(id);
            ResetGunShopLock();
            PlayerPrefs.Save();
        }
    
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            OnChapterCompleted = null;
            OnMissionCompleted = null;
            OnGunShopUnlocked = null;
        }
    }
}
