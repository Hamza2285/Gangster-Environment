using System.Collections.Generic;
using UnityEngine;

namespace OpenworldCrime.Story.Conversation
{
    /// <summary>The mouth shapes a line is broken into (the 15 standard visemes, in the order the faces' blendshapes use).</summary>
    public enum Viseme
    {
        Sil, PP, FF, TH, DD, KK, CH, SS, NN, RR, AA, E, I, O, U,
    }

    /// <summary>
    /// A line of dialogue turned into mouth shapes over time, from its text alone: letters become visemes (vowels long and
    /// open, consonants short, lips shut on P/B/M), punctuation becomes pauses, the first vowel of a word is stressed and
    /// small words are swallowed. Spoken at a natural rate, or squeezed to fit the time the line has (a recording's length).
    /// Plain object owned by a <see cref="ConversationFace"/>; rebuilt per line, no allocations once warm.
    /// </summary>
    public sealed class SpeechTimeline
    {
        private struct Key
        {
            public float start;
            public Viseme viseme;
            public float weight;
        }

        private const float NaturalUnitSeconds = 0.095f;
        private const float FastestUnitSeconds = 0.045f;
        private const float VowelUnits = 1.25f;
        private const float LongVowelUnits = 1.6f;
        private const float ConsonantUnits = 0.7f;
        private const float CommaUnits = 3f;
        private const float StopUnits = 4.5f;
        private const float EllipsisUnits = 6f;

        private static readonly HashSet<string> smallWords = new HashSet<string>
        {
            "a", "an", "the", "of", "to", "in", "on", "at", "and", "or", "is", "it", "as", "for", "with", "that", "this", "but",
        };

        private readonly List<Key> keys = new List<Key>(96);
        private readonly List<float> units = new List<float>(96);
        private readonly System.Text.StringBuilder word = new System.Text.StringBuilder(24);
        private int cursor;

        /// <summary>Seconds from the first sound to the last.</summary>
        public float Length { get; private set; }
        public bool IsEmpty => keys.Count == 0;

        /// <summary>
        /// Builds the shapes for <paramref name="text"/>. <paramref name="fitExactly"/>: spread over the whole of
        /// <paramref name="seconds"/> (a recording); otherwise spoken at a natural rate, only squeezed when the line has less time.
        /// </summary>
        public void Build(string text, float seconds, bool fitExactly)
        {
            keys.Clear();
            units.Clear();
            cursor = 0;
            Length = 0f;
            if (string.IsNullOrEmpty(text)) return;

            bool shouted = text.IndexOf('!') >= 0;
            int i = 0;
            while (i < text.Length)
            {
                char c = text[i];
                if (char.IsLetterOrDigit(c) || c == '\'')
                {
                    word.Length = 0;
                    while (i < text.Length && (char.IsLetterOrDigit(text[i]) || text[i] == '\''))
                    {
                        if (text[i] != '\'') word.Append(char.ToLowerInvariant(text[i]));
                        i++;
                    }
                    AddWord(shouted);
                    continue;
                }
                if (c == '.' || c == '!' || c == '?' || c == '\u2026')
                {
                    int run = 0;
                    while (i < text.Length && (text[i] == '.' || text[i] == '!' || text[i] == '?' || text[i] == '\u2026')) { run += text[i] == '\u2026' ? 3 : 1; i++; }
                    AddPause(run >= 3 ? EllipsisUnits : StopUnits);
                    continue;
                }
                if (c == ',' || c == ';' || c == ':' || c == '\u2014' || c == '\u2013' || (c == '-' && i + 1 < text.Length && text[i + 1] == ' '))
                    AddPause(CommaUnits);
                i++;
            }
            // No pause after the last word (the line is over).
            while (keys.Count > 0 && keys[keys.Count - 1].viseme == Viseme.Sil) { keys.RemoveAt(keys.Count - 1); units.RemoveAt(units.Count - 1); }
            if (keys.Count == 0) return;

            float total = 0f;
            for (int k = 0; k < units.Count; k++) total += units[k];
            float unitSeconds = fitExactly
                ? Mathf.Max(0.02f, seconds / total)
                : Mathf.Max(FastestUnitSeconds, Mathf.Min(NaturalUnitSeconds, seconds * 0.92f / total));
            float at = 0f;
            for (int k = 0; k < keys.Count; k++)
            {
                Key key = keys[k];
                key.start = at;
                keys[k] = key;
                at += units[k] * unitSeconds;
            }
            Length = at;
        }

        /// <summary>The shape at <paramref name="time"/> seconds into the line (weight 0 in a pause and after the end).</summary>
        public void Sample(float time, out Viseme viseme, out float weight)
        {
            viseme = Viseme.Sil;
            weight = 0f;
            if (keys.Count == 0 || time < 0f || time >= Length) return;
            if (cursor >= keys.Count || keys[cursor].start > time) cursor = 0;
            while (cursor + 1 < keys.Count && keys[cursor + 1].start <= time) cursor++;
            viseme = keys[cursor].viseme;
            weight = keys[cursor].weight;
        }

        private void AddPause(float pauseUnits)
        {
            if (keys.Count == 0) return;
            if (keys[keys.Count - 1].viseme == Viseme.Sil) { units[units.Count - 1] = Mathf.Max(units[units.Count - 1], pauseUnits); return; }
            Add(Viseme.Sil, 0f, pauseUnits);
        }

        private void Add(Viseme viseme, float weight, float length)
        {
            keys.Add(new Key { viseme = viseme, weight = weight });
            units.Add(length);
        }

