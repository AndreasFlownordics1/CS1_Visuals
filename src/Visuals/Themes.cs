using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace CS1Visuals
{
    /// <summary>
    /// How the pixels of a texture are packed, in blocks of 4 by 4. DXT1 has no alpha and DXT5 has. BC7 has alpha too and far more steps
    /// between dark colors, but needs a graphics card for Direct3D 11.
    /// </summary>
    public enum Packing { DXT1, DXT5, BC7 }

    /// <summary>A texture in a file: where it lies, how large it is and how it is packed.</summary>
    public class ThemeTexture
    {
        public string File;
        /// <summary>Where the largest copy begins.</summary>
        public long Start;
        public int Width, Height, Levels;
        public Packing Packing;
        /// <summary>True for directions, false for colors.</summary>
        public bool Linear;
        /// <summary>True when it was laid out for this mod: it has its large patches, and nothing in it repeats nearby. So it is shown as it is.</summary>
        public bool Finished;

        /// <summary>True when every smaller copy down to a single pixel is there.</summary>
        public bool Complete { get { return Levels > 0 && Math.Max(Width, Height) >> (Levels - 1) == 1; } }

        public int Wide(int level) { return Math.Max(1, Width >> level); }
        public int High(int level) { return Math.Max(1, Height >> level); }

        /// <summary>The size of one copy in the file.</summary>
        public int Bytes(int level) { return Block * ((Wide(level) + 3) / 4) * ((High(level) + 3) / 4); }

        /// <summary>The size of a block of 4 by 4 pixels.</summary>
        public int Block { get { return Packing == Packing.DXT1 ? 8 : 16; } }

        /// <summary>The size of this copy and all smaller ones.</summary>
        public int BytesFrom(int level)
        {
            int sum = 0;
            for (int i = level; i < Levels; i++) sum += Bytes(i);
            return sum;
        }

        public long Offset(int level)
        {
            long at = Start;
            for (int i = 0; i < level; i++) at += Bytes(i);
            return at;
        }

        /// <summary>The largest copy that is no wider than this, or the smallest there is.</summary>
        public int LevelFor(int width)
        {
            int level = 0;
            while (level < Levels - 1 && Math.Max(Wide(level), High(level)) > width) level++;
            return level;
        }
    }

    /// <summary>
    /// A map theme, read straight from its file. So themes from the Workshop work on every map, also when the game has not loaded them, and
    /// nothing about them ends up in a saved city.
    /// </summary>
    public class Theme
    {
        /// <summary>What the settings file remembers: the folder and the file.</summary>
        public string Key;
        public string Name;
        /// <summary>What mixes call it: the name of its package and its own, exactly as in the file.</summary>
        public string Id;

        /// <summary>True for a finished mix of other themes, see Mixes.</summary>
        public bool Mixed;
        /// <summary>For a mix: what it calls the themes that are not on this PC, and the name of the LUT it was made for, or null.</summary>
        public List<string> Missing;
        public string Lut;

        private readonly Dictionary<string, object> _values = new Dictionary<string, object>();
        private readonly Dictionary<string, ThemeTexture> _textures = new Dictionary<string, ThemeTexture>();

        /// <summary>A number such as "grassTiling", or the other one when the theme does not say.</summary>
        public float Number(string field, float other)
        {
            object v;
            return _values.TryGetValue(field, out v) && v is float ? (float)v : other;
        }

        /// <summary>The parts of a color or a direction, or null.</summary>
        public float[] Numbers(string field)
        {
            object v;
            return _values.TryGetValue(field, out v) ? v as float[] : null;
        }

        /// <summary>A texture such as "grassDiffuseAsset", or null when the theme has none that can be used.</summary>
        public ThemeTexture Texture(string field)
        {
            object v;
            ThemeTexture t;
            return _values.TryGetValue(field, out v) && v is string && _textures.TryGetValue((string)v, out t) ? t : null;
        }

        /// <summary>Takes something from another theme, for a mix.</summary>
        public void Take(Theme from, string field)
        {
            object v;
            if (!from._values.TryGetValue(field, out v)) return;
            _values[field] = v;
            ThemeTexture t = from.Texture(field);
            if (t == null) return;
            // Two themes can call different textures the same.
            _values[field] = field;
            _textures[field] = t;
        }

        /// <summary>Gives it a number, or a color or a direction.</summary>
        public void Set(string field, float[] numbers) { if (numbers.Length == 1) _values[field] = numbers[0]; else _values[field] = numbers; }

        /// <summary>
        /// Reads the ground that comes with the mod. It is a list with the same names as in a theme: a number or several for each, or the
        /// name of a DDS file beside the list.
        /// </summary>
        public static Theme ReadList(PackageReader r, string file, string key)
        {
            Theme t = new Theme { Key = key, Name = key };
            foreach (string line in System.IO.File.ReadAllLines(file))
            {
                int at = line.IndexOf('=');
                if (at < 0 || line[0] == '#') continue;
                string name = line.Substring(0, at).Trim(), value = line.Substring(at + 1).Trim();
                t._values[name] = value;
                if (value.EndsWith(".dds"))
                {
                    string picture = Path.Combine(Path.GetDirectoryName(file), value);
                    r.Open(picture);
                    // A DDS file does not say whether it holds colors or directions.
                    ThemeTexture x = ReadPicture(r, name.Contains("Normal"));
                    if (x == null) throw new FormatException(value + " cannot be used.");
                    x.File = picture;
                    x.Finished = true;
                    t._textures[value] = x;
                    continue;
                }
                float[] all = Array.ConvertAll(value.Split(' '), delegate(string s) { return float.Parse(s, CultureInfo.InvariantCulture); });
                if (all.Length == 1) t._values[name] = all[0]; else t._values[name] = all;
            }
            return t;
        }

        private const int TextureKind = 3, ThemeKind = 106;
        /// <summary>
        /// What the name of a finer copy ends with. The game cannot read BC7, so a theme made by ground/theme_file.py has each finished texture
        /// twice: one for the game, and this one for the mod.
        /// </summary>
        private const string Finer = " BC7";
        /// <summary>False when the graphics card cannot read the finer copies. Then those for the game are used.</summary>
        public static bool ReadsFiner = true;
        // No theme comes near this many parts. Large collections of buildings do.
        private const int MostParts = 500;

        private struct Entry { public string Name, Checksum; public int Kind; public long Offset; }

        /// <summary>Reads what a theme is made of, but not its pictures. Returns null when the file holds no map theme.</summary>
        public static Theme Read(PackageReader r, string file, string key)
        {
            r.Open(file);
            if (r.Byte() != 'C' || r.Byte() != 'R' || r.Byte() != 'A' || r.Byte() != 'P') return null;
            int version = r.Byte() | r.Byte() << 8;
            string package = r.Text();
            r.SkipText();
            r.Int();
            r.SkipText();
            int count = r.Int();
            long data = r.Long();
            if (count <= 0 || count > MostParts) return null;
            Entry[] parts = new Entry[count];
            int theme = -1;
            for (int i = 0; i < count; i++)
            {
                parts[i].Name = r.Text();
                parts[i].Checksum = r.Text();
                parts[i].Kind = r.Int();
                parts[i].Offset = data + r.Long();
                r.Long();
                if (parts[i].Kind == ThemeKind) theme = i;
            }
            if (theme < 0) return null;

            Theme t = new Theme { Key = key, Id = package + "." + parts[theme].Name };
            r.Seek(parts[theme].Offset);
            t.ReadValues(r);
            foreach (Entry e in parts)
            {
                if (e.Kind != TextureKind || t._textures.ContainsKey(e.Checksum) || !t._values.ContainsValue(e.Checksum)) continue;
                string finer = e.Name + Finer;
                int other = Array.FindIndex(parts, delegate(Entry x) { return x.Kind == TextureKind && x.Name == finer; });
                r.Seek(other >= 0 && ReadsFiner ? parts[other].Offset : e.Offset);
                ThemeTexture picture = ReadTexture(r, version);
                if (picture == null) continue;
                picture.File = file;
                picture.Finished = other >= 0;
                t._textures[e.Checksum] = picture;
            }
            object name;
            t.Name = Clean(t._values.TryGetValue("name", out name) ? name as string : null, parts[theme].Name);
            return t;
        }

        /// <summary>What the theme calls itself. The game's Theme Editor can put a part of the file's name in front of it, as in "MeadMeadow".</summary>
        private static string Clean(string name, string file)
        {
            name = (name ?? "").Trim();
            int more = name.Length - file.Length;
            if (more == 0 || more > 0 && name.EndsWith(file) && file.StartsWith(name.Substring(0, more))) name = file;
            return (name.Length == 0 ? file : name).Replace('_', ' ').Trim();
        }

        private void ReadValues(PackageReader r)
        {
            if (r.Byte() != 0) return;
            r.SkipText();
            r.SkipText();
            int count = r.Int();
            for (int i = 0; i < count; i++)
            {
                // An empty field has neither a type nor a name.
                if (r.Byte() != 0) continue;
                string type = r.Text(), name = r.Text();
                int comma = type.IndexOf(',');
                if (comma >= 0) type = type.Substring(0, comma);
                if (type == "System.String" || type == "System.DateTime") _values[name] = r.Text();
                else if (type == "System.Single") _values[name] = r.Single();
                else if (type == "System.Int32") r.Int();
                else if (type == "System.Boolean") r.Byte();
                else if (type == "UnityEngine.Vector3") _values[name] = new float[] { r.Single(), r.Single(), r.Single() };
                else if (type == "UnityEngine.Color") _values[name] = new float[] { r.Single(), r.Single(), r.Single(), r.Single() };
                else if (type.EndsWith("Asset")) _values[name] = r.Text();
                else if (type.EndsWith("ModInfo[]")) for (int n = r.Int(); n > 0; n--) { r.SkipText(); r.Long(); }
                // Settings for disasters come last and are not needed. Anything unknown ends it too, because its length is unknown.
                else return;
            }
        }

        private static ThemeTexture ReadTexture(PackageReader r, int version)
        {
            if (r.Byte() != 0) return null;
            r.SkipText();
            r.SkipText();
            bool linear = r.Byte() != 0;
            if (version >= 6) r.Int();
            r.Int();
            return ReadPicture(r, linear);
        }

        /// <summary>The game stores its textures as DDS files. PNG is only used for the picture of a whole theme, so for that this returns null.</summary>
        private static ThemeTexture ReadPicture(PackageReader r, bool linear)
        {
            long start = r.Position;
            if (r.Byte() != 'D' || r.Byte() != 'D' || r.Byte() != 'S' || r.Byte() != ' ') return null;
            r.Seek(start + 12);
            ThemeTexture t = new ThemeTexture { Linear = linear, Start = start + 128 };
            t.Height = r.Int();
            t.Width = r.Int();
            r.Seek(start + 28);
            t.Levels = Math.Max(1, r.Int());
            r.Seek(start + 84);
            string kind = "" + (char)r.Byte() + (char)r.Byte() + (char)r.Byte() + (char)r.Byte();
            if (kind == "DX10")
            {
                // The newer kinds are numbers in a second header. 98 and 99 are BC7.
                r.Seek(t.Start);
                int number = r.Int();
                if (number == 98 || number == 99) kind = "BC7";
                t.Start += 20;
            }
            if (!Enum.IsDefined(typeof(Packing), kind)) return null;
            t.Packing = (Packing)Enum.Parse(typeof(Packing), kind);
            return t.Width >= 4 && t.Width <= 16384 && t.Height >= 4 && t.Height <= 16384 && t.Levels <= 15 ? t : null;
        }
    }

    /// <summary>
    /// Reads the game's package files. It keeps one buffer for all of them, because the game stops for a moment each time it has to clean
    /// up memory.
    /// </summary>
    public class PackageReader : IDisposable
    {
        private readonly byte[] _buffer = new byte[65536];
        private FileStream _file;
        private long _start;
        private int _at, _filled;

        public void Open(string path)
        {
            Dispose();
            _file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 8);
            _start = 0;
            _at = _filled = 0;
        }

        public void Dispose()
        {
            if (_file != null) _file.Close();
            _file = null;
        }

        public long Position { get { return _start + _at; } }

        public void Seek(long to)
        {
            if (to < 0 || to > _file.Length) throw new EndOfStreamException();
            if (to >= _start && to <= _start + _filled) { _at = (int)(to - _start); return; }
            _file.Position = _start = to;
            _at = _filled = 0;
        }

        public byte Byte()
        {
            if (_at == _filled)
            {
                _start += _filled;
                _at = 0;
                // The front of a file is all that most of them need, so it is read in small steps.
                _filled = _file.Read(_buffer, 0, 8192);
                if (_filled == 0) throw new EndOfStreamException();
            }
            return _buffer[_at++];
        }

        public int Int() { return Byte() | Byte() << 8 | Byte() << 16 | Byte() << 24; }
        public long Long() { return (uint)Int() | (long)Int() << 32; }

        public float Single()
        {
            byte[] b = { Byte(), Byte(), Byte(), Byte() };
            return BitConverter.ToSingle(b, 0);
        }

        private int Length()
        {
            int n = 0, shift = 0, b;
            do { b = Byte(); n |= (b & 127) << shift; shift += 7; } while (b > 127 && shift < 35);
            if (n < 0 || n > 1 << 20) throw new FormatException("Not a package.");
            return n;
        }

        public string Text()
        {
            byte[] b = new byte[Length()];
            for (int i = 0; i < b.Length; i++) b[i] = Byte();
            return Encoding.UTF8.GetString(b);
        }

        public void SkipText() { Seek(Length() + Position); }

        /// <summary>Copies a part of the file, for pictures.</summary>
        /// <param name="at">Where to put it.</param>
        public void Copy(long from, byte[] to, int at, int count)
        {
            Seek(from);
            int done = Math.Min(count, _filled - _at);
            Array.Copy(_buffer, _at, to, at, done);
            _at += done;
            if (done == count) return;
            _file.Position = _start + _filled;
            while (done < count)
            {
                int n = _file.Read(to, at + done, count - done);
                if (n == 0) throw new EndOfStreamException();
                done += n;
            }
            _start = _file.Position;
            _at = _filled = 0;
        }
    }

    /// <summary>The folders where themes and mixes of them can be. An empty one is left out.</summary>
    public class ThemeFolders
    {
        /// <summary>Everything the player subscribes to, with a folder for each item.</summary>
        public string Workshop = "";
        /// <summary>That of the game's Theme Editor.</summary>
        public string Own = "";
        /// <summary>The player's own mods. Theme Mixer saves its mixes as one.</summary>
        public string Mods = "";
        /// <summary>Where mods keep their settings.</summary>
        public string Settings = "";
    }

    /// <summary>Finds map themes and finished mixes on this PC.</summary>
    public static class Themes
    {
        /// <summary>Marks what is not from the Workshop. A folder from there has a number for a name.</summary>
        private const string Own = "MapThemes/", Mods = "Mods/", Settings = "Settings/";
        /// <summary>The numbers Theme Mixer has had on the Workshop. A mix can name any of them for the game's own themes.</summary>
        private static readonly string[] ThemeMixers = { "3031623332", "1899640536", "2954236385" };
        // The smallest theme with usable textures is far larger. This leaves out most of a large collection of buildings unread.
        private const long Smallest = 2000000;

        /// <summary>All mixes, and then all themes. Both are sorted by name.</summary>
        /// <param name="listed">The files that the game knows as map themes. Without one from the Workshop, or with null, every file there is opened,
        /// which takes a minute with a large collection.</param>
        /// <param name="stop">Asked now and then. True ends the search.</param>
        /// <param name="problem">Told about files that cannot be read.</param>
        public static List<Theme> Find(List<string> listed, ThemeFolders folders, Func<bool> stop, Action<string> problem)
        {
            List<string> files = new List<string>();
            AddFiles(files, listed, folders.Workshop);
            return Read(files.Count == 0 ? null : files, folders, stop, problem);
        }

        /// <summary>Searches again after something has come or gone. Opens only what was a theme before, what the game knows and what is new, so it is quick.</summary>
        /// <param name="before">What the last search found.</param>
        /// <param name="items">The names of all folders on the Workshop at the first search, from Items.</param>
        public static List<Theme> FindAgain(List<string> listed, List<Theme> before, Dictionary<string, bool> items, ThemeFolders folders, Func<bool> stop, Action<string> problem)
        {
            string workshop = folders.Workshop;
            List<string> files = new List<string>();
            AddFiles(files, listed, workshop);
            AddFiles(files, before.FindAll(delegate(Theme t) { return !t.Mixed; }).ConvertAll<string>(delegate(Theme t) { return PathOf(t.Key, folders); }), workshop);
            if (Directory.Exists(workshop))
                foreach (string item in Directory.GetDirectories(workshop))
                    if (!items.ContainsKey(Path.GetFileName(item))) AddFiles(files, new List<string>(Directory.GetFiles(item, "*.crp")), workshop);
            return Read(files, folders, stop, problem);
        }

        /// <summary>The names of all folders on the Workshop now.</summary>
        public static Dictionary<string, bool> Items(ThemeFolders folders)
        {
            Dictionary<string, bool> all = new Dictionary<string, bool>();
            if (Directory.Exists(folders.Workshop)) foreach (string item in Directory.GetDirectories(folders.Workshop)) all[Path.GetFileName(item)] = true;
            return all;
        }

        /// <summary>Whether two searches have found the same.</summary>
        public static bool Same(List<Theme> a, List<Theme> b)
        {
            if (a.Count != b.Count) return false;
            for (int i = 0; i < a.Count; i++)
                if (a[i].Key != b[i].Key || a[i].Name != b[i].Name || a[i].Mixed && a[i].Missing.Count != b[i].Missing.Count) return false;
            return true;
        }

        /// <summary>Adds files from the Workshop that are still there, each one once.</summary>
        private static void AddFiles(List<string> files, List<string> more, string workshop)
        {
            if (more == null) return;
            foreach (string f in more)
            {
                string file = f;
                if (file != null && IsIn(file, workshop) && !files.Exists(delegate(string x) { return string.Equals(KeyOf(x), KeyOf(file), StringComparison.OrdinalIgnoreCase); })) files.Add(file);
            }
        }

        /// <param name="files">Which files from the Workshop to open, or null for all of them.</param>
        private static List<Theme> Read(List<string> files, ThemeFolders folders, Func<bool> stop, Action<string> problem)
        {
            string workshop = folders.Workshop, own = folders.Own;
            List<Theme> found = new List<Theme>();
            using (PackageReader r = new PackageReader())
            {
                if (Directory.Exists(own)) foreach (string file in Directory.GetFiles(own, "*.crp")) Add(found, r, file, Own + Path.GetFileName(file), problem);
                if (files != null)
                {
                    foreach (string file in files) if (!stop()) Add(found, r, file, KeyOf(file), problem);
                }
                else if (Directory.Exists(workshop))
                    foreach (string item in Directory.GetDirectories(workshop))
                    {
                        if (stop()) break;
                        foreach (string file in Directory.GetFiles(item, "*.crp")) Add(found, r, file, KeyOf(file), problem);
                    }
            }
            List<Theme> mixes = new List<Theme>();
            foreach (string key in MixKeys(folders, stop)) AddMix(mixes, key, folders, found, problem);
            found.AddRange(mixes);
            found.Sort(delegate(Theme a, Theme b)
            {
                int kind = b.Mixed.CompareTo(a.Mixed), order = kind != 0 ? kind : string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
                return order != 0 ? order : string.CompareOrdinal(a.Key, b.Key);
            });
            return found;
        }

        /// <summary>The keys of all files that can hold a mix. What Theme Mixer calls a mix is a mod with nothing but this list.</summary>
        private static List<string> MixKeys(ThemeFolders folders, Func<bool> stop)
        {
            List<string> all = new List<string>();
            foreach (string[] place in new string[][] { new string[] { folders.Workshop, "" }, new string[] { folders.Mods, Mods }, new string[] { folders.Own, Own } })
            {
                if (place[0].Length == 0 || !Directory.Exists(place[0])) continue;
                foreach (string item in Directory.GetDirectories(place[0]))
                {
                    if (stop()) return all;
                    if (File.Exists(Path.Combine(item, Mixes.FileName))) all.Add(place[1] + Path.GetFileName(item) + "/" + Mixes.FileName);
                }
            }
            if (folders.Settings.Length > 0 && File.Exists(Path.Combine(folders.Settings, Mixes.LastMix))) all.Add(Settings + Mixes.LastMix);
            return all;
        }

        private static void AddMix(List<Theme> mixes, string key, ThemeFolders folders, List<Theme> themes, Action<string> problem)
        {
            string file = PathOf(key, folders);
            try
            {
                Theme mix = Mixes.Read(file, key, delegate(string id) { return themes.Find(delegate(Theme t) { return IsCalled(t, id); }); });
                // The maker of a mix has it among the mods too, next to the one from the Workshop.
                if (mix != null && !mixes.Exists(delegate(Theme o) { return o.Id != null && o.Id == mix.Id && o.Name == mix.Name; })) mixes.Add(mix);
            }
            catch (Exception e) { problem(file + " could not be read. " + e.Message); }
        }

        private static bool IsCalled(Theme t, string id)
        {
            if (t.Id == id) return true;
            return Mixes.IsGameTheme(id) && t.Id.Substring(t.Id.IndexOf('.') + 1) == id.Substring(id.IndexOf('.') + 1);
        }

        /// <summary>Reads what is behind a key, a theme or a mix with everything it needs, without a search through all folders.</summary>
        public static Theme Read(PackageReader r, string key, ThemeFolders folders)
        {
            string file = PathOf(key, folders);
            if (file == null) throw new FileNotFoundException("The file is gone.");
            return Mixes.IsMix(key) ? Mixes.Read(file, key, delegate(string id) { return Called(r, id, folders); }) : Theme.Read(r, file, key);
        }

        /// <summary>The theme that a mix calls by this name, or null.</summary>
        private static Theme Called(PackageReader r, string id, ThemeFolders folders)
        {
            int dot = id.IndexOf('.');
            if (dot <= 0) return null;
            string package = id.Substring(0, dot);
            List<string> places = new List<string>();
            // Only a number is the name of a folder there.
            if (folders.Workshop.Length > 0 && Array.TrueForAll(package.ToCharArray(), char.IsDigit)) places.Add(Path.Combine(folders.Workshop, package));
            if (folders.Workshop.Length > 0 && Mixes.IsGameTheme(id)) foreach (string mixer in ThemeMixers) places.Add(Path.Combine(folders.Workshop, mixer));
            if (folders.Own.Length > 0) places.Add(folders.Own);
            foreach (string place in places)
            {
                if (!Directory.Exists(place)) continue;
                foreach (string file in Directory.GetFiles(place, "*.crp"))
                {
                    if (new FileInfo(file).Length < Smallest) continue;
                    Theme t = null;
                    // Another file in the same folder can be broken.
                    try { t = Theme.Read(r, file, id); }
                    catch (IOException) { }
                    catch (FormatException) { }
                    if (t != null && IsCalled(t, id)) return t;
                }
            }
            return null;
        }

        /// <summary>For a file from the Workshop: its folder, which has the number of the item, and its name.</summary>
        private static string KeyOf(string file) { return Path.GetFileName(Path.GetDirectoryName(file)) + "/" + Path.GetFileName(file); }

        /// <summary>Whether a file lies in the folder of an item from the Workshop.</summary>
        private static bool IsIn(string file, string workshop)
        {
            if (workshop.Length == 0 || !File.Exists(file)) return false;
            DirectoryInfo item = new FileInfo(file).Directory;
            return item.Parent != null && string.Equals(item.Parent.FullName, new DirectoryInfo(workshop).FullName.TrimEnd(Path.DirectorySeparatorChar), StringComparison.OrdinalIgnoreCase);
        }

        private static void Add(List<Theme> found, PackageReader r, string file, string key, Action<string> problem)
        {
            try
            {
                if (new FileInfo(file).Length < Smallest) return;
                Theme t = Theme.Read(r, file, key);
                if (t != null) found.Add(t);
            }
            catch (Exception e) { problem(file + " could not be read. " + e.Message); }
        }

        /// <summary>A name for a theme or a mix whose file is gone. All mixes have the same name for their file, so for them it is that of the folder.</summary>
        public static string NameOf(string key)
        {
            string[] parts = key.Split('/');
            string name = parts[Mixes.IsMix(key) && parts.Length > 1 ? parts.Length - 2 : parts.Length - 1];
            return (name.EndsWith(".crp") ? name.Substring(0, name.Length - 4) : name).Replace('_', ' ');
        }

        /// <summary>The file a key stands for, or null when it is gone.</summary>
        public static string PathOf(string key, ThemeFolders folders)
        {
            if (key.IndexOf("..", StringComparison.Ordinal) >= 0) return null;
            string start = key.StartsWith(Own, StringComparison.Ordinal) ? Own : key.StartsWith(Mods, StringComparison.Ordinal) ? Mods : key.StartsWith(Settings, StringComparison.Ordinal) ? Settings : "";
            string folder = start == Own ? folders.Own : start == Mods ? folders.Mods : start == Settings ? folders.Settings : folders.Workshop;
            string path = Path.Combine(folder, key.Substring(start.Length).Replace('/', Path.DirectorySeparatorChar));
            return folder.Length > 0 && File.Exists(path) ? path : null;
        }
    }
}
