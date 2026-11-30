Shader "Special/DiffuseDualLightmap" {
Properties {
 _MainTex ("Base (RGB)", 2D) = "white" {}
 _DayNightRatio ("_DayNightRatio", Range(0,1)) = 0.5
}
SubShader {
    LOD 200
    Tags { "RenderType"="Opaque" }

    CGINCLUDE
    #include "UnityCG.cginc"
    #include "Lighting.cginc"
    #include "AutoLight.cginc"

    sampler2D _MainTex;
    float4 _MainTex_ST;
    float _DayNightRatio;

    float2 DiffuseUV(float2 uv)
    {
        return TRANSFORM_TEX(uv, _MainTex);
    }
    ENDCG

    Pass {
        Name "FORWARD"
        Tags { "LightMode"="ForwardBase" }

        CGPROGRAM
        #pragma target 3.0
        #pragma vertex vert
        #pragma fragment frag
        #pragma multi_compile_fwdbase

        struct Varyings {
            float4 pos : SV_POSITION;
            float2 uv : TEXCOORD0;
            float3 normal : TEXCOORD1;
            float3 ambient : TEXCOORD2;
            float2 lightmap : TEXCOORD3;
            SHADOW_COORDS(4)
        };

        Varyings vert(appdata_full v)
        {
            Varyings o;
            o.pos = UnityObjectToClipPos(v.vertex);
            o.uv = DiffuseUV(v.texcoord.xy);
            o.normal = UnityObjectToWorldNormal(v.normal);
            o.ambient = ShadeSH9(float4(o.normal, 1));
            o.lightmap = v.texcoord1.xy * unity_LightmapST.xy + unity_LightmapST.zw;
#ifdef VERTEXLIGHT_ON
            float3 worldPosition = mul(unity_ObjectToWorld, v.vertex).xyz;

            o.ambient += Shade4PointLights(unity_4LightPosX0, unity_4LightPosY0, unity_4LightPosZ0,
                unity_LightColor[0].rgb, unity_LightColor[1].rgb, unity_LightColor[2].rgb, unity_LightColor[3].rgb,
                unity_4LightAtten0, worldPosition, o.normal);
#endif
            TRANSFER_SHADOW(o);

            return o;
        }

        float4 frag(Varyings i) : SV_Target
        {
            float4 albedo = tex2D(_MainTex, i.uv);
            float shadow = SHADOW_ATTENUATION(i);

#ifdef LIGHTMAP_ON
            float2 dayUV = float2(i.lightmap.x * 0.5, i.lightmap.y);
            float4 day = UNITY_SAMPLE_TEX2D(unity_Lightmap, dayUV);
            float4 night = UNITY_SAMPLE_TEX2D(unity_Lightmap, dayUV + float2(0.5, 0));
            float3 light = 8 * lerp(night.rgb * night.a, day.rgb * day.a, _DayNightRatio);

#ifdef SHADOWS_SCREEN
            float3 encodedLight = lerp(night.rgb, day.rgb, _DayNightRatio);

            light = max(min(light, 2 * encodedLight * shadow), light * shadow);
#endif
#else
            float lambert = max(0, dot(i.normal, _WorldSpaceLightPos0.xyz));
            float3 light = i.ambient + 2 * _LightColor0.rgb * lambert * shadow;
#endif

            return float4(albedo.rgb * light, albedo.a);
        }
        ENDCG
    }
}
Fallback "Legacy Shaders/Diffuse"
}
