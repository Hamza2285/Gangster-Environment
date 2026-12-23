using System;
using System.IO;
using System.Linq;
using System.Text;
using UnityEngine;
using UnityEditor;
namespace OpenworldCrime.EditorTools {
public static class Female025RigAudit {
 static string QA=>Path.Combine(JasonDeepPoseAudit.QA,"Female025Rig");
 [InitializeOnLoadMethod] static void Init(){EditorApplication.update+=Tick;}
 static void Tick(){string req=Path.Combine(QA,"audit.request");if(EditorApplication.isCompiling||EditorApplication.isUpdating||!File.Exists(req))return;File.Delete(req);try{var sb=new StringBuilder();var g=Resources.FindObjectsOfTypeAll<GameObject>().FirstOrDefault(x=>x.name=="025 (1)"&&x.scene.IsValid()&&x.scene.isLoaded&&!EditorUtility.IsPersistent(x));if(!g)throw new Exception("025 (1) not found");sb.AppendLine("root "+g.name+" "+g.transform.position+" "+g.transform.rotation+" "+g.transform.lossyScale);foreach(var t in g.GetComponentsInChildren<Transform>(true)){var mf=t.GetComponent<MeshFilter>();var sm=t.GetComponent<SkinnedMeshRenderer>();var m=mf?mf.sharedMesh:sm?sm.sharedMesh:null;if(m){var b=m.bounds;var ct=g.transform.InverseTransformPoint(t.TransformPoint(b.center));var bounds=new Bounds(ct,Vector3.zero);var verts=m.vertices;foreach(var v in verts)bounds.Encapsulate(g.transform.InverseTransformPoint(t.TransformPoint(v)));sb.AppendLine($"{t.name}: {(sm?"SKIN":"STATIC")} active={t.gameObject.activeInHierarchy} verts={m.vertexCount} bounds min={bounds.min:F4} max={bounds.max:F4} mesh={m.name} bones={(sm?sm.bones.Length:0)}");if(t.name=="Hand_L"||t.name=="Hand_R"||t.name=="Head"||t.name.Contains("TopBody")||t.name.Contains("BotBody")||t.name=="Boot_Main"){File.WriteAllLines(Path.Combine(QA,t.name+".csv"),verts.Select(v=>g.transform.InverseTransformPoint(t.TransformPoint(v))).Select(v=>$"{v.x:R},{v.y:R},{v.z:R}"));}}else sb.AppendLine("TRANSFORM "+t.name+" "+g.transform.InverseTransformPoint(t.position));}File.WriteAllText(Path.Combine(QA,"audit.txt"),sb.ToString());}catch(Exception ex){File.WriteAllText(Path.Combine(QA,"audit.txt"),ex.ToString());}}
}
}
