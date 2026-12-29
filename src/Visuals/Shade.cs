using System;

namespace CS1Visuals
{
    /// <summary>The light that does not come straight from the sun. No Unity types, so it can be tested outside the game.</summary>
    public static class Shade
    {
        /// <summary>The part of direct sunlight that sunny ground sends on to a wall, which sees as much ground as sky.</summary>
        /// <param name="share">The slider, from 0 to 1. At 1 the ground gives back 12 % of the sunlight that falls on it.</param>
        /// <param name="height">The height of the sun, from 0 at the horizon to 1 straight above.</param>
        public static float FromGround(float share, float height) { return 0.06f * share * Math.Max(0f, height); }

        /// <summary>
        /// The part of the sunlight held back by clouds that still reaches smoke from chimneys, as light from the whole sky. The game gives
        /// smoke a fifth of the sun by its height, and clouds send about 60 % of that on.
        /// </summary>
        public static float ThroughClouds(float height) { return 0.6f * 0.2f * Math.Max(0f, height); }

        /// <summary>
        /// How bright the shade is by day, as a share of the game's own. Under clouds all light is light in the shade, so from one and a half
        /// times the game's own it grows slower there. Otherwise a rainy day would be as bright as a sunny one.
        /// </summary>
        /// <param name="share">The slider, where 1 is the game's own.</param>
        public static float Bright(float share, float clouds) { return share + (Math.Min(share, 1.3f + 0.2f * share) - share) * clouds; }

        /// <summary>How far that slider works: fully by day, less while the sun is low, and not at night, which keeps the dark shade the map has.</summary>
        public static float Hours(float day, float lowSun) { return day * (1f - 0.3f * lowSun); }

        /// <summary>
        /// The part of the moonlight that reaches the sides away from the moon, by way of the sky and the ground. The game gives them none, so
        /// they were black next to streets in bright moonlight.
        /// </summary>
        /// <param name="share">The same slider. At the game's own there is none.</param>
        public static float FromMoon(float share) { return 0.075f * Math.Max(0f, share - 1f); }

        /// <summary>Red in the light on walls. The game gives them less red than the sky above them has, which turns white walls green.</summary>
        /// <param name="share">The slider, from 0 to 1. The color is right from the middle on.</param>
        public static float Red(float share, float red, float green, float skyRed, float skyGreen)
        {
            float even = skyGreen <= 0f ? 0f : green * skyRed / skyGreen;
            return red + Math.Max(0f, even - red) * Math.Min(1f, 2f * Math.Max(0f, share));
        }
    }
}
