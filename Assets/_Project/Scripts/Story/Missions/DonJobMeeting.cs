using System;
using System.Collections;
using OpenworldCrime.Player;
using UnityEngine;

namespace OpenworldCrime.Story.Missions
{
    /// <summary>
    /// The Don's jobs are not phoned in: after the boat job each one waits at its meeting, marked by the "EM" icon on the maps,
    /// with no GPS route and no objective until Jason is near, so the player goes there when he wants to. Shared by Chapters 3-6.
    /// </summary>
    public static class DonJobMeeting
    {
        /// <summary>Metres from the meeting within which its objective shows (farther away the player is free).</summary>
        public const float ObjectiveRange = 60f;

        /// <summary>Where one of the Don's jobs waits for Jason, null when none does.</summary>
        public static Vector3? WaitingAt { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => WaitingAt = null;

        /// <summary>
        /// Ends when Jason is on foot within <paramref name="radius"/> of <paramref name="meeting"/> with nothing else on (a ride
        /// with Mia, a race, the paramedic job, the police). <paramref name="crew"/> turn their heads to him as he comes close.
        /// </summary>
        public static IEnumerator Wait(Func<bool> playerReady, Func<Transform> playerHead, Vector3 meeting, float radius,
                                       string objective, string objectiveTalk, float talkRange, params MissionNpc[] crew)
        {
            WaitingAt = meeting;
            string shown = "";
            try
            {
                while (true)
                {
                    IGamePlayer player = GamePlayer.Current;
                    var driver = player != null ? player.transform.GetComponent<PlayerVehicleInteraction>() : null;
                    if (driver == null || !playerReady()) { yield return null; continue; }
                    Vector3 d = driver.transform.position - meeting;
                    d.y = 0f;
                    float distance = d.magnitude;
                    bool busy = MiaRideMission.Running || MissionHud.PoliceHold || OpenworldCrime.Racing.RaceManager.IsRaceActive
                                || AmbulanceMission.Instance != null && AmbulanceMission.Instance.Running;
                    if (!busy && distance <= radius && driver.State == VehicleInteractionState.OnFoot) break;
                    string want = busy || distance > ObjectiveRange ? ""
                        : distance < talkRange && driver.State == VehicleInteractionState.InVehicle ? objectiveTalk : objective;
                    // Only what this step put up is changed (other jobs keep their own objective meanwhile).
                    if (want != shown) { MissionHud.SetObjective(want); shown = want; }
                    Transform look = distance < 14f ? playerHead() : null;
                    foreach (MissionNpc npc in crew) if (npc != null) npc.LookAt(look);
                    yield return null;
                }
            }
            finally
            {
                WaitingAt = null;
                if (shown != "") MissionHud.SetObjective("");
            }
        }
    }
}
