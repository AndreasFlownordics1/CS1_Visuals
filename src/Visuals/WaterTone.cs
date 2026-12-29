using System;

namespace CS1Visuals
{
    /// <summary>The colors of water, all as plain light. No Unity types, so they can be tested outside the game.</summary>
    public static class WaterTone
    {
        /// <summary>
        /// What a river sends back by day. The game's water mirrors so much of the sky that map themes leave its own color nearly black. With the
        /// mirror of real water that color is most of what shows from above, so it gets this on top.
        /// </summary>
        public static readonly float[] River = { 0.026f, 0.031f, 0.035f };
        /// <summary>The same for water full of sewage.</summary>
        public static readonly float[] Sewage = { 0.045f, 0.036f, 0.021f };
        private static readonly float[] Blue = { 0.55f, 0.9f, 1.7f }, Green = { 0.75f, 1.2f, 0.5f };

        /// <summary>One part of the color of clean water.</summary>
        /// <param name="k">0 for red, 1 for green and 2 for blue.</param>
        /// <param name="own">What the map or its theme has.</param>
        /// <param name="real">How much of a real mirror the water is, from 0 to 1.</param>
        /// <param name="blue">From -1 for green to 1 for blue.</param>
        /// <param name="light">From -1 for a quarter as bright to 1 for four times as bright.</param>
        public static float Clean(int k, float own, float real, float blue, float light)
        {
            // Where the map's own is black there would be nothing to color or to make brighter.
            float river = Math.Max(real, Math.Max(Math.Abs(blue), light));
            float tint = 1f + ((blue < 0f ? Green : Blue)[k] - 1f) * Math.Abs(blue);
            return (own + River[k] * river) * tint * (float)Math.Pow(4, light);
        }

        /// <summary>One part of the color of polluted water.</summary>
        /// <param name="clean">That of clean water, from the function above.</param>
        /// <param name="share">How clearly pollution shows, 1 for the game's own.</param>
        public static float Dirty(int k, float own, float clean, float real, float light, float share)
        {
            float dirty = (own + Sewage[k] * real) * (float)Math.Pow(4, light);
            return Math.Max(0f, clean + (dirty - clean) * share);
        }

        /// <summary>One part of what the water leaves of the light from the bottom. The game takes twice this, so half of it is clear water.</summary>
        /// <param name="clear">From -1 for murky to 1 for clear.</param>
        public static float Below(float own, float clear)
        {
            float changed = own * (float)Math.Pow(4, clear);
            return clear > 0f ? Math.Min(changed, Math.Max(own, 0.5f)) : changed;
        }
    }
}
