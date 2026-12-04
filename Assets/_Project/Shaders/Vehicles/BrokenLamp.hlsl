// Broken car lamps (VehicleLights + VehicleLampDamage). Included by the "Broken Lamp" shaders, which are copies of the lamp
// materials' own shaders (URP Lit, the new models' mobile atlases) that VehicleLights swaps in only on a car with a broken lamp.
//
// One lamp material often covers both sides (and on the new models front and rear), so the broken corner is picked per pixel
// from its position in the car's own space: two planes, written per material variant by VehicleLights, give the car-local
// x (right +) and the front / rear split (front +). A bit mask says which corners are broken:
//   1 = front left, 2 = front right, 4 = rear left, 8 = rear right.
// A broken pixel loses its emission and becomes a dull, dark lens with a few pale crack lines.
//
// SRP Batcher: the values live in LitInput's own UnityPerMaterial fields that these shaders never use otherwise (no detail
// map, no clear coat, metallic workflow), so the buffer layout stays exactly URP Lit's and the UsePass shadow / depth passes
// stay compatible. The material variants are shared per (lamp material, state, mask), so no per-car material copies and no
// MaterialPropertyBlocks.
//   _DetailAlbedoMap_ST   : right plane (object space): dot(xyz, positionOS) + w = car-local x in metres
//   _SpecColor            : front plane (object space): dot(xyz, positionOS) + w > 0 on the front half
//   _DetailNormalMapScale : broken corner mask (0 - 15)
//   _ClearCoatMask        : albedo multiplier of a broken lens (darkness)
//   _ClearCoatSmoothness  : brightness of the crack lines
#ifndef OWC_BROKEN_LAMP_INCLUDED
#define OWC_BROKEN_LAMP_INCLUDED

#define LampBreakRightPlane _DetailAlbedoMap_ST
#define LampBreakFrontPlane _SpecColor
#define LampBreakMask _DetailNormalMapScale
#define LampBreakDarkness _ClearCoatMask
#define LampBreakCrackBrightness _ClearCoatSmoothness

float LampBreakHash(float3 p)
{
    p = frac(p * 0.3183099 + 0.1);
    p *= 17.0;
    return frac(p.x * p.y * p.z * (p.x + p.y + p.z));
}

float LampBreakNoise(float3 x)
{
    float3 i = floor(x);
    float3 f = frac(x);
    f = f * f * (3.0 - 2.0 * f);
    float a = LampBreakHash(i);
    float b = LampBreakHash(i + float3(1, 0, 0));
    float c = LampBreakHash(i + float3(0, 1, 0));
    float d = LampBreakHash(i + float3(1, 1, 0));
    float e = LampBreakHash(i + float3(0, 0, 1));
    float g = LampBreakHash(i + float3(1, 0, 1));
    float h = LampBreakHash(i + float3(0, 1, 1));
    float k = LampBreakHash(i + float3(1, 1, 1));
    return lerp(lerp(lerp(a, b, f.x), lerp(c, d, f.x), f.y), lerp(lerp(e, g, f.x), lerp(h, k, f.x), f.y), f.z);
}

// Thin wandering lines (the 0.5 iso-lines of two noise octaves) in car metres: reads as cracked glass at lamp size.
half LampBreakCracks(float3 positionMetres)
{
    float coarse = LampBreakNoise(positionMetres * 9.0);
    float fine = LampBreakNoise(positionMetres * 23.0 + 7.1);
    half lines = 1.0 - smoothstep(0.0, 0.035, abs(coarse - 0.5));
    half hair = 1.0 - smoothstep(0.0, 0.025, abs(fine - 0.5));
    return saturate(lines + hair * 0.6);
}

// lampShare: 1 where the pixel is lamp glass (whole lamp materials), the emission mask on atlas materials.
void ApplyLampBreak(inout SurfaceData surface, float3 positionWS, half lampShare)
{
    float mask = LampBreakMask;
    if (mask < 0.5 || lampShare <= 0.0) return;

    float3 positionOS = TransformWorldToObject(positionWS);
    float x = dot(LampBreakRightPlane.xyz, positionOS) + LampBreakRightPlane.w;
    float z = dot((float3)LampBreakFrontPlane.xyz, positionOS) + (float)LampBreakFrontPlane.w;
    float bit = z >= 0.0 ? (x >= 0.0 ? 2.0 : 1.0) : (x >= 0.0 ? 8.0 : 4.0);
    half broken = (half)fmod(floor(mask / bit + 0.01), 2.0) * lampShare;
    if (broken <= 0.0) return;

    // Object space in metres (uniform scale: the right plane's normal length is metres per object unit).
    half crack = LampBreakCracks(positionOS * length(LampBreakRightPlane.xyz));
    half3 lens = surface.albedo * LampBreakDarkness;
    lens = lerp(lens, half3(0.62, 0.64, 0.66) * LampBreakCrackBrightness, crack);
    surface.albedo = lerp(surface.albedo, lens, broken);
    surface.emission *= 1.0 - broken;
    surface.smoothness = lerp(surface.smoothness, lerp(0.45h, 0.15h, crack), broken);
    surface.metallic = lerp(surface.metallic, 0.0h, broken);
}

#endif
