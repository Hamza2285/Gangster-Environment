using System;
using System.IO;
using System.Linq;
using System.Text;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;

namespace OpenworldCrime.EditorTools
{
    [CustomEditor(typeof(Female025AnimationPreview))]
    public class Female025AnimationPreviewEditor : Editor
    {
        static Female025AnimationPreview active;
        static AnimationClip clip;
        static int index;
        static float time, speed = 1;
        static bool paused;
        static double last;
        static readonly string[] Labels = { "Idle", "Walk", "Run", "Dance", "T-Pose" };

        [InitializeOnLoadMethod] static void Hooks()
        {
            EditorApplication.update += Tick;
            AssemblyReloadEvents.beforeAssemblyReload += Stop;
            EditorApplication.playModeStateChanged += s => { if(s == PlayModeStateChange.ExitingEditMode) Stop(); };
            EditorSceneManager.sceneSaving += (s,p) => Stop();
            PrefabStage.prefabSaving += g => Stop();
            Selection.selectionChanged += () => { if(active && Selection.activeGameObject != active.gameObject && (Selection.activeGameObject == null || !Selection.activeGameObject.transform.IsChildOf(active.transform))) Stop(); };
        }

        public override void OnInspectorGUI()
        {
            var preview = (Female025AnimationPreview)target;
            EditorGUILayout.LabelField("Animation Preview", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox("Click a motion to loop on the character. Works in Edit Mode and Play Mode. Stop restores the original pose in Edit Mode.", MessageType.Info);
            for (int row=0;row<2;row++)
            {
                using(new EditorGUILayout.HorizontalScope())
                for(int col=0;col<2;col++)
                {
                    int i=row*2+col;
                    using(new EditorGUI.DisabledScope(!preview.Clip(i)))
                    {
                        var old=GUI.backgroundColor;
                        if(active==preview && index==i) GUI.backgroundColor=new Color(.55f,.85f,1f);
                        if(GUILayout.Button(Labels[i],GUILayout.Height(34))) Start(preview,i);
                        GUI.backgroundColor=old;
                    }
                }
            }
            using(new EditorGUILayout.HorizontalScope())
            {
                using(new EditorGUI.DisabledScope(active!=preview && !Application.isPlaying))
                {
                    if(GUILayout.Button(paused ? "Resume" : "Pause"))
                    {
                        paused=!paused;
                        if(Application.isPlaying) preview.Animator.speed=paused?0:speed;
                    }
                    if(GUILayout.Button("Stop / Rest Pose"))
                    {
                        if(Application.isPlaying){preview.Play(0);paused=false;} else Stop();
                    }
                }
            }
            using(new EditorGUI.DisabledScope(!preview.tPose)) if(GUILayout.Button("T-Pose / Rig Check",GUILayout.Height(28))) Start(preview,4);
            if(active==preview && clip)
            {
                EditorGUILayout.LabelField(Labels[index]+"  |  "+time.ToString("0.00")+" / "+clip.length.ToString("0.00")+" s");
                EditorGUI.BeginChangeCheck();
                float t=EditorGUILayout.Slider("Timeline",time,0,clip.length);
                if(EditorGUI.EndChangeCheck()){time=t;paused=true;Sample();}
            }
            speed=EditorGUILayout.Slider("Preview Speed",speed,.25f,2f);
            if(Application.isPlaying && !paused) preview.Animator.speed=speed;
            EditorGUILayout.Space(4);

            DrawDefaultInspector();
            if(active==preview) Repaint();
        }

        static void Start(Female025AnimationPreview p,int i)
        {
            if(Application.isPlaying){p.Play(i);paused=false;return;}
            Stop();
            if(EditorUtility.IsPersistent(p))
            {
                string path=AssetDatabase.GetAssetPath(p.gameObject);
                var stage=PrefabStageUtility.OpenPrefab(path);
                p=stage.prefabContentsRoot.GetComponent<Female025AnimationPreview>();
                Selection.activeGameObject=p.gameObject;
            }
            if(!p || !p.Clip(i))return;
            if(AnimationMode.InAnimationMode()) { Debug.LogWarning("Close other Animation preview windows first.");return; }
            active=p; index=i;clip=p.Clip(i);time=0;paused=i==4;last=EditorApplication.timeSinceStartup;
            AnimationMode.StartAnimationMode();
            Sample();
        }
        static void Tick()
        {
            if(!active || !clip || !AnimationMode.InAnimationMode()){if(active)Stop();return;}
            double now=EditorApplication.timeSinceStartup;
            if(!paused){time=Mathf.Repeat(time+(float)Math.Min(now-last,.1)*speed,Mathf.Max(.01f,clip.length));Sample();}
            last=now;
        }
        static void Sample()
        {
            if(!active||!clip)return;
            AnimationMode.BeginSampling();
            try { AnimationMode.SampleAnimationClip(active.gameObject,clip,time); }
            finally { AnimationMode.EndSampling(); }
            SceneView.RepaintAll();
            EditorApplication.QueuePlayerLoopUpdate();
        }
        static void Stop()
        {
            if(active && AnimationMode.InAnimationMode()) AnimationMode.StopAnimationMode();
            active=null;clip=null;paused=false;SceneView.RepaintAll();
        }
    }

}
