using System.Collections.Generic;
using OpenworldCrime.Environment;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace OpenworldCrime.EditorTools
{
    /// <summary>
    /// The underwater view (Tools > OpenworldCrime > Environment > Set Up Underwater View (city scene), after Set Up Water &amp;
    /// Swimming). Safe to run again: everything is found and updated in place.
    /// - "Underwater View" full-screen pass (OpenworldCrime/Underwater View, needs the depth texture only while it runs) on the
    ///   mobile and PC URP renderers, off by default (<see cref="UnderwaterView"/> switches it on under the water).
    /// - <see cref="UnderwaterView"/> on ///Manager///Water System, with an "Underwater Bubbles" particle system (texture-free,
    ///   alpha-tested ring material in Art/Water).
    /// Nothing of Hamza's or third-party code, prefabs or settings is changed; the scene is marked dirty (save it afterwards).
    /// </summary>
    public static class UnderwaterSetup
    {
        private const string PassMaterialPath = "Assets/_Project/Art/Water/UnderwaterView.mat";
        private const string BubbleMaterialPath = "Assets/_Project/Art/Water/UnderwaterBubbles.mat";
        private const string PassName = "Underwater View";
        private static readonly string[] Renderers = { "Assets/Settings/Mobile_Renderer.asset", "Assets/Settings/PC_Renderer.asset" };

        [MenuItem("Tools/OpenworldCrime/Environment/Set Up Underwater View (city scene)")]
        public static void Menu() => Debug.Log(Setup());

        public static string Setup()
        {
            Shader shader = Shader.Find("OpenworldCrime/Underwater View");
            if (shader == null) return "[UnderwaterSetup] shader OpenworldCrime/Underwater View missing";
            var material = AssetDatabase.LoadAssetAtPath<Material>(PassMaterialPath);
            if (material == null) { material = new Material(shader); AssetDatabase.CreateAsset(material, PassMaterialPath); }
            material.shader = shader;
            EditorUtility.SetDirty(material);

            var passes = new List<ScriptableRendererFeature>();
            foreach (string path in Renderers)
            {
                var data = AssetDatabase.LoadAssetAtPath<ScriptableRendererData>(path);
                if (data == null) continue;
                FullScreenPassRendererFeature pass = null;
                foreach (ScriptableRendererFeature f in data.rendererFeatures)
                    if (f is FullScreenPassRendererFeature full && f.name == PassName) pass = full;
                if (pass == null)
                {
                    pass = ScriptableObject.CreateInstance<FullScreenPassRendererFeature>();
                    pass.name = PassName;
                    AssetDatabase.AddObjectToAsset(pass, data);
                    AssetDatabase.TryGetGUIDAndLocalFileIdentifier(pass, out string _, out long id);
                    var so = new SerializedObject(data);
                    SerializedProperty list = so.FindProperty("m_RendererFeatures"), map = so.FindProperty("m_RendererFeatureMap");
                    list.arraySize++;
                    list.GetArrayElementAtIndex(list.arraySize - 1).objectReferenceValue = pass;
                    map.arraySize++;
                    map.GetArrayElementAtIndex(map.arraySize - 1).longValue = id;
                    so.ApplyModifiedPropertiesWithoutUndo();
                }
                pass.passMaterial = material;
                pass.passIndex = 0;
                pass.fetchColorBuffer = true;
                pass.requirements = ScriptableRenderPassInput.Depth;
                // After the transparents (clouds, foliage and glass must be fogged too); depth comes from the opaques.
                pass.injectionPoint = FullScreenPassRendererFeature.InjectionPoint.BeforeRenderingPostProcessing;
                pass.SetActive(false);
                EditorUtility.SetDirty(pass);
                EditorUtility.SetDirty(data);
                passes.Add(pass);
            }

            // Bubble material: alpha-tested rings that write depth (fogged by their own distance).
            Shader particle = Shader.Find("OpenworldCrime/UnderwaterBubble");
            var bubbleMat = AssetDatabase.LoadAssetAtPath<Material>(BubbleMaterialPath);
            if (bubbleMat == null) { bubbleMat = new Material(particle); AssetDatabase.CreateAsset(bubbleMat, BubbleMaterialPath); }
            bubbleMat.shader = particle;
            bubbleMat.SetColor("_Color", new Color(0.85f, 0.97f, 1f, 1f));
            bubbleMat.SetFloat("_AmbientShare", 0.7f);
            EditorUtility.SetDirty(bubbleMat);
            AssetDatabase.SaveAssets();

            var scene = EditorSceneManager.GetActiveScene();
            GameObject managers = null;
            foreach (GameObject root in scene.GetRootGameObjects()) if (root.name == "///Manager///") managers = root;
            if (managers == null) return "[UnderwaterSetup] ///Manager/// not found (open Gangstar_Gameplay)";
            Transform system = managers.transform.Find("Water System");
            if (system == null) return "[UnderwaterSetup] ///Manager///Water System not found: run Set Up Water & Swimming first";
            var waterManager = system.GetComponent<WaterManager>();

            ParticleSystem bubbles = Bubbles(system, bubbleMat);
            var view = system.GetComponent<UnderwaterView>();
            if (view == null) view = Undo.AddComponent<UnderwaterView>(system.gameObject);
            view.EditorSetup(waterManager, passes.ToArray(), bubbles, DaylightAmbient());
            EditorUtility.SetDirty(view);
            EditorSceneManager.MarkSceneDirty(scene);
            return $"[UnderwaterSetup] pass on {passes.Count} renderers; UnderwaterView + bubbles on {system.name} (daylight ambient {DaylightAmbient():F2})";
        }

        // The scene's current ambient brightness straight up (the open scene is lit for the day): the water's full brightness.
        private static float DaylightAmbient()
        {
            var c = new Color[1];
            RenderSettings.ambientProbe.Evaluate(new[] { Vector3.up }, c);
            float lum = c[0].r * 0.3f + c[0].g * 0.59f + c[0].b * 0.11f;
            return Mathf.Max(0.05f, lum);
        }

        private static ParticleSystem Bubbles(Transform parent, Material material)
        {
            Transform t = parent.Find("Underwater Bubbles");
            GameObject go = t != null ? t.gameObject : new GameObject("Underwater Bubbles");
            if (t == null) Undo.RegisterCreatedObjectUndo(go, "Underwater Bubbles");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = Vector3.zero;
            var ps = go.GetComponent<ParticleSystem>();
            if (ps == null) ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.playOnAwake = true; // playing with no emission: bubbles are Emit calls
            main.loop = true;
            main.duration = 5f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 80;
            main.startColor = Color.white;
            main.gravityModifier = 0f;
            var emission = ps.emission;
            emission.enabled = true;
            emission.rateOverTime = 0f;
            emission.rateOverDistance = 0f;
            var shape = ps.shape;
            shape.enabled = false;
            var noise = ps.noise;
            noise.enabled = true;
            noise.strength = 0.25f;
            noise.frequency = 1.2f;
            noise.quality = ParticleSystemNoiseQuality.Low;
            var size = ps.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.8f, 1f, 1.25f));
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = material;
            r.renderMode = ParticleSystemRenderMode.Billboard;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
            r.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
            r.sortMode = ParticleSystemSortMode.None;
            r.maxParticleSize = 0.2f;
            ps.Play();
            return ps;
        }
    }
}
