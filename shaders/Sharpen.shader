// The last step on the finished picture: sharpening, and what the smoothing of edges would have wiped out, rain and film grain.
Shader "Hidden/CS1_Visuals/Sharpen"
{
    Properties { _MainTex ("", 2D) = "white" {} }
    SubShader
    {
        Cull Off ZWrite Off ZTest Always
        Pass { CGPROGRAM
            #pragma target 3.0
            #pragma vertex vert_img
            #pragma fragment frag
            #include "UnityCG.cginc"
            sampler2D _MainTex, _CS1VRaw, _CS1VGrain;
            // _Sharp.y: 1 when rain or snow falls. _Grain: strength of the grain, and the middle of its texture. _GrainPlace: size and place of the texture
            float4 _Lens, _AoSize, _Ao, _Full, _Sharp, _Grain, _GrainPlace;
            float EyeDepth(float2 uv) { return 1; }
            float2 AoTap(float2 uv) { return 1; }
            float3 ColorTap(float2 uv) { return tex2Dlod(_MainTex, float4(uv, 0, 0)).rgb; }
            #include "Core.cginc"

            // Drops fall too fast to be added up. Where the smooth picture is even, what stands out in the newest picture is a drop. Edges stand
            // out too, because the camera moves a little for every picture, but there the smooth picture is not even.
            float3 Drops(float2 uv)
            {
                float3 e = ColorTap(uv), b = ColorTap(uv - float2(0, _Full.w)), h = ColorTap(uv + float2(0, _Full.w)), d = ColorTap(uv - float2(_Full.z, 0)), f = ColorTap(uv + float2(_Full.z, 0));
                float3 extra = tex2Dlod(_CS1VRaw, float4(uv, 0, 0)).rgb - e;
                float uneven = Brightness(max(e, max(max(b, h), max(d, f))) - min(e, min(min(b, h), min(d, f)))), much = abs(Brightness(extra));
                return extra * saturate(1.5 - 2.0 * (uneven + 0.004 + 0.04 * Brightness(e)) / max(much, 1e-5));
            }

            float4 frag(v2f_img i) : SV_Target
            {
                float3 c = Sharpen(i.uv);
                if (_Sharp.y > 0) c += Drops(i.uv);
                if (_Grain.x > 0) c += (tex2Dlod(_CS1VGrain, float4(i.uv * _GrainPlace.xy + _GrainPlace.zw, 0, 0)).rgb - _Grain.y) * _Grain.x;
                return float4(c, 1);
            }
            ENDCG }
    }
}
