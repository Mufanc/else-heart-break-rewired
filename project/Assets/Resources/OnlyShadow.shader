Shader "Transparent/InvisibleShadowCaster"
{
    SubShader
    {
        Tags { "Queue" = "Transparent" }
        UsePass "Legacy Shaders/VertexLit/SHADOWCASTER"
    }
    Fallback Off
}
