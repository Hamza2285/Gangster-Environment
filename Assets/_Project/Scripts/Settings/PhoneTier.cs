using UnityEngine;

namespace OpenworldCrime.Settings
{
    /// <summary>
    /// Which kind of phone this is, by its memory: 4 GB phones run the light profile at up to 40 fps, phones with 6 GB or more
    /// run the normal phone profile at 60. Read by both frame rate locks and by <see cref="GraphicsSettingsManager"/>.
    /// </summary>
    public static class PhoneTier
    {
        /// <summary>Resources path of the 4 GB profile.</summary>
        public const string LowMemoryProfilePath = "Settings/GraphicsProfile_Phone4GB";
        public const string LowMemoryProfileName = "GraphicsProfile_Phone4GB";

        // A 4 GB phone reports about 3400-3900 MB and a 6 GB one 5300-5800 MB: part of the memory belongs to the system.
        private const int LowMemoryLimitMB = 4700;
        private const int LowMemoryFps = 40;
        private const int NormalFps = 60;

        public static bool IsLowMemory
        {
            get
            {
#if UNITY_EDITOR
                // Testing in the editor: force the 4 GB profile (GraphicsSettingsManager.EditorProfileOverrideKey).
                if (UnityEditor.SessionState.GetString(GraphicsSettingsManager.EditorProfileOverrideKey, string.Empty) == LowMemoryProfileName) return true;
#endif
                return Application.isMobilePlatform && SystemInfo.systemMemorySize < LowMemoryLimitMB;
            }
        }

        public static int TargetFps { get; private set; } = NormalFps;

        // Earlier than the frame rate locks (BeforeSceneLoad), and before any scene texture is loaded, so a 4 GB phone never
        // holds the full-size textures in memory. The profile sets the same limit again in the city.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterAssembliesLoaded)]
        private static void Initialize()
        {
            TargetFps = IsLowMemory ? LowMemoryFps : NormalFps;
            if (IsLowMemory && !Application.isEditor) QualitySettings.globalTextureMipmapLimit = 1;
        }
    }
}
