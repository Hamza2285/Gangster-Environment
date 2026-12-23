using System;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object=UnityEngine.Object;

namespace OpenworldCrime.EditorTools
{
    internal static class JasonClassicHairInstall
    {
        const string Prefab=JasonDeepPoseAudit.Prefab;
        const string Folder="Assets/_Project/Characters/Jason/";
        static string QA=>Path.Combine(JasonDeepPoseAudit.QA,"WaveFit");
        [InitializeOnLoadMethod] static void Init(){EditorApplication.delayCall+=()=>{
            var f=Path.Combine(QA,"classic.request");
            if(!File.Exists(f))return;
            File.Delete(f);Install();
        };}
        [MenuItem("Tools/OpenworldCrime/Characters/Restore Jason Classic Hair")]
        static void Install()
        {
            var log=new StringBuilder();
            try
            {
                if(EditorApplication.isPlayingOrWillChangePlaymode||AnimationMode.InAnimationMode())throw new Exception("Stop animation first.");
                var p=AssetDatabase.LoadAssetAtPath<GameObject>(Prefab);
                var old=AssetDatabase.LoadAssetAtPath<Mesh>(Folder+"SecondaryMotion/MaleHair.asset");
                var mat=AssetDatabase.LoadAssetAtPath<Material>(Folder+"MobileHair/Jason_Strands_Mobile.mat");
                if(!old||!mat||old.blendShapeCount!=2)throw new Exception("Original style missing");
                var backup=Path.Combine(QA,"before-classic.prefab.bak");
                if(!File.Exists(backup))File.Copy(Prefab,backup);
                var root=PrefabUtility.LoadPrefabContents(Prefab);
                try{
                    var fit=root.GetComponent<JasonHairCapFit>();
                    var driver=root.GetComponent<JasonSecondaryMotion>();
                    var wave=fit.hair;
                    var scalp=wave.transform.parent.Find("Hair_0").GetComponent<SkinnedMeshRenderer>();
                    var existing=wave.transform.parent.Find("MaleHair_Classic");
                    var classic=existing?existing.GetComponent<SkinnedMeshRenderer>():Object.Instantiate(wave.gameObject,wave.transform.parent,false).GetComponent<SkinnedMeshRenderer>();
                    classic.name="MaleHair_Classic";classic.sharedMesh=old;classic.sharedMaterial=mat;
                    classic.quality=SkinQuality.Bone1;
                    for(int i=0;i<old.blendShapeCount;i++)classic.SetBlendShapeWeight(i,0);
                    fit.classicHair=classic;fit.classicScalp=scalp;
                    fit.SetStyle(JasonHairCapFit.HairStyle.Wavy);
                    var entry=new JasonSecondaryMotion.Part{label=classic.name,renderer=classic,expected=old,first=old.GetBlendShapeIndex(JasonSecondaryMotion.First),second=old.GetBlendShapeIndex(JasonSecondaryMotion.Second),hair=true,strength=.82f};
                    driver.garments=driver.garments.Where(x=>x.renderer!=classic).Append(entry).ToArray();
                    PrefabUtility.SaveAsPrefabAsset(root,Prefab,out bool ok);
                    if(!ok)throw new Exception("Prefab save");
                }finally{PrefabUtility.UnloadPrefabContents(root);}
                p=AssetDatabase.LoadAssetAtPath<GameObject>(Prefab);
                var saved=p.GetComponent<JasonHairCapFit>();
                if(!saved.HasClassic || saved.classicHair.sharedMesh!=old || saved.classicHair.sharedMaterial!=mat ||
                    !saved.classicHair.bones.SequenceEqual(saved.hair.bones) ||
                    !p.GetComponent<JasonSecondaryMotion>().garments.Any(g=>g.renderer==saved.classicHair&&g.expected==old))
                    throw new Exception("Prefab verification");
                log.AppendLine("Original classic mesh, texture, skinning and two motion shapes restored.");
                foreach(var driver in Resources.FindObjectsOfTypeAll<JasonSecondaryMotion>())
                {
                    if(!driver || EditorUtility.IsPersistent(driver)||!driver.gameObject.scene.isLoaded||EditorSceneManager.IsPreviewScene(driver.gameObject.scene)||
                        PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(driver.gameObject)!=Prefab)continue;
                    var fit=driver.GetComponent<JasonHairCapFit>();
                    var classic=driver.GetComponentsInChildren<SkinnedMeshRenderer>(true).Single(r=>r.name=="MaleHair_Classic");
                    var scalp=driver.GetComponentsInChildren<SkinnedMeshRenderer>(true).Single(r=>r.name=="Hair_0");
                    Undo.RecordObject(fit,"Restore classic hair");
                    fit.classicHair=classic;fit.classicScalp=scalp;
                    Undo.RecordObject(driver,"Restore classic motion");
                    if(!driver.garments.Any(g=>g.renderer==classic&&g.expected==old))
                        driver.garments=driver.garments.Where(x=>x.label!="MaleHair_Classic").Append(new JasonSecondaryMotion.Part{label=classic.name,renderer=classic,expected=old,first=0,second=1,hair=true,strength=.82f}).ToArray();
                    var state=fit.CurrentStyle;
                    Undo.RecordObjects(new Object[]{classic.gameObject,scalp.gameObject,fit.hair.gameObject},"Restore hair style");
                    fit.SetStyle(state==JasonHairCapFit.HairStyle.None?JasonHairCapFit.HairStyle.Wavy:state);
                    PrefabUtility.RecordPrefabInstancePropertyModifications(fit);
                    PrefabUtility.RecordPrefabInstancePropertyModifications(driver);
                    foreach(var g in new[]{classic.gameObject,scalp.gameObject,fit.hair.gameObject})PrefabUtility.RecordPrefabInstancePropertyModifications(g);
                    EditorSceneManager.MarkSceneDirty(driver.gameObject.scene);log.AppendLine("Live "+driver.name+" current "+fit.CurrentStyle);
                }
                using(var s=new CharacterStudio(p))
                {
                    var fit=s.Model.GetComponent<JasonHairCapFit>();
                    var head=s.Model.GetComponentsInChildren<SkinnedMeshRenderer>(true).Single(r=>r.name=="Head_1");
                    var names=new[]{"Head_1","Eyes","EyeBrown","Eyelash","Teeth","MaleHair","MaleHair_Classic","Hair_0"};
                    s.Show(names);foreach(var r in s.Model.GetComponentsInChildren<SkinnedMeshRenderer>(true).Where(r=>names.Contains(r.name))){for(var t=r.transform.parent;t&&t!=s.Model.transform;t=t.parent)t.gameObject.SetActive(true);r.updateWhenOffscreen=true;}
                    foreach(var style in new[]{JasonHairCapFit.HairStyle.Classic,JasonHairCapFit.HairStyle.Wavy,JasonHairCapFit.HairStyle.None,JasonHairCapFit.HairStyle.Classic})
                    {
                        fit.SetStyle(style);
                        if(fit.CurrentStyle!=style || fit.classicHair.gameObject.activeSelf!=(style==JasonHairCapFit.HairStyle.Classic) || fit.classicScalp.gameObject.activeSelf!=(style==JasonHairCapFit.HairStyle.Classic))
                            throw new Exception("Style switch failure");
                        if(style==JasonHairCapFit.HairStyle.Classic||style==JasonHairCapFit.HairStyle.Wavy)
                        {
                            var selected=style==JasonHairCapFit.HairStyle.Classic?fit.classicHair:fit.hair;
                            var bounds=new Bounds(JasonDeepPoseAudit.Bake(head).Aggregate(Vector3.zero,(a,b)=>a+b)/head.sharedMesh.vertexCount,Vector3.one*.37f);
                            // Snapshot visible skinned meshes for reliable rendering in editor mode.
                            var temps=s.Model.GetComponentsInChildren<SkinnedMeshRenderer>(false).Where(r=>r.enabled).Select(r=>{
                                var mesh=new Mesh();r.BakeMesh(mesh,false);var go=new GameObject("QA "+r.name);
                                UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(go,r.gameObject.scene);
                                go.transform.SetParent(r.transform,false);go.AddComponent<MeshFilter>().sharedMesh=mesh;
                                go.AddComponent<MeshRenderer>().sharedMaterials=r.sharedMaterials;r.enabled=false;
                                return (r,mesh,go);
                            }).ToArray();
                            try{var img=s.Photograph(bounds,0,512);File.WriteAllBytes(Path.Combine(QA,"style_"+style+".png"),img.EncodeToPNG());Object.DestroyImmediate(img);}
                            finally{foreach(var temp in temps){temp.r.enabled=true;Object.DestroyImmediate(temp.go);Object.DestroyImmediate(temp.mesh);}}
                        }
                        log.AppendLine("Verified "+style);
                    }
                }
                SceneView.RepaintAll();log.AppendLine("PASS");
            }catch(Exception e){log.AppendLine(e.ToString());}
            File.WriteAllText(Path.Combine(QA,"classic-result.txt"),log.ToString());
        }
    }
}
