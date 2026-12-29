namespace CS1Visuals
{
    /// <summary>A LUT that comes with the mod. luts/make.py builds the two files behind each name.</summary>
    public class PackedLut
    {
        public string Name, Help;
        /// <summary>What the settings file and the presets remember.</summary>
        public string Key { get { return LutPack.Key(Name); } }
    }

    public static class LutPack
    {
        /// <summary>In the order of the panel, three in a row.</summary>
        public static readonly PackedLut[] All =
        {
            New("Real", "Neutral greys, true colors and clear contrast."),
            New("Real Soft", "Like Real, with less contrast and lighter shadows."),
            New("Real Deep", "Like Real, with darker shadows and a deeper sky."),
            New("Film", "Calm greens, a little warmth in the light and a little blue in the dark."),
            New("Film Warm", "Like Film, with the yellow light of late summer."),
            New("Film Cool", "Like Film, with cooler and quieter colors."),
            New("Vivid", "Strong colors, but greys stay neutral."),
            New("Postcard", "A faded print, with pale shadows and muted colors."),
            New("Nordic", "Cool, quiet colors in crisp light."),
            New("Meadow", "Fresh green grass and trees."),
            New("Riviera", "Bright sun and a turquoise sky."),
            New("Desert", "Dry grass and warm, dusty light."),
        };

        public static string Key(string name) { return "CS1_Visuals." + name; }

        private static PackedLut New(string name, string help) { return new PackedLut { Name = name, Help = help }; }
    }
}
