using System;

namespace CS1Visuals
{
    /// <summary>What the ground is made of. Each can come from another map theme.</summary>
    public enum Part { Grass, Earth, Gravel, Paving, Roads, Rock, Sand, Ore, Oil, Fertile, Forest, Water }

    /// <summary>How large the texture of each part is laid out, as a share of its own size. Roads and water have no such number in the game.</summary>
    public struct Sizes
    {
        public float Grass, Earth, Gravel, Paving, Rock, Sand, Ore, Oil;

        public static Sizes Plain { get { return new Sizes { Grass = 1f, Earth = 1f, Gravel = 1f, Paving = 1f, Rock = 1f, Sand = 1f, Ore = 1f, Oil = 1f }; } }

        public float Of(Part p)
        {
            switch (p)
            {
                case Part.Grass: return Grass;
                case Part.Earth: return Earth;
                case Part.Gravel: return Gravel;
                case Part.Paving: return Paving;
                case Part.Rock: return Rock;
                case Part.Sand: return Sand;
                case Part.Ore: return Ore;
                case Part.Oil: return Oil;
                default: return 1f;
            }
        }
    }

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
