using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace OpenworldCrime.EditorTools
{
    internal static class JasonSecondaryMotionBake
    {
        const string Prefab = JasonDeepPoseAudit.Prefab;
        const string Folder="Assets/_Project/Characters/Jason/SecondaryMotion";
        const string WaveMesh="Assets/_Project/Characters/Jason/MobileHair/Jason_Waves.asset";
        static string QA => Path.Combine(JasonDeepPoseAudit.QA,"SecondaryMotion");
        static float Ramp(float a,float b,float value) => Mathf.SmoothStep(0,1,Mathf.InverseLerp(a,b,value));
        static bool IsBottom(string name) => name=="Pant" || name=="HPant" || name=="Niker";

        // Displacements are defined in metres in the character reference pose.
        // Both endpoints add positive clearance. The live driver only interpolates inside them.
        static Vector3 Garment(string id,Vector3 p,float sign)
        {
            float x=Mathf.Abs(p.x);
            if(IsBottom(id))
            {
                bool shorts=id=="Niker";
                float leg=shorts?Ramp(.76f,.82f,p.y)*(1-Ramp(.87f,1.02f,p.y)):
                      Ramp(.18f,.28f,p.y)*(1-Ramp(.37f,.83f,p.y));
                leg *= Ramp(.044f,.095f,x);
                float legSide = Mathf.Sign(p.x);
                var outwards = new Vector3(p.x-legSide*.116f,0,p.z+.03f).normalized;
                float wave = .68f+.32f*legSide*sign;
                return leg*wave*(shorts?.0055f:.0027f)*(outwards+Vector3.forward*sign*.42f);
            }
            bool open=id=="HShirt";
            bool snug=id=="PShirt_In_A" || id=="HShirt_In_1" || id=="T_Shirt1";
            bool work=id=="Prison_Shirt_out";
            float hem=1-Ramp(1.085f,1.43f,p.y);
            float lower=1-Ramp(1.32f,1.49f,p.y);
            float torso=1-Ramp(.185f,.264f,x);
            float belt=1-Ramp(1.20f,1.35f,p.y);
            float angle=Mathf.Atan2(p.x,p.z+.026f);
            var radial=new Vector3(Mathf.Sin(angle),0,Mathf.Cos(angle));
            var tangent=new Vector3(radial.z,0,-radial.x);
            float face = open ? Ramp(.033f,.113f,p.z)*(1-Ramp(.067f,.16f,x)) : 0;
            float side=Mathf.Clamp(p.x*12,-1,1);
            float roll=.73f+.27f*Mathf.Sin(3*angle+sign*1.2f+(p.y-1.10f)*13);
            float freedom=snug?.010f:work?.009f:open?.022f:id=="polySurface93"?.011f:.015f;
            float move = freedom*(.18f+.82f*hem) * lower*torso;
            // Cloth bends around the waist. No lifting the hem past the waistline.
            var delta=move*(radial*(roll+.08f*sign*side)+tangent*(sign*(.29f+.18f*hem))
                             + Vector3.down* (.08f+.035f*side*sign)*belt);
            // Give open panels different phases but keep the exposed chest edge and buttons attached.
            delta+=face*lower*hem*(.004f+.003f*side*sign)*Vector3.forward;
            if(open)
            {
                // Keep the width of the centre opening at the belt. Let those
                // panels flutter forwards instead of pulling them apart.
                float panel=Ramp(.018f,.092f,p.z)*(1-Ramp(.075f,.170f,x))*(1-Ramp(1.14f,1.31f,p.y));
                delta.x*=1-.87f*panel;
                delta.z*=1-.38f*panel;
            }
            float sleeve=Ramp(.275f,.397f,x)*(1-Ramp(.51f,.59f,x))*(1-Ramp(1.54f,1.64f,p.y));
            if(id!="HShirt_In_1")
                delta += sleeve*(snug?.0021f:.0038f)*
                         (Vector3.down*.54f+Vector3.forward*(sign*.7f+Mathf.Sign(p.x)*.25f));
            return delta;
        }

        static Matrix4x4 Skin(BoneWeight w,Matrix4x4[] m)
        {
            var a = new Matrix4x4();
            for(int j=0;j<16;j++)
                a[j]=m[w.boneIndex0][j]*w.weight0+m[w.boneIndex1][j]*w.weight1
                    +m[w.boneIndex2][j]*w.weight2+m[w.boneIndex3][j]*w.weight3;
            return a;
        }

        static Vector3 Hair(Vector3 p,Vector2 uv,float sign)
        {
            // All 106 cards run from low-V roots to high-V tips. No dependence on atlas pixels.
            float tip = Ramp(.12f,.935f,uv.y);
            float neck = 1-Ramp(1.87f,1.93f,p.y);
            float sideburn = (1-Ramp(1.884f,1.94f,p.y))*Ramp(-.17f,-.095f,p.z);
            float sweep = .83f + .17f*Mathf.Sin(45*p.x+21*p.z+1.54f*sign);
            var n = new Vector3(p.x,Mathf.Max(0,p.y-1.918f)*.74f,p.z+.103f).normalized;
            // Tangential sideways drag, with a small outward lift and a gentler nape.
            var direction = Vector3.ProjectOnPlane(new Vector3(sign,.12f,-.53f),n);
            return tip*(1-.87f*sideburn)*(1-.37f*neck)*sweep*(.0063f*direction+.0021f*n);
        }

        // The left front panel of the jersey brushes the shorts at the belt.
        // A local radial offset leaves the bulk of this jersey and every other rest pose alone.
        static Vector3[] RestPositions(Mesh source)
        {
            var v=source.vertices;
            if (!AssetDatabase.GetAssetPath(source).EndsWith("/Jason_PShirt_In_A_NaturalFit_v2.asset",StringComparison.Ordinal))return v;
            for(int i=0;i<v.Length;i++)
            {
                var p=v[i];
                var d=p-new Vector3(-.168f,1.138f,.092f);
                float w=1-new Vector3(d.x/.100f,d.y/.075f,d.z/.135f).magnitude;
                if(w<=0)continue;
                v[i]+=new Vector3(p.x,0,p.z+.026f).normalized*(.006f*w*w*(3-2*w));
            }
            return v;
        }

        static Mesh MakeMesh(SkinnedMeshRenderer r,Mesh source,Transform root,StringBuilder log)
        {
            var bind=source.bindposes;
            var mats=r.bones.Select((bone,i)=>root.worldToLocalMatrix*bone.localToWorldMatrix*bind[i]).ToArray();
            var v=RestPositions(source);
            var uv=source.uv;
            var bw=source.boneWeights;
            if(v.Length!=uv.Length || bw.Length!=v.Length || source.GetBlendShapeIndex(JasonSecondaryMotion.First)>=0)
                throw new InvalidOperationException("Unexpected source data for "+r.name);
            var dst=Object.Instantiate(source);
            dst.name=r.name;
            if(r.name=="PShirt_In_A")
            {
                var baseV=source.vertices;
                var changes=v.Select((p,i)=>(p-baseV[i]).magnitude).Where(d=>d>0).ToArray();
                if(changes.Length==0)throw new Exception("Jersey region missing");
                log.AppendLine($"Jersey relief: {changes.Length} vertices, up to {changes.Max()*1000:F2} mm.");
                dst.vertices=v;
                dst.RecalculateBounds();
            }
            var deltas=new Vector3[v.Length];
            var pos=new Vector3[v.Length];
            var inv=new Matrix4x4[v.Length];
            for(int i=0;i<v.Length;i++)
            {
                var m=Skin(bw[i],mats);
                if(Mathf.Abs(m.determinant)<1e-12f)throw new InvalidOperationException("Degenerate bind "+r.name);
                pos[i]=m.MultiplyPoint3x4(v[i]);
                inv[i]=m.inverse;
            }
            float peak=0;
            int moving=0;
            bool hair=r.name=="MaleHair";
            for(int k=0;k<2;k++)
            {
                float sign=k==0 ? -1:1;
                for(int i=0;i<v.Length;i++)
                {
                    var d=hair ? Hair(pos[i],uv[i],sign) : Garment(r.name,pos[i],sign);
                    if(d.sqrMagnitude<1e-11f)d=Vector3.zero;
                    if(!float.IsFinite(d.sqrMagnitude) || d.sqrMagnitude>.034f*.034f)
                        throw new Exception("Excessive displacement "+r.name);
                    peak=Mathf.Max(peak,d.magnitude);
                    if(k==0 && d.sqrMagnitude>0)moving++;
                    deltas[i]=inv[i].MultiplyVector(d);
                }
                dst.AddBlendShapeFrame(k==0 ? JasonSecondaryMotion.First : JasonSecondaryMotion.Second,100,deltas,null,null);
            }
            if(moving==0)throw new Exception("No motion assigned to "+r.name);
            log.AppendLine($"{r.name}  {moving}/{v.Length} driven   cap {peak*1000:F2} mm   original {AssetDatabase.GetAssetPath(source)}");
            return dst;
        }

        static void Verify(Mesh src,Mesh made)
        {
            if(!made || src.vertexCount!=made.vertexCount || !RestPositions(src).SequenceEqual(made.vertices) ||
                !src.normals.SequenceEqual(made.normals) || !src.tangents.SequenceEqual(made.tangents) ||
                !src.triangles.SequenceEqual(made.triangles) || src.subMeshCount!=made.subMeshCount ||
                !src.boneWeights.SequenceEqual(made.boneWeights) || !src.bindposes.SequenceEqual(made.bindposes)
                || made.blendShapeCount!=src.blendShapeCount+2)
                throw new Exception("Changed base mesh: "+src.name);
            for(int ch=0;ch<8;ch++)
            {
                var a=new List<Vector4>();var b=new List<Vector4>();
                src.GetUVs(ch,a);made.GetUVs(ch,b);
                if(!a.SequenceEqual(b))throw new Exception("UV change: "+src.name);
            }
        }

        // Original meshes are kept as editor inputs. No source references in runtime builds.
        static readonly Dictionary<string,string> Originals = new Dictionary<string,string>
        {
            {"Pant","Assets/_Project/Characters/Jason/FinalFit/Jason_Pant_ClothFit.asset"},
            {"HPant","Assets/_Project/Characters/Jason/FinalFit/Jason_HPant_ClothFit.asset"},
            {"Niker","Assets/_Project/Characters/Jason/FinalFit/Jason_Niker_ClothFit.asset"},
            {"HShirt_In_1","Assets/_Project/Characters/Jason/FinalFit/Jason_HShirt_In_1_NaturalFit.asset"},
            {"T_Shirt1","Assets/_Project/Characters/Jason/FinalFit/Jason_T_Shirt1_NaturalFit.asset"},
            {"PShirt_In_A","Assets/_Project/Characters/Jason/FinalFit/Jason_PShirt_In_A_NaturalFit_v2.asset"},
            {"HShirt","Assets/_Project/Characters/Jason/FinalFit/Jason_HShirt_RefinedFit.asset"},
            {"Prison_Shirt_out","Assets/_Project/Characters/Jason/FinalFit/Jason_Prison_Shirt_out_ClothFit.asset"},
            {"Shirt_21","Assets/_Project/Characters/Jason/FinalFit/Jason_Shirt_21_NaturalFit.asset"},
            {"Shirt_11","Assets/_Project/Characters/Jason/FinalFit/Jason_Shirt_11_NaturalFit.asset"},
            {"Hineck1","Assets/_Project/Characters/Jason/FinalFit/Jason_Hineck1_NaturalFit.asset"},
            {"Shirt_41","Assets/_Project/Characters/Jason/FinalFit/Jason_Shirt_41_NaturalFit.asset"},
            {"Shirt_31","Assets/_Project/Characters/Jason/FinalFit/Jason_Shirt_31_SideRefined.asset"},
            {"polySurface93","Assets/_Project/Characters/Jason/FinalFit/Jason_polySurface93_NaturalFit.asset"},
            {"MaleHair","Assets/_Project/Characters/Jason/Meshes/Jason_MaleHair.asset"},
        };

        static void Install(StringBuilder log)
        {
            if(!AssetDatabase.IsValidFolder(Folder))
                AssetDatabase.CreateFolder("Assets/_Project/Characters/Jason","SecondaryMotion");
            var entries=JasonWardrobeDesigns.All().Where(g=>g.category=="tops"||g.category=="bottoms")
                .Select(g=>g.meshes[0]).Concat(new[]{"MaleHair"}).Distinct().ToArray();
            var go=PrefabUtility.LoadPrefabContents(Prefab);
            try
            {
                var renderers=go.GetComponentsInChildren<SkinnedMeshRenderer>(true);
                var transforms=go.GetComponentsInChildren<Transform>(true);
                var animator=go.GetComponent<Animator>();
                if(!animator || !animator.avatar || !animator.avatar.isHuman || !animator.avatar.isValid)
                    throw new InvalidOperationException("Check humanoid avatar");
                var driver=go.GetComponent<JasonSecondaryMotion>() ?? go.AddComponent<JasonSecondaryMotion>();
                driver.hips=transforms.Single(t=>t.name=="mixamorig:Hips");
                driver.chest=transforms.Single(t=>t.name=="mixamorig:Spine2");
                driver.head=transforms.Single(t=>t.name=="mixamorig:Head");
                driver.leftFoot=transforms.Single(t=>t.name=="mixamorig:LeftFoot");
                driver.rightFoot=transforms.Single(t=>t.name=="mixamorig:RightFoot");
                driver.cap=renderers.Single(r=>r.name=="Cap");
                var parts=new List<JasonSecondaryMotion.Part>();
                var original=new Dictionary<string,Mesh>();
                var planned=new Dictionary<string,Mesh>();
                JasonSecondaryMotion.Part? waves=null;
                foreach(string id in entries)
                {
                    var r=renderers.Single(x=>x.name==id);
                    var src=r.sharedMesh;
                    // The wavy style has its own fitted skin and authored motion.
                    // The card-specific UV calculation must never process this mesh.
                    if(id=="MaleHair" && AssetDatabase.GetAssetPath(src)==WaveMesh)
                    {
                        var part=driver.garments.Single(p=>p.renderer==r);
                        if(!part.hair || part.expected!=src || part.first<0 || part.second<0 ||
                           part.first!=src.GetBlendShapeIndex(JasonSecondaryMotion.First) ||
                           part.second!=src.GetBlendShapeIndex(JasonSecondaryMotion.Second))
                            throw new InvalidOperationException("Check the fitted wave hair motion references");
                        waves=part;
                        log.AppendLine("Retained the fitted wave hair and its existing motion channels.");
                        continue;
                    }
                    string path=Folder+"/"+id+".asset";
                    if(AssetDatabase.GetAssetPath(src)==path)
                        src=AssetDatabase.LoadAssetAtPath<Mesh>(Originals[id]);
                    if(!src)throw new Exception("Original mesh required for "+id);
                    var copy=MakeMesh(r,src,go.transform,log);
                    Verify(src,copy);
                    original.Add(id,src);planned.Add(id,copy);
                }
                foreach(string id in entries)
                {
                    if(id=="MaleHair" && waves.HasValue) { parts.Add(waves.Value); continue; }
                    var r=renderers.Single(x=>x.name==id);
                    var path=Folder+"/"+id+".asset";
                    var mesh=AssetDatabase.LoadAssetAtPath<Mesh>(path);
                    var copy=planned[id];
                    if(mesh)
                    {
                        EditorUtility.CopySerialized(copy,mesh);
                        EditorUtility.SetDirty(mesh);
                        AssetDatabase.SaveAssetIfDirty(mesh);
                        Object.DestroyImmediate(copy);
                    }
                    else
                    {
                        mesh=copy;
                        AssetDatabase.CreateAsset(mesh,path);
                    }
                    Verify(original[id],mesh);
                    r.sharedMesh=mesh;
                    int a=mesh.GetBlendShapeIndex(JasonSecondaryMotion.First);
                    int b=mesh.GetBlendShapeIndex(JasonSecondaryMotion.Second);
                    if(a<0 || b<0)throw new Exception("Missing shapes "+id);
                    r.SetBlendShapeWeight(a,0);r.SetBlendShapeWeight(b,0);
                    var previous=driver.garments.FirstOrDefault(part=>part.renderer==r);
                    parts.Add(new JasonSecondaryMotion.Part{
                        label=id,renderer=r, expected=mesh, first=a,second=b,hair=id=="MaleHair",bottom=IsBottom(id),
                        strength=previous.renderer ? previous.strength : 1f
                    });
                }
                var classic=driver.garments.FirstOrDefault(p=>p.renderer && p.renderer.name=="MaleHair_Classic" && p.hair);
                if(classic.renderer)
                {
                    if(!classic.expected || classic.expected!=classic.renderer.sharedMesh ||
                       classic.first!=classic.expected.GetBlendShapeIndex(JasonSecondaryMotion.First) ||
                       classic.second!=classic.expected.GetBlendShapeIndex(JasonSecondaryMotion.Second))
                        throw new Exception("Invalid classic hair motion binding");
                    parts.Add(classic);
                }
                driver.garments=parts.ToArray();
                PrefabUtility.SaveAsPrefabAsset(go,Prefab,out bool ok);
                if(!ok)throw new Exception("Failed to save prefab");
                var saved=AssetDatabase.LoadAssetAtPath<GameObject>(Prefab).GetComponent<JasonSecondaryMotion>();
                if(!saved || saved.garments.Length!=parts.Count)throw new Exception("Prefab references missing");
                foreach(var part in saved.garments)
                {
                    if(!part.renderer || part.renderer.sharedMesh!=part.expected)throw new Exception("Unexpected reference");
                    if(part.renderer.name=="MaleHair_Classic" && classic.renderer)
                    {
                        if(part.expected!=classic.expected || part.first!=classic.first ||
                           part.second!=classic.second || !part.hair)throw new Exception("Classic hair binding changed");
                        continue;
                    }
                    if(part.renderer.name=="MaleHair" && waves.HasValue)
                    {
                        var kept=waves.Value;
                        if(part.expected!=kept.expected || part.first!=kept.first || part.second!=kept.second ||
                           !part.hair || part.strength!=kept.strength)
                            throw new Exception("Fitted wave hair binding changed on save");
                        continue;
                    }
                    Verify(original[part.renderer.name],part.renderer.sharedMesh);
                }
                log.AppendLine("Verified all UV channels, intended rest positions, triangles, normals, tangents, bind poses and weights on "+entries.Length+" parts.");
            }
            finally{PrefabUtility.UnloadPrefabContents(go);}
            SceneView.RepaintAll();
        }
        static void SyncLoadedInstance(StringBuilder log)
        {
            foreach(var p in Resources.FindObjectsOfTypeAll<JasonSecondaryMotion>())
            {
                if(!p || EditorUtility.IsPersistent(p) || !p.gameObject.scene.isLoaded ||
                   EditorSceneManager.IsPreviewScene(p.gameObject.scene) ||
                   PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(p.gameObject)!=Prefab)continue;
                foreach(var part in p.garments)
                {
                    var r=part.renderer;
                    if(!r || !part.expected) { log.AppendLine("Unassigned renderer or shape reference"); continue; }
                    if(r.sharedMesh==part.expected)continue;
                    log.AppendLine($"Local override {r.name}: {AssetDatabase.GetAssetPath(r.sharedMesh)}");
                    var source=PrefabUtility.GetCorrespondingObjectFromSource(r);
                    if(!source || source.sharedMesh!=part.expected)continue;
                    // Revert only this mesh property. All user overrides on animation,
                    // selected outfits, material slots and transforms remain intact.
                    var prop=new SerializedObject(r).FindProperty("m_Mesh");
                    if(prop.prefabOverride)
                        PrefabUtility.RevertPropertyOverride(prop,InteractionMode.AutomatedAction);
                    if(r.sharedMesh!=part.expected)
                    {
                        Undo.RecordObject(r,"Enable Jason garment motion");
                        r.sharedMesh=part.expected;
                        PrefabUtility.RecordPrefabInstancePropertyModifications(r);
                    }
                    log.AppendLine("Reconnected "+r.name+" = "+(r.sharedMesh==part.expected));
                }
            }
        }
        static void LiveCheck(StringBuilder log)
        {
            var active=Resources.FindObjectsOfTypeAll<JasonAnimationPreview>().Where(p=>p && !EditorUtility.IsPersistent(p)
                && p.gameObject.scene.isLoaded && !EditorSceneManager.IsPreviewScene(p.gameObject.scene)
                && p.name=="Jason_Casual_Final").ToArray();
            foreach(var p in active)
            {
                var d=p.GetComponent<JasonSecondaryMotion>();
                log.AppendLine("Scene "+p.gameObject.scene.name+" motion references "+
                    (d ? d.garments.Count(g=>g.renderer && g.renderer.sharedMesh==g.expected) : 0)+
                    ", cap "+(d && d.cap && d.cap.gameObject.activeInHierarchy)+", active "+
                    string.Join(",",p.GetComponentsInChildren<SkinnedMeshRenderer>().Select(r=>r.name)));
            }
        }

        [MenuItem("Tools/OpenworldCrime/Characters/Check Jason Secondary Motion")]
        static void Check() => Dispatch("validate");

        static void Dispatch(string action)
        {
            var log=new StringBuilder();
            Directory.CreateDirectory(QA);
            try
            {
                if(EditorApplication.isPlayingOrWillChangePlaymode || AnimationMode.InAnimationMode())
                    throw new Exception("Run while editor is stopped");
                if(action=="install")
                {
                    Install(log);
                    SyncLoadedInstance(log);
                }
                LiveCheck(log);
                File.WriteAllText(Path.Combine(QA,"latest.txt"),log.ToString());
                JasonSecondaryMotionQA.Run(log,QA);
                LiveCheck(log);
                log.AppendLine("PASS");
            }
            catch(Exception e){log.AppendLine(e.ToString()); Debug.LogException(e);}
            File.WriteAllText(Path.Combine(QA,"latest.txt"),log.ToString());
            SceneView.RepaintAll();
        }

        // Explicit authoring entry point, never executed on project import or play.
        public static void Rebuild() => Dispatch("install");
    }
}
