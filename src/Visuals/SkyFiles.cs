using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Xml;

namespace CS1Visuals
{
    /// <summary>How the sky is laid out in a file: six sides in the shape of a cross, all around, all around above the horizon, or one file for each side.</summary>
    public enum SkyLayout { Cross, Around, Above, Sides }

    /// <summary>A picture of a whole sky, or of clouds alone, among the player's files. Never changed.</summary>
    public class SkyFile
    {
        /// <summary>What the settings file remembers.</summary>
        public string Key;
        public string Name;
        /// <summary>One file, or six: to the right, to the left, up, down, ahead and behind.</summary>
        public string[] Files;
        /// <summary>True for white clouds on black. The game's own sky shows between them.</summary>
        public bool Clouds;
        /// <summary>True when it was made for the night.</summary>
        public bool Night;
    }

    /// <summary>
    /// Finds pictures of skies: packs made for Cubemap Replacer, clouds made for AD Cloud Replacer, and the player's own. Packs work without the
    /// mods they were made for, and also when they are turned off. Knows nothing about Unity or the game.
    /// </summary>
    public static class SkyFiles
    {
        private const string Pack = "CubemapReplacements.xml", CloudPack = "ADClouds", Mine = "Mine";
        /// <summary>The folder for clouds among the player's own pictures.</summary>
        public const string CloudFolder = "Clouds";
        private static readonly string[] Sides = { "posx", "negx", "posy", "negy", "posz", "negz" };

        /// <summary>All of them, each kind sorted by name.</summary>
        /// <param name="packs">Folders that hold one folder for each mod.</param>
        /// <param name="own">The folder with the player's own pictures.</param>
        public static List<SkyFile> Find(string[] packs, string own, Action<string> log)
        {
            List<SkyFile> all = new List<SkyFile>();
            foreach (string root in packs)
                foreach (string folder in Folders(root)) ReadPack(folder, all, log);
            ReadOwn(own, all);
            all.Sort(delegate(SkyFile a, SkyFile b)
            {
                int kind = a.Clouds.CompareTo(b.Clouds), name = kind != 0 ? kind : string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
                return name != 0 ? name : string.CompareOrdinal(a.Key, b.Key);
            });
            return all;
        }

        /// <summary>Whether two searches have found the same.</summary>
        public static bool Same(List<SkyFile> a, List<SkyFile> b)
        {
            if (a.Count != b.Count) return false;
            for (int i = 0; i < a.Count; i++) if (a[i].Key != b[i].Key || a[i].Name != b[i].Name || a[i].Night != b[i].Night || a[i].Files[0] != b[i].Files[0]) return false;
            return true;
        }

        /// <summary>The one with this key, or null when it is gone. Looks in one pack only.</summary>
        public static SkyFile Get(string key, string[] packs, string own, Action<string> log)
        {
            List<SkyFile> all = new List<SkyFile>();
            int slash = key.IndexOf('/');
            if (slash <= 0) return null;
            string name = key.Substring(0, slash);
            if (name == Mine) ReadOwn(own, all);
            else if (name.IndexOfAny(Path.GetInvalidFileNameChars()) < 0 && name.Trim('.').Length > 0)
                foreach (string root in packs) if (!string.IsNullOrEmpty(root)) ReadPack(Path.Combine(root, name), all, log);
            return all.Find(delegate(SkyFile f) { return f.Key == key; });
        }

        /// <summary>What to call one whose file is gone.</summary>
        public static string NameOf(string key)
        {
            string name = key.Substring(key.LastIndexOf('/') + 1);
            return key.StartsWith(Mine + "/") ? Readable(name) : name.Replace('_', ' ');
        }

