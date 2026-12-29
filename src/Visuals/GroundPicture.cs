using System;

namespace CS1Visuals
{
    /// <summary>A small piece of ground in the memory of the PC, for the pictures in the panel. No Unity types.</summary>
    public class GroundSample
    {
        public const int Most = 256;
        /// <summary>Red, green, blue and height for each pixel.</summary>
        public byte[] Pixels = new byte[Most * Most * 4];
        public int Width, Height;
        /// <summary>How much of the city it covers. 0 means that there is no picture.</summary>
        public float Meters;
        /// <summary>True when it is cut out of a larger texture, so its edges do not fit together.</summary>
        public bool Cut;
        /// <summary>True for directions, which are stored as they are. Colors are stored as the screen wants them.</summary>
        public bool Directions;

        /// <summary>Reads one copy of a theme's texture that is no wider than Most, or a piece of a sharper one.</summary>
        /// <param name="meters">How much of the city the whole texture covers.</param>
        /// <param name="needed">How much of it the picture shows. A piece is never smaller than that.</param>
        public void Read(PackageReader r, ThemeTexture t, byte[] packed, float meters, float needed)
        {
            Meters = 0f;
            int wide = Most;
            while (t.Width == t.Height && wide < t.Width && meters * Most / (wide * 2) >= needed) wide *= 2;
            int level = t.LevelFor(wide);
            Cut = t.Wide(level) > Most;
            // A texture without smaller copies can be larger than the space here.
            if (Cut ? t.Wide(level) != wide : t.High(level) > Most) return;
            Width = Math.Min(Most, t.Wide(level));
            Height = Math.Min(Most, t.High(level));
            int row = (Width + 3) / 4 * t.Block, step = (t.Wide(level) + 3) / 4 * t.Block;
            for (int y = 0; y < (Height + 3) / 4; y++) r.Copy(t.Offset(level) + y * step, packed, y * row, row);
            if (t.Packing == Packing.BC7) UnpackBC7(packed, Width, Height, Pixels); else Unpack(packed, Width, Height, t.Packing == Packing.DXT5, Pixels);
            Directions = t.Linear;
            Meters = meters * Width / t.Wide(level);
        }

        /// <summary>Space enough for one packed picture of the largest size.</summary>
        public static byte[] Space() { return new byte[Most * Most]; }

        /// <summary>How far along the line between its two colors each of 16 steps lies, in parts of 64.</summary>
        private static readonly int[] Steps = { 0, 4, 9, 13, 17, 21, 26, 30, 34, 38, 43, 47, 51, 55, 60, 64 };

        /// <summary>Unpacks BC7 with one line between two colors in each block. ground/dds.py writes no other kind.</summary>
        public static void UnpackBC7(byte[] packed, int width, int height, byte[] pixels)
        {
            int at = 0;
            int[] ends = new int[8];
            for (int y = 0; y < height; y += 4)
                for (int x = 0; x < width; x += 4, at += 16)
                {
                    // Six zeros and a one say which kind it is. Then seven bits for each part of both colors, and one more that all parts share.
                    int bit = at * 8 + 7;
                    for (int i = 0; i < 8; i++) ends[i] = Bits(packed, ref bit, 7) * 2;
                    int first = Bits(packed, ref bit, 1), second = Bits(packed, ref bit, 1);
                    for (int j = 0; j < 4; j++)
                        for (int i = 0; i < 4; i++)
                        {
                            int step = Steps[Bits(packed, ref bit, i + j == 0 ? 3 : 4)];
                            if (x + i >= width || y + j >= height) continue;
                            int to = ((y + j) * width + x + i) * 4;
                            for (int c = 0; c < 4; c++) pixels[to + c] = (byte)(((64 - step) * (ends[c * 2] + first) + step * (ends[c * 2 + 1] + second) + 32) >> 6);
                        }
                }
        }

        private static int Bits(byte[] from, ref int at, int count)
        {
            int v = 0;
            for (int i = 0; i < count; i++, at++) v |= (from[at >> 3] >> (at & 7) & 1) << i;
            return v;
        }

