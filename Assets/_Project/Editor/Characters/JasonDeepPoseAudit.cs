using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEditor;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace OpenworldCrime.EditorTools {
public static class JasonDeepPoseAudit {
 public const string Prefab="Assets/_Project/Characters/Jason/FinalFit/Jason_Casual_Final.prefab";
 public static string QA=>Path.Combine(Directory.GetParent(Application.dataPath).FullName,"JasonQA");
 [InitializeOnLoadMethod] static void Init(){EditorApplication.delayCall+=()=>{var f=Path.Combine(QA,"deep-audit.request");if(File.Exists(f)){File.Delete(f);Run();}};}
 [MenuItem("Tools/OpenworldCrime/Characters/Deep Pose and Wardrobe Audit")]
 public static void Run(){
  var report=new StringBuilder();
  try{
   var prefab=AssetDatabase.LoadAssetAtPath<GameObject>(Prefab);
   var clips=prefab.GetComponent<JasonAnimationPreview>();var motion=Enumerable.Range(0,5).Select(clips.Clip).ToArray();
   var groups=JasonWardrobeDesigns.All().ToArray();
   var baseline=new Dictionary<string,Vector3[]>();var edgeMax=new Dictionary<string,float>();
   var edge95=new Dictionary<string,float>();
   using(var studio=new CharacterStudio(prefab)){
    var a=studio.Model.GetComponent<Animator>();a.runtimeAnimatorController=null;
    var rs=studio.Model.GetComponentsInChildren<SkinnedMeshRenderer>(true);
    foreach(var r in rs){r.gameObject.SetActive(true);r.updateWhenOffscreen=true;baseline[r.name]=Bake(r);edgeMax[r.name]=1;edge95[r.name]=1;}
    var hand=rs.First(r=>r.name=="Hands");
    var w=hand.sharedMesh.boneWeights;
    for(int b=0;b<hand.bones.Length;b++){float sum=0;int count=0;foreach(var x in w){float z=Weight(x,b);sum+=z;if(z>.05f)count++;}report.AppendLine($"Hand bone {b}: {hand.bones[b].name}, influenced {count}, sum {sum:F1}, world {hand.bones[b].position:F4}");}
    foreach(HumanBodyBones id in Enum.GetValues(typeof(HumanBodyBones))){if(id==HumanBodyBones.LastBone)continue;if(id.ToString().Contains("Thumb")||id.ToString().Contains("Index")||id.ToString().Contains("Middle")||id.ToString().Contains("Ring")||id.ToString().Contains("Little")){var t=a.GetBoneTransform(id);report.AppendLine($"Mapped {id}: {(t?t.name:"MISSING")} {(t?t.position.ToString("F4"):"")}");}}
    // Every active or inactive renderer is inspected, not just the default outfit.
    foreach(var clip in motion){
     var graph=PlayableGraph.Create("Deep audit");graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
     try{
      var play=AnimationClipPlayable.Create(graph,clip);AnimationPlayableOutput.Create(graph,"Body",a).SetSourcePlayable(play);graph.Play();
      for(int frame=0;frame<12;frame++){
       play.SetTime(clip.length*frame/12f);graph.Evaluate(0);
       foreach(var r in rs){
        var v=Bake(r);var t=r.sharedMesh.triangles;var orig=baseline[r.name];var ratios=new List<float>();
        for(int i=0;i<t.Length;i+=3){Ratio(t[i],t[i+1]);Ratio(t[i+1],t[i+2]);Ratio(t[i+2],t[i]);}
        void Ratio(int i,int j){float len=Vector3.Distance(orig[i],orig[j]);if(len<.004f)return;float ratio=Vector3.Distance(v[i],v[j])/len;ratios.Add(ratio);}
        if(ratios.Count>0){ratios.Sort();edgeMax[r.name]=Mathf.Max(edgeMax[r.name],ratios.Last());edge95[r.name]=Mathf.Max(edge95[r.name],ratios[(int)((ratios.Count-1)*.95f)]);}
        if(v.Any(p=>!float.IsFinite(p.x)||!float.IsFinite(p.y)||!float.IsFinite(p.z)))report.AppendLine("BAD vertices "+clip.name+" "+r.name);
       }
      }
      report.AppendLine($"Audited {clip.name}: {rs.Length} meshes x 12 samples.");
     }finally{graph.Destroy();}
    }
    foreach(var r in rs.OrderByDescending(r=>edge95[r.name]))report.AppendLine($"Stretch {r.name}: 95th {edge95[r.name]:F2}, max {edgeMax[r.name]:F2}");
   }
   // Independent instances so a previous clip doesn't affect skinning in photos.
   int pass=0;
   foreach(var clip in new AnimationClip[]{null,motion[0],motion[1],motion[2],motion[3],motion[4]}){
    using(var studio=new CharacterStudio(prefab)){
     var a=studio.Model.GetComponent<Animator>();a.runtimeAnimatorController=null;var rs=studio.Model.GetComponentsInChildren<SkinnedMeshRenderer>(true);
     foreach(var r in rs)r.updateWhenOffscreen=true;
     var initial=rs.Where(r=>r.gameObject.activeSelf).Select(r=>r.name).ToArray();
     var graph=PlayableGraph.Create("Deep photo");
     if(clip){graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);var play=AnimationClipPlayable.Create(graph,clip);AnimationPlayableOutput.Create(graph,"Body",a).SetSourcePlayable(play);graph.Play();play.SetTime(clip.length*.35f);graph.Evaluate(0);}
     try{
      var hands=rs.First(r=>r.name=="Hands");var v=Bake(hands);
      foreach(var id in new[]{HumanBodyBones.LeftHand,HumanBodyBones.RightHand}){
       var h=a.GetBoneTransform(id);var points=v.Where(p=>Vector3.Distance(h.position,p)<.26f).ToArray();if(points.Length==0)continue;
       var b=new Bounds(points[0],Vector3.zero);foreach(var pt in points)b.Encapsulate(pt);b.Expand(.035f);
       Photo(studio,b,0,$"deep_hand_{pass}_{id}_front",512);Photo(studio,b,90,$"deep_hand_{pass}_{id}_side",512);
      }
      if(pass==0||pass==1||pass==3||pass==5){
       var allNames=groups.SelectMany(g=>g.meshes.Concat(g.skin)).ToHashSet();
       var core=initial.Where(n=>!allNames.Contains(n)).ToList();
       foreach(var cat in new[]{"tops","bottoms","shoes","caps","glasses","masks"}){
        var others=initial.Where(n=>!groups.Where(g=>g.category==cat).SelectMany(g=>g.meshes.Concat(g.skin)).Contains(n));
        if(cat=="bottoms")others=others.Concat(new[]{"Feet"});
        int k=0;
        foreach(var group in groups.Where(g=>g.category==cat)){
         var names=others.Concat(group.meshes).Concat(group.skin).Distinct().ToArray();
         studio.Show(names);
         var bounds=cat=="caps"||cat=="glasses"||cat=="masks"? new Bounds(new Vector3(0,1.8f,0),new Vector3(.65f,.7f,.55f)): cat=="shoes"?new Bounds(new Vector3(0,.2f,0),new Vector3(.7f,.65f,.65f)):new Bounds(new Vector3(0,1.02f,0),new Vector3(1.65f,2.16f,.8f));
         Photo(studio,bounds,0,$"deep_{pass}_{cat}_{k}_{group.meshes[0]}",384);
         if(cat=="caps"||cat=="masks"||cat=="shoes"||cat=="tops"&&k>=8)Photo(studio,bounds,90,$"deep_{pass}_{cat}_{k}_{group.meshes[0]}_side",384);
         k++;
        }
       }
      }
     }finally{if(graph.IsValid())graph.Destroy();}
    }
    pass++;
   }
  }catch(Exception e){report.AppendLine(e.ToString());}
  File.WriteAllText(Path.Combine(QA,"deep-audit-report.txt"),report.ToString());Debug.Log("Deep audit completed.");
 }
 public static float Weight(BoneWeight x,int i)=> (x.boneIndex0==i?x.weight0:0)+(x.boneIndex1==i?x.weight1:0)+(x.boneIndex2==i?x.weight2:0)+(x.boneIndex3==i?x.weight3:0);
 public static Vector3[] Bake(SkinnedMeshRenderer r){var m=new Mesh();r.BakeMesh(m);var v=m.vertices.Select(r.transform.TransformPoint).ToArray();UnityEngine.Object.DestroyImmediate(m);return v;}
 public static void Photo(CharacterStudio s,Bounds b,float yaw,string name,int size){var t=s.Photograph(b,yaw,size);File.WriteAllBytes(Path.Combine(QA,name+".png"),t.EncodeToPNG());UnityEngine.Object.DestroyImmediate(t);}
}
}

