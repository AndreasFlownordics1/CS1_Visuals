using System;
using System.Collections.Generic;
using UnityEngine;

namespace CS1Visuals
{
    /// <summary>The map themes on this PC, and small pictures of them for the panel. Both are made beside the game, one picture at a time.</summary>
    public class ThemePictures
    {
        /// <summary>For a picture of the whole ground instead of one part.</summary>
        public const int Everything = -1;

        // What a theme calls a texture, and how often it is laid out.
        private static readonly string[] Grass = { "grassDiffuseAsset", "grassTiling" }, Earth = { "ruinedDiffuseAsset", "ruinedTiling" }, Gravel = { "gravelDiffuseAsset", "gravelTiling" },
            Paving = { "pavementDiffuseAsset", "pavementTiling" }, Road = { "upwardRoadDiffuse", null }, Rock = { "cliffDiffuseAsset", "cliffDiffuseTiling" }, Sand = { "sandDiffuseAsset", "sandDiffuseTiling" },
            Ore = { "oreDiffuseAsset", "oreTiling" }, Oil = { "oilDiffuseAsset", "oilTiling" },
            Waves = { "waterNormalAsset", null };
        private static readonly string[][] Street = { Grass, Earth, Paving, Road };
        /// <summary>How many meters of each part a picture shows from left to right.</summary>
        private static readonly float[] Across = { 24f, 24f, 24f, 16f, 16f, 120f, 40f, 40f, 40f, 32f, 32f, 16f };
        private static readonly string[][][] Alone = { new string[][] { Grass }, new string[][] { Earth }, new string[][] { Gravel }, new string[][] { Paving }, new string[][] { Road }, new string[][] { Rock }, new string[][] { Sand },
            new string[][] { Grass, Ore }, new string[][] { Grass, Oil }, new string[][] { Grass }, new string[][] { Grass }, new string[][] { Waves } };

        // Kept until the game closes, because the search takes a few seconds. The thread that searches fills in the list when it is complete.
        private static volatile List<Theme> _found;
        private static Job _search;
        private static FolderWatch _watch;
        /// <summary>What was on the Workshop at the first search. What comes later is new.</summary>
        private static Dictionary<string, bool> _items;

        private class Place
        {
            public string From;
            public int Part;
            public Soil Soil;
            public Sizes Sizes;
            /// <summary>Done also when there is nothing to show. Drawn only when the picture is that of From.</summary>
            public bool Done, Drawn;
            public Texture2D Picture;
        }

        private readonly Ground _ground;
        private readonly int _wide, _tall;
        private readonly Place[] _places;
        private readonly GroundSample[] _samples = { new GroundSample(), new GroundSample(), new GroundSample(), new GroundSample() };
        private readonly byte[] _packed = GroundSample.Space(), _pixels;
        private readonly GroundPicture _painter = new GroundPicture();
        private Job _job;
        /// <summary>The picture that is being drawn, and what it shows.</summary>
        private Place _drawing;
        private string _from;
        private int _part;
        private Soil _soil;
        private Sizes _sizes;
        /// <summary>A theme whose grass is being read before the picture can be drawn, and the average of that grass.</summary>
        private string _asked;
        private float[] _answer;
        /// <summary>Which grass the first piece still holds from the picture before, or null.</summary>
        private string _holds;
        private List<Theme> _listed;

        /// <param name="count">How many pictures there are at a time.</param>
        public ThemePictures(Ground ground, int count, int wide, int tall)
        {
            _ground = ground;
            _wide = wide;
            _tall = tall;
            _pixels = new byte[wide * tall * 4];
            _places = new Place[count];
            for (int i = 0; i < count; i++)
            {
                Texture2D t = new Texture2D(wide, tall, TextureFormat.RGBA32, false);
                t.wrapMode = TextureWrapMode.Clamp;
                _places[i] = new Place { Picture = t };
            }
        }

        /// <summary>All finished mixes and then all themes, each sorted by name, or null while the search goes on.</summary>
        public static List<Theme> Found { get { return _found; } }

