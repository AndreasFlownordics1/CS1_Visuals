// Draws one side of the picture that water, windows and wet streets mirror. Above the horizon it is the game's own sky, worked out from the
// same numbers as on the screen, with the player's picture of a sky, clouds and haze. Below it is a plain city of boxes in the light of the moment, because windows seen
// from above mirror what lies below them. Water can have a picture of its own with only the sky.
Shader "Hidden/CS1_Visuals/Mirror"
{
    Properties { _Before ("", CUBE) = "black" {} }
    CGINCLUDE
    #pragma target 4.0
    #include "UnityCG.cginc"
    #include "Air.cginc"

    // From the material of the game's clouds.
    sampler2D _Noise0, _Noise1, _Noise2, _Noise3;
    float _Coverage, _NoiseTiling, _NoiseOctavesCount, _NormalAmplitude, _Smoothness;
    float4 _CloudPosition, _AmplitudeFactor, _FrequencyFactor;
    float3 _PlanetTangent, _PlanetBiTangent, _SunDirection, _ColorFromLight, _ColorFromSky;

    samplerCUBE _Before;
    // The side to draw: straight ahead, to the right and down.
    float3 _Ahead, _Right, _Down;
    // Light on a white surface, and the way to where it comes from.
    float3 _Sunlight, _ToSun, _Moonlight, _ToMoon, _Above, _Side, _Below;
    // How far it is from day to night, how thick the haze is, 1 for snow on the ground, and how far the camera sees.
    float _Night, _Haze, _Snow, _Far;
    // Width of a side in pixels, 1 when there are clouds, how much of the new picture to use, and how bright to make it all.
    float _Size, _Clouds, _Share, _Strength;
    // For water. x: how much of a real mirror it is, y: how strong it mirrors.
    float4 _OnWater;

    // The clouds lie on a dome that is drawn out toward the horizon. This finds the place on it.
    float3 OnDome(float3 d)
    {
        float side = max(length(d.xz), 1e-4), tall = 10 * d.y / side, low = 0, high = 1;
        for (int i = 0; i < 12; i++)
        {
            float y = (low + high) * 0.5;
            if (y < tall * (1 - y) * sqrt(1 - y * y)) low = y; else high = y;
        }
        float2 flat = d.xz / side * sqrt(1 - low * low);
        return float3(flat.x, low, flat.y);
    }

    void Finer(sampler2D map, inout float2 at, inout float strength, inout float4 sum)
    {
        at = at * _FrequencyFactor.xy + _CloudPosition.zw;
        strength *= _AmplitudeFactor.x;
        float4 t = tex2Dlod(map, float4(at, 0, _Smoothness));
        sum += strength * float4(t.rgb * 2 - 1, t.a);
    }

    // Color and cover, the way the game works them out.
    float4 Clouds(float3 d)
    {
        float3 p = OnDome(d);
        float2 at = p.xz * float2(1, 2) * _NoiseTiling + _CloudPosition.xy;
        float4 sum = tex2Dlod(_Noise0, float4(at, 0, _Smoothness));
        sum.rgb = sum.rgb * 2 - 1;
        float strength = 1, even = 1;
        if (_NoiseOctavesCount >= 2) { Finer(_Noise1, at, strength, sum); even = _AmplitudeFactor.y; }
        if (_NoiseOctavesCount >= 3) { Finer(_Noise2, at, strength, sum); even = _AmplitudeFactor.z; }
        if (_NoiseOctavesCount >= 4) { Finer(_Noise3, at, strength, sum); even = _AmplitudeFactor.w; }
        float cover = saturate(sum.a * even + _Coverage - 0.5);
        cover *= cover * min(p.y * 5, 1);
        float3 n = normalize(sum.rgb * float3(_NormalAmplitude, _NormalAmplitude, 1));
        float lit = abs(dot(_SunDirection, n.y * _PlanetBiTangent - n.x * _PlanetTangent - n.z * p));
        return float4(_ColorFromLight * max(lit, 0.3) + _ColorFromSky * saturate(cover / max(lit, 0.01)), cover);
    }

    float Random(int2 at, uint seed)
    {
        uint h = (uint)at.x * 374761393u + (uint)at.y * 668265263u + seed * 1274126177u;
        h = (h ^ (h >> 13)) * 1274126177u;
        return ((h ^ (h >> 16)) & 0xffff) / 65535.0;
    }

    // The city stands in cells of 32 m, seen from 45 m up. All houses are lower than that, so none stands in front of the sky.
    #define CELL 32.0
    #define EYE 45.0
    #define ROOFS 40.0

    static const float3 Lamp = float3(1, 0.66, 0.36), Up = float3(0, 1, 0);

    bool Street(int2 cell) { return (cell.x & 3) == 0 || (uint)(cell.y + 5000) % 5 == 0; }
    bool Park(int2 cell) { return Random(cell, 1) < 0.12; }

    // How tall the house in a cell is, or 0 where there is none, and where its walls stand.
    float House(int2 cell, out float4 walls)
    {
        float4 edge = 2 + 6 * float4(Random(cell, 2), Random(cell, 3), Random(cell, 4), Random(cell, 5));
        walls = float4(cell * CELL + edge.xy, (cell + 1) * CELL - edge.zw);
        float tall = Random(cell, 6);
        return Street(cell) || Park(cell) ? 0 : 6 + (ROOFS - 6) * tall * tall * tall;
    }

    float3 Shade(float3 n) { return n.y > 0 ? lerp(_Side, _Above, n.y) : lerp(_Side, _Below, -n.y); }
    float3 Direct(float3 n) { return _Sunlight * saturate(dot(n, _ToSun)) + _Moonlight * saturate(dot(n, _ToMoon)); }

    float3 City(float3 d, float3 haze)
    {
        float down = max(-d.y, 1e-4), away = EYE / down;
        // From far away it has one color. Most of that are walls, and they are sunny when the sun is behind the eye.
        float2 look = d.xz / max(length(d.xz), 1e-4);
        float3 wall = _Side + 0.6 * (_Sunlight * saturate(-dot(look, _ToSun.xz)) + _Moonlight * saturate(-dot(look, _ToMoon.xz)));
        float3 rest = 0.013 * (Shade(Up) + Direct(Up)) + 0.05 * wall + 0.22 * (0.25 * haze + 0.3 * Lamp * _Night), color = rest;

        // Meters sideways for each meter down.
        float2 way = d.xz / down;
        way = abs(way) < 1e-4 ? 1e-4 : way;
        [branch] if (length(way) * (EYE - ROOFS) < 700)
        {
            // Goes from cell to cell. All places along the ray are told by how far below the eye they are.
            float2 inv = 1 / way, across = CELL * abs(inv);
            int2 cell = floor(way * (EYE - ROOFS) / CELL), turn = way > 0 ? 1 : -1;
            float2 next = (cell + (way > 0 ? 1 : 0)) * CELL * inv;
            float hit = EYE, tall = 0;
            float3 n = Up;
            for (int i = 0; i < 32; i++)
            {
                float4 walls;
                float house = House(cell, walls);
                float2 a = walls.xy * inv, b = walls.zw * inv, front = min(a, b), back = max(a, b);
                float side = max(front.x, front.y), enter = max(side, EYE - house);
                if (house > 0 && enter < min(min(back.x, back.y), EYE))
                {
                    hit = enter;
                    tall = house;
                    if (side > EYE - house) n = front.x > front.y ? float3(-turn.x, 0, 0) : float3(0, 0, -turn.y);
                    break;
                }
                if (min(next.x, next.y) > EYE) break;
                if (next.x < next.y) { next.x += across.x; cell.x += turn.x; }
                else { next.y += across.y; cell.y += turn.y; }
            }

            away = hit / down;
            float2 p = way * hit;
            // Houses keep low light from the ground and from the lower floors around them.
            float high = EYE - hit, low = 1 - lerp(_ToSun.y, _ToMoon.y, _Night), fine = saturate(1.6 - away / 160), open = 1;
            // The game's own walls, roofs and streets are about this dark. What looks white in it gives back a seventh of the light.
            float3 paint, own = 0;
            if (n.y == 0)
            {
                paint = lerp(float3(0.13, 0.12, 0.108), float3(0.05, 0.046, 0.045), Random(cell, 7));
                open = smoothstep(0, 8 + 14 * low, high + 2);
            }
            else if (tall > 0) paint = lerp(0.02, 0.055, Random(cell, 7));
            else
            {
                float2 q = p - (cell + 0.5) * CELL;
                paint = Street(cell) ? 0.022 : Park(cell) ? float3(0.013, 0.02, 0.008) : 0.045;
                if (Street(cell)) own = 0.12 * Lamp * _Night * exp(-dot(q, q) / 90);
                open = saturate(1.2 - 1.2 * low);
            }
            if (n.y > 0) paint = lerp(paint, 0.1, 0.9 * _Snow);
            color = paint * (Shade(n) * lerp(0.6, 1, open) + Direct(n) * open) + own;
            if (n.y == 0)
            {
                // Windows turn into one even color before they are too small to see.
                float2 w = float2(n.x != 0 ? p.y : p.x, high) / float2(3.6, 3.4), f = frac(w);
                float glass = lerp(0.31, all(f > float2(0.22, 0.3)) && all(f < float2(0.78, 0.85)) ? 1 : 0, fine);
                float lit = lerp(0.38, Random(int2(floor(w)) + cell * 61, 8) > 0.62 ? 1 : 0, fine);
                color = lerp(color, 0.25 * haze + 0.8 * Lamp * lit * _Night, glass);
            }
            color = lerp(color, rest, saturate((away - 300) / 400));
        }
        return lerp(haze, min(color, 2), exp(-_Haze * away / 1800));
    }

    float3 Heaven(float3 d)
    {
        float3 day = texCUBElod(_CS1VDay, float4(Turned(d, _CS1VDayPlace), _CS1VDayKind.z)).rgb, night = texCUBElod(_CS1VNight, float4(Turned(d, _CS1VNightPlace), _CS1VNightKind.z)).rgb;
        float4 picture = Pictures(d, day, night);
        float3 color = Air(d, d.y + 0.06, 1) * (1 - picture.a) + picture.rgb;
        if (_Clouds > 0)
        {
            float4 c = Clouds(d);
            color = lerp(color, c.rgb, c.a);
        }
        // The game lays its haze over the sky up to a height, by where the farthest thing the camera can see would be.
        return lerp(color, Haze(d), saturate(1 - d.y * _Far * _FogPollutionParams.z));
    }

    float3 Picture(float3 d)
    {
        float3 color;
        if (d.y < 0) color = City(d, Haze(d));
        else color = Heaven(d);
        return color;
    }

    // Some of what was mirrored before and the rest ours. Written out like this the full share is ours alone, whatever another mod's picture holds.
    // The game's own picture is twice as wide, so its first smaller copy fits.
    float3 Mixed(float3 d, float3 color) { return texCUBElod(_Before, float4(d, 1)).rgb * (1 - _Share) + color * _Share; }

    float3 Toward(float2 at)
    {
        at = at / _Size * 2 - 1;
        return normalize(_Ahead + at.x * _Right + at.y * _Down);
    }
    ENDCG
    SubShader
    {
        Cull Off ZWrite Off ZTest Always
        Pass { CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            static const float2 Places[4] = { float2(-0.375, 0.125), float2(-0.125, -0.375), float2(0.125, 0.375), float2(0.375, -0.125) };
            float4 frag(v2f_img i) : SV_Target
            {
                float3 d = Toward(i.pos.xy), color = 0;
                // Houses have hard edges, so there each pixel is the average of four places.
                [branch] if (d.y > 0.01) color = Picture(d);
                else for (int k = 0; k < 4; k++) color += Picture(Toward(i.pos.xy + Places[k])) * 0.25;
                return float4(_Strength * Mixed(d, color), 1);
            }
            ENDCG }
        // 1: the picture for water.
        Pass { CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            // The share of light that water with small waves mirrors, by how far above the horizon the light comes from. Straight above it is 2 %.
            // From "Real-time Realistic Ocean Lighting" by Bruneton, Neyret and Holzschuch, for waves with an average slope of 0.1.
            float Mirrored(float high) { return 0.02 + 0.98 * pow(1 - high, 3.82) / 1.718; }

            float4 frag(v2f_img i) : SV_Target
            {
                float3 d = Toward(i.pos.xy);
                // Where a wave would mirror something below the horizon there is another wave in the way, and that one shows the sky.
                d.y = min(abs(d.y), 1);
                float3 color = Mixed(d, Heaven(d));
                // The game's water mirrors the same share from every side, and it adds more of the picture the brighter it is lit. In sunshine that
                // makes six tenths of the sky. This divides by both, so what is left is the share above.
                float3 game = float3(0.09, 0.1, 0.11) + 0.05 * (_Above + Direct(Up));
                return float4(color * _OnWater.y * lerp(1, Mirrored(d.y) / game, _OnWater.x), 1);
            }
            ENDCG }
    }
}
