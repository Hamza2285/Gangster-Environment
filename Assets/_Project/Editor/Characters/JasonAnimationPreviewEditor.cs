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
    [CustomEditor(typeof(JasonAnimationPreview))]
    public class JasonAnimationPreviewEditor : Editor
    {
        static JasonAnimationPreview active;
        static JasonSecondaryMotion secondary;
        static AnimationClip clip;
        static int index;
        static float time, speed = 1;
        static bool paused, wardrobeOpen = true;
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
            var preview = (JasonAnimationPreview)target;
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
                if(EditorGUI.EndChangeCheck()){time=t;paused=true;Scrub();}
            }
            speed=EditorGUILayout.Slider("Preview Speed",speed,.25f,2f);
            if(Application.isPlaying && !paused) preview.Animator.speed=speed;
            EditorGUILayout.Space(4);
            DrawWardrobe(preview);
            DrawDefaultInspector();
            if(active==preview) Repaint();
        }

        static string StyleName(JasonWardrobeDesigns.Garment garment)
        {
            switch (garment.meshes[0])
            {
                case "HShirt_In_1": return "Sleeveless Vest";
                case "T_Shirt1": return "T-Shirt";
                case "PShirt_In_A": return "Sports Jersey";
                case "HShirt": return "Open Shirt";
                case "Prison_Shirt_out": return "Work Shirt";
                case "Shirt_21": return "Rugby Polo";
                case "Shirt_11": return "Button-Down Shirt";
                case "Hineck1": return "High Neck";
                case "Shirt_41": return "Hoodie";
                case "Shirt_31": return "Field Jacket";
                case "polySurface93": return "Moto Jacket";
                case "Pant": return "Jeans";
                case "HPant": return "Chinos";
                case "Niker": return "Shorts";
                case "polySurface24": return "Air Runners";
                case "polySurface8": return "Basketball High-Tops";
                case "polySurface34": return "Leather Boots";
                case "polySurface37": return "Canvas High-Tops";
                case "polySurface63": return "Skate Shoes";
                case "polySurface88": return "Trail Shoes";
                case "Cap": return "Baseball Cap";
                case "polySurface57": return "Square Glasses";
                case "polySurface100": return "Round Glasses";
                case "Mask": return "Bandana";
                default: return ObjectNames.NicifyVariableName(garment.meshes[0]);
            }
        }

        // Cache the garment catalog. The inspector repaints on each animation frame.
        static readonly JasonWardrobeDesigns.Garment[] Wardrobe = JasonWardrobeDesigns.All().ToArray();

        sealed class WardrobeGroup
        {
            public readonly string Label;
            public readonly System.Collections.Generic.HashSet<string>[] Sets;
            public readonly System.Collections.Generic.HashSet<string> Parts;
            public readonly string[] Labels, Mixed;
            public WardrobeGroup(string category)
            {
                var choices = Wardrobe.Where(g => g.category == category).ToArray();
                var bare = category == "tops" ? new[]{"TopBody","HandWatch"} :
                           category == "bottoms" ? new[]{"BotBody","Feet"} : Array.Empty<string>();
                Sets = choices.Select(g => g.meshes.Concat(g.skin).ToHashSet()).Prepend(bare.ToHashSet()).ToArray();
                Parts = Sets.SelectMany(s => s).ToHashSet();
                Label = ObjectNames.NicifyVariableName(category);
                Labels = choices.Select(StyleName).Prepend(category == "tops" ? "Bare Torso" : "None").ToArray();
                Mixed = Labels.Append("Mixed - choose one").ToArray();
            }
        }
        static WardrobeGroup[] groups;
        static WardrobeGroup[] Groups => groups ??= new[]{"tops","bottoms","shoes","caps","glasses","masks"}
            .Select(category => new WardrobeGroup(category)).ToArray();
        readonly System.Collections.Generic.List<SkinnedMeshRenderer> renderers = new System.Collections.Generic.List<SkinnedMeshRenderer>(64);
        readonly System.Collections.Generic.HashSet<string> visible = new System.Collections.Generic.HashSet<string>();
        readonly System.Collections.Generic.HashSet<string> current = new System.Collections.Generic.HashSet<string>();

        void DrawWardrobe(JasonAnimationPreview preview)
        {
            wardrobeOpen = EditorGUILayout.Foldout(wardrobeOpen,"Wardrobe Fit Selector",true);
            if (!wardrobeOpen) return;
            if (EditorUtility.IsPersistent(preview))
            {
                EditorGUILayout.HelpBox("Open the prefab or select its scene instance to switch clothes.", MessageType.None);
                return;
            }
            preview.GetComponentsInChildren(true, renderers);
            var hairFit=preview.GetComponent<JasonHairCapFit>();
            if(hairFit && hairFit.HasClassic)
            {
                var selected=hairFit.CurrentStyle;
                var next=(JasonHairCapFit.HairStyle)EditorGUILayout.EnumPopup("Hair Style",selected);
                if(next!=selected)
                {
                    var objects=new UnityEngine.Object[]{hairFit.hair.gameObject,hairFit.classicHair.gameObject,hairFit.classicScalp.gameObject};
                    Undo.RecordObjects(objects,"Change Jason hair style");
                    hairFit.SetStyle(next);
                    foreach(var obj in objects) if(PrefabUtility.IsPartOfPrefabInstance(obj))
                        PrefabUtility.RecordPrefabInstancePropertyModifications(obj);
                    if(!Application.isPlaying)EditorSceneManager.MarkSceneDirty(preview.gameObject.scene);
                    SceneView.RepaintAll();
                }
            }
            visible.Clear();
            foreach (var r in renderers) if (r.gameObject.activeSelf) visible.Add(r.name);
            foreach (var group in Groups)
            {
                current.Clear();
                foreach (var part in group.Parts) if (visible.Contains(part)) current.Add(part);
                int selected = 0;
                while (selected < group.Sets.Length && !group.Sets[selected].SetEquals(current)) ++selected;
                var labels = selected == group.Sets.Length ? group.Mixed : group.Labels;
                int next = EditorGUILayout.Popup(group.Label,selected,labels);
                if (next == selected || next < 0 || next >= group.Sets.Length) continue;
                foreach (var r in renderers)
                {
                    if (!group.Parts.Contains(r.name)) continue;
                    bool value = group.Sets[next].Contains(r.name);
                    if (r.gameObject.activeSelf == value) continue;
                    Undo.RecordObject(r.gameObject,"Switch Jason Wardrobe");
                    r.gameObject.SetActive(value);
                    if (PrefabUtility.IsPartOfPrefabInstance(r.gameObject))
                        PrefabUtility.RecordPrefabInstancePropertyModifications(r.gameObject);
                }
                SceneView.RepaintAll();
            }
        }

        static void Start(JasonAnimationPreview p,int i)
        {
            if(Application.isPlaying){p.Play(i);paused=false;return;}
            Stop();
            if(EditorUtility.IsPersistent(p))
            {
                string path=AssetDatabase.GetAssetPath(p.gameObject);
                var stage=PrefabStageUtility.OpenPrefab(path);
                p=stage.prefabContentsRoot.GetComponent<JasonAnimationPreview>();
                Selection.activeGameObject=p.gameObject;
            }
            if(!p || !p.Clip(i))return;
            if(AnimationMode.InAnimationMode()) { Debug.LogWarning("Close other Animation preview windows first.");return; }
            active=p; index=i;clip=p.Clip(i);time=0;paused=i==4;last=EditorApplication.timeSinceStartup;
            secondary=p.GetComponent<JasonSecondaryMotion>();
            AnimationMode.StartAnimationMode();
            Sample(0);
        }
        static void Tick()
        {
            if(!active || !clip || !AnimationMode.InAnimationMode()){if(active)Stop();return;}
            double now=EditorApplication.timeSinceStartup;
            if(!paused)
            {
                float dt=(float)Math.Min(now-last,.1)*speed;
                time=Mathf.Repeat(time+dt,Mathf.Max(.01f,clip.length));
                Sample(dt);
            }
            last=now;
        }
        // Reconstruct the spring as well as the skeleton during timeline scrubs.
        static void Scrub()
        {
            if(!active || !clip)return;
            if(index==4 || !secondary || time<=0){ Sample(0); return; }
            secondary.ResetMotion();
            int count=Mathf.Clamp(Mathf.CeilToInt(time*30f),1,96);
            float dt=time/count;
            for(int k=0;k<=count;k++)
                SamplePose(active,clip,secondary,k*dt,dt,false);
            SceneView.RepaintAll();
            EditorApplication.QueuePlayerLoopUpdate();
        }
        internal static void SamplePose(JasonAnimationPreview preview, AnimationClip motion,
            JasonSecondaryMotion driver, float position, float dt, bool rest)
        {
            AnimationMode.BeginSampling();
            try { AnimationMode.SampleAnimationClip(preview.gameObject,motion,position); }
            finally { AnimationMode.EndSampling(); }
            if(!driver)return;
            if(dt<=0 || rest)driver.ResetMotion();
            else driver.Step(dt,false,0);
        }
        static void Sample(float dt)
        {
            if(!active||!clip)return;
            SamplePose(active,clip,secondary,time,dt,index==4);
            SceneView.RepaintAll();
            EditorApplication.QueuePlayerLoopUpdate();
        }

        static void Stop()
        {
            if(secondary)secondary.ResetMotion();
            secondary=null;
            if(active && AnimationMode.InAnimationMode()) AnimationMode.StopAnimationMode();
            active=null;clip=null;paused=false;SceneView.RepaintAll();
        }
    }

    public static class JasonAnimationPreviewSetup
    {
        const string Folder="Assets/_Project/Characters/Jason/FinalFit";
        const string Prefab=Folder+"/Jason_Casual_Final.prefab";
        static string QA=>Path.Combine(Directory.GetParent(Application.dataPath).FullName,"JasonQA");
        [InitializeOnLoadMethod] static void Init(){EditorApplication.delayCall+=()=>{var f=Path.Combine(QA,"animations.request");if(File.Exists(f)){File.Delete(f);Build();}};}
        [MenuItem("Tools/OpenworldCrime/Characters/Setup Jason Animation Buttons")]
        public static void Build()
        {
            var log=new StringBuilder();
            try
            {
                var idle=AssetDatabase.LoadAssetAtPath<AnimationClip>(Folder+"/Jason_Idle.anim");
                if(!idle)idle=Humanoid("Assets/Animation/idle.fbx");
                var walk=Humanoid("Assets/Animation/walking.fbx");
                var run=AssetDatabase.LoadAssetAtPath<AnimationClip>("Assets/_Project/Animations/Player/Symmetric/Run_Symmetric.anim");
                if(!run || !run.isHumanMotion)run=Humanoid(AssetDatabase.FindAssets("DefaultAvatar@RunForward_NtrlFaceFwd").Select(AssetDatabase.GUIDToAssetPath).First());
                var dance=AssetDatabase.LoadAssetAtPath<AnimationClip>(Folder+"/Jason_Dance_Groove.anim");
                if(!dance) dance=CreateDance(idle);
                walk=InPlace(walk,"Jason_Walk_InPlace");run=InPlace(run,"Jason_Run_InPlace");
                var clips=new[]{idle,walk,run,dance};
                if(clips.Any(c=>!c||!c.isHumanMotion)) throw new Exception("Missing or invalid Humanoid motion.");
                string controllerPath=Folder+"/Jason_AnimationPreview.controller";
                var controller=AssetDatabase.LoadAssetAtPath<AnimatorController>(controllerPath);
                if(!controller)controller=AnimatorController.CreateAnimatorControllerAtPath(controllerPath);
                var sm=controller.layers[0].stateMachine;
                for(int i=0;i<4;i++)
                {
                    string name=JasonAnimationPreview.State(i);
                    var state=sm.states.Select(s=>s.state).FirstOrDefault(s=>s.name==name)??sm.AddState(name,new Vector3(230,50+75*i));
                    state.motion=clips[i];state.iKOnFeet=false;if(i==0)sm.defaultState=state;
                }
                var scene=EditorSceneManager.NewPreviewScene();
                try
                {
                    var instance=(GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(Prefab),scene);
                    var a=instance.GetComponent<Animator>();
                    a.runtimeAnimatorController=controller;a.applyRootMotion=false;
                    var p=instance.GetComponent<JasonAnimationPreview>()??instance.AddComponent<JasonAnimationPreview>();
                    p.idle=idle;p.walk=walk;p.run=run;p.dance=dance;
                    PrefabUtility.SaveAsPrefabAsset(instance,Prefab);
                } finally {EditorSceneManager.ClosePreviewScene(scene);}
                EditorUtility.SetDirty(controller);AssetDatabase.SaveAssets();
                foreach(var c in clips)
                {
                    using(var studio=new CharacterStudio(AssetDatabase.LoadAssetAtPath<GameObject>(Prefab)))
                    {
                        var animator=studio.Model.GetComponent<Animator>();
                        animator.runtimeAnimatorController=null;
                        var graph=PlayableGraph.Create("Jason animation validation");graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
                        try
                        {
                            var play=AnimationClipPlayable.Create(graph,c);AnimationPlayableOutput.Create(graph,"preview",animator).SetSourcePlayable(play);graph.Play();
                            var hand=animator.GetBoneTransform(HumanBodyBones.LeftHand);play.SetTime(0);graph.Evaluate(0);
                            Vector3 start=hand.position;float max=0;
                            for(int i=1;i<=8;i++){play.SetTime(c.length*i/9f);graph.Evaluate(0);max=Mathf.Max(max,Vector3.Distance(start,hand.position));}
                            log.AppendLine(c.name+" human="+c.isHumanMotion+" loop="+c.isLooping+" length="+c.length+" hand movement="+max.ToString("F3")+"m");
                            var tex=studio.Photograph(new Bounds(new Vector3(0,1.0f,0),new Vector3(1.7f,2.2f,1f)),0,512);
                            File.WriteAllBytes(Path.Combine(QA,"button_"+JasonAnimationPreview.State(Array.IndexOf(clips,c))+".png"),tex.EncodeToPNG());UnityEngine.Object.DestroyImmediate(tex);
                        }finally{graph.Destroy();}
                    }
                }
                // Check actual editor sampling, as the buttons use this path.
                using(var studio=new CharacterStudio(AssetDatabase.LoadAssetAtPath<GameObject>(Prefab)))
                {
                    var a=studio.Model.GetComponent<Animator>();var h=a.GetBoneTransform(HumanBodyBones.LeftHand);
                    AnimationMode.StartAnimationMode();
                    try{
                        AnimationMode.BeginSampling();AnimationMode.SampleAnimationClip(studio.Model,walk,0);AnimationMode.EndSampling();var first=h.position;
                        AnimationMode.BeginSampling();AnimationMode.SampleAnimationClip(studio.Model,walk,walk.length*.5f);AnimationMode.EndSampling();
                        log.AppendLine("Inspector edit mode sample movement: "+Vector3.Distance(first,h.position).ToString("F3")+"m");
                    }finally{AnimationMode.StopAnimationMode();}
                }
                log.AppendLine("Four preview states and Inspector component saved on Jason_Casual_Final.");
            }catch(Exception e){log.AppendLine(e.ToString());}
            File.WriteAllText(Path.Combine(QA,"animation-buttons-report.txt"),log.ToString());Debug.Log(log.ToString());
        }
        static AnimationClip Humanoid(string path)=>AssetDatabase.LoadAllAssetsAtPath(path).OfType<AnimationClip>().First(c=>c.isHumanMotion&&!c.name.StartsWith("__"));
        static AnimationClip InPlace(AnimationClip source,string name)
        {
            var path=Folder+"/"+name+".anim";
            var result=AssetDatabase.LoadAssetAtPath<AnimationClip>(path);
            if(result)return result;
            result=UnityEngine.Object.Instantiate(source);result.name=name;
            foreach(var b in AnimationUtility.GetCurveBindings(source))
            {
                if(b.propertyName!="RootT.x"&&b.propertyName!="RootT.z")continue;
                var c=AnimationUtility.GetEditorCurve(source,b);
                float first=c.Evaluate(0),last=c.Evaluate(source.length);
                // Remove travel while retaining original lateral sway.
                var keys=c.keys;
                float drift=(last-first)/Mathf.Max(.01f,source.length);
                for(int i=0;i<keys.Length;i++){keys[i].value-=drift*keys[i].time;keys[i].inTangent-=drift;keys[i].outTangent-=drift;}
                AnimationUtility.SetEditorCurve(result,b,new AnimationCurve(keys));
            }
            var settings=AnimationUtility.GetAnimationClipSettings(result);
            settings.loopTime=true;settings.loopBlendPositionXZ=true;
            AnimationUtility.SetAnimationClipSettings(result,settings);
            AssetDatabase.CreateAsset(result,path);
            return result;
        }
        static AnimationClip CreateDance(AnimationClip idle)
        {
            // Original four-beat groove based on the neutral idle pose, using standard humanoid muscle bindings.
            var dance=UnityEngine.Object.Instantiate(idle);dance.name="Jason_Dance_Groove";dance.frameRate=30;
            const float duration=4;
            foreach(var b in AnimationUtility.GetCurveBindings(idle))
            {
                var old=AnimationUtility.GetEditorCurve(idle,b);if(old==null)continue;
                float neutral=old.Evaluate(0);
                var keys=new Keyframe[49];
                for(int k=0;k<keys.Length;k++)
                {
                    float t=duration*k/(keys.Length-1),p=2*Mathf.PI*t, sway=Mathf.Sin(p*.5f),beat=Mathf.Sin(p),bounce=(1-Mathf.Cos(2*p))*.5f;
                    float val=neutral;
                    string n=b.propertyName;
                    if(n=="RootT.x")val+=.025f*sway;
                    if(n=="RootT.y")val-=.025f*bounce;
                    if(n.Contains("Spine Left-Right")||n.Contains("Chest Left-Right"))val+=.12f*sway;
                    if(n.Contains("Spine Twist")||n.Contains("Chest Twist"))val+=.20f*beat;
                    if(n=="Head Tilt Left-Right")val-=.12f*sway;
                    if(n=="Head Nod Down-Up")val+=.08f*beat;
                    if(n.Contains("Arm Down-Up")) val+=.20f+.20f*(n.StartsWith("Left")?sway:-sway);
                    if(n.Contains("Arm Front-Back"))val+=.25f*(n.StartsWith("Left")?beat:-beat);
                    if(n.Contains("Forearm Stretch"))val-=.24f+.12f*bounce;
                    if(n.Contains("Upper Leg Front-Back"))val+=.10f*(n.StartsWith("Left")?sway:-sway);
                    if(n.Contains("Lower Leg Stretch"))val-=.09f*bounce;
                    if(n.Contains("Upper Leg In-Out"))val+=.06f;
                    if(HumanTrait.MuscleName.Contains(n))val=Mathf.Clamp(val,-1,1);
                    keys[k]=new Keyframe(t,val);
                }
                var curve=new AnimationCurve(keys);for(int k=0;k<keys.Length;k++)curve.SmoothTangents(k,0);
                AnimationUtility.SetEditorCurve(dance,b,curve);
            }
            var settings=AnimationUtility.GetAnimationClipSettings(dance);settings.startTime=0;settings.stopTime=duration;settings.loopTime=true;settings.loopBlend=true;AnimationUtility.SetAnimationClipSettings(dance,settings);
            AssetDatabase.CreateAsset(dance,Folder+"/Jason_Dance_Groove.anim");return dance;
        }
    }
}





