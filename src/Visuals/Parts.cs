using System;

namespace CS1Visuals
{
    /// <summary>What the ground is made of. Each can come from another map theme.</summary>
    public enum Part { Grass, Earth, Gravel, Paving, Roads, Rock, Sand, Ore, Oil, Fertile, Forest, Water }

    /// <summary>The names of the parts, and the sources that are not a theme of the player.</summary>
    public static class Parts
    {
        /// <summary>The ground that comes with this mod, in assets/Ground.</summary>
        public const string Recommended = "recommended";
        /// <summary>Ground that this mod paints itself.</summary>
        public const string Natural = "natural";
        /// <summary>What the map or its own theme brings.</summary>
        public const string Map = "map";
        /// <summary>Nothing chosen: the recommended ground on the game's own maps, and no change where somebody has already chosen a theme.</summary>
        public const string Automatic = "";

        public static readonly Part[] All = (Part[])Enum.GetValues(typeof(Part));

        /// <summary>False where our own paint has nothing to offer, so natural means the map's own.</summary>
        public static bool HasNatural(Part p) { return p != Part.Water && p != Part.Ore && p != Part.Oil; }

        /// <summary>Whether a part is no texture but only a color on the grass.</summary>
        public static bool IsColor(Part p) { return p == Part.Fertile || p == Part.Forest; }

        /// <summary>Whether the grass shows through a part.</summary>
        public static bool IsInGrass(Part p) { return p == Part.Ore || p == Part.Oil || IsColor(p); }
    }
}
