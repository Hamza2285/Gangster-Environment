Shader "Gamebox/Jason/Mobile Hair Cards"
{
    Properties
    {
        [MainTexture] _BaseMap ("Strands (RGB), coverage (A)", 2D) = "white" {}
        [MainColor] _BaseColor ("Strand tint", Color) = (1,1,1,1)
        _Cutoff ("Coverage threshold", Range(0,1)) = 0.19
        _Smoothness ("Fibre sheen", Range(0,1)) = 0.38
        _SheenColor ("Sheen tint", Color) = (0.235,0.225,0.215,1)
    }
    SubShader
    {
        Tags { "RenderType"="TransparentCutout" "Queue"="AlphaTest" "RenderPipeline"="UniversalPipeline" }
        Cull Off
        ZWrite On
        HLSLINCLUDE
        #define _ALPHATEST_ON 1
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/SurfaceInput.hlsl"
        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST;
            half4 _BaseColor;
            half4 _SheenColor;
            half _Smoothness;
            half _Cutoff;
        CBUFFER_END
        ENDHLSL
        Pass
        {
            Name "HairForward"
            Tags { "LightMode"="UniversalForwardOnly" }
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex HairVertex
            #pragma fragment HairFragment
            #pragma multi_compile_fog
            #pragma multi_compile _ _FORWARD_PLUS
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct HairInput
            {
                float4 positionOS : POSITION;
                half3 normalOS : NORMAL;
                half4 tangentOS : TANGENT;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct HairVaryings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
                half4 normalFog : TEXCOORD2;
                half3 ambient : TEXCOORD3;
                half3 fibre : TEXCOORD4;
                UNITY_VERTEX_OUTPUT_STEREO
            };
            half3 DiffuseFill(Light light, half3 N)
            {
                return light.color * (half)light.distanceAttenuation * saturate(0.26h + 0.74h * dot(N, light.direction));
            }
            HairVaryings HairVertex(HairInput v)
            {
                HairVaryings o = (HairVaryings)0;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                VertexPositionInputs p = GetVertexPositionInputs(v.positionOS.xyz);
                VertexNormalInputs n = GetVertexNormalInputs(v.normalOS, v.tangentOS);
                o.positionCS = p.positionCS;
                o.positionWS = p.positionWS;
                o.normalFog = half4(n.normalWS, ComputeFogFactor(p.positionCS.z));
                // In this atlas the root-to-tip direction is V.
                o.fibre = n.bitangentWS;
                o.uv = TRANSFORM_TEX(v.uv, _BaseMap);
                o.ambient = SampleSH(n.normalWS);
                #if USE_FORWARD_PLUS
                    [loop] for (uint j=0; j<min((uint)URP_FP_DIRECTIONAL_LIGHTS_COUNT, 2u); j++)
                        o.ambient += DiffuseFill(GetAdditionalLight(j,p.positionWS),n.normalWS);
                #else
                    #if defined(_ADDITIONAL_LIGHTS) || defined(_ADDITIONAL_LIGHTS_VERTEX)
                        uint count = min(GetAdditionalLightsCount(),4u);
                        [loop] for (uint j=0; j<count; j++)
                            o.ambient += DiffuseFill(GetAdditionalLight(j,p.positionWS),n.normalWS);
                    #endif
                #endif
                return o;
            }
            half4 HairFragment(HairVaryings i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                half4 tex = SAMPLE_TEXTURE2D(_BaseMap,sampler_BaseMap,i.uv);
                clip(tex.a * _BaseColor.a - _Cutoff);
                half3 N = SafeNormalize(i.normalFog.xyz);
                half3 V = GetWorldSpaceNormalizeViewDir(i.positionWS);
                half3 T = SafeNormalize(i.fibre);
                float4 shadowUV = TransformWorldToShadowCoord(i.positionWS);
                #if defined(_MAIN_LIGHT_SHADOWS_SCREEN)
                    shadowUV = float4(GetNormalizedScreenSpaceUV(i.positionCS),0,1);
                #endif
                Light key = GetMainLight(shadowUV);
                half3 H = SafeNormalize(key.direction + V);
                half NL = dot(N,key.direction);
                half3 directLight = key.color * (half)key.distanceAttenuation * key.shadowAttenuation;
                half3 fill = i.ambient;
                #if USE_FORWARD_PLUS
                    InputData inputData = (InputData)0;
                    inputData.positionWS = i.positionWS;
                    inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(i.positionCS);
                    uint accepted = 0;
                    LIGHT_LOOP_BEGIN(0)
                        fill += DiffuseFill(GetAdditionalLight(lightIndex,i.positionWS),N);
                        if (++accepted >= 2u) break;
                    LIGHT_LOOP_END
                #endif
                // A broad shifted Kajiya-Kay lobe, modulated by baked strand detail.
                half h = dot(T,H) + 0.115h * dot(N,H);
                half lobe = saturate(1.0h - h*h);
                lobe *= lobe; lobe *= lobe; lobe *= lobe;
                lobe = lerp(lobe, lobe*lobe*lobe, _Smoothness);
                half lighting = saturate(0.23h + 0.77h*NL);
                half fibreMask = saturate(0.18h + 12.0h*tex.r + 0.18h*tex.a);
                half3 albedo = tex.rgb * _BaseColor.rgb;
                half3 colour = albedo * (fill + lighting*directLight);
                half edge = 1.0h - saturate(abs(dot(N,V)));
                half3 sheen = _SheenColor.rgb * _Smoothness * fibreMask;
                // Broad skylight reflection along the top of the swept strands.
                half sky = saturate(0.3h + 0.7h*N.y);
                half fibreSky = saturate(1.0h - abs(dot(T,V) + 0.46h*T.y));
                colour += sheen * (lobe * (directLight * saturate(0.3h+NL) + 0.23h*fill)
                                + (edge*edge*1.65h + sky*sky*(0.28h + 0.74h*fibreSky))*fill);
                return half4(MixFog(colour,i.normalFog.w),1);
            }
            ENDHLSL
        }
        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode"="ShadowCaster" }
            ColorMask 0
            HLSLPROGRAM
            #pragma vertex ShadowPassVertex
            #pragma fragment ShadowPassFragment
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/Shaders/ShadowCasterPass.hlsl"
            ENDHLSL
        }
        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode"="DepthOnly" }
            ColorMask R
            HLSLPROGRAM
            #pragma vertex DepthOnlyVertex
            #pragma fragment DepthOnlyFragment
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/Shaders/DepthOnlyPass.hlsl"
            ENDHLSL
        }
        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode"="DepthNormalsOnly" }
            HLSLPROGRAM
            #pragma vertex DepthNormalsVertex
            #pragma fragment DepthNormalsFragment
            #pragma multi_compile_instancing
            #pragma multi_compile_fragment _ _GBUFFER_NORMALS_OCT
            #include "Packages/com.unity.render-pipelines.universal/Shaders/DepthNormalsPass.hlsl"
            ENDHLSL
        }
    }
    Fallback "Universal Render Pipeline/Lit"
}
