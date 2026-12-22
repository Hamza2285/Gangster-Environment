using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine.Playables;
using UnityEngine.Animations;

namespace OpenworldCrime.EditorTools {
    // Conservative fit pass: only moves skin under a matching garment. Keeps all skin indices,
    // bind poses, bone weights, blend shapes, material slots, UVs and the skeleton.
    public static class JasonClothingFit {
        const string Root="Assets/_Project/Characters/Jason";
        const string Output=Root+"/FitTest";
        const float Search=.035f, Clearance=.003f, Maximum=.012f;
        static string QA => Path.Combine(Directory.GetParent(Application.dataPath).FullName,"JasonQA");
        [InitializeOnLoadMethod] static void OnLoad(){EditorApplication.delayCall+=()=>{if(File.Exists(Path.Combine(QA,"fit.request"))){File.Delete(Path.Combine(QA,"fit.request"));Run();}};}
        [MenuItem("Tools/OpenworldCrime/Characters/Create Jason Rig-Safe Fit Test")]
        public static void Run(){
            Directory.CreateDirectory(QA);
            var report=new StringBuilder();
            try{
                var source=AssetDatabase.LoadAssetAtPath<GameObject>(Root+"/Jason_Casual.prefab");
                var avatar=AssetDatabase.LoadAllAssetsAtPath(JasonModelSetup.ModelPath).OfType<Avatar>().FirstOrDefault(a=>a.isHuman&&a.isValid);
                var clip=AssetDatabase.LoadAllAssetsAtPath("Assets/Animation/idle.fbx").OfType<AnimationClip>().FirstOrDefault(c=>c.isHumanMotion&&!c.name.StartsWith("__"));
                if(!source||!avatar||!clip)throw new InvalidOperationException("Source prefab, valid humanoid avatar or humanoid idle unavailable.");
                using(var studio=new CharacterStudio(source)){
                    var model=studio.Model;
                    var parts=model.GetComponentsInChildren<SkinnedMeshRenderer>(true).ToDictionary(r=>r.name);
                    var active=parts.Values.Where(r=>r.gameObject.activeSelf).Select(r=>r.name).ToArray();
                    var garments=JasonWardrobeDesigns.All().Where(g=>g.category=="tops").ToArray();
                    var corrections=new Dictionary<SkinnedMeshRenderer,float[]>();
                    foreach(var g in garments)foreach(string name in g.skin.Where(n=>n.StartsWith("TopBody"))){
                        if(parts.TryGetValue(name,out var skin)&&skin.sharedMesh&&!corrections.ContainsKey(skin))corrections[skin]=new float[skin.sharedMesh.vertexCount];
                    }
                    // Capture delivered bind pose, then sample the same rig with Mixamo idle.
                    foreach(var r in parts.Values){r.gameObject.SetActive(true);r.updateWhenOffscreen=true;}
                    Measure(garments,parts,corrections);
                    var animator=model.GetComponent<Animator>()??model.AddComponent<Animator>();
                    animator.avatar=avatar;animator.applyRootMotion=false;animator.cullingMode=AnimatorCullingMode.AlwaysAnimate;
                    var graph=PlayableGraph.Create("Jason clothing fit");graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
                    try {
                        var anim=AnimationClipPlayable.Create(graph,clip);
                        AnimationPlayableOutput.Create(graph,"Idle",animator).SetSourcePlayable(anim);
                        graph.Play();
                        for(int f=0;f<5;f++){anim.SetTime(clip.length*f/5f);graph.Evaluate(0);Measure(garments,parts,corrections);}
                    } finally{graph.Destroy();}
                    // Do not save animated transforms. Start again from the original prefab.
                    var scene=EditorSceneManager.NewPreviewScene();
                    try {
                        var clean=(GameObject)PrefabUtility.InstantiatePrefab(source,scene);
                        var cleanParts=clean.GetComponentsInChildren<SkinnedMeshRenderer>(true).ToDictionary(r=>r.name);
                        JasonModelSetup.EnsureFolder(Output);
                        int changed=0;
                        foreach(var pair in corrections){
                            var r=cleanParts[pair.Key.name];var mesh=r.sharedMesh;var d=pair.Value;
                            if(!d.Any(x=>x>0.0005f)){report.AppendLine(r.name+": no measured intersections.");continue;}
                            var v=mesh.vertices;var normals=mesh.normals;
                            if(normals.Length!=v.Length)continue;
                            // Keep UV duplicates coincident, not split across seams.
                            var groups=new Dictionary<Vector3Int,List<int>>();
                            for(int i=0;i<v.Length;i++){
                                var key=Vector3Int.RoundToInt(v[i]*100000f);
                                if(!groups.TryGetValue(key,out var list))groups[key]=list=new List<int>();list.Add(i);
                            }
                            foreach(var group in groups.Values){
                                float max=group.Max(i=>d[i]);if(max<=.0005f)continue;
                                var n=group.Aggregate(Vector3.zero,(s,i)=>s+normals[i]).normalized;
                                // Convert world clearance to import-mesh units using the body bind scale.
                                var bw=mesh.boneWeights[group[0]];
                                float unit=(r.bones[bw.boneIndex0].localToWorldMatrix*mesh.bindposes[bw.boneIndex0]).MultiplyVector(n).magnitude;
                                if(unit<.000001f)continue;
                                foreach(int i in group)v[i]-=n*max/unit;
                            }
                            var copy=UnityEngine.Object.Instantiate(mesh);copy.name=mesh.name+"_Fit";
                            copy.vertices=v;copy.RecalculateBounds();
                            var path=Output+"/"+r.name+"_Fit.asset";
                            var prev=AssetDatabase.LoadAssetAtPath<Mesh>(path);
                            if(prev){EditorUtility.CopySerialized(copy,prev);UnityEngine.Object.DestroyImmediate(copy);copy=prev;}else AssetDatabase.CreateAsset(copy,path);
                            r.sharedMesh=copy;
                            report.AppendLine($"{r.name}: {d.Count(x=>x>.0005f)} vertices with clearance correction; max {d.Max()*1000:F1} mm.");
                            changed++;
                        }
                        // The original prefab remains unchanged. Keep options and rig intact.
                        PrefabUtility.SaveAsPrefabAsset(clean,Output+"/Jason_Casual_FitTest.prefab");
                        AssetDatabase.SaveAssets();
                        report.AppendLine("Corrected mesh copies: "+changed+"; original prefab and source FBX unchanged.");
                    } finally{EditorSceneManager.ClosePreviewScene(scene);}
                }
            } catch(Exception e){report.AppendLine(e.ToString());}
            File.WriteAllText(Path.Combine(QA,"fit-report.txt"),report.ToString());Debug.Log(report.ToString());
        }
        static void Measure(JasonWardrobeDesigns.Garment[] garments,Dictionary<string,SkinnedMeshRenderer> parts,Dictionary<SkinnedMeshRenderer,float[]> edits){
            foreach(var g in garments){
                var surfaces=new List<Surface>();
                foreach(string name in g.meshes)if(parts.TryGetValue(name,out var cloth)&&cloth.sharedMesh)surfaces.Add(new Surface(cloth));
                foreach(string name in g.skin)if(parts.TryGetValue(name,out var body)&&edits.TryGetValue(body,out var target)){
                    var temp=new Mesh();body.BakeMesh(temp);
                    var verts=temp.vertices;var normals=temp.normals;
                    for(int i=0;i<verts.Length&&i<target.Length&&i<normals.Length;i++){
                        Vector3 pos=body.transform.TransformPoint(verts[i]),n=body.transform.TransformDirection(normals[i]).normalized;
                        foreach(var s in surfaces)if(s.Gap(pos,n,out float gap)&&gap<Clearance&&gap>-Maximum)
                            target[i]=Mathf.Max(target[i],Mathf.Min(Maximum,Clearance-gap));
                    }
                    UnityEngine.Object.DestroyImmediate(temp);
                }
            }
        }
        internal sealed class Surface{
            readonly Vector3[] v,n;readonly int[] tri;
            readonly Dictionary<Vector3Int,List<int>> cells=new Dictionary<Vector3Int,List<int>>();
            const float Cell=.05f;
            static Vector3Int Key(Vector3 p)=>Vector3Int.FloorToInt(p/Cell);
            public Surface(SkinnedMeshRenderer r){
                var m=new Mesh();r.BakeMesh(m);
                v=m.vertices;n=m.normals;tri=m.triangles;
                for(int i=0;i<v.Length;i++){v[i]=r.transform.TransformPoint(v[i]);n[i]=r.transform.TransformDirection(n[i]).normalized;}
                for(int t=0;t<tri.Length;t+=3){
                    var a=v[tri[t]];var b=v[tri[t+1]];var c=v[tri[t+2]];
                    var lo=Key(Vector3.Min(a,Vector3.Min(b,c))-Vector3.one*Search);var hi=Key(Vector3.Max(a,Vector3.Max(b,c))+Vector3.one*Search);
                    for(int x=lo.x;x<=hi.x;x++)for(int y=lo.y;y<=hi.y;y++)for(int z=lo.z;z<=hi.z;z++){
                        var k=new Vector3Int(x,y,z);if(!cells.TryGetValue(k,out var list))cells[k]=list=new List<int>();list.Add(t);
                    }
                }
                UnityEngine.Object.DestroyImmediate(m);
            }
            public bool Gap(Vector3 p,Vector3 normal,out float gap){
                gap=Search;if(!cells.TryGetValue(Key(p),out var list))return false;
                bool found=false;
                foreach(int t in list){
                    int ia=tri[t],ib=tri[t+1],ic=tri[t+2];var a=v[ia];var e1=v[ib]-a;var e2=v[ic]-a;
                    var h=Vector3.Cross(normal,e2);float det=Vector3.Dot(e1,h);if(Mathf.Abs(det)<1e-8f)continue;
                    var s=p-a;float u=Vector3.Dot(s,h)/det;var q=Vector3.Cross(s,e1);float w=Vector3.Dot(normal,q)/det;
                    // Avoid altering skin at garment openings or on grazing opposite faces.
                    if(u<.03f||w<.03f||u+w>.97f)continue;
                    if(Vector3.Dot(normal,(n[ia]*(1-u-w)+n[ib]*u+n[ic]*w).normalized)<.6f)continue;
                    float d=Vector3.Dot(e2,q)/det;if(Mathf.Abs(d)>=Mathf.Abs(gap))continue;
                    gap=d;found=true;
                }
                return found;
            }
        }
    }
}

