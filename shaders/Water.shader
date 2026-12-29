// Makes the waves and the foam of the game or a map theme stronger or weaker.
Shader "Hidden/CS1_Visuals/Water"
{
    Properties { _MainTex ("", 2D) = "gray" {} }
    CGINCLUDE
    #pragma target 3.0
    #include "UnityCG.cginc"
    sampler2D _MainTex;
    // 1 leaves everything as it is.
    float _CS1VStrength;
    ENDCG
    SubShader
    {
        Cull Off ZWrite Off ZTest Always
        // 0: waves. The game reads how far the water leans to the side from the opacity, and how far it leans forward from the green.
        Pass { CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            float4 frag(v2f_img i) : SV_Target
            {
                float4 c = tex2D(_MainTex, i.uv);
                float2 lean = (c.ag * 2 - 1) * _CS1VStrength;
                // Steeper than this the game would lay the water flat again.
                lean /= max(1, length(lean));
                c.ag = lean * 0.5 + 0.5;
                return c;
            }
            ENDCG }
        // 1: foam, in the red. The game shows only the brightest parts on calm water, and more of it the faster the water flows. Where there is
        // none there must never be any, or a river that flows fast turns white all over.
        Pass { CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            float4 frag(v2f_img i) : SV_Target
            {
                float4 c = tex2D(_MainTex, i.uv);
                float none = 1 - c.r;
                c.r = _CS1VStrength > 1 ? 1 - pow(saturate(none), _CS1VStrength) : _CS1VStrength > 0 ? saturate(1 - none / _CS1VStrength) : 0;
                return c;
            }
            ENDCG }
    }
}
