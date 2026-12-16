using OpenworldCrime.Story;
using UnityEditor;
using UnityEngine;

namespace OpenworldCrime.EditorTools.Story
{
    /// <summary>Tools > OpenworldCrime > Missions Manager: the checkboxes of <see cref="MissionsManager"/>.</summary>
    public class MissionsManagerWindow : EditorWindow
    {
        private const string AssetPath = "Assets/_Project/Resources/" + MissionsManager.ResourcePath + ".asset";

        private MissionsManager manager;
        private Editor editor;

        [MenuItem("Tools/OpenworldCrime/Missions Manager", priority = 0)]
        private static void Open()
        {
            var window = GetWindow<MissionsManagerWindow>("Missions Manager");
            window.minSize = new Vector2(380f, 260f);
            window.Show();
        }

        /// <summary>The asset, created when it does not exist yet.</summary>
        public static MissionsManager LoadOrCreate()
        {
            var asset = AssetDatabase.LoadAssetAtPath<MissionsManager>(AssetPath);
            if (asset != null) return asset;
            asset = CreateInstance<MissionsManager>();
            asset.AddMissing();
            AssetDatabase.CreateAsset(asset, AssetPath);
            AssetDatabase.SaveAssets();
            return asset;
        }

        private void OnGUI()
        {
            if (manager == null) manager = LoadOrCreate();
            Editor.CreateCachedEditor(manager, typeof(MissionsManagerEditor), ref editor);
            EditorGUILayout.Space(6f);
            editor.OnInspectorGUI();
        }

        private void OnDisable()
        {
            if (editor != null) DestroyImmediate(editor);
        }
    }

    [CustomEditor(typeof(MissionsManager))]
    public class MissionsManagerEditor : Editor
    {
        private SerializedProperty useCheckboxes;
        private SerializedProperty missions;

        private void OnEnable()
        {
            if (target == null) return;
            if (((MissionsManager)target).AddMissing()) EditorUtility.SetDirty(target);   // a mission added to the story since
            useCheckboxes = serializedObject.FindProperty("useCheckboxes");
            missions = serializedObject.FindProperty("missions");
        }

        public override void OnInspectorGUI()
        {
            serializedObject.Update();
            EditorGUI.BeginChangeCheck();

            useCheckboxes.boolValue = EditorGUILayout.ToggleLeft("Use these checkboxes when the game starts", useCheckboxes.boolValue, EditorStyles.boldLabel);
            EditorGUILayout.Space(4f);

            bool prologueOpen = false, introDone = false;
            using (new EditorGUI.DisabledScope(!useCheckboxes.boolValue))
            {
                for (int i = 0; i < missions.arraySize; i++)
                {
                    SerializedProperty row = missions.GetArrayElementAtIndex(i);
                    SerializedProperty completed = row.FindPropertyRelative("completed");
                    string id = row.FindPropertyRelative("id").stringValue;
                    using (new EditorGUILayout.HorizontalScope(EditorStyles.helpBox))
                    {
                        completed.boolValue = EditorGUILayout.ToggleLeft(row.FindPropertyRelative("title").stringValue, completed.boolValue);
                        GUILayout.Label(completed.boolValue ? "Completed" : "To play", EditorStyles.miniLabel, GUILayout.Width(62f));
                    }
                    if (id == MissionsManager.PrologueId) prologueOpen = !completed.boolValue;
                    if (id == MissionsManager.IntroId) introDone = completed.boolValue;
                }
                EditorGUILayout.Space(4f);
                using (new EditorGUILayout.HorizontalScope())
                {
                    if (GUILayout.Button("Check all")) SetAll(true);
                    if (GUILayout.Button("Uncheck all")) SetAll(false);
                }
            }

            bool changed = EditorGUI.EndChangeCheck();
            serializedObject.ApplyModifiedProperties();
            if (changed) AssetDatabase.SaveAssetIfDirty(target);

            if (!useCheckboxes.boolValue)
                EditorGUILayout.HelpBox("Off: the game uses its normal saved progress.", MessageType.Info);
            else if (Application.isPlaying)
                EditorGUILayout.HelpBox("The game is running: changes count from the next time you press Play.", MessageType.Info);
            else
                EditorGUILayout.HelpBox("Checked = already completed. Unchecked = has to be played, from its start, every time you press Play.", MessageType.Info);
            if (useCheckboxes.boolValue && prologueOpen && introDone)
                EditorGUILayout.HelpBox("The prologue leads into Mission 1, so it only plays when Mission 1 is unchecked too.", MessageType.Warning);
        }

        private void SetAll(bool value)
        {
            for (int i = 0; i < missions.arraySize; i++)
                missions.GetArrayElementAtIndex(i).FindPropertyRelative("completed").boolValue = value;
        }
    }
}
