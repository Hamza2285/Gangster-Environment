using System;
using System.Collections.Generic;
using UnityEngine;

namespace OpenworldCrime.Story.Missions
{
    /// <summary>
    /// Recordings of the lines that live in code instead of a mission data asset (Mia's rides), found by "SPEAKER:  line".
    /// Filled by the editor tool "Tools/OpenworldCrime/Story/Assign Story Voices"; the missions' own lines carry their clip
    /// in <see cref="MissionLine.voice"/>.
    /// </summary>
    public class StoryVoices : ScriptableObject
    {
        public const string ResourcePath = "Story/StoryVoices";

        [Serializable]
        public struct Entry
        {
            [Tooltip("The line as the code writes it: \"SPEAKER:  line\".")]
            public string line;
            public AudioClip clip;
        }

        public Entry[] entries = new Entry[0];

        private static StoryVoices instance;
        private Dictionary<string, AudioClip> lookup;

        /// <summary>The recording of a line, or null when it has none.</summary>
        public static AudioClip Find(string line)
        {
            if (string.IsNullOrEmpty(line)) return null;
            if (instance == null) instance = Resources.Load<StoryVoices>(ResourcePath);
            if (instance == null) return null;
            if (instance.lookup == null)
            {
                instance.lookup = new Dictionary<string, AudioClip>();
                foreach (Entry e in instance.entries) if (e.clip != null) instance.lookup[e.line] = e.clip;
            }
            return instance.lookup.TryGetValue(line, out AudioClip clip) ? clip : null;
        }
    }

    /// <summary>Speaks a mission line over everything else: engines, sirens and the radio drop under it.</summary>
    public static class MissionVoice
    {
        /// <summary>Plays the line's recording (none: silence, the last one stops). Makes the source on first use.</summary>
        public static void Play(Component owner, ref AudioSource source, MissionLine line)
        {
            if (source == null)
            {
                source = owner.gameObject.AddComponent<AudioSource>();
                source.playOnAwake = false;
                source.spatialBlend = 0f;
            }
            source.Stop();
            if (line == null || line.voice == null) return;
            VoiceDucker.Speak(source);
            source.clip = line.voice;
            source.Play();
            CityStoryMission.VoiceStarted(source);   // (the lip sync)
        }

        public static void Stop(AudioSource source)
        {
            if (source != null) source.Stop();
        }
    }
}
