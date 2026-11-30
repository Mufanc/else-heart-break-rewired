Shader "FX/Water4" {
Properties {
 _ReflectionTex ("Internal reflection", 2D) = "white" {}
 _MainTex ("Fallback texture", 2D) = "black" {}
 _ShoreTex ("Shore & Foam texture ", 2D) = "black" {}
 _BumpMap ("Normals ", 2D) = "bump" {}
 _DistortParams ("Distortions (Bump waves, Reflection, Fresnel power, Fresnel bias)", Vector) = (1,1,2,1.15)
 _InvFadeParemeter ("Auto blend parameter (Edge, Shore, Distance scale)", Vector) = (0.15,0.15,0.5,1)
 _AnimationTiling ("Animation Tiling (Displacement)", Vector) = (2.2,2.2,-1.1,-1.1)
 _AnimationDirection ("Animation Direction (displacement)", Vector) = (1,1,1,1)
 _BumpTiling ("Bump Tiling", Vector) = (1,1,-2,3)
 _BumpDirection ("Bump Direction & Speed", Vector) = (1,1,-1,1)
 _FresnelScale ("FresnelScale", Range(0.15,4)) = 0.75
 _BaseColor ("Base color", Color) = (0.54,0.95,0.99,0.5)
 _ReflectionColor ("Reflection color", Color) = (0.54,0.95,0.99,0.5)
 _SpecularColor ("Specular color", Color) = (0.72,0.72,0.72,1)
 _WorldLightDir ("Specular light direction", Vector) = (0,0.1,-0.5,0)
 _Shininess ("Shininess", Range(2,500)) = 200
 _Foam ("Foam (intensity, cutoff)", Vector) = (0.1,0.375,0,0)
 _GerstnerIntensity ("Per vertex displacement", Float) = 1
 _GAmplitude ("Wave Amplitude", Vector) = (0.3,0.35,0.25,0.25)
 _GFrequency ("Wave Frequency", Vector) = (1.3,1.35,1.25,1.25)
 _GSteepness ("Wave Steepness", Vector) = (1,1,1,1)
 _GSpeed ("Wave Speed", Vector) = (1.2,1.375,1.1,1.5)
 _GDirectionAB ("Wave Direction", Vector) = (0.3,0.85,0.85,0.25)
 _GDirectionCD ("Wave Direction", Vector) = (0.1,0.9,0.5,0.5)
}
CGINCLUDE
#include "UnityCG.cginc"

sampler2D _BumpMap, _ReflectionTex, _RefractionTex, _ShoreTex;
UNITY_DECLARE_DEPTH_TEXTURE(_CameraDepthTexture);

float4 _BumpTiling, _BumpDirection;
float4 _GAmplitude, _GFrequency, _GSteepness, _GSpeed, _GDirectionAB, _GDirectionCD;
float4 _DistortParams, _InvFadeParemeter, _Foam;
float4 _BaseColor, _ReflectionColor, _SpecularColor, _WorldLightDir;
float _GerstnerIntensity, _Shininess, _FresnelScale;

struct Varyings {
    float4 pos : SV_POSITION;
    float4 normal : TEXCOORD0;
    float4 incident : TEXCOORD1;
    float4 waves : TEXCOORD2;
    float4 screen : TEXCOORD3;
    float4 grab : TEXCOORD4;
};

float4 Phase(float2 position)
{
    float4 projection = float4(dot(_GDirectionAB.xy, position), dot(_GDirectionAB.zw, position),
        dot(_GDirectionCD.xy, position), dot(_GDirectionCD.zw, position));

    return projection * _GFrequency + _Time.y * _GSpeed;
}

void Gerstner(float2 position, out float3 offset, out float3 normal)
{
    float4 directionsX = float4(_GDirectionAB.xz, _GDirectionCD.xz);
    float4 directionsZ = float4(_GDirectionAB.yw, _GDirectionCD.yw);
    float4 wavePhase = Phase(position);
    float4 horizontal = cos(wavePhase) * _GSteepness * _GAmplitude;

    offset = float3(dot(horizontal, directionsX), dot(sin(wavePhase), _GAmplitude), dot(horizontal, directionsZ));

    float4 slope = cos(Phase(position + offset.xz)) * _GFrequency * _GAmplitude;
    float2 horizontalNormal = -float2(dot(slope, directionsX), dot(slope, directionsZ)) * _GerstnerIntensity;

    normal = normalize(float3(horizontalNormal.x, 2, horizontalNormal.y));
}

float LegacyClipDepth(float4 clipPosition)
{
#if defined(UNITY_REVERSED_Z)
    return clipPosition.w - 2 * clipPosition.z;
#elif defined(SHADER_API_GLCORE) || defined(SHADER_API_GLES) || defined(SHADER_API_GLES3)
    return clipPosition.z;
#else
    return 2 * clipPosition.z - clipPosition.w;
#endif
}

Varyings vert(appdata_base v)
{
    Varyings o;
    float4 world = mul(unity_ObjectToWorld, v.vertex);
    float3 offset = 0;
    float3 meshOffset = 0;
    float3 normal = float3(0, 1, 0);

#if defined(WATER_VERTEX_DISPLACEMENT_ON)
    float3x3 objectToWorld = (float3x3)unity_ObjectToWorld;
    float3 axisScale = float3(length(mul(objectToWorld, float3(1, 0, 0))),
        length(mul(objectToWorld, float3(0, 1, 0))), length(mul(objectToWorld, float3(0, 0, 1))));
    bool nonUniform = abs(axisScale.x - axisScale.y) >= 0.0001 || abs(axisScale.y - axisScale.z) >= 0.0001;
    float inverseScale = nonUniform ? 1 : rcp(axisScale.x);

    // Unity 4 baked nonuniform scale into the render mesh before applying the wave.
    Gerstner(world.xz * inverseScale, offset, normal);
    meshOffset = nonUniform ? offset / axisScale : offset;
#endif

    float4 displaced = float4(v.vertex.xyz + meshOffset, v.vertex.w);
    float4 displacedWorld = mul(unity_ObjectToWorld, displaced);

    o.pos = UnityObjectToClipPos(displaced);
    o.normal = float4(normal, 1);
    o.incident = float4(world.xyz - _WorldSpaceCameraPos, saturate(offset.y));
    o.waves = (displacedWorld.xzxz + _Time.x * _BumpDirection) * _BumpTiling;
    o.screen = ComputeScreenPos(o.pos);
    o.screen.z = LegacyClipDepth(o.pos);
    o.grab = ComputeGrabScreenPos(o.pos);

    return o;
}

float2 WaveNormal(float4 uv)
{
    float2 first = tex2D(_BumpMap, uv.xy).ag;
    float2 second = tex2D(_BumpMap, uv.zw).ag;

    return first + second - 1;
}

float3 WaterNormal(float3 baseNormal, float4 uv)
{
    float2 waves = WaveNormal(uv) * _DistortParams.x;

    return normalize(baseNormal + float3(waves.x, 0, waves.y));
}

float Fresnel(float3 incident, float3 normal)
{
    normal.xz *= _FresnelScale;
    float grazing = saturate(1 - max(dot(-incident, normal), 0));

    return saturate(_DistortParams.w + (1 - _DistortParams.w) * pow(grazing, _DistortParams.z));
}

float3 Specular(float3 incident, float3 normal)
{
    float3 halfway = -normalize(_WorldLightDir.xyz + incident);

    return pow(max(dot(normal, halfway), 0), _Shininess) * _SpecularColor.rgb;
}

float3 ReflectWater(float4 screen, float4 distortion)
{
#if defined(WATER_REFLECTIVE)
    float3 reflection = tex2Dproj(_ReflectionTex, UNITY_PROJ_COORD(screen + distortion)).rgb;

    return lerp(reflection, _ReflectionColor.rgb, _ReflectionColor.a);
#else
    return _ReflectionColor.rgb;
#endif
}

float4 fragHigh(Varyings i) : SV_Target
{
    float3 normal = WaterNormal(i.normal.xyz, i.waves);
    float3 incident = normalize(i.incident.xyz);
    float4 distortion = float4(normal.xz * _DistortParams.y * 10, 0, 0);
    float4 distortedGrab = i.grab + distortion;
    float3 refraction = tex2Dproj(_RefractionTex, UNITY_PROJ_COORD(distortedGrab)).rgb;
    float alpha = 1;
    float shore = 0;

#if defined(WATER_EDGEBLEND_ON)
    // The depth and GrabPass textures can have different Y origins on Metal.
    float4 distortedDepth = i.screen + distortion;
#if UNITY_UV_STARTS_AT_TOP
    distortedDepth.y = i.screen.y - distortion.y * _ProjectionParams.x;
#else
    distortedDepth.y = i.screen.y + distortion.y * _ProjectionParams.x;
#endif
    float offsetDepth = LinearEyeDepth(SAMPLE_DEPTH_TEXTURE_PROJ(_CameraDepthTexture, UNITY_PROJ_COORD(distortedDepth)));

    if (offsetDepth < i.screen.z) {
        refraction = tex2Dproj(_RefractionTex, UNITY_PROJ_COORD(i.grab)).rgb;
    }

    float depth = LinearEyeDepth(SAMPLE_DEPTH_TEXTURE_PROJ(_CameraDepthTexture, UNITY_PROJ_COORD(i.screen)));
    float2 edge = saturate(_InvFadeParemeter.xy * (depth - i.screen.w));

    alpha = edge.x;
    shore = 1 - edge.y;
#endif

    float3 tintedBase = _BaseColor.rgb - (i.incident.w * _InvFadeParemeter.w) * float3(0.15, 0.03, 0.01);
    float3 bodyColor = lerp(refraction, tintedBase, _BaseColor.a);
    float3 reflected = ReflectWater(i.screen, distortion);
    float3 firstFoam = tex2D(_ShoreTex, i.waves.xy * 2).rgb;
    float3 secondFoam = tex2D(_ShoreTex, i.waves.zw * 2).rgb;
    float3 foam = (firstFoam * secondFoam - 0.125) * _Foam.x * (shore + saturate(i.incident.w - _Foam.y));
    float3 color = lerp(bodyColor, reflected, Fresnel(incident, normal)) + Specular(incident, normal) + foam;

    return float4(color, alpha);
}

float4 fragMedium(Varyings i) : SV_Target
{
    float3 normal = WaterNormal(normalize(i.normal.xyz), i.waves);
    float3 incident = normalize(i.incident.xyz);
    float4 distortion = float4(normal.xz * _DistortParams.y * 10, 0, 0);
    float fresnel = Fresnel(incident, normal);
    float3 reflected = ReflectWater(i.screen, distortion);
    float3 color = lerp(_BaseColor.rgb, reflected, saturate(2 * fresnel)) + Specular(incident, normal);
    float alpha = saturate(0.5 + fresnel);

#if defined(WATER_EDGEBLEND_ON)
    float depth = LinearEyeDepth(SAMPLE_DEPTH_TEXTURE_PROJ(_CameraDepthTexture, UNITY_PROJ_COORD(i.screen)));

    alpha *= saturate(_InvFadeParemeter.x * (depth - i.screen.z));
#endif

    return float4(color, alpha);
}

float4 fragLow(Varyings i) : SV_Target
{
    float3 normal = WaterNormal(float3(0, 1, 0), i.waves);
    float3 incident = normalize(i.incident.xyz);
    float reflection = saturate(2 * Fresnel(incident, normal));
    float3 color = lerp(_BaseColor.rgb, _ReflectionColor.rgb, reflection) + Specular(incident, normal);

    return float4(color, saturate(0.5 + reflection));
}
ENDCG

SubShader {
    LOD 500
    Tags { "RenderType"="Opaque" }

    GrabPass { "_RefractionTex" }

    Pass {
        ZWrite Off
        Cull Off
        Blend SrcAlpha OneMinusSrcAlpha
        ColorMask RGB

        CGPROGRAM
        #pragma target 3.0
        #pragma vertex vert
        #pragma fragment fragHigh
        #pragma multi_compile WATER_VERTEX_DISPLACEMENT_ON WATER_VERTEX_DISPLACEMENT_OFF
        #pragma multi_compile WATER_EDGEBLEND_ON WATER_EDGEBLEND_OFF
        #pragma multi_compile WATER_REFLECTIVE WATER_SIMPLE
        ENDCG
    }
}

SubShader {
    LOD 300
    Tags { "RenderType"="Opaque" }

    Pass {
        ZWrite Off
        Cull Off
        Blend SrcAlpha OneMinusSrcAlpha
        ColorMask RGB

        CGPROGRAM
        #pragma target 3.0
        #pragma vertex vert
        #pragma fragment fragMedium
        #pragma multi_compile WATER_VERTEX_DISPLACEMENT_ON WATER_VERTEX_DISPLACEMENT_OFF
        #pragma multi_compile WATER_EDGEBLEND_ON WATER_EDGEBLEND_OFF
        #pragma multi_compile WATER_REFLECTIVE WATER_SIMPLE
        ENDCG
    }
}

SubShader {
    LOD 200
    Tags { "RenderType"="Opaque" }

    Pass {
        ZWrite Off
        Cull Off
        Blend SrcAlpha OneMinusSrcAlpha
        ColorMask RGB

        CGPROGRAM
        #pragma target 3.0
        #pragma vertex vert
        #pragma fragment fragLow
        ENDCG
    }
}
Fallback "Legacy Shaders/Transparent/Diffuse"
}
