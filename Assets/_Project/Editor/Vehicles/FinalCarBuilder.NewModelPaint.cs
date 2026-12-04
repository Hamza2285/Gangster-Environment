using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace OpenworldCrime.EditorTools
{
    /// <summary>
    /// Body paint of the imported car models (the Paint_[colour] materials, one per palette colour, shared by every new model).
    /// They were copies of the models' own URP Lit paint: Smoothness 1 and Metallic 0.69 on a flat colour, so the body was a
    /// coloured mirror of the reflection probe (metallic tints the reflection and removes most of the diffuse colour). That reads as
    /// polished vinyl wrap: the colour depends on what the probe shows, so it looks patchy, and it has no clear coat Fresnel.
    /// Now they use the older cars' OpenworldCrime/Car Paint shader (not changed): a coloured base coat with its own diffuse colour,
    /// metallic flake and sheen, and a clear coat whose reflection follows Fresnel (6 % facing the camera, up to ~62 % at grazing
    /// angles), slightly blurred and capped so night reflections do not go milky and the sun highlight does not burn out.
    /// The shared look values come from the older cars' CarPaint_Tuning.mat (read only); per finish (solid / metallic) the base coat
    /// differs. The paint submesh has no texture: base map and paint mask stay empty (white = all painted), no normal map.
    /// Menu: Tools > OpenworldCrime > Vehicles > Apply New Model Paint.
    /// </summary>
    public static partial class FinalCarBuilder
    {
        private const string CarPaintShaderName = "OpenworldCrime/Car Paint";
        private const string PaintTuningPath = "Assets/_Project/Materials/Vehicles/FinalCars/CarPaint_Tuning.mat";
        private const string PaintFlakePath = "Assets/_Project/Materials/Vehicles/FinalCars/PaintMasks/CarPaint_Flake.png";

        // Metallic and pearl finishes: flake and a broad metallic sheen. The rest are solid paints (little flake, a cleaner coat).
        private static readonly HashSet<string> MetallicFinishes = new HashSet<string>
        {
            "Silver", "Gunmetal", "Charcoal", "NightBlue", "ElectricBlue", "SkyBlue", "Teal", "Burgundy", "DeepRed", "Bronze",
            "Champagne", "MetallicPurple", "PearlWhite",
        };

        // Shared look settings that are tuned on CarPaint_Tuning.mat for the older cars' atlases and do not suit a flat colour:
        // set here per finish instead.
        private static void SetFinish(Material m, bool metallic)
        {
            m.SetFloat("_Saturation", metallic ? 1.1f : 1.05f);       // the palette colours are already clean (the atlases needed 1.5)
            m.SetFloat("_ColorDepth", metallic ? 0.42f : 0.28f);       // metallic paint darkens more toward its edges (flop)
            m.SetFloat("_BaseSheen", metallic ? 0.55f : 0.12f);
            m.SetFloat("_BaseSheenRoughness", metallic ? 0.36f : 0.45f);
            m.SetFloat("_FlakeStrength", metallic ? 0.75f : 0.08f);
            m.SetFloat("_FlakeSpread", metallic ? 0.16f : 0.08f);
            m.SetFloat("_FlakeScale", 24f);                            // the paint UVs span the whole body (one atlas tile)
            m.SetFloat("_CoatF0", 0.05f);                              // clear coat ~ 4-5 % facing the camera
            m.SetFloat("_CoatFresnelMax", 0.62f);
            m.SetFloat("_CoatRoughness", 0.07f);                       // sharp, but not a mirror over the whole body
            m.SetFloat("_ReflectionTint", 0.35f);
            m.SetFloat("_ShadeLift", 0.15f);
        }

        private static readonly string[] NotFromTuning = { "_PaintRecolor", "_PaintRefLuma", "_Burnt", "_UseNormalMap" };

        /// <summary>Puts one palette paint material on the car paint shader with the colour and finish of its name.</summary>
        private static void ConfigureNewModelPaint(Material material, string colourName, Color color)
        {
            Shader shader = Shader.Find(CarPaintShaderName);
            if (shader == null) throw new System.Exception($"shader {CarPaintShaderName} not found");
            if (material.shader != shader)
            {
                material.shader = shader;
                material.shaderKeywords = new string[0];
            }
            var tuning = AssetDatabase.LoadAssetAtPath<Material>(PaintTuningPath);
            if (tuning != null && tuning.shader == shader)
                for (int i = 0; i < shader.GetPropertyCount(); i++)
                {
                    var type = shader.GetPropertyType(i);
                    if (type != UnityEngine.Rendering.ShaderPropertyType.Float && type != UnityEngine.Rendering.ShaderPropertyType.Range) continue;
                    string property = shader.GetPropertyName(i);
                    if (System.Array.IndexOf(NotFromTuning, property) < 0) material.SetFloat(property, tuning.GetFloat(property));
                }
            SetFinish(material, MetallicFinishes.Contains(colourName));
            // Flat colour: no atlas, every pixel painted, no normal map (a wrongly laid out one posterised cars on Android).
            material.SetTexture("_BaseMap", null);
            material.SetTexture("_PaintMask", null);
            material.SetTexture("_BumpMap", null);
            material.SetFloat("_UseNormalMap", 0f);
            material.DisableKeyword("_NORMALMAP");
            material.SetTexture("_FlakeMap", AssetDatabase.LoadAssetAtPath<Texture2D>(PaintFlakePath));
            material.SetFloat("_PaintRecolor", 0f);
            material.SetFloat("_PaintRefLuma", 1f);
            material.SetFloat("_Burnt", 0f);
            material.SetColor("_BaseColor", color);
            material.SetColor("_PaintColor", color);
            material.renderQueue = -1;
            material.enableInstancing = false;
            EditorUtility.SetDirty(material);
        }

        [MenuItem("Tools/OpenworldCrime/Vehicles/Apply New Model Paint")]
        public static void ApplyNewModelPaintMenu() => Debug.Log(ApplyNewModelPaint());

        /// <summary>Every existing Paint_[colour] material of the new models on the car paint (no rebuild needed).</summary>
        public static string ApplyNewModelPaint()
        {
            var sb = new StringBuilder("[FinalCarBuilder] New model paint (OpenworldCrime/Car Paint):\n");
            foreach (var c in NewPalette)
            {
                var material = AssetDatabase.LoadAssetAtPath<Material>($"{NewMaterialFolder}/Paint_{c.name}.mat");
                if (material == null) { sb.AppendLine($"  Paint_{c.name}: missing"); continue; }
                string before = material.shader.name + (material.HasProperty("_Smoothness") ? $" smoothness {material.GetFloat("_Smoothness"):F2}" : "") +
                                (material.HasProperty("_Metallic") ? $" metallic {material.GetFloat("_Metallic"):F2}" : "");
                ConfigureNewModelPaint(material, c.name, c.color);
                sb.AppendLine($"  Paint_{c.name}: {before} -> {(MetallicFinishes.Contains(c.name) ? "metallic" : "solid")}, coat F0 {material.GetFloat("_CoatF0"):F2}-{material.GetFloat("_CoatFresnelMax"):F2}, " +
                              $"roughness {material.GetFloat("_CoatRoughness"):F2}, flake {material.GetFloat("_FlakeStrength"):F2}");
            }
            AssetDatabase.SaveAssets();
            return sb.ToString();
        }
    }
}
