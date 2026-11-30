#ifndef ELSE_HEARTBREAK_LEGACY_BAKED_LIGHTING_INCLUDED
#define ELSE_HEARTBREAK_LEGACY_BAKED_LIGHTING_INCLUDED

#include "Lighting.cginc"

float _LegacyDualLightmap;
float _LegacyBakedShadowDistance;

half3 LegacyBakedDecode(half4 encoded)
{
    return (8 * encoded.a) * encoded.rgb;
}

half LegacyBakedFade(float3 worldPosition)
{
    float shadowRange = min(_LegacyBakedShadowDistance, _ProjectionParams.z);
    float eyeDepth = abs(mul(UNITY_MATRIX_V, float4(worldPosition, 1)).z);

    // Unity 4 close-fit shadow projection fades across the last fifth of the range.
    return shadowRange > 0 ? saturate(5 * eyeDepth / shadowRange - 4) : 1;
}

void LegacyBakedLighting(UnityGIInput input, inout UnityGI gi)
{
#ifdef LIGHTMAP_ON
    half4 farAtlas = UNITY_SAMPLE_TEX2D(unity_Lightmap, input.lightmapUV.xy);
    half3 baked = LegacyBakedDecode(farAtlas);

    #ifdef DIRLIGHTMAP_COMBINED
    if (_LegacyDualLightmap > 0.5) {
        half4 nearAtlas = UNITY_SAMPLE_TEX2D_SAMPLER(unity_LightmapInd, unity_Lightmap, input.lightmapUV.xy);
        half fade = LegacyBakedFade(input.worldPos);

        // The Unity 4 light prepass fades realtime lights out as the far atlas fades in.
        baked = lerp(LegacyBakedDecode(nearAtlas), baked, fade);
        gi.light = input.light;
        gi.light.color *= input.atten * (1 - fade);
    }
    #endif

    gi.indirect.diffuse = baked;
#endif
}

half4 LightingLegacyBakedLambert(SurfaceOutput surface, UnityGI gi)
{
    return LightingLambert(surface, gi);
}

void LightingLegacyBakedLambert_GI(SurfaceOutput surface, UnityGIInput input, inout UnityGI gi)
{
    LightingLambert_GI(surface, input, gi);
    LegacyBakedLighting(input, gi);
}

half4 LightingLegacyBakedBlinnPhong(SurfaceOutput surface, half3 viewDir, UnityGI gi)
{
    return LightingBlinnPhong(surface, viewDir, gi);
}

void LightingLegacyBakedBlinnPhong_GI(SurfaceOutput surface, UnityGIInput input, inout UnityGI gi)
{
    LightingBlinnPhong_GI(surface, input, gi);
    LegacyBakedLighting(input, gi);
}

void LegacyBakedFinalColor(Input input, SurfaceOutput surface, inout fixed4 color)
{
#ifdef UNITY_PASS_FORWARDADD
    if (_LegacyDualLightmap > 0.5)
        color.rgb *= 1 - LegacyBakedFade(input.worldPos);
#endif
}

#endif
