using OpenworldCrime.UI.Menu;
using UnityEngine;

namespace OpenworldCrime.Story
{
    /// <summary>
    /// Points a <see cref="LoadingScreen"/> at another scene. LoadingScreen keeps its target in a private serialized field
    /// ("gameScene") with no setter, so it is overwritten through Unity's own serializer (JsonUtility) instead of editing that
    /// script; the result is checked, and on any mismatch nothing is redirected (the game simply takes its normal route).
    /// If LoadingScreen ever gets a public way to choose the scene, use that here and drop the JSON.
    /// </summary>
    public static class LoadingScreenRoute
    {
        private const string FieldName = "gameScene";

        /// <summary>True when <paramref name="screen"/> now loads <paramref name="scene"/>.</summary>
        public static bool SetTarget(LoadingScreen screen, string scene)
        {
            if (screen == null || string.IsNullOrEmpty(scene)) return false;
            if (!Application.CanStreamedLevelBeLoaded(scene))
            {
                Debug.LogError($"[{nameof(LoadingScreenRoute)}] Scene '{scene}' is not in the build settings.");
                return false;
            }
            string escaped = scene.Replace("\\", "\\\\").Replace("\"", "\\\"");
            JsonUtility.FromJsonOverwrite("{\"" + FieldName + "\":\"" + escaped + "\"}", screen);
            if (GetTarget(screen) == scene) return true;
            Debug.LogWarning($"[{nameof(LoadingScreenRoute)}] Could not point the loading screen at '{scene}' " +
                             $"(its '{FieldName}' field changed?). It keeps its own target.", screen);
            return false;
        }

        /// <summary>The scene the loading screen will load (null if it cannot be read).</summary>
        public static string GetTarget(LoadingScreen screen)
        {
            if (screen == null) return null;
            var probe = JsonUtility.FromJson<TargetProbe>(JsonUtility.ToJson(screen));
            return probe != null ? probe.gameScene : null;
        }

        [System.Serializable]
        private class TargetProbe
        {
            public string gameScene;
        }
    }
}
