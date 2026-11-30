Shader "ElseHeartbreak/Legacy Baked/IlluminDiffuse" {
Properties {
    [HideInInspector] _LegacyDualLightmap ("Legacy Near/Far Lightmaps", Float) = 0
 _Color ("Main Color", Color) = (1,1,1,1)
 _MainTex ("Base (RGB) Gloss (A)", 2D) = "white" {}
 _Illum ("Illumin (A)", 2D) = "white" {}
 _EmissionLM ("Emission (Lightmapper)", Float) = 0
}
    SubShader{
        Tags { "RenderType" = "Opaque" }
        LOD 200
        CGPROGRAM
#pragma surface surf LegacyBakedLambert exclude_path:deferred fullforwardshadows finalcolor:LegacyBakedFinalColor
#pragma target 3.0
        sampler2D _MainTex;
        sampler2D _Illum;
        fixed4 _Color;
        struct Input
        {
            float2 uv_MainTex;
            float2 uv_Illum;
            float3 worldPos;
        };

#include "LegacyBakedLighting.cginc"
        void surf(Input IN, inout SurfaceOutput o)
        {
            fixed4 c = tex2D(_MainTex, IN.uv_MainTex) * _Color;
            o.Albedo = c.rgb;
            o.Emission = c.rgb * tex2D(_Illum, IN.uv_Illum).a;
        }
        ENDCG

        UsePass "Legacy Shaders/VertexLit/SHADOWCASTER"
    }
    Fallback "Self-Illumin/Diffuse"
}
