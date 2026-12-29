// For the tests: adds a share of a picture to another one, so an average of many pictures is made on the graphics card.
Shader "Hidden/CS1_Visuals_Tests/Sum"
{
    Properties { _MainTex ("", 2D) = "black" {} _Share ("", Float) = 1 }
    SubShader { Cull Off ZWrite Off ZTest Always Blend One One
        Pass { CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            #include "UnityCG.cginc"
            sampler2D _MainTex; float _Share;
            float4 frag(v2f_img i) : SV_Target { return tex2D(_MainTex, i.uv) * _Share; }
            ENDCG }
    }
}
