// A copy of the game's map of the land for roads, with the slope pulled toward flat.
Shader "Hidden/CS1_Visuals/Roads"
{
    Properties { _MainTex ("", 2D) = "black" {} }
    SubShader
    {
        Cull Off ZWrite Off ZTest Always
        Pass { CGPROGRAM
            #pragma target 4.0
            #pragma vertex vert_img
            #pragma fragment frag
            #include "UnityCG.cginc"
            Texture2D _MainTex;
            // The least and the greatest slope that is left.
            float2 _CS1VSlope;
            float4 frag(v2f_img i) : SV_Target
            {
                float4 land = _MainTex.Load(int3(i.pos.xy, 0));
                land.ba = clamp(land.ba, _CS1VSlope.x, _CS1VSlope.y);
                return land;
            }
            ENDCG }
    }
}
