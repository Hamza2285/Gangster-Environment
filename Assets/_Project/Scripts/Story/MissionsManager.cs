using System.Collections.Generic;
using UnityEngine;

namespace OpenworldCrime.Story
{
    /// <summary>
    /// Testing: one checkbox per mission. When the game starts, a checked mission counts as completed and an unchecked one has
    /// to be played (from its start). Edited in Tools > OpenworldCrime > Missions Manager. Applied once per launch, before the
    /// first scene loads, so what is completed while playing stays completed until the game is started again. Only in the editor
    /// and in development builds: a release build keeps the player's own progress.
    /// </summary>
    public class MissionsManager : ScriptableObject
    {
        public const string ResourcePath = "Story/MissionsManager";
        public const string PrologueId = "prologue";
        public const string IntroId = "intro";

        [System.Serializable]
        public class Mission
        {
            public string id;
            public string title;
            [Tooltip("Checked: counts as completed. Unchecked: the player has to complete it.")]
            public bool completed;
        }

        [Tooltip("Off: the checkboxes are ignored and the game uses its normal saved progress.")]
        [SerializeField] private bool useCheckboxes = true;
        [Tooltip("In story order.")]
        [SerializeField] private List<Mission> missions = new List<Mission>();

        public bool UseCheckboxes => useCheckboxes;
        public IReadOnlyList<Mission> Missions => missions;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void ApplyOnLaunch()
        {
            if (!Debug.isDebugBuild) return;   // true in the editor and in development builds
            var manager = Resources.Load<MissionsManager>(ResourcePath);
            if (manager != null && manager.useCheckboxes) manager.Apply();
        }

        /// <summary>Writes the checkboxes into the saved story progress.</summary>
        public void Apply()
        {
            var log = new System.Text.StringBuilder("[Missions Manager]");
            foreach (Mission mission in missions)
            {
                if (string.IsNullOrEmpty(mission.id)) continue;
                SetCompleted(mission.id, mission.completed);
                log.Append(mission.completed ? "  [x] " : "  [ ] ").Append(mission.title);
            }
            Debug.Log(log.ToString());
        }

        private static void SetCompleted(string id, bool completed)
        {
            switch (id)
            {
                case PrologueId:
                    if (completed) StoryProgress.CompleteChapter(0);
                    else StoryProgress.ResetChapters();
                    break;
                case IntroId:
                    StoryProgress.SetIntroMissionDone(completed);
                    StoryProgress.SetFirstMealDone(completed);   // the food cart step after Mia's call is part of it
                    break;
                default:
                    if (completed) StoryProgress.CompleteMission(id);
                    else StoryProgress.ResetMission(id);
                    // Chapter 3 opens the gun shops on the way, and Mia's "M" marker, so they follow its checkbox.
                    if (id == StoryProgress.GunShopMissionId)
                    {
                        if (completed) StoryProgress.UnlockGunShop();
                        else StoryProgress.ResetGunShopLock();
                        StoryProgress.SetMiaMissionsUnlocked(completed);
                        // Mia's ride in it ends at a clothes store, which opens the clothes shops.
                        if (completed) ShopStoryLock.Unlock(ShopStoryLock.Kind.Clothing);
                        else ShopStoryLock.Lock(ShopStoryLock.Kind.Clothing);
                        // Unticked: the "EM" and "M" map guides at its start are shown again.
                        if (!completed) { PlayerPrefs.DeleteKey("Tutorial.EmIconSeen"); PlayerPrefs.DeleteKey("Tutorial.MiaIconSeen"); }
                        // ...and the phone guide to the weapons after the first gun.
                        if (!completed) PlayerPrefs.DeleteKey(OpenworldCrime.Story.Missions.HitListMission.WeaponsGuideKey);
                    }
                    // Mia's ride to the night club opens the club.
                    if (id == StoryProgress.MiaClubMissionId)
                    {
                        if (completed) ShopStoryLock.Unlock(ShopStoryLock.Kind.Club);
                        else ShopStoryLock.Lock(ShopStoryLock.Kind.Club);
                    }
                    // The same for Chapter 5 with the car showroom and the garages.
                    if (id == StoryProgress.ShowroomMissionId)
                    {
                        // Unticked: the phone guide to the Cars app after it is shown again.
                        if (!completed) PlayerPrefs.DeleteKey(OpenworldCrime.Story.Missions.ShowroomRaceMission.CarsGuideKey);
                        foreach (var kind in new[] { ShopStoryLock.Kind.Showroom, ShopStoryLock.Kind.Garage })
                            if (completed) ShopStoryLock.Unlock(kind);
                            else ShopStoryLock.Lock(kind);
                    }
                    break;
            }
        }

#if UNITY_EDITOR
        /// <summary>Adds a row for every mission the story knows that has none yet. True when something was added.</summary>
        public bool AddMissing()
        {
            bool added = Add(PrologueId, "Prologue: the interrogation");
            added |= Add(IntroId, "Mission 1: Lose the cops (then eat at a food cart)");
            for (int i = 0; i < StoryProgress.MissionIds.Length; i++)
            {
                string id = StoryProgress.MissionIds[i];
                string title = id == "chapter2_package_drop" ? "The Drop (boat and packages)"
                             : id == "chapter3_hit_list" ? "The List (Mia's ride to the clothes shop, gun, three targets)"
                             : id == "chapter4_delivery" ? "The Delivery (Don Emelio's car to the docks)"
                             : id == StoryProgress.ShowroomMissionId ? "The Showroom (new car, paint, race)"
                             : id == StoryProgress.MiaClubMissionId ? "Mia's Night Out (ride to the club, opens it)"
                             : id == "chapter6_betrayal" ? "The Betrayal (jet, helicopter, parachute escape)"
                             : id.Replace('_', ' ');
                added |= Add(id, "Mission " + (i + 2) + ": " + title);
            }
            // In story order, and the numbers in the titles follow it (a mission added later goes in its place).
            for (int i = 0; i < StoryProgress.MissionIds.Length; i++)
            {
                int at = missions.FindIndex(m => m.id == StoryProgress.MissionIds[i]);
                int want = missions.FindIndex(m => m.id == IntroId) + 1 + i;
                if (at < 0 || want <= 0 || want >= missions.Count) continue;
                if (at != want) { var row = missions[at]; missions.RemoveAt(at); missions.Insert(want, row); added = true; }
                string title = missions[want].title ?? "";
                int colon = title.IndexOf(':');
                string fixedTitle = "Mission " + (i + 2) + (colon >= 0 ? title.Substring(colon) : ": " + title);
                if (title.StartsWith("Mission ") && fixedTitle != title) { missions[want].title = fixedTitle; added = true; }
            }
            return added;
        }

        private bool Add(string id, string title)
        {
            if (missions.Exists(m => m.id == id)) return false;
            missions.Add(new Mission { id = id, title = title });
            return true;
        }
#endif
    }
}
