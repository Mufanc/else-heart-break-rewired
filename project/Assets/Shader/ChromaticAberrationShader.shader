Shader "Hidden/ChromaticAberration" {
	Properties {
		_MainTex ("Base", 2D) = "" {}
	}

	CGINCLUDE

	#include "UnityCG.cginc"

	struct v2f {
		float4 pos : SV_POSITION;
		float2 uv : TEXCOORD0;
	};

	sampler2D _MainTex;

	float4 _MainTex_TexelSize;
	half _ChromaticAberration;
	half _AxialAberration;
	half _Luminance;

	v2f vert( appdata_img v )
	{
		v2f o;
		o.pos = UnityObjectToClipPos(v.vertex);
		o.uv = v.texcoord.xy;

		return o;
	}

	half4 fragDs(v2f i) : SV_Target
	{
		half4 c = tex2D (_MainTex, i.uv.xy + _MainTex_TexelSize.xy * 0.5);
		c += tex2D (_MainTex, i.uv.xy - _MainTex_TexelSize.xy * 0.5);
		c += tex2D (_MainTex, i.uv.xy + _MainTex_TexelSize.xy * float2(0.5,-0.5));
		c += tex2D (_MainTex, i.uv.xy - _MainTex_TexelSize.xy * float2(0.5,-0.5));
		return c/4.0;
	}

	half4 frag(v2f i) : SV_Target
	{
		half2 coords = i.uv;
		half2 uv = i.uv;

		coords = (coords - 0.5) * 2.0;
		half coordDot = dot (coords,coords);

		half2 uvG = uv - _MainTex_TexelSize.xy * _ChromaticAberration * coords * coordDot;
		half4 color = tex2D (_MainTex, uv);
		color.g = tex2D (_MainTex, uvG).g;

		return color;
	}

	// The shipped OpenGL pass uses a different filter from Standard Assets.
	static const float2 disc[9] =
	{
	    float2(-0.92626953, -0.40576172),
	    float2(-0.69580078,  0.45703125),
	    float2(-0.20336914,  0.82080078),
	    float2( 0.96240234, -0.19494629),
	    float2( 0.47338867, -0.47998047),
	    float2( 0.51953125,  0.76708984),
	    float2( 0.18542480, -0.89306641),
	    float2( 0.89648438,  0.41235352),
	    float2(-0.32202148, -0.93261719)
	};
	static const float3 luma = float3(0.2199707, 0.70703125, 0.070983887);

	float4 fragComplex(v2f input) : SV_Target
	{
	    float2 centered = (input.uv - 0.5) * 2.0;
	    float radiusSquared = dot(centered, centered);
	    float tangential = (radiusSquared * _ChromaticAberration) * radiusSquared;
	    float2 footprint = _MainTex_TexelSize.xy * clamp(max(tangential, _AxialAberration), -2.5, 2.5);
	    float4 color = tex2D(_MainTex, input.uv);
	    float3 filtered = color.rgb * 0.19995117 + tex2D(_MainTex, input.uv + footprint * disc[0]).rgb;

	    [unroll]
	    for (int tap = 1; tap < 9; tap++)
	    {
	        filtered += tex2D(_MainTex, input.uv + footprint * disc[tap]).rgb;
	    }

	    filtered *= 0.10865875;

	    float edge = saturate(abs(dot(filtered, luma) - dot(color.rgb, luma)) * _Luminance);

	    color.g = lerp(color.g, filtered.g, edge);

	    return color;
	}

	ENDCG

Subshader {

 // 0: box downsample
 Pass {
	  ZTest Always Cull Off ZWrite Off
	  Fog { Mode off }

      CGPROGRAM

      #pragma target 3.5
      #pragma vertex vert
      #pragma fragment fragDs

      ENDCG
  }
// 1: simple chrom aberration
Pass {
	  ZTest Always Cull Off ZWrite Off
	  Fog { Mode off }

      CGPROGRAM

      #pragma target 3.5
      #pragma vertex vert
      #pragma fragment frag

      ENDCG
  }
// 2: simulates more chromatic aberration effects
Pass {
	  ZTest Always Cull Off ZWrite Off
	  Fog { Mode off }

      CGPROGRAM

      #pragma target 3.5
      #pragma vertex vert
      #pragma fragment fragComplex

      ENDCG
  }
}

Fallback Off

} // shader
