using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Xml;

namespace CS1Visuals
{
    /// <summary>
    /// Finished mixes of map themes, made with Theme Mixer 2 and shared on the Workshop. Each is a short list that says for every texture and color
    /// which theme it comes from. Here such a mix becomes a theme like any other. The mod it was made with does not have to be there. Only its
    /// ground, roads and water are read, because light, air and weather are what the presets are for.
    /// </summary>
    public static class Mixes
    {
        /// <summary>What such a file is called, and the one where Theme Mixer keeps the mix the player had last.</summary>
        public const string FileName = "ThemeMix.xml", LastMix = "ThemeMixerSettings.xml";
        private const string LastMixPart = "LocalMix";

        /// <summary>What a mix calls something, what a theme calls it, and what a theme calls the number for how often it is laid out.</summary>
        private static readonly string[][] Fields =
        {
            new string[] { "GrassDiffuseTexture", "grassDiffuseAsset", "grassTiling" }, new string[] { "RuinedDiffuseTexture", "ruinedDiffuseAsset", "ruinedTiling" },
            new string[] { "PavementDiffuseTexture", "pavementDiffuseAsset", "pavementTiling" }, new string[] { "GravelDiffuseTexture", "gravelDiffuseAsset", "gravelTiling" },
            new string[] { "CliffDiffuseTexture", "cliffDiffuseAsset", "cliffDiffuseTiling" }, new string[] { "SandDiffuseTexture", "sandDiffuseAsset", "sandDiffuseTiling" },
            new string[] { "OilDiffuseTexture", "oilDiffuseAsset", "oilTiling" }, new string[] { "OreDiffuseTexture", "oreDiffuseAsset", "oreTiling" },
            new string[] { "CliffSandNormalTexture", "cliffSandNormalAsset", "cliffSandNormalTiling" },
            new string[] { "GrassPollutionColorOffset", "grassPollutionColorOffset", null }, new string[] { "GrassFieldColorOffset", "grassFieldColorOffset", null },
            new string[] { "GrassFertilityColorOffset", "grassFertilityColorOffset", null }, new string[] { "GrassForestColorOffset", "grassForestColorOffset", null },
            new string[] { "WaterFoam", "waterFoamAsset", null }, new string[] { "WaterNormal", "waterNormalAsset", null },
            new string[] { "WaterClean", "waterClean", null }, new string[] { "WaterDirty", "waterDirty", null }, new string[] { "WaterUnder", "waterUnder", null },
            new string[] { "UpwardRoadDiffuse", "upwardRoadDiffuse", null }, new string[] { "DownwardRoadDiffuse", "downwardRoadDiffuse", null },
            new string[] { "BuildingFloorDiffuse", "buildingFloorDiffuse", null }, new string[] { "BuildingBaseDiffuse", "buildingBaseDiffuse", null },
            new string[] { "BuildingBaseNormal", "buildingBaseNormal", null }
        };

        /// <summary>Whether a key stands for a mix and not for a theme.</summary>
        public static bool IsMix(string key) { return key.EndsWith(".xml", StringComparison.OrdinalIgnoreCase); }

        /// <summary>Reads a mix. Returns null when the file holds none.</summary>
        /// <param name="find">Gives the theme a mix calls by this name, or null when the player does not have it.</param>
        public static Theme Read(string file, string key, Func<string, Theme> find)
        {
            // It comes from other people, so it must not lead to other files or grow while it is read. These settings refuse both.
            XmlDocument x = new XmlDocument { XmlResolver = null };
            using (FileStream f = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            using (XmlReader r = XmlReader.Create(f, new XmlReaderSettings { XmlResolver = null })) x.Load(r);
            XmlElement mix = x.DocumentElement;
            bool last = mix.Name != "ThemeMix";
            if (last) mix = mix[LastMixPart];
            if (mix == null) return null;

            Theme t = new Theme { Key = key, Mixed = true, Id = TextOf(mix["ID"]), Name = TextOf(mix["Name"]) ?? "", Lut = TextOf(mix["Lut"]), Missing = new List<string>() };
            Dictionary<string, Theme> known = new Dictionary<string, Theme>();
            int found = 0;
            foreach (XmlNode group in mix.ChildNodes)
                foreach (XmlNode part in group.ChildNodes)
                {
                    string[] field = Array.Find(Fields, delegate(string[] f) { return f[0] == part.Name; });
                    if (field == null) continue;
                    string id = TextOf(part["ThemeID"]);
                    Theme from = null;
                    if (!string.IsNullOrEmpty(id) && !known.TryGetValue(id, out from)) known[id] = from = find(id);
                    if (from != null)
                    {
                        t.Take(from, field[1]);
                        if (field[2] != null) t.Take(from, field[2]);
                        found++;
                    }
                    else if (!string.IsNullOrEmpty(id) && !IsGameTheme(id) && !t.Missing.Contains(id)) t.Missing.Add(id);
                    // What the maker of the mix has set wins over what the theme says.
                    float[] own = Numbers(field[2] != null ? part["Float"] : part["Vector3"] ?? part["Color"]);
                    if (own != null) { t.Set(field[2] ?? field[1], own); found++; }
                }
            return found == 0 && t.Missing.Count == 0 ? null : t;
        }

        /// <summary>The name of a theme without the number of its place on the Workshop.</summary>
        public static string NameOf(string id) { return id.Substring(id.IndexOf('.') + 1).Replace('_', ' ').Trim(); }

        /// <summary>Theme Mixer has copies of the game's own themes. Without it the map's own ground takes their place, and there is nothing to subscribe to.</summary>
        public static bool IsGameTheme(string id)
        {
            string name = id.Substring(id.IndexOf('.') + 1);
            return name.StartsWith("CO-", StringComparison.Ordinal) && name.EndsWith("-Theme", StringComparison.Ordinal);
        }

        private static string TextOf(XmlNode n) { return n == null ? null : n.InnerText; }

        private static float[] Numbers(XmlNode n)
        {
            if (n == null) return null;
            if (n.Name == "Float") return new float[] { Number(n) };
            List<float> all = new List<float>();
            foreach (string part in n.Name == "Color" ? new string[] { "r", "g", "b", "a" } : new string[] { "x", "y", "z" }) all.Add(n[part] == null ? part == "a" ? 1f : 0f : Number(n[part]));
            return all.ToArray();
        }

        private static float Number(XmlNode n) { return float.Parse(n.InnerText, NumberStyles.Float, CultureInfo.InvariantCulture); }
    }
}