        /// <summary>
        /// Starts the search, which takes a few seconds, so the page is ready when the player gets there. Later it searches again only when
        /// something has come or gone, such as a theme the player has just subscribed to.
        /// </summary>
        public static void Prepare(Ground ground)
        {
            if (_search != null && !_search.Done) return;
            ThemeFolders folders = ground.Folders;
            if (_watch == null) _watch = new FolderWatch(folders.Workshop, folders.Own, folders.Mods);
            else if (!_watch.Changed(Time.realtimeSinceStartup)) return;
            List<string> listed = null;
            // Without the list the search only takes longer.
            try { if (ground.Listed != null) listed = ground.Listed(); }
            catch (Exception e) { Mod.Log("The game's list of map themes cannot be read. " + e); }
            _search = new Job(delegate
            {
                List<Theme> all = null, before = _found;
                Func<bool> stop = delegate { return false; };
                try
                {
                    if (before == null) _items = Themes.Items(folders);
                    all = before == null ? Themes.Find(listed, folders, stop, Mod.Log) : Themes.FindAgain(listed, before, _items, folders, stop, Mod.Log);
                }
                finally { if (before == null || all != null && !Themes.Same(all, before)) _found = all ?? new List<Theme>(); }
            });
        }

        public Texture2D Picture(int place) { return _places[place].Picture; }
        /// <summary>False while the picture is still that of something else.</summary>
        public bool Ready(int place) { return _places[place].Drawn; }

        /// <summary>True until everything that was asked for is there.</summary>
        public bool Busy { get { return _found == null || Next() != null; } }

        /// <summary>What to draw for a mix that the player has put together: a source for each part of a street.</summary>
        public static string Join(Func<Part, string> from) { return from(Part.Grass) + "|" + from(Part.Earth) + "|" + from(Part.Paving) + "|" + from(Part.Roads); }

        /// <summary>The same for a part that lies in the grass of the city.</summary>
        public static string Join(string grass, string from) { return grass + "|" + from; }

        /// <param name="from">Recommended, Natural, Map, the key of a theme, several of them from Join, or null for no picture.</param>
        /// <param name="part">One of the parts, or Everything.</param>
        /// <param name="soil">What the sliders make of a part that is only a color.</param>
        /// <param name="sizes">How large the textures are laid out.</param>
        public void Show(int place, string from, int part, Soil soil, Sizes sizes)
        {
            Place p = _places[place];
            bool same = p.From == from && p.Part == part;
            if (same && p.Soil.Equals(soil) && p.Sizes.Equals(sizes)) return;
            p.From = from;
            p.Part = part;
            p.Soil = soil;
            p.Sizes = sizes;
            p.Done = false;
            // After a slider has moved, the old picture stays until there is a new one.
            if (!same) p.Drawn = false;
        }

        private Place Next() { return Array.Find(_places, delegate(Place p) { return p.From != null && !p.Done; }); }

        /// <summary>Call in every frame while the pictures are on the screen. Returns true when there is a new list of themes.</summary>
        public bool EveryFrame()
        {
            Prepare(_ground);
            bool news = _found != _listed;
            if (news)
            {
                // What was missing before can be there now.
                if (_listed != null) _ground.LookAgain();
                _holds = null;
                _listed = _found;
            }
            if (_job != null)
            {
                if (!_job.Done) return news;
                Finish(_job.Problem);
            }
            _drawing = Next();
            if (_drawing == null) return news;
            _from = _drawing.From;
            _part = _drawing.Part;
            _soil = _drawing.Soil;
            _sizes = _drawing.Sizes;
            // A picture less is no reason to give up the rest.
            try { Begin(); }
            catch (Exception e) { Finish(e); }
            return news;
        }

        private void Finish(Exception problem)
        {
            _job = null;
            string asked = _asked;
            _asked = null;
            if (problem != null) { _holds = null; Mod.Log("There is no picture of " + _from + ". " + problem.Message); }
            else if (asked != null) { _ground.Know(asked, _answer); return; }
            // Something else may have been asked for since.
            if (_drawing.From != _from || _drawing.Part != _part) return;
            _drawing.Done = problem != null || _drawing.Soil.Equals(_soil) && _drawing.Sizes.Equals(_sizes);
            if (problem != null) return;
            _drawing.Picture.LoadRawTextureData(_pixels);
            _drawing.Picture.Apply(false);
            _drawing.Drawn = true;
        }

