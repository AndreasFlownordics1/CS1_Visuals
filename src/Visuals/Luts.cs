using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using ColossalFramework;
using ColossalFramework.Importers;
using ColossalFramework.IO;
using ColossalFramework.Packaging;
using ColossalFramework.Plugins;
using UnityEngine;

namespace CS1Visuals
{
    /// <summary>
    /// The color tables (LUTs) the player can choose: those that come with the mod, the game's own, those from the Workshop, and
    /// the PNG files in the game's ColorCorrections folder. The game watches that folder, so a new file shows up without a restart.
    /// </summary>
    public static class Luts
    {
        public class Item
        {
            /// <summary>What the settings file remembers. Empty is the table the game itself uses.</summary>
            public string Key;
            public string Name, Help;
            /// <summary>Set for a LUT that comes with the mod: its path without the file type.</summary>
            public string Packed;
            public Texture3DWrapper Builtin;
            public Package.Asset Asset;
        }

        public static string Folder { get { return Path.Combine(DataLocation.addonsPath, "ColorCorrections"); } }

        /// <summary>The LUTs that come with the mod. One without its file is left out.</summary>
        public static List<Item> Included()
        {
            List<Item> all = new List<Item>();
            foreach (PackedLut l in LutPack.All)
            {
                string path = Path.Combine(Beside("LUTs"), l.Name);
                if (File.Exists(path + ".png")) all.Add(new Item { Key = l.Key, Name = l.Name, Help = l.Help, Packed = path });
            }
            return all;
        }

        /// <summary>Path of a file or folder that is installed next to the mod.</summary>
        public static string Beside(string name)
        {
            PluginManager.PluginInfo plugin = PluginManager.instance.FindPluginInfo(Assembly.GetExecutingAssembly());
            return plugin == null ? name : Path.Combine(plugin.modPath, name);
        }

        /// <summary>All others, with the one the game uses first.</summary>
        public static List<Item> Others()
        {
            List<Item> all = new List<Item>();
            all.Add(new Item { Key = "", Name = Text.GameLut });
            FieldInfo field = typeof(ColorCorrectionManager).GetField("m_BuiltinLUTs", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            Texture3DWrapper[] builtin = field == null ? null : field.GetValue(SingletonResource<ColorCorrectionManager>.instance) as Texture3DWrapper[];
            if (builtin != null)
                foreach (Texture3DWrapper w in builtin)
                    if (w != null) all.Add(new Item { Key = w.name, Name = w.name.StartsWith("LUT") ? w.name.Substring(3) : w.name, Builtin = w });
            foreach (Package.Asset a in PackageManager.FilterAssets(new Package.AssetType[] { UserAssetType.ColorCorrection }))
                if (a != null && a.isEnabled) all.Add(new Item { Key = a.package.packageName + "." + a.name, Name = a.name, Asset = a });
            return all;
        }

        private static Item Find(string key)
        {
            Predicate<Item> same = delegate(Item x) { return x.Key == key; };
            return Included().Find(same) ?? Others().Find(same);
        }

        public static string NameOf(string key)
        {
            Item item = Find(key);
            return item == null ? string.Format(Text.MissingLut, key) : item.Name;
        }

        /// <summary>Returns null and a reason when the table is gone or cannot be used. Destroy the texture when own is true.</summary>
        public static Texture3D Load(string key, out bool own, out string problem)
        {
            own = false;
            problem = null;
            Item item = Find(key);
            if (item == null) { problem = string.Format(Text.MissingLut, key); return null; }
            if (item.Builtin != null) return item.Builtin.texture;
            try
            {
                Texture2D png = item.Packed == null ? null : Read(item.Packed + ".png");
                Texture3D t = png == null ? Texture3DWrapper.Convert(new Image(Data(item.Asset))) : Texture3DWrapper.Convert(png);
                if (png != null) UnityEngine.Object.Destroy(png);
                own = true;
                if (t != null) return t;
            }
            catch (Exception e) { Mod.Log("LUT " + key + " could not be read. " + e); }
            problem = string.Format(Text.BadLut, item.Name);
            return null;
        }

        private static byte[] Data(Package.Asset asset)
        {
            Package.Asset file = asset.Instantiate<ColorCorrectionMetaData>().assetRef;
            file.Cache();
            return file.data;
        }

        /// <summary>Reads a picture that comes with the mod. If that fails the picture is empty and the reason is in the log.</summary>
        public static Texture2D Read(string file)
        {
            Texture2D t = new Texture2D(2, 2, TextureFormat.ARGB32, false);
            t.wrapMode = TextureWrapMode.Clamp;
            try { t.LoadImage(File.ReadAllBytes(file)); }
            catch (Exception e) { Mod.Log(file + " could not be read. " + e); }
            return t;
        }
    }
}
