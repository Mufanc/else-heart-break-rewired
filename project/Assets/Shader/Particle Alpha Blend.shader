Shader "Particles/Alpha Blended" {
    Properties {
        _TintColor ("Tint Color", Color) = (0.5,0.5,0.5,0.5)
        _MainTex ("Particle Texture", 2D) = "white" {}
        _InvFade ("Soft Particles Factor", Range(0.01,3)) = 1
    }
    SubShader {
        Tags { "Queue"="Transparent" "IgnoreProjector"="True" "RenderType"="Transparent" }
        Pass {
            ZWrite Off
            Cull Off
            Blend SrcAlpha OneMinusSrcAlpha
            ColorMask RGB

            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_particles
            #include "UnityCG.cginc"

            sampler2D _MainTex;
            float4 _MainTex_ST;
            float4 _TintColor;
            UNITY_DECLARE_DEPTH_TEXTURE(_CameraDepthTexture);
            float _InvFade;

            struct Varyings {
                float4 position : SV_POSITION;
                float4 color : COLOR;
                float2 uv : TEXCOORD0;
                #if defined(SOFTPARTICLES_ON)
                float4 depthUV : TEXCOORD1;
                #endif
            };

            Varyings vert(float4 vertex : POSITION, float4 color : COLOR, float2 uv : TEXCOORD0)
            {
                Varyings output;
                output.position = UnityObjectToClipPos(vertex);
                output.color = color;
                output.uv = TRANSFORM_TEX(uv, _MainTex);

                #if defined(SOFTPARTICLES_ON)
                output.depthUV = ComputeScreenPos(output.position);
                output.depthUV.z = -UnityObjectToViewPos(vertex).z;
                #endif

                return output;
            }

            float4 frag(Varyings input) : SV_Target
            {
                #if defined(SOFTPARTICLES_ON)
                float rawDepth = SAMPLE_DEPTH_TEXTURE_PROJ(_CameraDepthTexture, UNITY_PROJ_COORD(input.depthUV));
                float sceneDepth = LinearEyeDepth(rawDepth);
                input.color.a *= saturate(_InvFade * (sceneDepth - input.depthUV.z));
                #endif

                float4 color = 2.0 * input.color * _TintColor * tex2D(_MainTex, input.uv);

                if (color.a <= 0.01)
                    discard;

                return color;
            }
            ENDCG
        }
    }
}
