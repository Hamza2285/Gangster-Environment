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
 public static class JasonMotoJacketSmoothRepair {
  static string QA=>Path.Combine(JasonDeepPoseAudit.QA,"MotoJacketSmooth");
  const string PathMesh="Assets/_Project/Characters/Jason/FinalFit/Jason_polySurface93_ClothFit.asset";
  [InitializeOnLoadMethod] static void Init(){EditorApplication.update+=Tick;}
  static void Tick(){if(EditorApplication.isCompiling||EditorApplication.isUpdating||AnimationMode.InAnimationMode()||!File.Exists(Path.Combine(QA,"repair.request")))return;File.Delete(Path.Combine(QA,"repair.request"));Run();}
  static float Smooth(float a,float b,float x){float t=Mathf.InverseLerp(a,b,x);return t*t*(3-2*t);}
  static float Region(Vector3 p){
   float x=Mathf.Abs(p.x);
   // Side torso, shoulder-to-sleeve transition and underarm, avoid collar, hem, placket and logo center.
   return Mathf.Max(.20f,Smooth(.09f,.17f,x))*Smooth(1.07f,1.15f,p.y)*(1-Smooth(1.64f,1.75f,p.y))*(1-Smooth(.43f,.55f,x));
  }
  static BoneWeight ToBone(float[] a){var ids=Enumerable.Range(0,a.Length).OrderByDescending(i=>a[i]).Take(4).ToArray();while(ids.Length<4)ids=ids.Concat(new[]{0}).ToArray();float sum=ids.Sum(i=>a[i]);if(sum<1e-8f)return new BoneWeight{boneIndex0=0,weight0=1};return new BoneWeight{boneIndex0=ids[0],boneIndex1=ids[1],boneIndex2=ids[2],boneIndex3=ids[3],weight0=a[ids[0]]/sum,weight1=a[ids[1]]/sum,weight2=a[ids[2]]/sum,weight3=a[ids[3]]/sum};}
  static float[] AsArray(BoneWeight b,int n){var a=new float[n];a[b.boneIndex0]+=b.weight0;a[b.boneIndex1]+=b.weight1;a[b.boneIndex2]+=b.weight2;a[b.boneIndex3]+=b.weight3;return a;}
  static Matrix4x4[] Mats(SkinnedMeshRenderer r,Mesh m)=>r.bones.Select((b,i)=>b.localToWorldMatrix*m.bindposes[i]).ToArray();
  static Matrix4x4 Skin(BoneWeight w,Matrix4x4[] a){var m=new Matrix4x4();for(int j=0;j<16;j++)m[j]=a[w.boneIndex0][j]*w.weight0+a[w.boneIndex1][j]*w.weight1+a[w.boneIndex2][j]*w.weight2+a[w.boneIndex3][j]*w.weight3;return m;}
  static (int,int) Edge(int a,int b)=>a<b?(a,b):(b,a);
  static void Photo(CharacterStudio studio,Animator animator,AnimationClip clip,float t,string tag,float yaw=0){
   AnimationMode.StartAnimationMode();
   try{AnimationMode.BeginSampling();try{AnimationMode.SampleAnimationClip(studio.Model,clip,clip.length*t);}finally{AnimationMode.EndSampling();}
    var view=new Bounds(new Vector3(0,1.39f,0),new Vector3(.98f,1.08f,.48f));var tex=studio.Photograph(view,yaw,768);File.WriteAllBytes(Path.Combine(QA,tag+".png"),tex.EncodeToPNG());UnityEngine.Object.DestroyImmediate(tex);
   }finally{AnimationMode.StopAnimationMode();}
  }
  static void Preview(Mesh mesh,string id,StringBuilder log){
   var prefab=AssetDatabase.LoadAssetAtPath<GameObject>(JasonDeepPoseAudit.Prefab);
   var clips=prefab.GetComponent<JasonAnimationPreview>();
   using(var s=new CharacterStudio(prefab)){
    var a=s.Model.GetComponent<Animator>();a.enabled=true;
    var rs=s.Model.GetComponentsInChildren<SkinnedMeshRenderer>(true);var r=rs.Single(x=>x.name=="polySurface93");r.sharedMesh=mesh;
    var all=JasonWardrobeDesigns.All();var topnames=all.Where(g=>g.category=="tops").SelectMany(g=>g.meshes.Concat(g.skin)).ToHashSet();
    var names=rs.Where(x=>x.gameObject.activeSelf&&!topnames.Contains(x.name)).Select(x=>x.name).Concat(new[]{"polySurface93","TopBody6","TopBody7","Hands","HandWatch"}).ToArray();
    var material=r.sharedMaterial;var live=Resources.FindObjectsOfTypeAll<SkinnedMeshRenderer>().FirstOrDefault(x=>x.name=="polySurface93"&&!EditorUtility.IsPersistent(x)&&x.gameObject.scene.isLoaded&&x.gameObject.activeInHierarchy&&x!=r);if(live)material=live.sharedMaterial;
    s.Show(names,new[]{"polySurface93"},material);foreach(var rr in rs.Where(x=>names.Contains(x.name)))for(var t=rr.transform.parent;t!=null&&t!=s.Model.transform;t=t.parent)t.gameObject.SetActive(true);
    foreach(var m in rs)m.updateWhenOffscreen=true;
    var restPhoto=s.Photograph(new Bounds(new Vector3(0,1.39f,0),new Vector3(.98f,1.08f,.48f)),0,768);File.WriteAllBytes(Path.Combine(QA,id+"_rest.png"),restPhoto.EncodeToPNG());UnityEngine.Object.DestroyImmediate(restPhoto);Photo(s,a,clips.idle,.18f,id+"_idle");Photo(s,a,clips.walk,.12f,id+"_walk1");Photo(s,a,clips.walk,.43f,id+"_walk2");Photo(s,a,clips.walk,.72f,id+"_walk3");Photo(s,a,clips.walk,.43f,id+"_side",80);Photo(s,a,clips.run,.35f,id+"_run");Photo(s,a,clips.dance,.28f,id+"_dance");
   }
  }
  static void Run(){
   var log=new StringBuilder();Directory.CreateDirectory(QA);
   try{
    var asset=AssetDatabase.LoadAssetAtPath<Mesh>(PathMesh);if(!asset)throw new Exception("polySurface93 asset missing");
    if(asset.blendShapeCount!=0)throw new Exception("Blend shape mesh requires dedicated processing");
    var prefab=AssetDatabase.LoadAssetAtPath<GameObject>(JasonDeepPoseAudit.Prefab);
    var clips=prefab.GetComponent<JasonAnimationPreview>();
    var backup=Path.Combine(QA,"polySurface93_Original.asset");if(!File.Exists(backup))File.Copy(PathMesh,backup);
    Preview(asset,"before",log);
    using(var studio=new CharacterStudio(prefab)){
     var a=studio.Model.GetComponent<Animator>();a.enabled=true;
     var r=studio.Model.GetComponentsInChildren<SkinnedMeshRenderer>(true).Single(x=>x.name=="polySurface93");r.gameObject.SetActive(true);for(var t=r.transform.parent;t!=null&&t!=studio.Model.transform;t=t.parent)t.gameObject.SetActive(true);r.sharedMesh=asset;r.updateWhenOffscreen=true;
     var source=r.sharedMesh;var rest0=JasonDeepPoseAudit.Bake(r);
     var pos=source.vertices.ToList();var norms=source.normals.ToList();var bw=source.boneWeights.ToList();var rest=rest0.ToList();
     var uv=new List<Vector4>[8];for(int c=0;c<8;c++){uv[c]=new List<Vector4>();source.GetUVs(c,uv[c]);}
     var colors=source.colors.ToList();var tang=source.tangents.ToList();int original=pos.Count,bones=r.bones.Length;
     int[] weld0=new int[original];var wkeys=new Dictionary<Vector3Int,int>();for(int i=0;i<original;i++){var k=Vector3Int.RoundToInt(rest0[i]*100000f);if(!wkeys.TryGetValue(k,out int j))wkeys[k]=j=wkeys.Count;weld0[i]=j;}
     var marked=new HashSet<(int,int)>();
     var sub=new int[source.subMeshCount][];for(int k=0;k<sub.Length;k++){sub[k]=source.GetTriangles(k);for(int i=0;i<sub[k].Length;i+=3){int v0=sub[k][i],v1=sub[k][i+1],v2=sub[k][i+2];float q=(Region(rest0[v0])+Region(rest0[v1])+Region(rest0[v2]))/3;if(q>.42f && Mathf.Max(Vector3.Distance(rest0[v0],rest0[v1]),Vector3.Distance(rest0[v1],rest0[v2]),Vector3.Distance(rest0[v2],rest0[v0]))>.031f){marked.Add(Edge(weld0[v0],weld0[v1]));marked.Add(Edge(weld0[v1],weld0[v2]));marked.Add(Edge(weld0[v2],weld0[v0]));}}}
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
     var rg=groups.Select(g=>rest[g[0]]).ToArray();var target=(Vector3[])rg.Clone();var amount=rg.Select(Region).ToArray();var flexRim=new HashSet<int>();for(int k=0;k<rg.Length;k++){var p=rg[k];if(p.y<1.07f||p.y>1.67f||Mathf.Abs(p.x)>.52f||Mathf.Abs(p.x)<.07f&&p.z>.06f)boundary.Add(k);}log.AppendLine("Flexible armhole rim groups: "+flexRim.Count);
     // Keep every original external edge (collar, cuffs, front opening and hem) in place.
     var wg=groups.Select(g=>{var v=new float[bones];foreach(int i in g){var b=AsArray(bw[i],bones);for(int j=0;j<bones;j++)v[j]+=b[j]/g.Length;}return v;}).ToArray();
     for(int pass=0;pass<4;pass++){var next=wg.Select(v=>(float[])v.Clone()).ToArray();
      for(int k=0;k<groups.Length;k++){if(amount[k]<.05f||adj[k].Count==0||boundary.Contains(k))continue;for(int b=0;b<bones;b++)next[k][b]=Mathf.Lerp(wg[k][b],adj[k].Average(n=>wg[n][b]),amount[k]*.22f);}
      wg=next;
     }
     // Limit arm influence on the side-body below the armpit; transfer only excess to existing spine weights.
     var armIds=Enumerable.Range(0,bones).Where(i=>r.bones[i].name.EndsWith("Arm")||r.bones[i].name.EndsWith("Shoulder")).ToArray();
     var spineIds=Enumerable.Range(0,bones).Where(i=>r.bones[i].name.Contains("Spine")||r.bones[i].name.EndsWith("Hips")).ToArray();
     for(int k=0;k<groups.Length;k++){
      if(boundary.Contains(k)||amount[k]<.08f)continue;var p=rg[k];
      float limit=Mathf.Min(.95f,.008f+.50f*Smooth(.215f,.255f,Mathf.Abs(p.x))+.78f*Smooth(1.51f,1.71f,p.y));
      float amt=armIds.Sum(i=>wg[k][i]);float excess=Mathf.Max(0,amt-limit)*Mathf.Min(.35f,amount[k]*.6f)*(1-Smooth(.19f,.26f,Mathf.Abs(p.x)));
      if(excess<.001f||amt<=0||spineIds.Length==0)continue;
      float s=spineIds.Sum(i=>wg[k][i]);foreach(int i in armIds)wg[k][i]*=(amt-excess)/amt;
      if(s>.01f)foreach(int i in spineIds)wg[k][i]+=excess*wg[k][i]/s;else wg[k][spineIds.Last()]+=excess;
     }
     // Taubin-like local smoothing in rest space with a displacement cap; retains drape and silhouette.
     for(int pass=0;pass<16;pass++){var next=(Vector3[])target.Clone();for(int k=0;k<target.Length;k++){if(boundary.Contains(k)||amount[k]<.04f||adj[k].Count==0)continue;Vector3 avg=Vector3.zero;float sum=0;foreach(var n in adj[k]){float w=1/Mathf.Max(.004f,Vector3.Distance(rg[k],rg[n]));avg+=target[n]*w;sum+=w;}var d=(avg/sum-target[k])*(pass%2==0?.54f:-.18f)*amount[k];if(flexRim.Contains(k))d*=.28f;next[k]=rg[k]+Vector3.ClampMagnitude(target[k]+d-rg[k],flexRim.Contains(k)?.003f:.017f);}target=next;}
     var originalM=Mats(r,source);
     for(int k=0;k<groups.Length;k++)foreach(int i in groups[k]){
       if(amount[k]<.04f||boundary.Contains(k)){if(i<original)continue;}
       if(!boundary.Contains(k)&&amount[k]>=.04f)bw[i]=ToBone(wg[k]);var sm=Skin(bw[i],originalM);if(Mathf.Abs(sm.determinant)>1e-12f)pos[i]=sm.inverse.MultiplyPoint3x4(target[k]);
     }
     var mesh=new Mesh{name=source.name,indexFormat=pos.Count>65535?IndexFormat.UInt32:IndexFormat.UInt16};
     mesh.SetVertices(pos);mesh.SetNormals(norms);for(int c=0;c<8;c++)if(uv[c].Count==pos.Count){int dim=source.GetVertexAttributeDimension((VertexAttribute)((int)VertexAttribute.TexCoord0+c));if(dim==2)mesh.SetUVs(c,uv[c].Select(v=>new Vector2(v.x,v.y)).ToList());else if(dim==3)mesh.SetUVs(c,uv[c].Select(v=>new Vector3(v.x,v.y,v.z)).ToList());else mesh.SetUVs(c,uv[c]);}if(colors.Count==pos.Count)mesh.SetColors(colors);if(tang.Count==pos.Count)mesh.SetTangents(tang);mesh.bindposes=source.bindposes;mesh.boneWeights=bw.ToArray();mesh.subMeshCount=tris.Length;for(int k=0;k<tris.Length;k++)mesh.SetTriangles(tris[k],k,false);mesh.RecalculateBounds();
     r.sharedMesh=mesh;
     // Sample walking and idle poses, and correct residual angular folds in the marked region only.
     var hem=new float[groups.Length];var hemDir=new Vector3[groups.Length];for(int k=0;k<groups.Length;k++){var pt=rg[k];if(pt.y<1.25f&&Mathf.Abs(pt.x)<.25f){hemDir[k]=new Vector3(pt.x,0,pt.z+.035f).normalized;hem[k]=.014f*(1-Smooth(1.09f,1.25f,pt.y));}}var pants=studio.Model.GetComponentsInChildren<SkinnedMeshRenderer>(true).FirstOrDefault(x=>x.name=="Pant");if(pants){pants.gameObject.SetActive(true);for(var t=pants.transform.parent;t!=null&&t!=studio.Model.transform;t=t.parent)t.gameObject.SetActive(true);pants.updateWhenOffscreen=true;}var accum=new Vector3[groups.Length];var sampleCount=0;float motion=0;var reference=JasonDeepPoseAudit.Bake(r);
     foreach(var clip in new[]{clips.idle,clips.walk,clips.run,clips.dance}){
      AnimationMode.StartAnimationMode();
      try{
       int frames=clip==clips.walk?24:8;for(int f=0;f<frames;f++){AnimationMode.BeginSampling();try{AnimationMode.SampleAnimationClip(studio.Model,clip,clip.length*f/frames);}finally{AnimationMode.EndSampling();}var pv=JasonDeepPoseAudit.Bake(r);var m=Mats(r,mesh);sampleCount++;motion=Mathf.Max(motion,Vector3.Distance(pv[0],reference[0]));if(pants){var surf=new JasonClothingFit.Surface(pants);for(int k=0;k<groups.Length;k++){if(hemDir[k].sqrMagnitude<.5f)continue;int ii=groups[k][0];var d=Skin(bw[ii],m).MultiplyVector(hemDir[k]).normalized;if(surf.Gap(pv[ii],d,out float gap)&&gap>-.004f)hem[k]=Mathf.Max(hem[k],Mathf.Min(.032f,gap+.005f));}}
        for(int k=0;k<groups.Length;k++){if(boundary.Contains(k)||amount[k]<.15f||adj[k].Count<3)continue;int i=groups[k][0];var cur=pv[i];Vector3 avg=Vector3.zero;float sum=0;foreach(int n in adj[k]){float w=1/Mathf.Max(.004f,Vector3.Distance(rg[k],rg[n]));avg+=pv[groups[n][0]]*w;sum+=w;}
         var posed=Vector3.ClampMagnitude(avg/sum-cur,.028f)*amount[k]*(flexRim.Contains(k)?.20f:.45f);var sm=Skin(bw[i],m);if(Mathf.Abs(sm.determinant)>1e-12f)accum[k]+=sm.inverse.MultiplyVector(posed);
        }
       }
      }finally{AnimationMode.StopAnimationMode();}
     }
     for(int k=0;k<groups.Length;k++)if(!boundary.Contains(k)&&amount[k]>.15f)foreach(int i in groups[k])pos[i]+=Vector3.ClampMagnitude(accum[k]/sampleCount,flexRim.Contains(k)?.002f:.007f);for(int k=0;k<groups.Length;k++){if(boundary.Contains(k))continue;var p=rg[k];float q=Smooth(.13f,.18f,Mathf.Abs(p.x))*Smooth(1.34f,1.44f,p.y)*(1-Smooth(1.64f,1.73f,p.y));if(q<.01f)continue;var nrm=groups[k].Aggregate(Vector3.zero,(v,j)=>v+norms[j]).normalized;foreach(int j in groups[k])pos[j]+=nrm*q*.002f;}
     for(int pass=0;pass<3;pass++){var nx=(float[])hem.Clone();for(int k=0;k<groups.Length;k++)if(hemDir[k].sqrMagnitude>.5f&&adj[k].Count>0)nx[k]=Mathf.Max(hem[k],adj[k].Average(n=>hem[n])*.7f);hem=nx;}for(int k=0;k<groups.Length;k++)if(hem[k]>.0001f)foreach(int i in groups[k])pos[i]+=hemDir[k]*hem[k];log.AppendLine("Hem clearance max "+(hem.Max()*1000).ToString("F1")+" mm");mesh.SetVertices(pos);
     // Recalculate smooth welded normals only in the edited patch; original UV seams stay separate.
     mesh.RecalculateNormals();var newNormals=mesh.normals;
     for(int k=0;k<groups.Length;k++){var n=groups[k].Aggregate(Vector3.zero,(v,i)=>v+newNormals[i]).normalized;foreach(int i in groups[k])newNormals[i]=Vector3.Lerp(norms[i],n,amount[k]).normalized;}
     mesh.normals=newNormals;mesh.RecalculateTangents();mesh.RecalculateBounds();
     log.AppendLine("Original "+original+" vertices; "+sub.Sum(x=>x.Length)/3+" triangles. Repaired "+mesh.vertexCount+" vertices; "+mesh.triangles.Length/3+" triangles. Boundary groups protected "+boundary.Count+"; pose samples "+sampleCount);
     log.AppendLine("Animation displacement (sample vertex): "+motion);log.AppendLine("Original UV0 preserved: "+Enumerable.Range(0,original).All(i=>new Vector2(uv[0][i].x,uv[0][i].y)==source.uv[i]));
     float worst=0;foreach(var w in mesh.boneWeights)worst=Mathf.Max(worst,Mathf.Abs(w.weight0+w.weight1+w.weight2+w.weight3-1));log.AppendLine("Normalized weight maximum error "+worst);
     if(worst>.0001f||mesh.vertices.Any(v=>!float.IsFinite(v.x)||!float.IsFinite(v.y)||!float.IsFinite(v.z)))throw new Exception("Invalid repaired mesh");
     Preview(mesh,"after",log);
     const string output="Assets/_Project/Characters/Jason/FinalFit/Jason_polySurface93_NaturalFit.asset";
     if(AssetDatabase.LoadAssetAtPath<Mesh>(output))throw new Exception("Output already exists");
     mesh.name="Jason_polySurface93_NaturalFit";AssetDatabase.CreateAsset(mesh,output);AssetDatabase.SaveAssets();
     var saved=AssetDatabase.LoadAssetAtPath<Mesh>(output);
     var root=PrefabUtility.LoadPrefabContents(JasonDeepPoseAudit.Prefab);
     try{root.GetComponentsInChildren<SkinnedMeshRenderer>(true).Single(x=>x.name=="polySurface93").sharedMesh=saved;PrefabUtility.SaveAsPrefabAsset(root,JasonDeepPoseAudit.Prefab);}finally{PrefabUtility.UnloadPrefabContents(root);}
     int instances=0;foreach(var rr in Resources.FindObjectsOfTypeAll<SkinnedMeshRenderer>()){
      if(rr.name!="polySurface93"||EditorUtility.IsPersistent(rr)||!rr.gameObject.scene.IsValid()||!rr.gameObject.scene.isLoaded||rr.gameObject.scene==studio.Model.scene)continue;
      bool match=false;for(var t=rr.transform;t!=null;t=t.parent)if(t.name=="Jason_Casual_Final")match=true;
      if(!match)continue;Undo.RecordObject(rr,"Moto jacket natural fit");rr.sharedMesh=saved;PrefabUtility.RecordPrefabInstancePropertyModifications(rr);EditorUtility.SetDirty(rr);instances++;
     }
     SceneView.RepaintAll();log.AppendLine("Assigned NaturalFit mesh to prefab and "+instances+" live scene renderer(s).");
     log.AppendLine("Original mesh retained as backup; only renderer mesh binding updated. Material, bones and other meshes unchanged.");
     // Saved mesh must not be destroyed.
    }
    log.AppendLine("PASS");
   }catch(Exception e){log.AppendLine(e.ToString());}
   File.WriteAllText(Path.Combine(QA,"result.txt"),log.ToString());
  }

 }
}







