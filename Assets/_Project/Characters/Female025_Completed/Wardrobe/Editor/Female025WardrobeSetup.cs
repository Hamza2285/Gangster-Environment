using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;
using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Text;
using Gamebox.Characters;

internal static class Female025WardrobeSetup {
 const string Base="Assets/_Project/Characters/Female025_Completed/";
 const string Folder=Base+"Wardrobe/";
 const string Model=Base+"Female025_Completed.fbx";
 const string WardrobeModel=Folder+"Female025_Wardrobe.fbx";
 const string QA="JasonQA/Female025Wardrobe/";
 [Serializable] class Manifest {public ItemData[] items;public int maskSize;}
 [Serializable] class ItemData {public string category,name,mask;public PartData[] parts;}
 [Serializable] class PartData {public string source,mesh;public int triangles,corrected;public float max_move;}
 [InitializeOnLoadMethod] static void Init(){EditorApplication.update+=Tick;}
 static void Tick(){if(EditorApplication.isCompiling||EditorApplication.isUpdating||!File.Exists(QA+"request.txt"))return;try{File.Delete(QA+"request.txt");}catch(IOException){return;} Run();}
 static Material MakeMaterial(string name,Material old=null){
  string path=Folder+"Materials/"+name+".mat";var m=AssetDatabase.LoadAssetAtPath<Material>(path);
  if(m==null){m=old?new Material(old):new Material(Shader.Find("Universal Render Pipeline/Lit"));m.name=name;AssetDatabase.CreateAsset(m,path);}
  return m;
 }
 static Texture2D TextureFor(string mat){
  string n=mat;
  if(n=="MI_Glass")return null;
  if(n.EndsWith(".001"))n=n.Substring(0,n.Length-4);
  // Blender importer preserves source material names; use the source 025 texture assets unchanged.
  var assets=AssetDatabase.FindAssets("t:Texture2D",new[]{"Assets/025.fbm"});
  foreach(var guid in assets){string p=AssetDatabase.GUIDToAssetPath(guid);if(string.Equals(Path.GetFileNameWithoutExtension(p),n,StringComparison.OrdinalIgnoreCase))return AssetDatabase.LoadAssetAtPath<Texture2D>(p);}
  return null;
 }
 static Material OutfitMaterial(Material source){
  string n=source?source.name:"Unassigned";var result=MakeMaterial("Female025_Mat_"+n,source);
  result.shader=Shader.Find("Universal Render Pipeline/Lit");var tex=TextureFor(n);
  if(!tex&&source&&source.HasProperty("_BaseMap"))tex=source.GetTexture("_BaseMap") as Texture2D;
  if(tex)result.SetTexture("_BaseMap",tex);
  result.SetColor("_BaseColor",n=="MI_Glass"?new Color(.12f,.14f,.16f,.45f):n=="T_Hair_Alpha"?new Color(.20f,.10f,.045f,1):Color.white);result.DisableKeyword("_EMISSION");result.SetColor("_EmissionColor",Color.black);
  result.SetFloat("_Metallic",0);result.SetFloat("_Smoothness",n=="MI_Glass"?.8f:.27f);
  bool hair=n.IndexOf("Hair",StringComparison.OrdinalIgnoreCase)>=0;
  bool glass=n=="MI_Glass";
  result.SetFloat("_AlphaClip",hair?1:0);result.SetFloat("_Cutoff",.42f);result.SetFloat("_Cull",hair||glass||n.Contains("Shirt")||n.Contains("Coat")||n.Contains("Boots")?0:2);
  result.SetFloat("_Surface",glass?1:0);result.SetFloat("_ZWrite",glass?0:1);result.SetFloat("_SrcBlend",glass?5:1);result.SetFloat("_DstBlend",glass?10:0);result.SetFloat("_SrcBlendAlpha",1);result.SetFloat("_DstBlendAlpha",glass?10:0);
  if(hair)result.EnableKeyword("_ALPHATEST_ON");else result.DisableKeyword("_ALPHATEST_ON");
  if(glass)result.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");else result.DisableKeyword("_SURFACE_TYPE_TRANSPARENT");
  result.SetOverrideTag("RenderType",glass?"Transparent":hair?"TransparentCutout":"Opaque");result.renderQueue=glass?3000:hair?2450:2000;
  result.SetShaderPassEnabled("ShadowCaster",!glass);EditorUtility.SetDirty(result);AssetDatabase.SaveAssetIfDirty(result);return result;
 }
 static Texture2D ImportMask(string name,int size){
  string p=Folder+"Masks/"+name+".png";var im=AssetImporter.GetAtPath(p) as TextureImporter;if(!im)throw new Exception("Missing "+p);
  im.sRGBTexture=false;im.isReadable=true;im.mipmapEnabled=false;im.npotScale=TextureImporterNPOTScale.None;im.wrapMode=TextureWrapMode.Clamp;im.filterMode=FilterMode.Bilinear;im.maxTextureSize=1024;im.textureCompression=TextureImporterCompression.Uncompressed;
  var ps=im.GetDefaultPlatformTextureSettings();ps.format=TextureImporterFormat.R8;ps.maxTextureSize=1024;im.SetPlatformTextureSettings(ps);im.SaveAndReimport();var mask=AssetDatabase.LoadAssetAtPath<Texture2D>(p);if(mask.width!=size||mask.height!=size)throw new Exception("Mask dimensions "+name+" "+mask.width);return mask;
 }
 static Transform Find(Transform t,string n)=>t.GetComponentsInChildren<Transform>(true).FirstOrDefault(x=>x.name==n);
 static void Unpack(GameObject go){if(PrefabUtility.IsPartOfPrefabInstance(go))PrefabUtility.UnpackPrefabInstance(go,PrefabUnpackMode.Completely,InteractionMode.AutomatedAction);}
 static Female025Wardrobe Configure(GameObject target,GameObject wardrobePrefab,Manifest mf,Dictionary<string,Texture2D> masks,Dictionary<string,Material[]> mats,Material bodyMat,Material lashMat,StringBuilder report){
  var body=Find(target.transform,"Female025_CompleteBody").GetComponent<Renderer>();body.sharedMaterial=bodyMat;
  var lash=Find(target.transform,"Female025_Eyelashes");if(lash&&lashMat){var r=lash.GetComponent<Renderer>();r.sharedMaterial=lashMat;r.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;}
  var prior=target.transform.Find("Wardrobe");if(prior)Undo.DestroyObjectImmediate(prior.gameObject);
  var w=(GameObject)PrefabUtility.InstantiatePrefab(wardrobePrefab,target.scene);Unpack(w);
  w.name="Wardrobe";w.transform.SetParent(target.transform,false);w.transform.localPosition=Vector3.zero;w.transform.localRotation=Quaternion.Euler(-90f,0f,0f);w.transform.localScale=Vector3.one*100f;
  var list=new List<Female025Wardrobe.Item>();
  foreach(var it in mf.items){
   var group=Find(w.transform,it.name);if(!group)throw new Exception("Missing outfit "+it.name);
   foreach(var part in it.parts){var obj=Find(group,part.mesh);if(!obj)throw new Exception("Missing "+part.mesh);var renderer=obj.GetComponent<Renderer>();renderer.sharedMaterials=mats[part.source];}
   list.Add(new Female025Wardrobe.Item{category=it.category,displayName=it.name,costume=group.gameObject,bodyMask=string.IsNullOrEmpty(it.mask)?null:masks[it.mask]});
   bool on=it.name=="Shirt_A"||it.name=="Jeans"||it.name=="Boots"||it.name=="Hair_Long";group.gameObject.SetActive(on);
  }
  var controller=target.GetComponent<Female025Wardrobe>();if(!controller)controller=Undo.AddComponent<Female025Wardrobe>(target);controller.body=body;controller.items=list.ToArray();controller.Refresh(true);
  // Ensure the garment imported scale is consistent with full body.
  report.AppendLine("Target "+target.name+" body "+body.bounds+"; wardrobe "+w.GetComponentsInChildren<Renderer>(true).Length+" renderers; default masks "+controller.ActiveMaskCount);
  foreach(var item in controller.items){var rr=item.costume.GetComponentsInChildren<Renderer>(true);var bb=rr[0].bounds;foreach(var r in rr)bb.Encapsulate(r.bounds);report.AppendLine(item.category+"/"+item.displayName+" parts "+rr.Length+" bounds "+bb);}
  return controller;
 }
 static void Run(){
 var report=new StringBuilder();
 try{
  AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
  var mf=JsonUtility.FromJson<Manifest>(File.ReadAllText(Folder+"WardrobeManifest.json"));
  var source=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/025.fbx");
  var sourceRenderers=source.GetComponentsInChildren<Renderer>(true);
  var mats=new Dictionary<string,Material[]>();
  foreach(var part in mf.items.SelectMany(x=>x.parts).GroupBy(x=>x.source).Select(x=>x.First())){
   var r=sourceRenderers.FirstOrDefault(x=>x.name==part.source);
   if(!r)throw new Exception("Source renderer missing "+part.source);
   mats[part.source]=r.sharedMaterials.Select(OutfitMaterial).ToArray();
   report.AppendLine("SOURCE "+part.source+" mats "+string.Join(",",mats[part.source].Select(x=>x.name+":"+(x.GetTexture("_BaseMap")?x.GetTexture("_BaseMap").name:"none"))));
  }
  var masks=new Dictionary<string,Texture2D>();foreach(var it in mf.items)if(!string.IsNullOrEmpty(it.mask))masks[it.mask]=ImportMask(it.mask,mf.maskSize);
  var oldBody=AssetDatabase.LoadAssetAtPath<Material>(Base+"Materials/Female025_Body_Atlas.mat");
  var shader=Shader.Find("Gamebox/Characters/Female025 Body Masked Lit");if(!shader)throw new Exception("Body mask shader not found");
  if(ShaderUtil.ShaderHasError(shader))throw new Exception("Body mask shader has compilation errors");
  var bodyMat=MakeMaterial("Female025_Mat_BodyMasked",oldBody);bodyMat.shader=shader;bodyMat.CopyPropertiesFromMaterial(oldBody);bodyMat.SetFloat("_AlphaClip",1);bodyMat.SetFloat("_Cutoff",.5f);bodyMat.EnableKeyword("_ALPHATEST_ON");bodyMat.SetOverrideTag("RenderType","TransparentCutout");bodyMat.SetTexture("_WardrobeMask",Texture2D.whiteTexture);bodyMat.renderQueue=2450;EditorUtility.SetDirty(bodyMat);AssetDatabase.SaveAssetIfDirty(bodyMat);
  var lashMat=AssetDatabase.LoadAssetAtPath<Material>(Base+"Materials/Female025_Lash_Brow.mat");
  var bodyPrefab=AssetDatabase.LoadAssetAtPath<GameObject>(Model);var wardrobePrefab=AssetDatabase.LoadAssetAtPath<GameObject>(WardrobeModel);
  if(!bodyPrefab||!wardrobePrefab)throw new Exception("Missing target or wardrobe FBX");
  // Build a reusable, clean prefab at origin; never replace source model.
  var temp=(GameObject)PrefabUtility.InstantiatePrefab(bodyPrefab);Unpack(temp);temp.name="Female025_Completed";temp.transform.position=Vector3.zero;temp.transform.rotation=Quaternion.identity;temp.transform.localScale=Vector3.one;
  var controller=Configure(temp,wardrobePrefab,mf,masks,mats,bodyMat,lashMat,report);
  string prefabPath=Folder+"Female025_Completed_Wardrobe.prefab";PrefabUtility.SaveAsPrefabAsset(temp,prefabPath);UnityEngine.Object.DestroyImmediate(temp);
  // Update existing scene character only, not the source 025 or Jason characters.
  var targets=Resources.FindObjectsOfTypeAll<GameObject>().Where(g=>!EditorUtility.IsPersistent(g)&&g.scene.IsValid()&&g.scene.isLoaded&&g.name=="Female025_Completed"&&Find(g.transform,"Female025_CompleteBody")!=null).ToArray();
  foreach(var t in targets){Undo.RegisterFullObjectHierarchyUndo(t,"Configure Female025 wardrobe");var c=Configure(t,wardrobePrefab,mf,masks,mats,bodyMat,lashMat,report);c.Refresh(true);EditorSceneManager.MarkSceneDirty(t.scene);Selection.activeGameObject=t;EditorGUIUtility.PingObject(t);}
  AssetDatabase.SaveAssets();report.AppendLine("Prefab "+prefabPath+"; items "+mf.items.Length+" masks "+masks.Count+"; live targets "+targets.Length);report.AppendLine("PASS");
 }catch(Exception e){report.AppendLine(e.ToString());}
 File.WriteAllText(QA+"result.txt",report.ToString());
 }
}



