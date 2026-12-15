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
    
        // ---------------------------------------------------------------- Chapter 3 "The List"

        private const string Chapter3Menu = "Tools/OpenworldCrime/Story/Chapter 3 (The List)/";
        private const string Chapter3Id = "chapter3_hit_list";

        [MenuItem(Chapter3Menu + "Reset (gun shop locked, plays after the boat job)")]
        private static void ResetChapter3()
        {
            StoryProgress.ResetMission(Chapter3Id);
            StoryProgress.ResetGunShopLock();
            HitListMission mission = Chapter3(false);
            if (mission != null) mission.Abort();
            Debug.Log("[Story] Chapter 3 reset: Mia calls again after the boat job, the gun shops are shut (re-enter Play mode to see them locked again).");
        }

        [MenuItem(Chapter3Menu + "Skip To Mia's Call (Play mode)")]
        private static void SkipToMiaCall() => Begin3(HitListMission.Checkpoint.MiaCall);

        [MenuItem(Chapter3Menu + "Skip To The emilioMission Marker (Play mode)")]
        private static void SkipToMeeting() => Begin3(HitListMission.Checkpoint.Meeting);

        [MenuItem(Chapter3Menu + "Skip To The Gun Purchase (Play mode)")]
        private static void SkipToGun() => Begin3(HitListMission.Checkpoint.GunShop);

        [MenuItem(Chapter3Menu + "Skip To The Targets (Play mode, gives a pistol)")]
        private static void SkipToTargets()
        {
            HitListMission mission = Chapter3(true);
            if (mission == null) return;
            mission.DebugGrantCheapestGun();
            Begin3(HitListMission.Checkpoint.Targets);
        }

        [MenuItem(Chapter3Menu + "Skip To Mia's Call (Play mode)", true)]
        [MenuItem(Chapter3Menu + "Skip To The emilioMission Marker (Play mode)", true)]
        [MenuItem(Chapter3Menu + "Skip To The Gun Purchase (Play mode)", true)]
        [MenuItem(Chapter3Menu + "Skip To The Targets (Play mode, gives a pistol)", true)]
        private static bool InPlayMode3() => Application.isPlaying;

        // The chapter waits for the boat job: marked done here so the skip can start.
        private static void Begin3(HitListMission.Checkpoint checkpoint)
        {
            HitListMission mission = Chapter3(true);
            if (mission == null) return;
            if (!StoryProgress.IsMissionDone(Chapter2Id)) StoryProgress.CompleteMission(Chapter2Id);
            mission.Begin(checkpoint);
        }

        private static HitListMission Chapter3(bool required)
        {
            if (!Application.isPlaying) return null;
            var mission = Object.FindFirstObjectByType<HitListMission>();
            if (mission == null && required) Debug.LogWarning("[Story] No Chapter 3 mission in the running scene (GameplayRuntimeAddons installs it in the gameplay scene).");
            return mission;
        }

        // ---------------------------------------------------------------- Chapter 4 "The Delivery"

        private const string Chapter4Menu = "Tools/OpenworldCrime/Story/Chapter 4 (The Delivery)/";
        private const string Chapter4Id = "chapter4_delivery";

        [MenuItem(Chapter4Menu + "Reset (plays after the hit list)")]
        private static void ResetChapter4()
        {
            StoryProgress.ResetMission(Chapter4Id);
            DeliveryMission mission = Chapter4(false);
            if (mission != null) mission.Abort();
            Debug.Log("[Story] Chapter 4 reset: Ruiz calls again after the hit list.");
        }

        [MenuItem(Chapter4Menu + "Start Ruiz's Call (Play mode)")]
        private static void StartChapter4Call() => Begin4(DeliveryMission.Checkpoint.Call);

        [MenuItem(Chapter4Menu + "Skip To The Meeting (Play mode)")]
        private static void SkipToChapter4Meeting()
        {
            DeliveryMission mission = Chapter4(true);
            if (mission == null) return;
            mission.DebugTeleportNearMeeting();
            Begin4(DeliveryMission.Checkpoint.Meeting);
        }

        [MenuItem(Chapter4Menu + "Skip To The Drive (Play mode)")]
        private static void SkipToChapter4Drive() => Begin4(DeliveryMission.Checkpoint.Drive);

        [MenuItem(Chapter4Menu + "Skip To The Drop-off (Play mode)")]
        private static void SkipToChapter4DropOff() => Begin4(DeliveryMission.Checkpoint.DropOff);

        [MenuItem(Chapter4Menu + "Damage The Car 30% (Play mode)")]
        private static void DamageChapter4Car()
        {
            DeliveryMission mission = Chapter4(true);
            if (mission != null) mission.DebugDamageCar(0.3f);
        }

        [MenuItem(Chapter4Menu + "Start Ruiz's Call (Play mode)", true)]
        [MenuItem(Chapter4Menu + "Skip To The Meeting (Play mode)", true)]
        [MenuItem(Chapter4Menu + "Skip To The Drive (Play mode)", true)]
        [MenuItem(Chapter4Menu + "Skip To The Drop-off (Play mode)", true)]
        [MenuItem(Chapter4Menu + "Damage The Car 30% (Play mode)", true)]
        private static bool InPlayMode4() => Application.isPlaying;

        // The chapter waits for the hit list: marked done here (with the chapters before it) so the skip can start.
        private static void Begin4(DeliveryMission.Checkpoint checkpoint)
        {
            DeliveryMission mission = Chapter4(true);
            if (mission == null) return;
            if (!StoryProgress.IsMissionDone(Chapter2Id)) StoryProgress.CompleteMission(Chapter2Id);
            if (!StoryProgress.IsMissionDone(Chapter3Id)) StoryProgress.CompleteMission(Chapter3Id);
            // The earlier chapters stop waiting for their start (they only check their own "done" flag when the scene starts).
            PackageDropMission chapter2 = Chapter2(false);
            if (chapter2 != null && !chapter2.IsRunning) chapter2.Abort();
            HitListMission chapter3 = Chapter3(false);
            if (chapter3 != null && !chapter3.IsRunning) chapter3.Abort();
            mission.Begin(checkpoint);
        }

        private static DeliveryMission Chapter4(bool required)
        {
            if (!Application.isPlaying) return null;
            var mission = Object.FindFirstObjectByType<DeliveryMission>();
            if (mission == null && required) Debug.LogWarning("[Story] No Chapter 4 mission in the running scene (GameplayRuntimeAddons installs it in the gameplay scene).");
            return mission;
        }

        // ---------------------------------------------------------------- new game

        [MenuItem("Tools/OpenworldCrime/Story/New Game (reset story, money and weapons)")]
        private static void NewGame()
        {
            if (Application.isPlaying)
            {
                Debug.LogWarning("[Story] Exit Play mode first: the running game would write its money and weapons back.");
                return;
            }
            StoryProgress.ResetAll();
            PlayerPrefs.DeleteKey(OpenworldCrime.Economy.SaveManager.PrefsKey);   // the save (money, weapons): $0 and no guns on the next start
            PlayerPrefs.Save();
            Debug.Log("[Story] New game: prologue, opening mission, Chapters 2, 3 and 4 play again; $0 and no guns on the next ENTER GAME.");
        }
    }
}
