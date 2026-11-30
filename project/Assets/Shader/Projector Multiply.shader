Shader "Projector/Multiply" {
    Properties {
        _ShadowTex ("Cookie", 2D) = "gray" {}
        _FalloffTex ("FallOff", 2D) = "white" {}
    }
    SubShader {
        Tags { "RenderType"="Transparent-1" }
        Pass {
            Tags { "RenderType"="Transparent-1" }
            ZWrite Off
            Blend DstColor Zero
            ColorMask RGB
            Offset -1, -1

            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #include "UnityCG.cginc"

            float4x4 unity_Projector;
            float4x4 unity_ProjectorClip;
            sampler2D _ShadowTex;
            sampler2D _FalloffTex;

            struct Varyings {
                float4 position : SV_POSITION;
                float4 cookieUV : TEXCOORD0;
                float4 falloffUV : TEXCOORD1;
                UNITY_FOG_COORDS(2)
            };

            Varyings vert(float4 vertex : POSITION)
            {
                Varyings output;
                output.position = UnityObjectToClipPos(vertex);
                output.cookieUV = mul(unity_Projector, vertex);
                output.falloffUV = mul(unity_ProjectorClip, vertex);
                UNITY_TRANSFER_FOG(output, output.position);

                return output;
            }

            fixed4 frag(Varyings input) : SV_Target
            {
                fixed4 cookie = tex2Dproj(_ShadowTex, UNITY_PROJ_COORD(input.cookieUV));
                fixed falloff = tex2Dproj(_FalloffTex, UNITY_PROJ_COORD(input.falloffUV)).a;
                cookie.a = 1.0 - cookie.a;
                fixed4 color = lerp(fixed4(1, 1, 1, 0), cookie, falloff);

                if (color.a <= 0.0)
                    discard;

                UNITY_APPLY_FOG_COLOR(input.fogCoord, color, fixed4(1, 1, 1, 1));

                return color;
            }
            ENDCG
        }
    }
}
