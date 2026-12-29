// A copy of the depth in which nothing is farther away than a limit. For the sky it is as far as the camera can see.
Shader "Hidden/CS1_Visuals/Depth"
{
    SubShader
    {
        Cull Off ZWrite Off ZTest Always
        Pass { CGPROGRAM
            #pragma target 3.0
            #pragma vertex vert_img
            #pragma fragment frag
            #include "UnityCG.cginc"
            sampler2D_float _CameraDepthTexture;
            // In meters.
            float _CS1VFarthest;
            float4 frag(v2f_img i) : SV_Target
            {
                float depth = tex2Dlod(_CameraDepthTexture, float4(i.uv, 0, 0)).r;
                float limit = (_ProjectionParams.z / _CS1VFarthest - _ZBufferParams.y) / _ZBufferParams.x;
                #if defined(UNITY_REVERSED_Z)
                return max(depth, limit);
                #else
                return min(depth, limit);
                #endif
            }
            ENDCG }
    }
}
