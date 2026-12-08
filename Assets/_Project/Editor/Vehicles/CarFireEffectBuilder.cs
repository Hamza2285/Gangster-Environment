using System;
using OpenworldCrime.Vehicles;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace OpenworldCrime.EditorTools
{
    /// <summary>
    /// Rebuilds the car damage effects in place (same prefabs, same GUIDs, so VehicleDamageSettings keeps pointing at them):
    /// light grey smoke -> thick black smoke with the odd spark -> engine fire (flipbook flames, embers, a dark smoke column and one
    /// flickering light). Mobile budget: about 15 / 32 / 80 particles at most, no collisions, no per-particle lights, three shared
    /// materials (additive flames, lit alpha smoke, additive glow for embers, sparks and the halo), particles capped in screen size and faded near the camera so a
    /// close camera never fills the screen. The explosion is not touched.
    /// </summary>
    public static class CarFireEffectBuilder
    {
        private const string EffectsFolder = "Assets/_Project/Prefabs/Vehicles/Effects/";
        private const string MaterialsFolder = "Assets/_Project/Materials/Vehicles/Effects/";
        private const string FlameMaterialPath = MaterialsFolder + "M_CarFire_Flames.mat";
        private const string SmokeMaterialPath = MaterialsFolder + "M_CarFire_Smoke.mat";
        private const string GlowMaterialPath = MaterialsFolder + "M_CarFX_Glow_Additive.mat";
        private const string SheetFolder = "Assets/Invector-3rdPersonController/Basic Locomotion/3D Models/Particles/EffectExamples/FireExplosionEffects/Textures/";
        private const string FlameSheetPath = SheetFolder + "FlameParticleSheet.tif"; // 6 x 6
        // 8 x 8 rolling smoke wisp with dense, dark detail (the Unity puff sheet's frames are too small and thin to read as a column).
        private const string SmokeTexturePath = "Assets/Texture2D/smokewispy8x8.png";

        [MenuItem("Tools/OpenworldCrime/Vehicles/Rebuild Car Smoke And Fire Effects")]
        public static void Build()
        {
            Material flames = BuildMaterial(FlameMaterialPath, "Universal Render Pipeline/Particles/Unlit", FlameSheetPath, 2, 1, Color.white);
            Material smoke = BuildMaterial(SmokeMaterialPath, "Universal Render Pipeline/Particles/Simple Lit", SmokeTexturePath, 0, 0, Color.white);
            Material glow = AssetDatabase.LoadAssetAtPath<Material>(GlowMaterialPath);
            if (flames == null || smoke == null || glow == null)
            {
                Debug.LogError($"[{nameof(CarFireEffectBuilder)}] Missing flame / smoke sheet or {GlowMaterialPath}; nothing rebuilt.");
                return;
            }

            RebuildPrefab("VFX_CarSmoke", root => BuildLightSmoke(root, smoke));
            RebuildPrefab("VFX_CarSmokeHeavy", root => BuildHeavySmoke(root, smoke, glow));
            RebuildPrefab("VFX_CarFire", root => BuildFire(root, flames, smoke, glow));
            AssetDatabase.SaveAssets();
            Debug.Log($"[{nameof(CarFireEffectBuilder)}] Car smoke, heavy smoke and fire effects rebuilt.");
        }

        // ---------------------------------------------------------------------------------------------------------------------
        // Stages
        // ---------------------------------------------------------------------------------------------------------------------

        private static void BuildLightSmoke(GameObject root, Material smoke)
        {
            ParticleSystem puff = Smoke(root.transform, "Smoke", smoke, new Color(0.72f, 0.72f, 0.7f), 0.7f,
                life: new Vector2(1.8f, 2.6f), speed: new Vector2(0.7f, 1.2f), size: new Vector2(0.9f, 1.3f), grow: 2.6f,
                rate: 6f, max: 15, radius: 0.25f);
            AddRamp(root, VehicleDamageEffectRamp.DamageRange.LightSmoke, new[] { puff }, 0.75f, new[] { puff }, 0.9f, null);
        }

        private static void BuildHeavySmoke(GameObject root, Material smoke, Material glow)
        {
            ParticleSystem column = Smoke(root.transform, "Smoke", smoke, new Color(0.12f, 0.115f, 0.11f), 1f,
                life: new Vector2(2.4f, 3.4f), speed: new Vector2(1.0f, 1.6f), size: new Vector2(1.6f, 2.2f), grow: 2.8f,
                rate: 8f, max: 26, radius: 0.3f);
            ParticleSystem sparks = Embers(root.transform, "Sparks", glow, rate: 2f, max: 6, life: new Vector2(0.35f, 0.7f));
            AddRamp(root, VehicleDamageEffectRamp.DamageRange.HeavySmoke, new[] { column, sparks }, 0.7f, new[] { column }, 0.85f, null);
        }

        private static void BuildFire(GameObject root, Material flames, Material smoke, Material glow)
        {
            Transform t = root.transform;

            // Low, wide flames licking across the bonnet: yellow-white core, orange, dark red as they die.
            ParticleSystem baseFlames = Flames(t, "Flames Base", flames, life: new Vector2(0.45f, 0.7f), speed: new Vector2(0.3f, 0.7f),
                size: new Vector2(0.7f, 1.15f), rate: 22f, max: 18, radius: 0.5f, angle: 5f, buoyancy: 0.4f);
            // Taller tongues rising out of them.
            ParticleSystem tongues = Flames(t, "Flames Tongues", flames, life: new Vector2(0.55f, 0.85f), speed: new Vector2(0.6f, 1.15f),
                size: new Vector2(0.95f, 1.6f), rate: 13f, max: 14, radius: 0.35f, angle: 8f, buoyancy: 0.35f);
            // Dark smoke column above the flames.
            ParticleSystem column = Smoke(t, "Smoke Column", smoke, new Color(0.08f, 0.075f, 0.07f), 1f,
                life: new Vector2(2.8f, 4f), speed: new Vector2(1.3f, 2.1f), size: new Vector2(2.0f, 2.8f), grow: 3f,
                rate: 8f, max: 30, radius: 0.35f);
            column.transform.localPosition = new Vector3(0f, 0.55f, 0f);
            ParticleSystem embers = Embers(t, "Embers", glow, rate: 9f, max: 16, life: new Vector2(0.9f, 1.8f));
            // A few big, faint additive glows around the flames: the fire's halo at night (the road does not take point light
            // everywhere), next to nothing in daylight.
            ParticleSystem halo = Halo(t, "Glow", glow);
            halo.transform.localPosition = new Vector3(0f, 0.35f, 0f);

            var lightObject = new GameObject("Fire Light");
            lightObject.transform.SetParent(t, false);
            lightObject.transform.localPosition = new Vector3(0f, 0.6f, 0f);
            Light light = lightObject.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = new Color(1f, 0.52f, 0.2f);
            light.range = 7f;
            light.intensity = 3.5f;
            light.shadows = LightShadows.None;
            light.enabled = false;

            AddRamp(root, VehicleDamageEffectRamp.DamageRange.Fire, new[] { tongues, column, embers }, 0.5f, new[] { tongues, column }, 0.75f, light);
            baseFlames.transform.SetSiblingIndex(0);
        }

        // ---------------------------------------------------------------------------------------------------------------------
        // Systems
        // ---------------------------------------------------------------------------------------------------------------------

        private static ParticleSystem Flames(Transform parent, string name, Material material, Vector2 life, Vector2 speed, Vector2 size,
            float rate, int max, float radius, float angle, float buoyancy)
        {
            ParticleSystem ps = NewSystem(parent, name, material, life, speed, size, rate, max, radius, angle);
            ParticleSystem.MainModule main = ps.main;
            main.startRotation = new ParticleSystem.MinMaxCurve(-15f * Mathf.Deg2Rad, 15f * Mathf.Deg2Rad);
            main.startColor = new ParticleSystem.MinMaxGradient(Color.white, new Color(1f, 0.82f, 0.62f));
            main.gravityModifier = -buoyancy;

            ParticleSystem.ColorOverLifetimeModule col = ps.colorOverLifetime;
            col.enabled = true;
            col.color = Gradient(
                new[] { Key(1f, 0.97f, 0.85f, 0f), Key(1f, 0.85f, 0.55f, 0.12f), Key(1f, 0.5f, 0.18f, 0.5f), Key(0.5f, 0.1f, 0.03f, 1f) },
                new[] { Alpha(0f, 0f), Alpha(1f, 0.12f), Alpha(0.85f, 0.55f), Alpha(0f, 1f) });

            ParticleSystem.SizeOverLifetimeModule sol = ps.sizeOverLifetime;
            sol.enabled = true;
            sol.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.65f), new Keyframe(0.35f, 1f), new Keyframe(1f, 0.45f)));

            ParticleSystem.TextureSheetAnimationModule sheet = ps.textureSheetAnimation;
            sheet.enabled = true;
            sheet.numTilesX = 6;
            sheet.numTilesY = 6;
            sheet.animation = ParticleSystemAnimationType.SingleRow;
            sheet.rowMode = ParticleSystemAnimationRowMode.Random;
            sheet.cycleCount = 1;

            ParticleSystemRenderer r = ps.GetComponent<ParticleSystemRenderer>();
            r.maxParticleSize = 0.3f;
            Inherit(ps, 0.9f);
            return ps;
        }

        private static ParticleSystem Smoke(Transform parent, string name, Material material, Color tint, float peakAlpha, Vector2 life,
            Vector2 speed, Vector2 size, float grow, float rate, int max, float radius)
        {
            ParticleSystem ps = NewSystem(parent, name, material, life, speed, size, rate, max, radius, 12f);
            ParticleSystem.MainModule main = ps.main;
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, 2f * Mathf.PI);
            Color darker = tint * 0.8f;
            darker.a = 1f;
            tint.a = 1f;
            main.startColor = new ParticleSystem.MinMaxGradient(tint, darker);
            main.gravityModifier = -0.06f;

            ParticleSystem.ColorOverLifetimeModule col = ps.colorOverLifetime;
            col.enabled = true;
            col.color = Gradient(new[] { Key(1f, 1f, 1f, 0f), Key(1f, 1f, 1f, 1f) },
                new[] { Alpha(0f, 0f), Alpha(peakAlpha, 0.12f), Alpha(peakAlpha * 0.7f, 0.6f), Alpha(0f, 1f) });

            ParticleSystem.SizeOverLifetimeModule sol = ps.sizeOverLifetime;
            sol.enabled = true;
            sol.size = new ParticleSystem.MinMaxCurve(grow, new AnimationCurve(new Keyframe(0f, 0.25f), new Keyframe(1f, 1f, 0.6f, 0f)));

            ParticleSystem.RotationOverLifetimeModule rol = ps.rotationOverLifetime;
            rol.enabled = true;
            rol.z = new ParticleSystem.MinMaxCurve(-20f * Mathf.Deg2Rad, 20f * Mathf.Deg2Rad);

            // A little drift so the column does not rise as a straight pipe (per particle, no noise module).
            ParticleSystem.VelocityOverLifetimeModule vol = ps.velocityOverLifetime;
            vol.enabled = true;
            vol.space = ParticleSystemSimulationSpace.World;
            vol.x = new ParticleSystem.MinMaxCurve(-0.3f, 0.35f);
            vol.y = new ParticleSystem.MinMaxCurve(0f, 0f);
            vol.z = new ParticleSystem.MinMaxCurve(-0.3f, 0.3f);

            // The wisp rolls through its 64 frames once over a puff's life (random rotation and size hide the shared start).
            ParticleSystem.TextureSheetAnimationModule sheet = ps.textureSheetAnimation;
            sheet.enabled = true;
            sheet.numTilesX = 8;
            sheet.numTilesY = 8;
            sheet.animation = ParticleSystemAnimationType.WholeSheet;
            sheet.cycleCount = 1;

            ParticleSystemRenderer r = ps.GetComponent<ParticleSystemRenderer>();
            r.maxParticleSize = 0.45f;
            Inherit(ps, 0.3f);
            return ps;
        }

        private static ParticleSystem Embers(Transform parent, string name, Material material, float rate, int max, Vector2 life)
        {
            ParticleSystem ps = NewSystem(parent, name, material, life, new Vector2(1.5f, 3.2f), new Vector2(0.025f, 0.06f), rate, max, 0.35f, 25f);
            ParticleSystem.MainModule main = ps.main;
            main.gravityModifier = -0.12f;
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.85f, 0.5f), new Color(1f, 0.6f, 0.25f));

            ParticleSystem.ColorOverLifetimeModule col = ps.colorOverLifetime;
            col.enabled = true;
            col.color = Gradient(new[] { Key(1f, 0.9f, 0.6f, 0f), Key(1f, 0.45f, 0.1f, 0.5f), Key(0.6f, 0.1f, 0.02f, 1f) },
                new[] { Alpha(1f, 0f), Alpha(1f, 0.6f), Alpha(0f, 1f) });

            ParticleSystem.VelocityOverLifetimeModule vol = ps.velocityOverLifetime;
            vol.enabled = true;
            vol.space = ParticleSystemSimulationSpace.World;
            vol.x = new ParticleSystem.MinMaxCurve(-0.8f, 0.8f);
            vol.y = new ParticleSystem.MinMaxCurve(0f, 0f);
            vol.z = new ParticleSystem.MinMaxCurve(-0.8f, 0.8f);

            ParticleSystemRenderer r = ps.GetComponent<ParticleSystemRenderer>();
            r.renderMode = ParticleSystemRenderMode.Stretch;
            r.velocityScale = 0.04f;
            r.lengthScale = 1.5f;
            r.maxParticleSize = 0.05f;
            Inherit(ps, 0.5f);
            return ps;
        }

        private static ParticleSystem Halo(Transform parent, string name, Material material)
        {
            ParticleSystem ps = NewSystem(parent, name, material, new Vector2(0.5f, 0.8f), new Vector2(0f, 0.15f), new Vector2(2.2f, 2.9f), 4f, 4, 0.2f, 0f);
            ParticleSystem.MainModule main = ps.main;
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, 2f * Mathf.PI);
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.45f, 0.12f), new Color(1f, 0.6f, 0.2f));
            ParticleSystem.ColorOverLifetimeModule col = ps.colorOverLifetime;
            col.enabled = true;
            col.color = Gradient(new[] { Key(1f, 1f, 1f, 0f), Key(1f, 1f, 1f, 1f) },
                new[] { Alpha(0f, 0f), Alpha(0.22f, 0.4f), Alpha(0f, 1f) });
            ParticleSystemRenderer r = ps.GetComponent<ParticleSystemRenderer>();
            r.maxParticleSize = 0.35f;
            Inherit(ps, 0.9f);
            return ps;
        }

        // Shared setup: world-space looping system rising from a disc on the bonnet, no collisions, no lights, no shadows.
        private static ParticleSystem NewSystem(Transform parent, string name, Material material, Vector2 life, Vector2 speed, Vector2 size,
            float rate, int max, float radius, float angle)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            ParticleSystem ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            ParticleSystem.MainModule main = ps.main;
            main.duration = 5f;
            main.loop = true;
            main.playOnAwake = true;
            main.startLifetime = new ParticleSystem.MinMaxCurve(life.x, life.y);
            main.startSpeed = new ParticleSystem.MinMaxCurve(speed.x, speed.y);
            main.startSize = new ParticleSystem.MinMaxCurve(size.x, size.y);
            main.maxParticles = max;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.scalingMode = ParticleSystemScalingMode.Hierarchy;
            main.cullingMode = ParticleSystemCullingMode.Automatic;
            main.ringBufferMode = ParticleSystemRingBufferMode.Disabled;
            // The pooled effect is moved onto its car each frame (no Rigidbody of its own).
            main.emitterVelocityMode = ParticleSystemEmitterVelocityMode.Transform;

            ParticleSystem.EmissionModule emission = ps.emission;
            emission.enabled = true;
            emission.rateOverTime = rate;

            ParticleSystem.ShapeModule shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = angle;
            shape.radius = radius;
            shape.radiusThickness = 1f;
            shape.rotation = new Vector3(-90f, 0f, 0f);

            ParticleSystem.CollisionModule collision = ps.collision;
            collision.enabled = false;
            ParticleSystem.LightsModule lights = ps.lights;
            lights.enabled = false;

            ParticleSystemRenderer r = ps.GetComponent<ParticleSystemRenderer>();
            r.renderMode = ParticleSystemRenderMode.Billboard;
            r.sharedMaterial = material;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.lightProbeUsage = LightProbeUsage.Off;
            r.reflectionProbeUsage = ReflectionProbeUsage.Off;
            r.minParticleSize = 0f;
            return ps;
        }

        // World-space particles of a car that is still moving would be left behind at once: they take part of its velocity
        // (flames nearly all, so they stay on the bonnet; smoke little, so it trails like a real smoke column).
        private static void Inherit(ParticleSystem ps, float share)
        {
            ParticleSystem.InheritVelocityModule inherit = ps.inheritVelocity;
            inherit.enabled = true;
            inherit.mode = ParticleSystemInheritVelocityMode.Initial;
            inherit.curveMultiplier = share;
        }

        private static void AddRamp(GameObject root, VehicleDamageEffectRamp.DamageRange range, ParticleSystem[] rated, float startRate,
            ParticleSystem[] sized, float startSize, Light light)
        {
            VehicleDamageEffectRamp ramp = root.GetComponent<VehicleDamageEffectRamp>();
            if (ramp == null) ramp = root.AddComponent<VehicleDamageEffectRamp>();
            var so = new SerializedObject(ramp);
            so.FindProperty("range").enumValueIndex = (int)range;
            SetArray(so.FindProperty("rampedSystems"), rated);
            so.FindProperty("startEmissionShare").floatValue = startRate;
            SetArray(so.FindProperty("sizeRampedSystems"), sized);
            so.FindProperty("startSizeShare").floatValue = startSize;
            so.FindProperty("fireLight").objectReferenceValue = light;
            so.FindProperty("lightIntensity").floatValue = 3.5f;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void SetArray(SerializedProperty property, Object[] values)
        {
            property.arraySize = values.Length;
            for (int i = 0; i < values.Length; i++) property.GetArrayElementAtIndex(i).objectReferenceValue = values[i];
        }

        // ---------------------------------------------------------------------------------------------------------------------
        // Prefabs and materials
        // ---------------------------------------------------------------------------------------------------------------------

        // Everything but the root and its PooledVehicleEffect goes; the stage builder adds the new systems.
        private static void RebuildPrefab(string prefabName, Action<GameObject> build)
        {
            string path = EffectsFolder + prefabName + ".prefab";
            GameObject root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                for (int i = root.transform.childCount - 1; i >= 0; i--) Object.DestroyImmediate(root.transform.GetChild(i).gameObject);
                ParticleSystem own = root.GetComponent<ParticleSystem>();
                if (own != null) Object.DestroyImmediate(own);
                ParticleSystemRenderer ownRenderer = root.GetComponent<ParticleSystemRenderer>();
                if (ownRenderer != null) Object.DestroyImmediate(ownRenderer);
                foreach (AudioSource source in root.GetComponents<AudioSource>()) Object.DestroyImmediate(source);

                PooledVehicleEffect pooled = root.GetComponent<PooledVehicleEffect>();
                if (pooled == null) pooled = root.AddComponent<PooledVehicleEffect>();
                var so = new SerializedObject(pooled);
                so.FindProperty("flashLight").objectReferenceValue = null;
                so.FindProperty("oneShotSource").objectReferenceValue = null;
                so.ApplyModifiedPropertiesWithoutUndo();

                build(root);
                PrefabUtility.SaveAsPrefabAsset(root, path);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        // blend: 0 alpha, 2 additive (URP particle BlendMode). Camera fading keeps close particles from filling the screen.
        private static Material BuildMaterial(string path, string shaderName, string texturePath, int blend, int queueOffset, Color color)
        {
            Shader shader = Shader.Find(shaderName);
            Texture2D texture = AssetDatabase.LoadAssetAtPath<Texture2D>(texturePath);
            if (shader == null || texture == null) return null;
            Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(shader);
                AssetDatabase.CreateAsset(material, path);
            }
            material.shader = shader;
            material.SetTexture("_BaseMap", texture);
            material.SetColor("_BaseColor", color);
            material.SetFloat("_Surface", 1f);
            material.SetFloat("_Blend", blend);
            material.SetFloat("_ColorMode", 0f);
            material.SetFloat("_Cull", 2f);
            material.SetFloat("_QueueOffset", queueOffset);
            material.SetFloat("_FlipbookBlending", 0f);
            material.SetFloat("_SoftParticlesEnabled", 0f);
            material.SetFloat("_DistortionEnabled", 0f);
            material.SetFloat("_CameraFadingEnabled", 1f);
            material.SetFloat("_CameraNearFadeDistance", 0.6f);
            material.SetFloat("_CameraFarFadeDistance", 2.2f);
            if (material.HasProperty("_SpecularHighlights")) material.SetFloat("_SpecularHighlights", 0f);
            if (material.HasProperty("_ReceiveShadows")) material.SetFloat("_ReceiveShadows", 0f);
            material.enableInstancing = true;
            ValidateWithUrpGui(material, shaderName);
            // Smoke has no highlights: URP's GUI turns specular on for Simple Lit by default.
            material.DisableKeyword("_SPECULAR_COLOR");
            if (material.HasProperty("_SpecColor")) material.SetColor("_SpecColor", Color.black);
            EditorUtility.SetDirty(material);
            return material;
        }

        // URP's particle shader GUIs set the keywords, blend states, render queue and camera-fade parameters from the floats above.
        private static void ValidateWithUrpGui(Material material, string shaderName)
        {
            string guiName = shaderName.EndsWith("Simple Lit") ? "ParticlesSimpleLitShader" : "ParticlesUnlitShader";
            Type guiType = Type.GetType("UnityEditor.Rendering.Universal.ShaderGUI." + guiName + ", Unity.RenderPipelines.Universal.Editor");
            if (guiType == null)
            {
                Debug.LogWarning($"[{nameof(CarFireEffectBuilder)}] URP {guiName} not found; select {material.name} once in the Inspector to set it up.", material);
                return;
            }
            var gui = (ShaderGUI)Activator.CreateInstance(guiType);
            System.Reflection.MethodInfo validate = guiType.GetMethod("ValidateMaterial", new[] { typeof(Material) });
            if (validate != null) validate.Invoke(gui, new object[] { material });
        }

        private static Gradient Gradient(GradientColorKey[] colors, GradientAlphaKey[] alphas)
        {
            var gradient = new Gradient();
            gradient.SetKeys(colors, alphas);
            return gradient;
        }

        private static GradientColorKey Key(float r, float g, float b, float time) => new GradientColorKey(new Color(r, g, b), time);
        private static GradientAlphaKey Alpha(float a, float time) => new GradientAlphaKey(a, time);
    }
}
