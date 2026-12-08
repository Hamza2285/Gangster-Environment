using OpenworldCrime.Story;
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
    }
}
