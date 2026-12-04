// "Car02/Mobile Atlas" (Assets/Fbx/Car02/Car02_Atlas.shader, not edited) with a broken lamp: the same surface and shading,
// plus ApplyLampBreak (BrokenLamp.hlsl) on the lamp texels (the emission map is the lamp mask; the police light bar is
// left out, it never breaks). Only used by VehicleLights' runtime variants of the Details material on new-model cars with a
// broken lamp. Keep the surface code in step with Car02_Atlas.shader if that shader changes.
Shader "OpenworldCrime/Vehicles/Broken Lamp Atlas 02"
{
    Properties
    {
        [MainTexture] _BaseMap("Car Atlas", 2D) = "white" {}
        [NoScaleOffset] _EmissionMap("Emission RGB / Smoothness A", 2D) = "black" {}
        [NoScaleOffset] _NormalSurface("Normal XY / Metal B / Height A", 2D) = "gray" {}
        _BumpScale("Normal Strength", Range(0,1.5)) = 1
        _Parallax("Tire Tread Depth", Range(0,0.012)) = 0.006
        [Toggle(_POLICE_LIGHTBAR)] _PoliceLightbar("Flash Police Light Bar", Float) = 0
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
            // Runtime variants only: multi_compile so the police variant exists in a build without a material using it.
            #pragma multi_compile_local_fragment _ _POLICE_LIGHTBAR
            // Every Details material is alpha tested; compiled in so the runtime variant never misses it in a build.
            #define _ALPHATEST_ON 1
            #define _NORMALMAP 1
            #define REQUIRES_TANGENT_SPACE_VIEW_DIR_INTERPOLATOR
            #include "Packages/com.unity.render-pipelines.universal/Shaders/LitInput.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "BrokenLamp.hlsl"

            TEXTURE2D(_NormalSurface);
            SAMPLER(sampler_NormalSurface);

            void InitializeCarSurface(float2 uv, half3 viewTS, float3 positionWS, out SurfaceData surface)
            {
                surface = (SurfaceData)0;
                const float2 atlasSize = float2(4096, 2048);
                const float2 tireMin = float2(2072.5, 1060.5) / atlasSize;
                const float2 tireMax = float2(2583.5, 1571.5) / atlasSize;
                if (all(uv >= tireMin) && all(uv <= tireMax))
                {
                    half height = SAMPLE_TEXTURE2D(_NormalSurface, sampler_NormalSurface, uv).a;
                    float2 offset = (height - 0.5h) * _Parallax * viewTS.xy / max(abs(viewTS.z), 0.45h);
                    uv = clamp(uv + offset * (tireMax - tireMin), tireMin, tireMax);
                }
                half4 color = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uv);
                half4 normalSurface = SAMPLE_TEXTURE2D(_NormalSurface, sampler_NormalSurface, uv);
                half4 finish = SAMPLE_TEXTURE2D(_EmissionMap, sampler_EmissionMap, uv);
                half2 slope = (normalSurface.rg * 2 - 1) * _BumpScale;
                surface.normalTS = normalize(half3(slope, sqrt(max(0.001h, 1 - dot(slope,slope)))));
                surface.alpha = AlphaDiscard(color.a, _Cutoff);
                surface.albedo = color.rgb;
                surface.metallic = normalSurface.b;
                surface.smoothness = finish.a;
                surface.occlusion = 1;
                surface.emission = finish.rgb * _EmissionColor.rgb;
                half lampShare = smoothstep(0.02h, 0.15h, max(finish.r, max(finish.g, finish.b)));
                #if defined(_POLICE_LIGHTBAR)
                    float2 pixel = float2(uv.x, 1.0 - uv.y) * float2(4096.0, 2048.0);
                    bool longLens = all(pixel >= float2(2540,54)) && all(pixel < float2(4036,166));
                    bool endLens = pixel.y >= 220 && pixel.y < 332 &&
                        ((pixel.x >= 2540 && pixel.x < 2860) || (pixel.x >= 2920 && pixel.x < 3240));
                    if (longLens || endLens)
                    {
                        float phase = frac(_Time.y * 1.4 + (finish.b > finish.r ? 0.5 : 0.0));
                        half pulse = (phase < 0.18 || (phase > 0.24 && phase < 0.42)) ? 2.6h : 0.15h;
                        surface.emission *= pulse;
                        lampShare = 0.0h;
                    }
                #endif
                ApplyLampBreak(surface, positionWS, lampShare);
            }

            #define InitializeStandardLitSurfaceData(texcoord,surface) InitializeCarSurface(texcoord,input.viewDirTS,input.positionWS,surface)
            #include "Packages/com.unity.render-pipelines.universal/Shaders/LitForwardPass.hlsl"
            ENDHLSL
        }
        UsePass "Universal Render Pipeline/Lit/ShadowCaster"
        UsePass "Universal Render Pipeline/Lit/DepthOnly"
        UsePass "Universal Render Pipeline/Lit/DepthNormals"
    }
}
