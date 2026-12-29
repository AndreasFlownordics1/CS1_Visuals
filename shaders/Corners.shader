// Corner shading. Pass 0 finds it at half size, 1 and 2 blur it, 3 puts it on the picture before the fog.
Shader "Hidden/CS1_Visuals/Corners"
{
    Properties { _MainTex ("", 2D) = "white" {} }
    CGINCLUDE
    #pragma target 3.0
    #include "UnityCG.cginc"
    sampler2D _MainTex;
    sampler2D_float _CameraDepthTexture;
    sampler2D_half _CornerTex;
    float4 _Lens, _AoSize, _Ao, _Full, _Sharp;
    float EyeDepth(float2 uv) { return LinearEyeDepth(tex2Dlod(_CameraDepthTexture, float4(uv, 0, 0)).r); }
    float2 AoTap(float2 uv) { return tex2Dlod(_CornerTex, float4(uv, 0, 0)).rg; }
    float3 ColorTap(float2 uv) { return tex2Dlod(_MainTex, float4(uv, 0, 0)).rgb; }
    #include "Core.cginc"
    ENDCG
    SubShader
    {
        Cull Off ZWrite Off ZTest Always
        Pass { CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            float4 frag(v2f_img i) : SV_Target { return float4(CornerShading(i.uv), 0, 1); }
            ENDCG }
        Pass { CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            float4 frag(v2f_img i) : SV_Target { return float4(BlurCorners(i.uv, float2(1, 0)), 0, 1); }
            ENDCG }
        Pass { CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            float4 frag(v2f_img i) : SV_Target { return float4(BlurCorners(i.uv, float2(0, 1)), 0, 1); }
            ENDCG }
        Pass { CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            float4 frag(v2f_img i) : SV_Target
            {
                float4 c = tex2Dlod(_MainTex, float4(i.uv, 0, 0));
                return float4(ApplyCorners(c.rgb, CornersAtFullSize(i.uv)), c.a);
            }
            ENDCG }
    }
}
