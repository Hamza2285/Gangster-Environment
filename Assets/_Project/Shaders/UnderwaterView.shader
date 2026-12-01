// The view under the water (UnderwaterView.cs), one full-screen pass before post-processing (after the transparents too, so
// clouds, foliage and glass are fogged like everything else; the bubbles are alpha-tested and write depth, so they are fogged
// by their own short distance). Per pixel, for the camera that is rendering:
// - which part of the screen is under the water: the pixel's point on the camera's near plane against the (gently waving)
//   surface height, so a camera half in the water shows a real waterline across the screen instead of a hard switch;
// - thick blue-green water fog by the scene's depth (visibility of a few tens of metres) and a slight tint / vignette;
// - the water surface seen from below, found analytically on the view ray (no extra mesh, no overdraw): inside Snell's
//   window (straight up) the bright world above shows through it, outside it the surface mirrors the water (total internal
//   reflection), both with a moving light shimmer;
// - a gentle wobble of the image (stronger for a moment when the camera crosses the surface).
// Cost while switched on: one colour fetch, one depth fetch and some ALU per pixel. Off (no pass at all) above the water.
Shader "OpenworldCrime/Underwater View"
{
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }
        ZWrite Off Cull Off ZTest Always
        Pass
        {
            Name "UnderwaterView"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"

            float4 _UnderwaterParams;   // x surface height, y fog density (1/m), z wobble strength, w crossing pulse 0..1
            float4 _UnderwaterParams2;  // x wave height (m), y vignette, z Snell window cos, w surface shimmer
            half4 _UnderwaterFogColor;     // water colour at the camera's depth, lit like the scene
            half4 _UnderwaterSurfaceColor; // surface seen from below (rgb), a = how much of the world above shows through it

            float Waves(float2 xz, float t)
            {
                return sin(xz.x * 0.9 + t * 1.6) * 0.6 + sin(xz.y * 1.3 - t * 1.2) * 0.4 + sin((xz.x + xz.y) * 2.1 + t * 2.3) * 0.25;
            }

            half Shimmer(float2 xz, float t)
            {
                float2 p = xz * 0.45;
                float a = sin(p.x * 2.0 + t * 1.3 + sin(p.y * 1.7 + t));
                float b = sin(p.y * 2.3 - t * 1.1 + sin(p.x * 1.3 - t * 0.7));
                half c = (half)abs(a * b);
                return c * c * c;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float2 uv = input.texcoord;
                // Orthographic cameras (shadow / map views) never look from under the water.
                if (unity_OrthoParams.w > 0.5) return SAMPLE_TEXTURE2D_X_LOD(_BlitTexture, sampler_LinearClamp, uv, 0);

                float t = _Time.y;
                float surfaceY = _UnderwaterParams.x;
                float3 cam = GetCameraPositionWS();
                float3 nearPoint = ComputeWorldSpacePosition(uv, UNITY_NEAR_CLIP_VALUE, UNITY_MATRIX_I_VP);
                float waveY = surfaceY + Waves(nearPoint.xz, t) * _UnderwaterParams2.x;
                float above = nearPoint.y - waveY;
                half under = (half)smoothstep(0.025, -0.025, above);
                half meniscus = (half)(1.0 - smoothstep(0.0, 0.05, abs(above)));
                if (under <= 0.0h && meniscus <= 0.0h) return SAMPLE_TEXTURE2D_X_LOD(_BlitTexture, sampler_LinearClamp, uv, 0);

                // Wobble (only under the water; the part above stays still).
                float wobble = _UnderwaterParams.z * (1.0 + _UnderwaterParams.w * 5.0) * under;
                float2 suv = uv + float2(sin(uv.y * 23.0 + t * 2.1), cos(uv.x * 19.0 + t * 1.7)) * wobble;
                suv = clamp(suv, 0.001, 0.999);
                half3 scene = SAMPLE_TEXTURE2D_X_LOD(_BlitTexture, sampler_LinearClamp, suv, 0).rgb;
                float rawDepth = SampleSceneDepth(suv);
                float3 world = ComputeWorldSpacePosition(suv, rawDepth, UNITY_MATRIX_I_VP);
                float3 toWorld = world - cam;
                float dist = length(toWorld);
                float3 dir = toWorld / max(dist, 1e-4);

                half3 fogColour = _UnderwaterFogColor.rgb;
                half3 colour = scene * lerp(half3(1.0h, 1.0h, 1.0h), fogColour * 2.2h + 0.25h, 0.55h);

                // The surface from below, when the view ray reaches it before any geometry.
                if (dir.y > 1e-3 && cam.y < surfaceY)
                {
                    float toSurface = (surfaceY - cam.y) / dir.y;
                    if (toSurface < dist)
                    {
                        float2 hit = cam.xz + dir.xz * toSurface;
                        half shimmer = Shimmer(hit, t) * (half)_UnderwaterParams2.w;
                        half window = (half)smoothstep(_UnderwaterParams2.z - 0.08, _UnderwaterParams2.z + 0.05, dir.y);
                        // The world above, bent by the moving surface: one more colour fetch, only on surface pixels.
                        float2 bend = float2(sin(hit.x * 1.7 + t * 1.9) + sin(hit.y * 2.3 - t * 1.4), cos(hit.y * 1.5 + t * 1.6) + sin(hit.x * 2.6 + t * 1.2)) * 0.012;
                        half3 above = SAMPLE_TEXTURE2D_X_LOD(_BlitTexture, sampler_LinearClamp, clamp(uv + bend, 0.001, 0.999), 0).rgb;
                        half3 through = lerp(_UnderwaterSurfaceColor.rgb, above * 0.85h + _UnderwaterSurfaceColor.rgb * 0.45h, _UnderwaterSurfaceColor.a);
                        half3 mirror = fogColour * 1.35h;
                        colour = lerp(mirror, through, window) + shimmer * lerp(fogColour * 1.5h, _UnderwaterSurfaceColor.rgb, window);
                        // The surface is seen through some water haze even close up.
                        dist = toSurface + 6.0;
                    }
                }

                // Water fog.
                half fog = (half)(1.0 - exp(-dist * _UnderwaterParams.y));
                colour = lerp(colour, fogColour, fog);
                // Vignette.
                float2 fromCentre = uv - 0.5;
                colour *= 1.0h - (half)_UnderwaterParams2.y * (half)saturate(dot(fromCentre, fromCentre) * 2.2);

                half3 original = SAMPLE_TEXTURE2D_X_LOD(_BlitTexture, sampler_LinearClamp, uv, 0).rgb;
                half3 result = lerp(original, colour, under);
                // A thin darker line where the near plane cuts the surface (the waterline on the lens).
                result *= 1.0h - meniscus * 0.3h;
                return half4(result, 1.0h);
            }
            ENDHLSL
        }
    }
}
