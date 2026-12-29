using System;

namespace CS1Visuals
{
    /// <summary>
    /// Places the four shadow maps where the city is. The game always spends the first one on the first 6 % of the shadow
    /// range, which from the air is empty space between the camera and the ground. No Unity types.
    /// </summary>
    public static class Cascades
    {
        private const double Step = 1.25;

        /// <summary>Distance to the closest ground in view, for flat ground.</summary>
        public static float Nearest(float height, float pitch, float fieldOfView)
        {
            double down = Math.Max(1.0, Math.Min(90.0, pitch + fieldOfView * 0.5));
            return (float)(Math.Max(height, 1f) / Math.Sin(down * Math.PI / 180.0));
        }

        /// <summary>
        /// The share of the range for the first map, as a step number. It only moves when the view has really changed,
        /// because every move makes shadow edges shift slightly.
        /// </summary>
        public static int FirstStep(float nearest, float range, int last)
        {
            double share = Math.Max(0.04, Math.Min(0.4, nearest * 1.4 / Math.Max(range, 1f)));
            double exact = Math.Log(share) / Math.Log(Step);
            return Math.Abs(exact - last) < 0.75 ? last : (int)Math.Round(exact);
        }

        /// <summary>Where map 0, 1 or 2 ends, as a share of the range. The maps after the first grow evenly.</summary>
        public static float End(int firstStep, int map) { return (float)Math.Pow(Step, firstStep * (3 - map) / 3.0); }
    }
}
