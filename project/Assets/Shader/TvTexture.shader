Shader "Custom/TvTexture"
{
    Properties
    {
        _MainTex ("Base (RGB)", 2D) = "white" {}
        _repeatHorizontal ("Repeat horizontal", Float) = 16
        _repeatVertical ("Repeat vertical", Float) = 16
        _speed ("Animation speed", Float) = 1
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" }

        CGPROGRAM
        #pragma surface surf Lambert vertex:AnimateAtlas keepalpha
        #pragma target 3.0
        #include "UnityCG.cginc"

        sampler2D _MainTex;
        float4 _MainTex_ST;
        float _repeatHorizontal;
        float _speed;

        struct Input
        {
            float2 atlasUV;
        };

        void AnimateAtlas(inout appdata_full vertex, out Input output)
        {
            float frame = trunc(_Time.z * _speed);
            float row = trunc(frame / _repeatHorizontal);
            float2 atlasUV = vertex.texcoord.xy + float2(frame, row);

            UNITY_INITIALIZE_OUTPUT(Input, output);
            output.atlasUV = TRANSFORM_TEX(atlasUV, _MainTex);
        }

        void surf(Input input, inout SurfaceOutput output)
        {
            output.Albedo = tex2D(_MainTex, input.atlasUV).rgb;
            output.Alpha = 0;
        }
        ENDCG
    }

    Fallback "Legacy Shaders/Diffuse"
}
