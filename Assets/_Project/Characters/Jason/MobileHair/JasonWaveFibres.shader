Shader "Gamebox/Jason/Wavy Hair"
{
    Properties
    {
        [MainTexture] _BaseMap ("Wave colour", 2D) = "white" {}
        [MainColor] _BaseColor ("Hair tint", Color) = (0.94,0.89,0.84,1)
        _Flow ("UV fibre orientation (RG) and fine strands (B)", 2D) = "gray" {}
        [NoScaleOffset] _WaveDetail ("Tangent normal XY, cavity, smoothness", 2D) = "gray" {}
        _NormalAmount ("Strand normal strength", Range(0,1.5)) = .88
        _FibreStrength ("Strand contrast",Range(0,2))=1
        _Glint ("Directional sheen",Range(0,2))=1
        _Depth ("Root shadow",Range(0,1))=0.75
        [HideInInspector] _Cutoff ("Cutoff",Float)=0
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" "RenderPipeline"="UniversalPipeline" }
        Cull Off
        ZWrite On
        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/SurfaceInput.hlsl"
        TEXTURE2D(_Flow); SAMPLER(sampler_Flow);
        TEXTURE2D(_WaveDetail); SAMPLER(sampler_WaveDetail);
        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST;
            half4 _BaseColor;
            half _FibreStrength, _Glint, _Depth, _Cutoff;
            half _NormalAmount;
        CBUFFER_END
        ENDHLSL
        Pass
        {
            Name "WaveForward"
            Tags { "LightMode"="UniversalForwardOnly" }
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #pragma multi_compile _ _FORWARD_PLUS
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            struct Input
            {
                float4 vertex:POSITION;
                half3 normal:NORMAL;
                half4 tangent:TANGENT;
                float2 uv:TEXCOORD0;
                half4 col:COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Varyings
            {
                float4 pos:SV_POSITION;
                float3 world:TEXCOORD0;
                float2 uv:TEXCOORD1;
                half4 n:TEXCOORD2;
                half4 t:TEXCOORD3;
                half3 indirect:TEXCOORD4;
                half3 shading:TEXCOORD5;
                UNITY_VERTEX_OUTPUT_STEREO
            };
            half3 Fill(Light l,half3 n)
            {
                return l.color * (half)l.distanceAttenuation*saturate(.19h+.81h*dot(l.direction,n));
            }
            Varyings Vert(Input i)
            {
                Varyings o=(Varyings)0;
                UNITY_SETUP_INSTANCE_ID(i);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                VertexPositionInputs p=GetVertexPositionInputs(i.vertex.xyz);
                VertexNormalInputs v=GetVertexNormalInputs(i.normal,i.tangent);
                o.pos=p.positionCS;
                o.world=p.positionWS;
                o.uv=TRANSFORM_TEX(i.uv,_BaseMap);
                o.n=half4(v.normalWS,ComputeFogFactor(p.positionCS.z));
                o.t=half4(v.tangentWS,i.tangent.w*GetOddNegativeScale());
                o.shading=i.col.rgb;
                o.indirect=SampleSH(v.normalWS);
                #if USE_FORWARD_PLUS
                    [loop] for(uint j=0;j<min((uint)URP_FP_DIRECTIONAL_LIGHTS_COUNT,2u);j++)
                        o.indirect+=Fill(GetAdditionalLight(j,p.positionWS),v.normalWS);
                #elif defined(_ADDITIONAL_LIGHTS) || defined(_ADDITIONAL_LIGHTS_VERTEX)
                    uint count=min(GetAdditionalLightsCount(),4u);
                    [loop] for(uint j=0;j<count;j++)
                        o.indirect+=Fill(GetAdditionalLight(j,p.positionWS),v.normalWS);
                #endif
                return o;
            }
            // Squaring the projected half-vector makes the fibre field continuous
            // across the 180 degree ambiguity in a photograph of hair.
            half FibreLobe(half3 h,half3 t,half3 b,half2 axis)
            {
                half x=dot(h,t),y=dot(h,b);
                half q=.5h*(x*x+y*y+axis.x*(x*x-y*y))+axis.y*x*y;
                half g=saturate(1.0h-q);
                g*=g;g*=g;g*=g;g*=g;
                return g;
            }
            half4 Frag(Varyings i, FRONT_FACE_TYPE face : FRONT_FACE_SEMANTIC):SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                half3 c=SAMPLE_TEXTURE2D(_BaseMap,sampler_BaseMap,i.uv).rgb;
                half3 flow=SAMPLE_TEXTURE2D(_Flow,sampler_Flow,i.uv).rgb;
                half4 surface=SAMPLE_TEXTURE2D(_WaveDetail,sampler_WaveDetail,i.uv);
                half3 N=SafeNormalize(i.n.xyz);
                half3 T=SafeNormalize(i.t.xyz-N*dot(N,i.t.xyz));
                half3 B=cross(N,T)*i.t.w;
                // The XY perturbation and anisotropy fade to the filtered strand
                // direction in the mip chain, without needing a screen-space pass.
                half2 xy=(surface.rg*2.0h-1.0h)*_NormalAmount*i.shading.b;
                N=SafeNormalize(N*sqrt(saturate(1.0h-dot(xy,xy)))+T*xy.x+B*xy.y);
                T=SafeNormalize(T-N*dot(N,T));
                B=cross(N,T)*i.t.w;
                half3 V=GetWorldSpaceNormalizeViewDir(i.world);
                half2 axis=flow.xy*2.0h-1.0h;
                half detail=clamp((flow.z-.5h)*_FibreStrength,-.48h,.48h);
                half visibility=lerp(1.0h,i.shading.r,_Depth);
                visibility*=lerp(1.0h,surface.b,.78h*i.shading.b);
                half back=IS_FRONT_VFACE(face,1.0h,.52h);
                visibility*=lerp(1.0h,back,i.shading.b);
                half3 fill=i.indirect;
                #if USE_FORWARD_PLUS
                    InputData inputData=(InputData)0;
                    inputData.positionWS=i.world;
                    inputData.normalizedScreenSpaceUV=GetNormalizedScreenSpaceUV(i.pos);
                    uint accepted=0;
                    LIGHT_LOOP_BEGIN(0)
                        fill+=Fill(GetAdditionalLight(lightIndex,i.world),N);
                        if(++accepted>=2u)break;
                    LIGHT_LOOP_END
                #endif
                float4 shadow=TransformWorldToShadowCoord(i.world);
                #if defined(_MAIN_LIGHT_SHADOWS_SCREEN)
                    shadow=float4(GetNormalizedScreenSpaceUV(i.pos),0,1);
                #endif
                Light light=GetMainLight(shadow);
                half3 key=light.color*(half)light.distanceAttenuation*light.shadowAttenuation;
                half NL=dot(N,light.direction);
                half wrap=saturate(.18h+.82h*NL);
                half3 H=SafeNormalize(light.direction+V);
                half lobe=FibreLobe(H,T,B,axis);
                half edge=1.0h-saturate(abs(dot(N,V)));
                half luminance=dot(c,half3(.30h,.58h,.12h));
                half3 pigment=c*_BaseColor.rgb*lerp(.76h,1.11h,saturate(luminance*5.8h));
                pigment*=max(.20h,1.0h+detail*1.43h)*i.shading.g*1.15h;
                half3 colour=pigment*(fill+wrap*key);
                half polish=saturate((surface.a-.42h)*2.9h);
                half gloss=_Glint*(.34h+.66h*saturate(luminance*8.0h))*(1.0h+detail*1.7h)*lerp(.69h,1.25h,polish);
                half facing=saturate(dot(H,N)*1.1h);
                // Narrow neutral reflection from the cuticle plus a broader,
                // pigment-coloured reflection from within the fibre.
                half broad=sqrt(lobe);
                half3 spec=key*wrap*facing*(half3(.065h,.061h,.056h)*lerp(lobe,lobe*lobe*lobe*lobe,polish)
                           +(.017h+.055h*saturate(pigment*2.0h))*broad);
                // Reuse the directional response for the mobile environment sheen.
                // A second full anisotropic evaluation is most useful in closeups.
                #if defined(SHADER_API_MOBILE)
                    half sky=lerp(.36h,lobe,.42h);
                #else
                    half sky=FibreLobe(SafeNormalize(V+half3(.14h,1.02h,.08h)),T,B,axis);
                #endif
                spec+=fill*(half3(.028h,.024h,.020h)*sky*saturate(.45h+.55h*N.y)+half3(.034h,.023h,.016h)*edge*edge);
                colour=(colour+spec*gloss*visibility)*visibility;
                return half4(MixFog(colour,i.n.w),1);
            }
            ENDHLSL
        }
        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode"="ShadowCaster" }
            Cull Back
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


