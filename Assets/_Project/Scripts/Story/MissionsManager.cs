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
                    break;
                default:
                    if (completed) StoryProgress.CompleteMission(id);
                    else StoryProgress.ResetMission(id);
                    // Chapter 3 opens the gun shops on the way, so they follow its checkbox.
                    if (id == StoryProgress.GunShopMissionId)
                    {
                        if (completed) StoryProgress.UnlockGunShop();
                        else StoryProgress.ResetGunShopLock();
                    }
                    break;
            }
        }

#if UNITY_EDITOR
        /// <summary>Adds a row for every mission the story knows that has none yet. True when something was added.</summary>
        public bool AddMissing()
        {
            bool added = Add(PrologueId, "Prologue: the interrogation");
            added |= Add(IntroId, "Mission 1: Lose the cops");
            for (int i = 0; i < StoryProgress.MissionIds.Length; i++)
            {
                string id = StoryProgress.MissionIds[i];
                string title = id == "chapter2_package_drop" ? "The Drop (boat and packages)"
                             : id == "chapter3_hit_list" ? "The List (Mia's ride, gun, three targets)"
                             : id == "chapter4_delivery" ? "The Delivery (Don Emelio's car to the docks)"
                             : id.Replace('_', ' ');
                added |= Add(id, "Mission " + (i + 2) + ": " + title);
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
