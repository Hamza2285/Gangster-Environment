using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Collections.Generic;
using UnityEngine;
using UnityEditor;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace OpenworldCrime.EditorTools {
public static class JasonTPoseValidation {
 static string QA=>JasonDeepPoseAudit.QA;
 [InitializeOnLoadMethod] static void Init(){EditorApplication.delayCall+=()=>{var f=Path.Combine(QA,"tpose-final.request");if(File.Exists(f)){File.Delete(f);Run();}};}
 [MenuItem("Tools/OpenworldCrime/Characters/Validate Jason T Pose and Retargeting")]
 public static void Run(){
  var log=new StringBuilder();
  try{
   var prefab=AssetDatabase.LoadAssetAtPath<GameObject>(JasonDeepPoseAudit.Prefab);var preview=prefab.GetComponent<JasonAnimationPreview>();var clip=preview.tPose;
   using(var studio=new CharacterStudio(prefab)){
    var a=studio.Model.GetComponent<Animator>();a.runtimeAnimatorController=null;
    foreach(bool left in new[]{true,false}){
     var upper=a.GetBoneTransform(left?HumanBodyBones.LeftUpperArm:HumanBodyBones.RightUpperArm);
     var fore=a.GetBoneTransform(left?HumanBodyBones.LeftLowerArm:HumanBodyBones.RightLowerArm);
     var hand=a.GetBoneTransform(left?HumanBodyBones.LeftHand:HumanBodyBones.RightHand);
     var mid=a.GetBoneTransform(left?HumanBodyBones.LeftMiddleProximal:HumanBodyBones.RightMiddleProximal);
     var dir=Vector3.right*Mathf.Sign(upper.position.x-a.transform.position.x);
     upper.rotation=Quaternion.FromToRotation(fore.position-upper.position,dir)*upper.rotation;
     fore.rotation=Quaternion.FromToRotation(hand.position-fore.position,dir)*fore.rotation;
     hand.rotation=Quaternion.FromToRotation(mid.position-hand.position,dir)*hand.rotation;
     log.AppendLine((left?"Left":"Right")+" geometric arm alignment: "+(hand.position.y-upper.position.y).ToString("F4")+"m");
    }
    // Capture the actual retargeted muscles for this geometric pose, not a zero-muscle approximation.
    var handler=new HumanPoseHandler(a.avatar,a.transform);
    try{
     var pose=new HumanPose();handler.GetHumanPose(ref pose);
     foreach(var b in AnimationUtility.GetCurveBindings(clip)){
      int mi=Array.IndexOf(HumanTrait.MuscleName,b.propertyName);
      if(mi>=0)AnimationUtility.SetEditorCurve(clip,b,AnimationCurve.Constant(0,1,pose.muscles[mi]));
     }
     // Some imported clips omit constant muscle curves; explicitly add every mapped muscle.
     for(int i=0;i<HumanTrait.MuscleCount;i++)AnimationUtility.SetEditorCurve(clip,EditorCurveBinding.FloatCurve("",typeof(Animator),HumanTrait.MuscleName[i]),AnimationCurve.Constant(0,1,pose.muscles[i]));
    }finally{handler.Dispose();}
    EditorUtility.SetDirty(clip);AssetDatabase.SaveAssets();
   }
   using(var studio=new CharacterStudio(prefab)){
    var a=studio.Model.GetComponent<Animator>();a.runtimeAnimatorController=null;
    var graph=PlayableGraph.Create("Validate T Pose");graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
    try{var p=AnimationClipPlayable.Create(graph,clip);AnimationPlayableOutput.Create(graph,"pose",a).SetSourcePlayable(p);graph.Play();graph.Evaluate(0);
     foreach(bool left in new[]{true,false}){var upper=a.GetBoneTransform(left?HumanBodyBones.LeftUpperArm:HumanBodyBones.RightUpperArm);var hand=a.GetBoneTransform(left?HumanBodyBones.LeftHand:HumanBodyBones.RightHand);log.AppendLine((left?"Left":"Right")+" sampled T pose arm deltaY "+(hand.position.y-upper.position.y).ToString("F4")+"m");}
     JasonDeepPoseAudit.Photo(studio,new Bounds(new Vector3(0,1.02f,0),new Vector3(2.35f,2.2f,.7f)),0,"verified_tpose",768);
    }finally{graph.Destroy();}
   }
   // Compare the major body joint positions against the original Mixamo avatar to catch accidental retargeting changes.
   var original=AssetDatabase.LoadAllAssetsAtPath(JasonModelSetup.ModelPath).OfType<Avatar>().First(a=>a.isHuman&&a.isValid);
   var main=new[]{HumanBodyBones.Hips,HumanBodyBones.Spine,HumanBodyBones.Chest,HumanBodyBones.Head,HumanBodyBones.LeftUpperArm,HumanBodyBones.RightUpperArm,HumanBodyBones.LeftLowerArm,HumanBodyBones.RightLowerArm,HumanBodyBones.LeftHand,HumanBodyBones.RightHand,HumanBodyBones.LeftUpperLeg,HumanBodyBones.RightUpperLeg,HumanBodyBones.LeftLowerLeg,HumanBodyBones.RightLowerLeg,HumanBodyBones.LeftFoot,HumanBodyBones.RightFoot};
   for(int k=0;k<4;k++){var motion=preview.Clip(k);var first=Sample(prefab,original,motion,main);var after=Sample(prefab,prefab.GetComponent<Animator>().avatar,motion,main);float max=first.Zip(after,(x,y)=>Vector3.Distance(x,y)).Max();log.AppendLine(motion.name+" original vs complete avatar major joints max "+(max*1000).ToString("F1")+"mm");}
  }catch(Exception e){log.AppendLine(e.ToString());}
  File.WriteAllText(Path.Combine(QA,"tpose-final-report.txt"),log.ToString());Debug.Log(log.ToString());
 }
 static Vector3[] Sample(GameObject prefab,Avatar avatar,AnimationClip clip,HumanBodyBones[] bones){
  using(var s=new CharacterStudio(prefab)){
   var a=s.Model.GetComponent<Animator>();a.avatar=avatar;a.runtimeAnimatorController=null;
   var graph=PlayableGraph.Create("Compare");graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
   try{var p=AnimationClipPlayable.Create(graph,clip);AnimationPlayableOutput.Create(graph,"pose",a).SetSourcePlayable(p);graph.Play();var result=new List<Vector3>();for(int i=0;i<6;i++){p.SetTime(clip.length*i/6f);graph.Evaluate(0);result.AddRange(bones.Select(b=>a.GetBoneTransform(b).position));}return result.ToArray();}finally{graph.Destroy();}
  }
 }
}
}
