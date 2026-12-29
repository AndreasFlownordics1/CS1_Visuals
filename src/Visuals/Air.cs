using System;

namespace CS1Visuals
{
    /// <summary>How thick the air is and how much clouds hide the sun. No Unity types, so it can be tested outside the game.</summary>
    public static class Air
    {
        /// <summary>The average of the game's own haze texture. An amount hides 1 - e^-amount of what is 1,800 m away.</summary>
        public const float Game = 0.308f;

        /// <param name="haze">The slider, from -1 to 1.</param>
        /// <param name="fog">The slider for our own fog, from 0 for none to 1.</param>
        /// <param name="rain">How hard our own rain falls, from 0 to 1.</param>
        public static float Amount(float haze, float fog, float rain)
        {
            float more = Math.Max(0f, haze), less = Math.Min(0f, haze);
            return (Game + 2f * (float)Math.Pow(more, 1.6)) * (1f + less) + OfFog(fog) + 1.4f * rain * (1f + 0.5f * less);
        }

        /// <summary>What our own fog adds. Every step of its slider hides equally more of what is 600 m away.</summary>
        private static float OfFog(float fog) { return -3f * (float)Math.Log(1f - 0.964f * fog); }

        /// <summary>How much of the sky our own rain or fog hides, from 0 to 1. It turns grey long before the city is gone.</summary>
        public static float Veil(float share) { return 1f - (1f - share) * (1f - share); }

        /// <summary>Thick haze has to set in slowly, or its start shows as a line across the ground. This is a share of the map's own speed.</summary>
        public static float Onset(float amount) { return 1f / (1f + Math.Min(2.5f, 3f * Math.Max(0f, amount - Game))); }

        /// <summary>How high above the horizon haze reaches into the sky. Fog has no top, so all of the sky gets its color.</summary>
        /// <param name="fog">From 0 to 1.</param>
        public static float Top(float haze, float fog) { return 1f / ((1f - fog) / haze + fog / 1e6f); }

        /// <summary>How far haze takes over the color of the smoke over factories, from 0 with the game's own haze and smoke to 1.</summary>
        /// <param name="smoke">How much of a view the smoke hides by itself, from 0 to 1.</param>
        /// <param name="gameSmoke">The same without our changes.</param>
        public static float OverSmoke(float amount, float smoke, float gameSmoke)
        {
            float game = InFront(Game, gameSmoke);
            return game >= 1f ? 0f : Math.Max(0f, (InFront(amount, smoke) - game) / (1f - game));
        }

        /// <summary>
        /// The haze to put in front of smoke from chimneys. The game lays none over it and we only correct what we add, so its own amount
        /// counts as none.
        /// </summary>
        public static float OnPlumes(float amount) { return Math.Max(0f, amount - Game); }

        /// <summary>The share of haze in all that hides a factory 600 m away, with the smoke behind the haze.</summary>
        private static float InFront(float amount, float smoke)
        {
            float haze = 1f - (float)Math.Exp(-amount / 3f), behind = (1f - haze) * smoke;
            return behind <= 0f ? 1f : haze / (haze + behind);
        }

        /// <summary>How much clouds hide the sun, from 0 to 1.</summary>
        /// <param name="share">The slider for grey skies, from 0 to 1.</param>
        /// <param name="fog">How much of the sky fog hides, from 0 to 1.</param>
        public static float Overcast(float share, float rain, float fog) { return share * Math.Max(Veil(rain), 0.9f * fog); }
    }
}
