using System;

namespace CS1Visuals
{
    /// <summary>
    /// How far away shadows are drawn. This mod decides it, so it starts from the game's own numbers and not from the camera's fields, which
    /// camera mods such as ACME change. Those fields are left alone, only the result is replaced. No Unity types.
    /// </summary>
    public class ShadowDistance
    {
        // As in the game's own city scene. Camera mods also let the camera go farther, which would pull the shadows closer.
        private const float Near = 400f, Far = 6000f, FarthestCamera = 4000f;
        private float _asked, _given = -1f;

        /// <summary>What the game would use without other mods.</summary>
        /// <param name="away">From the camera to the point it looks at.</param>
        /// <param name="option">The choice in the game's graphics options, from 0 to 3.</param>
        public static float Own(float away, int option)
        {
            float times = option == 0 ? 0.7f : option == 2 ? 2f : option == 3 ? 4f : 1f;
            return times * (Near + (Far - Near) * Math.Max(0f, Math.Min(1f, away / FarthestCamera * 5f / 6f)));
        }

        /// <param name="now">The distance in use. Anything but the one given last time is a new wish from the camera.</param>
        /// <param name="own">The game's own distance, or a negative number when another mod moves the camera and only its wish is known.</param>
        /// <returns>The distance to use for this picture.</returns>
        public float Next(float now, float own, float share)
        {
            // A camera that stands still for another mod writes nothing, and then the same number comes back.
            if (now != _given) _asked = now;
            _given = (own < 0f ? _asked : own) * share;
            return _given;
        }

        /// <summary>The distance without this mod.</summary>
        public float Back(float now) { return now == _given ? _asked : now; }
    }
}
