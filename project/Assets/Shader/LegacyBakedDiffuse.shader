// Unity built-in shader source. Copyright (c) 2016 Unity Technologies. MIT license (see license.txt)

Shader "ElseHeartbreak/Legacy Baked/Diffuse" {
Properties {
    [HideInInspector] _LegacyDualLightmap ("Legacy Near/Far Lightmaps", Float) = 0
    _Color ("Main Color", Color) = (1,1,1,1)
    _MainTex ("Base (RGB)", 2D) = "white" {}
}
SubShader {
    Tags { "RenderType"="Opaque" }
    LOD 200

CGPROGRAM
#pragma surface surf LegacyBakedLambert exclude_path:deferred fullforwardshadows finalcolor:LegacyBakedFinalColor
#pragma target 3.0

sampler2D _MainTex;
fixed4 _Color;

struct Input {
    float2 uv_MainTex;
    float3 worldPos;
};

#include "LegacyBakedLighting.cginc"

void surf (Input IN, inout SurfaceOutput o) {
    fixed4 c = tex2D(_MainTex, IN.uv_MainTex) * _Color;
    o.Albedo = c.rgb;
    o.Alpha = c.a;
}
ENDCG
}

Fallback "Legacy Shaders/Diffuse"
}
