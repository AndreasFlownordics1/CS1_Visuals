// Pictures of a sky from the player's own files. Three passes: one side of a cube from a file, the whole sky small enough to measure it, and
// the picture over the game's sky on the screen.
Shader "Hidden/CS1_Visuals/Sky"
{
    Properties { _File ("", 2D) = "black" {} _Cube ("", CUBE) = "black" {} }
    CGINCLUDE
    #pragma target 4.0
    #include "UnityCG.cginc"
    #include "Air.cginc"

    sampler2D _File;
    samplerCUBE _Cube;
    // The side to draw: straight ahead, to the right and down. x: its width in pixels.
    float3 _Ahead, _Right, _Down;
    float4 _Size;
    // How the file is laid out: 0 for six sides in the shape of a cross, 1 for all directions around from left to right, 2 for the upper half of
    // that, 3 for a side that is alone in its file. zw: one pixel of the file.
    float4 _Layout;

    // A place in a cross. Each side keeps half a pixel away from its edge, where the file has something else.
    float2 InCross(float2 cell, float2 at)
    {
        float2 edge = 0.5 * _Layout.zw * float2(4, 3), p = clamp(at * float2(0.5, -0.5) + 0.5, edge, 1 - edge);
        return float2((cell.x + p.x) / 4, 1 - (cell.y + p.y) / 3);
    }

    float2 InFile(float3 d)
    {
        float3 a = abs(d);
        if (_Layout.x > 0.5)
        {
            float2 turn = float2(atan2(d.x, d.z) * 0.15915494 + 0.5, asin(clamp(d.y, -1, 1)) * 0.31830989);
            return float2(turn.x, clamp(_Layout.x > 1.5 ? 2 * turn.y : turn.y + 0.5, _Layout.w, 1 - _Layout.w));
        }
        if (a.y > a.x && a.y > a.z) return d.y > 0 ? InCross(float2(1, 0), float2(d.x, -d.z) / a.y) : InCross(float2(1, 2), float2(d.x, d.z) / a.y);
        if (a.x > a.z) return d.x > 0 ? InCross(float2(2, 1), float2(-d.z, d.y) / a.x) : InCross(float2(0, 1), float2(d.z, d.y) / a.x);
        return d.z > 0 ? InCross(float2(1, 1), float2(d.x, d.y) / a.z) : InCross(float2(3, 1), float2(-d.x, d.y) / a.z);
    }

    // Unity does not tell the graphics card that a picture it reads this way holds colors, so they are turned into light here.
    float3 Light(float3 c) { return c <= 0.04045 ? c / 12.92 : pow(max((c + 0.055) / 1.055, 1e-4), 2.4); }

    float3 Read(float2 at)
    {
        at = at / _Size.x * 2 - 1;
        float3 d = normalize(_Ahead + at.x * _Right + at.y * _Down);
        float2 place;
        // What lies below the horizon is never seen. The sky upside down keeps it out of the smaller copies.
        if (_Layout.x > 2.5) place = float2(at.x, _Ahead.y > 0 ? -at.y : _Ahead.y < 0 ? at.y : abs(at.y)) * 0.5 + 0.5;
        else place = InFile(float3(d.x, abs(d.y), d.z));
        return Light(tex2Dlod(_File, float4(place, 0, 0)).rgb);
    }
    ENDCG
    SubShader
    {
        Cull Off ZWrite Off ZTest Always
        // 0: one side of the cube.
        Pass { CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            static const float2 Places[4] = { float2(-0.375, 0.125), float2(-0.125, -0.375), float2(0.125, 0.375), float2(0.375, -0.125) };
            float4 frag(v2f_img i) : SV_Target
            {
                float3 c = 0;
                for (int k = 0; k < 4; k++) c += 0.25 * Read(i.pos.xy + Places[k]);
                return float4(c, 1);
            }
            ENDCG }
        // 1: the upper half of the sky, every pixel an equal part of it.
        Pass { CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            float4 frag(v2f_img i) : SV_Target
            {
                float around = i.uv.x * 6.2831853, side = sqrt(1 - i.uv.y * i.uv.y);
                return float4(texCUBElod(_Cube, float4(side * sin(around), i.uv.y, side * cos(around), _Size.y)).rgb, 1);
            }
            ENDCG }
        // 2: on the screen, wherever nothing else is.
        Pass
        {
            ZTest LEqual ColorMask RGB Blend One OneMinusSrcAlpha
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            // From the camera to the middle, the right and the upper edge of what it sees, and how much of the picture shows.
            float3 _ToMiddle, _ToRight, _ToTop;
            float _Seen;
            struct Out { float4 pos : SV_POSITION; float3 way : TEXCOORD0; };
            Out vert(float4 at : POSITION)
            {
                Out o;
                o.way = _ToMiddle + at.x * _ToRight + at.y * _ToTop;
                // Without the camera's place. Its numbers are so large that the picture would tremble.
                o.pos = mul(UNITY_MATRIX_P, float4(mul((float3x3)UNITY_MATRIX_V, o.way), 1));
                #if defined(UNITY_REVERSED_Z)
                o.pos.z = 0;
                #else
                o.pos.z = o.pos.w;
                #endif
                return o;
            }
            float4 frag(Out i) : SV_Target
            {
                float3 d = normalize(i.way);
                // Between the horizon and the ground lies only the game's haze.
                clip(d.y);
                return _Seen * Pictures(d, texCUBE(_CS1VDay, Turned(d, _CS1VDayPlace)).rgb, texCUBE(_CS1VNight, Turned(d, _CS1VNightPlace)).rgb);
            }
            ENDCG
        }
    }
}
