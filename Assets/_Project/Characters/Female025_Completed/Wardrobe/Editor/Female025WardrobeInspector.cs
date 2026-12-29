using UnityEditor;
using UnityEngine;
using System.Linq;
using Gamebox.Characters;
[CustomEditor(typeof(Female025Wardrobe))]
public class Female025WardrobeInspector : Editor {
 public override void OnInspectorGUI(){
  var w=(Female025Wardrobe)target;
  EditorGUILayout.LabelField("Female025 — Modular Wardrobe",EditorStyles.boldLabel);
  EditorGUILayout.HelpBox("Choose costumes; covered body areas are hidden automatically. Original body mesh stays intact.",MessageType.Info);
  foreach(var group in w.items.Where(i=>i!=null&&i.costume).GroupBy(i=>i.category)){
   EditorGUILayout.Space(4);EditorGUILayout.LabelField(group.Key,EditorStyles.boldLabel);
   foreach(var it in group){bool before=it.costume.activeSelf;bool val=EditorGUILayout.ToggleLeft(it.displayName.Replace("_"," "),before);
    if(val!=before){Undo.RegisterCompleteObjectUndo(w.items.Where(x=>x!=null&&x.costume).Select(x=>(UnityEngine.Object)x.costume).ToArray(),"Change Female025 outfit");w.SetCostume(it.displayName,val);EditorUtility.SetDirty(w);}
   }
  }
  EditorGUILayout.Space(5);EditorGUILayout.LabelField("Active body masks",w.ActiveMaskCount.ToString());
  if(GUILayout.Button("Refresh Body Mask"))w.Refresh(true);
  if(GUILayout.Button("Clear All Costumes")){Undo.RegisterCompleteObjectUndo(w.items.Where(x=>x!=null&&x.costume).Select(x=>(UnityEngine.Object)x.costume).ToArray(),"Clear Female025 outfit");foreach(var i in w.items)if(i.costume)i.costume.SetActive(false);w.Refresh(true);}
  EditorGUILayout.Space();DrawDefaultInspector();
 }
}

