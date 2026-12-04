// URP Lit (metallic, opaque) for car lamp materials with a broken lamp: the lamp materials' own forward pass
// (LitInput + LitForwardPass, same constant buffer, so SRP Batcher compatible) plus ApplyLampBreak (BrokenLamp.hlsl).
// Only used by VehicleLights' runtime material variants on cars with a broken lamp; intact cars keep URP Lit.
// Emission is always compiled in (the lamp variants switch it with the emission colour). The project's lamp materials use no
// normal / metallic / occlusion maps, so those are left out to keep the variant count down.
Shader "OpenworldCrime/Vehicles/Broken Lamp Lit"
{
    Properties
    {
        [MainTexture] _BaseMap("Albedo", 2D) = "white" {}
        [MainColor] _BaseColor("Color", Color) = (1,1,1,1)
        _Cutoff("Alpha Cutoff", Range(0,1)) = 0.5
        _Smoothness("Smoothness", Range(0,1)) = 0.5
        _Metallic("Metallic", Range(0,1)) = 0
        [HDR] _EmissionColor("Emission", Color) = (0,0,0,1)
        _EmissionMap("Emission Map", 2D) = "white" {}
        [HideInInspector] _BumpScale("Scale", Float) = 1
        [HideInInspector] _BumpMap("Normal Map", 2D) = "bump" {}
        [HideInInspector] _OcclusionStrength("Occlusion", Float) = 1
        [HideInInspector] _Parallax("Parallax", Float) = 0.005
        [HideInInspector] _Surface("Surface", Float) = 0
        [HideInInspector] _Cull("Cull", Float) = 2

        // Lamp break (BrokenLamp.hlsl), set by VehicleLights.
        [HideInInspector] _DetailAlbedoMap("Lamp Break Right Plane (as _ST)", 2D) = "white" {}
        [HideInInspector] _SpecColor("Lamp Break Front Plane", Vector) = (0,0,0,1)
        [HideInInspector] _DetailNormalMapScale("Lamp Break Mask", Float) = 0
        [HideInInspector] _ClearCoatMask("Lamp Break Darkness", Float) = 0.28
        [HideInInspector] _ClearCoatSmoothness("Lamp Break Crack Brightness", Float) = 0.55
        [HideInInspector] _DetailAlbedoMapScale("Unused", Float) = 1
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" }
        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode"="UniversalForward" }
            Cull [_Cull]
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
            #define _EMISSION 1
            #include "Packages/com.unity.render-pipelines.universal/Shaders/LitInput.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "BrokenLamp.hlsl"

            void InitializeBrokenLampSurface(float2 uv, float3 positionWS, out SurfaceData surface)
            {
                InitializeStandardLitSurfaceData(uv, surface);
                ApplyLampBreak(surface, positionWS, 1.0h);
            }

            #define InitializeStandardLitSurfaceData(texcoord,surface) InitializeBrokenLampSurface(texcoord,input.positionWS,surface)
            #include "Packages/com.unity.render-pipelines.universal/Shaders/LitForwardPass.hlsl"
            ENDHLSL
        }
        UsePass "Universal Render Pipeline/Lit/ShadowCaster"
        UsePass "Universal Render Pipeline/Lit/DepthOnly"
        UsePass "Universal Render Pipeline/Lit/DepthNormals"
    }
}
