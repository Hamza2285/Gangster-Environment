using System;
using UnityEngine;
using UnityEditor;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Text;
namespace OpenworldCrime.EditorTools{
public static class JasonSeamSurvey{
 const string Source="Assets/_Project/Characters/Jason/FitTest/Jason_Casual_FitTest.prefab";
 static string QA=>Path.Combine(Directory.GetParent(Application.dataPath).FullName,"JasonQA");
 [InitializeOnLoadMethod]static void Init(){EditorApplication.delayCall+=()=>{var f=Path.Combine(QA,"seams.request");if(File.Exists(f)){File.Delete(f);Run();}};}
 [MenuItem("Tools/OpenworldCrime/Characters/Survey Jason Mesh Seams")]
 public static void Run(){
  var report=new StringBuilder();
  try{using(var studio=new CharacterStudio(AssetDatabase.LoadAssetAtPath<GameObject>(Source))){
   var parts=studio.Model.GetComponentsInChildren<SkinnedMeshRenderer>(true);
   foreach(var r in parts){
    if(!r.sharedMesh)continue;
    r.gameObject.SetActive(true);
    var loops=Read(r);
    report.AppendLine(r.name+" loops="+loops.Count);
    foreach(var l in loops.OrderByDescending(l=>l.Count).Take(12)){
     var center=l.Aggregate(Vector3.zero,(s,p)=>s+p)/l.Count;
     float radial=l.Max(p=>Vector3.Distance(center,p));
     report.AppendLine($"    {l.Count} pts  center {center.x:F4},{center.y:F4},{center.z:F4} radius {radial:F4}");
    }
   }
  }}catch(Exception e){report.AppendLine(e.ToString());}
  File.WriteAllText(Path.Combine(QA,"seam-survey.txt"),report.ToString());
 }
 public static List<List<Vector3>> Read(SkinnedMeshRenderer r){
  var mesh=new Mesh(); r.BakeMesh(mesh);
  var vertices=mesh.vertices.Select(v=>r.transform.TransformPoint(v)).ToArray();var triangles=mesh.triangles;
  UnityEngine.Object.DestroyImmediate(mesh);
  var unique=new Dictionary<Vector3Int,int>();var points=new List<Vector3>();var map=new int[vertices.Length];
  for(int i=0;i<vertices.Length;i++){var k=Vector3Int.RoundToInt(vertices[i]*10000f);if(!unique.TryGetValue(k,out int index)){index=points.Count;unique[k]=index;points.Add(vertices[i]);}map[i]=index;}
  var edge=new Dictionary<(int,int),int>();void Add(int i,int j){i=map[i];j=map[j];if(i==j)return;if(i>j)(i,j)=(j,i);var k=(i,j);edge.TryGetValue(k,out int n);edge[k]=n+1;}
  for(int i=0;i<triangles.Length;i+=3){Add(triangles[i],triangles[i+1]);Add(triangles[i+1],triangles[i+2]);Add(triangles[i+2],triangles[i]);}
  var adj=new Dictionary<int,List<int>>();foreach(var e in edge.Where(e=>e.Value==1)){var(a,b)=e.Key;if(!adj.ContainsKey(a))adj[a]=new List<int>();if(!adj.ContainsKey(b))adj[b]=new List<int>();adj[a].Add(b);adj[b].Add(a);}
  var visited=new HashSet<int>();var loops=new List<List<Vector3>>();foreach(var start in adj.Keys){if(visited.Contains(start))continue;var q=new Queue<int>();q.Enqueue(start);visited.Add(start);var group=new List<Vector3>();while(q.Count>0){int i=q.Dequeue();group.Add(points[i]);foreach(int j in adj[i])if(visited.Add(j))q.Enqueue(j);}if(group.Count>=3)loops.Add(group);}
  return loops;
 }
}
}
