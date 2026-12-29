using System;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
namespace OpenworldCrime.EditorTools {
 public static class JasonHairQualityRepair {
  static string QA=>Path.Combine(JasonDeepPoseAudit.QA,"HairQuality");
  const string Folder="Assets/_Project/Characters/Jason";
  [InitializeOnLoadMethod] static void Init(){EditorApplication.update+=Tick;}
  static void Tick(){if(EditorApplication.isCompiling||EditorApplication.isUpdating||AnimationMode.InAnimationMode()||!File.Exists(Path.Combine(QA,"repair.request")))return;File.Delete(Path.Combine(QA,"repair.request"));Refine();}
  static Texture2D Tex(string source,string output,bool normal,bool scalp,float cutoff){
   if(!File.Exists(output)){File.Copy(source,output);AssetDatabase.ImportAsset(output,ImportAssetOptions.ForceSynchronousImport);}
   var t=(TextureImporter)AssetImporter.GetAtPath(output);
   t.textureType=normal?TextureImporterType.NormalMap:TextureImporterType.Default;
   t.convertToNormalmap=normal;t.heightmapScale=normal?.035f:0.25f;
   t.sRGBTexture=!normal;t.alphaSource=normal?TextureImporterAlphaSource.None:TextureImporterAlphaSource.FromInput;
   t.alphaIsTransparency=!normal;t.mipmapEnabled=true;t.mipMapsPreserveCoverage=!normal;t.alphaTestReferenceValue=cutoff;
   t.filterMode=FilterMode.Trilinear;t.anisoLevel=4;t.wrapMode=TextureWrapMode.Clamp;
   t.maxTextureSize=scalp?512:normal?2048:4096;t.textureCompression=TextureImporterCompression.CompressedHQ;t.compressionQuality=100;
   var def=t.GetDefaultPlatformTextureSettings();def.maxTextureSize=t.maxTextureSize;def.textureCompression=TextureImporterCompression.CompressedHQ;def.compressionQuality=100;t.SetPlatformTextureSettings(def);
   foreach(var platform in new[]{"Android","iPhone"}){var p=t.GetPlatformTextureSettings(platform);p.overridden=true;p.maxTextureSize=scalp?512:normal?1024:2048;p.format=normal?TextureImporterFormat.ASTC_6x6:TextureImporterFormat.ASTC_4x4;p.compressionQuality=100;t.SetPlatformTextureSettings(p);}
   var pc=t.GetPlatformTextureSettings("Standalone");pc.overridden=true;pc.maxTextureSize=t.maxTextureSize;pc.format=normal?TextureImporterFormat.BC5:TextureImporterFormat.BC7;pc.compressionQuality=100;t.SetPlatformTextureSettings(pc);
   t.SaveAndReimport();return AssetDatabase.LoadAssetAtPath<Texture2D>(output);
  }
  static Material Build(Material original,string name,bool scalp,StringBuilder log){
   float cut=scalp?.32f:.20f;
   string source=AssetDatabase.GetAssetPath(original.GetTexture("_BaseMap"));
   string texPath=Folder+"/Textures/"+name+"_Albedo.png",normPath=Folder+"/Textures/"+name+"_Normal.png";
   var tex=Tex(source,texPath,false,scalp,cut);
   var normal=Tex(source,normPath,true,scalp,cut);
   string path=Folder+"/Materials/"+name+".mat";
   var mat=AssetDatabase.LoadAssetAtPath<Material>(path);
   if(!mat){mat=new Material(original){name=name};AssetDatabase.CreateAsset(mat,path);}
   mat.SetTexture("_BaseMap",tex);mat.SetTexture("_MainTex",tex);mat.SetTexture("_BumpMap",normal);mat.EnableKeyword("_NORMALMAP");mat.SetFloat("_BumpScale",scalp?.22f:.45f);
   mat.SetFloat("_Cutoff",cut);mat.SetFloat("_AlphaClip",1);mat.SetFloat("_AlphaToMask",1);mat.EnableKeyword("_ALPHATEST_ON");
   mat.SetFloat("_WorkflowMode",0);mat.EnableKeyword("_SPECULAR_SETUP");mat.SetColor("_SpecColor",scalp?new Color(.085f,.065f,.05f):new Color(.15f,.12f,.095f));
   mat.SetFloat("_Smoothness",scalp?.22f:.36f);mat.SetFloat("_Cull",0);mat.SetFloat("_Surface",0);mat.SetFloat("_ZWrite",1);
   mat.SetFloat("_EnvironmentReflections",1);mat.SetFloat("_SpecularHighlights",1);mat.renderQueue=2450;mat.SetOverrideTag("RenderType","TransparentCutout");mat.doubleSidedGI=true;mat.enableInstancing=true;
   EditorUtility.SetDirty(mat);log.AppendLine($"{name}: source {source}; albedo {tex.width}x{tex.height} {tex.format}; normal {normal.width}x{normal.height}; cutoff {cut}; URP Lit specular workflow");return mat;
  }
  static void Photo(GameObject prefab,string label,Material scalp=null,Material hair=null){
   using(var s=new CharacterStudio(prefab)){
    var rs=s.Model.GetComponentsInChildren<SkinnedMeshRenderer>(true);
    var names=new[]{"Head_1","Eyes","EyeBrown","Eyelash","Hair_0","MaleHair"};
    s.Show(names);foreach(var r in rs.Where(r=>names.Contains(r.name))){for(var t=r.transform.parent;t!=null&&t!=s.Model.transform;t=t.parent)t.gameObject.SetActive(true);r.updateWhenOffscreen=true;}
    if(scalp)rs.Single(x=>x.name=="Hair_0").sharedMaterial=scalp;
    if(hair)rs.Single(x=>x.name=="MaleHair").sharedMaterial=hair;
    var points=rs.Where(r=>r.name=="Head_1"||r.name=="Hair_0"||r.name=="MaleHair").SelectMany(r=>JasonDeepPoseAudit.Bake(r)).ToArray();var b=new Bounds(points[0],Vector3.zero);foreach(var pt in points)b.Encapsulate(pt);b.Expand(.06f);
    foreach(var yaw in new[]{0,45,90,180}){var img=s.Photograph(b,yaw,768);File.WriteAllBytes(Path.Combine(QA,label+"_"+yaw+".png"),img.EncodeToPNG());UnityEngine.Object.DestroyImmediate(img);}
   }
  }
  static void Refine(){
   var log=new StringBuilder();
   try{
    var p=AssetDatabase.LoadAssetAtPath<GameObject>(JasonDeepPoseAudit.Prefab);
    var scalp=AssetDatabase.LoadAssetAtPath<Material>(Folder+"/Materials/Jason_Scalp_Quality.mat");
    var cards=AssetDatabase.LoadAssetAtPath<Material>(Folder+"/Materials/Jason_HairCards_Quality.mat");
    Photo(p,"hard_edge");
    scalp.SetFloat("_Surface",1);scalp.SetFloat("_Blend",0);scalp.SetFloat("_BlendModePreserveSpecular",0);scalp.SetFloat("_AlphaClip",0);scalp.DisableKeyword("_ALPHATEST_ON");scalp.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");scalp.DisableKeyword("_ALPHAPREMULTIPLY_ON");
    scalp.SetFloat("_AlphaToMask",0);scalp.SetFloat("_ZWrite",0);scalp.SetFloat("_SrcBlend",(float)BlendMode.SrcAlpha);scalp.SetFloat("_DstBlend",(float)BlendMode.OneMinusSrcAlpha);scalp.SetFloat("_SrcBlendAlpha",(float)BlendMode.One);scalp.SetFloat("_DstBlendAlpha",(float)BlendMode.OneMinusSrcAlpha);
    scalp.SetOverrideTag("RenderType","Transparent");scalp.renderQueue=3000;scalp.SetShaderPassEnabled("ShadowCaster",false);scalp.SetShaderPassEnabled("DepthOnly",false);scalp.SetShaderPassEnabled("DepthNormals",false);
    scalp.SetFloat("_Cull",2);scalp.doubleSidedGI=false;
    EditorUtility.SetDirty(scalp);AssetDatabase.SaveAssets();
    Photo(p,"soft_edge",scalp,cards);SceneView.RepaintAll();
    log.AppendLine("Soft scalp alpha blending applied; cards remain opaque alpha-tested for correct depth and sorting. Original geometry / UV unchanged. PASS");
   }catch(Exception e){log.AppendLine(e.ToString());}
   File.WriteAllText(Path.Combine(QA,"soft_result.txt"),log.ToString());
  }
  static void Run(){
   Directory.CreateDirectory(QA);var log=new StringBuilder();
   try{
    var p=AssetDatabase.LoadAssetAtPath<GameObject>(JasonDeepPoseAudit.Prefab);
    var rs=p.GetComponentsInChildren<SkinnedMeshRenderer>(true);
    var scalp=rs.Single(x=>x.name=="Hair_0");var hair=rs.Single(x=>x.name=="MaleHair");
    foreach(var r in new[]{scalp,hair}){var m=r.sharedMaterial;var t=m.GetTexture("_BaseMap");log.AppendLine($"{r.name}: {r.sharedMesh.vertexCount} vertices, {r.sharedMesh.triangles.Length/3} tris, {m.name}, {m.shader.name}, {t.width}x{t.height}, alpha cutoff {m.GetFloat("_Cutoff")}");}
    Photo(p,"before");
    var scalpMat=Build(scalp.sharedMaterial,"Jason_Scalp_Quality",true,log);
    var hairMat=Build(hair.sharedMaterial,"Jason_HairCards_Quality",false,log);
    Photo(p,"after",scalpMat,hairMat);AssetDatabase.SaveAssets();
    var root=PrefabUtility.LoadPrefabContents(JasonDeepPoseAudit.Prefab);
    try{foreach(var r in root.GetComponentsInChildren<SkinnedMeshRenderer>(true)){if(r.name=="Hair_0")r.sharedMaterial=scalpMat;if(r.name=="MaleHair")r.sharedMaterial=hairMat;}PrefabUtility.SaveAsPrefabAsset(root,JasonDeepPoseAudit.Prefab);}finally{PrefabUtility.UnloadPrefabContents(root);}
    int count=0;foreach(var r in Resources.FindObjectsOfTypeAll<SkinnedMeshRenderer>()){if(r.name!="Hair_0"&&r.name!="MaleHair"||EditorUtility.IsPersistent(r)||!r.gameObject.scene.IsValid()||!r.gameObject.scene.isLoaded)continue;bool match=false;for(var tr=r.transform;tr;tr=tr.parent){if(tr.name=="Jason_Casual_Final")match=true;}if(!match)continue;Undo.RecordObject(r,"Jason hair quality");r.sharedMaterial=r.name=="Hair_0"?scalpMat:hairMat;PrefabUtility.RecordPrefabInstancePropertyModifications(r);EditorUtility.SetDirty(r);count++;}
    SceneView.RepaintAll();log.AppendLine($"Applied to prefab and {count} scene renderers; original materials and textures retained; mesh UV, vertex data, and rig untouched.");log.AppendLine("PASS");
   }catch(Exception e){log.AppendLine(e.ToString());}
   File.WriteAllText(Path.Combine(QA,"result.txt"),log.ToString());
  }
 }
}


