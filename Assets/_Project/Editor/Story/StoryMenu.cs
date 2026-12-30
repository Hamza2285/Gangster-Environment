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
            // Chapters 5 and 6 are not in StoryProgress's own list yet: reset here, and the showroom and garages locked again.
            StoryProgress.ResetMission(ShowroomRaceMission.MissionId);
            StoryProgress.ResetMission(BetrayalMission.MissionId);
            LockShowroomAndGarages();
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

        // ---------------------------------------------------------------- Chapter 5 "The Showroom"

        private const string Chapter5Menu = "Tools/OpenworldCrime/Story/Chapter 5 (The Showroom)/";
        private const string Chapter4DoneId = "chapter4_delivery";

        [MenuItem(Chapter5Menu + "Reset (plays after the delivery, showroom locked)")]
        private static void ResetChapter5()
        {
            StoryProgress.ResetMission(ShowroomRaceMission.MissionId);
            LockShowroomAndGarages();
            ShowroomRaceMission mission = Chapter5(false);
            if (mission != null) mission.Abort();
            Debug.Log("[Story] Chapter 5 reset: the Don calls again after the delivery; the showroom is locked.");
        }

        [MenuItem(Chapter5Menu + "Start The Don's Call (Play mode)")]
        private static void StartChapter5Call() => Begin5(ShowroomRaceMission.Checkpoint.Call);

        [MenuItem(Chapter5Menu + "Skip To The Meeting (Play mode)")]
        private static void SkipToChapter5Meeting()
        {
            ShowroomRaceMission mission = Chapter5(true);
            if (mission == null) return;
            mission.DebugTeleportNearMeeting();
            Begin5(ShowroomRaceMission.Checkpoint.Meeting);
        }

        [MenuItem(Chapter5Menu + "Skip To The Showroom (Play mode)")]
        private static void SkipToChapter5Showroom() => Begin5(ShowroomRaceMission.Checkpoint.Showroom);

        [MenuItem(Chapter5Menu + "Skip To The Garage (Play mode, first showroom car)")]
        private static void SkipToChapter5Paint()
        {
            ShowroomRaceMission mission = Chapter5(true);
            if (mission == null) return;
            mission.DebugGiveCar(0);
            Begin5(ShowroomRaceMission.Checkpoint.Paint);
        }

        [MenuItem(Chapter5Menu + "Skip To The Race (Play mode, first showroom car)")]
        private static void SkipToChapter5Race()
        {
            ShowroomRaceMission mission = Chapter5(true);
            if (mission == null) return;
            mission.DebugGiveCar(0);
            Begin5(ShowroomRaceMission.Checkpoint.Race);
        }

        [MenuItem(Chapter5Menu + "Quit The Race (Play mode, tests losing)")]
        private static void QuitChapter5Race()
        {
            ShowroomRaceMission mission = Chapter5(true);
            if (mission != null) mission.DebugQuitRace();
        }

        [MenuItem(Chapter5Menu + "Start The Don's Call (Play mode)", true)]
        [MenuItem(Chapter5Menu + "Skip To The Meeting (Play mode)", true)]
        [MenuItem(Chapter5Menu + "Skip To The Showroom (Play mode)", true)]
        [MenuItem(Chapter5Menu + "Skip To The Garage (Play mode, first showroom car)", true)]
        [MenuItem(Chapter5Menu + "Skip To The Race (Play mode, first showroom car)", true)]
        [MenuItem(Chapter5Menu + "Quit The Race (Play mode, tests losing)", true)]
        private static bool InPlayMode5() => Application.isPlaying;

        // The chapter waits for the delivery: the chapters before it are marked done and stop waiting.
        private static void Begin5(ShowroomRaceMission.Checkpoint checkpoint)
        {
            ShowroomRaceMission mission = Chapter5(true);
            if (mission == null) return;
            MarkEarlierChaptersDone(4);
            mission.Begin(checkpoint);
        }

        // Chapter 5 opens the showroom and the garages (ShopStoryLock's saved keys); shut again here (a running scene's door updates on its next load).
        private static void LockShowroomAndGarages()
        {
            PlayerPrefs.DeleteKey("Story.ShopUnlocked." + ShopStoryLock.Kind.Showroom);
            PlayerPrefs.DeleteKey("Story.ShopUnlocked." + ShopStoryLock.Kind.Garage);
            PlayerPrefs.Save();
        }

        private static ShowroomRaceMission Chapter5(bool required)
        {
            if (!Application.isPlaying) return null;
            var mission = Object.FindFirstObjectByType<ShowroomRaceMission>();
            if (mission == null && required) Debug.LogWarning("[Story] No Chapter 5 mission in the running scene (StoryFinaleAddons installs it in the gameplay scene).");
            return mission;
        }

        // Chapters 2 to <paramref name="upTo"/> (and Chapter 5 when upTo is 5) marked done; their waiting missions stopped.
        private static void MarkEarlierChaptersDone(int upTo)
        {
            if (!StoryProgress.IsMissionDone(Chapter2Id)) StoryProgress.CompleteMission(Chapter2Id);
            if (!StoryProgress.IsMissionDone(Chapter3Id)) StoryProgress.CompleteMission(Chapter3Id);
            if (upTo >= 4 && !StoryProgress.IsMissionDone(Chapter4DoneId)) StoryProgress.CompleteMission(Chapter4DoneId);
            if (upTo >= 5 && !StoryProgress.IsMissionDone(ShowroomRaceMission.MissionId)) StoryProgress.CompleteMission(ShowroomRaceMission.MissionId);
            PackageDropMission chapter2 = Chapter2(false);
            if (chapter2 != null && !chapter2.IsRunning) chapter2.Abort();
            HitListMission chapter3 = Chapter3(false);
            if (chapter3 != null && !chapter3.IsRunning) chapter3.Abort();
            DeliveryMission chapter4 = Chapter4(false);
            if (chapter4 != null && !chapter4.IsRunning) chapter4.Abort();
            if (upTo >= 5)
            {
                ShowroomRaceMission chapter5 = Chapter5(false);
                if (chapter5 != null && !chapter5.IsRunning) chapter5.Abort();
            }
        }

        // ---------------------------------------------------------------- Chapter 6 "The Betrayal"

        private const string Chapter6Menu = "Tools/OpenworldCrime/Story/Chapter 6 (The Betrayal)/";

        [MenuItem(Chapter6Menu + "Reset (plays after the showroom race)")]
        private static void ResetChapter6()
        {
            StoryProgress.ResetMission(BetrayalMission.MissionId);
            BetrayalMission mission = Chapter6(false);
            if (mission != null) mission.Abort();
            Debug.Log("[Story] Chapter 6 reset: the Don calls again after the showroom race.");
        }

        [MenuItem(Chapter6Menu + "Start The Don's Call (Play mode)")]
        private static void StartChapter6Call() => Begin6(BetrayalMission.Checkpoint.Call);

        [MenuItem(Chapter6Menu + "Skip To The Airport (Play mode, by the jeep)")]
        private static void SkipToChapter6Airport()
        {
            BetrayalMission mission = Chapter6(true);
            if (mission == null) return;
            mission.DebugTeleportToAirport();
            Begin6(BetrayalMission.Checkpoint.Airport);
        }

        [MenuItem(Chapter6Menu + "Skip To The Reveal (Play mode)")]
        private static void SkipToChapter6Reveal() => Begin6(BetrayalMission.Checkpoint.Reveal);

        [MenuItem(Chapter6Menu + "Skip To The Port (Play mode)")]
        private static void SkipToChapter6Port()
        {
            BetrayalMission mission = Chapter6(true);
            if (mission == null) return;
            mission.DebugTeleportToPort();
            Begin6(BetrayalMission.Checkpoint.Port);
        }

        [MenuItem(Chapter6Menu + "Skip To The Flight (Play mode, in the helicopter)")]
        private static void SkipToChapter6Flight() => Begin6(BetrayalMission.Checkpoint.Flight);

        [MenuItem(Chapter6Menu + "Skip To The Rooftop Escape (Play mode)")]
        private static void SkipToChapter6Rooftop() => Begin6(BetrayalMission.Checkpoint.Rooftop);

        [MenuItem(Chapter6Menu + "Start The Don's Call (Play mode)", true)]
        [MenuItem(Chapter6Menu + "Skip To The Airport (Play mode, by the jeep)", true)]
        [MenuItem(Chapter6Menu + "Skip To The Reveal (Play mode)", true)]
        [MenuItem(Chapter6Menu + "Skip To The Port (Play mode)", true)]
        [MenuItem(Chapter6Menu + "Skip To The Flight (Play mode, in the helicopter)", true)]
        [MenuItem(Chapter6Menu + "Skip To The Rooftop Escape (Play mode)", true)]
        private static bool InPlayMode6() => Application.isPlaying;

        private static void Begin6(BetrayalMission.Checkpoint checkpoint)
        {
            BetrayalMission mission = Chapter6(true);
            if (mission == null) return;
            MarkEarlierChaptersDone(5);
            mission.Begin(checkpoint);
        }

        private static BetrayalMission Chapter6(bool required)
        {
            if (!Application.isPlaying) return null;
            var mission = Object.FindFirstObjectByType<BetrayalMission>();
            if (mission == null && required) Debug.LogWarning("[Story] No Chapter 6 mission in the running scene (StoryFinaleAddons installs it in the gameplay scene).");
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
            // Chapters 5 and 6 are not in StoryProgress's own list yet: reset here, and the showroom and garages locked again.
            StoryProgress.ResetMission(ShowroomRaceMission.MissionId);
            StoryProgress.ResetMission(BetrayalMission.MissionId);
            LockShowroomAndGarages();
            PlayerPrefs.DeleteKey(OpenworldCrime.Economy.SaveManager.PrefsKey);   // the save (money, weapons): $0 and no guns on the next start
            PlayerPrefs.Save();
            Debug.Log("[Story] New game: prologue, opening mission, Chapters 2 to 6 play again; $0 and no guns on the next ENTER GAME.");
        }
    }
}
