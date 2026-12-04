// Fake car headlights (VehicleHeadlightBeams): one mesh per car model, one material for every car, no lights, no textures.
// The mesh holds three kinds of geometry, picked per vertex by TEXCOORD1.x:
//   0 = beam: open cone in front of each lamp, additive and very faint. Fades along its length, at its silhouette (no hard
//       edges from the side), when looked into from the front (the lamp glow takes over), near the ground (no hard line where
//       the cone meets the road) and close to the camera (no full-screen haze from the cabin / chase camera);
//   1 = road pool: one quad on the road in front of the car. Drawn in its own pass that brightens what is already there
//       (dst * (1 + light)), so the road keeps its texture and colour, like the street lamp pools;
//   2 = lamp glow: camera-facing quad on each lamp, additive, only seen from the front.
// Each pass collapses the other kinds' vertices, so nothing is shaded twice. Distance fades come from the global
// _HeadlightBeamFade (x, y beam / pool fade start, end; z, w glow fade start, end), set by HeadlightBeamSettings.
// Output is clamped (Max Brightness) so the bloom (clamp 4) never blows it out. Half precision safe (GLES3), Gamma safe.
Shader "OpenworldCrime/Vehicles/Headlight Beam"
{
    Properties
    {
        [Header(Beam)]
        _BeamColor ("Beam colour", Color) = (1, 0.93, 0.8, 1)
        _BeamIntensity ("Beam intensity", Range(0, 1)) = 0.3
        _BeamEdgePower ("Beam edge softness", Range(0.5, 4)) = 1.2
        _BeamEndOn ("Looked-into fade (start, end facing)", Vector) = (0.3, 0.85, 0, 0)
        _GroundFadeHeight ("Ground fade height (m)", Range(0.05, 1.5)) = 0.35
        _NearFade ("Camera fade (start m, range m)", Vector) = (0.8, 3.5, 0, 0)
        [Header(Road Pool)]
        _PoolColor ("Pool colour", Color) = (1, 0.92, 0.78, 1)
        _PoolStrength ("Pool brightening", Range(0, 3)) = 1.9
        _PoolSoftness ("Pool edge softness", Range(0.5, 4)) = 1.3
        _PoolLift ("Pool lift toward the camera (m)", Range(0, 0.5)) = 0.08
        [Header(Lamp Glow)]
        _GlowColor ("Glow colour", Color) = (1, 0.96, 0.9, 1)
        _GlowIntensity ("Glow intensity", Range(0, 2)) = 1.15
        _GlowSize ("Glow size (m)", Range(0.05, 2)) = 0.55
        _GlowGrowth ("Glow growth per 100 m", Range(0, 4)) = 1.2
        [Header(Limits)]
        _MaxBrightness ("Max brightness", Range(0.2, 2)) = 1.1
    }
    SubShader
    {
        Tags { "Queue" = "Transparent+10" "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" "PreviewType" = "Plane" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        CBUFFER_START(UnityPerMaterial)
            half4 _BeamColor;
            half _BeamIntensity;
            half _BeamEdgePower;
            half4 _BeamEndOn;
            half _GroundFadeHeight;
            float4 _NearFade;
            half4 _PoolColor;
            half _PoolStrength;
            half _PoolSoftness;
            float _PoolLift;
            half4 _GlowColor;
            half _GlowIntensity;
            float _GlowSize;
            float _GlowGrowth;
            half _MaxBrightness;
        CBUFFER_END
        float4 _HeadlightBeamFade; // global: beam fade start, end; glow fade start, end (m)

        struct Attributes
        {
            float4 positionOS : POSITION;
            float3 normalOS : NORMAL;
            float4 tangentOS : TANGENT; // beam axis / lamp forward
            float2 uv : TEXCOORD0;
            float2 data : TEXCOORD1;    // x kind (0 beam, 1 pool, 2 glow), y height above the ground (m)
        };

        // Fade by the car's distance to the camera (object origin = car origin).
        float CarDistance()
        {
            float3 origin = float3(UNITY_MATRIX_M[0].w, UNITY_MATRIX_M[1].w, UNITY_MATRIX_M[2].w);
            return distance(_WorldSpaceCameraPos, origin);
        }

        half DistanceFade(float d, float start, float end)
        {
            return (half)saturate(1.0 - (d - start) / max(end - start, 1.0));
        }
        ENDHLSL

        // Beams and lamp glows: additive.
        Pass
        {
            Name "BeamAndGlow"
            Tags { "LightMode" = "UniversalForward" }
            Blend One One
            ZWrite Off
            ZTest LEqual
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float3 toCameraWS : TEXCOORD2;
                float3 axisWS : TEXCOORD3;
                half4 misc : TEXCOORD4; // x kind, y height, z fade, w glow facing
                float viewDepth : TEXCOORD5;
                half fogFactor : TEXCOORD6;
            };

            Varyings vert(Attributes i)
            {
                Varyings o = (Varyings)0;
                float kind = i.data.x;
                if (kind > 0.5 && kind < 1.5)
                {
                    o.positionCS = float4(0, 0, 0, 1); // pool: drawn by the other pass
                    return o;
                }
                float carDistance = CarDistance();
                float3 axisWS = normalize(TransformObjectToWorldDir(i.tangentOS.xyz));
                float3 positionWS = TransformObjectToWorld(i.positionOS.xyz);
                float3 toCamera = _WorldSpaceCameraPos - positionWS;
                float cameraDistance = max(length(toCamera), 0.001);
                half facing = (half)dot(toCamera / cameraDistance, axisWS);
                if (kind > 1.5)
                {
                    // Glow: billboard around the lamp, nudged toward the camera so the lens / bumper does not cut it.
                    float size = _GlowSize * (1.0 + cameraDistance * 0.01 * _GlowGrowth);
                    float3 centreWS = positionWS + toCamera / cameraDistance * min(0.3, cameraDistance * 0.5);
                    float3 positionVS = TransformWorldToView(centreWS);
                    positionVS.xy += i.uv * size;
                    o.positionCS = TransformWViewToHClip(positionVS);
                    o.misc = half4(2, 1, DistanceFade(carDistance, _HeadlightBeamFade.z, _HeadlightBeamFade.w), smoothstep(-0.05h, 0.6h, facing));
                }
                else
                {
                    o.positionCS = TransformWorldToHClip(positionWS);
                    o.misc = half4(0, i.data.y, DistanceFade(carDistance, _HeadlightBeamFade.x, _HeadlightBeamFade.y), 0);
                }
                o.uv = i.uv;
                o.normalWS = TransformObjectToWorldNormal(i.normalOS);
                o.toCameraWS = toCamera;
                o.axisWS = axisWS;
                o.viewDepth = -TransformWorldToView(positionWS).z;
                o.fogFactor = (half)ComputeFogFactor(o.positionCS.z);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                half3 colour;
                if (i.misc.x > 1.5)
                {
                    half g = saturate(1.0h - (half)dot(i.uv, i.uv));
                    half core = g * g;
                    half glow = core * core * 0.7h + core * 0.3h; // hot centre, soft halo
                    colour = _GlowColor.rgb * (_GlowIntensity * glow * i.misc.z * i.misc.w);
                }
                else
                {
                    float3 view = normalize(i.toCameraWS);
                    half along = (half)i.uv.y;
                    half lengthFade = (1.0h - along) * (1.0h - along) * smoothstep(0.0h, 0.1h, along);
                    half edge = pow(max(abs((half)dot(normalize(i.normalWS), view)), 0.0001h), _BeamEdgePower);
                    half lookedInto = 1.0h - smoothstep(_BeamEndOn.x, _BeamEndOn.y, (half)dot(view, normalize(i.axisWS)));
                    half ground = saturate(i.misc.y / _GroundFadeHeight);
                    half nearFade = (half)saturate((i.viewDepth - _NearFade.x) / max(_NearFade.y, 0.01));
                    colour = _BeamColor.rgb * (_BeamIntensity * lengthFade * edge * lookedInto * ground * nearFade * i.misc.z);
                }
                colour = min(colour, _MaxBrightness);
                colour = MixFogColor(colour, half3(0, 0, 0), i.fogFactor);
                return half4(colour, 1);
            }
            ENDHLSL
        }

        // Road pool: brightens the road under it (dst * (1 + light)).
        Pass
        {
            Name "RoadPool"
            Tags { "LightMode" = "SRPDefaultUnlit" }
            Blend DstColor One, Zero One
            ZWrite Off
            ZTest LEqual
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                half fade : TEXCOORD1;
                half fogFactor : TEXCOORD2;
            };

            Varyings vert(Attributes i)
            {
                Varyings o = (Varyings)0;
                float kind = i.data.x;
                if (kind < 0.5 || kind > 1.5)
                {
                    o.positionCS = float4(0, 0, 0, 1); // beams and glows: drawn by the other pass
                    return o;
                }
                float3 positionWS = TransformObjectToWorld(i.positionOS.xyz);
                float3 toCamera = _WorldSpaceCameraPos - positionWS;
                float cameraDistance = max(length(toCamera), 0.001);
                positionWS += toCamera / cameraDistance * min(_PoolLift * (1.0 + cameraDistance * 0.04), cameraDistance * 0.5);
                o.positionCS = TransformWorldToHClip(positionWS);
                o.uv = i.uv;
                o.fade = DistanceFade(CarDistance(), _HeadlightBeamFade.x, _HeadlightBeamFade.y);
                o.fogFactor = (half)ComputeFogFactor(o.positionCS.z);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                // uv.x across (-1..1), uv.y along (0 at the bumper, 1 at the far end); wider and dimmer further out.
                half along = (half)i.uv.y;
                half across = (half)i.uv.x / lerp(0.45h, 1.0h, along);
                half shape = saturate(1.0h - across * across) * smoothstep(0.0h, 0.18h, along) * saturate(1.0h - along * along);
                half light = pow(max(shape, 0.0001h), _PoolSoftness) * _PoolStrength * i.fade;
                half3 colour = min(_PoolColor.rgb * light, _MaxBrightness);
                colour = MixFogColor(colour, half3(0, 0, 0), i.fogFactor);
                return half4(colour, 0);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
