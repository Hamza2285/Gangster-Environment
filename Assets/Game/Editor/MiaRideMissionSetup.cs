using System.Text;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Game > Mia Ride Mission Setup: puts the "Mia Ride Mission" object in the open gameplay scene (next to the Intro Mission),
// gives it the city's pavement spots (the ambulance patients' ones) and matches every recorded line to the mission's lines by
// the words in its file name ([stage directions] ignored), wherever the clip is in the project. Rerun after adding voices.
public static class MiaRideMissionSetup
{
    [MenuItem("Game/Mia Ride Mission Setup")]
    public static void Run() => Debug.Log(SetUp());

    public static string SetUp()
    {
        var log = new StringBuilder();
        var mission = Object.FindFirstObjectByType<MiaRideMission>(FindObjectsInactive.Include);
        if (mission == null)
        {
            var intro = Object.FindFirstObjectByType<IntroMission>(FindObjectsInactive.Include);
            var go = new GameObject("Mia Ride Mission");
            if (intro != null && intro.transform.parent != null) go.transform.SetParent(intro.transform.parent, false);
            mission = go.AddComponent<MiaRideMission>();
            log.AppendLine("Added the Mia Ride Mission object.");
        }
        var ambulance = Object.FindFirstObjectByType<AmbulanceMission>(FindObjectsInactive.Include);
        if (ambulance != null && ambulance.spots != null) mission.spots = ambulance.spots;
        log.AppendLine("Pavement spots: " + (mission.spots != null ? mission.spots.name + " (" + mission.spots.spots.Length + ")" : "MISSING"));

        // Every audio clip in the project, by its spoken words.
        var clips = new System.Collections.Generic.List<AudioClip>();
        foreach (var guid in AssetDatabase.FindAssets("t:AudioClip", new[] { "Assets" }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            if (path.Contains("/RealisticCarControllerV3/") || path.Contains("/Invector")) continue;
            var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(path);
            if (clip != null) clips.Add(clip);
        }
        var voices = new AudioClip[MiaRideMission.Lines.Length];
        int found = 0;
        for (int i = 0; i < voices.Length; i++)
        {
            string line = MiaRideMission.Lines[i];
            string key = Letters(line.Substring(line.IndexOf(':') + 1));
            if (key.Length > 22) key = key.Substring(0, 22);
            foreach (var clip in clips)
            {
                string spoken = Letters(Regex.Replace(clip.name, @"\[[^\]]*\]", ""));
                if (spoken.Length >= 6 && (spoken.StartsWith(key) || key.StartsWith(spoken))) { voices[i] = clip; break; }
            }
            if (voices[i] != null) found++;
            log.AppendLine((i + 1).ToString("00") + " " + (voices[i] != null ? "voice " + voices[i].length.ToString("F1") + "s" : "no voice (subtitle only)") + " | " + line);
        }
        mission.voices = voices;
        EditorUtility.SetDirty(mission);
        var scene = mission.gameObject.scene;
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        return "Mia Ride Mission: " + found + "/" + voices.Length + " lines voiced.\n" + log;
    }

    static string Letters(string text)
    {
        var sb = new StringBuilder();
        foreach (char c in text.ToLowerInvariant()) if (char.IsLetter(c)) sb.Append(c);
        return sb.ToString();
    }
}
