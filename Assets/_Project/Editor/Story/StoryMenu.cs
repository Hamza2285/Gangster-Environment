using OpenworldCrime.Story;
using OpenworldCrime.Story.Missions;
using UnityEditor;
using UnityEngine;

namespace OpenworldCrime.EditorTools.Story
{
    /// <summary>Editor shortcuts for testing the story flow.</summary>
    public static class StoryMenu
    {
        [MenuItem("Tools/OpenworldCrime/Story/Reset Story")]
        private static void ResetStory()
        {
            StoryProgress.ResetAll();
            Debug.Log("[Story] Reset: the prologue and the opening mission play again on the next ENTER GAME.");
        }

        [MenuItem("Tools/OpenworldCrime/Story/Select Story Config")]
        private static void SelectConfig()
        {
            var config = Resources.Load<StoryConfig>(StoryConfig.ResourcePath);
            if (config == null) { Debug.LogWarning("[Story] Resources/" + StoryConfig.ResourcePath + " is missing."); return; }
            Selection.activeObject = config;
            EditorGUIUtility.PingObject(config);
        }

        [MenuItem("Tools/OpenworldCrime/Story/Log Story Progress")]
        private static void LogProgress()
        {
            var config = Resources.Load<StoryConfig>(StoryConfig.ResourcePath);
            Debug.Log($"[Story] Chapter index {StoryProgress.ChapterIndex}, opening mission done: {StoryProgress.IntroMissionDone}, " +
                      $"prologue due: {(config != null && config.IsPrologueDue)}");
        }
    
        // ---------------------------------------------------------------- Chapter 2 "The Drop"

        private const string Chapter2Menu = "Tools/OpenworldCrime/Story/Chapter 2 (The Drop)/";
        private const string Chapter2Id = "chapter2_package_drop";

        [MenuItem(Chapter2Menu + "Reset (plays again after Mia's call)")]
        private static void ResetChapter2()
        {
            StoryProgress.ResetMission(Chapter2Id);
            PackageDropMission mission = Chapter2(false);
            if (mission != null) mission.Abort();
            Debug.Log("[Story] Chapter 2 reset: it starts again after Mia's call (or a few seconds after the city loads if the opening mission is done).");
        }

        [MenuItem(Chapter2Menu + "Start Now (Play mode)")]
        private static void StartChapter2() => Begin(PackageDropMission.Checkpoint.Start);

        [MenuItem(Chapter2Menu + "Skip To The Boat (Play mode)")]
        private static void SkipToBoat()
        {
            PackageDropMission mission = Chapter2(true);
            if (mission != null) mission.DebugSkipToBoat();
        }

        [MenuItem(Chapter2Menu + "Skip To The Packages (Play mode)")]
        private static void SkipToPackages() => Begin(PackageDropMission.Checkpoint.Packages);

        [MenuItem(Chapter2Menu + "Skip To The Return (Play mode)")]
        private static void SkipToReturn() => Begin(PackageDropMission.Checkpoint.Return);

        [MenuItem(Chapter2Menu + "Start Now (Play mode)", true)]
        [MenuItem(Chapter2Menu + "Skip To The Boat (Play mode)", true)]
        [MenuItem(Chapter2Menu + "Skip To The Packages (Play mode)", true)]
        [MenuItem(Chapter2Menu + "Skip To The Return (Play mode)", true)]
        private static bool InPlayMode() => Application.isPlaying;

        private static void Begin(PackageDropMission.Checkpoint checkpoint)
        {
            PackageDropMission mission = Chapter2(true);
            if (mission != null) mission.Begin(checkpoint);
        }

        private static PackageDropMission Chapter2(bool required)
        {
            if (!Application.isPlaying) return null;
            var mission = Object.FindFirstObjectByType<PackageDropMission>();
            if (mission == null && required) Debug.LogWarning("[Story] No Chapter 2 mission in the running scene (GameplayRuntimeAddons installs it in the gameplay scene).");
            return mission;
        }
    }
}
