using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Collections.Generic;
using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace OpenworldCrime.EditorTools {
public static class JasonFingerRepair {
 const string Folder="Assets/_Project/Characters/Jason/FinalFit";
 static string QA=>JasonDeepPoseAudit.QA;
 [InitializeOnLoadMethod] static void Init(){EditorApplication.delayCall+=()=>{var f=Path.Combine(QA,"finger-repair.request");if(File.Exists(f)){File.Delete(f);Run();}};}
 [MenuItem("Tools/OpenworldCrime/Characters/Repair Jason Complete Finger Rig")]
 public static void Run(){
  var log=new StringBuilder();
  try{
   var prefab=AssetDatabase.LoadAssetAtPath<GameObject>(JasonDeepPoseAudit.Prefab);
   var scene=EditorSceneManager.NewPreviewScene();
   try{
    var go=(GameObject)PrefabUtility.InstantiatePrefab(prefab,scene);
    var animator=go.GetComponent<Animator>();var original=animator.avatar;
    var parts=go.GetComponentsInChildren<SkinnedMeshRenderer>(true);
    var hand=parts.First(r=>r.name=="Hands");
    var mesh=hand.sharedMesh;var pos=JasonDeepPoseAudit.Bake(hand);var weights=mesh.boneWeights;var bones=hand.bones.ToList();var bind=mesh.bindposes.ToList();
    var originalWorld=new Dictionary<string,Vector3>();foreach(var t in go.GetComponentsInChildren<Transform>(true))if(t.name.StartsWith("mixamorig:"))originalWorld[t.name]=t.position;
    var desc=original.humanDescription;var humans=desc.human.ToList();var skeleton=desc.skeleton.ToList();
    var add=new List<Transform>();
    foreach(string side in new[]{"Left","Right"}){
     var root=bones.First(b=>b.name=="mixamorig:"+side+"Hand");
     var middle=Enumerable.Range(1,3).Select(i=>bones.First(b=>b.name=="mixamorig:"+side+"HandMiddle"+i)).ToArray();
     var index=bones.First(b=>b.name=="mixamorig:"+side+"HandIndex1");
     int palm=bones.IndexOf(root);Vector3 origin=middle[0].position;
     Vector3 axis=(middle[2].position-origin).normalized;
     Vector3 lateral=Vector3.ProjectOnPlane(origin-index.position,axis).normalized;
     Vector3 normal=Vector3.Cross(axis,lateral).normalized;
     float width=Vector3.Dot(origin-index.position,lateral);
     float length=Vector3.Distance(origin,middle[2].position)+.025f;
     log.AppendLine($"{side}: finger spacing {width:F4}, length {length:F4}");
     // Derive the two unrigged finger centerlines from the actual hand surface, rather than from a generic hand.
     var own=Enumerable.Range(0,pos.Length).Where(i=>Vector3.Distance(pos[i],root.position)<.30f&&JasonDeepPoseAudit.Weight(weights[i],palm)>.50f).ToArray();
     var coords=own.Select(i=>(i,x:Vector3.Dot(pos[i]-origin,lateral),y:Vector3.Dot(pos[i]-origin,axis),z:Vector3.Dot(pos[i]-origin,normal))).ToArray();
     var fingertips=new List<(Transform[] joints,Vector3 basePos,Vector3 tip,float center)>();
     foreach(var (finger,human,slot) in new[]{("Ring","Ring",1),("Pinky","Little",2)}){
      float center=width*slot;float low=center-width*.53f,high=center+width*.58f;
      var candidates=coords.Where(q=>q.x>=low&&q.x<=high&&q.y>-.035f).ToArray();
      if(candidates.Length<8){log.AppendLine(side+finger+" insufficient vertices");continue;}
      float tipY=candidates.Max(q=>q.y);float baseY=Mathf.Min(.005f,tipY-length*(slot==1?.96f:.80f));
      var tipSlice=candidates.Where(q=>q.y>=tipY-.018f).ToArray();
      float centerX=tipSlice.Average(q=>q.x);float tipZ=tipSlice.Average(q=>q.z);
      // Find local cross-section centroids at knuckles. Distal finger geometry is sampled independently per side.
      Vector3 At(float d){
       float y=Mathf.Lerp(baseY,tipY,d);
       var points=candidates.Where(q=>Mathf.Abs(q.y-y)<.016f&&Mathf.Abs(q.x-centerX)<width*.55f).ToArray();
       float x=points.Length>1?points.Average(q=>q.x):centerX;
       float z=points.Length>1?points.Average(q=>q.z):tipZ;
       return origin+lateral*x+axis*y+normal*z;
      }
      var centers=new[]{At(0),At(.44f),At(.75f),At(1)};
      var joints=new Transform[3];
      for(int j=0;j<3;j++){
       string name="mixamorig:"+side+"Hand"+finger+(j+1);
       var existing=go.GetComponentsInChildren<Transform>(true).FirstOrDefault(t=>t.name==name);
       var t=existing?existing:new GameObject(name).transform;
       t.SetParent(j==0?root:joints[j-1],false);
       t.position=centers[j];
       Vector3 aligned=j<2?middle[j+1].position-middle[j].position:middle[2].position-middle[1].position;
       t.rotation=Quaternion.FromToRotation(aligned,centers[j+1]-centers[j])*middle[j].rotation;
       t.localScale=Vector3.one;joints[j]=t;add.Add(t);
       if(!bones.Contains(t)){bones.Add(t);bind.Add(t.worldToLocalMatrix*hand.transform.localToWorldMatrix);}
       string humanName=side+" "+human+" "+new[]{"Proximal","Intermediate","Distal"}[j];
       if(!humans.Any(x=>x.humanName==humanName))humans.Add(new HumanBone{boneName=name,humanName=humanName,limit=new HumanLimit{useDefaultValues=true}});
       if(!skeleton.Any(x=>x.name==name))skeleton.Add(new SkeletonBone{name=name,position=t.localPosition,rotation=t.localRotation,scale=t.localScale});
      }
      fingertips.Add((joints,centers[0],centers[3],centerX));
      log.AppendLine($"{side} {finger}: {candidates.Length} surface samples; base {centers[0]:F4}, tip {centers[3]:F4}; length {Vector3.Distance(centers[0],centers[3]):F4}");
     }
     int edited=0;
     foreach(var q in coords){
      if(fingertips.Count!=2)continue;
      var finger=fingertips.OrderBy(f=>Mathf.Abs(q.x-f.center)).First();
      float near=Mathf.Abs(q.x-finger.center);
      if(near>width*.58f||q.x<width*.46f)continue;
      var direction=(finger.tip-finger.basePos).normalized;
      float d=Vector3.Dot(pos[q.i]-finger.basePos,direction);
      float len=Vector3.Distance(finger.tip,finger.basePos);
      if(d<-.012f||d>len+.020f)continue;
      float blend=Mathf.SmoothStep(0,1,Mathf.InverseLerp(-.012f,.013f,d));
      if(blend<.025f)continue;
      // Replace the old palm-only influence with anatomically correct joint weights, retaining the palm at the knuckle.
      var values=new Dictionary<int,float>();void Put(int i,float v){if(v<.00001f)return;values[i]=values.TryGetValue(i,out var old)?old+v:v;}
      var w=weights[q.i];float palmWeight=JasonDeepPoseAudit.Weight(w,palm),amount=palmWeight*blend;
      Put(w.boneIndex0,w.weight0*(w.boneIndex0==palm?1-blend:1));Put(w.boneIndex1,w.weight1*(w.boneIndex1==palm?1-blend:1));Put(w.boneIndex2,w.weight2*(w.boneIndex2==palm?1-blend:1));Put(w.boneIndex3,w.weight3*(w.boneIndex3==palm?1-blend:1));
      float t=Mathf.Clamp01(d/Mathf.Max(.015f,len));
      int a=t<.44f?0:1;float u=a==0?Mathf.InverseLerp(.29f,.55f,t):Mathf.InverseLerp(.61f,.86f,t);
      Put(bones.IndexOf(finger.joints[a]),amount*(1-u));Put(bones.IndexOf(finger.joints[a+1]),amount*u);
      weights[q.i]=Pack(values);edited++;
     }
     log.AppendLine($"{side}: reweighted {edited} finger vertices");
    }
    if(add.Count!=12)throw new Exception("Missing finger centerlines, no prefab change.");
    desc.human=humans.ToArray();desc.skeleton=skeleton.ToArray();
    // Build a new derived avatar. Original FBX avatar and existing joint mapping are untouched.
    var avatar=AvatarBuilder.BuildHumanAvatar(go,desc);
    if(!avatar||!avatar.isHuman||!avatar.isValid)throw new Exception("Derived avatar invalid; original rig preserved.");
    avatar.name="Jason_Complete_Hands_Avatar";
    var path=Folder+"/Jason_Complete_Hands_Avatar.asset";var saved=AssetDatabase.LoadAssetAtPath<Avatar>(path);
    if(saved){EditorUtility.CopySerialized(avatar,saved);UnityEngine.Object.DestroyImmediate(avatar);avatar=saved;}else AssetDatabase.CreateAsset(avatar,path);
    // Keep the actual rest surface and UVs unchanged while changing the bind weights.
    var verts=mesh.vertices;var normals=mesh.normals;
    var matrices=bones.Select((b,i)=>b.localToWorldMatrix*bind[i]).ToArray();
    float max=0;
    foreach(int i in Enumerable.Range(0,verts.Length)){
     var w=weights[i];var mix=new Matrix4x4();
     for(int k=0;k<16;k++)mix[k]=matrices[w.boneIndex0][k]*w.weight0+matrices[w.boneIndex1][k]*w.weight1+matrices[w.boneIndex2][k]*w.weight2+matrices[w.boneIndex3][k]*w.weight3;
     if(Mathf.Abs(mix.determinant)<1e-12f)continue;
     var corrected=mix.inverse.MultiplyPoint3x4(pos[i]);max=Mathf.Max(max,Vector3.Distance(verts[i],corrected));verts[i]=corrected;
    }
    var copy=UnityEngine.Object.Instantiate(mesh);copy.name="Jason_Hands_Complete";copy.vertices=verts;copy.bindposes=bind.ToArray();copy.boneWeights=weights;copy.RecalculateBounds();
    var meshPath=Folder+"/Jason_Hands_Complete.asset";var oldMesh=AssetDatabase.LoadAssetAtPath<Mesh>(meshPath);
    if(oldMesh){EditorUtility.CopySerialized(copy,oldMesh);UnityEngine.Object.DestroyImmediate(copy);copy=oldMesh;}else AssetDatabase.CreateAsset(copy,meshPath);
    hand.bones=bones.ToArray();hand.sharedMesh=copy;
    animator.avatar=avatar;
    animator.Rebind();
    int mapped=0; foreach(HumanBodyBones id in Enum.GetValues(typeof(HumanBodyBones))){if(id==HumanBodyBones.LastBone)continue;if(id.ToString().Contains("Ring")||id.ToString().Contains("Little")){var t=animator.GetBoneTransform(id);if(t)mapped++;log.AppendLine(id+": "+(t?t.name:"MISSING"));}}
    if(mapped!=12)throw new Exception("Derived Avatar did not map all 12 new joints, prefab not overwritten.");
    // Rebind may reset some existing transforms. Restore the clean prefab's transform state before saving.
    var sourceTransforms=prefab.GetComponentsInChildren<Transform>(true).Where(t=>t.name.StartsWith("mixamorig:")).ToDictionary(t=>t.name);
    foreach(var t in go.GetComponentsInChildren<Transform>(true))if(sourceTransforms.TryGetValue(t.name,out var own)){t.localPosition=own.localPosition;t.localRotation=own.localRotation;t.localScale=own.localScale;}
    float restError=0;var after=JasonDeepPoseAudit.Bake(hand);for(int i=0;i<after.Length;i++)restError=Mathf.Max(restError,Vector3.Distance(after[i],pos[i]));
    log.AppendLine($"Rest surface max world error {restError*1000:F3} mm; now {bones.Count} skin bones; valid complete avatar.");
    if(restError>.003f)throw new Exception("Rest hand changed >3mm; prefab not overwritten.");
    // Rigid metal watch stays on the forearm and no longer bends at the wrist.
    var watch=parts.First(r=>r.name=="HandWatch");RigidWatch(watch,log);
    PrefabUtility.SaveAsPrefabAsset(go,JasonDeepPoseAudit.Prefab);AssetDatabase.SaveAssets();
    log.AppendLine("Saved existing Jason_Casual_Final with full finger rig; prior avatar and mesh assets unchanged.");
   }finally{EditorSceneManager.ClosePreviewScene(scene);}
   // Post repair sample each animation and compare the newly mapped fingers.
   var final=AssetDatabase.LoadAssetAtPath<GameObject>(JasonDeepPoseAudit.Prefab);
   var component=final.GetComponent<JasonAnimationPreview>();
   for(int i=0;i<4;i++){
    using(var studio=new CharacterStudio(final)){
     var a=studio.Model.GetComponent<Animator>();a.runtimeAnimatorController=null;
     var clip=component.Clip(i);var g=PlayableGraph.Create("Finger test");g.SetTimeUpdateMode(DirectorUpdateMode.Manual);
     try{
      var p=AnimationClipPlayable.Create(g,clip);AnimationPlayableOutput.Create(g,"pose",a).SetSourcePlayable(p);g.Play();p.SetTime(0);g.Evaluate(0);
      var ring=a.GetBoneTransform(HumanBodyBones.LeftRingIntermediate);var little=a.GetBoneTransform(HumanBodyBones.LeftLittleIntermediate);
      var rb=ring.localRotation;var lb=little.localRotation;float rr=0,lr=0;
      for(int k=1;k<=12;k++){p.SetTime(clip.length*k/12f);g.Evaluate(0);rr=Mathf.Max(rr,Quaternion.Angle(rb,ring.localRotation));lr=Mathf.Max(lr,Quaternion.Angle(lb,little.localRotation));}
      log.AppendLine($"{clip.name}: ring variation {rr:F2} deg, little {lr:F2} deg");
      p.SetTime(clip.length*.35f);g.Evaluate(0);
      var hand=studio.Model.GetComponentsInChildren<SkinnedMeshRenderer>(true).First(r=>r.name=="Hands");
      foreach(var r in studio.Model.GetComponentsInChildren<SkinnedMeshRenderer>(true))r.gameObject.SetActive(r==hand);
      hand.updateWhenOffscreen=true;var v=JasonDeepPoseAudit.Bake(hand);var h=a.GetBoneTransform(HumanBodyBones.LeftHand);var near=v.Where(x=>Vector3.Distance(x,h.position)<.30f).ToArray();var b=new Bounds(near[0],Vector3.zero);foreach(var x in near)b.Encapsulate(x);b.Expand(.035f);
      JasonDeepPoseAudit.Photo(studio,b,90,"repaired_hand_"+i,512);
     }finally{g.Destroy();}
    }
   }
  }catch(Exception ex){log.AppendLine(ex.ToString());}
  File.WriteAllText(Path.Combine(QA,"finger-repair-report.txt"),log.ToString());Debug.Log(log.ToString());
 }
 static BoneWeight Pack(Dictionary<int,float> values){var a=values.OrderByDescending(x=>x.Value).Take(4).ToArray();float sum=a.Sum(x=>x.Value);var b=new BoneWeight();for(int k=0;k<a.Length;k++){float w=a[k].Value/sum;int id=a[k].Key;if(k==0){b.boneIndex0=id;b.weight0=w;}if(k==1){b.boneIndex1=id;b.weight1=w;}if(k==2){b.boneIndex2=id;b.weight2=w;}if(k==3){b.boneIndex3=id;b.weight3=w;}}return b;}
 static void RigidWatch(SkinnedMeshRenderer r,StringBuilder log){
  var bones=r.bones;int i=Array.FindIndex(bones,b=>b.name.Contains("ForeArm"));if(i<0)return;
  var world=JasonDeepPoseAudit.Bake(r);var m=r.sharedMesh;var inv=(bones[i].localToWorldMatrix*m.bindposes[i]).inverse;
  var c=UnityEngine.Object.Instantiate(m);c.name="Jason_Watch_Rigid";c.vertices=world.Select(inv.MultiplyPoint3x4).ToArray();c.boneWeights=world.Select(v=>new BoneWeight{boneIndex0=i,weight0=1}).ToArray();c.RecalculateBounds();
  string path=Folder+"/Jason_Watch_Rigid.asset";var old=AssetDatabase.LoadAssetAtPath<Mesh>(path);if(old){EditorUtility.CopySerialized(c,old);UnityEngine.Object.DestroyImmediate(c);c=old;}else AssetDatabase.CreateAsset(c,path);r.sharedMesh=c;log.AppendLine("Watch rigidly bound to "+bones[i].name);
 }
}
}