        /// <summary>Unpacks DXT1, or DXT5 when there is alpha.</summary>
        public static void Unpack(byte[] packed, int width, int height, bool alpha, byte[] pixels)
        {
            int at = 0;
            int[] color = new int[12], opacity = new int[8];
            for (int y = 0; y < height; y += 4)
                for (int x = 0; x < width; x += 4)
                {
                    long steps = 0;
                    if (alpha)
                    {
                        int a = opacity[0] = packed[at], b = opacity[1] = packed[at + 1];
                        for (int i = 2; i < 8; i++) opacity[i] = a > b ? ((8 - i) * a + (i - 1) * b) / 7 : i < 6 ? ((6 - i) * a + (i - 1) * b) / 5 : i == 6 ? 0 : 255;
                        for (int i = 0; i < 6; i++) steps |= (long)packed[at + 2 + i] << 8 * i;
                        at += 8;
                    }
                    int first = packed[at] | packed[at + 1] << 8, second = packed[at + 2] | packed[at + 3] << 8;
                    for (int i = 0; i < 2; i++)
                    {
                        int c = i == 0 ? first : second;
                        color[i * 3] = (c >> 11) * 255 / 31;
                        color[i * 3 + 1] = (c >> 5 & 63) * 255 / 63;
                        color[i * 3 + 2] = (c & 31) * 255 / 31;
                    }
                    bool four = alpha || first > second;
                    for (int i = 0; i < 3; i++)
                    {
                        color[6 + i] = four ? (2 * color[i] + color[3 + i]) / 3 : (color[i] + color[3 + i]) / 2;
                        color[9 + i] = four ? (color[i] + 2 * color[3 + i]) / 3 : 0;
                    }
                    uint which = (uint)(packed[at + 4] | packed[at + 5] << 8 | packed[at + 6] << 16 | packed[at + 7] << 24);
                    at += 8;
                    for (int j = 0; j < 4; j++)
                        for (int i = 0; i < 4; i++)
                        {
                            int k = (int)(which >> 2 * (j * 4 + i) & 3) * 3, o = alpha ? opacity[steps >> 3 * (j * 4 + i) & 7] : 255;
                            if (x + i >= width || y + j >= height) continue;
                            int to = ((y + j) * width + x + i) * 4;
                            pixels[to] = (byte)color[k];
                            pixels[to + 1] = (byte)color[k + 1];
                            pixels[to + 2] = (byte)color[k + 2];
                            pixels[to + 3] = (byte)o;
                        }
                }
        }
    }

    /// <summary>
    /// Draws small pictures of ground as it looks in the city on a clear afternoon: a street with grass beside it, or one kind of ground.
    /// Runs in the background and uses the same few numbers again and again, so the game does not have to stop and clean up. No Unity types.
    /// </summary>
    public class GroundPicture
    {
        /// <summary>Color in plain light for each stored value.</summary>
        private static readonly float[] Light = new float[256];
        /// <summary>How grey ground of a given brightness looks on the screen in the sun with the recommended preset, for red, green and blue.</summary>
        private static readonly byte[][] Screen = { new byte[1024], new byte[1024], new byte[1024] };
        private static readonly float[] Grey = { 0f, 0.002f, 0.005f, 0.01f, 0.02f, 0.04f, 0.08f, 0.16f, 0.32f, 0.64f, 1f };
        private static readonly float[][] Seen =
        {
            new float[] { 1, 38, 56, 78, 113, 165, 208, 236, 248, 253, 254 },
            new float[] { 1, 35, 53, 74, 107, 157, 200, 228, 242, 247, 248 },
            new float[] { 1, 33, 50, 69, 100, 149, 192, 221, 235, 241, 242 }
        };

        static GroundPicture()
        {
            for (int i = 0; i < 256; i++) Light[i] = (float)(i <= 10 ? i / 255.0 / 12.92 : Math.Pow((i / 255.0 + 0.055) / 1.055, 2.4));
            for (int c = 0; c < 3; c++)
                for (int i = 0; i < 1024; i++)
                {
                    // Steps of the root, because the eye sees dark colors best.
                    float v = i / 1023f, light = v * v;
                    int k = 0;
                    while (light > Grey[k + 1]) k++;
                    float from = (float)Math.Sqrt(Grey[k]), to = (float)Math.Sqrt(Grey[k + 1]);
                    Screen[c][i] = (byte)(Seen[c][k] + (Seen[c][k + 1] - Seen[c][k]) * (v - from) / (to - from) + 0.5f);
                }
        }

        private readonly float[] _color = new float[4], _other = new float[4], _sum = new float[3];
        private byte[] _target;
        private int _wide, _tall;

        /// <summary>The camera: how high it hangs, the way it looks and where the middle of the picture lies on the ground.</summary>
        private float _high, _down, _ahead, _wideAngle;

        /// <param name="target">Red, green, blue and 255 for each pixel, from the lowest row up.</param>
        private void Begin(byte[] target, int wide, int tall, float high, float degrees)
        {
            _target = target;
            _wide = wide;
            _tall = tall;
            _high = high;
            _down = (float)Math.Sin(degrees * Math.PI / 180);
            _ahead = (float)Math.Cos(degrees * Math.PI / 180);
            _wideAngle = 0.41f;
        }

