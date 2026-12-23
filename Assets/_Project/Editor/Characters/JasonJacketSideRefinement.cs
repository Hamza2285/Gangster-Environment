using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEditor;
using UnityEngine.Rendering;
using UnityEngine.Playables;
using Object=UnityEngine.Object;

namespace OpenworldCrime.EditorTools
{
    internal static class JasonJacketSideRefinement
    {
        const string MeshPath="Assets/_Project/Characters/Jason/SecondaryMotion/Shirt_31.asset";
        const string BasePath="Assets/_Project/Characters/Jason/FinalFit/Jason_Shirt_31_NaturalFit.asset";
        const string NewBase="Assets/_Project/Characters/Jason/FinalFit/Jason_Shirt_31_SideRefined.asset";
        static string QA=>Path.Combine(JasonDeepPoseAudit.QA,"JacketSideRefinement");
        static float S(float a,float b,float v)=>Mathf.SmoothStep(0,1,Mathf.InverseLerp(a,b,v));
        static float Patch(Vector3 p)
        {
            float x=Mathf.Abs(p.x);
            // Protect placket, collar, hem, cuffs and the shoulder cap.
            return S(.075f,.137f,x)*(1-S(.29f,.39f,x))*S(1.245f,1.36f,p.y)*(1-S(1.61f,1.742f,p.y));
        }
        static BoneWeight Weight(float[] a)
        {
            var j=Enumerable.Range(0,a.Length).OrderByDescending(i=>a[i]).Take(4).ToArray();
            float s=j.Sum(k=>a[k]);
            return new BoneWeight{boneIndex0=j[0],boneIndex1=j[1],boneIndex2=j[2],boneIndex3=j[3],
                weight0=a[j[0]]/s,weight1=a[j[1]]/s,weight2=a[j[2]]/s,weight3=a[j[3]]/s};
        }
        static float[] ArrayOf(BoneWeight w,int n)
        {
            var a=new float[n];a[w.boneIndex0]+=w.weight0;a[w.boneIndex1]+=w.weight1;
            a[w.boneIndex2]+=w.weight2;a[w.boneIndex3]+=w.weight3;return a;
        }
        static void Smooth(Mesh src, Mesh dst, SkinnedMeshRenderer r,float strength,StringBuilder log)
        {
            var source=src.vertices;
            var bw=src.boneWeights;
            var g=Enumerable.Range(0,source.Length).GroupBy(i=>Vector3Int.RoundToInt(source[i]*100000f)).Select(x=>x.ToArray()).ToArray();
            var map=new int[source.Length];
            for(int i=0;i<g.Length;i++)foreach(int j in g[i])map[j]=i;
            var pos=g.Select(x=>source[x[0]]).ToArray();
            var adj=g.Select(_=>new HashSet<int>()).ToArray();
            var edge=new Dictionary<(int,int),int>();
            void Link(int a,int b){a=map[a];b=map[b];if(a==b)return;adj[a].Add(b);adj[b].Add(a);var k=a<b?(a,b):(b,a);edge[k]=edge.TryGetValue(k,out var n)?n+1:1;}
            var tris=src.triangles;
            for(int i=0;i<tris.Length;i+=3){Link(tris[i],tris[i+1]);Link(tris[i+1],tris[i+2]);Link(tris[i+2],tris[i]);}
            var rim=edge.Where(e=>e.Value==1).SelectMany(e=>new[]{e.Key.Item1,e.Key.Item2}).ToHashSet();
            var region=pos.Select(Patch).ToArray();
            for(int i=0;i<g.Length;i++)if(rim.Contains(i)||adj[i].Count<3)region[i]=0;
            var weights=g.Select(ids=>ArrayOf(bw[ids[0]],r.bones.Length)).ToArray();
            var arm=Enumerable.Range(0,r.bones.Length).Where(i=>r.bones[i].name.Contains("Arm")||r.bones[i].name.Contains("Shoulder")).ToArray();
            var spine=Enumerable.Range(0,r.bones.Length).Where(i=>r.bones[i].name.Contains("Spine")||r.bones[i].name.EndsWith("Hips")).ToArray();
            for(int i=0;i<g.Length;i++)
            {
                if(region[i]<.001f)continue;
                var p=pos[i];
                float maxArm=.02f+.65f*S(.205f,.36f,Mathf.Abs(p.x))+.32f*S(1.56f,1.73f,p.y);
                float a=arm.Sum(j=>weights[i][j]);float shift=Mathf.Max(0,a-maxArm)*region[i]*strength;
                float s=spine.Sum(j=>weights[i][j]);
                if(shift>0&&s>.001f)
                {
                    foreach(int j in arm)weights[i][j]*=(a-shift)/a;
                    foreach(int j in spine)weights[i][j]+=shift*weights[i][j]/s;
                }
            }
            for(int k=0;k<8;k++)
            {
                var next=weights.Select(a=>(float[])a.Clone()).ToArray();
                for(int i=0;i<g.Length;i++)if(region[i]>.001f)
                    for(int j=0;j<weights[i].Length;j++)next[i][j]=Mathf.Lerp(weights[i][j],adj[i].Average(n=>weights[n][j]),.37f*region[i]*strength);
                weights=next;
            }
            // Smooth the surface tangentially before damping raised wrinkles. Keep
            // seam duplicates together and do not move the original open edges.
            var target=(Vector3[])pos.Clone();
            for(int k=0;k<28;k++)
            {
                var next=(Vector3[])target.Clone();
                for(int i=0;i<g.Length;i++)
                {
                    if(region[i]<.001f)continue;
                    var average=Vector3.zero;float sum=0;
                    foreach(int j in adj[i])
                    {
                        float w=1/Mathf.Max(.006f,Vector3.Distance(pos[i],pos[j]));
                        average+=target[j]*w;sum+=w;
                    }
                    var delta=(average/sum-target[i])*(k%3==2?-.23f:.54f)*region[i]*strength;
                    next[i]=pos[i]+Vector3.ClampMagnitude(target[i]+delta-pos[i],.019f*strength*region[i]);
                }
                target=next;
            }
            var v=(Vector3[])source.Clone();var outW=(BoneWeight[])bw.Clone();int changed=0;
            for(int i=0;i<g.Length;i++)
            {
                if(region[i]<.001f)continue;
                changed++;
                foreach(int j in g[i]){v[j]+=target[i]-pos[i];outW[j]=Weight(weights[i]);}
            }
            dst.vertices=v;dst.boneWeights=outW;
            var normals=src.normals;dst.RecalculateNormals();var newN=dst.normals;
            for(int i=0;i<g.Length;i++)
            {
                var avg=g[i].Aggregate(Vector3.zero,(s,j)=>s+newN[j]).normalized;
                foreach(int j in g[i])newN[j]=Vector3.Lerp(normals[j],avg,Mathf.Clamp01(region[i]*strength)).normalized;
            }
            dst.normals=newN;dst.RecalculateTangents();dst.RecalculateBounds();
            log.AppendLine($"Edited {changed} welded groups, max local shift {v.Select((p,i)=>(p-source[i]).magnitude).Max()*1000:F2} mm.");
        }

