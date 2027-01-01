using OpenworldCrime.Economy;
using OpenworldCrime.Shops;
using OpenworldCrime.Story.Missions;
using UnityEngine;

namespace OpenworldCrime.Story
{
    /// <summary>
    /// CONTINUE / NEW GAME on the main menu: whether there is a game to go on with, and starting over. A new game clears the
    /// story, money, weapons, cars, clothes and the "seen" flags of the guides; the player's settings (graphics, volume, minimap
    /// shape, driving style, camera, accepted terms) stay. A system that saves something new for a playthrough adds its key here.
    /// </summary>
    public static class NewGame
    {
        private static readonly string[] Characters = { "", "girl." };   // Jason's wardrobe keys have no name in them

        /// <summary>The player has played before: there is progress to go on with.</summary>
        public static bool HasProgress
        {
            get
            {
                if (StoryProgress.ChapterIndex > 0 || StoryProgress.IntroMissionDone) return true;
                foreach (string id in StoryProgress.MissionIds)
                    if (StoryProgress.IsMissionDone(id) || StoryProgress.GetMissionCheckpoint(id) > 0) return true;
                return PlayerPrefs.HasKey(SaveManager.PrefsKey);   // written in the city
            }
        }

        /// <summary>Everything back to how a new player finds it. Call it from the menu (nothing of the city is loaded then).</summary>
        public static void Reset()
        {
            StoryProgress.ResetAll();
            StoryProgress.SetFirstMealDone(false);
            StoryProgress.SetMiaMissionsUnlocked(false);
            ShopStoryLock.LockAll();
            AirUnlock.Forget();
            foreach (string id in StoryProgress.MissionIds)
            {
                PlayerPrefs.DeleteKey("Mission_" + id + "_ContactSpot");
                PlayerPrefs.DeleteKey("Mission_" + id + "_ReturnSpot");
            }

            if (SaveManager.Instance != null) SaveManager.Instance.ResetSave();
            PlayerPrefs.DeleteKey(SaveManager.PrefsKey);   // money, weapons, ammo, race times
            WeaponLoadout.Forget();
            OwnedCars.Forget();
            foreach (string who in Characters)
            {
                PlayerPrefs.DeleteKey("Wardrobe." + who + "Equipped");
                PlayerPrefs.DeleteKey("Wardrobe." + who + "Owned");
            }

            PlayerPrefs.DeleteKey(MapTutorial.DoneKey);
            foreach (string guide in new[] { HitListMission.EmGuideKey, HitListMission.MiaGuideKey, HitListMission.WeaponsGuideKey, ShowroomRaceMission.CarsGuideKey })
                PlayerPrefs.DeleteKey(guide);
            PlayerPrefs.Save();
        }
    }
}
