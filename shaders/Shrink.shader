// Makes the smaller copies of the picture that holds every kind of distant tree. A plain average fades thin leaves away and mixes in
// the empty space around them. This keeps as many leaves as there were, and only leaves decide the color.
Shader "Hidden/CS1_Visuals/Shrink"
{
    Properties { _MainTex ("", 2D) = "black" {} }
    CGINCLUDE
    #pragma target 4.0
    #include "UnityCG.cginc"
    // The picture with the leaves' directions also holds their opacity, so it is needed for both.
    Texture2D _MainTex, _CS1VLeaves;

    void Add(int2 at, inout float4 sum, inout float total)
    {
        // The game draws a leaf where the opacity is above one half.
        float weight = max(_CS1VLeaves.Load(int3(at, 0)).a - 0.49, 1e-5);
        sum += _MainTex.Load(int3(at, 0)) * weight;
        total += weight;
    }

    // The color of the leaves in four pixels, or of those right around them where the four are empty.
    float4 Leaves(int2 corner)
    {
        float4 sum = 0;
        float total = 0;
        for (int k = 0; k < 4; k++) Add(corner + int2(k & 1, k >> 1), sum, total);
        [branch] if (total < 1e-3)
            for (int j = 0; j < 4; j++)
            {
                Add(corner + int2(j - 1, -1), sum, total);
                Add(corner + int2(2, j - 1), sum, total);
                Add(corner + int2(2 - j, 2), sum, total);
                Add(corner + int2(-1, 2 - j), sum, total);
            }
        return sum / total;
    }
    ENDCG
    SubShader
    {
        Cull Off ZWrite Off ZTest Always
        // Directions and opacity. Of four values it takes the second and the third in turn, so half full stays half full.
        Pass { CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            float4 frag(v2f_img i) : SV_Target
            {
                int2 at = int2(i.pos.xy), corner = at * 2;
                float a = _MainTex.Load(int3(corner, 0)).a, b = _MainTex.Load(int3(corner + int2(1, 0), 0)).a;
                float c = _MainTex.Load(int3(corner + int2(0, 1), 0)).a, d = _MainTex.Load(int3(corner + int2(1, 1), 0)).a;
                float low = max(min(a, b), min(c, d)), high = min(max(a, b), max(c, d));
                return float4(Leaves(corner).rgb, (at.x + at.y) & 1 ? max(low, high) : min(low, high));
            }
            ENDCG }
        // Color, and shade in the alpha.
        Pass { CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            float4 frag(v2f_img i) : SV_Target { return Leaves(int2(i.pos.xy) * 2); }
            ENDCG }
        // Gives the space right around the leaves in the full size picture their color, or their edges turn dark.
        Pass { CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            float4 frag(v2f_img i) : SV_Target
            {
                int2 at = int2(i.pos.xy);
                clip(0.4999 - _CS1VLeaves.Load(int3(at, 0)).a);
                return _MainTex.Load(int3(at >> 1, 0));
            }
            ENDCG }
    }
}
