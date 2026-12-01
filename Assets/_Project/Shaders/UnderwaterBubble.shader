// Bubbles around the camera under the water (UnderwaterView.cs). Alpha-tested (a clipped ring made from the particle UVs, no
// texture) so they write depth like opaque geometry: the underwater pass, which runs after everything, then fogs each bubble by
// its own short distance and keeps it visible. Unlit, tinted by the scene's ambient light.
Shader "OpenworldCrime/UnderwaterBubble"
{
    Properties
    {
        _Color ("Tint", Color) = (0.85, 0.97, 1, 1)
        _AmbientShare ("Ambient lighting share", Range(0, 1)) = 0.7
    }
    SubShader
    {
        Tags { "RenderType" = "TransparentCutout" "Queue" = "AlphaTest" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
        Cull Off

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
        CBUFFER_START(UnityPerMaterial)
            half4 _Color;
            half _AmbientShare;
        CBUFFER_END
        struct Attributes { float4 positionOS : POSITION; half4 color : COLOR; float2 uv : TEXCOORD0; };
        struct Varyings { float4 positionCS : SV_POSITION; half4 color : COLOR; float2 uv : TEXCOORD0; };

        Varyings vert(Attributes v)
        {
            Varyings o;
            o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
            half3 light = lerp(half3(1, 1, 1), SampleSH(half3(0, 1, 0)) * 1.6h, _AmbientShare);
            o.color = half4(_Color.rgb * light * v.color.rgb, v.color.a);
            o.uv = v.uv;
            return o;
        }

        // Ring: keeps the rim, with a small highlight dot; returns brightness (clips the rest).
        half Ring(float2 uv)
        {
            float2 d = uv * 2.0 - 1.0;
            float r = length(d);
            clip(1.0 - r);
            float2 spot = d - float2(-0.35, 0.35);
            half highlight = dot(spot, spot) < 0.06 ? 1.0h : 0.0h;
            clip(max(r - 0.62, highlight - 0.5));
            return 0.75h + highlight * 0.5h;
        }
        ENDHLSL

        Pass
        {
            Name "Bubble"
            Tags { "LightMode" = "UniversalForward" }
            ZWrite On
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            half4 frag(Varyings i) : SV_Target
            {
                half b = Ring(i.uv);
                return half4(i.color.rgb * b, 1);
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On
            ColorMask R
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment fragDepth
            half fragDepth(Varyings i) : SV_Target
            {
                Ring(i.uv);
                return 0;
            }
            ENDHLSL
        }
    }
}
