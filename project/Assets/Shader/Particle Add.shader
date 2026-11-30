Shader "Particles/Additive"
{
    Properties
    {
        _TintColor ("Tint Color", Color) = (0.5,0.5,0.5,0.5)
        _MainTex ("Particle Texture", 2D) = "white" {}
        _InvFade ("Soft Particles Factor", Range(0.01,3)) = 1
    }

    SubShader
    {
        Tags { "Queue" = "Transparent" "IgnoreProjector" = "True" "RenderType" = "Transparent" }

        Pass
        {
            ZWrite Off
            Cull Off
            Blend SrcAlpha One
            ColorMask RGB

            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_particles
            #pragma multi_compile_fog
            #include "UnityCG.cginc"

            sampler2D _MainTex;
            float4 _MainTex_ST;
            half4 _TintColor;
            float _InvFade;
            UNITY_DECLARE_DEPTH_TEXTURE(_CameraDepthTexture);

            struct Varyings
            {
                float4 position : SV_POSITION;
                half4 color : COLOR;
                float2 uv : TEXCOORD0;
                #ifdef SOFTPARTICLES_ON
                    float4 projectedPosition : TEXCOORD1;
                #endif
                UNITY_FOG_COORDS(2)
            };

            Varyings vert(appdata_full input)
            {
                Varyings output;
                output.position = UnityObjectToClipPos(input.vertex);
                output.color = input.color;
                output.uv = TRANSFORM_TEX(input.texcoord, _MainTex);
                #ifdef SOFTPARTICLES_ON
                    output.projectedPosition = ComputeScreenPos(output.position);
                    output.projectedPosition.z = -UnityObjectToViewPos(input.vertex).z;
                #endif
                UNITY_TRANSFER_FOG(output, output.position);
                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                #ifdef SOFTPARTICLES_ON
                    float sceneDepth = LinearEyeDepth(SAMPLE_DEPTH_TEXTURE_PROJ(
                        _CameraDepthTexture, UNITY_PROJ_COORD(input.projectedPosition)));
                    input.color.a *= saturate(_InvFade * (sceneDepth - input.projectedPosition.z));
                #endif

                half4 color = 2.0h * input.color * _TintColor * tex2D(_MainTex, input.uv);
                if (color.a <= 0.01h)
                {
                    discard;
                }

                UNITY_APPLY_FOG_COLOR(input.fogCoord, color, half4(0, 0, 0, 0));

                return color;
            }
            ENDCG
        }
    }
}
