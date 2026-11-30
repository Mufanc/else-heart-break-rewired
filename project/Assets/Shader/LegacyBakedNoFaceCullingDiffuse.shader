Shader "ElseHeartbreak/Legacy Baked/NoFaceCullingDiffuse" {
Properties {
    [HideInInspector] _LegacyDualLightmap ("Legacy Near/Far Lightmaps", Float) = 0
 _MainTex ("Base (RGB)", 2D) = "white" {}
}
    SubShader{
        Tags { "RenderType" = "Opaque" }
        LOD 200
        Cull Off
        CGPROGRAM
#pragma surface surf LegacyBakedLambert exclude_path:deferred fullforwardshadows finalcolor:LegacyBakedFinalColor
#pragma target 3.0
        sampler2D _MainTex;
        struct Input
        {
            float2 uv_MainTex;
            float3 worldPos;
        };

#include "LegacyBakedLighting.cginc"
        void surf(Input IN, inout SurfaceOutput o)
        {
            float4 c = tex2D(_MainTex, IN.uv_MainTex);
            o.Albedo = c.rgb;
        }
        ENDCG

        UsePass "Legacy Shaders/VertexLit/SHADOWCASTER"
    }
    Fallback "BothFaceCullingDiffuse"
}
