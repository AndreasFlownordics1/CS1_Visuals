namespace CS1Visuals
{
    /// <summary>How large the pictures with distant trees should be. No Unity types.</summary>
    public static class Tiles
    {
        /// <summary>Below this many pixels for one tree, leaves start to go missing.</summary>
        private const int Enough = 160;

        /// <summary>The game places all kinds of trees in one square picture, this many beside each other.</summary>
        public static int PerRow(int kinds)
        {
            int n = 1;
            while (n * n < kinds) n++;
            return n;
        }

        /// <summary>Width of the picture for this many kinds of trees. The memory is that of the graphics card in MB.</summary>
        public static int Size(int kinds, string quality, int memory)
        {
            int most = quality == "Light" || memory < 3000 ? 1024 : quality == "Balanced" || memory < 6000 ? 2048 : 4096, size = 1024;
            while (size < most && size / PerRow(kinds) < Enough) size *= 2;
            return size;
        }
    }
}