        /// <summary>The place on the ground that is seen at a point of the picture, counted in pixels from its lower left corner.</summary>
        private void Ground(float px, float py, out float x, out float z)
        {
            float sx = (px - _wide / 2f) / (_tall / 2f) * _wideAngle, sy = (py - _tall / 2f) / (_tall / 2f) * _wideAngle;
            float far = _high / Math.Max(0.05f, _down - sy * _ahead);
            x = sx * far;
            z = (_ahead + sy * _down) * far;
        }

        private void Put(int px, int py)
        {
            int at = (py * _wide + px) * 4;
            for (int c = 0; c < 3; c++)
            {
                _target[at + c] = Screen[c][(int)(Math.Sqrt(Math.Min(1f, Math.Max(0f, _sum[c] * 0.25f))) * 1023f)];
                _sum[c] = 0f;
            }
            _target[at + 3] = 255;
        }

        private static float Smooth(float t) { t = t < 0f ? 0f : t > 1f ? 1f : t; return t * t * (3f - 2f * t); }

        private static void Blend(float[] a, float[] b, float share) { for (int c = 0; c < 3; c++) a[c] += (b[c] - a[c]) * share; }

        private static void Read(GroundSample s, float x, float z, float[] to)
        {
            if (s == null || s.Meters <= 0f) { to[0] = to[1] = to[2] = 0.03f; to[3] = 1f; return; }
            float u = x / s.Meters, v = z / s.Meters;
            if (s.Cut) { u = Mirror(u); v = Mirror(v); }
            u = (u - (float)Math.Floor(u)) * s.Width - 0.5f;
            v = (v - (float)Math.Floor(v)) * s.Height - 0.5f;
            int x0 = (int)Math.Floor(u), y0 = (int)Math.Floor(v);
            float fx = u - x0, fy = v - y0;
            int x1 = (x0 + 1) % s.Width, y1 = (y0 + 1) % s.Height;
            if (x0 < 0) x0 += s.Width;
            if (y0 < 0) y0 += s.Height;
            byte[] p = s.Pixels;
            int a = (y0 * s.Width + x0) * 4, b = (y0 * s.Width + x1) * 4, c = (y1 * s.Width + x0) * 4, d = (y1 * s.Width + x1) * 4;
            for (int i = 0; i < 4; i++)
            {
                float ka = p[a + i], kb = p[b + i], kc = p[c + i], kd = p[d + i];
                if (i < 3 && !s.Directions) { ka = Light[p[a + i]]; kb = Light[p[b + i]]; kc = Light[p[c + i]]; kd = Light[p[d + i]]; }
                else { ka /= 255f; kb /= 255f; kc /= 255f; kd /= 255f; }
                to[i] = (ka + (kb - ka) * fx) * (1f - fy) + (kc + (kd - kc) * fx) * fy;
            }
        }

        /// <summary>There and back again, so that a piece without fitting edges shows no seam.</summary>
        private static float Mirror(float t)
        {
            t = Math.Abs(t) % 2f;
            return t > 1f ? 2f - t : t;
        }

        /// <summary>The average of a picture that is stored as the screen wants it: red, green and blue in plain light, and the height.</summary>
        public static float[] Average(byte[] pixels, int count)
        {
            double[] sum = new double[4];
            for (int i = 0; i < count * 4; i += 4)
            {
                for (int c = 0; c < 3; c++) sum[c] += Light[pixels[i + c]];
                sum[3] += pixels[i + 3] / 255.0;
            }
            return Array.ConvertAll<double, float>(sum, delegate(double v) { return (float)(v / count); });
        }

        /// <summary>A street from the lower left to the upper right, with sidewalks, bare earth along them and grass.</summary>
        public void Street(GroundSample grass, GroundSample earth, GroundSample paving, GroundSample road, byte[] target, int wide, int tall)
        {
            Begin(target, wide, tall, 21f, 42f);
            for (int py = 0; py < tall; py++)
                for (int px = 0; px < wide; px++)
                {
                    for (int k = 0; k < 4; k++)
                    {
                        float x, z;
                        Ground(px + 0.25f + 0.5f * (k & 1), py + 0.25f + 0.5f * (k >> 1), out x, out z);
                        // The street is turned, so that its lines lead into the picture.
                        float off = Math.Abs(x * 0.80f - (z - 23f) * 0.60f), along = x * 0.60f + z * 0.80f;
                        if (off < 4.6f)
                        {
                            Read(road, x, z, _color);
                            // The game darkens this texture with the color of each road.
                            for (int c = 0; c < 3; c++) _color[c] *= 0.42f;
                            float line = Smooth((0.13f - off) / 0.05f) * ((along % 7f + 7f) % 7f < 3.2f ? 0.85f : 0f);
                            for (int c = 0; c < 3; c++) _color[c] += (0.5f - _color[c]) * line;
                            if (off > 4.4f) for (int c = 0; c < 3; c++) _color[c] = _color[c] * 0.4f + 0.05f;
                        }
                        else if (off < 7.2f) Read(paving, x, z, _color);
                        else
                        {
                            Read(grass, x, z, _color);
                            if (off < 10f)
                            {
                                Read(earth, x, z, _other);
                                // Where the earth lies low, grass covers it first. That is what gives it a ragged edge.
                                Blend(_color, _other, Smooth((Smooth((9.6f - off) / 2.4f) - 1f + _other[3]) * 2.5f));
                            }
                        }
                        for (int c = 0; c < 3; c++) _sum[c] += _color[c];
                    }
                    Put(px, py);
                }
        }