        private void Begin()
        {
            string[][] needs = _part == Everything ? Street : Alone[_part];
            string[] from = _from.Split('|');
            // The list of themes is still on its way.
            if (_found == null && Array.Exists(from, IsTheme)) return;
            Theme[] themes = new Theme[needs.Length];
            float[] water = _ground.OwnWater, added = null;
            if (_part != Everything && Parts.IsColor((Part)_part))
            {
                foreach (string key in from)
                {
                    if (_ground.Knows(key)) continue;
                    Theme theme = ThemeOf(key);
                    _asked = key;
                    _job = new Job(delegate { using (PackageReader r = new PackageReader()) _answer = Ground.AverageGrass(r, theme); });
                    return;
                }
                added = _ground.Added((Part)_part, from[1], ThemeOf(from[1]), from[0], _soil);
            }
            // The cards for a part that lies in the grass all have the same grass.
            string holds = _part != Everything && Parts.IsInGrass((Part)_part) ? from[0] + Across[_part] + " " + _sizes.Grass : null;
            float[] sizes = Array.ConvertAll(needs, delegate(string[] n) { return _sizes.Of(PartOf(n)); });
            for (int i = 0; i < needs.Length; i++)
            {
                string key = from[Math.Min(i, from.Length - 1)];
                bool natural = key == Parts.Natural;
                if (i == 0 && holds != null && holds == _holds) continue;
                themes[i] = ThemeOf(key);
                // What a theme lacks, the city shows from the map.
                if (themes[i] == null || themes[i].Texture(needs[i][0]) == null) { _ground.Sample(needs[i][0], natural, _samples[i]); _samples[i].Meters *= sizes[i]; themes[i] = null; }
                else water = Ground.InPlainLight(themes[i].Numbers("waterClean")) ?? water;
            }
            _holds = holds;
            int part = _part;
            _job = new Job(delegate
            {
                Read(themes, needs, sizes, part == Everything ? 24f : Across[part]);
                Draw(part, water, added);
            });
        }

        /// <summary>The part that a texture belongs to.</summary>
        private static Part PartOf(string[] need) { return need == Grass ? Part.Grass : need == Waves ? Part.Water : (Part)Array.FindIndex(Alone, delegate(string[][] a) { return a[a.Length - 1] == need; }); }

        private static bool IsTheme(string from) { return from != Parts.Recommended && from != Parts.Natural && from != Parts.Map; }

        /// <summary>What has been read from a source, or null when it is no theme.</summary>
        private Theme ThemeOf(string from)
        {
            if (from == Parts.Natural || from == Parts.Map) return null;
            Theme theme = from == Parts.Recommended ? _ground.Recommended : _found.Find(delegate(Theme t) { return t.Key == from; });
            if (theme == null) throw new InvalidOperationException("The file is gone.");
            return theme;
        }

        // These two run beside the game.

        /// <param name="themes">One for each picture that is needed, or null where it is there already.</param>
        /// <param name="sizes">How large each of them is laid out.</param>
        private void Read(Theme[] themes, string[][] needs, float[] sizes, float across)
        {
            using (PackageReader r = new PackageReader())
                for (int i = 0; i < needs.Length; i++)
                {
                    if (themes[i] == null) continue;
                    ThemeTexture t = themes[i].Texture(needs[i][0]);
                    float often = needs[i][1] == null ? 0f : themes[i].Number(needs[i][1], 0f);
                    _samples[i].Meters = 0f;
                    if (t == null) continue;
                    r.Open(t.File);
                    _samples[i].Read(r, t, _packed, (often > 0f ? 1f / often : 16f) * sizes[i], across);
                }
        }

        private void Draw(int part, float[] water, float[] added)
        {
            GroundSample a = _samples[0], b = _samples[1];
            if (part == Everything) _painter.Street(a, b, _samples[2], _samples[3], _pixels, _wide, _tall);
            else if (part == (int)Part.Water) _painter.Water(a, water, _pixels, _wide, _tall);
            else if (Parts.IsInGrass((Part)part)) _painter.InGrass(a, added == null ? b : null, added, Across[part], _pixels, _wide, _tall);
            // The game darkens the texture for roads.
            else _painter.Field(a, Across[part], part == (int)Part.Roads ? 0.42f : 1f, _pixels, _wide, _tall);
        }
    }
}