        /// <summary>The path of a file in the form Unity reads files with. Every sign that means something else there is written as a number.</summary>
        public static string Address(string file)
        {
            StringBuilder s = new StringBuilder();
            file = file.Replace('\\', '/');
            // Two slashes at the start are another PC in the network.
            s.Append(file.StartsWith("//") ? "file:" : file.StartsWith("/") ? "file://" : "file:///");
            foreach (byte b in Encoding.UTF8.GetBytes(file))
            {
                char c = (char)b;
                if (c < 128 && char.IsLetterOrDigit(c) || "/:.-_~".IndexOf(c) >= 0) s.Append(c); else s.Append('%').Append(b.ToString("X2"));
            }
            return s.ToString();
        }

        /// <summary>How the sky lies in a file of this size, or null when it is no picture of a sky.</summary>
        public static SkyLayout? LayoutOf(int wide, int high, int files)
        {
            if (wide < 4 || high < 4) return null;
            float shape = (float)wide / high;
            if (files == Sides.Length) return Like(shape, 1f) ? SkyLayout.Sides : (SkyLayout?)null;
            return Like(shape, 4f / 3f) ? SkyLayout.Cross : Like(shape, 2f) ? SkyLayout.Around : Like(shape, 4f) ? SkyLayout.Above : (SkyLayout?)null;
        }

        private static bool Like(float a, float b) { return Math.Abs(a / b - 1f) < 0.01f; }

        /// <summary>How many pixels wide each side of the sky has to be to keep what is in the file. Unity wants a power of two.</summary>
        public static int SideOf(SkyLayout layout, int wide, int limit)
        {
            float has = 0.9f * (layout == SkyLayout.Sides ? wide : wide / 4f);
            int side = 128;
            while (side < has && 2 * side <= limit) side *= 2;
            return side;
        }

        private static string[] Folders(string root)
        {
            try { return string.IsNullOrEmpty(root) || !Directory.Exists(root) ? new string[0] : Directory.GetDirectories(root); }
            catch (Exception) { return new string[0]; }
        }

        private static void ReadPack(string folder, List<SkyFile> all, Action<string> log)
        {
            string list = Path.Combine(folder, Pack), clouds = Path.Combine(folder, CloudPack);
            // One broken pack is no reason to lose the others.
            try
            {
                if (File.Exists(list)) ReadList(list, folder, all, log);
                if (Directory.Exists(clouds)) ReadFolder(clouds, Path.GetFileName(folder) + "/" + CloudFolder + "/", true, all);
            }
            catch (Exception e) { log("The sky pictures in " + folder + " cannot be read. " + e.Message); }
        }

        private static void ReadList(string list, string folder, List<SkyFile> all, Action<string> log)
        {
            using (XmlReader x = XmlReader.Create(list))
                while (x.Read())
                {
                    if (x.NodeType != XmlNodeType.Element || x.Name != "CubemapReplacement") continue;
                    string start = x.GetAttribute("file_prefix") ?? "", code = x.GetAttribute("code"), name = x.GetAttribute("description");
                    if (string.IsNullOrEmpty(code)) code = start;
                    // The list comes from other people, so it may lead to files in its own folder only, and never to another PC.
                    if (Path.IsPathRooted(start) || start.Contains("../") || start.Contains("..\\")) { log("A sky picture in " + folder + " is not in its own folder: " + start); continue; }
                    string[] files = Array.ConvertAll<string, string>(Yes(x, "is_split_format") ? Sides : new string[] { "cubemap" }, delegate(string side) { return Path.Combine(folder, start + side + ".png"); });
                    string gone = Array.Find(files, delegate(string f) { return !File.Exists(f); });
                    if (gone != null) { log("A sky picture is missing: " + gone); continue; }
                    name = string.IsNullOrEmpty(name) ? Readable(code) : name.Trim();
                    // Pictures of space with stars were for the night too. Some packs call all their pictures day, so the name counts as well.
                    bool night = Yes(x, "is_night") || Yes(x, "is_outer_space") || x.GetAttribute("time_period") == "night" || IsNight(name);
                    Add(all, new SkyFile { Key = Path.GetFileName(folder) + "/" + code, Name = name, Files = files, Night = night });
                }
        }

        private static bool Yes(XmlReader x, string name) { return string.Equals(x.GetAttribute(name), "true", StringComparison.OrdinalIgnoreCase); }

