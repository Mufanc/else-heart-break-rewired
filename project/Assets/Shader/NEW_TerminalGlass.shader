Shader "Special/TerminalGlass" {
Properties {
 _ReflectionStartVal ("Reflection", Range(0,1)) = 0.5
 _BumpAmt ("Glass Distortion", Float) = 0
 _GlowRadius ("Glow Blur Radius", Range(0.01,5)) = 0
 _DiscRadius ("Normal Blur Radius", Float) = 1
 _MainTex ("MainTex (RGBA)", 2D) = "transparent" {}
 _MainTexWidth ("NormalMapWidth", Float) = 512
 _MainTexHeight ("NormalMapHeight", Float) = 512
 _BumpMap ("Glass Bump", 2D) = "bump" {}
 _ScanlineTexture ("_ScanlineTexture (RGBA)", 2D) = "transparent" {}
 _ScanlineAmt ("_ScanlineAmt", Range(0,1)) = 0.5
 _Color ("Main Color", Color) = (1,1,1,1)
 _ReflectColor ("Reflection Color", Color) = (1,1,1,0.5)
 _Cube ("Reflection Cubemap", CUBE) = "" {}
}
SubShader {
    Tags { "Queue"="Geometry" }

    Pass {
        Name "BASE"
        Tags { "LightMode"="Always" }

        CGPROGRAM
        #pragma target 3.0
        #pragma vertex vert
        #pragma fragment frag
        #include "UnityCG.cginc"

        sampler2D _MainTex, _BumpMap, _ScanlineTexture;
        samplerCUBE _Cube;
        float4 _MainTex_ST, _BumpMap_ST, _ScanlineTexture_ST;
        float4 _Color, _ReflectColor;
        float _BumpAmt, _GlowRadius, _ReflectionStartVal, _MainTexWidth, _DiscRadius, _ScanlineAmt;

        static const float2 disk[13] = {
            float2(0, 0),
            float2(-0.52603161, 0.83976978),
            float2(-0.3389031, -0.051568091),
            float2(0.32077739, 0.3453868),
            float2(-0.770082, 0.35699761),
            float2(0.069427922, 0.80825478),
            float2(-0.99055862, -0.1151669),
            float2(-0.1523833, -0.55888587),
            float2(0.60309529, -0.13378569),
            float2(0.26136169, -0.88099033),
            float2(-0.67786431, -0.6327135),
            float2(0.74130648, -0.66994542),
            float2(0.76258141, 0.62184912)
        };

        struct Varyings {
            float4 pos : SV_POSITION;
            float4 mainBump : TEXCOORD0;
            float2 scanline : TEXCOORD1;
            float3 incident : TEXCOORD2;
            float3 tangent : TEXCOORD3;
            float3 bitangent : TEXCOORD4;
            float3 normal : TEXCOORD5;
        };

        Varyings vert(appdata_full v)
        {
            Varyings o;
            float3x3 objectToWorld = (float3x3)unity_ObjectToWorld;
            float inverseScale = rcp(length(mul(objectToWorld, float3(1, 0, 0))));

            o.pos = UnityObjectToClipPos(v.vertex);
            o.mainBump = float4(TRANSFORM_TEX(v.texcoord.xy, _MainTex), TRANSFORM_TEX(v.texcoord.xy, _BumpMap));
            o.scanline = TRANSFORM_TEX(v.texcoord.xy, _ScanlineTexture);
            o.incident = mul(unity_ObjectToWorld, v.vertex).xyz - _WorldSpaceCameraPos;
            o.tangent = mul(objectToWorld, v.tangent.xyz) * inverseScale;
            o.bitangent = mul(objectToWorld, cross(v.normal, v.tangent.xyz) * v.tangent.w) * inverseScale;
            o.normal = mul(objectToWorld, v.normal) * inverseScale;

            return o;
        }

        float4 frag(Varyings i) : SV_Target
        {
            float2 sum = 0;
            float normalRadius = _DiscRadius / _MainTexWidth;

            [unroll]
            for (int tap = 0; tap < 13; tap++) {
                float4 encoded = tex2D(_BumpMap, i.mainBump.zw + disk[tap] * normalRadius);

                sum += encoded.ag;
            }

            float2 bump = sum * 0.154 - 1;
            float2 displacement = bump * _BumpAmt;
            float2 uv = i.mainBump.xy + displacement;
            float3 glow = 0;
            float glowRadius = _GlowRadius / _MainTexWidth;

            [unroll]
            for (int tap = 0; tap < 13; tap++) {
                glow += tex2D(_MainTex, uv + disk[tap] * glowRadius).rgb;
            }

            float3 color = tex2D(_MainTex, uv).rgb + glow * 0.077;
            float lowEdge = min(uv.x, uv.y);
            float highEdge = 1 - max(uv.x, uv.y);

            if (lowEdge <= 0) {
                color *= 1 - saturate(abs(lowEdge) * 100);
            }

            if (highEdge <= 0) {
                float fade = saturate(abs(highEdge) * 128);

                color *= (1 - fade) * (1 - fade);
                color += (0.01 - color) * (0.5 * fade);
            }

            float scanline = tex2D(_ScanlineTexture, i.scanline + displacement * 0.5).a;
            float normalZ = sqrt(1 - dot(bump, bump));
            float3 normal = i.tangent * bump.x + i.bitangent * bump.y + i.normal * normalZ;
            float reflection = saturate(dot(normalize(i.incident), normalize(normal)) + _ReflectionStartVal);
            float4 reflected = texCUBE(_Cube, reflect(i.incident, normal)) * _ReflectColor * reflection;

            color = saturate(color - (1 - scanline) * _ScanlineAmt);

            return float4(color, 0) * _Color + reflected;
        }
        ENDCG
    }
}
}
