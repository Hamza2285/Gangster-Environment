using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Collections.Generic;
using UnityEngine;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace OpenworldCrime.EditorTools {
public static class JasonWardrobeFineRepair {
 const string Folder="Assets/_Project/Characters/Jason/FinalFit";
 static string QA=>JasonDeepPoseAudit.QA;
 [InitializeOnLoadMethod] static void Init(){EditorApplication.delayCall+=()=>{var f=Path.Combine(QA,"wardrobe-fine.request");if(File.Exists(f)){File.Delete(f);Run();}};}
 [MenuItem("Tools/OpenworldCrime/Characters/Final Jason Wardrobe Clearance")]
 public static void Run(){
  var log=new StringBuilder();
  try{
   var source=AssetDatabase.LoadAssetAtPath<GameObject>(JasonDeepPoseAudit.Prefab);
   var scene=EditorSceneManager.NewPreviewScene();
   try{
    var go=(GameObject)PrefabUtility.InstantiatePrefab(source,scene);
    var parts=go.GetComponentsInChildren<SkinnedMeshRenderer>(true).ToDictionary(r=>r.name);
    var preview=go.GetComponent<JasonAnimationPreview>();var animator=preview.Animator;
    var initial=parts.Values.Where(r=>r.gameObject.activeSelf).Select(r=>r.name).ToHashSet();
    foreach(var r in parts.Values){r.gameObject.SetActive(true);r.updateWhenOffscreen=true;}
    var savedController=animator.runtimeAnimatorController;
    SmoothHands(parts["Hands"],log);
    var groups=JasonWardrobeDesigns.All();
    var rules=new List<(string inside,string outside,bool push)>();
    foreach(var g in groups.Where(g=>g.category=="tops"||g.category=="bottoms")){
     foreach(var inner in g.skin.Where(n=>n.StartsWith("TopBody")||n=="BotBody"||n.StartsWith("Prision_Shirt")))
      foreach(var outer in g.meshes)rules.Add((inner,outer,false));
    }
    foreach(var g in groups.Where(g=>g.category=="shoes"))foreach(var s in g.meshes)rules.Add(("Feet",s,false));
    foreach(var g in groups.Where(g=>g.category=="tops"))foreach(var top in g.meshes)
     foreach(var bottom in groups.Where(b=>b.category=="bottoms").SelectMany(b=>b.meshes))rules.Add((top,bottom,true));
    var names=rules.Select(r=>r.inside).Distinct().Where(parts.ContainsKey).ToArray();
    var rest=names.ToDictionary(n=>n,n=>JasonDeepPoseAudit.Bake(parts[n]));
    var deltas=names.ToDictionary(n=>n,n=>new float[parts[n].sharedMesh.vertexCount]);
    var protect=names.ToDictionary(n=>n,n=>new HashSet<int>());
    foreach(var n in names.Where(n=>n.StartsWith("TopBody")||n=="Feet"||n=="BotBody")){
     var loops=JasonSeamSurvey.Read(parts[n]);foreach(var l in loops)foreach(var p in l)for(int i=0;i<rest[n].Length;i++)if((rest[n][i]-p).sqrMagnitude<.00015f*.00015f)protect[n].Add(i);
    }
    void Measure(){
     var surfaces=rules.Select(r=>r.outside).Distinct().Where(parts.ContainsKey).ToDictionary(n=>n,n=>new JasonClothingFit.Surface(parts[n]));
     foreach(var n in names){
      var r=parts[n];var baked=new Mesh();r.BakeMesh(baked);var vertices=baked.vertices;var normals=baked.normals;UnityEngine.Object.DestroyImmediate(baked);
      foreach(var rule in rules.Where(q=>q.inside==n&&surfaces.ContainsKey(q.outside))){
       for(int i=0;i<vertices.Length;i++){
        if(protect[n].Contains(i))continue;var rp=rest[n][i];if(n=="Feet"&&rp.y>.099f)continue;
        if(rule.push&&(rp.y<1.04f||rp.y>1.266f||Mathf.Abs(rp.x)>.29f))continue;
        var p=r.transform.TransformPoint(vertices[i]);var normal=r.transform.TransformDirection(normals[i]).normalized;
        if(rule.push&&Vector3.Dot(normal,new Vector3(p.x,0,p.z-.015f).normalized)<.58f)continue;
        if(!surfaces[rule.outside].Gap(p,normal,out float gap))continue;
        if(rule.push){if(gap>.001f&&gap<.013f)deltas[n][i]=Mathf.Max(deltas[n][i],Mathf.Min(.009f,gap+.002f));}
        else if(gap<.002f&&gap>-.015f)deltas[n][i]=Mathf.Min(deltas[n][i],-Mathf.Min(.010f,.002f-gap));
       }
      }
     }
    }
    Measure();
    animator.runtimeAnimatorController=null;
    for(int k=0;k<4;k++){
     var clip=preview.Clip(k);var graph=PlayableGraph.Create("Wardrobe clearance");graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
     try{var play=AnimationClipPlayable.Create(graph,clip);AnimationPlayableOutput.Create(graph,"pose",animator).SetSourcePlayable(play);graph.Play();
      for(int f=0;f<6;f++){play.SetTime(clip.length*f/6f);graph.Evaluate(0);Measure();}
      log.AppendLine("Measured overlap across "+clip.name+" (six samples)");
     }finally{graph.Destroy();}
    }
    // Restore the original prefab transforms before editing/saving only mesh assets.
    var original=source.GetComponentsInChildren<Transform>(true).GroupBy(t=>t.name).ToDictionary(g=>g.Key,g=>g.First());
    foreach(var t in go.GetComponentsInChildren<Transform>(true))if(t.name.StartsWith("mixamorig:")&&original.TryGetValue(t.name,out var old)){t.localPosition=old.localPosition;t.localRotation=old.localRotation;t.localScale=old.localScale;}
    animator.runtimeAnimatorController=savedController;
    foreach(var n in names){
     var r=parts[n];var mesh=r.sharedMesh;var v=mesh.vertices;var normals=mesh.normals;var d=deltas[n];var weights=mesh.boneWeights;var matrices=r.bones.Select((b,i)=>b.localToWorldMatrix*mesh.bindposes[i]).ToArray();
     // Weld duplicate geometric vertices for an identical correction; boundary points stay fixed.
     var weld=Enumerable.Range(0,v.Length).GroupBy(i=>Vector3Int.RoundToInt(rest[n][i]*100000f));int count=0;float max=0;
     foreach(var set in weld){if(set.Any(i=>protect[n].Contains(i)))continue;float amt=set.OrderByDescending(i=>Mathf.Abs(d[i])).Select(i=>d[i]).First();if(Mathf.Abs(amt)<.001f)continue;var nn=set.Aggregate(Vector3.zero,(s,i)=>s+normals[i]).normalized;
      foreach(int i in set){var w=weights[i];var m=new Matrix4x4();for(int j=0;j<16;j++)m[j]=matrices[w.boneIndex0][j]*w.weight0+matrices[w.boneIndex1][j]*w.weight1+matrices[w.boneIndex2][j]*w.weight2+matrices[w.boneIndex3][j]*w.weight3;float scale=m.MultiplyVector(nn).magnitude;if(scale<.00001f)continue;v[i]+=nn*amt/scale;count++;}
      max=Mathf.Max(max,Mathf.Abs(amt));
     }
     if(count==0)continue;var copy=UnityEngine.Object.Instantiate(mesh);copy.name="Jason_"+n+"_AnimationFit";copy.vertices=v;copy.RecalculateBounds();
     r.sharedMesh=SaveMesh(copy,Folder+"/"+n+"_AnimationFit.asset");log.AppendLine($"{n}: {count} vertices, max {max*1000:F1}mm clearance");
    }
    // Existing delivered artwork only. Do not falsely fabricate missing material files.
    foreach(var group in groups){
     var design=group.designs.FirstOrDefault(d=>AssetDatabase.LoadAssetAtPath<Texture2D>(d.colour.StartsWith("Assets/")?d.colour:"Assets/FinalCharacter/"+group.folder+"/"+d.colour));
     if(design==null){log.AppendLine("Source texture unavailable: "+group.meshes[0]);continue;}
     var material=JasonWardrobeSetup.LoadMaterial(design.id);
     if(!material){
      var t=AssetDatabase.LoadAssetAtPath<Texture2D>(design.colour.StartsWith("Assets/")?design.colour:"Assets/FinalCharacter/"+group.folder+"/"+design.colour);
      material=new Material(Shader.Find("Universal Render Pipeline/Lit"));material.SetTexture("_BaseMap",t);material.SetFloat("_Smoothness",group.smoothness);if(group.twoSided)material.SetFloat("_Cull",0);
      string path=Folder+"/"+design.id+".mat";var previous=AssetDatabase.LoadAssetAtPath<Material>(path);if(previous){UnityEngine.Object.DestroyImmediate(material);material=previous;}else AssetDatabase.CreateAsset(material,path);
     }
     foreach(var n in group.meshes)if(parts.TryGetValue(n,out var r))r.sharedMaterial=material;
    }
    // A separate neutral humanoid pose for QA: the source bind/rest pose is left untouched.
    var tPose=AssetDatabase.LoadAssetAtPath<AnimationClip>(Folder+"/Jason_TPose_Check.anim");
    if(!tPose){tPose=UnityEngine.Object.Instantiate(preview.idle);tPose.name="Jason_TPose_Check";
     foreach(var b in AnimationUtility.GetCurveBindings(preview.idle)){var c=AnimationUtility.GetEditorCurve(preview.idle,b);if(c==null)continue;float v=HumanTrait.MuscleName.Contains(b.propertyName)?0:c.Evaluate(0);AnimationUtility.SetEditorCurve(tPose,b,AnimationCurve.Constant(0,1,v));}
     var settings=AnimationUtility.GetAnimationClipSettings(tPose);settings.startTime=0;settings.stopTime=1;settings.loopTime=true;AnimationUtility.SetAnimationClipSettings(tPose,settings);AssetDatabase.CreateAsset(tPose,Folder+"/Jason_TPose_Check.anim");
    }
    preview.tPose=tPose;var controller=savedController as AnimatorController;if(controller){var sm=controller.layers[0].stateMachine;var state=sm.states.Select(x=>x.state).FirstOrDefault(x=>x.name=="T-Pose")??sm.AddState("T-Pose");state.motion=tPose;EditorUtility.SetDirty(controller);}
    // Make the procedural dance less prone to hand/hip intersections; keep original clip source unchanged.
    var dance=preview.dance;
    foreach(var b in AnimationUtility.GetCurveBindings(dance)){
     var curve=AnimationUtility.GetEditorCurve(dance,b);var idle=AnimationUtility.GetEditorCurve(preview.idle,b);if(curve==null||idle==null)continue;
     if(b.propertyName.Contains("Arm Down-Up")||b.propertyName.Contains("Arm Front-Back")||b.propertyName.Contains("Forearm Stretch")){
      float baseValue=idle.Evaluate(0);var keys=curve.keys;
      for(int i=0;i<keys.Length;i++){
       float t=keys[i].time,p=2*Mathf.PI*t,sway=Mathf.Sin(p*.5f),beat=Mathf.Sin(p),bounce=(1-Mathf.Cos(2*p))*.5f;
       keys[i].value=Mathf.Clamp(baseValue+(b.propertyName.Contains("Arm Down-Up")?.38f+.09f*(b.propertyName.StartsWith("Left")?sway:-sway):b.propertyName.Contains("Arm Front-Back")?.12f*(b.propertyName.StartsWith("Left")?beat:-beat):-.14f-.08f*bounce),-1,1);
      }var c=new AnimationCurve(keys);for(int i=0;i<keys.Length;i++)c.SmoothTangents(i,0);AnimationUtility.SetEditorCurve(dance,b,c);
     }
    }EditorUtility.SetDirty(dance);
    foreach(var r in parts.Values){r.gameObject.SetActive(initial.Contains(r.name));r.updateWhenOffscreen=false;}
    PrefabUtility.SaveAsPrefabAsset(go,JasonDeepPoseAudit.Prefab);AssetDatabase.SaveAssets();
    log.AppendLine("Final prefab saved; topology, UVs and prior skeleton names preserved.");
   }finally{EditorSceneManager.ClosePreviewScene(scene);}
   Validate(log);
  }catch(Exception e){log.AppendLine(e.ToString());}
  File.WriteAllText(Path.Combine(QA,"wardrobe-fine-report.txt"),log.ToString());Debug.Log(log.ToString());
 }
 static void SmoothHands(SkinnedMeshRenderer r,StringBuilder log){
  var mesh=r.sharedMesh;var v=JasonDeepPoseAudit.Bake(r);var w=mesh.boneWeights;var bones=r.bones;
  var groups=Enumerable.Range(0,v.Length).GroupBy(i=>Vector3Int.RoundToInt(v[i]*100000f)).Select(g=>g.ToArray()).ToArray();var map=new int[v.Length];for(int k=0;k<groups.Length;k++)foreach(int i in groups[k])map[i]=k;
  var neighbors=groups.Select(g=>new HashSet<int>()).ToArray();var t=mesh.triangles;for(int i=0;i<t.Length;i+=3){Link(t[i],t[i+1]);Link(t[i+1],t[i+2]);Link(t[i+2],t[i]);}
  void Link(int a,int b){a=map[a];b=map[b];if(a==b)return;neighbors[a].Add(b);neighbors[b].Add(a);}
  var weights=groups.Select(g=>Enumerable.Range(0,bones.Length).Select(i=>g.Average(j=>JasonDeepPoseAudit.Weight(w[j],i))).ToArray()).ToArray();
  var wrist=bones.Where(b=>b.name.EndsWith("Hand")).ToArray();
  for(int pass=0;pass<2;pass++){
   var next=weights.Select(a=>(float[])a.Clone()).ToArray();
   for(int i=0;i<groups.Length;i++){
    if(wrist.Min(b=>Vector3.Distance(b.position,v[groups[i][0]]))<.075f||neighbors[i].Count==0)continue;
    for(int b=0;b<bones.Length;b++)next[i][b]=Mathf.Lerp(weights[i][b],neighbors[i].Average(n=>weights[n][b]),.24f);
   }weights=next;
  }
  int edits=0;var p=mesh.vertices;var matrices=bones.Select((b,i)=>b.localToWorldMatrix*mesh.bindposes[i]).ToArray();
  for(int i=0;i<groups.Length;i++){
   if(wrist.Min(b=>Vector3.Distance(b.position,v[groups[i][0]]))<.075f)continue;
   var best=Enumerable.Range(0,bones.Length).OrderByDescending(b=>weights[i][b]).Take(4).ToArray();float sum=best.Sum(b=>weights[i][b]);if(sum<1e-7f)continue;
   var bw=new BoneWeight{boneIndex0=best[0],boneIndex1=best[1],boneIndex2=best[2],boneIndex3=best[3],weight0=weights[i][best[0]]/sum,weight1=weights[i][best[1]]/sum,weight2=weights[i][best[2]]/sum,weight3=weights[i][best[3]]/sum};
   var m=new Matrix4x4();for(int j=0;j<16;j++)m[j]=matrices[bw.boneIndex0][j]*bw.weight0+matrices[bw.boneIndex1][j]*bw.weight1+matrices[bw.boneIndex2][j]*bw.weight2+matrices[bw.boneIndex3][j]*bw.weight3;
   if(Mathf.Abs(m.determinant)<1e-12f)continue;
   foreach(int j in groups[i]){w[j]=bw;p[j]=m.inverse.MultiplyPoint3x4(v[j]);edits++;}
  }
  var copy=UnityEngine.Object.Instantiate(mesh);copy.name="Jason_Hands_Smooth";copy.vertices=p;copy.boneWeights=w;copy.RecalculateBounds();r.sharedMesh=SaveMesh(copy,Folder+"/Jason_Hands_Smooth.asset");log.AppendLine("Smoothed "+edits+" finger vertices, kept wrist seams and rest surface.");
 }
 static Mesh SaveMesh(Mesh c,string path){var old=AssetDatabase.LoadAssetAtPath<Mesh>(path);if(old){EditorUtility.CopySerialized(c,old);UnityEngine.Object.DestroyImmediate(c);return old;}AssetDatabase.CreateAsset(c,path);return c;}
 static void Validate(StringBuilder log){
  var prefab=AssetDatabase.LoadAssetAtPath<GameObject>(JasonDeepPoseAudit.Prefab);var comp=prefab.GetComponent<JasonAnimationPreview>();
  using(var studio=new CharacterStudio(prefab)){
   var a=studio.Model.GetComponent<Animator>();a.runtimeAnimatorController=null;var clip=comp.tPose;
   var g=PlayableGraph.Create("T pose");g.SetTimeUpdateMode(DirectorUpdateMode.Manual);
   try{var p=AnimationClipPlayable.Create(g,clip);AnimationPlayableOutput.Create(g,"pose",a).SetSourcePlayable(p);g.Play();g.Evaluate(0);
    foreach(var side in new[]{"Left","Right"}){var up=a.GetBoneTransform(side=="Left"?HumanBodyBones.LeftUpperArm:HumanBodyBones.RightUpperArm);var h=a.GetBoneTransform(side=="Left"?HumanBodyBones.LeftHand:HumanBodyBones.RightHand);log.AppendLine(side+" T pose arm delta-y: "+(h.position.y-up.position.y).ToString("F3"));}
    JasonDeepPoseAudit.Photo(studio,new Bounds(new Vector3(0,1.02f,0),new Vector3(2.25f,2.2f,.7f)),0,"verified_tpose",768);
   }finally{g.Destroy();}
  }
  using(var studio=new CharacterStudio(prefab)){
   var a=studio.Model.GetComponent<Animator>();a.runtimeAnimatorController=null;var g=PlayableGraph.Create("Verification");g.SetTimeUpdateMode(DirectorUpdateMode.Manual);
   try{var p=AnimationClipPlayable.Create(g,comp.run);AnimationPlayableOutput.Create(g,"pose",a).SetSourcePlayable(p);g.Play();p.SetTime(comp.run.length*.35f);g.Evaluate(0);
    var hand=studio.Model.GetComponentsInChildren<SkinnedMeshRenderer>(true).First(r=>r.name=="Hands");
    foreach(var r in studio.Model.GetComponentsInChildren<SkinnedMeshRenderer>(true))r.gameObject.SetActive(r==hand);
    var v=JasonDeepPoseAudit.Bake(hand);var h=a.GetBoneTransform(HumanBodyBones.LeftHand);var near=v.Where(x=>Vector3.Distance(x,h.position)<.30f).ToArray();var b=new Bounds(near[0],Vector3.zero);foreach(var x in near)b.Encapsulate(x);b.Expand(.035f);JasonDeepPoseAudit.Photo(studio,b,90,"verified_run_hand",512);
   }finally{g.Destroy();}
  }
 }
}
}
