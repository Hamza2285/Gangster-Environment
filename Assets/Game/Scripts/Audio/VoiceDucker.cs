using System.Collections.Generic;
using UnityEngine;

// Dialogue over everything: while a registered voice source is speaking, every other sound in the scene (engines, sirens,
// tyres, the car radio, traffic, footsteps, music) is turned down to Duck Level - steadily: it stays down through the short
// gaps between lines (no pumping up and down between them) and comes back gently afterwards.
// Works on any AudioSource without an audio mixer: each one's own volume is remembered and scaled. A script that sets its
// source's volume every frame or physics step (RCC engine sounds, in FixedUpdate) is followed - this runs after it in both,
// so the engine never flickers back to full volume between our writes.
// Voices register with Speak(source) (the source is kept as a voice for good) and are never ducked themselves.
[DisallowMultipleComponent]
[DefaultExecutionOrder(32000)]   // after every other script has set its sounds' volumes for the frame (RCC engines do it late)
public class VoiceDucker : MonoBehaviour
{
    const float DuckLevel = 0.45f;     // other sounds at 45 % (about -7 dB) under a line: still there, behind the words
    const float FadeDown = 0.25f;      // seconds to get out of the way of a line
    const float Hold = 1.2f;           // stays down this long after a line, so the gap to the next one does not pump
    const float FadeUp = 1.2f;         // seconds to come back after that
    const float Rescan = 0.5f;         // how often new sound sources are picked up while ducking

    static VoiceDucker instance;
    readonly HashSet<AudioSource> voices = new HashSet<AudioSource>();

    class Ducked { public float baseVolume, lastSet; }
    readonly Dictionary<AudioSource, Ducked> ducked = new Dictionary<AudioSource, Ducked>();
    readonly List<AudioSource> scratch = new List<AudioSource>();
    float level = 1f, nextScan, lastSpoke = -100f;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() => instance = null;

    /// <summary>Marks the source as a voice (never ducked) and keeps the rest down while it plays.</summary>
    public static void Speak(AudioSource voice)
    {
        if (voice == null) return;
        if (instance == null)
        {
            var go = new GameObject("[Voice Ducker]");
            instance = go.AddComponent<VoiceDucker>();
        }
        instance.voices.Add(voice);
        voice.bypassListenerEffects = true;
        voice.bypassReverbZones = true;
        voice.priority = 0;
        // A voice that was ducked as an ordinary sound before it was registered gets its own volume back.
        if (instance.ducked.TryGetValue(voice, out Ducked d)) { voice.volume = d.baseVolume; instance.ducked.Remove(voice); }
    }

    bool Speaking()
    {
        foreach (var v in voices) if (v != null && v.isPlaying) return true;
        return false;
    }

    // Re-applied right after the physics step too: RCC writes its engine volumes in FixedUpdate.
    void FixedUpdate()
    {
        if (ducked.Count > 0 && level < 0.999f) Apply();
    }

    void LateUpdate()
    {
        if (Speaking()) lastSpoke = Time.unscaledTime;
        bool down = Time.unscaledTime - lastSpoke < Hold;
        float target = down ? DuckLevel : 1f;
        float rate = (1f - DuckLevel) / (down ? FadeDown : FadeUp);
        level = Mathf.MoveTowards(level, target, rate * Time.unscaledDeltaTime);

        if (level < 0.999f && Time.unscaledTime >= nextScan)
        {
            nextScan = Time.unscaledTime + Rescan;
            foreach (var source in FindObjectsByType<AudioSource>(FindObjectsSortMode.None))
                if (source != null && !voices.Contains(source) && !ducked.ContainsKey(source))
                    ducked[source] = new Ducked { baseVolume = source.volume, lastSet = -1f };
        }

        Apply();
    }

    void Apply()
    {
        scratch.Clear();
        foreach (var pair in ducked)
        {
            AudioSource source = pair.Key;
            if (source == null) { scratch.Add(source); continue; }
            Ducked d = pair.Value;
            // Changed by its own script since our last write: that is its new volume.
            if (d.lastSet >= 0f && !Mathf.Approximately(source.volume, d.lastSet)) d.baseVolume = source.volume;
            if (level >= 0.999f)
            {
                source.volume = d.baseVolume;    // back to normal: let go of it
                scratch.Add(source);
                continue;
            }
            d.lastSet = d.baseVolume * level;
            source.volume = d.lastSet;
        }
        foreach (var source in scratch) ducked.Remove(source);
    }

    void OnDestroy()
    {
        foreach (var pair in ducked) if (pair.Key != null) pair.Key.volume = pair.Value.baseVolume;
        ducked.Clear();
        if (instance == this) instance = null;
    }
}
