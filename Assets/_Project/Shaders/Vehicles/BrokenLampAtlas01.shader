// "Car01/Mobile Atlas" (Assets/Fbx/Car01/Car01_Atlas.shader, not edited) with a broken lamp: the same surface and shading,
// plus ApplyLampBreak (BrokenLamp.hlsl) on the lamp texels (the R channel of the surface map is the lamp emission mask).
// Only used by VehicleLights' runtime variants of the Details material on new-model cars with a broken lamp.
// Keep the surface code in step with Car01_Atlas.shader if that shader changes.
Shader "OpenworldCrime/Vehicles/Broken Lamp Atlas 01"
{
    Properties
    {
        [MainTexture] _BaseMap("Car Atlas", 2D) = "white" {}
        [NoScaleOffset] _EmissionMap("Surface Map (R Emission, G Metal, B Smoothness)", 2D) = "black" {}
        [NoScaleOffset] _TireRelief("Tire Normal XY / Height B", 2D) = "gray" {}
        _BumpScale("Tire Normal Strength", Range(0,1.5)) = 1
        _Parallax("Tire Tread Depth", Range(0,0.012)) = 0.006
        [HDR] _EmissionColor("Lamp Emission", Color) = (1.6,1.6,1.6,1)
        [HideInInspector] _BaseColor("Tint", Color) = (1,1,1,1)
        [HideInInspector] _Cull("Cull", Float) = 2
        [HideInInspector] _Cutoff("Alpha Cutoff", Float) = 0.12
        [HideInInspector] _Surface("Surface", Float) = 0

        // Lamp break (BrokenLamp.hlsl), set by VehicleLights.
        [HideInInspector] _DetailAlbedoMap("Lamp Break Right Plane (as _ST)", 2D) = "white" {}
        [HideInInspector] _SpecColor("Lamp Break Front Plane", Vector) = (0,0,0,1)
        [HideInInspector] _DetailNormalMapScale("Lamp Break Mask", Float) = 0
        [HideInInspector] _ClearCoatMask("Lamp Break Darkness", Float) = 0.28
        [HideInInspector] _ClearCoatSmoothness("Lamp Break Crack Brightness", Float) = 0.55
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="TransparentCutout" "Queue"="AlphaTest" }
        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode"="UniversalForwardOnly" }
            HLSLPROGRAM
            #pragma target 2.0
            #pragma vertex LitPassVertex
            #pragma fragment LitPassFragment
            #pragma multi_compile_instancing
            #pragma multi_compile_fog
            #pragma multi_compile _ _FORWARD_PLUS
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            // Every Details material is alpha tested; compiled in so the runtime variant never misses it in a build.
            #define _ALPHATEST_ON 1
            #define _NORMALMAP 1
            #define REQUIRES_TANGENT_SPACE_VIEW_DIR_INTERPOLATOR
            #include "Packages/com.unity.render-pipelines.universal/Shaders/LitInput.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "BrokenLamp.hlsl"

            TEXTURE2D(_TireRelief);
            SAMPLER(sampler_TireRelief);

            void InitializeCarSurface(float2 uv, half3 viewTS, float3 positionWS, out SurfaceData surface)
            {
                surface = (SurfaceData)0;
                surface.normalTS = half3(0,0,1);
                if (uv.x >= 2448.0/4096.0 && uv.x < 3264.0/4096.0 && uv.y < 816.0/4096.0)
                {
                    float2 tireUV = (uv * 4096.0 - float2(2460,12)) / 792.0;
                    half height = SAMPLE_TEXTURE2D(_TireRelief, sampler_TireRelief, tireUV).b;
                    float2 offset = (height - 0.82h) * _Parallax * viewTS.xy / max(abs(viewTS.z), 0.45h);
                    tireUV = clamp(tireUV + offset, 0.001, 0.999);
                    half2 slope = SAMPLE_TEXTURE2D(_TireRelief, sampler_TireRelief, tireUV).rg * 2 - 1;
                    half z = sqrt(saturate(1 - dot(slope,slope)));
                    surface.normalTS = normalize(half3(slope * _BumpScale, max(z,0.025h)));
                    uv = (tireUV * 792.0 + float2(2460,12)) / 4096.0;
                }
                half4 base = SampleAlbedoAlpha(uv, TEXTURE2D_ARGS(_BaseMap, sampler_BaseMap));
                half3 finish = SAMPLE_TEXTURE2D(_EmissionMap, sampler_EmissionMap, uv).rgb;
                surface.alpha = AlphaDiscard(base.a, _Cutoff);
                surface.albedo = base.rgb;
                surface.metallic = finish.g;
                surface.smoothness = finish.b;
                surface.occlusion = 1;
                surface.emission = base.rgb * finish.r * _EmissionColor.rgb;
                ApplyLampBreak(surface, positionWS, smoothstep(0.02h, 0.15h, finish.r));
            }

            half4 ShadeCar(InputData lighting, SurfaceData surface, float2 uv)
            {
                half4 result = UniversalFragmentPBR(lighting, surface);
                if (uv.x >= 1632.0/4096.0 && uv.x < 2448.0/4096.0 && uv.y < 816.0/4096.0)
                {
                    half3 ray = reflect(-lighting.viewDirectionWS, lighting.normalWS);
                    half key = saturate(1 - 11 * abs(dot(ray, half3(.80,.45,-.395)) - .09));
                    half fill = saturate(1 - 7 * abs(dot(ray, half3(-.39,.90,.19)) - .36));
                    result.rgb += half3(.84,.85,.89) * (key*key * saturate(ray.y+.55) + .32*fill*fill);
                }
                return result;
            }
            #define InitializeStandardLitSurfaceData(texcoord,surface) InitializeCarSurface(texcoord,input.viewDirTS,input.positionWS,surface)
            #define UniversalFragmentPBR(lighting,surface) ShadeCar(lighting,surface,input.uv)
            #include "Packages/com.unity.render-pipelines.universal/Shaders/LitForwardPass.hlsl"
            ENDHLSL
        }
        UsePass "Universal Render Pipeline/Lit/ShadowCaster"
        UsePass "Universal Render Pipeline/Lit/DepthOnly"
        UsePass "Universal Render Pipeline/Lit/DepthNormals"
    }
}
