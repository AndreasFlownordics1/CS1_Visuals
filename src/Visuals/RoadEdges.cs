using System;

namespace CS1Visuals
{
    /// <summary>
    /// The two bytes in the terrain map that roads read as the slope of the land. 127 is flat.
    /// Pulling them toward 127 hides the black edges where two roads lie close at different heights.
    /// </summary>
    public static class RoadEdges
    {
        public const int Flat = 127;
        public const int Most = 128;
        /// <summary>The land is 9 by 9 patches with this many cells each way, and the map of a patch reaches this many cells into its neighbors.</summary>
        private const int Cells = 120, Rim = 4;

        /// <summary>
        /// Strength 0 leaves the byte as it is. Strength 100 is the usual choice: only a mild slope remains.
        /// Strength 128 makes every road see flat land.
        /// </summary>
        public static byte Clamp(byte value, int strength)
        {
            int least = Least(strength), greatest = Greatest(strength);
            return (byte)(value < least ? least : value > greatest ? greatest : value);
        }

        /// <summary>The lowest byte that is left.</summary>
        public static int Least(int strength) { return strength >= Most ? Flat : Math.Max(0, strength); }

        /// <summary>The highest byte that is left.</summary>
        public static int Greatest(int strength) { return strength >= Most ? Flat : 255 - Math.Max(0, strength); }

        public static int Hold(int strength)
        {
            if (strength < 0) return 0;
            if (strength > Most) return Most;
            return strength;
        }

        /// <summary>
        /// Whether a change of the land reaches the map of a patch. The game asks the same before it writes to one.
        /// While nothing has changed its area is inside out, from 10000 to -10000, and reaches none.
        /// </summary>
        public static bool Reaches(int minX, int minZ, int maxX, int maxZ, int patchX, int patchZ)
        {
            return minX - Rim <= Cells * (patchX + 1) && maxX >= Cells * patchX - Rim
                && minZ - Rim <= Cells * (patchZ + 1) && maxZ >= Cells * patchZ - Rim;
        }
    }
}
