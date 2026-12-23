using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEditor;
using UnityEngine.Animations;
using UnityEngine.Playables;
using UnityEngine.Rendering;
namespace OpenworldCrime.EditorTools {
 public static class JasonHShirtSmoothRepair {
  static string QA=>Path.Combine(JasonDeepPoseAudit.QA,"HShirtSmooth");
  const string PathMesh="Assets/_Project/Characters/Jason/FinalFit/Jason_HShirt_ClothFit.asset";
  [InitializeOnLoadMethod] static void Init(){EditorApplication.update+=Tick;}
  static void Tick(){if(!EditorApplication.isCompiling&&!EditorApplication.isUpdating&&File.Exists(Path.Combine(QA,"underarm.request"))){File.Delete(Path.Combine(QA,"underarm.request"));Underarm();return;}if(EditorApplication.isCompiling||EditorApplication.isUpdating||!File.Exists(Path.Combine(QA,"repair.request")))return;try{File.Delete(Path.Combine(QA,"repair.request"));}catch(IOException){return;}Run();}
  static float Smooth(float a,float b,float x){float t=Mathf.InverseLerp(a,b,x);return t*t*(3-2*t);}
  static float Region(Vector3 p){
   float x=Mathf.Abs(p.x);
   // Side torso, shoulder-to-sleeve transition and underarm, avoid collar, hem, placket and logo center.
   return Smooth(.075f,.17f,x)*(1-Smooth(.40f,.58f,x))*Smooth(1.06f,1.19f,p.y)*(1-Smooth(1.56f,1.69f,p.y));
  }
  static BoneWeight ToBone(float[] a){var ids=Enumerable.Range(0,a.Length).OrderByDescending(i=>a[i]).Take(4).ToArray();while(ids.Length<4)ids=ids.Concat(new[]{0}).ToArray();float sum=ids.Sum(i=>a[i]);if(sum<1e-8f)return new BoneWeight{boneIndex0=0,weight0=1};return new BoneWeight{boneIndex0=ids[0],boneIndex1=ids[1],boneIndex2=ids[2],boneIndex3=ids[3],weight0=a[ids[0]]/sum,weight1=a[ids[1]]/sum,weight2=a[ids[2]]/sum,weight3=a[ids[3]]/sum};}
  static float[] AsArray(BoneWeight b,int n){var a=new float[n];a[b.boneIndex0]+=b.weight0;a[b.boneIndex1]+=b.weight1;a[b.boneIndex2]+=b.weight2;a[b.boneIndex3]+=b.weight3;return a;}
  static Matrix4x4[] Mats(SkinnedMeshRenderer r,Mesh m)=>r.bones.Select((b,i)=>b.localToWorldMatrix*m.bindposes[i]).ToArray();
  static Matrix4x4 Skin(BoneWeight w,Matrix4x4[] a){var m=new Matrix4x4();for(int j=0;j<16;j++)m[j]=a[w.boneIndex0][j]*w.weight0+a[w.boneIndex1][j]*w.weight1+a[w.boneIndex2][j]*w.weight2+a[w.boneIndex3][j]*w.weight3;return m;}
  static (int,int) Edge(int a,int b)=>a<b?(a,b):(b,a);
  static void Photo(CharacterStudio studio,Animator animator,AnimationClip clip,float t,string tag,float yaw=0){
   var graph=PlayableGraph.Create("HShirt visual");graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
   try{var play=AnimationClipPlayable.Create(graph,clip);AnimationPlayableOutput.Create(graph,"pose",animator).SetSourcePlayable(play);graph.Play();play.SetTime(clip.length*t);graph.Evaluate(0);
    var view=new Bounds(new Vector3(0,1.39f,0),new Vector3(.98f,1.08f,.48f));var tex=studio.Photograph(view,yaw,768);File.WriteAllBytes(Path.Combine(QA,tag+".png"),tex.EncodeToPNG());UnityEngine.Object.DestroyImmediate(tex);
   }finally{graph.Destroy();}
  }
  static void Preview(Mesh mesh,string id,StringBuilder log){
   var prefab=AssetDatabase.LoadAssetAtPath<GameObject>(JasonDeepPoseAudit.Prefab);
   var clips=prefab.GetComponent<JasonAnimationPreview>();
   using(var s=new CharacterStudio(prefab)){
    var a=s.Model.GetComponent<Animator>();a.runtimeAnimatorController=null;
    var rs=s.Model.GetComponentsInChildren<SkinnedMeshRenderer>(true);var r=rs.Single(x=>x.name=="HShirt");r.sharedMesh=mesh;
    var all=JasonWardrobeDesigns.All();var topnames=all.Where(g=>g.category=="tops").SelectMany(g=>g.meshes.Concat(g.skin)).ToHashSet();
    var names=rs.Where(x=>x.gameObject.activeSelf&&!topnames.Contains(x.name)).Select(x=>x.name).Concat(new[]{"HShirt","TopBody_1","Hands","HandWatch"}).ToArray();
    var material=AssetDatabase.LoadAssetAtPath<Material>("Assets/_Project/Characters/Jason/FinalFit/tops_open_gravecity.mat");
    s.Show(names,new[]{"HShirt"},material);
    foreach(var m in rs)m.updateWhenOffscreen=true;
    Photo(s,a,clips.idle,.18f,id+"_idle");Photo(s,a,clips.walk,.12f,id+"_walk1");Photo(s,a,clips.walk,.43f,id+"_walk2");Photo(s,a,clips.walk,.72f,id+"_walk3");Photo(s,a,clips.walk,.43f,id+"_side",80);Photo(s,a,clips.run,.35f,id+"_run");
   }
  }
  static void Run(){
   var log=new StringBuilder();Directory.CreateDirectory(QA);
   try{
    var asset=AssetDatabase.LoadAssetAtPath<Mesh>(PathMesh);if(!asset)throw new Exception("HShirt asset missing");
    if(asset.blendShapeCount!=0)throw new Exception("Blend shape mesh requires dedicated processing");
    var prefab=AssetDatabase.LoadAssetAtPath<GameObject>(JasonDeepPoseAudit.Prefab);
    var clips=prefab.GetComponent<JasonAnimationPreview>();
    var backup=Path.Combine(QA,"HShirt_Original.asset");if(!File.Exists(backup))File.Copy(PathMesh,backup);
    Preview(asset,"before",log);
    using(var studio=new CharacterStudio(prefab)){
     var a=studio.Model.GetComponent<Animator>();a.runtimeAnimatorController=null;
     var r=studio.Model.GetComponentsInChildren<SkinnedMeshRenderer>(true).Single(x=>x.name=="HShirt");r.gameObject.SetActive(true);r.updateWhenOffscreen=true;
     var source=r.sharedMesh;var rest0=JasonDeepPoseAudit.Bake(r);
     var pos=source.vertices.ToList();var norms=source.normals.ToList();var bw=source.boneWeights.ToList();var rest=rest0.ToList();
     var uv=new List<Vector4>[8];for(int c=0;c<8;c++){uv[c]=new List<Vector4>();source.GetUVs(c,uv[c]);}
     var colors=source.colors.ToList();var tang=source.tangents.ToList();int original=pos.Count,bones=r.bones.Length;
     int[] weld0=new int[original];var wkeys=new Dictionary<Vector3Int,int>();for(int i=0;i<original;i++){var k=Vector3Int.RoundToInt(rest0[i]*100000f);if(!wkeys.TryGetValue(k,out int j))wkeys[k]=j=wkeys.Count;weld0[i]=j;}
     var marked=new HashSet<(int,int)>();
     var sub=new int[source.subMeshCount][];for(int k=0;k<sub.Length;k++){sub[k]=source.GetTriangles(k);for(int i=0;i<sub[k].Length;i+=3){int v0=sub[k][i],v1=sub[k][i+1],v2=sub[k][i+2];float q=(Region(rest0[v0])+Region(rest0[v1])+Region(rest0[v2]))/3;if(q>.24f){marked.Add(Edge(weld0[v0],weld0[v1]));marked.Add(Edge(weld0[v1],weld0[v2]));marked.Add(Edge(weld0[v2],weld0[v0]));}}}
     var mids=new Dictionary<(int,int),int>();
     int Mid(int i,int j){if(!marked.Contains(Edge(weld0[i],weld0[j])))return -1;var key=Edge(i,j);if(mids.TryGetValue(key,out int v))return v;
      v=pos.Count;mids[key]=v;pos.Add((pos[i]+pos[j])*.5f);rest.Add((rest[i]+rest[j])*.5f);norms.Add((norms[i]+norms[j]).normalized);var weights=AsArray(bw[i],bones);var bb=AsArray(bw[j],bones);for(int b=0;b<bones;b++)weights[b]=(weights[b]+bb[b])*.5f;bw.Add(ToBone(weights));
      for(int c=0;c<8;c++)if(uv[c].Count>=original)uv[c].Add((uv[c][i]+uv[c][j])*.5f);
      if(colors.Count>=original)colors.Add((colors[i]+colors[j])*.5f);
      if(tang.Count>=original)tang.Add((tang[i]+tang[j])*.5f);
      return v;
     }
     var tris=new List<int>[sub.Length];
     for(int k=0;k<sub.Length;k++){var t=tris[k]=new List<int>();void Add(int i,int j,int l){t.Add(i);t.Add(j);t.Add(l);}
      for(int f=0;f<sub[k].Length;f+=3){
       int i=sub[k][f],j=sub[k][f+1],l=sub[k][f+2],ij=Mid(i,j),jl=Mid(j,l),li=Mid(l,i);
       int count=(ij>=0?1:0)+(jl>=0?1:0)+(li>=0?1:0);
       if(count==0){Add(i,j,l);continue;}
       if(count==3){Add(i,ij,li);Add(ij,j,jl);Add(li,jl,l);Add(ij,jl,li);continue;}
       if(count==1){if(jl>=0){(i,j,l)=(j,l,i);(ij,jl,li)=(jl,li,ij);}else if(li>=0){(i,j,l)=(l,i,j);(ij,jl,li)=(li,ij,jl);}Add(i,ij,l);Add(ij,j,l);continue;}
       if(ij<0){(i,j,l)=(j,l,i);(ij,jl,li)=(jl,li,ij);}else if(jl<0){(i,j,l)=(l,i,j);(ij,jl,li)=(li,ij,jl);}
       Add(j,jl,ij);Add(i,ij,l);Add(ij,jl,l);
      }
     }
     // Geometrically weld coincident position groups across UV splits, do not merge their UV vertices.
     var groups=Enumerable.Range(0,rest.Count).GroupBy(i=>Vector3Int.RoundToInt(rest[i]*100000f)).Select(g=>g.ToArray()).ToArray();
     var map=new int[rest.Count];for(int k=0;k<groups.Length;k++)foreach(int i in groups[k])map[i]=k;
     var adj=groups.Select(g=>new HashSet<int>()).ToArray();var ecount=new Dictionary<(int,int),int>();
     foreach(var t in tris)for(int f=0;f<t.Count;f+=3){Link(t[f],t[f+1]);Link(t[f+1],t[f+2]);Link(t[f+2],t[f]);}
     void Link(int i,int j){i=map[i];j=map[j];if(i==j)return;adj[i].Add(j);adj[j].Add(i);var e=Edge(i,j);ecount[e]=ecount.TryGetValue(e,out int c)?c+1:1;}
     var boundary=new HashSet<int>(ecount.Where(e=>e.Value==1).SelectMany(e=>new[]{e.Key.Item1,e.Key.Item2}));
     var rg=groups.Select(g=>rest[g[0]]).ToArray();var target=(Vector3[])rg.Clone();var amount=rg.Select(Region).ToArray();
     // Keep every original external edge (collar, cuffs, front opening and hem) in place.
     var wg=groups.Select(g=>{var v=new float[bones];foreach(int i in g){var b=AsArray(bw[i],bones);for(int j=0;j<bones;j++)v[j]+=b[j]/g.Length;}return v;}).ToArray();
     for(int pass=0;pass<4;pass++){var next=wg.Select(v=>(float[])v.Clone()).ToArray();
      for(int k=0;k<groups.Length;k++){if(amount[k]<.05f||adj[k].Count==0||boundary.Contains(k))continue;for(int b=0;b<bones;b++)next[k][b]=Mathf.Lerp(wg[k][b],adj[k].Average(n=>wg[n][b]),amount[k]*.36f);}
      wg=next;
     }
     // Limit arm influence on the side-body below the armpit; transfer only excess to existing spine weights.
     var armIds=Enumerable.Range(0,bones).Where(i=>r.bones[i].name.EndsWith("Arm")||r.bones[i].name.EndsWith("Shoulder")).ToArray();
     var spineIds=Enumerable.Range(0,bones).Where(i=>r.bones[i].name.Contains("Spine")||r.bones[i].name.EndsWith("Hips")).ToArray();
     for(int k=0;k<groups.Length;k++){
      if(boundary.Contains(k)||amount[k]<.08f)continue;var p=rg[k];
      float limit=Smooth(.18f,.31f,Mathf.Abs(p.x))*Smooth(1.27f,1.47f,p.y);
      float amt=armIds.Sum(i=>wg[k][i]);float excess=Mathf.Max(0,amt-(.10f+.90f*limit))*amount[k]*.55f;
      if(excess<.001f||amt<=0||spineIds.Length==0)continue;
      float s=spineIds.Sum(i=>wg[k][i]);foreach(int i in armIds)wg[k][i]*=(amt-excess)/amt;
      if(s>.01f)foreach(int i in spineIds)wg[k][i]+=excess*wg[k][i]/s;else wg[k][spineIds.Last()]+=excess;
     }
     // Taubin-like local smoothing in rest space with a displacement cap; retains drape and silhouette.
     for(int pass=0;pass<6;pass++){var next=(Vector3[])target.Clone();for(int k=0;k<target.Length;k++){if(boundary.Contains(k)||amount[k]<.04f||adj[k].Count==0)continue;Vector3 avg=Vector3.zero;float sum=0;foreach(var n in adj[k]){float w=1/Mathf.Max(.004f,Vector3.Distance(rg[k],rg[n]));avg+=target[n]*w;sum+=w;}var d=(avg/sum-target[k])*(pass%2==0?.40f:-.35f)*amount[k];next[k]=rg[k]+Vector3.ClampMagnitude(target[k]+d-rg[k],.009f);}target=next;}
     var originalM=Mats(r,source);
     for(int k=0;k<groups.Length;k++)foreach(int i in groups[k]){
       if(amount[k]<.04f||boundary.Contains(k)){if(i<original)continue;}
       if(!boundary.Contains(k)&&amount[k]>=.04f)bw[i]=ToBone(wg[k]);var sm=Skin(bw[i],originalM);if(Mathf.Abs(sm.determinant)>1e-12f)pos[i]=sm.inverse.MultiplyPoint3x4(target[k]);
     }
     var mesh=new Mesh{name=source.name,indexFormat=pos.Count>65535?IndexFormat.UInt32:IndexFormat.UInt16};
     mesh.SetVertices(pos);mesh.SetNormals(norms);for(int c=0;c<8;c++)if(uv[c].Count==pos.Count)mesh.SetUVs(c,uv[c]);if(colors.Count==pos.Count)mesh.SetColors(colors);if(tang.Count==pos.Count)mesh.SetTangents(tang);mesh.bindposes=source.bindposes;mesh.boneWeights=bw.ToArray();mesh.subMeshCount=tris.Length;for(int k=0;k<tris.Length;k++)mesh.SetTriangles(tris[k],k,false);mesh.RecalculateBounds();
     r.sharedMesh=mesh;
     // Sample walking and idle poses, and correct residual angular folds in the marked region only.
     var accum=new Vector3[groups.Length];var sampleCount=0;
     foreach(var clip in new[]{clips.idle,clips.walk,clips.run,clips.dance}){
      var graph=PlayableGraph.Create("Pose fitting");graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
      try{var p=AnimationClipPlayable.Create(graph,clip);AnimationPlayableOutput.Create(graph,"pose",a).SetSourcePlayable(p);graph.Play();
       for(int f=0;f<8;f++){p.SetTime(clip.length*f/8f);graph.Evaluate(0);var pv=JasonDeepPoseAudit.Bake(r);var m=Mats(r,mesh);sampleCount++;
        for(int k=0;k<groups.Length;k++){if(boundary.Contains(k)||amount[k]<.15f||adj[k].Count<3)continue;int i=groups[k][0];var cur=pv[i];Vector3 avg=Vector3.zero;float sum=0;foreach(int n in adj[k]){float w=1/Mathf.Max(.004f,Vector3.Distance(rg[k],rg[n]));avg+=pv[groups[n][0]]*w;sum+=w;}
         var posed=Vector3.ClampMagnitude(avg/sum-cur,.014f)*amount[k]*.28f;var sm=Skin(bw[i],m);if(Mathf.Abs(sm.determinant)>1e-12f)accum[k]+=sm.inverse.MultiplyVector(posed);
        }
       }
      }finally{graph.Destroy();}
     }
     for(int k=0;k<groups.Length;k++)if(!boundary.Contains(k)&&amount[k]>.15f)foreach(int i in groups[k])pos[i]+=accum[k]/sampleCount;
     mesh.SetVertices(pos);
     // Recalculate smooth welded normals only in the edited patch; original UV seams stay separate.
     mesh.RecalculateNormals();var newNormals=mesh.normals;
     for(int k=0;k<groups.Length;k++){var n=groups[k].Aggregate(Vector3.zero,(v,i)=>v+newNormals[i]).normalized;foreach(int i in groups[k])newNormals[i]=Vector3.Lerp(norms[i],n,amount[k]).normalized;}
     mesh.normals=newNormals;mesh.RecalculateTangents();mesh.RecalculateBounds();
     log.AppendLine("Original "+original+" vertices; "+sub.Sum(x=>x.Length)/3+" triangles. Repaired "+mesh.vertexCount+" vertices; "+mesh.triangles.Length/3+" triangles. Boundary groups protected "+boundary.Count+"; pose samples "+sampleCount);
     log.AppendLine("Original UV0 preserved: "+Enumerable.Range(0,original).All(i=>uv[0][i]==(Vector4)source.uv[i]));
     float worst=0;foreach(var w in mesh.boneWeights)worst=Mathf.Max(worst,Mathf.Abs(w.weight0+w.weight1+w.weight2+w.weight3-1));log.AppendLine("Normalized weight maximum error "+worst);
     if(worst>.0001f||mesh.vertices.Any(v=>!float.IsFinite(v.x)||!float.IsFinite(v.y)||!float.IsFinite(v.z)))throw new Exception("Invalid repaired mesh");
     Preview(mesh,"after",log);
     EditorUtility.CopySerialized(mesh,asset);EditorUtility.SetDirty(asset);AssetDatabase.SaveAssetIfDirty(asset);
     log.AppendLine("Updated existing HShirt mesh asset in place. Original prefab, material, all bone transforms and other mesh assets unchanged.");
     UnityEngine.Object.DestroyImmediate(mesh);
    }
    log.AppendLine("PASS");
   }catch(Exception e){log.AppendLine(e.ToString());}
   File.WriteAllText(Path.Combine(QA,"result.txt"),log.ToString());
  }
  static void Underarm(){
   var log=new StringBuilder();
   const string input="Assets/_Project/Characters/Jason/FinalFit/Jason_HShirt_SmoothFit.asset";
   const string output="Assets/_Project/Characters/Jason/FinalFit/Jason_HShirt_UnderarmFit.asset";
   try{
    var prefab=AssetDatabase.LoadAssetAtPath<GameObject>(JasonDeepPoseAudit.Prefab);
    var source=AssetDatabase.LoadAssetAtPath<Mesh>(input);
    var clips=prefab.GetComponent<JasonAnimationPreview>();
    if(!source||AssetDatabase.LoadAssetAtPath<Mesh>(output))throw new Exception("Source missing or output already exists");
    Mesh mesh=null;
    using(var studio=new CharacterStudio(prefab)){
     var a=studio.Model.GetComponent<Animator>();a.runtimeAnimatorController=null;
     var r=studio.Model.GetComponentsInChildren<SkinnedMeshRenderer>(true).Single(x=>x.name=="HShirt");r.gameObject.SetActive(true);r.sharedMesh=source;r.updateWhenOffscreen=true;
     var rest=JasonDeepPoseAudit.Bake(r);var orig=source.vertices;var verts=(Vector3[])orig.Clone();var bws=source.boneWeights;var n=r.bones.Length;
     var mats=Mats(r,source);
     var groups=Enumerable.Range(0,rest.Length).GroupBy(i=>Vector3Int.RoundToInt(rest[i]*50000f)).Select(g=>g.ToArray()).ToArray();
     var map=new int[rest.Length];for(int k=0;k<groups.Length;k++)foreach(int i in groups[k])map[i]=k;
     var rg=groups.Select(g=>rest[g[0]]).ToArray();
     var adj=groups.Select(g=>new HashSet<int>()).ToArray();var counts=new Dictionary<(int,int),int>();
     void Link(int i,int j){i=map[i];j=map[j];if(i==j)return;adj[i].Add(j);adj[j].Add(i);var e=Edge(i,j);counts[e]=counts.TryGetValue(e,out int c)?c+1:1;}
     var tris=source.triangles;for(int i=0;i<tris.Length;i+=3){Link(tris[i],tris[i+1]);Link(tris[i+1],tris[i+2]);Link(tris[i+2],tris[i]);}
     var boundary=new HashSet<int>(counts.Where(x=>x.Value==1).SelectMany(x=>new[]{x.Key.Item1,x.Key.Item2}));
     var armIds=Enumerable.Range(0,n).Where(i=>r.bones[i].name.Contains("Arm")||r.bones[i].name.Contains("Shoulder")).ToArray();
     var spineIds=Enumerable.Range(0,n).Where(i=>r.bones[i].name.Contains("Spine")||r.bones[i].name.EndsWith("Hips")).ToArray();
     log.AppendLine("Bone influences: "+string.Join(", ",r.bones.Select((b,i)=>i+":"+b.name)));
     float[] factor=rg.Select(p=>Smooth(.10f,.17f,Mathf.Abs(p.x))*(1-Smooth(.235f,.30f,Mathf.Abs(p.x)))*Smooth(1.31f,1.39f,p.y)*(1-Smooth(1.58f,1.65f,p.y))).ToArray();
     var wa=groups.Select(g=>AsArray(bws[g[0]],n)).ToArray();
     int changed=0;
     for(int k=0;k<groups.Length;k++){
      if(factor[k]<.01f||boundary.Contains(k))continue;
      var p=rg[k];float x=Mathf.Abs(p.x);
      float cap=.005f+.86f*Smooth(.211f,.275f,x)+.55f*Smooth(1.51f,1.62f,p.y);
      cap=Mathf.Min(.97f,cap);float arm=armIds.Sum(i=>wa[k][i]);float remove=Mathf.Max(0,arm-cap)*Mathf.Min(1,factor[k]*1.55f);
      if(remove<.0001f)continue;
      float sp=spineIds.Sum(i=>wa[k][i]);if(sp<1e-5f)continue;
      foreach(int i in armIds)wa[k][i]*=(arm-remove)/arm;foreach(int i in spineIds)wa[k][i]+=remove*wa[k][i]/sp;changed++;
     }
     // Smooth the weight field across the armpit seam, while keeping spine dominance on torso.
     for(int pass=0;pass<3;pass++){var next=wa.Select(v=>(float[])v.Clone()).ToArray();for(int k=0;k<groups.Length;k++){
      if(factor[k]<.05f||boundary.Contains(k)||adj[k].Count==0)continue;
      for(int b=0;b<n;b++)next[k][b]=Mathf.Lerp(wa[k][b],adj[k].Average(j=>wa[j][b]),factor[k]*.26f);
     }wa=next;}
     // Shape-fairing: a broad, soft transition, instead of leaving the old sharp zigzag in the silhouette.
     var target=(Vector3[])rg.Clone();
     for(int pass=0;pass<12;pass++){var next=(Vector3[])target.Clone();for(int k=0;k<target.Length;k++){
      if(boundary.Contains(k)||factor[k]<.04f||adj[k].Count<3)continue;
      Vector3 avg=Vector3.zero;float sum=0;foreach(int j in adj[k]){float w=1/Mathf.Max(.006f,Vector3.Distance(rg[k],rg[j]));avg+=target[j]*w;sum+=w;}
      var d=(avg/sum-target[k])*factor[k]*(pass%2==0?.55f:-.15f);next[k]=rg[k]+Vector3.ClampMagnitude(target[k]+d-rg[k],.022f);
     }target=next;}
     for(int k=0;k<groups.Length;k++){if(factor[k]<.015f||boundary.Contains(k))continue;var bw=ToBone(wa[k]);var sm=Skin(bw,mats);if(Mathf.Abs(sm.determinant)<1e-8f)continue;foreach(int i in groups[k]){bws[i]=bw;verts[i]=sm.inverse.MultiplyPoint3x4(target[k]);}}
     mesh=UnityEngine.Object.Instantiate(source);mesh.name="Jason_HShirt_UnderarmFit";mesh.vertices=verts;mesh.boneWeights=bws;mesh.RecalculateBounds();r.sharedMesh=mesh;
     // Fair the deformed patch over 24 walk samples, with emphasis on repeated angular spikes.
     var acc=new Vector3[groups.Length];int samples=0;
     foreach(var clip in new[]{clips.walk,clips.run,clips.idle,clips.dance}){
      var graph=PlayableGraph.Create("Underarm correction");graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
      try{var playable=AnimationClipPlayable.Create(graph,clip);AnimationPlayableOutput.Create(graph,"pose",a).SetSourcePlayable(playable);graph.Play();
       int frames=clip==clips.walk?24:8;for(int f=0;f<frames;f++){playable.SetTime(clip.length*f/frames);graph.Evaluate(0);var v=JasonDeepPoseAudit.Bake(r);var m=Mats(r,mesh);samples++;
        for(int k=0;k<groups.Length;k++){if(boundary.Contains(k)||factor[k]<.08f||adj[k].Count<3)continue;int i=groups[k][0];Vector3 avg=Vector3.zero;float sum=0;foreach(int j in adj[k]){float w=1/Mathf.Max(.006f,Vector3.Distance(rg[k],rg[j]));avg+=v[groups[j][0]]*w;sum+=w;}
         var delta=Vector3.ClampMagnitude(avg/sum-v[i],.035f)*factor[k]*.80f;var sm=Skin(bws[i],m);if(Mathf.Abs(sm.determinant)>1e-8f)acc[k]+=sm.inverse.MultiplyVector(delta);}
       }
      }finally{graph.Destroy();}
     }
     for(int k=0;k<groups.Length;k++)if(!boundary.Contains(k)&&factor[k]>.08f)foreach(int i in groups[k])verts[i]+=Vector3.ClampMagnitude(acc[k]/samples,.019f);
     mesh.vertices=verts;mesh.RecalculateNormals();var norms=mesh.normals;var old=source.normals;for(int k=0;k<groups.Length;k++){var nn=groups[k].Aggregate(Vector3.zero,(v,i)=>v+norms[i]).normalized;foreach(int i in groups[k])norms[i]=Vector3.Lerp(old[i],nn,factor[k]).normalized;}mesh.normals=norms;mesh.RecalculateTangents();mesh.RecalculateBounds();
     log.AppendLine("Changed weight groups: "+changed+"; animation samples="+samples+"; vertices="+mesh.vertexCount+"; triangles="+mesh.triangles.Length/3);
     log.AppendLine("UV0 unchanged: "+source.uv.SequenceEqual(mesh.uv));
     if(!source.uv.SequenceEqual(mesh.uv)||verts.Any(v=>!float.IsFinite(v.x)||!float.IsFinite(v.y)||!float.IsFinite(v.z)))throw new Exception("Validation failure");
    }
    Preview(source,"underarm_before",log);Preview(mesh,"underarm_after",log);
    // Save a separate mesh to avoid Unity's old vertex-stream cache. Keep all existing assets as backups.
    AssetDatabase.CreateAsset(mesh,output);AssetDatabase.SaveAssets();
    var saved=AssetDatabase.LoadAssetAtPath<Mesh>(output);
    var root=PrefabUtility.LoadPrefabContents(JasonDeepPoseAudit.Prefab);
    try{var r=root.GetComponentsInChildren<SkinnedMeshRenderer>(true).Single(x=>x.name=="HShirt");r.sharedMesh=saved;PrefabUtility.SaveAsPrefabAsset(root,JasonDeepPoseAudit.Prefab);}finally{PrefabUtility.UnloadPrefabContents(root);}
    int instances=0;foreach(var r in Resources.FindObjectsOfTypeAll<SkinnedMeshRenderer>()){
     if(r.name!="HShirt"||EditorUtility.IsPersistent(r)||!r.gameObject.scene.IsValid()||!r.gameObject.scene.isLoaded)continue;
     bool isJason=false;for(var t=r.transform;t!=null;t=t.parent)if(t.name=="Jason_Casual_Final")isJason=true;
     if(!isJason)continue;Undo.RecordObject(r,"HShirt underarm correction");r.sharedMesh=saved;PrefabUtility.RecordPrefabInstancePropertyModifications(r);EditorUtility.SetDirty(r);instances++;
    }
    SceneView.RepaintAll();log.AppendLine("Assigned "+output+" to prefab and "+instances+" open scene renderer(s). PASS");
   }catch(Exception e){log.AppendLine(e.ToString());}
   File.WriteAllText(Path.Combine(QA,"underarm_result.txt"),log.ToString());
  }
 }
}
