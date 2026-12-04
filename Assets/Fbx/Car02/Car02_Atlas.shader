Shader "Car02/Mobile Atlas"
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
            #pragma shader_feature_local _ALPHATEST_ON
            #pragma shader_feature_local_fragment _POLICE_LIGHTBAR
            #define _NORMALMAP 1
            #define REQUIRES_TANGENT_SPACE_VIEW_DIR_INTERPOLATOR
            #include "Packages/com.unity.render-pipelines.universal/Shaders/LitInput.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            TEXTURE2D(_NormalSurface);
            SAMPLER(sampler_NormalSurface);

            void InitializeCarSurface(float2 uv, half3 viewTS, out SurfaceData surface)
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
                    }
                #endif
            }

            #define InitializeStandardLitSurfaceData(texcoord,surface) InitializeCarSurface(texcoord,input.viewDirTS,surface)
            #include "Packages/com.unity.render-pipelines.universal/Shaders/LitForwardPass.hlsl"
            ENDHLSL
        }
        UsePass "Universal Render Pipeline/Lit/ShadowCaster"
        UsePass "Universal Render Pipeline/Lit/DepthOnly"
        UsePass "Universal Render Pipeline/Lit/DepthNormals"
    }
}