        static void Photo(CharacterStudio s,SkinnedMeshRenderer[] rs,string tag,float angle)
        {
            var temp=new List<(GameObject go,Mesh mesh,SkinnedMeshRenderer source)>();
            try
            {
                foreach(var r in rs.Where(x=>x.gameObject.activeInHierarchy&&x.enabled))
                {
                    var m=new Mesh();r.BakeMesh(m,false);m.RecalculateBounds();
                    var go=new GameObject("QA "+r.name);
                    UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(go,r.gameObject.scene);
                    go.transform.SetParent(r.transform,false);
                    go.AddComponent<MeshFilter>().sharedMesh=m;
                    go.AddComponent<MeshRenderer>().sharedMaterials=r.sharedMaterials;
                    r.enabled=false;temp.Add((go,m,r));
                }
                var image=s.Photograph(new Bounds(new Vector3(0,1.43f,-.02f),new Vector3(.97f,.94f,.55f)),angle,768);
                try{File.WriteAllBytes(Path.Combine(QA,tag+".png"),image.EncodeToPNG());}
                finally{Object.DestroyImmediate(image);}
            }
            finally{foreach(var p in temp){p.source.enabled=true;Object.DestroyImmediate(p.go);Object.DestroyImmediate(p.mesh);}}
        }
        static void Render(Mesh mesh,string label,GameObject prefab)
        {
            using var s=new CharacterStudio(prefab);
            var anim=s.Model.GetComponent<Animator>();
            var clipset=s.Model.GetComponent<JasonAnimationPreview>();
            var rs=s.Model.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            var r=rs.Single(x=>x.name=="Shirt_31");r.sharedMesh=mesh;
            string[] show={"Shirt_31","TopBody3","TopBody4","Hands","HandWatch","Pant","Feet","Head_1","Eyes","EyeBrown","Eyelash","Teeth","MaleHair","Hair_0"};
            foreach(var p in rs){p.updateWhenOffscreen=true;if(show.Contains(p.name))for(var t=p.transform;t&&t!=s.Model.transform;t=t.parent)t.gameObject.SetActive(true);}
            s.Show(show);
            anim.runtimeAnimatorController=null;
            for(int k=0;k<4;k++)
            {
                var clip=clipset.Clip(k);
                var graph=UnityEngine.Playables.PlayableGraph.Create("Jacket test");
                try
                {
                    graph.SetTimeUpdateMode(UnityEngine.Playables.DirectorUpdateMode.Manual);
                    var play=UnityEngine.Animations.AnimationClipPlayable.Create(graph,clip);
                    var output=UnityEngine.Animations.AnimationPlayableOutput.Create(graph,"pose",anim);
                    output.SetSourcePlayable(play);
                    graph.Play();
                    foreach(float time in (k==1?new[]{.12f,.43f,.72f}:new[]{.28f}))
                    {
                        UnityEngine.Playables.PlayableExtensions.SetTime(play,clip.length*time);graph.Evaluate(0);
                        r.SetBlendShapeWeight(mesh.GetBlendShapeIndex("Jason_Follow"),k==0?7:27);
                        r.SetBlendShapeWeight(mesh.GetBlendShapeIndex("Jason_Flutter"),k==0?4:19);
                        var tag=label+"_"+k+"_"+Mathf.RoundToInt(time*100);
                        Photo(s,rs,tag,0);
                        if(k==1&&time==.43f){Photo(s,rs,tag+"_side",65);Photo(s,rs,tag+"_back",180);}
                    }
                }
                finally{graph.Destroy();}
            }
            // Isolated rest pose for rig check.
            using var rest=new CharacterStudio(prefab);
            var rr=rest.Model.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            rr.Single(x=>x.name=="Shirt_31").sharedMesh=mesh;
            foreach(var p in rr)if(show.Contains(p.name))for(var t=p.transform;t&&t!=rest.Model.transform;t=t.parent)t.gameObject.SetActive(true);
            rest.Show(show);Photo(rest,rr,label+"_rest",0);
        }

