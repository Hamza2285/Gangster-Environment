using System;
using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Text;
using UnityEngine.Animations;
using UnityEngine.Playables;
namespace OpenworldCrime.EditorTools{
public static class JasonSeamRepair{
 const string Base="Assets/_Project/Characters/Jason/FitTest";
 const string Output="Assets/_Project/Characters/Jason/FinalFit";
 static string QA=>Path.Combine(Directory.GetParent(Application.dataPath).FullName,"JasonQA");
 [InitializeOnLoadMethod]static void Init(){EditorApplication.delayCall+=()=>{var f=Path.Combine(QA,"repair-seams.request");if(File.Exists(f)){File.Delete(f);Run();}};}
 [MenuItem("Tools/OpenworldCrime/Characters/Repair Jason Modular Seams")]
 public static void Run(){
 var report=new StringBuilder();
 try{
  var source=AssetDatabase.LoadAssetAtPath<GameObject>(Base+"/Jason_Casual_FitTest.prefab");
  var avatar=AssetDatabase.LoadAllAssetsAtPath(JasonModelSetup.ModelPath).OfType<Avatar>().First(a=>a.isValid&&a.isHuman);
  var clip=AssetDatabase.LoadAllAssetsAtPath("Assets/Animation/idle.fbx").OfType<AnimationClip>().First(a=>a.isHumanMotion&&!a.name.StartsWith("__"));
  JasonModelSetup.EnsureFolder(Output);
  var scene=EditorSceneManager.NewPreviewScene();
  GameObject final;
  try{
   var instance=(GameObject)PrefabUtility.InstantiatePrefab(source,scene);
   var parts=instance.GetComponentsInChildren<SkinnedMeshRenderer>(true).ToDictionary(r=>r.name);
   var initial=parts.Values.Where(r=>r.gameObject.activeSelf).Select(r=>r.name).ToHashSet();
   foreach(var r in parts.Values){r.gameObject.SetActive(true);r.updateWhenOffscreen=true;}
   var refs=new[]{"Head_1","Hands","Feet","BotBody"}.Where(parts.ContainsKey).ToDictionary(n=>n,n=>new Skin(parts[n]));
   foreach(var r in parts.Values.Where(r=>r.name.StartsWith("TopBody")||r.name=="BotBody")){
    var edit=new Skin(r);int count=0;float max=0;
    foreach(var reference in refs.Where(p=>p.Key!=r.name&&(r.name!="BotBody"||p.Key=="Feet")).Select(p=>p.Value)){
     foreach(var targetLoop in edit.Loops){
      var center=Center(targetLoop);var match=reference.Loops.FirstOrDefault(l=>l.Count==targetLoop.Count&&Vector3.Distance(Center(l),center)<.012f);
      if(match==null)continue;
      var matchPoints=targetLoop.Select(p=>match.OrderBy(v=>(v-p).sqrMagnitude).First()).ToArray();
      if(matchPoints.Distinct().Count()!=targetLoop.Count||targetLoop.Select((v,i)=>Vector3.Distance(v,matchPoints[i])).Max()>.015f)continue;
      bool canMap=true;
      var mappings=new List<(int,int,BoneWeight)>();
      for(int k=0;k<targetLoop.Count;k++){
       var src=reference.Nearest(matchPoints[k]);
       if(!TryMap(reference,edit,reference.Weights[src],out var bw)){canMap=false;break;}
       foreach(int i in edit.Matching(targetLoop[k]))mappings.Add((i,src,bw));
      }
      if(!canMap){report.AppendLine($"{r.name} -> {reference.Renderer.name}: missing bone mapping, preserved");continue;}
      foreach(var (i,j,w) in mappings){
       var desired=reference.World[j];max=Mathf.Max(max,Vector3.Distance(edit.World[i],desired));
       edit.Weights[i]=w;
       Matrix4x4 sm=edit.Matrix(w);
       if(Mathf.Abs(sm.determinant)<1e-10f)continue;
       edit.V[i]=sm.inverse.MultiplyPoint3x4(desired);
       edit.N[i]=sm.inverse.MultiplyVector(reference.WorldNormals[j]).normalized;
       count++;
      }
      report.AppendLine($"{r.name} {reference.Renderer.name}: matched {targetLoop.Count} seam points");
     }
    }
    if(count>0){edit.Save(Output+"/"+r.name+"_Seam.asset");report.AppendLine($"  edited {count} vertices; maximum rest displacement {max*1000:F2} mm");}
   }
   // Reduce shirt-bottom/pants intersections in the waist overlap. The same original UV topology,
   // skin weights and bind matrices remain; only exterior garment vertices are displaced.
   var jeans=parts["Pant"];var pants=new Skin(jeans);
   foreach(var n in JasonWardrobeDesigns.All().Where(g=>g.category=="tops").SelectMany(g=>g.meshes).Distinct()){
    if(!parts.TryGetValue(n,out var r)||!r.sharedMesh)continue;
    var shirt=new Skin(r);int count=0;float max=0;
    var delta=new float[shirt.V.Length];
    for(int i=0;i<shirt.V.Length;i++){
     Vector3 p=shirt.World[i],normal=shirt.WorldNormals[i];
     if(p.y<1.04f||p.y>1.27f||Mathf.Abs(p.x)>.27f)continue;
     var outward=new Vector3(p.x,0,p.z-.015f).normalized;
     if(Vector3.Dot(normal,outward)<.55f)continue;
     if(RayGap(p,normal,pants,out float d)&&d>-.003f&&d<.020f)delta[i]=Mathf.Clamp(d+.003f,0,.018f);
    }
    // Keep colocated UV seam duplicates together; use larger clearance for all copies.
    var groups=Enumerable.Range(0,shirt.V.Length).GroupBy(i=>Vector3Int.RoundToInt(shirt.World[i]*100000f));
    foreach(var group in groups){
     float amount=group.Max(i=>delta[i]);if(amount<.0008f)continue;
     Vector3 normal=group.Aggregate(Vector3.zero,(sum,i)=>sum+shirt.WorldNormals[i]).normalized;
     foreach(int i in group){var sm=shirt.Matrix(shirt.Weights[i]);shirt.V[i]+=sm.inverse.MultiplyVector(normal*amount);count++;}max=Mathf.Max(max,amount);
    }
    if(count>0){shirt.Save(Output+"/"+r.name+"_Waist.asset");report.AppendLine($"{n}: waist clearance {count} vertices, max {max*1000:F2} mm");}
   }
   foreach(var r in parts.Values){r.updateWhenOffscreen=false;r.gameObject.SetActive(initial.Contains(r.name));}
   var animator=instance.GetComponent<Animator>()??instance.AddComponent<Animator>();animator.avatar=avatar;animator.runtimeAnimatorController=AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(Base+"/Jason_IdlePreview.controller");animator.applyRootMotion=false;animator.cullingMode=AnimatorCullingMode.AlwaysAnimate;
   final=PrefabUtility.SaveAsPrefabAsset(instance,Output+"/Jason_Casual_Final.prefab");
   AssetDatabase.SaveAssets();
  }finally{EditorSceneManager.ClosePreviewScene(scene);}
  // Verified pose render in separate scene, never render rest and idle in the same skinning cache frame.
  using(var studio=new CharacterStudio(final)){
   var view=new Bounds(new Vector3(0,1.02f,0),new Vector3(1.65f,2.15f,.65f));
   Photo(studio,view,0,"final_rest_front");Photo(studio,view,90,"final_rest_side");
  }
  using(var studio=new CharacterStudio(final)){
   var model=studio.Model;var animator=model.GetComponent<Animator>();animator.runtimeAnimatorController=null;
   var graph=PlayableGraph.Create("Jason final idle");graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
   try{
    var anim=AnimationClipPlayable.Create(graph,clip);AnimationPlayableOutput.Create(graph,"Idle",animator).SetSourcePlayable(anim);graph.Play();anim.SetTime(0);graph.Evaluate(0);
    var rs=model.GetComponentsInChildren<SkinnedMeshRenderer>(true);foreach(var r in rs)r.updateWhenOffscreen=true;
    var view=new Bounds(new Vector3(0,1.02f,0),new Vector3(1.4f,2.15f,.65f));
    Photo(studio,view,0,"final_idle_front");Photo(studio,view,90,"final_idle_side");
    Photo(studio,new Bounds(new Vector3(0,1.8f,0),new Vector3(.5f,.55f,.48f)),0,"final_face");
    var initial=rs.Where(r=>r.gameObject.activeSelf).Select(r=>r.name).ToArray();
    var tops=JasonWardrobeDesigns.All().Where(g=>g.category=="tops").ToArray();
    var core=initial.Where(n=>!tops.Any(g=>g.meshes.Contains(n)||g.skin.Contains(n))).ToArray();
    int k=0;
    foreach(var g in tops){studio.Show(core.Concat(g.meshes).Concat(g.skin).Distinct().ToArray());anim.SetTime(0);graph.Evaluate(0);Photo(studio,view,0,"final_top_"+(k++).ToString("D2")+"_"+g.meshes[0]);}
   }finally{graph.Destroy();}
  }
  report.AppendLine("Saved one rigged final prefab with wardrobe hierarchy and Mixamo idle controller.");
 }catch(Exception e){report.AppendLine(e.ToString());}
 File.WriteAllText(Path.Combine(QA,"seam-repair-report.txt"),report.ToString());Debug.Log(report.ToString());
 }
 static void Photo(CharacterStudio studio,Bounds b,float yaw,string name){var t=studio.Photograph(b,yaw,768);File.WriteAllBytes(Path.Combine(QA,name+".png"),t.EncodeToPNG());UnityEngine.Object.DestroyImmediate(t);}
 static Vector3 Center(List<Vector3> points)=>points.Aggregate(Vector3.zero,(s,p)=>s+p)/points.Count;
 static bool TryMap(Skin from,Skin to,BoneWeight w,out BoneWeight result){
  result=w;
  int Id(int i,float a)=>a<1e-6f?0:Array.IndexOf(to.BoneNames,from.BoneNames[i]);
  result.boneIndex0=Id(w.boneIndex0,w.weight0);result.boneIndex1=Id(w.boneIndex1,w.weight1);result.boneIndex2=Id(w.boneIndex2,w.weight2);result.boneIndex3=Id(w.boneIndex3,w.weight3);
  return result.boneIndex0>=0&&result.boneIndex1>=0&&result.boneIndex2>=0&&result.boneIndex3>=0;
 }
 static bool RayGap(Vector3 p,Vector3 n,Skin surf,out float gap){
  gap=.024f;bool any=false;
  var tri=surf.Tri;var v=surf.World;var normals=surf.WorldNormals;
  for(int t=0;t<tri.Length;t+=3){
   int a=tri[t],b=tri[t+1],c=tri[t+2];var x=v[a];var e1=v[b]-x;var e2=v[c]-x;
   if((p-x).sqrMagnitude>.035f*.035f&&(p-v[b]).sqrMagnitude>.035f*.035f&&(p-v[c]).sqrMagnitude>.035f*.035f)continue;
   var h=Vector3.Cross(n,e2);float det=Vector3.Dot(e1,h);if(Mathf.Abs(det)<1e-8f)continue;
   var s=p-x;float u=Vector3.Dot(s,h)/det;var q=Vector3.Cross(s,e1);float w=Vector3.Dot(n,q)/det;
   if(u<0||w<0||u+w>1)continue;if(Vector3.Dot(n,(normals[a]*(1-u-w)+normals[b]*u+normals[c]*w).normalized)<.65f)continue;
   float d=Vector3.Dot(e2,q)/det;if(Mathf.Abs(d)>=Mathf.Abs(gap))continue;gap=d;any=true;
  }return any;
 }
 sealed class Skin{
  public readonly SkinnedMeshRenderer Renderer;public readonly Mesh Mesh;
  public Vector3[] V,N,World,WorldNormals;public BoneWeight[] Weights;public int[] Tri;public string[] BoneNames;public List<List<Vector3>> Loops;
  readonly Matrix4x4[] mats;
  public Skin(SkinnedMeshRenderer r){
   Renderer=r;Mesh=r.sharedMesh;V=Mesh.vertices;N=Mesh.normals;Tri=Mesh.triangles;Weights=Mesh.boneWeights;BoneNames=r.bones.Select(b=>b.name).ToArray();
   var bps=Mesh.bindposes;mats=r.bones.Select((b,i)=>b.localToWorldMatrix*bps[i]).ToArray();
   var baked=new Mesh();r.BakeMesh(baked);World=baked.vertices.Select(r.transform.TransformPoint).ToArray();WorldNormals=baked.normals.Select(v=>r.transform.TransformDirection(v).normalized).ToArray();UnityEngine.Object.DestroyImmediate(baked);
   Loops=JasonSeamSurvey.Read(r);
  }
  public int Nearest(Vector3 p)=>Enumerable.Range(0,World.Length).OrderBy(i=>(World[i]-p).sqrMagnitude).First();
  public IEnumerable<int> Matching(Vector3 p)=>Enumerable.Range(0,World.Length).Where(i=>(World[i]-p).sqrMagnitude<.00013f*.00013f);
  public Matrix4x4 Matrix(BoneWeight w){
   var m=new Matrix4x4();
   for(int i=0;i<16;i++)m[i]=mats[w.boneIndex0][i]*w.weight0+mats[w.boneIndex1][i]*w.weight1+mats[w.boneIndex2][i]*w.weight2+mats[w.boneIndex3][i]*w.weight3;
   return m;
  }
  public void Save(string path){
   var copy=UnityEngine.Object.Instantiate(Mesh);copy.name=Renderer.name+"_Final";copy.vertices=V;copy.normals=N;copy.boneWeights=Weights;copy.RecalculateBounds();
   var existing=AssetDatabase.LoadAssetAtPath<Mesh>(path);if(existing){EditorUtility.CopySerialized(copy,existing);UnityEngine.Object.DestroyImmediate(copy);copy=existing;}else AssetDatabase.CreateAsset(copy,path);Renderer.sharedMesh=copy;
  }
 }
}
}
