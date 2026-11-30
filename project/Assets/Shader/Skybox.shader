Shader "RenderFX/Skybox"
{
    Properties
    {
        _Tint ("Tint Color", Color) = (0.5,0.5,0.5,0.5)
        _FrontTex ("Front (+Z)", 2D) = "white" {}
        _BackTex ("Back (-Z)", 2D) = "white" {}
        _LeftTex ("Left (+X)", 2D) = "white" {}
        _RightTex ("Right (-X)", 2D) = "white" {}
        _UpTex ("Up (+Y)", 2D) = "white" {}
        _DownTex ("Down (-Y)", 2D) = "white" {}
    }

    SubShader
    {
        Tags { "Queue" = "Background" "RenderType" = "Background" "PreviewType" = "Skybox" }
        Cull Off
        ZWrite Off

        CGINCLUDE
        #include "UnityCG.cginc"

        half4 _Tint;
        sampler2D _FrontTex, _BackTex, _LeftTex, _RightTex, _UpTex, _DownTex;

        struct SkyVertex
        {
            float4 position : SV_POSITION;
            float2 uv : TEXCOORD0;
        };

        SkyVertex vert(appdata_img input)
        {
            SkyVertex output;

            output.position = UnityObjectToClipPos(input.vertex);
            output.uv = input.texcoord;

            return output;
        }

        half4 skyColor(sampler2D face, float2 uv)
        {
            half4 color = tex2D(face, uv);

            return half4(color.rgb + _Tint.rgb - unity_ColorSpaceGrey.rgb, color.a * _Tint.a);
        }

        half4 front(SkyVertex input) : SV_Target { return skyColor(_FrontTex, input.uv); }
        half4 back(SkyVertex input) : SV_Target { return skyColor(_BackTex, input.uv); }
        half4 left(SkyVertex input) : SV_Target { return skyColor(_LeftTex, input.uv); }
        half4 right(SkyVertex input) : SV_Target { return skyColor(_RightTex, input.uv); }
        half4 up(SkyVertex input) : SV_Target { return skyColor(_UpTex, input.uv); }
        half4 down(SkyVertex input) : SV_Target { return skyColor(_DownTex, input.uv); }
        ENDCG

        // Unity draws one side of the skybox per pass in this order.
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment front
            ENDCG
        }

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment back
            ENDCG
        }

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment left
            ENDCG
        }

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment right
            ENDCG
        }

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment up
            ENDCG
        }

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment down
            ENDCG
        }
    }
}
