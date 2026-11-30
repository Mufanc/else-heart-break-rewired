Shader "FX/Water" {
Properties {
 _WaveScale ("Wave scale", Range(0.02,0.15)) = 0.063
 _ReflDistort ("Reflection distort", Range(0,1.5)) = 0.44
 _RefrDistort ("Refraction distort", Range(0,1.5)) = 0.4
 _RefrColor ("Refraction color", Color) = (0.34,0.85,0.92,1)
 _Fresnel ("Fresnel (A) ", 2D) = "gray" {}
 _BumpMap ("Normalmap ", 2D) = "bump" {}
 WaveSpeed ("Wave speed (map1 x,y; map2 x,y)", Vector) = (19,9,-16,-7)
 _ReflectiveColor ("Reflective color (RGB) fresnel (A) ", 2D) = "" {}
 _ReflectiveColorCube ("Reflective color cube (RGB) fresnel (A)", CUBE) = "" {}
 _HorizonColor ("Simple water horizon color", Color) = (0.172,0.463,0.435,1)
 _MainTex ("Fallback texture", 2D) = "" {}
 _ReflectionTex ("Internal Reflection", 2D) = "" {}
 _RefractionTex ("Internal Refraction", 2D) = "" {}
}
CGINCLUDE
#include "UnityCG.cginc"

sampler2D _BumpMap, _ReflectionTex, _RefractionTex, _ReflectiveColor, _Fresnel, _MainTex;
samplerCUBE _ReflectiveColorCube;
float4 _WaveScale4, _WaveOffset, _RefrColor, _HorizonColor;
float4x4 _WaveMatrix, _WaveMatrix2, _Reflection;
float _ReflDistort, _RefrDistort;

struct WaterVaryings {
    float4 pos : SV_POSITION;
    float4 screen : TEXCOORD0;
    float4 waves : TEXCOORD1;
    float3 viewDirection : TEXCOORD2;
};

WaterVaryings vertWater(appdata_base v)
{
    WaterVaryings o;
    float scale = length(mul((float3x3)unity_ObjectToWorld, float3(1, 0, 0)));
    float3 localCamera = mul(unity_WorldToObject, float4(_WorldSpaceCameraPos, 1)).xyz;

    o.pos = UnityObjectToClipPos(v.vertex);
    o.screen = ComputeScreenPos(o.pos);
    o.waves = v.vertex.xzxz * _WaveScale4 * scale + _WaveOffset;
    o.viewDirection = (localCamera / scale - v.vertex.xyz).xzy;

    return o;
}

float3 DecodeWave(float4 encoded)
{
    float2 xy = encoded.ag * 2 - 1;

    return float3(xy, sqrt(1 - saturate(dot(xy, xy))));
}

float4 fragWater(WaterVaryings i) : SV_Target
{
    float3 bump1 = DecodeWave(tex2D(_BumpMap, i.waves.xy));
    float3 bump2 = DecodeWave(tex2D(_BumpMap, i.waves.wz));
    float3 bump = (bump1 + bump2) * 0.5;
    float facing = dot(normalize(i.viewDirection), bump);
    float4 reflectionUV = i.screen;
    float4 refractionUV = i.screen;

#if defined(WATER_REFRACTIVE) || defined(WATER_REFLECTIVE)
    reflectionUV.xy += bump.xy * _ReflDistort;
    float4 reflection = tex2Dproj(_ReflectionTex, UNITY_PROJ_COORD(reflectionUV));
#endif

#if defined(WATER_REFRACTIVE)
    refractionUV.xy -= bump.xy * _RefrDistort;
    float4 refraction = tex2Dproj(_RefractionTex, UNITY_PROJ_COORD(refractionUV)) * _RefrColor;
    float fresnel = tex2D(_Fresnel, facing.xx).a;

    return lerp(refraction, reflection, fresnel);
#elif defined(WATER_REFLECTIVE)
    float4 tint = tex2D(_ReflectiveColor, facing.xx);

    return float4(lerp(tint.rgb, reflection.rgb, tint.a), reflection.a * tint.a);
#else
    float4 tint = tex2D(_ReflectiveColor, facing.xx);

    return float4(lerp(tint.rgb, _HorizonColor.rgb, tint.a), _HorizonColor.a);
#endif
}

struct FixedVaryings {
    float4 pos : SV_POSITION;
    float4 waves : TEXCOORD0;
    float3 reflectionDirection : TEXCOORD1;
};

FixedVaryings vertFixed(appdata_base v)
{
    FixedVaryings o;
    float3 view = mul(UNITY_MATRIX_MV, v.vertex).xyz;
    float3 normal = normalize(mul((float3x3)UNITY_MATRIX_IT_MV, v.normal));

    o.pos = UnityObjectToClipPos(v.vertex);
    o.waves.xy = mul(_WaveMatrix, float4(v.texcoord.xy, 0, 1)).xy;
    o.waves.zw = mul(_WaveMatrix2, float4(v.texcoord.xy, 0, 1)).xy;
    o.reflectionDirection = mul((float3x3)_Reflection, reflect(normalize(view), normal));

    return o;
}

float4 fragThreeStages(FixedVaryings i) : SV_Target
{
    float3 waves = 0.5 * (tex2D(_MainTex, i.waves.xy).rgb + tex2D(_MainTex, i.waves.zw).rgb);
    float3 reflection = texCUBE(_ReflectiveColorCube, i.reflectionDirection).rgb;

    return float4(reflection + waves - 0.5, 0.5);
}

float4 fragTwoStages(FixedVaryings i) : SV_Target
{
    float3 waves = tex2D(_MainTex, i.waves.xy).rgb;
    float3 reflection = texCUBE(_ReflectiveColorCube, i.reflectionDirection).rgb;

    return float4(reflection + waves - 0.5, 0.5);
}

float4 fragOneStage(FixedVaryings i) : SV_Target
{
    return float4(tex2D(_MainTex, i.waves.xy).rgb, 0);
}
ENDCG

SubShader {
    Tags { "RenderType"="Opaque" "WaterMode"="Refractive" }

    Pass {
        CGPROGRAM
        #pragma target 3.0
        #pragma vertex vertWater
        #pragma fragment fragWater
        #pragma multi_compile WATER_REFRACTIVE WATER_REFLECTIVE WATER_SIMPLE
        ENDCG
    }
}
SubShader {
    Tags { "RenderType"="Opaque" "WaterMode"="Simple" }

    Pass {
        CGPROGRAM
        #pragma vertex vertFixed
        #pragma fragment fragThreeStages
        ENDCG
    }
}
SubShader {
    Tags { "RenderType"="Opaque" "WaterMode"="Simple" }

    Pass {
        CGPROGRAM
        #pragma vertex vertFixed
        #pragma fragment fragTwoStages
        ENDCG
    }
}
SubShader {
    Tags { "RenderType"="Opaque" "WaterMode"="Simple" }

    Pass {
        CGPROGRAM
        #pragma vertex vertFixed
        #pragma fragment fragOneStage
        ENDCG
    }
}
}
