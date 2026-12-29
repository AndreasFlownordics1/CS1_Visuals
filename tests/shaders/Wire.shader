Shader "Hidden/CS1VisualsTest/Wire"
{
    SubShader
    {
        Cull Off ZWrite Off ZTest Always
        Pass
        {
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex vert_img
            #pragma fragment frag
            #include "UnityCG.cginc"
            float4 _Lens, _AoSize, _Ao, _Full, _Sharp;
            // A one-pixel wire at 5 m in front of a shaded wall at 30 m.
            float EyeDepth(float2 uv) { return floor(uv.x * 8.0) == 3.0 ? 5.0 : 30.0; }
            float2 AoTap(float2 uv) { return float2(0.25, 30.0); }
            float3 ColorTap(float2 uv) { return float3(1.0, 1.0, 1.0); }
            #include "Core.cginc"
            float4 frag(v2f_img i) : SV_Target { return CornersAtFullSize(i.uv).xxxx; }
            ENDCG
        }
    }
}