        private static bool IsVowel(char c) => c == 'a' || c == 'e' || c == 'i' || c == 'o' || c == 'u';

        private void AddWord(bool shouted)
        {
            int n = word.Length;
            if (n == 0) return;
            float wordWeight = smallWords.Contains(word.ToString()) ? 0.55f : 1f;
            if (shouted) wordWeight = Mathf.Min(1f, wordWeight + 0.15f);
            int vowelsInWord = 0;
            for (int k = 0; k < n; k++) if (IsVowel(word[k]) || (word[k] == 'y' && k > 0)) vowelsInWord++;
            bool stressed = false;
            char last = '\0';
            for (int k = 0; k < n; k++)
            {
                char c = word[k];
                char next = k + 1 < n ? word[k + 1] : '\0';
                if (char.IsDigit(c)) { AddVowel(Viseme.E, false, ref stressed, wordWeight); last = c; continue; }
                if (c == last && !IsVowel(c)) continue;                     // doubled consonant: one sound
                last = c;
                switch (c)
                {
                    case 'a':
                        if (next == 'i' || next == 'y') { AddVowel(Viseme.E, true, ref stressed, wordWeight); k++; }
                        else if (next == 'u' || next == 'w') { AddVowel(Viseme.O, true, ref stressed, wordWeight); k++; }
                        else AddVowel(Viseme.AA, false, ref stressed, wordWeight);
                        break;
                    case 'e':
                        if (next == 'e' || next == 'a') { AddVowel(Viseme.I, true, ref stressed, wordWeight); k++; }
                        else if (k == n - 1 && n >= 3 && vowelsInWord > 1 && !IsVowel(word[k - 1])) { }   // silent e
                        else AddVowel(Viseme.E, false, ref stressed, wordWeight);
                        break;
                    case 'i':
                        if (next == 'e') { AddVowel(Viseme.I, true, ref stressed, wordWeight); k++; }
                        else AddVowel(Viseme.I, false, ref stressed, wordWeight);
                        break;
                    case 'o':
                        if (next == 'o') { AddVowel(Viseme.U, true, ref stressed, wordWeight); k++; }
                        else if (next == 'u' || next == 'w') { AddVowel(Viseme.O, true, ref stressed, wordWeight); k++; }
                        else if (next == 'i' || next == 'y') { AddVowel(Viseme.O, false, ref stressed, wordWeight); AddVowel(Viseme.I, false, ref stressed, wordWeight); k++; }
                        else AddVowel(Viseme.O, false, ref stressed, wordWeight);
                        break;
                    case 'u': AddVowel(Viseme.U, false, ref stressed, wordWeight); break;
                    case 'y':
                        if (k == 0) Add(Viseme.I, 0.45f * wordWeight, ConsonantUnits);
                        else AddVowel(Viseme.I, false, ref stressed, wordWeight);
                        break;
                    case 'w':
                        if (next == 'h') k++;
                        Add(Viseme.U, 0.6f * wordWeight, ConsonantUnits);
                        break;
                    case 'p':
                        if (next == 'h') { Add(Viseme.FF, 0.8f, ConsonantUnits); k++; }
                        else Add(Viseme.PP, 0.9f, ConsonantUnits);
                        break;
                    case 'b': case 'm': Add(Viseme.PP, 0.9f, ConsonantUnits); break;
                    case 'f': case 'v': Add(Viseme.FF, 0.8f, ConsonantUnits); break;
                    case 't':
                        if (next == 'h') { Add(Viseme.TH, 0.65f, ConsonantUnits); k++; }
                        else Add(Viseme.DD, 0.55f, ConsonantUnits);
                        break;
                    case 'd': Add(Viseme.DD, 0.55f, ConsonantUnits); break;
                    case 'c':
                        if (next == 'h') { Add(Viseme.CH, 0.65f, ConsonantUnits); k++; }
                        else if (next == 'k') { Add(Viseme.KK, 0.5f, ConsonantUnits); k++; }
                        else Add(next == 'e' || next == 'i' || next == 'y' ? Viseme.SS : Viseme.KK, 0.5f, ConsonantUnits);
                        break;
                    case 's':
                        if (next == 'h') { Add(Viseme.CH, 0.65f, ConsonantUnits); k++; }
                        else Add(Viseme.SS, 0.6f, ConsonantUnits);
                        break;
                    case 'z': Add(Viseme.SS, 0.6f, ConsonantUnits); break;
                    case 'x': Add(Viseme.KK, 0.5f, ConsonantUnits * 0.6f); Add(Viseme.SS, 0.6f, ConsonantUnits * 0.6f); break;
                    case 'k': case 'g': case 'q': Add(Viseme.KK, 0.5f, ConsonantUnits); break;
                    case 'j': Add(Viseme.CH, 0.65f, ConsonantUnits); break;
                    case 'n':
                        if (next == 'g') k++;
                        Add(Viseme.NN, 0.5f, ConsonantUnits);
                        break;
                    case 'l': Add(Viseme.NN, 0.5f, ConsonantUnits); break;
                    case 'r': Add(Viseme.RR, 0.55f, ConsonantUnits); break;
                    // 'h' and anything else: no shape of its own.
                }
            }
        }

        private void AddVowel(Viseme viseme, bool isLong, ref bool stressed, float wordWeight)
        {
            float weight = (stressed ? 0.72f : 1f) * wordWeight;
            stressed = true;
            Add(viseme, weight, isLong ? LongVowelUnits : VowelUnits);
        }
    }
}
