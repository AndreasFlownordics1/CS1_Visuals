// Paints the ground: grass, bare earth, gravel, paving and asphalt made from noise alone, and textures from the game or a map theme that no
// longer show their pattern. Each pass fills one square texture whose edges fit together, so the game can lay it out like its own.
Shader "Hidden/CS1_Visuals/Ground"
{
    Properties { _MainTex ("", 2D) = "gray" {} }
    CGINCLUDE
    #pragma target 4.0
    #include "UnityCG.cginc"
    // The game's or the theme's texture. Our own ground takes only its average color from it, so a dark map stays dark.
    sampler2D _MainTex;
    // x: width of the painted texture in pixels, y: strength of the detail, z: strength of the patches, w: from fresh (-) to dry (+)
    float4 _CS1VLook;
    // xyz: brightness, w: 1 when the colors of the texture shall be calm ones
    float4 _CS1VTone;
    // x: how often the texture fits across the painted one, y: which of its smaller copies to read, z: 1 to mix it so it does not repeat
    float4 _CS1VTile;
    // The average color of the painted texture, only its large patches, and how much of those a smaller copy keeps.
    sampler2D _CS1VMean, _CS1VLarge;
    float _CS1VKeep;

    static const float3 Eye = float3(0.2126, 0.7152, 0.0722);

    // Random and the same every time, from -1 to 1. The place wraps around, so the left edge fits the right one.
    float Random(int2 at, int2 period, uint seed)
    {
        at += at < 0 ? period : 0;
        at -= at >= period ? period : 0;
        at -= at >= period ? period : 0;
        uint h = (uint)at.x * 374761393u + (uint)at.y * 668265263u + seed * 1274126177u;
        h = (h ^ (h >> 13)) * 1274126177u;
        h ^= h >> 16;
        return (h & 0xffffu) / 65535.0 * 2.0 - 1.0;
    }

    float Noise2(float2 at, int2 period, uint seed)
    {
        at = at * period - 0.5;
        int2 cell = int2(floor(at));
        float2 f = at - cell;
        f = f * f * (3.0 - 2.0 * f);
        float a = Random(cell, period, seed), b = Random(cell + int2(1, 0), period, seed);
        float c = Random(cell + int2(0, 1), period, seed), d = Random(cell + int2(1, 1), period, seed);
        return lerp(lerp(a, b, f.x), lerp(c, d, f.x), f.y);
    }

    float Noise(float2 at, int period, uint seed) { return Noise2(at, int2(period, period), seed); }

    // Tufts and stones. x: distance to the middle of the nearest one, in its own width, y: a random number for it from -1 to 1.
    float2 Lumps(float2 at, int period, uint seed)
    {
        at *= period;
        int2 cell = int2(floor(at));
        float2 best = float2(9.0, 0.0);
        [unroll] for (int y = -1; y <= 1; y++)
            [unroll] for (int x = -1; x <= 1; x++)
            {
                int2 near = cell + int2(x, y);
                float2 to = near + float2(Random(near, period, seed), Random(near, period, seed + 1)) * 0.5 + 0.5 - at;
                float far = dot(to, to);
                if (far < best.x) best = float2(far, Random(near, period, seed + 2));
            }
        return float2(sqrt(best.x), best.y);
    }

    // Light and dark spots in eleven sizes, from a fifth of the texture down to one pixel, with a strength for each size.
    float Spots(float2 at, float strength[11], uint seed)
    {
        // The small ones cover whole pixels. Otherwise they would be sharp in some places and blurred in others.
        static const int Sizes[11] = { 5, 9, 17, 33, 67, 131, 257, 512, 1024, 2048, 4096 };
        float sum = 0.0;
        [unroll] for (int i = 0; i < 11; i++)
            // Spots smaller than a pixel would only make the texture noisy.
            if (strength[i] > 0.0) sum += Noise(at, Sizes[i], seed + i) * strength[i] * min(1.0, _CS1VLook.x / Sizes[i]);
        return sum;
    }

    // Blades of grass lie in four directions, each in its own patches.
    float Blades(float2 at, uint seed)
    {
        float4 way = float4(Noise(at, 161, seed + 20), Noise(at, 167, seed + 21), Noise(at, 173, seed + 22), Noise(at, 179, seed + 23));
        way = exp(5.0 * way);
        way /= dot(way, 1.0);
        float2 slant = float2(at.x + at.y, at.x - at.y);
        return dot(way, float4(Noise2(at, int2(1700, 600), seed), Noise2(at, int2(600, 1700), seed + 1),
            Noise2(slant, int2(1190, 420), seed + 2), Noise2(slant, int2(420, 1190), seed + 3)));
    }

    // Exact, because Unity's own quick versions are a fifth off in dark green.
    float3 ToStored(float3 c) { return c <= 0.0031308 ? c * 12.92 : 1.055 * pow(max(c, 1e-6), 1.0 / 2.4) - 0.055; }
    float3 ToLight(float3 c) { return c <= 0.04045 ? c / 12.92 : pow(max(c + 0.055, 1e-6) / 1.055, 2.4); }

    float3 Average() { return tex2Dlod(_MainTex, float4(0.5, 0.5, 0.0, 16.0)).rgb; }

    float4 Finish(float3 color, float height) { return float4(saturate(color * _CS1VTone.rgb), saturate(height)); }
    ENDCG
    SubShader
    {
        Cull Off ZWrite Off ZTest Always
        // 0: a texture from the game or a theme. Pieces from random places in it are put together, so no pattern repeats.
        Pass { CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            float4 Read(float2 uv, float smaller) { return tex2Dlod(_MainTex, float4(uv, 0.0, _CS1VTile.y + smaller)); }

            float4 Piece(float2 uv, int2 corner, int cells, float smaller)
            {
                // Whole pixels, or the copy would be blurred.
                float2 move = floor((float2(Random(corner, cells, 11), Random(corner, cells, 12)) * 0.5 + 0.5) * 256.0) / 256.0;
                return Read(uv + move, smaller);
            }

            float4 Mixed(float2 at, float smaller)
            {
                float2 uv = at * _CS1VTile.x;
                int cells = (int)_CS1VTile.x * 3;
                float2 grid = at * cells;
                int2 cell = int2(floor(grid));
                float2 f = grid - cell;
                bool low = f.x + f.y < 1.0;
                float3 weight = low ? float3(1.0 - f.x - f.y, f.x, f.y) : float3(f.x + f.y - 1.0, 1.0 - f.x, 1.0 - f.y);
                weight = pow(weight, 6.0);
                weight /= dot(weight, 1.0);
                float4 a = Piece(uv, cell + (low ? int2(0, 0) : int2(1, 1)), cells, smaller);
                float4 b = Piece(uv, cell + (low ? int2(1, 0) : int2(0, 1)), cells, smaller);
                float4 c = Piece(uv, cell + (low ? int2(0, 1) : int2(1, 0)), cells, smaller);
                // An average of three has less contrast than one of them, so that is given back.
                float4 mean = tex2Dlod(_MainTex, float4(0.5, 0.5, 0.0, 16.0));
                float4 mixed = max(0.0, mean + (a * weight.x + b * weight.y + c * weight.z - mean) / sqrt(dot(weight, weight)));
                return _CS1VTile.z > 0.5 ? mixed : Read(uv, smaller);
            }

            // For rock and sand. The game's sand can be bright yellow and its rock nearly black. Like all natural ground they are made for the
            // light of the presets, which is brighter than the game's own.
            float3 Calm(float3 color)
            {
                float light = max(dot(color, Eye), 1e-4), wanted = clamp(light, 0.026, 0.115);
                return lerp(light, color, 0.55) / light * wanted * 0.84;
            }

            float4 frag(v2f_img i) : SV_Target
            {
                static const float Patches[11] = { 0.07, 0.07, 0.06, 0.05, 0, 0, 0, 0, 0, 0, 0 };
                float4 color = Mixed(i.uv, 0.0);
                float3 around = Mixed(i.uv, 5.0).rgb + 1e-4;
                color.rgb = around * pow(max((color.rgb + 1e-4) / around, 1e-4), _CS1VLook.y);
                float3 mean = Average() + 1e-4;
                if (_CS1VTone.w > 0.5) color.rgb *= Calm(mean) / mean;
                // Green grass gets drier or fresher and stays about as bright.
                color.rgb *= lerp(1.0, _CS1VLook.w > 0.0 ? float3(1.22, 0.97, 1.05) : float3(0.80, 1.06, 0.80), abs(_CS1VLook.w));
                return Finish(color.rgb * exp(Spots(i.uv, Patches, 501) * _CS1VLook.z), color.a);
            }
            ENDCG }
        // 1: grass, 128 meters of it.
        Pass { CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            float4 frag(v2f_img i) : SV_Target
            {
                static const float Patches[11] = { 0.06, 0.06, 0.055, 0.05, 0.05, 0, 0, 0, 0, 0, 0 };
                static const float Grain[11] = { 0, 0, 0, 0, 0, 0.08, 0.08, 0.07, 0.09, 0.17, 0.40 };
                static const float Dry[11] = { 0.09, 0.09, 0.09, 0.08, 0.08, 0.07, 0, 0, 0, 0, 0 };
                static const float DryBlades[11] = { 0, 0, 0, 0, 0, 0, 0.07, 0.07, 0.09, 0.12, 0 };
                float2 clumps = Lumps(i.uv, 260, 40), tufts = Lumps(i.uv, 640, 50), small = Lumps(i.uv, 1500, 60);
                float detail = Spots(i.uv, Grain, 1) + (0.45 - clumps.x) * 0.22 + clumps.y * 0.05 + (0.45 - tufts.x) * 0.46 + tufts.y * 0.06
                    + (0.45 - small.x) * 0.46 + Blades(i.uv, 60) * 0.18;
                float dry = saturate(0.45 + _CS1VLook.w * 0.55 + Spots(i.uv, Dry, 80) * _CS1VLook.z + Spots(i.uv, DryBlades, 90) + tufts.y * 0.1);
                float3 mean = Average();
                float light = 0.71 * lerp(clamp(dot(mean, Eye), 0.012, 0.03), 0.0185, 0.5);
                float3 color = lerp(float3(0.75, 1.075, 0.42), float3(1.19, 0.95, 0.60), dry);
                // Some of the map's own green, so a map in the north and one in the tropics still differ.
                color = lerp(color, mean / max(dot(mean, Eye), 1e-4), 0.2);
                light *= exp(Spots(i.uv, Patches, 1) * _CS1VLook.z + detail * _CS1VLook.y);
                return Finish(color * light, 0.72 + detail * 0.5);
            }
            ENDCG }
        // 2: bare earth with worn grass, 64 meters of it.
        Pass { CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            float4 frag(v2f_img i) : SV_Target
            {
                static const float Patches[11] = { 0.05, 0.06, 0.07, 0.07, 0, 0, 0, 0, 0, 0, 0 };
                static const float Grain[11] = { 0, 0, 0, 0, 0.09, 0.09, 0.09, 0.11, 0.18, 0.38, 0 };
                static const float Pale[11] = { 0.12, 0.14, 0.16, 0.16, 0.14, 0.12, 0.12, 0.10, 0, 0, 0 };
                static const float Worn[11] = { 0, 0.25, 0.35, 0.40, 0.30, 0.25, 0.20, 0.20, 0.25, 0, 0 };
                float2 clods = Lumps(i.uv, 140, 140), stones = Lumps(i.uv, 430, 150), small = Lumps(i.uv, 1000, 160);
                float detail = Spots(i.uv, Grain, 101) + (0.4 - clods.x) * 0.20 + (0.4 - stones.x) * 0.48 + (0.4 - small.x) * 0.36;
                float stone = saturate((stones.y - 0.8) * 8.0) * saturate((0.42 - stones.x) * 9.0);
                float light = 0.0292 * exp(Spots(i.uv, Patches, 101) * _CS1VLook.z + (detail + stone * 0.5) * _CS1VLook.y);
                float3 color = lerp(float3(1.18, 0.965, 0.72), float3(1.09, 0.985, 0.85), saturate(0.4 + Spots(i.uv, Pale, 180) * _CS1VLook.z));
                color = lerp(color, 1.0, stone * 0.7);
                float worn = saturate((Spots(i.uv, Worn, 190) + 0.02) * 2.2) * 0.75;
                color = lerp(color, float3(0.98, 1.03, 0.50) * 0.72, worn);
                // Where grass grows on it, the grass around it comes in first. That gives it ragged edges.
                return Finish(color * light, 0.86 - worn * 0.55 + detail * 0.4);
            }
            ENDCG }
        // 3: gravel, 32 meters of it.
        Pass { CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            float4 frag(v2f_img i) : SV_Target
            {
                static const float Patches[11] = { 0.05, 0.05, 0.05, 0, 0, 0, 0, 0, 0, 0, 0 };
                static const float Grain[11] = { 0, 0, 0, 0.06, 0.07, 0.08, 0.09, 0.11, 0.20, 0.36, 0 };
                static const float Grey[11] = { 0, 0.10, 0.12, 0.12, 0.10, 0.10, 0, 0, 0, 0, 0 };
                float2 large = Lumps(i.uv, 330, 240), stones = Lumps(i.uv, 760, 250);
                float detail = Spots(i.uv, Grain, 201) + (0.42 - large.x) * 0.5 + large.y * 0.12 + (0.42 - stones.x) * 1.35 + stones.y * 0.34;
                float3 color = lerp(float3(1.14, 0.968, 0.80), float3(1.02, 0.998, 0.95), saturate(0.5 + stones.y * 0.5 + Spots(i.uv, Grey, 280) * _CS1VLook.z));
                return Finish(color * 0.0313 * exp(Spots(i.uv, Patches, 201) * _CS1VLook.z + detail * _CS1VLook.y), 1.0);
            }
            ENDCG }
        // 4: paving, 32 meters of plain concrete with stains.
        Pass { CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            float4 frag(v2f_img i) : SV_Target
            {
                static const float Patches[11] = { 0.03, 0.04, 0.045, 0, 0, 0, 0, 0, 0, 0, 0 };
                static const float Grain[11] = { 0, 0, 0, 0.045, 0.045, 0.04, 0.045, 0.06, 0.10, 0.20, 0 };
                static const float Stain[11] = { 0, 0.20, 0.30, 0.30, 0.30, 0.20, 0.15, 0.10, 0, 0, 0 };
                static const float Warm[11] = { 0, 0.15, 0.15, 0.15, 0.10, 0, 0, 0, 0, 0, 0 };
                float detail = Spots(i.uv, Grain, 301) - saturate(Spots(i.uv, Stain, 330) - 0.38) * 0.45;
                float3 color = float3(1.01, 0.998, 0.985) + Spots(i.uv, Warm, 380) * float3(0.03, 0.0, -0.05);
                return Finish(color * 0.0397 * exp(Spots(i.uv, Patches, 301) * _CS1VLook.z + detail * _CS1VLook.y), 1.0);
            }
            ENDCG }
        // 5: asphalt, 16 meters of it. The game multiplies it with the color of each road.
        Pass { CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            float4 frag(v2f_img i) : SV_Target
            {
                static const float Patches[11] = { 0.03, 0.04, 0.045, 0, 0, 0, 0, 0, 0, 0, 0 };
                static const float Grain[11] = { 0, 0, 0, 0.045, 0.045, 0.04, 0.05, 0.08, 0.15, 0.20, 0 };
                float2 stones = Lumps(i.uv, 560, 440);
                float detail = Spots(i.uv, Grain, 401) + (0.42 - stones.x) * 0.42 + stones.y * 0.14;
                return Finish(0.134 * exp(Spots(i.uv, Patches, 401) * _CS1VLook.z + detail * _CS1VLook.y), 1.0);
            }
            ENDCG }
        // 6: a copy half as wide. Unity averages the stored colors instead of plain light, and that gets darker with every copy.
        Pass { CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            float4 frag(v2f_img i) : SV_Target { return tex2Dlod(_MainTex, float4(i.uv, 0.0, 0.0)); }
            ENDCG }
        // 7: that copy as it is stored, with weaker large patches. From high above the same patches side by side would look like tiles.
        Pass { CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            float4 frag(v2f_img i) : SV_Target
            {
                float4 color = tex2Dlod(_MainTex, float4(i.uv, 0.0, 0.0)), mean = tex2Dlod(_CS1VMean, float4(0.5, 0.5, 0.0, 0.0));
                color += (mean - tex2Dlod(_CS1VLarge, float4(i.uv, 0.0, 0.0))) * (1.0 - _CS1VKeep);
                // Dark green has few steps, so without a little noise the ground would change color with the distance.
                int2 at = int2(i.pos.xy);
                float3 stored = ToStored(color.rgb) + float3(Random(at, 8192, 601), Random(at, 8192, 602), Random(at, 8192, 603)) / 510.0;
                return float4(ToLight(max(stored, 0.0)), saturate(color.a));
            }
            ENDCG }
    }
}
