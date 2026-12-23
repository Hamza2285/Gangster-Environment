using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
namespace OpenworldCrime.EditorTools {
 public static class Female025HumanoidRig {
  const string Folder="Assets/_Project/Characters/Female025_Completed/025_AnimationRig";
  const string Jason="Assets/_Project/Characters/Jason/FinalFit/";
  static string QA=>Path.Combine(JasonDeepPoseAudit.QA,"Female025Rig");
  static readonly Dictionary<string,int> ids=new();
  static readonly List<Transform> bones=new();
  static readonly List<HumanBone> human=new();
  static readonly Dictionary<string,Vector3[]> fingers=new();
  [InitializeOnLoadMethod] static void Init(){EditorApplication.update+=Tick;}
  static void Tick(){if(!EditorApplication.isCompiling&&!EditorApplication.isUpdating&&!AnimationMode.InAnimationMode()&&File.Exists(Path.Combine(QA,"hem.request"))){File.Delete(Path.Combine(QA,"hem.request"));FixHem();return;}var req=Path.Combine(QA,"rig.request");if(EditorApplication.isCompiling||EditorApplication.isUpdating||AnimationMode.InAnimationMode()||!File.Exists(req))return;File.Delete(req);Run();}
  static Vector3 V(float x,float y,float z)=>new Vector3(x,y,z);
  static float S(float a,float b,float x){float t=Mathf.InverseLerp(a,b,x);return t*t*(3-2*t);}
  static Transform Add(Transform root,string name,string h,Transform parent,Vector3 p){
   var t=new GameObject("mixamorig:"+name).transform;t.SetParent(parent,false);t.position=root.TransformPoint(p);t.rotation=root.rotation;t.localScale=Vector3.one;
   ids[name]=bones.Count;bones.Add(t);if(h!=null)human.Add(new HumanBone{boneName=t.name,humanName=h,limit=new HumanLimit{useDefaultValues=true}});return t;
  }
  static Transform B(string name)=>bones[ids[name]];
  static void MakeBones(Transform r){
   ids.Clear();bones.Clear();human.Clear();fingers.Clear();
   var hips=Add(r,"Hips","Hips",r,V(0,1.035f,-.012f));
   var spine=Add(r,"Spine","Spine",hips,V(0,1.17f,-.035f));
   var chest=Add(r,"Spine1","Chest",spine,V(0,1.31f,-.051f));
   var upper=Add(r,"Spine2","UpperChest",chest,V(0,1.434f,-.056f));
   var neck=Add(r,"Neck","Neck",upper,V(0,1.545f,-.05f));
   var head=Add(r,"Head","Head",neck,V(0,1.625f,-.031f));Add(r,"HeadTop_End",null,head,V(0,1.81f,-.025f));
   foreach(var side in new[]{"Left","Right"}){
    float s=side=="Left"?-1:1;Vector3 P(float x,float y,float z)=>V(s*x,y,z);
    var shoulder=Add(r,side+"Shoulder",side+"Shoulder",upper,P(.065f,1.485f,-.067f));
    var arm=Add(r,side+"Arm",side+"UpperArm",shoulder,P(.151f,1.48f,-.076f));
    var elbow=Add(r,side+"ForeArm",side+"LowerArm",arm,P(.304f,1.294f,-.092f));
    var wrist=Add(r,side+"Hand",side+"Hand",elbow,P(.461f,1.143f,.001f));
    var definitions=new (string key,string label,Vector3[] points)[]{
     ("Thumb","Thumb",new[]{P(.478f,1.115f,.065f),P(.493f,1.089f,.093f),P(.507f,1.068f,.112f),P(.516f,1.059f,.116f)}),
     ("Index","Index",new[]{P(.503f,1.074f,.071f),P(.521f,1.036f,.080f),P(.534f,1.008f,.086f),P(.539f,.989f,.088f)}),
     ("Middle","Middle",new[]{P(.506f,1.073f,.047f),P(.526f,1.032f,.055f),P(.539f,1.0f,.064f),P(.542f,.979f,.068f)}),
     ("Ring","Ring",new[]{P(.501f,1.071f,.025f),P(.523f,1.029f,.030f),P(.537f,1.001f,.037f),P(.542f,.98f,.04f)}),
     ("Pinky","Little",new[]{P(.492f,1.076f,.005f),P(.510f,1.043f,.004f),P(.524f,1.014f,.007f),P(.529f,.99f,.011f)})};
    foreach(var d in definitions){var prev=wrist;fingers[side+d.key]=d.points;for(int j=0;j<3;j++)prev=Add(r,side+"Hand"+d.key+(j+1),side+" "+d.label+" "+new[]{"Proximal","Intermediate","Distal"}[j],prev,d.points[j]);}
    var leg=Add(r,side+"UpLeg",side+"UpperLeg",hips,P(.089f,1.017f,-.025f));
    var knee=Add(r,side+"Leg",side+"LowerLeg",leg,P(.128f,.565f,-.018f));
    var foot=Add(r,side+"Foot",side+"Foot",knee,P(.160f,.131f,-.054f));
    var toe=Add(r,side+"ToeBase",side+"Toes",foot,P(.168f,.045f,.105f));Add(r,side+"Toe_End",null,toe,P(.17f,.03f,.163f));
   }
  }
  static void Aim(Transform joint,Transform child,Vector3 target){joint.rotation=Quaternion.FromToRotation(child.position-joint.position,target)*joint.rotation;}
  static Avatar BuildAvatar(GameObject g,StringBuilder log){
   var rest=bones.Select(t=>(t.localPosition,t.localRotation,t.localScale)).ToArray();
   foreach(var side in new[]{"Left","Right"}){
    float s=side=="Left"?-1:1;var horizontal=g.transform.right*s;
    Aim(B(side+"Arm"),B(side+"ForeArm"),horizontal);Aim(B(side+"ForeArm"),B(side+"Hand"),horizontal);
    Aim(B(side+"Hand"),B(side+"HandMiddle1"),horizontal);
    Aim(B(side+"UpLeg"),B(side+"Leg"),-g.transform.up);Aim(B(side+"Leg"),B(side+"Foot"),-g.transform.up);
    // Align feet forward in the avatar calibration pose while keeping the geometry's A-pose bind matrices.
    Aim(B(side+"Foot"),B(side+"ToeBase"),g.transform.TransformDirection(V(0,-.48f,1)));
   }
   var skeleton=new[]{g.transform}.Concat(bones).Select(t=>new SkeletonBone{name=t.name,position=t.localPosition,rotation=t.localRotation,scale=t.localScale}).ToArray();
   var desc=new HumanDescription{human=human.ToArray(),skeleton=skeleton,upperArmTwist=.5f,lowerArmTwist=.5f,upperLegTwist=.5f,lowerLegTwist=.5f,armStretch=.05f,legStretch=.05f,feetSpacing=0f,hasTranslationDoF=false};
   var avatar=AvatarBuilder.BuildHumanAvatar(g,desc);
   for(int i=0;i<bones.Count;i++){bones[i].localPosition=rest[i].localPosition;bones[i].localRotation=rest[i].localRotation;bones[i].localScale=rest[i].localScale;}
   log.AppendLine("Avatar valid="+(avatar&&avatar.isValid)+" human="+(avatar&&avatar.isHuman)+" human bones="+human.Count);
   if(!avatar||!avatar.isValid||!avatar.isHuman)throw new Exception("Humanoid avatar invalid. Original scene character has not been changed.");
   return avatar;
  }
  static BoneWeight W(Dictionary<int,float> d){var a=d.Where(k=>k.Value>1e-5f).OrderByDescending(k=>k.Value).Take(4).ToList();if(a.Count==0)a.Add(new KeyValuePair<int,float>(ids["Hips"],1));float sum=a.Sum(k=>k.Value);while(a.Count<4)a.Add(new KeyValuePair<int,float>(0,0));return new BoneWeight{boneIndex0=a[0].Key,boneIndex1=a[1].Key,boneIndex2=a[2].Key,boneIndex3=a[3].Key,weight0=a[0].Value/sum,weight1=a[1].Value/sum,weight2=a[2].Value/sum,weight3=a[3].Value/sum};}
  static float Seg(Vector3 p,Vector3 a,Vector3 b,out float t){t=Mathf.Clamp01(Vector3.Dot(p-a,b-a)/Mathf.Max(1e-8f,(b-a).sqrMagnitude));return Vector3.Distance(p,Vector3.Lerp(a,b,t));}
  static BoneWeight Weights(Vector3 p,string name){
   var d=new Dictionary<int,float>();void Put(string n,float w){if(w<=0)return;int i=ids[n];d[i]=d.TryGetValue(i,out var old)?old+w:w;}
   string side=p.x<0?"Left":"Right";float x=Mathf.Abs(p.x),y=p.y;
   bool head=name.StartsWith("Hair")||name=="Hat"||name.StartsWith("Eyes")||name=="Eyelash"||name=="Teeth"||name=="Accessories_1"||name=="Accessories_5"||name=="Accessories_6"||name=="HoodWC_Up"||name=="HoodFur_Up";
   if(head){Put("Head",1);return W(d);}
   if(name=="Head"){float h=S(1.59f,1.635f,y);Put("Head",h);Put("Neck",1-h);return W(d);}
   if(name.StartsWith("Hand_")){
    float f=S(1.138f,1.165f,y);Put(side+"ForeArm",f);float palm=1-f;
    string best=null;float min=100,tBest=0;int seg=0;
    foreach(var kv in fingers.Where(k=>k.Key.StartsWith(side)))for(int j=0;j<3;j++){float q=Seg(p,kv.Value[j],kv.Value[j+1],out float t);if(q<min){min=q;best=kv.Key;seg=j;tBest=t;}}
    if(best!=null){var ff=fingers[best];var direction=(ff[1]-ff[0]).normalized;float progression=Vector3.Dot(p-ff[0],direction);float amount=S(-.012f,.014f,progression)*(1-S(.012f,.026f,min));if(seg>0)amount=Mathf.Max(amount,1-S(.012f,.027f,min));Put(side+"Hand",palm*(1-amount));float next=seg<2?S(.65f,1,tBest):0;Put(side+"Hand"+best.Substring(side.Length)+(seg+1),palm*amount*(1-next));if(next>0)Put(side+"Hand"+best.Substring(side.Length)+(seg+2),palm*amount*next);}
    else Put(side+"Hand",palm);return W(d);
   }
   if(y<1.10f&&(name.StartsWith("BotBody")||name=="BoxPant"||name=="Jean"||name=="JeanShort"||name.StartsWith("Boot"))){
    float hip=S(.91f,1.08f,y);float knee=S(.50f,.63f,y);float ankle=S(.085f,.195f,y);float toe=S(.065f,.14f,p.z)*(1-S(.075f,.145f,y));
    Put("Hips",hip);float l=1-hip;Put(side+"UpLeg",l*knee);Put(side+"Leg",l*(1-knee)*ankle);Put(side+"Foot",l*(1-knee)*(1-ankle)*(1-toe));Put(side+"ToeBase",l*(1-knee)*(1-ankle)*toe);return W(d);
   }
   float boundary=Mathf.Lerp(.355f,.146f,S(1.13f,1.49f,y));float arm=S(boundary-.017f,boundary+.065f,x)*(1-S(1.54f,1.66f,y));if(name.StartsWith("Hood")||name.StartsWith("JC_Hood")||name.StartsWith("Accessories")||name=="ShirtB_Cloth"||name=="BPA_L")arm=0;
   // Sleeve/torso separation is computed from the same body-space weights for all costumes.
   float fore=S(.255f,.355f,x);float hand=S(.438f,.473f,x)*(1-S(1.12f,1.18f,y));
   Put(side+"Arm",arm*(1-fore));Put(side+"ForeArm",arm*fore*(1-hand));Put(side+"Hand",arm*fore*hand);
   float torso=1-arm;float neck=S(1.51f,1.61f,y);float clav=S(.07f,.15f,x)*S(1.41f,1.51f,y)*(1-neck)*.42f;
   Put(side+"Shoulder",torso*clav);torso*=1-clav;Put("Neck",torso*neck);torso*=1-neck;
   float t0=S(1.02f,1.19f,y),t1=S(1.19f,1.35f,y),t2=S(1.35f,1.49f,y);
   Put("Hips",torso*(1-t0));Put("Spine",torso*t0*(1-t1));Put("Spine1",torso*t0*t1*(1-t2));Put("Spine2",torso*t0*t1*t2);return W(d);
  }
  static void Configure(GameObject obj,Avatar avatar,RuntimeAnimatorController controller){
   var a=obj.GetComponent<Animator>();if(!a)a=obj.AddComponent<Animator>();a.avatar=avatar;a.runtimeAnimatorController=controller;a.applyRootMotion=false;a.cullingMode=AnimatorCullingMode.AlwaysAnimate;
   var p=obj.GetComponent<Female025AnimationPreview>();if(!p)p=obj.AddComponent<Female025AnimationPreview>();
   p.idle=AssetDatabase.LoadAssetAtPath<AnimationClip>(Jason+"Jason_Idle.anim");p.walk=AssetDatabase.LoadAssetAtPath<AnimationClip>(Jason+"Jason_Walk_InPlace.anim");p.run=AssetDatabase.LoadAssetAtPath<AnimationClip>(Jason+"Jason_Run_InPlace.anim");p.dance=AssetDatabase.LoadAssetAtPath<AnimationClip>(Jason+"Jason_Dance_Groove.anim");p.tPose=AssetDatabase.LoadAssetAtPath<AnimationClip>(Jason+"Jason_TPose_Check.anim");
  }
  static void AddSkin(GameObject obj,Mesh mesh,MeshRenderer original,MeshFilter filter,Transform[] bs,Transform hip,bool undo){
   var mats=original.sharedMaterials;var cast=original.shadowCastingMode;var receive=original.receiveShadows;
   if(undo){Undo.DestroyObjectImmediate(original);Undo.DestroyObjectImmediate(filter);}else{UnityEngine.Object.DestroyImmediate(original);UnityEngine.Object.DestroyImmediate(filter);}
   var r=undo?Undo.AddComponent<SkinnedMeshRenderer>(obj):obj.AddComponent<SkinnedMeshRenderer>();r.sharedMesh=mesh;r.sharedMaterials=mats;r.bones=bs;r.rootBone=hip;r.shadowCastingMode=cast;r.receiveShadows=receive;r.updateWhenOffscreen=true;r.quality=SkinQuality.Bone4;r.localBounds=mesh.bounds; 
  }
  static void FixHem(){
   var log=new StringBuilder();
   try{
    var root=Resources.FindObjectsOfTypeAll<GameObject>().Single(g=>g.name=="025 (1)"&&g.scene.IsValid()&&g.scene.isLoaded&&!EditorUtility.IsPersistent(g));
    var parts=root.GetComponentsInChildren<SkinnedMeshRenderer>(true);
    bones.Clear();ids.Clear();foreach(var b in parts[0].bones){ids[b.name.Substring("mixamorig:".Length)]=bones.Count;bones.Add(b);}
    string backup=Path.Combine(QA,"PreHemWeights");Directory.CreateDirectory(backup);
    int count=0;float oldInfluence=0,newInfluence=0;
    foreach(var r in parts){
     var name=r.name;if(name.StartsWith("Hand_")||name.StartsWith("Hair")||name=="Head"||name.StartsWith("Eyes")||name=="Eyelash"||name=="Hat"||name=="Teeth"||name.StartsWith("Boot")||name.StartsWith("BotBody")||name=="Jean"||name=="JeanShort"||name=="BoxPant")continue;
     var m=r.sharedMesh;var path=AssetDatabase.GetAssetPath(m);if(!path.StartsWith(Folder+"/Meshes/"))continue;
     File.Copy(path,Path.Combine(backup,Path.GetFileName(path)),true);
     var verts=m.vertices;var w=m.boneWeights;for(int i=0;i<verts.Length;i++){
      var v=root.transform.InverseTransformPoint(r.transform.TransformPoint(verts[i]));var nw=Weights(v,name);
      if(v.y<1.18f&&Mathf.Abs(v.x)<.27f){foreach(string n in new[]{"LeftArm","RightArm","LeftForeArm","RightForeArm","LeftHand","RightHand"}){oldInfluence+=JasonDeepPoseAudit.Weight(w[i],ids[n]);newInfluence+=JasonDeepPoseAudit.Weight(nw,ids[n]);}}
      w[i]=nw;
     }
     m.boneWeights=w;EditorUtility.SetDirty(m);count++;
    }
    AssetDatabase.SaveAssets();SceneView.RepaintAll();log.AppendLine($"Reweighted {count} upper garment/accessory mesh assets; lower torso arm influence {oldInfluence:F3} -> {newInfluence:F3}; geometry and UV unchanged. PASS");
   }catch(Exception e){log.AppendLine(e.ToString());}
   File.WriteAllText(Path.Combine(QA,"hem_result.txt"),log.ToString());
  }
  static void Run(){
   var log=new StringBuilder();Scene scene=default;
   try{
    var target=Resources.FindObjectsOfTypeAll<GameObject>().SingleOrDefault(o=>o.name=="025 (1)"&&o.scene.IsValid()&&o.scene.isLoaded&&!EditorUtility.IsPersistent(o));if(!target)throw new Exception("025 (1) exact scene root not found");
    if(target.GetComponent<Animator>()||target.GetComponentsInChildren<SkinnedMeshRenderer>(true).Length>0)throw new Exception("Target already has rig; stopped to avoid replacing it");
    if(!AssetDatabase.IsValidFolder(Folder))AssetDatabase.CreateFolder("Assets/_Project/Characters/Female025_Completed","025_AnimationRig");if(!AssetDatabase.IsValidFolder(Folder+"/Meshes"))AssetDatabase.CreateFolder(Folder,"Meshes");
    scene=EditorSceneManager.NewPreviewScene();var go=UnityEngine.Object.Instantiate(target);go.name=target.name;SceneManager.MoveGameObjectToScene(go,scene);go.transform.SetPositionAndRotation(Vector3.zero,Quaternion.identity);go.transform.localScale=Vector3.one;
    var meshFilters=go.GetComponentsInChildren<MeshFilter>(true);MakeBones(go.transform);var allBones=bones.ToArray();
    var map=new Dictionary<string,Mesh>();int count=0,vertices=0;float uvError=0,weightError=0,restError=0;
    foreach(var mf in meshFilters){
     var mr=mf.GetComponent<MeshRenderer>();if(!mr||!mf.sharedMesh)continue;var original=mf.sharedMesh;var mesh=UnityEngine.Object.Instantiate(original);mesh.name="025_"+mf.name+"_Skinned";
     var verts=original.vertices;var local=verts.Select(v=>go.transform.InverseTransformPoint(mf.transform.TransformPoint(v))).ToArray();
     mesh.bindposes=allBones.Select(b=>b.worldToLocalMatrix*mf.transform.localToWorldMatrix).ToArray();mesh.boneWeights=local.Select(v=>Weights(v,mf.name)).ToArray();
     var uv=original.uv;var uv2=mesh.uv;if(uv.Length!=uv2.Length)throw new Exception("UV count changed");for(int i=0;i<uv.Length;i++)uvError=Mathf.Max(uvError,Vector2.Distance(uv[i],uv2[i]));foreach(var w in mesh.boneWeights)weightError=Mathf.Max(weightError,Mathf.Abs(w.weight0+w.weight1+w.weight2+w.weight3-1));
     var path=Folder+"/Meshes/"+mesh.name+".asset";var existing=AssetDatabase.LoadAssetAtPath<Mesh>(path);if(existing){EditorUtility.CopySerialized(mesh,existing);UnityEngine.Object.DestroyImmediate(mesh);mesh=existing;}else AssetDatabase.CreateAsset(mesh,path);map[mf.name]=mesh;
     var part=mf.gameObject;AddSkin(part,mesh,mr,mf,allBones,B("Hips"),false);var sk=part.GetComponent<SkinnedMeshRenderer>();var weights=mesh.boneWeights;var bind=mesh.bindposes;for(int i=0;i<local.Length;i++){var w=weights[i];Vector3 predicted=Vector3.zero;void Acc(int j,float q){if(q>0)predicted+=(allBones[j].localToWorldMatrix*bind[j]).MultiplyPoint3x4(verts[i])*q;}Acc(w.boneIndex0,w.weight0);Acc(w.boneIndex1,w.weight1);Acc(w.boneIndex2,w.weight2);Acc(w.boneIndex3,w.weight3);restError=Mathf.Max(restError,Vector3.Distance(predicted,local[i]));}count++;vertices+=verts.Length;
    }
    log.AppendLine($"Skinned {count} mesh parts, {vertices} vertices; UV error {uvError}; weight normalization {weightError}; rest-position error {restError}");
    if(uvError>.00001f||weightError>.0001f||restError>.003f)throw new Exception("Mesh validation failure");
    var avatar=BuildAvatar(go,log);avatar.name="Female025_Mixamo_Humanoid_Avatar";var avatarPath=Folder+"/Female025_Mixamo_Humanoid_Avatar.asset";var savedAvatar=AssetDatabase.LoadAssetAtPath<Avatar>(avatarPath);if(savedAvatar){EditorUtility.CopySerialized(avatar,savedAvatar);UnityEngine.Object.DestroyImmediate(avatar);avatar=savedAvatar;}else AssetDatabase.CreateAsset(avatar,avatarPath);
    var controller=AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(Jason+"Jason_AnimationPreview.controller");Configure(go,avatar,controller);
    var a=go.GetComponent<Animator>();var savedRest=allBones.Select(t=>(t.localPosition,t.localRotation,t.localScale)).ToArray();a.Rebind();int mapped=0;foreach(HumanBodyBones h in Enum.GetValues(typeof(HumanBodyBones)))if(h!=HumanBodyBones.LastBone&&a.GetBoneTransform(h))mapped++;
    log.AppendLine("Animator mapped bones: "+mapped);if(mapped<50)throw new Exception("Humanoid joint mapping incomplete");
    for(int i=0;i<allBones.Length;i++){allBones[i].localPosition=savedRest[i].localPosition;allBones[i].localRotation=savedRest[i].localRotation;allBones[i].localScale=savedRest[i].localScale;}
    var cb=go.GetComponent<Female025AnimationPreview>();
    foreach(var clip in new[]{cb.idle,cb.walk,cb.run,cb.dance,cb.tPose}){if(!clip||!clip.isHumanMotion)throw new Exception("Missing/non-humanoid clip");log.AppendLine("Humanoid clip "+clip.name+" "+clip.length+"s");}
    // Keep all original garment objects and visibility settings. Save separate prefab, without touching source FBX.
    var prefab=PrefabUtility.SaveAsPrefabAsset(go,Folder+"/025_AnimationRig.prefab");if(!prefab)throw new Exception("Prefab save failed");AssetDatabase.SaveAssets();
    // Apply the verified skeleton and skinned meshes to the exact existing scene object while retaining its transform and child object identities.
    Undo.IncrementCurrentGroup();Undo.SetCurrentGroupName("Rig 025 (1)");int group=Undo.GetCurrentGroup();
    var originalScale=target.transform.lossyScale;var rootBone=UnityEngine.Object.Instantiate(B("Hips").gameObject,target.transform,false);rootBone.name=B("Hips").name;Undo.RegisterCreatedObjectUndo(rootBone,"Add Mixamo skeleton");
    var liveBones=allBones.Select(b=>rootBone.GetComponentsInChildren<Transform>(true).Single(t=>t.name==b.name)).ToArray();
    foreach(var mf in target.GetComponentsInChildren<MeshFilter>(true)){var mr=mf.GetComponent<MeshRenderer>();if(!mr||!map.TryGetValue(mf.name,out var mesh))continue;AddSkin(mf.gameObject,mesh,mr,mf,liveBones,rootBone.transform,true);}
    var liveAnimator=Undo.AddComponent<Animator>(target);var livePreview=Undo.AddComponent<Female025AnimationPreview>(target);Configure(target,avatar,controller);EditorUtility.SetDirty(liveAnimator);EditorUtility.SetDirty(livePreview);EditorSceneManager.MarkSceneDirty(target.scene);Undo.CollapseUndoOperations(group);
    Selection.activeGameObject=target;SceneView.RepaintAll();log.AppendLine("Applied to existing 025 (1); source FBX and other characters untouched; prefab saved "+AssetDatabase.GetAssetPath(prefab));log.AppendLine("PASS");
   }catch(Exception e){log.AppendLine(e.ToString());}finally{if(scene.IsValid())EditorSceneManager.ClosePreviewScene(scene);File.WriteAllText(Path.Combine(QA,"rig_result.txt"),log.ToString());}
  }
 }
}