        /// <summary>One kind of ground, or two side by side.</summary>
        /// <param name="across">How many meters the picture is wide in the middle.</param>
        /// <param name="shade">The game darkens the texture for roads by this much.</param>
        public void Field(GroundSample left, GroundSample right, float across, float shade, byte[] target, int wide, int tall)
        {
            // The middle of the picture is as far away as the camera is high, divided by how much it looks down.
            const float degrees = 48f;
            Begin(target, wide, tall, across * tall / wide / 0.82f * (float)Math.Sin(degrees * Math.PI / 180), degrees);
            for (int py = 0; py < tall; py++)
                for (int px = 0; px < wide; px++)
                {
                    for (int k = 0; k < 4; k++)
                    {
                        float x, z;
                        Ground(px + 0.25f + 0.5f * (k & 1), py + 0.25f + 0.5f * (k >> 1), out x, out z);
                        Read(left, x, z, _color);
                        if (right != null)
                        {
                            Read(right, x, z, _other);
                            Blend(_color, _other, Smooth((x / across + 0.04f * (float)Math.Sin(z / across * 19f)) * 14f + 0.5f));
                        }
                        for (int c = 0; c < 3; c++) _sum[c] += _color[c] * shade;
                    }
                    Put(px, py);
                }
        }

        /// <summary>Grass on the left, and on the right what lies in it: ore, oil, fertile land or the ground under trees.</summary>
        /// <param name="over">The texture of ore or oil, or null.</param>
        /// <param name="added">Without a texture, what is added to the grass in plain light.</param>
        public void InGrass(GroundSample grass, GroundSample over, float[] added, float across, byte[] target, int wide, int tall)
        {
            const float degrees = 48f;
            Begin(target, wide, tall, across * tall / wide / 0.82f * (float)Math.Sin(degrees * Math.PI / 180), degrees);
            for (int py = 0; py < tall; py++)
                for (int px = 0; px < wide; px++)
                {
                    for (int k = 0; k < 4; k++)
                    {
                        float x, z;
                        Ground(px + 0.25f + 0.5f * (k & 1), py + 0.25f + 0.5f * (k >> 1), out x, out z);
                        // The game knows the soil only every 34 meters, so its edges are soft.
                        float share = Smooth((x / across + 0.05f * (float)Math.Sin(z / across * 11f) + 0.25f) / 0.3f);
                        Read(grass, x, z, _color);
                        if (over != null)
                        {
                            Read(over, x, z, _other);
                            // Ore and oil never hide the grass completely.
                            Blend(_color, _other, 0.5f * Smooth((_other[3] - 1f + share) * 2.5f));
                        }
                        else for (int c = 0; c < 3; c++) _color[c] += added[c] * _color[3] * share;
                        for (int c = 0; c < 3; c++) _sum[c] += _color[c];
                    }
                    Put(px, py);
                }
        }

        /// <summary>Water with the sky in its waves.</summary>
        /// <param name="waves">Directions with the first part in the opacity, as the game stores them.</param>
        public void Water(GroundSample waves, float[] clean, byte[] target, int wide, int tall)
        {
            Begin(target, wide, tall, 20f, 30f);
            for (int py = 0; py < tall; py++)
                for (int px = 0; px < wide; px++)
                {
                    for (int k = 0; k < 4; k++)
                    {
                        float x, z;
                        Ground(px + 0.25f + 0.5f * (k & 1), py + 0.25f + 0.5f * (k >> 1), out x, out z);
                        Read(waves, x, z, _color);
                        float tilt = waves == null || waves.Meters <= 0f ? 0f : (_color[1] * 2f - 1f) * 0.5f + (_color[3] * 2f - 1f) * 0.25f;
                        float flat = _high / (float)Math.Sqrt(_high * _high + x * x + z * z);
                        float sky = (float)Math.Pow(1f - Math.Min(1f, Math.Max(0f, flat + tilt * 0.8f)), 4) * 0.85f + 0.03f;
                        for (int c = 0; c < 3; c++) _sum[c] += clean[c] * 0.55f * (1f - sky) + (c == 0 ? 0.045f : c == 1 ? 0.07f : 0.105f) * sky;
                    }
                    Put(px, py);
                }
        }
    }
}
