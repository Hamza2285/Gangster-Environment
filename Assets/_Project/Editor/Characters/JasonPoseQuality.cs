using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace OpenworldCrime.EditorTools {
    public static class JasonPoseQuality {
        const string Prefab = "Assets/_Project/Characters/Jason/FitTest/Jason_Casual_FitTest.prefab";
        static string Dir => Path.Combine(Directory.GetParent(Application.dataPath).FullName, "JasonQA");
        [InitializeOnLoadMethod] static void Init() { EditorApplication.delayCall += () => { if (File.Exists(Path.Combine(Dir,"run.request"))) { File.Delete(Path.Combine(Dir,"run.request")); Run(); } }; }
        [MenuItem("Tools/OpenworldCrime/Characters/Jason Pose Quality Check")]
        public static void Run() {
            Directory.CreateDirectory(Dir);
            var log=new StringBuilder();
            try {
                var prefab=AssetDatabase.LoadAssetAtPath<GameObject>(Prefab);
                var avatar=AssetDatabase.LoadAllAssetsAtPath(JasonModelSetup.ModelPath).OfType<Avatar>().FirstOrDefault();
                var clip=AssetDatabase.LoadAllAssetsAtPath("Assets/Animation/idle.fbx").OfType<AnimationClip>().FirstOrDefault(x=>!x.name.StartsWith("__"));
                log.AppendLine($"Avatar={avatar?.name} valid={avatar?.isValid} human={avatar?.isHuman}; Idle={clip?.name} human={clip?.isHumanMotion} duration={clip?.length}");
                using(var studio=new CharacterStudio(prefab)) {
                    var model=studio.Model;
                    var rs=model.GetComponentsInChildren<SkinnedMeshRenderer>(true);
                    var initial=rs.Where(r=>r.gameObject.activeSelf).Select(r=>r.name).ToArray();
                    foreach(var r in rs) {
                        var m=r.sharedMesh;
                        if(!m){log.AppendLine(r.name+" MISSING MESH");continue;}
                        var weights=m.boneWeights;
                        int bad=weights.Count(w=>Mathf.Abs(w.weight0+w.weight1+w.weight2+w.weight3-1)>0.001f);
                        log.AppendLine($"{r.name}: active={r.gameObject.activeSelf} vertices={m.vertexCount} bones={r.bones.Length}/{m.bindposes.Length} nullBones={r.bones.Count(b=>!b)} invalidWeights={bad}");
                        r.updateWhenOffscreen=true;
                    }
                    var animator=model.GetComponent<Animator>() ?? model.AddComponent<Animator>(); animator.avatar=avatar; animator.applyRootMotion=false; animator.cullingMode=AnimatorCullingMode.AlwaysAnimate;
                    var view=new Bounds(new Vector3(0,0.95f,0),new Vector3(1.2f,2.05f,0.65f));
                    var graph=PlayableGraph.Create("Jason audit"); graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
                    var output=AnimationPlayableOutput.Create(graph,"Idle",animator);
                    var playable=AnimationClipPlayable.Create(graph,clip); output.SetSourcePlayable(playable); graph.Play();
                    try {
                        var tops=JasonWardrobeDesigns.All().Where(g=>g.category=="tops").ToArray();
                        var bottomAndHead=initial.Where(n=>!tops.Any(g=>g.meshes.Contains(n)||g.skin.Contains(n))).ToArray();
                        int i=0;
                        foreach(var g in tops) {
                            var names=bottomAndHead.Concat(g.meshes).Concat(g.skin).Distinct().ToArray();
                            studio.Show(names);
                            string label=(i++).ToString("D2")+"_"+g.meshes[0];
                            foreach(float t in new[]{0f, clip.length*0.33f,clip.length*0.67f}) {
                                playable.SetTime(t); graph.Evaluate(0f);
                                if(t==0f) {
                                    Photo(studio,view,0,"fit_"+label+"_idle_front"); Photo(studio,view,90,"fit_"+label+"_idle_side");
                                    if(i==1) Photo(studio,new Bounds(new Vector3(0,1.72f,0), new Vector3(.45f,.48f,.45f)),0,"face_fit_idle");
                                }
                                foreach(var r in rs.Where(r=>r.gameObject.activeInHierarchy && r.sharedMesh)) {
                                    var mesh=new Mesh(); r.BakeMesh(mesh); var b=mesh.bounds;
                                    if(b.size.magnitude>3 || !float.IsFinite(b.size.magnitude)) log.AppendLine($"BAD BOUNDS {label} {t:F2} {r.name} {b}");
                                    UnityEngine.Object.DestroyImmediate(mesh);
                                }
                            }
                            log.AppendLine("Sampled "+label);
                        }
                    } finally {graph.Destroy();}
                }
                CreateIdlePreview(prefab,avatar,clip);
            }catch(Exception ex){log.AppendLine(ex.ToString());}
            File.WriteAllText(Path.Combine(Dir,"fit-audit.txt"),log.ToString());
            Debug.Log("Jason QA: "+Path.Combine(Dir,"fit-audit.txt"));
        }
        static void CreateIdlePreview(GameObject prefab, Avatar avatar, AnimationClip clip){
            const string folder="Assets/_Project/Characters/Jason/FitTest";
            var controller=AssetDatabase.LoadAssetAtPath<AnimatorController>(folder+"/Jason_IdlePreview.controller");
            if(!controller){
                controller=AnimatorController.CreateAnimatorControllerAtPath(folder+"/Jason_IdlePreview.controller");
                var state=controller.layers[0].stateMachine.AddState("Mixamo Idle");
                state.motion=clip; controller.layers[0].stateMachine.defaultState=state;
            }
            var scene=EditorSceneManager.NewPreviewScene();
            try{
                var instance=(GameObject)PrefabUtility.InstantiatePrefab(prefab,scene);
                var animator=instance.GetComponent<Animator>()??instance.AddComponent<Animator>();
                animator.avatar=avatar; animator.runtimeAnimatorController=controller;animator.applyRootMotion=false;
                animator.cullingMode=AnimatorCullingMode.AlwaysAnimate;
                PrefabUtility.SaveAsPrefabAsset(instance,folder+"/Jason_Casual_IdlePreview.prefab");
                AssetDatabase.SaveAssets();
            }finally{EditorSceneManager.ClosePreviewScene(scene);}
        }
        static void Photo(CharacterStudio studio,Bounds b,float yaw,string label){var tex=studio.Photograph(b,yaw,512);File.WriteAllBytes(Path.Combine(Dir,label+".png"),tex.EncodeToPNG());UnityEngine.Object.DestroyImmediate(tex);}
    }
}
