Shader "UI/Dynamic Font Shader" {
  Properties { _MainTex ("Texture", 2D) = "white" {} }
  SubShader { Tags { "Queue"="Transparent" "RenderType"="Transparent" } Cull Off Lighting Off ZWrite Off ZTest Always Fog { Mode Off } Blend SrcAlpha OneMinusSrcAlpha
    Pass { CGPROGRAM
      #pragma vertex vert
      #pragma fragment frag
      #include "UnityCG.cginc"
      sampler2D _MainTex;
      struct v { float4 vertex : POSITION; fixed4 color : COLOR; float2 uv : TEXCOORD0; };
      struct f { float4 pos : SV_POSITION; fixed4 color : COLOR; float2 uv : TEXCOORD0; };
      f vert (v i) { f o; o.pos = UnityObjectToClipPos(i.vertex); o.color = i.color; o.uv = i.uv; return o; }
      fixed4 frag (f i) : SV_Target { return fixed4(i.color.rgb, i.color.a * tex2D(_MainTex, i.uv).a); }
      ENDCG } }
}
