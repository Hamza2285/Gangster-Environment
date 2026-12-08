using UnityEngine;

namespace OpenworldCrime.Story
{
    /// <summary>
    /// The one owner of the story's saved progress (PlayerPrefs, so it is readable from the menu and the interrogation room,
    /// which have no SaveManager). <see cref="ChapterIndex"/> is the number of story scenes (interrogation-room scenes listed
    /// in <see cref="StoryConfig.Chapters"/>) already seen: 0 = the prologue is next, 1 = the first interlude is next, ...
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

        /// <summary>Back to a brand new story: the prologue and the opening mission play again.</summary>
        public static void ResetAll()
        {
            PlayerPrefs.DeleteKey(ChapterKey);
            PlayerPrefs.DeleteKey(IntroMissionDoneKey);
            PlayerPrefs.Save();
        }
    }
}
