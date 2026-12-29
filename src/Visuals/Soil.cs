using System;

namespace CS1Visuals
{
    /// <summary>
    /// The color that fertile land, fields or trees leave on the grass, and what the sliders make of it. The game adds a theme's color to the
    /// grass, so the same color can hardly be seen on bright grass and turns dark grass black. Here it is fitted to the grass the city has,
    /// so that any theme's color goes with any other theme's grass. No Unity types.
    /// </summary>
    public struct Soil
    {
        /// <summary>How clearly it shows: 1 is as the theme has it, and 0 not at all.</summary>
        public float Strength;
        /// <summary>Darker or lighter, greener or browner, cooler or warmer, each from -1 to 1. 0 is as the theme has it.</summary>
        public float Light, Color, Warmth;

        /// <summary>How well the eye sees red, green and blue.</summary>
        private static readonly float[] Eye = { 0.2126f, 0.7152f, 0.0722f };
        /// <summary>What the ends of the sliders do to each color: 1 doubles it and -1 halves it.</summary>
        private static readonly float[] Brown = { 0.85f, -0.35f, -0.55f }, Green = { -0.95f, 0.25f, -0.35f }, Warm = { 0.25f, 0f, -1.1f };
        /// <summary>Stands in for a grass that cannot be read. It is what most map themes have.</summary>
        private static readonly float[] Usual = { 0.0185f, 0.0215f, 0.0095f, 1f };
        private const float Lightest = 3f, Least = 0.0005f, LeastHeight = 0.1f;

        public static Soil Plain { get { return new Soil { Strength = 1f }; } }

        /// <summary>Whether the result depends on the grass, also when the color is from the same theme.</summary>
        public bool Moved { get { return Light != 0f || Color != 0f || Warmth != 0f; } }

        /// <summary>Makes what a theme adds to its own grass into what to add to ours, in plain light.</summary>
        /// <param name="theirs">The average of the theme's own grass as red, green, blue and height, or null when it is the same as ours.</param>
        /// <param name="ours">The average of the grass in the city, or null when it is not known.</param>
        /// <param name="byHeight">Whether the game adds the color by the height of the grass. It does, except for fields.</param>
        public void Change(float[] added, float[] theirs, float[] ours, bool byHeight)
        {
            if (ours == null) ours = Usual;
            float share = byHeight ? Math.Max(LeastHeight, ours[3]) : 1f;
            if (theirs != null)
            {
                float bright = Brightness(ours) / Math.Max(Least, Brightness(theirs)), height = byHeight ? Math.Max(LeastHeight, theirs[3]) / share : 1f;
                // What a theme takes away is a share of each color, so it is never more than there is. What it adds keeps its own color.
                for (int c = 0; c < 3; c++) added[c] *= height * (added[c] < 0f ? ours[c] / Math.Max(Least, theirs[c]) : bright);
            }
            if (Moved)
            {
                float before = 0f, after = 0f;
                float[] seen = new float[3];
                for (int c = 0; c < 3; c++)
                {
                    // Ground that is black would stay black, whatever the sliders say.
                    float now = Math.Max(0.05f * ours[c], ours[c] + added[c] * share);
                    seen[c] = now * (float)Math.Pow(2.0, Math.Abs(Color) * (Color > 0f ? Brown[c] : Green[c]) + Warmth * Warm[c]);
                    before += Eye[c] * now;
                    after += Eye[c] * seen[c];
                }
                // Another color is as bright as the one before it. Only the slider for brightness changes that.
                float scale = before / Math.Max(1e-6f, after) * (float)Math.Pow(Lightest, Light);
                for (int c = 0; c < 3; c++) added[c] = (seen[c] * scale - ours[c]) / share;
            }
            for (int c = 0; c < 3; c++) added[c] *= Strength;
        }

        private static float Brightness(float[] color) { return Eye[0] * color[0] + Eye[1] * color[1] + Eye[2] * color[2]; }
    }
}
