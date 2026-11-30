Shader "Custom/AnimatedScrollingTexture" {
Properties {
 _MainTex ("Base (RGB) Transparency (A)", 2D) = "white" {}
 _repeatHorizontal ("Repeat horizontal", Float) = 16
 _repeatVertical ("Repeat vertical", Float) = 16
 _speed ("Animation speed", Float) = 1
}
SubShader {
    Tags { "Queue"="Transparent" "RenderType"="Transparent" }

    CGINCLUDE
    #include "UnityCG.cginc"
    #include "Lighting.cginc"
    #include "AutoLight.cginc"

    sampler2D _MainTex;
    float4 _MainTex_ST;
    float _repeatHorizontal, _repeatVertical, _speed;

    float2 DiffuseUV(float2 uv)
    {
        float column = trunc(_Time.z * _speed) / _repeatHorizontal;
        float row = trunc(column) / _repeatVertical;

        return TRANSFORM_TEX(uv + float2(column, row), _MainTex);
    }
    ENDCG

    Pass {
        Name "FORWARD"
        Tags { "LightMode"="ForwardBase" }
        ZWrite Off
        Blend SrcAlpha One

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
            float4 baked = UNITY_SAMPLE_TEX2D(unity_Lightmap, i.lightmap);
            float3 light = 8 * baked.rgb * baked.a;

#ifdef SHADOWS_SCREEN
            light = max(min(light, 2 * baked.rgb * shadow), light * shadow);
#endif
#else
            float lambert = max(0, dot(i.normal, _WorldSpaceLightPos0.xyz));
            float3 light = i.ambient + 2 * _LightColor0.rgb * lambert * shadow;
#endif

            return float4(albedo.rgb * light, albedo.a);
        }
        ENDCG
    }

    Pass {
        Name "FORWARD"
        Tags { "LightMode"="ForwardAdd" }
        ZWrite Off
        Blend One One

        CGPROGRAM
        #pragma target 3.0
        #pragma vertex vert
        #pragma fragment frag
        #pragma multi_compile_fwdadd

        struct Varyings {
            float4 pos : SV_POSITION;
            float2 uv : TEXCOORD0;
            float3 normal : TEXCOORD1;
            float3 worldPosition : TEXCOORD2;
            UNITY_LIGHTING_COORDS(3, 4)
        };

        Varyings vert(appdata_full v)
        {
            Varyings o;

            o.pos = UnityObjectToClipPos(v.vertex);
            o.uv = DiffuseUV(v.texcoord.xy);
            o.normal = UnityObjectToWorldNormal(v.normal);
            o.worldPosition = mul(unity_ObjectToWorld, v.vertex).xyz;
            UNITY_TRANSFER_LIGHTING(o, v.texcoord1.xy);

            return o;
        }

        float4 frag(Varyings i) : SV_Target
        {
            float3 lightDirection = UnityWorldSpaceLightDir(i.worldPosition);
#ifndef USING_DIRECTIONAL_LIGHT
            lightDirection = normalize(lightDirection);
#endif
            float lambert = max(0, dot(i.normal, lightDirection));
            float3 albedo = tex2D(_MainTex, i.uv).rgb;
            UNITY_LIGHT_ATTENUATION(attenuation, i, i.worldPosition);

            return float4(2 * albedo * _LightColor0.rgb * lambert * attenuation, 0);
        }
        ENDCG
    }
}
Fallback "Legacy Shaders/Diffuse"
}
