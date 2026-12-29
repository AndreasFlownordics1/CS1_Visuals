using System.IO;
using UnityEngine;

namespace CS1Visuals
{
    /// <summary>The pictures in the panel: a city in each preset, read from files next to the mod, and the sky through one day.</summary>
    public static class Pictures
    {
        private static readonly float[] Hours = { 0f, 4.5f, 5.6f, 6.6f, 8.5f, 12f, 16f, 17.8f, 18.8f, 20f, 24f };
        private static readonly Color[] High = { C(14, 18, 30), C(22, 28, 48), C(62, 76, 108), C(112, 138, 168), C(104, 146, 190), C(92, 140, 194), C(104, 146, 188), C(110, 128, 156), C(66, 72, 104), C(24, 30, 50), C(14, 18, 30) };
        private static readonly Color[] Low = { C(20, 25, 40), C(38, 42, 66), C(148, 112, 108), C(222, 178, 136), C(168, 194, 212), C(150, 184, 214), C(172, 194, 208), C(228, 174, 118), C(156, 98, 90), C(42, 42, 66), C(20, 25, 40) };

        private static Color C(float r, float g, float b) { return new Color(r / 255f, g / 255f, b / 255f, 1f); }

        /// <summary>The picture that belongs to a preset, or the game's own for "Game".</summary>
        public static Texture2D Of(string name) { return Luts.Read(Path.Combine(Folder, name + ".jpg")); }

        /// <summary>The game's own sky at noon or at night.</summary>
        public static Texture2D Sky(bool night) { return Luts.Read(Path.Combine(Folder, night ? "Sky at night.jpg" : "Sky.jpg")); }

        public static string Folder { get { return Luts.Beside("Looks"); } }

        /// <summary>The color of the sky from midnight to midnight, with the horizon at the bottom.</summary>
        public static Texture2D Day(int w, int h)
        {
            Color[] p = new Color[w * h];
            for (int x = 0; x < w; x++)
            {
                float hour = (x + 0.5f) * 24f / w;
                int i = 0;
                while (hour >= Hours[i + 1]) i++;
                float t = Mathf.SmoothStep(0f, 1f, (hour - Hours[i]) / (Hours[i + 1] - Hours[i]));
                Color high = Color.Lerp(High[i], High[i + 1], t), low = Color.Lerp(Low[i], Low[i + 1], t);
                for (int y = 0; y < h; y++) p[y * w + x] = Color.Lerp(low, high, (y + 0.5f) / h);
            }
            Texture2D picture = new Texture2D(w, h, TextureFormat.ARGB32, false);
            picture.wrapMode = TextureWrapMode.Clamp;
            picture.SetPixels(p);
            picture.Apply(false);
            return picture;
        }
    }
}
