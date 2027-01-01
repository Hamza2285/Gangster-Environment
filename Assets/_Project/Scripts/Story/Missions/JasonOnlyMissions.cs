using OpenworldCrime.Player;
using UnityEngine;

namespace OpenworldCrime.Story.Missions
{
    /// <summary>
    /// The story is Jason's: missions only go on while he is played (they wait for him by themselves). This tells the player so
    /// when another character gets to where a mission sends them (the GPS point a mission holds, a job's "EM" marker or Mia's "M" marker): a short
    /// message to switch to Jason, shown again every few seconds while they stay there. Starts by itself; checks a few times a second.
    /// </summary>
    public class JasonOnlyMissions : MonoBehaviour
    {
        const string Jason = "jason";
        const float Radius = 18f;        // metres around a mission's GPS point
        const float Height = 12f;
        const float Repeat = 6f;         // seconds between messages while still there
        const float CheckEvery = 0.25f;

        float nextCheck, nextMessage;
        bool there;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Create()
        {
            if (FindFirstObjectByType<JasonOnlyMissions>() != null) return;
            var go = new GameObject("Jason Only Missions");
            DontDestroyOnLoad(go);
            go.AddComponent<JasonOnlyMissions>();
        }

        void Update()
        {
            if (Time.unscaledTime < nextCheck) return;
            nextCheck = Time.unscaledTime + CheckEvery;

            bool now = AtMissionPlace();
            if (!now) { there = false; return; }
            if (there && Time.unscaledTime < nextMessage) return;
            there = true;
            nextMessage = Time.unscaledTime + Repeat;
            string how = GameInput.MobileControls ? "hold the character picture" : "hold Alt";
            if (GameMapUI.Instance != null)
                GameMapUI.Instance.ShowMessage("Missions can only be played with Jason - " + how + " to switch to him", 4f, "MISSION");
        }

        // Someone other than Jason is played and stands (or drives) where a mission wants Jason.
        static bool AtMissionPlace()
        {
            if (PlayableCharacter.CurrentId == Jason || GamePlayer.MenuOpen) return false;
            IGamePlayer player = GamePlayer.Current;
            if (player == null) return false;
            Vector3 p = player.transform.position;

            var gps = WaypointSystem.Instance;
            if (gps != null && gps.Pinned && Near(p, gps.MarkerPosition, Radius)) return true;

            // One of the Don's jobs waiting at its "EM" marker (no GPS route then).
            Vector3? job = DonJobMeeting.WaitingAt;
            if (job.HasValue && Near(p, job.Value, 8f)) return true;

            var mia = MiaMissionMarker.Instance;
            return mia != null && mia.Shown && Near(p, mia.Position, mia.Radius + 3f);
        }

        static bool Near(Vector3 p, Vector3 goal, float radius)
        {
            if (Mathf.Abs(p.y - goal.y) > Height) return false;
            p.y = goal.y = 0f;
            return (p - goal).sqrMagnitude <= radius * radius;
        }
    }
}
