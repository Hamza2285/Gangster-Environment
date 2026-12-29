using System;
using UnityEngine;

namespace OpenworldCrime.Story.Missions
{
    /// <summary>
    /// Plays Hamza's side mission "Mia's ride" (MiaRideMission, his file, not edited) as a story beat: the story's own lines
    /// replace the ride's call / pick-up / chat / drop-off lines for this one ride (the ride finds their recordings in <see cref="StoryVoices"/>;
    /// the failure lines keep their recordings), then everything is put back. A ride counts as done when it reports Mia dropped
    /// off (<see cref="MiaRideMission.OnRideCompleted"/>); any other ending (missed call, failed ride) counts as not done. Plain object owned by the mission that uses it (<see cref="HitListMission"/>).
    /// </summary>
    public sealed class MiaRideStoryCall
    {
        private readonly string[] storyLines;
        private string[] savedLines;
        private AudioClip[] savedVoices;
        private MiaRideMission ride;
        private bool linesSwapped;
        private bool paid;

        /// <param name="lines">Replacement lines from index 0 ("MIA:  ..." / "JASON:  ..."); later lines stay the ride's own.</param>
        public MiaRideStoryCall(string[] lines) => storyLines = lines ?? new string[0];

        /// <summary>The ride component of the scene (Hamza's, a Singleton), or null when the scene has none.</summary>
        public static MiaRideMission Ride => MiaRideMission.Instance;

        /// <summary>True from the ring until the ride is over (passed or not).</summary>
        public static bool Running => MiaRideMission.Running;

        /// <summary>Where this ride ends instead of a clothes store: a door, the point outside it, and its name ("the night club").</summary>
        public Transform DestinationDoor, DestinationExit;
        public string DestinationName;

        /// <summary>True once the ride that was started last has ended with Mia dropped off.</summary>
        public bool Completed => paid;

        /// <summary>
        /// Asks Mia to call now with the story lines. The ride only starts when its own conditions allow (Jason in free roam, no
        /// stars, no call, no other mission's route, ...; his own route does not hold it up): returns true once it is ringing; call again later otherwise.
        /// </summary>
        public bool TryCall()
        {
            ride = Ride;
            if (ride == null) return false;
            if (MiaRideMission.Running) return false;
            SwapLines();
            paid = false;
            MiaRideMission.OnRideCompleted -= HandleDone;
            MiaRideMission.OnRideCompleted += HandleDone;
            if (DestinationDoor != null) ride.SetDestination(DestinationDoor, DestinationExit, DestinationName);
            if (ride.CallForStory()) return true;
            Restore();
            return false;
        }

        /// <summary>Puts the ride's own lines and voices back and stops listening (call when the ride is over, or on teardown).</summary>
        public void Restore()
        {
            MiaRideMission.OnRideCompleted -= HandleDone;
            if (DestinationDoor != null && ride != null) ride.ClearDestination();
            if (!linesSwapped) return;
            for (int i = 0; i < savedLines.Length; i++) MiaRideMission.Lines[i] = savedLines[i];
            if (ride != null) ride.voices = savedVoices;
            linesSwapped = false;
        }

        private void SwapLines()
        {
            if (linesSwapped) return;
            string[] lines = MiaRideMission.Lines;
            int count = Mathf.Min(storyLines.Length, lines.Length);
            savedLines = new string[count];
            for (int i = 0; i < count; i++) { savedLines[i] = lines[i]; lines[i] = storyLines[i]; }
            savedVoices = ride.voices;
            var voices = new AudioClip[Mathf.Max(lines.Length, savedVoices != null ? savedVoices.Length : 0)];
            for (int i = count; i < voices.Length; i++) voices[i] = savedVoices != null && i < savedVoices.Length ? savedVoices[i] : null;
            ride.voices = voices;
            linesSwapped = true;
        }

        private void HandleDone() => paid = true;
    }
}
