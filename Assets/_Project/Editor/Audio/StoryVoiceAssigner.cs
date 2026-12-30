using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEngine;
using OpenworldCrime.Story.Missions;

namespace OpenworldCrime.EditorTools
{
    /// <summary>
    /// Puts the story recordings (Audio/StoryVoices, listed line by line in StoryVoiceLines.txt: speaker, line, file) on the
    /// missions: every <see cref="MissionLine"/> of the mission data assets, the unknown caller's call, and Mia's rides
    /// (Resources/Story/StoryVoices). A new recording: add the file and its row to the list, run the menu again. The mission
    /// builders run it too, so a rebuild keeps the voices.
    /// </summary>
    public static class StoryVoiceAssigner
    {
        private const string Folder = "Assets/_Project/Audio/StoryVoices";
        private const string ListPath = Folder + "/StoryVoiceLines.txt";
        private const string DataFolder = "Assets/_Project/Data/Story/Missions";
        private const string BankPath = "Assets/_Project/Resources/" + StoryVoices.ResourcePath + ".asset";

        // PackageDropMission.UnknownCallLines, in its order.
        private static readonly string[] UnknownCall =
        {
            "UNKNOWN|Jason. You don't know me, but I know you. Nice driving tonight.",
            "JASON|Who is this?",
            "UNKNOWN|Someone who pays well. Don Emelio has work for you.",
            "UNKNOWN|A friend of his waits at the meeting place. Come alone.",
            "JASON|I'll be there.",
        };

        [MenuItem("Tools/OpenworldCrime/Story/Assign Story Voices")]
        public static void Menu() => Debug.Log(Apply());

        public static string Apply()
        {
            var log = new StringBuilder();
            if (!File.Exists(ListPath)) return "No voice list at " + ListPath;
            var clips = new Dictionary<string, AudioClip>();
            var used = new HashSet<string>();
            foreach (string row in File.ReadAllLines(ListPath))
            {
                string[] part = row.Split('\t');
                if (part.Length < 3) continue;
                string path = Folder + "/" + part[2].Trim();
                SetImport(path);
                var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(path);
                if (clip == null) log.AppendLine("NO FILE " + path);
                else clips[Key(part[0], part[1])] = clip;
            }

            int set = 0, without = 0;
            foreach (string guid in AssetDatabase.FindAssets("t:ScriptableObject", new[] { DataFolder }))
            {
                var data = AssetDatabase.LoadAssetAtPath<ScriptableObject>(AssetDatabase.GUIDToAssetPath(guid));
                if (data == null) continue;
                bool changed = false;
                foreach (FieldInfo field in data.GetType().GetFields(BindingFlags.Public | BindingFlags.Instance))
                {
                    object value = field.GetValue(data);
                    MissionLine[] lines = value as MissionLine[] ?? (value is MissionLine one ? new[] { one } : null);
                    if (lines == null) continue;
                    foreach (MissionLine line in lines)
                    {
                        if (line == null || string.IsNullOrEmpty(line.line)) continue;
                        string key = Key(line.speaker, line.line);
                        if (clips.TryGetValue(key, out AudioClip clip))
                        {
                            used.Add(key);
                            set++;
                            if (line.voice != clip) { line.voice = clip; changed = true; }
                        }
                        else if (line.voice == null)
                        {
                            without++;
                            log.AppendLine($"  no recording: {data.name}.{field.Name}  {line.speaker}: {line.line}");
                        }
                    }
                }
                if (data is PackageDropMissionData drop)
                {
                    var voices = new AudioClip[UnknownCall.Length];
                    for (int i = 0; i < voices.Length; i++)
                    {
                        string[] part = UnknownCall[i].Split('|');
                        string key = Key(part[0], part[1]);
                        if (clips.TryGetValue(key, out voices[i])) { used.Add(key); set++; }
                        else { without++; log.AppendLine("  no recording: unknown caller  " + part[1]); }
                    }
                    drop.notificationVoices = voices;
                    changed = true;
                }
                if (changed) EditorUtility.SetDirty(data);
            }

            // Mia's rides: her free-roam call, the clothes store (Chapter 3) and the night club.
            var entries = new List<StoryVoices.Entry>();
            foreach (string line in RideLines())
            {
                int colon = line.IndexOf(':');
                string key = Key(line.Substring(0, colon), line.Substring(colon + 1));
                if (!clips.TryGetValue(key, out AudioClip clip)) continue;   // (the ride's older lines carry their clip in the scene)
                used.Add(key);
                entries.Add(new StoryVoices.Entry { line = line, clip = clip });
            }
            var bank = AssetDatabase.LoadAssetAtPath<StoryVoices>(BankPath);
            if (bank == null)
            {
                bank = ScriptableObject.CreateInstance<StoryVoices>();
                AssetDatabase.CreateAsset(bank, BankPath);
            }
            bank.entries = entries.ToArray();
            EditorUtility.SetDirty(bank);
            AssetDatabase.SaveAssets();

            foreach (string key in clips.Keys) if (!used.Contains(key)) log.AppendLine("  recording not used: " + key);
            return $"Story voices: {clips.Count} recordings, {set} mission lines set, {entries.Count} ride lines, {without} without a recording.\n{log}";
        }

        private static IEnumerable<string> RideLines()
        {
            foreach (string line in MiaRideMission.Lines) yield return line;
            foreach (string line in MiaClubMission.RideLines) yield return line;
            var hits = AssetDatabase.LoadAssetAtPath<HitListMissionData>(DataFolder + "/Chapter3_HitList.asset");
            if (hits == null) yield break;
            foreach (MissionLine line in hits.rideLines) yield return line.speaker + ":  " + line.line;
        }

        // Speaker's first word ("RUIZ (PHONE)" and "Don Emelio" are the same people) and the letters of the line.
        private static string Key(string speaker, string line)
        {
            string who = speaker.ToUpperInvariant().Replace("DON ", "").Trim().Split(' ')[0];
            var text = new StringBuilder(who).Append('|');
            foreach (char c in line.ToLowerInvariant()) if (char.IsLetterOrDigit(c)) text.Append(c);
            return text.ToString();
        }

        // Speech for a phone: mono, compressed in memory, read only when it is said.
        private static void SetImport(string path)
        {
            var importer = AssetImporter.GetAtPath(path) as AudioImporter;
            if (importer == null) return;
            AudioImporterSampleSettings s = importer.defaultSampleSettings;
            if (importer.forceToMono && s.loadType == AudioClipLoadType.CompressedInMemory && s.compressionFormat == AudioCompressionFormat.Vorbis && !s.preloadAudioData) return;
            var so = new SerializedObject(importer);
            SerializedProperty normalize = so.FindProperty("m_Normalize");   // the files are levelled already
            if (normalize != null) { normalize.boolValue = false; so.ApplyModifiedPropertiesWithoutUndo(); }
            importer.forceToMono = true;
            importer.loadInBackground = false;
            s.loadType = AudioClipLoadType.CompressedInMemory;
            s.compressionFormat = AudioCompressionFormat.Vorbis;
            s.quality = 0.6f;
            s.preloadAudioData = false;
            importer.defaultSampleSettings = s;
            importer.SaveAndReimport();
        }
    }
}
