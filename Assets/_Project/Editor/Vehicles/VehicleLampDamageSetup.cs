using OpenworldCrime.Vehicles;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace OpenworldCrime.EditorTools
{
    /// <summary>
    /// Breaking car lamps (Tools > OpenworldCrime > Vehicles > Lamp Damage > Build), re-runnable:
    /// - VFX_LampGlassShards.prefab: small pale glass shards and a few glints (VehicleHitDebrisBurst, so the hit strength sets
    ///   the count), a 3D one-shot AudioSource for the glass sound, PooledVehicleEffect. Reuses the M_CarFX_* materials.
    /// - Resources/VehicleLampDamageSettings.asset (created only when missing, so tuned values stay): the broken-lamp shader of
    ///   each lamp shader, the burst prefab and the glass clip are (re)assigned.
    /// No car prefab is touched: VehicleLights adds VehicleLampDamage at runtime.
    /// </summary>
    public static class VehicleLampDamageSetup
    {
        private const string Menu = "Tools/OpenworldCrime/Vehicles/Lamp Damage/";
        private const string SettingsPath = "Assets/_Project/Resources/VehicleLampDamageSettings.asset";
        private const string PrefabPath = "Assets/_Project/Prefabs/Vehicles/Effects/VFX_LampGlassShards.prefab";
        private const string EffectMaterials = "Assets/_Project/Materials/Vehicles/Effects/";
        // Invector's vase shatter (read only): a short, bright ceramic / glass break.
        private const string GlassClipPath = "Assets/Invector-3rdPersonController/Melee Combat/3DModels/Other/Vases/Sounds/Vase Breaks Sound.wav";

        [MenuItem(Menu + "Build")]
        public static void BuildMenu() => Debug.Log(Build());

        public static string Build()
        {
            GameObject prefab = BuildPrefab(out string prefabMessage);
            if (prefab == null) return prefabMessage;

            var settings = AssetDatabase.LoadAssetAtPath<VehicleLampDamageSettings>(SettingsPath);
            if (settings == null)
            {
                settings = ScriptableObject.CreateInstance<VehicleLampDamageSettings>();
                AssetDatabase.CreateAsset(settings, SettingsPath);
            }
            var shaders = new[]
            {
                Pair("Universal Render Pipeline/Lit", "OpenworldCrime/Vehicles/Broken Lamp Lit"),
                Pair("Car01/Mobile Atlas", "OpenworldCrime/Vehicles/Broken Lamp Atlas 01"),
                Pair("Car02/Mobile Atlas", "OpenworldCrime/Vehicles/Broken Lamp Atlas 02"),
            };
            var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(GlassClipPath);
            settings.EditorSetup(shaders, prefab, clip != null ? new[] { clip } : null);
            EditorUtility.SetDirty(settings);
            AssetDatabase.SaveAssets();

            string missing = "";
            foreach (VehicleLampDamageSettings.BrokenShader pair in shaders)
            {
                if (pair.source == null || pair.broken == null) missing += " (a shader pair is missing)";
            }
            if (clip == null) missing += $" (glass clip not found: {GlassClipPath})";
            return $"[LampDamage] {PrefabPath} and {SettingsPath} built{missing}";
        }

        private static VehicleLampDamageSettings.BrokenShader Pair(string source, string broken) =>
            new VehicleLampDamageSettings.BrokenShader { source = Shader.Find(source), broken = Shader.Find(broken) };

        private static GameObject BuildPrefab(out string message)
        {
            var debris = AssetDatabase.LoadAssetAtPath<Material>(EffectMaterials + "M_CarFX_Debris.mat");
            var glow = AssetDatabase.LoadAssetAtPath<Material>(EffectMaterials + "M_CarFX_Glow_Additive.mat");
            if (debris == null || glow == null)
            {
                message = "[LampDamage] M_CarFX_Debris / M_CarFX_Glow_Additive materials missing (run the car explosion VFX builder)";
                return null;
            }

            var root = new GameObject("VFX_LampGlassShards");
            try
            {
                ParticleSystem shards = Shards(root.transform, debris);
                ParticleSystem glints = Glints(root.transform, glow);
                var burst = root.AddComponent<VehicleHitDebrisBurst>();
                burst.EditorSetup(new[]
                {
                    new VehicleHitDebrisBurst.Layer { system = shards, minCount = 6, maxCount = 14 },
                    new VehicleHitDebrisBurst.Layer { system = glints, minCount = 2, maxCount = 6 },
                });

                var audio = root.AddComponent<AudioSource>();
                audio.playOnAwake = false;
                audio.loop = false;
                audio.spatialBlend = 1f;
                audio.rolloffMode = AudioRolloffMode.Logarithmic;
                audio.minDistance = 2.5f;
                audio.maxDistance = 45f;
                audio.volume = 0.75f;
                audio.pitch = 1.25f; // a vase shatter pitched up reads as lamp glass
                audio.dopplerLevel = 0f;

                var effect = root.AddComponent<PooledVehicleEffect>();
                var so = new SerializedObject(effect);
                so.FindProperty("oneShotSource").objectReferenceValue = audio;
                so.ApplyModifiedPropertiesWithoutUndo();

                GameObject saved = PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
                message = saved != null ? "" : $"[LampDamage] could not save {PrefabPath}";
                return saved;
            }
            finally { Object.DestroyImmediate(root); }
        }

        // Thin pale shards (flat cubes): thrown out of the lamp, fall and shrink away. No collision module (small, short-lived).
        private static ParticleSystem Shards(Transform parent, Material material)
        {
            ParticleSystem ps = NewSystem(parent, "Shards", material, 16);
            var main = ps.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.6f, 1.1f);
            main.startSize3D = true;
            main.startSizeX = new ParticleSystem.MinMaxCurve(0.02f, 0.06f);
            main.startSizeY = new ParticleSystem.MinMaxCurve(0.004f, 0.008f);
            main.startSizeZ = new ParticleSystem.MinMaxCurve(0.015f, 0.05f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(1.5f, 4.5f);
            main.startRotation3D = true;
            main.startRotationX = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startRotationY = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startRotationZ = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(0.62f, 0.68f, 0.74f), new Color(0.92f, 0.95f, 1f));
            main.gravityModifier = 1.5f;
            var shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 45f;
            shape.radius = 0.08f;
            var spin = ps.rotationOverLifetime;
            spin.enabled = true;
            spin.separateAxes = true;
            spin.x = new ParticleSystem.MinMaxCurve(-14f, 14f);
            spin.y = new ParticleSystem.MinMaxCurve(-14f, 14f);
            spin.z = new ParticleSystem.MinMaxCurve(-14f, 14f);
            var size = ps.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(0.75f, 1f), new Keyframe(1f, 0f)));
            ParticleSystemRenderer renderer = ps.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Mesh;
            renderer.mesh = Resources.GetBuiltinResource<Mesh>("Cube.fbx");
            renderer.alignment = ParticleSystemRenderSpace.Local;
            return ps;
        }

        // A few short white glints (light catching the falling glass).
        private static ParticleSystem Glints(Transform parent, Material material)
        {
            ParticleSystem ps = NewSystem(parent, "Glints", material, 8);
            var main = ps.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.12f, 0.3f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.04f, 0.09f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(1f, 3f);
            main.startColor = new Color(0.9f, 0.95f, 1f, 0.9f);
            main.gravityModifier = 1f;
            var shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 55f;
            shape.radius = 0.06f;
            var color = ps.colorOverLifetime;
            color.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0f, 1f) });
            color.color = new ParticleSystem.MinMaxGradient(gradient);
            return ps;
        }

        private static ParticleSystem NewSystem(Transform parent, string name, Material material, int maxParticles)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            ParticleSystem ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.duration = 1f;
            main.loop = false;
            main.playOnAwake = false; // VehicleHitDebrisBurst emits by hit strength
            main.maxParticles = maxParticles;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.scalingMode = ParticleSystemScalingMode.Hierarchy;
            var emission = ps.emission;
            emission.enabled = false;
            ParticleSystemRenderer renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.lightProbeUsage = LightProbeUsage.Off;
            renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            return ps;
        }
    }
}
