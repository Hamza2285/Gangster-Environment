using UnityEngine;

namespace OpenworldCrime.Story
{
    /// <summary>
    /// The story's running order (Resources/Story/StoryConfig): the interrogation-room scenes in the order they are seen.
    /// <see cref="StoryProgress.ChapterIndex"/> points into <see cref="Chapters"/>: chapter 0 is the prologue, played on a new
    /// game; later chapters are "back in the room" interludes after missions.
    /// </summary>
    [CreateAssetMenu(menuName = "OpenworldCrime/Story/Story Config", fileName = "StoryConfig")]
    public class StoryConfig : ScriptableObject
    {
        public const string ResourcePath = "Story/StoryConfig";

        [SerializeField] private StoryScene[] chapters = new StoryScene[0];

        [Tooltip("Editor testing: the prologue plays on every ENTER GAME even when it was already seen.")]
        [SerializeField] private bool forcePrologue;

        [Tooltip("Off: the menu always goes straight to the game (the prologue is never routed to).")]
        [SerializeField] private bool prologueEnabled = true;

        public StoryScene[] Chapters => chapters;
        public bool ForcePrologue => forcePrologue && Application.isEditor;
        public bool PrologueEnabled => prologueEnabled;

        private static StoryConfig cached;

        /// <summary>The config asset (null with a warning when it is missing).</summary>
        public static StoryConfig Load()
        {
            if (cached != null) return cached;
            cached = Resources.Load<StoryConfig>(ResourcePath);
            if (cached == null) Debug.LogWarning($"[{nameof(StoryConfig)}] Resources/{ResourcePath} is missing: no story scenes will play.");
            return cached;
        }

        public int IndexOf(StoryScene scene) => System.Array.IndexOf(chapters, scene);

        /// <summary>The story scene due next, or null when every chapter has been seen.</summary>
        public StoryScene NextChapter
        {
            get
            {
                int i = StoryProgress.ChapterIndex;
                return i >= 0 && i < chapters.Length ? chapters[i] : null;
            }
        }

        /// <summary>
        /// The prologue (chapter 0) plays when the story is brand new and the opening mission has not been played (the same
        /// "first time" rule as IntroMission, which it leads into), or when forced for testing.
        /// </summary>
        public bool IsPrologueDue
        {
            get
            {
                if (!prologueEnabled || chapters.Length == 0 || chapters[0] == null) return false;
                if (ForcePrologue) return true;
                return StoryProgress.ChapterIndex == 0 && !StoryProgress.IntroMissionDone;
            }
        }
    }
}
