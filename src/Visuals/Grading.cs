using System;

namespace CS1Visuals
{
    /// <summary>Builds the color table for the game's own LUT pass. No Unity types, so it can be tested outside the game.</summary>
    public static class Grading
    {
        public const int Size = 32;

        /// <summary>Red, green and blue factors that color a light without making it brighter or darker.</summary>
        public static float[] Tone(float warmth, float tint)
        {
            float red = (1f + 0.35f * warmth) * (1f + 0.08f * tint), green = 1f - 0.2f * tint, blue = (1f - 0.45f * warmth) * (1f + 0.08f * tint);
            float luma = Luma(red, green, blue);
            return new float[] { red / luma, green / luma, blue / luma };
        }

        public struct Settings
        {
            /// <summary>From -1 to 1. Zero leaves the color alone.</summary>
            public float Brightness, Contrast, Saturation, Warmth, Tint, Darks, Brights;
            /// <summary>How much to use of the game's own color table, and of one the player or the preset has chosen: 0 none, 1 all.</summary>
            public float GameTable, OwnTable;
        }

        /// <param name="game">The game's table as r,g,b triples with red fastest, or null for no table.</param>
        /// <param name="own">The chosen table in the same form, or null.</param>
        /// <param name="target">Receives Size*Size*Size triples in the same order.</param>
        public static void Build(Settings s, float[] game, int gameSize, float[] own, int ownSize, float[] target)
        {
            float gamma = (float)Math.Pow(2, -0.6 * s.Brightness);
            float saturation = 1f + s.Saturation * (s.Saturation > 0 ? 0.6f : 1f);
            float red = 1f + 0.10f * s.Warmth, green = 1f + 0.01f * s.Warmth - 0.10f * s.Tint, blue = 1f - 0.12f * s.Warmth;
            // Keep luminance constant, so warmth and tint are not also brightness controls.
            float luma;
            red *= 1f + 0.04f * s.Tint; blue *= 1f + 0.04f * s.Tint;
            luma = Luma(red, green, blue);
            red /= luma; green /= luma; blue /= luma;

            float[] from = new float[3], to = new float[3];
            int at = 0;
            for (int b = 0; b < Size; b++)
                for (int g = 0; g < Size; g++)
                    for (int r = 0; r < Size; r++)
                    {
                        to[0] = from[0] = r / (Size - 1f);
                        to[1] = from[1] = g / (Size - 1f);
                        to[2] = from[2] = b / (Size - 1f);
                        Blend(game, gameSize, s.GameTable, from, to);
                        Blend(own, ownSize, s.OwnTable, from, to);
                        float x = Tone(to[0] * red, gamma, s), y = Tone(to[1] * green, gamma, s), z = Tone(to[2] * blue, gamma, s);
                        float l = Luma(x, y, z);
                        target[at++] = Clamp01(l + (x - l) * saturation);
                        target[at++] = Clamp01(l + (y - l) * saturation);
                        target[at++] = Clamp01(l + (z - l) * saturation);
                    }
        }

        /// <summary>Gamma, then curves for dark areas, bright areas and contrast. All keep 0 and 1 in place and never reverse.</summary>
        private static float Tone(float v, float gamma, Settings s)
        {
            v = Clamp01(v);
            if (gamma != 1f) v = (float)Math.Pow(v, gamma);
            float i = 1f - v;
            v += 0.9f * s.Darks * v * i * i * i;
            v += 0.9f * s.Brights * v * v * v * (1f - v);
            if (s.Contrast == 0f) return v;
            float curve = v * v * (3f - 2f * v);
            // Negative contrast mirrors the S-curve around the straight line.
            return v + (curve - v) * s.Contrast;
        }

        /// <summary>Moves a color part of the way to what a table makes of it.</summary>
        private static void Blend(float[] map, int n, float share, float[] from, float[] to)
        {
            if (map == null || share <= 0f) return;
            float x = from[0] * (n - 1), y = from[1] * (n - 1), z = from[2] * (n - 1);
            int x0 = Math.Min((int)x, n - 2), y0 = Math.Min((int)y, n - 2), z0 = Math.Min((int)z, n - 2);
            float fx = x - x0, fy = y - y0, fz = z - z0;
            int row = n * 3, slice = n * n * 3, i = x0 * 3 + y0 * row + z0 * slice;
            for (int c = 0; c < 3; c++, i++)
            {
                float a = map[i] + (map[i + 3] - map[i]) * fx;
                float b = map[i + row] + (map[i + row + 3] - map[i + row]) * fx;
                float d = map[i + slice] + (map[i + slice + 3] - map[i + slice]) * fx;
                float e = map[i + slice + row] + (map[i + slice + row + 3] - map[i + slice + row]) * fx;
                a += (b - a) * fy;
                d += (e - d) * fy;
                to[c] += (a + (d - a) * fz - from[c]) * share;
            }
        }

        private static float Luma(float r, float g, float b) { return 0.2126f * r + 0.7152f * g + 0.0722f * b; }
        private static float Clamp01(float v) { return v < 0f ? 0f : v > 1f ? 1f : v; }
    }
}
