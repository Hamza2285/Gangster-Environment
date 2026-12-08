using System;
using System.Collections.Generic;
using UnityEngine;

namespace OpenworldCrime.Story
{
    /// <summary>What a <see cref="StoryCue"/> tells its target (an actor or a prop in the room) to do.</summary>
    public enum StoryCueAction
    {
        /// <summary>Actor: cross-fade to the Animator state named in Anchor (Duration = fade seconds).</summary>
        PlayAnimation,
        /// <summary>Actor: turn the head toward Anchor (an anchor, a prop id or an actor id). Value = weight (0 = default 1).</summary>
        LookAt,
        /// <summary>Actor: stop looking at anything in particular.</summary>
        ClearLookAt,
        /// <summary>Actor: lean the upper body forward (Value 0..1, negative leans back). Applied on top of the hand IK, so
        /// keep it small (about 0.3) while the hands are placed on something, or they drift off it.</summary>
        Lean,
        /// <summary>Actor: both hands on Anchor (IK). Value = how far apart the hands are (m).</summary>
        HandsOn,
        /// <summary>Actor: right hand on Anchor (IK), e.g. a prop that is being slid.</summary>
        RightHandOn,
        /// <summary>Actor: hands back to the animation.</summary>
        ReleaseHands,
        /// <summary>Actor: walk to Anchor (several anchors separated by commas = a path). Value = speed m/s.</summary>
        WalkTo,
        /// <summary>Actor or prop: jump to Anchor's position and rotation.</summary>
        PlaceAt,
        /// <summary>Prop: travel to Anchor over Duration seconds (Value = height of the arc).</summary>
        MoveTo,
        /// <summary>Prop: ride along with Anchor (e.g. "Moreno/hand").</summary>
        AttachTo,
        /// <summary>Prop: swing around its hinge to Value degrees over Duration seconds (doors).</summary>
        Swing,
        Show,
        Hide,
        /// <summary>Only plays the cue's Sound at the target.</summary>
        PlaySound,
    }

    /// <summary>One timed instruction for something in the room, fired during a shot.</summary>
    [Serializable]
    public class StoryCue
    {
        [Tooltip("Seconds after the shot starts.")]
        [Min(0f)] public float delay;
        [Tooltip("Id of the StoryActor / StoryProp in the room.")]
        public string target = "";
        public StoryCueAction action;
        [Tooltip("Anchor / prop / actor id, or the Animator state for PlayAnimation. \"Actor/hand\" = that actor's right hand.")]
        public string anchor = "";
        public float value;
        [Min(0f)] public float duration;
        [Tooltip("Optional sound played at the target when the cue fires.")]
        public AudioClip sound;
        [Range(0f, 1f)] public float soundVolume = 1f;
    }

    /// <summary>One shot: a camera set-up, an optional line of dialogue, and what happens in the room meanwhile.</summary>
    [Serializable]
    public class StoryShot
    {
        [Tooltip("Note for the team (not shown in game).")]
        public string label = "";

        [Header("Camera")]
        [Tooltip("Camera anchor (a child of the director's Camera Anchors) the shot starts on.")]
        public string cameraAnchor = "Wide";
        [Tooltip("Optional: the camera glides to this anchor over the shot.")]
        public string cameraAnchorEnd = "";
        [Tooltip("Metres the camera creeps forward over the shot (a slow push-in).")]
        public float pushIn;
        [Range(10f, 90f)] public float fieldOfView = 40f;
        [Tooltip("0 = same as Field Of View.")]
        [Range(0f, 90f)] public float fieldOfViewEnd;
        [Tooltip("Handheld drift (0 = locked off).")]
        [Range(0f, 1f)] public float handheld = 0.25f;

        [Header("Line")]
        [Tooltip("Shown above the subtitle, e.g. MORENO. Empty: no subtitle.")]
        public string speaker = "";
        [TextArea(2, 4)] public string line = "";
        [Tooltip("Recorded line (optional). The shot lasts at least as long as the recording.")]
        public AudioClip voice;

        [Header("Timing")]
        [Tooltip("Seconds. 0 = from the recording, or from the length of the line when there is none.")]
        [Min(0f)] public float duration;
        [Tooltip("Extra seconds after the line before the cut.")]
        [Min(0f)] public float holdAfter = 0.4f;

        [Header("Room")]
        public List<StoryCue> cues = new List<StoryCue>();

        public bool HasLine => !string.IsNullOrEmpty(line);
    }

    /// <summary>
    /// One interrogation-room scene (the prologue, or a "back in the room" interlude between missions): authored data only,
    /// never changed at runtime. Played by a <see cref="StoryDirector"/> in <see cref="roomScene"/>; when it ends the game
    /// loads <see cref="nextScene"/>.
    /// </summary>
    [CreateAssetMenu(menuName = "OpenworldCrime/Story/Story Scene", fileName = "StoryScene")]
    public class StoryScene : ScriptableObject
    {
        [Tooltip("Shown nowhere; for the team.")]
        public string title = "";
        [Tooltip("Unity scene (build settings name) the room scene plays in.")]
        public string roomScene = "preMissionScene";
        [Tooltip("Scene loaded (through the loading screen) when it ends.")]
        public string nextScene = "Gangstar_Gameplay";

        [Header("Opening")]
        [Tooltip("Cues applied before the first frame (where everyone starts).")]
        public List<StoryCue> setup = new List<StoryCue>();
        [Min(0f)] public float fadeInSeconds = 1.2f;

        [Header("Ending")]
        [Tooltip("Colour of the flash into the flashback.")]
        public Color flashColor = Color.white;
        [Tooltip("Card on black after the flash (e.g. THREE YEARS EARLIER). Empty: none.")]
        public string endCaption = "";
        [Min(0f)] public float endCaptionSeconds = 2.2f;

        [Header("Shots")]
        public List<StoryShot> shots = new List<StoryShot>();

        [Header("Line timing (when a line has no recording)")]
        [Min(0f)] public float secondsPerWord = 0.34f;
        [Min(0f)] public float minLineSeconds = 2.2f;
        [Min(0f)] public float silentShotSeconds = 3f;

        /// <summary>How long a shot runs when it is not cut short.</summary>
        public float ShotSeconds(StoryShot shot)
        {
            if (shot.duration > 0f) return shot.duration;
            float seconds = silentShotSeconds;
            if (shot.HasLine)
            {
                int words = shot.line.Split(new[] { ' ', '\n' }, StringSplitOptions.RemoveEmptyEntries).Length;
                seconds = Mathf.Max(minLineSeconds, 0.6f + words * secondsPerWord);
            }
            if (shot.voice != null) seconds = Mathf.Max(seconds, shot.voice.length + 0.2f);
            return seconds + shot.holdAfter;
        }
    }
}