        private static void ReadOwn(string own, List<SkyFile> all)
        {
            try
            {
                if (string.IsNullOrEmpty(own) || !Directory.Exists(own)) return;
                ReadFolder(own, Mine + "/", false, all);
                string clouds = Path.Combine(own, CloudFolder);
                if (Directory.Exists(clouds)) ReadFolder(clouds, Mine + "/" + CloudFolder + "/", true, all);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        private static void ReadFolder(string folder, string key, bool clouds, List<SkyFile> all)
        {
            foreach (string f in Directory.GetFiles(folder))
            {
                string kind = Path.GetExtension(f).ToLowerInvariant();
                if (kind != ".png" && kind != ".jpg" && kind != ".jpeg") continue;
                string name = Path.GetFileNameWithoutExtension(f);
                Add(all, new SkyFile { Key = key + name, Name = Readable(name), Files = new string[] { f }, Clouds = clouds, Night = IsNight(name) });
            }
        }

        private static bool IsNight(string name)
        {
            int at = name.IndexOf("night", StringComparison.OrdinalIgnoreCase);
            return at >= 0 && (at == 0 || char.ToLowerInvariant(name[at - 1]) != 'k');
        }

        private static void Add(List<SkyFile> all, SkyFile f) { if (!all.Exists(delegate(SkyFile o) { return o.Key == f.Key; })) all.Add(f); }

        private static string Readable(string name)
        {
            name = name.Replace('_', ' ').Trim();
            return name.Length == 0 ? "Sky" : char.ToUpperInvariant(name[0]) + name.Substring(1);
        }
    }

    /// <summary>What a picture of a sky is like, found out by looking at it.</summary>
    public class SkyMeasure
    {
        /// <summary>The average light in it, how much of it clouds cover, and how evenly it shines, which is how far they hide the sun.</summary>
        public float Mean, Cover, Even;
        /// <summary>The compass direction of its brightest place, in radians from ahead to the right.</summary>
        public float Brightest;

        /// <param name="light">Red, green and blue in linear light. The rows go up from the horizon and all pixels are equal parts of the sky.</param>
        public static SkyMeasure Of(float[] light, int wide, int high, bool clouds)
        {
            int count = wide * high;
            float[] all = new float[count];
            double sum = 0, cover = 0;
            for (int i = 0; i < count; i++)
            {
                float r = light[3 * i], g = light[3 * i + 1], b = light[3 * i + 2];
                all[i] = clouds ? Gamma(g) : Opened(Bright(r, g, b));
                sum += all[i];
                cover += clouds ? Math.Min(1f, 1.15f * all[i]) : Covered(r, b);
            }
            float[] sorted = (float[])all.Clone();
            Array.Sort(sorted);
            float mean = Math.Max((float)(sum / count), 1e-4f), low = sorted[count * 6 / 10], peak = 0f;
            const int few = 20;
            for (int i = count - few; i < count; i++) peak += sorted[i] / few;
            double right = 0, ahead = 0;
            for (int i = 0; i < count; i++)
            {
                double weight = Math.Pow(Math.Max(all[i] - low, 0f), 3), around = (i % wide + 0.5) / wide * 2 * Math.PI, up = (i / wide + 0.5) / high;
                weight *= Math.Sqrt(1 - up * up);
                right += weight * Math.Sin(around);
                ahead += weight * Math.Cos(around);
            }
            SkyMeasure m = new SkyMeasure { Mean = mean, Cover = (float)(cover / count), Brightest = (float)Math.Atan2(right, ahead) };
            // The sun is much brighter than the rest of the sky, also when it is only a bright place behind thin clouds.
            m.Even = clouds ? 0f : (1f - Smooth((peak / mean - 3f) / 6f)) * Math.Min(1f, 1.5f * m.Cover);
            return m;
        }

        // These follow shaders/Air.cginc.

        public static float Bright(float r, float g, float b) { return 0.2126f * r + 0.7152f * g + 0.0722f * b; }
        public static float Linear(float c) { return c <= 0.04045f ? c / 12.92f : (float)Math.Pow((c + 0.055f) / 1.055f, 2.4); }
        public static float Gamma(float c) { return c <= 0.0031308f ? c * 12.92f : 1.055f * (float)Math.Pow(c, 1 / 2.4) - 0.055f; }

        /// <summary>The light that comes out of the game's tone mapping as this brightness.</summary>
        public static float Opened(float c) { c = Math.Min(c, 1f); return c * (0.9f + 1.5f * c) / (1f - 0.6f * c); }
        /// <summary>The other way around.</summary>
        public static float Closed(float light) { float b = 0.9f + 0.6f * light; return Math.Min(1f, ((float)Math.Sqrt(b * b + 6f * light) - b) / 3f); }

        /// <summary>0 where the sky is clear and blue, 1 where there are clouds.</summary>
        public static float Covered(float r, float b) { return 1f - Smooth(((b - r) / Math.Max(b, 1e-4f) - 0.15f) / 0.6f); }

        private static float Smooth(float x) { x = Math.Max(0f, Math.Min(1f, x)); return x * x * (3f - 2f * x); }
    }

    /// <summary>A small copy of a sky picture in memory, from which its card in the panel is drawn. Runs beside the game.</summary>
    public class SkySample
    {
        private readonly SkyLayout _layout;
        private readonly byte[] _pixels;
        private readonly int _wide, _high;

        /// <param name="pixels">Red, green and blue, row by row from the bottom. For six files one below the other, in their order.</param>
        /// <param name="high">Rows of one file.</param>
        public SkySample(SkyLayout layout, byte[] pixels, int wide, int high) { _layout = layout; _pixels = pixels; _wide = wide; _high = high; }

        /// <summary>The color in a direction. Below the horizon it is the sky upside down.</summary>
        /// <param name="to">Three numbers from 0 to 1, as the file has them.</param>
        public void Look(float x, float y, float z, float[] to)
        {
            y = Math.Abs(y);
            float ax = Math.Abs(x), az = Math.Abs(z), u, v;
            if (_layout == SkyLayout.Around || _layout == SkyLayout.Above)
            {
                float length = (float)Math.Sqrt(x * x + y * y + z * z), up = (float)(Math.Asin(Math.Min(1f, y / length)) / Math.PI);
                u = (float)(Math.Atan2(x, z) / (2 * Math.PI)) + 0.5f;
                Read(u * _wide - 0.5f, (_layout == SkyLayout.Above ? 2f * up : up + 0.5f) * _high - 0.5f, 0, _wide, 0, _high, true, to);
                return;
            }
            // The side it lies on, and where on it to the right and up.
            int side;
            if (y > ax && y > az) { side = 2; u = x / y; v = -z / y; }
            else if (ax > az) { side = x > 0f ? 0 : 1; u = (x > 0f ? -z : z) / ax; v = y / ax; }
            else { side = z > 0f ? 4 : 5; u = (z > 0f ? x : -x) / Math.Max(az, 1e-6f); v = y / Math.Max(az, 1e-6f); }
            if (_layout == SkyLayout.Sides) { Read((u + 1f) / 2f * _wide - 0.5f, (side + (v + 1f) / 2f) * _high - 0.5f, 0, _wide, side * _high, _high, false, to); return; }
            int column = side == 0 ? 2 : side == 1 ? 0 : side == 5 ? 3 : 1, row = side == 2 ? 2 : 1, q = _wide / 4;
            Read(column * q + (u + 1f) / 2f * q - 0.5f, row * q + (v + 1f) / 2f * q - 0.5f, column * q, q, row * q, q, false, to);
        }

        /// <summary>Between the four pixels around a place, which all lie inside one part of the file.</summary>
        private void Read(float x, float y, int left, int wide, int bottom, int high, bool around, float[] to)
        {
            int x0 = (int)Math.Floor(x), y0 = (int)Math.Floor(y);
            float fx = x - x0, fy = y - y0;
            for (int c = 0; c < 3; c++) to[c] = 0f;
            for (int i = 0; i < 4; i++)
            {
                int px = x0 + i % 2, py = Math.Max(bottom, Math.Min(bottom + high - 1, y0 + i / 2));
                px = around ? (px % wide + wide) % wide : Math.Max(left, Math.Min(left + wide - 1, px));
                float share = (i % 2 == 0 ? 1f - fx : fx) * (i / 2 == 0 ? 1f - fy : fy) / 255f;
                int at = (py * _wide + px) * 3;
                for (int c = 0; c < 3; c++) to[c] += share * _pixels[at + c];
            }
        }

        public SkyMeasure Measure(bool clouds)
        {
            const int wide = 128, high = 32;
            float[] light = new float[3 * wide * high], c = new float[3];
            for (int i = 0; i < wide * high; i++)
            {
                double around = (i % wide + 0.5) / wide * 2 * Math.PI, up = (i / wide + 0.5) / high, side = Math.Sqrt(1 - up * up);
                Look((float)(side * Math.Sin(around)), (float)up, (float)(side * Math.Cos(around)), c);
                for (int k = 0; k < 3; k++) light[3 * i + k] = SkyMeasure.Linear(c[k]);
            }
            return SkyMeasure.Of(light, wide, high, clouds);
        }

        /// <summary>Its card: the sky above the horizon with the brightest place on the left, about as bright as in the game.</summary>
        /// <param name="to">Red, green and blue, row by row from the bottom.</param>
        public void Draw(bool clouds, byte[] to, int wide, int high)
        {
            const float across = 1.9f, from = -0.02f, tall = 0.87f;
            SkyMeasure m = Measure(clouds);
            float[] c = new float[3];
            // Pictures of the night stay dark.
            float brighter = m.Mean < 0.01f ? 1.5f : (float)Math.Pow(0.45f / m.Mean, 0.6);
            for (int i = 0; i < wide * high; i++)
            {
                double around = m.Brightest + 0.45 + ((i % wide + 0.5) / wide - 0.5) * across, up = Math.Max(0.0, from + (i / wide + 0.5) / high * tall), side = Math.Cos(up);
                Look((float)(side * Math.Sin(around)), (float)Math.Sin(up), (float)(side * Math.Cos(around)), c);
                float share = (float)(up / tall);
                for (int k = 0; k < 3; k++)
                {
                    float shown;
                    if (clouds)
                    {
                        // White clouds in front of a blue sky.
                        float v = c[1], hides = Math.Min(1f, (float)Math.Pow(1.15f * v, 0.9)) * Math.Min(1f, 12f * (float)up);
                        shown = Low[k] + (High[k] - Low[k]) * share;
                        shown += (0.6f + 0.35f * v - shown) * hides;
                    }
                    else shown = c[k];
                    to[3 * i + k] = (byte)(255f * Math.Max(0f, Math.Min(1f, shown)) + 0.5f);
                }
                if (!clouds) Brighten(to, 3 * i, brighter);
            }
        }

        private static readonly float[] Low = { 0.5f, 0.66f, 0.78f }, High = { 0.2f, 0.38f, 0.6f };

        private static void Brighten(byte[] to, int at, float by)
        {
            float r = SkyMeasure.Linear(to[at] / 255f), g = SkyMeasure.Linear(to[at + 1] / 255f), b = SkyMeasure.Linear(to[at + 2] / 255f), l = Math.Max(SkyMeasure.Bright(r, g, b), 1e-5f);
            float factor = SkyMeasure.Closed(by * SkyMeasure.Opened(l)) / l;
            to[at] = Byte(r * factor); to[at + 1] = Byte(g * factor); to[at + 2] = Byte(b * factor);
        }

        private static byte Byte(float light) { return (byte)(255f * SkyMeasure.Gamma(Math.Min(1f, light)) + 0.5f); }
    }
}