        static void Verify(Mesh old,Mesh changed)
        {
            if(old.vertexCount!=changed.vertexCount || !old.triangles.SequenceEqual(changed.triangles) ||
                old.subMeshCount!=changed.subMeshCount || !old.bindposes.SequenceEqual(changed.bindposes) ||
                old.blendShapeCount!=changed.blendShapeCount)
                throw new Exception("Source topology or blend shapes changed");
            for(int i=0;i<8;i++){var a=new List<Vector4>();var b=new List<Vector4>();old.GetUVs(i,a);changed.GetUVs(i,b);if(!a.SequenceEqual(b))throw new Exception("UV mismatch "+i);}
            for(int i=0;i<old.blendShapeCount;i++){
                var a=new Vector3[old.vertexCount];var b=new Vector3[old.vertexCount];
                old.GetBlendShapeFrameVertices(i,0,a,null,null);changed.GetBlendShapeFrameVertices(i,0,b,null,null);
                if(old.GetBlendShapeName(i)!=changed.GetBlendShapeName(i)||!a.SequenceEqual(b))throw new Exception("Movement changed");
            }
        }
        static void Run(string action)
        {
            Directory.CreateDirectory(QA);var log=new StringBuilder();
            try
            {
                var prefab=AssetDatabase.LoadAssetAtPath<GameObject>(JasonDeepPoseAudit.Prefab);
                var original=AssetDatabase.LoadAssetAtPath<Mesh>(MeshPath);
                var baseMesh=AssetDatabase.LoadAssetAtPath<Mesh>(BasePath);
                var r=prefab.GetComponentsInChildren<SkinnedMeshRenderer>(true).Single(x=>x.name=="Shirt_31");
                if(r.sharedMesh!=original || original.vertexCount!=baseMesh.vertexCount)throw new Exception("Changed source mesh");
                // Use the same edited base on both the original authoring geometry and the motion variant.
                var candidate=Object.Instantiate(baseMesh);
                Smooth(baseMesh,candidate,r,action.EndsWith("strong")?1.25f:1f,log);
                var result=Object.Instantiate(original);
                result.vertices=candidate.vertices;
                result.boneWeights=candidate.boneWeights;
                result.normals=candidate.normals;
                result.tangents=candidate.tangents;
                result.RecalculateBounds();
                Verify(original,result);Verify(baseMesh,candidate);
                if(!File.Exists(Path.Combine(QA,"before_1_43.png")))Render(original,"before",prefab);
                Render(result,action,prefab);
                if(action=="apply" || action=="applystrong")
                {
                    string backup=Path.Combine(QA,"Shirt_31_before.asset.bak");
                    if(!File.Exists(backup))File.Copy(MeshPath,backup);
                    candidate.name="Jason_Shirt_31_SideRefined";
                    var savedBase=AssetDatabase.LoadAssetAtPath<Mesh>(NewBase);
                    if(savedBase){EditorUtility.CopySerialized(candidate,savedBase);AssetDatabase.SaveAssetIfDirty(savedBase);}
                    else {AssetDatabase.CreateAsset(candidate,NewBase);candidate=null;}
                    result.name="Shirt_31";
                    EditorUtility.CopySerialized(result,original);EditorUtility.SetDirty(original);
                    AssetDatabase.SaveAssetIfDirty(original);
                    Verify(result,AssetDatabase.LoadAssetAtPath<Mesh>(MeshPath));
                    log.AppendLine("Saved same existing active motion mesh GUID. Base source preserved; updated authoring mesh saved separately.");
                    SceneView.RepaintAll();
                }
                if(candidate)Object.DestroyImmediate(candidate);Object.DestroyImmediate(result);
                log.AppendLine("PASS");
            }catch(Exception e){log.AppendLine(e.ToString());Debug.LogException(e);}
            File.WriteAllText(Path.Combine(QA,action+".txt"),log.ToString());
        }
        [InitializeOnLoadMethod] static void Init(){EditorApplication.delayCall+=()=>
        {
            var p=Path.Combine(QA,"verify.request");
            if(!File.Exists(p))return;
            File.Delete(p);
            var log=new StringBuilder();
            try
            {
                JasonSecondaryMotionQA.Run(log,QA);
                var mesh=AssetDatabase.LoadAssetAtPath<Mesh>(MeshPath);
                var prefab=AssetDatabase.LoadAssetAtPath<GameObject>(JasonDeepPoseAudit.Prefab);
                var part=prefab.GetComponent<JasonSecondaryMotion>().garments.Single(x=>x.label=="Shirt_31");
                if(part.expected!=mesh||part.renderer.sharedMesh!=mesh)throw new Exception("Mesh reference mismatch.");
                var live=Resources.FindObjectsOfTypeAll<JasonSecondaryMotion>().Where(d=>d&&!EditorUtility.IsPersistent(d)&&d.gameObject.scene.isLoaded&&d.name=="Jason_Casual_Final");
                foreach(var l in live)
                {
                    var x=l.garments.Single(g=>g.label=="Shirt_31");
                    if(x.renderer.sharedMesh!=mesh||x.expected!=mesh)throw new Exception("Live mesh mismatch.");
                    log.AppendLine("Live jacket verified "+l.gameObject.scene.name);
                }
                log.AppendLine("PASS");
            }catch(Exception e){log.AppendLine(e.ToString());Debug.LogException(e);}
            File.WriteAllText(Path.Combine(QA,"verify.txt"),log.ToString());
        };}
        [MenuItem("Tools/OpenworldCrime/Characters/Preview Field Jacket Side Repair")]
        static void Preview()=>Run("preview");
    }
}
