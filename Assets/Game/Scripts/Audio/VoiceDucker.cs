using System.Collections.Generic;
using UnityEngine;

// Dialogue over everything: while a registered voice source is speaking, every other sound in the scene (engines, sirens,
// tyres, the car radio, traffic, footsteps, music) moves into the background - turned down to Duck Level and muffled (a
// low-pass on the listener, so the engine keeps its rumble but the sirens' and tyres' highs stop fighting the words) - and
// comes back once nobody speaks. The voices skip the listener's filter, so they stay clean.
// Works on any AudioSource without an audio mixer: each one's own volume is remembered and scaled. A script that sets its
// source's volume every frame (RCC engine sounds) is followed: its new value becomes the one that is scaled.
// Voices register with Speak(source) (the source is kept as a voice for good) and are never ducked themselves.
[DisallowMultipleComponent]
[DefaultExecutionOrder(32000)]   // after every other script has set its sounds' volumes for the frame (RCC engines do it late)
public class VoiceDucker : MonoBehaviour
{
    const float DuckLevel = 0.4f;      // other sounds at 40 % (about -8 dB) under a line: still there, behind the words
    const float MuffleCutoff = 1500f;  // Hz: the background's top end under a line (engine rumble stays, screech goes)
    const float OpenCutoff = 22000f;
    const float FadeDown = 0.15f;      // seconds to get out of the way of a line
    const float FadeUp = 0.6f;         // seconds to come back after it
    const float Rescan = 0.5f;         // how often new sound sources are picked up while ducking

    static VoiceDucker instance;
    readonly HashSet<AudioSource> voices = new HashSet<AudioSource>();

    class Ducked { public float baseVolume, lastSet; }
    readonly Dictionary<AudioSource, Ducked> ducked = new Dictionary<AudioSource, Ducked>();
    readonly List<AudioSource> scratch = new List<AudioSource>();
    float level = 1f, nextScan;
    AudioListener listener;
    AudioLowPassFilter muffle;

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

    void LateUpdate()
    {
        bool speaking = Speaking();
        float target = speaking ? DuckLevel : 1f;
        float rate = (1f - DuckLevel) / (speaking ? FadeDown : FadeUp);
        level = Mathf.MoveTowards(level, target, rate * Time.unscaledDeltaTime);

        if (level < 0.999f && Time.unscaledTime >= nextScan)
        {
            nextScan = Time.unscaledTime + Rescan;
            foreach (var source in FindObjectsByType<AudioSource>(FindObjectsSortMode.None))
                if (source != null && !voices.Contains(source) && !ducked.ContainsKey(source))
                    ducked[source] = new Ducked { baseVolume = source.volume, lastSet = -1f };
        }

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
        Muffle();
    }

    // The low-pass sits on whichever listener is hearing the game (the camera changes in cutscenes); off when not needed.
    void Muffle()
    {
        float amount = Mathf.InverseLerp(1f, DuckLevel, level);   // 0 normal .. 1 fully under a line
        if (amount <= 0.001f)
        {
            if (muffle != null && muffle.enabled) muffle.enabled = false;
            return;
        }
        if (listener == null || !listener.isActiveAndEnabled)
        {
            listener = null;
            foreach (var l in FindObjectsByType<AudioListener>(FindObjectsSortMode.None))
                if (l.isActiveAndEnabled) { listener = l; break; }
            if (listener == null) return;
            if (muffle != null && muffle.gameObject != listener.gameObject) { Destroy(muffle); muffle = null; }
        }
        if (muffle == null)
        {
            muffle = listener.GetComponent<AudioLowPassFilter>();
            if (muffle == null) muffle = listener.gameObject.AddComponent<AudioLowPassFilter>();
            muffle.lowpassResonanceQ = 1f;
        }
        muffle.enabled = true;
        // Exponential sweep: sounds even, not a sudden drop.
        muffle.cutoffFrequency = Mathf.Exp(Mathf.Lerp(Mathf.Log(OpenCutoff), Mathf.Log(MuffleCutoff), amount));
    }

    void OnDestroy()
    {
        foreach (var pair in ducked) if (pair.Key != null) pair.Key.volume = pair.Value.baseVolume;
        ducked.Clear();
        if (muffle != null) Destroy(muffle);
        if (instance == this) instance = null;
    }
}
