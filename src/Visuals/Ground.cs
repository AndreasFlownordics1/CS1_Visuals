using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using UnityEngine;

namespace CS1Visuals
{
    /// <summary>
    /// Gives the city another ground: one that comes with the mod, that of a map theme or a mix of them, and what the sliders make of it. All
    /// the game's shaders read the ground from the same few places. Only those are changed, so nothing of it is saved with the city, and the map's own ground
    /// is back as soon as the old values are. Knows nothing about the game, so tests/shaders can run it.
    /// </summary>
    public class Ground
    {
        /// <summary>1 means "as it is", except for Variety and Dry where 0 does.</summary>
        public struct Sliders
        {
            public float Variety, Detail, Dry, Grass, Earth, Paving, Roads, Rock;
            /// <summary>What fertile land and trees leave on the grass.</summary>
            public Soil Fertile, Forest;
            /// <summary>How large each texture is laid out.</summary>
            public Sizes Sizes;

            public static Sliders Neutral { get { return new Sliders { Detail = 1f, Fertile = Soil.Plain, Forest = Soil.Plain, Sizes = Sizes.Plain, Grass = 1f, Earth = 1f, Paving = 1f, Roads = 1f, Rock = 1f }; } }
        }

        private const int None = -1;
        // The numbers that go with the textures. The first two say how often each texture is laid out per meter.
        private const int Often = 0, OftenToo = 1, Pollution = 2, Field = 3, Fertility = 4, Forest = 5, Clean = 6, Dirty = 7, Under = 8;
        private static readonly string[] Names = { "_TerrainTextureTiling1", "_TerrainTextureTiling2", "_GrassPollutionColorOffset", "_GrassFieldColorOffset", "_GrassFertilityColorOffset",
            "_GrassForestColorOffset", "_WaterColorClean", "_WaterColorDirty", "_WaterColorUnder" };
        /// <summary>What a theme calls them.</summary>
        private static readonly string[] Fields = { null, null, "grassPollutionColorOffset", "grassFieldColorOffset", "grassFertilityColorOffset", "grassForestColorOffset", "waterClean", "waterDirty", "waterUnder" };
        /// <summary>The part of the ground that each belongs to.</summary>
        private static readonly Part[] Owner = { Part.Grass, Part.Grass, Part.Grass, Part.Fertile, Part.Fertile, Part.Forest, Part.Water, Part.Water, Part.Water };
        private const string GrassField = "grassDiffuseAsset";
        /// <summary>How natural grass changes with the soil. The game's own changes are so strong that fertile land looks like neon.</summary>
        private static readonly Vector3[] Changes = { Vector3.zero, Vector3.zero, new Vector3(0.01f, 0.005f, 0.0085f), new Vector3(0.0043f, 0.0053f, 0.0011f), new Vector3(0.0032f, 0.0043f, 0.0011f), new Vector3(-0.0028f, -0.0021f, -0.0007f) };
        /// <summary>While a slider moves, a coarser ground is painted, so that the game stays smooth. The fine one comes this many seconds later.</summary>
        private const float Rest = 0.3f;

        private struct Recipe
        {
            public string From;
            public Texture Source;
            /// <summary>What to paint, or None to show the source as it is.</summary>
            public int Kind;
            public int Size, Copies;
            /// <summary>How often the result is laid out per meter.</summary>
            public float Often;
            public GroundPaint.Look Look;

            public bool Same(Recipe o)
            {
                return From == o.From && Source == o.Source && Kind == o.Kind && Size == o.Size && Copies == o.Copies && Often == o.Often && Look.Same(o.Look);
            }
        }

        /// <summary>One of the textures that all ground, roads and buildings share, or a part that is only a color on the grass.</summary>
        private class Slot
        {
            public readonly Part Part;
            public readonly int Id;
            /// <summary>What a theme calls the texture, and how often it is laid out.</summary>
            public readonly string Field, Often;
            /// <summary>Where that number is: which of the numbers above times 4, and then which part of it. Or None.</summary>
            public readonly int Place;
            /// <summary>What we paint for natural ground. Given takes the map's own in calm colors, and None leaves it alone.</summary>
            public int Natural = None;
            /// <summary>Width of the painted texture in pixels, or 0 when the sliders do not change this one.</summary>
            public int Largest;
            /// <summary>False when the pattern must stay in place, as for paving.</summary>
            public bool Loose;

            /// <summary>The map's own, and what the shaders have now.</summary>
            public Texture Own, Set;
            /// <summary>The texture from a theme, which theme that is, and the one before it for as long as that is still shown.</summary>
            public Texture2D Loaded, Before;
            public string LoadedFrom;
            public int LoadedLevel;
            public Recipe Made;
            public Texture Shown;
            public RenderTexture Painted, Draft;

            /// <summary>False for a color. It has a slot too, so that it is read and shown in the same way.</summary>
            public bool Textured { get { return Id != None; } }

            public Slot(Part part, string name, string field, string often, int place)
            {
                Part = part;
                Id = name == null ? None : Shader.PropertyToID(name);
                Field = field;
                Often = often;
                Place = place;
            }
        }

        private class Number
        {
            public int Id;
            /// <summary>The map's own, and what the shaders have now.</summary>
            public Vector4 Own, Seen;
        }

        /// <summary>A texture on its way from a theme's file to the graphics card.</summary>
        private class Load
        {
            public Slot Slot;
            public string From;
            public Theme Theme;
            public ThemeTexture Texture;
            public int Level, Bytes;
            public bool Complete;
            /// <summary>Whether to look at the average of the theme's grass too, and that average.</summary>
            public bool AsksGrass;
            public float[] Grass;
            public IntPtr Data;
            public Job Job;
        }

        /// <summary>Where the player's themes and mixes are.</summary>
        public readonly ThemeFolders Folders;
        /// <summary>Gives the files of the map themes that the game knows. Without it all files from the Workshop have to be opened to find them.</summary>
        public Func<List<string>> Listed;
        /// <summary>The ground that comes with the mod, or null when it is missing or this graphics card cannot read it.</summary>
        public readonly Theme Recommended;
        private readonly GroundPaint _paint;
        private readonly bool _plain, _small;
        private readonly int _maxTextureSize;
        private readonly Action<string> _log;
        private readonly Slot[] _slots = Table();
        private readonly Number[] _numbers = new Number[Names.Length];
        private readonly Vector4[] _next = new Vector4[Names.Length];
        private readonly Dictionary<string, Theme> _known = new Dictionary<string, Theme>();
        private readonly List<string> _broken = new List<string>(), _again = new List<string>();
        /// <summary>What the player has chosen for each part, and where what shows now comes from.</summary>
        private readonly string[] _from = new string[Parts.All.Length], _given = new string[Parts.All.Length];
        /// <summary>The average of the grass from each source: red, green, blue and height.</summary>
        private readonly Dictionary<string, float[]> _grass = new Dictionary<string, float[]>();
        private Sliders _sliders = Sliders.Neutral;
        private bool _high = true, _hidden = true, _dirty;
        private float _look, _changed, _changedBefore;
        private Load _load;

        /// <param name="shader">Our own, or null. Without it a theme's ground can still be shown as it is.</param>
        /// <param name="recommended">The list of what belongs to the ground that comes with the mod.</param>
        /// <param name="plain">Whether the map has the game's own ground. Then parts without a choice get the recommended one.</param>
        /// <param name="memory">That of the graphics card, in MB.</param>
        public Ground(Shader shader, string recommended, ThemeFolders folders, bool plain, int memory, Action<string> log)
        {
            _paint = GroundPaint.Create(shader);
            Folders = folders;
            _plain = plain;
            _small = memory < 4000;
            _maxTextureSize = SystemInfo.maxTextureSize;
            _log = log;
            Theme.ReadsFiner = SystemInfo.SupportsTextureFormat(TextureFormat.BC7);
            Recommended = ReadRecommended(recommended, log);
            if (Recommended != null) _known[Parts.Recommended] = Recommended;
            for (int i = 0; i < Names.Length; i++)
            {
                Number n = _numbers[i] = new Number { Id = Shader.PropertyToID(Names[i]) };
                n.Own = n.Seen = Shader.GetGlobalVector(n.Id);
            }
            foreach (Slot s in _slots)
            {
                if (s.Textured) s.Own = s.Set = s.Shown = Shader.GetGlobalTexture(s.Id);
                s.Made = new Recipe { From = Parts.Map, Source = s.Own, Kind = None, Often = OwnOften(s), Look = GroundPaint.Look.Plain };
            }
        }

        private static Theme ReadRecommended(string list, Action<string> log)
        {
            try
            {
                if (!Theme.ReadsFiner) { log("This graphics card cannot read the recommended ground."); return null; }
                using (PackageReader r = new PackageReader()) return Theme.ReadList(r, list, Parts.Recommended);
            }
            catch (Exception e) { log("The recommended ground cannot be used. " + e.Message); return null; }
        }

        private static Slot[] Table()
        {
            return new Slot[]
            {
                new Slot(Part.Grass, "_TerrainGrassDiffuse", GrassField, "grassTiling", OftenToo * 4) { Natural = GroundPaint.Grass, Largest = 4096, Loose = true },
                new Slot(Part.Earth, "_TerrainRuinedDiffuse", "ruinedDiffuseAsset", "ruinedTiling", Often * 4 + 1) { Natural = GroundPaint.Earth, Largest = 2048, Loose = true },
                new Slot(Part.Gravel, "_TerrainGravelDiffuse", "gravelDiffuseAsset", "gravelTiling", OftenToo * 4 + 1) { Natural = GroundPaint.Gravel, Largest = 2048, Loose = true },
                new Slot(Part.Paving, "_TerrainPavementDiffuse", "pavementDiffuseAsset", "pavementTiling", Often * 4) { Natural = GroundPaint.Paving, Largest = 2048 },
                new Slot(Part.Roads, "_RoadUpwardDiffuse", "upwardRoadDiffuse", null, None) { Natural = GroundPaint.Road, Largest = 2048 },
                new Slot(Part.Rock, "_TerrainCliffDiffuse", "cliffDiffuseAsset", "cliffDiffuseTiling", Often * 4 + 3) { Natural = GroundPaint.Given, Largest = 4096 },
                new Slot(Part.Sand, "_TerrainSandDiffuse", "sandDiffuseAsset", "sandDiffuseTiling", Often * 4 + 2) { Natural = GroundPaint.Given, Largest = 2048, Loose = true },
                new Slot(Part.Ore, "_TerrainOreDiffuse", "oreDiffuseAsset", "oreTiling", OftenToo * 4 + 2),
                new Slot(Part.Oil, "_TerrainOilDiffuse", "oilDiffuseAsset", "oilTiling", OftenToo * 4 + 3),
                new Slot(Part.Paving, "_BuildingBaseDiffuse", "buildingBaseDiffuse", null, None),
                new Slot(Part.Paving, "_BuildingBaseNormal", "buildingBaseNormal", null, None),
                new Slot(Part.Paving, "_BuildingFloorDiffuse", "buildingFloorDiffuse", null, None),
                new Slot(Part.Roads, "_RoadDownwardDiffuse", "downwardRoadDiffuse", null, None),
                new Slot(Part.Rock, "_TerrainCliffSandNormal", "cliffSandNormalAsset", "cliffSandNormalTiling", Pollution * 4 + 3),
                new Slot(Part.Water, "_WaterNormal", "waterNormalAsset", null, None),
                new Slot(Part.Water, "_WaterFoam", "waterFoamAsset", null, None),
                new Slot(Part.Fertile, null, Fields[Fertility], null, None),
                new Slot(Part.Forest, null, Fields[Forest], null, None)
            };
        }

        /// <summary>Set once before the first Apply. Previews may read the map, but only Theme Mixer writes to it.</summary>
        public bool External { get; private set; }

        public void LeaveToThemeMixer() { External = true; }

        /// <summary>Whether the sliders and natural ground work on this PC.</summary>
        public bool CanPaint { get { return _paint != null; } }

        /// <summary>True until the city has the ground that was chosen last.</summary>
        public bool Busy { get { return _dirty && !_hidden; } }

        /// <summary>Which themes could not be used.</summary>
        public bool Broken(string key) { return _broken.Contains(key); }

        /// <summary>Call when files have come or gone. Tries again what could not be used, and mixes that lack a theme.</summary>
        public void LookAgain()
        {
            _broken.RemoveAll(delegate(string key) { return key != Parts.Recommended && Themes.PathOf(key, Folders) != null; });
            foreach (Slot s in _slots)
            {
                Theme t;
                if (s.LoadedFrom == null || !_known.TryGetValue(s.LoadedFrom, out t) || !t.Mixed || t.Missing.Count == 0) continue;
                if (!_again.Contains(s.LoadedFrom)) _again.Add(s.LoadedFrom);
                // Until it is read, the city keeps what it shows now.
                s.LoadedFrom = null;
            }
            _dirty = true;
        }

        /// <summary>For the test report.</summary>
        public string State
        {
            get
            {
                List<string> all = new List<string>();
                float painted = 0f, loaded = 0f;
                foreach (Slot s in _slots)
                {
                    if (s.Painted != null) painted += s.Painted.width * (float)s.Painted.width * 5.333f;
                    if (s.Loaded != null) loaded += s.Loaded.width * (float)s.Loaded.height * (s.Loaded.format == TextureFormat.DXT1 ? 0.667f : 1.333f);
                    if (s.Largest > 0 || !s.Textured || s.Part == Part.Ore || s.Part == Part.Oil) all.Add(s.Part + " " + s.Made.From + (s.Painted == null ? "" : " painted " + s.Painted.width));
                }
                return string.Join(", ", all.ToArray()) + ". " + (painted / 1048576f).ToString("0") + " MB painted, " + (loaded / 1048576f).ToString("0") + " MB from files" + (Busy ? ", not ready" : "");
            }
        }

        private string From(Part p) { return Resolve(p, _from[(int)p]); }

        /// <summary>Where a part comes from with this choice of the player: Recommended, Natural, Map or the key of a theme.</summary>
        public string Resolve(Part p, string from)
        {
            if (External) return Parts.Map;
            if (string.IsNullOrEmpty(from) || _broken.Contains(from) && from != Parts.Recommended) from = _plain ? Parts.Recommended : Parts.Map;
            // What this PC cannot show gives way to what comes closest.
            if (from == Parts.Recommended && (Recommended == null || _broken.Contains(from))) from = Parts.Natural;
            if (from == Parts.Recommended && !Recommends(p)) from = Parts.Map;
            return from == Parts.Natural && (_paint == null || !Parts.HasNatural(p)) ? Parts.Map : from;
        }

        /// <summary>Whether the recommended ground has something for this part. Where it has not, the map keeps its own.</summary>
        public bool Recommends(Part p)
        {
            return Recommended != null && Array.Exists(_slots, delegate(Slot s) { return s.Part == p && (s.Textured ? Recommended.Texture(s.Field) != null : Recommended.Numbers(s.Field) != null); });
        }

        /// <summary>Whether it is read from files. The recommended ground is a theme too.</summary>
        private static bool IsTheme(string from) { return from != Parts.Natural && from != Parts.Map; }

        /// <summary>Call when a choice or a slider has changed. The ground follows within the next frames.</summary>
        /// <param name="from">What the player has chosen for each part.</param>
        /// <param name="original">Shows the map's own ground, and keeps ours ready for when this is over.</param>
        public void Apply(Func<Part, string> from, Sliders sliders, bool high, bool original)
        {
            if (External) return;
            if (!original)
            {
                bool changed = high != _high || !sliders.Equals(_sliders);
                foreach (Part p in Parts.All) if (_from[(int)p] != from(p)) { _from[(int)p] = from(p); _dirty = true; }
                if (changed) { _changedBefore = _changed; _changed = Time.realtimeSinceStartup; _dirty = true; }
                _sliders = sliders;
                _high = high;
            }
            if (original == _hidden && !_dirty) return;
            if (_hidden && !original) _dirty = true;
            _hidden = original;
            Write();
        }

        /// <summary>Call once in every frame. Paints or loads at most one texture, so the game stays smooth.</summary>
        public void EveryFrame()
        {
            if (External) return;
            float now = Time.realtimeSinceStartup;
            if (now >= _look)
            {
                _look = now + 1f;
                if (ChangedByOthers()) { _dirty = true; Write(); }
            }
            if (!Busy) return;
            if (_load != null && _load.Job.Done) { TakeIn(); return; }
            if (_load == null) StartLoading();
            bool moving = now - _changed < Rest && _changed - _changedBefore < Rest;
            foreach (Slot s in _slots)
            {
                Recipe r = Want(s);
                if (r.Same(s.Made) && (s.Draft == null || moving)) continue;
                Make(s, r, moving);
                if (r.Kind != None) return;
            }
            _dirty = _load != null || moving;
        }

        /// <summary>Another mod, or the game itself, can give the map a new ground at any time. That is then the map's own.</summary>
        private bool ChangedByOthers()
        {
            bool changed = false;
            foreach (Slot s in _slots)
            {
                // The graphics card can lose what was painted.
                if (s.Painted != null && !s.Painted.IsCreated()) { s.Made.Size = 0; changed = true; }
                if (!s.Textured) continue;
                Texture now = Shader.GetGlobalTexture(s.Id);
                if (now == s.Set) continue;
                if (s.Part == Part.Grass) { _grass.Remove(Parts.Map); _grass.Remove(Parts.Natural); }
                if (s.Shown == s.Own) s.Shown = now;
                s.Own = s.Set = now;
                changed = true;
            }
            foreach (Number n in _numbers)
            {
                Vector4 now = Shader.GetGlobalVector(n.Id);
                if (now == n.Seen) continue;
                n.Own = n.Seen = now;
                changed = true;
            }
            return changed;
        }

        private float OwnOften(Slot s) { return s.Place == None ? 0f : _numbers[s.Place >> 2].Own[s.Place & 3]; }

        private float LightOf(Part p) { return p == Part.Grass ? _sliders.Grass : p == Part.Earth || p == Part.Gravel ? _sliders.Earth : p == Part.Paving ? _sliders.Paving : p == Part.Roads ? _sliders.Roads : _sliders.Rock; }

        /// <summary>How often a texture is laid out per meter when the slider for its size is used. The bumps of cliffs and sand are one texture, which follows the cliffs.</summary>
        private float Sized(Slot s, float often) { return often / _sliders.Sizes.Of(s.Part); }

        /// <summary>What a slot should show with the choices and sliders of this moment.</summary>
        private Recipe Want(Slot s)
        {
            string from = From(s.Part);
            Recipe r = new Recipe { From = from, Source = s.Own, Kind = None, Often = Sized(s, OwnOften(s)), Look = GroundPaint.Look.Plain };
            bool finished = false;
            if (IsTheme(from))
            {
                // Still on its way, so what is there now stays.
                if (!Ready(s, from)) return s.Made;
                if (s.Loaded != null)
                {
                    r.Source = s.Loaded;
                    if (s.Often != null) r.Often = Sized(s, _known[from].Number(s.Often, OwnOften(s)));
                    finished = _known[from].Texture(s.Field).Finished;
                }
            }
            if (s.Largest == 0 || _paint == null) return r;

            int largest = _high && !_small ? s.Largest : s.Largest / 2;
            GroundPaint.Look look = new GroundPaint.Look { Detail = _sliders.Detail, Light = LightOf(s.Part), Dry = s.Part == Part.Grass ? _sliders.Dry : 0f };
            bool natural = from == Parts.Natural, ours = natural && s.Natural != GroundPaint.Given;
            look.Calm = natural && !ours;
            // The recommended ground and what is made from it already have their patches.
            if (finished) look.Even = s.Part == Part.Rock ? 0f : 1f - _sliders.Variety;
            else if (ours || s.Loose && from != Parts.Map) look.Variety = _sliders.Variety;
            if (ours) return new Recipe { From = from, Source = s.Own, Kind = s.Natural, Size = largest, Copies = 1, Often = Sized(s, 1f / GroundPaint.Meters(s.Natural)), Look = look };
            // A few themes lack the smaller copies, and without them the ground would flicker in the distance.
            Texture2D plain = r.Source as Texture2D;
            if (r.Source == null || look.Same(GroundPaint.Look.Plain) && (from == Parts.Map || plain == null || plain.mipmapCount > 1)) return r;
            r.Kind = GroundPaint.Given;
            r.Look = look;
            r.Copies = look.Variety > 0f ? GroundPaint.Copies(r.Source.width, largest, r.Often) : 1;
            r.Size = r.Copies > 1 ? largest : Mathf.Clamp(Mathf.ClosestPowerOfTwo(r.Source.width), 256, largest);
            r.Often /= r.Copies;
            return r;
        }

        private void Make(Slot s, Recipe r, bool rough)
        {
            RenderTexture painted = s.Painted, draft = s.Draft;
            if (r.Kind == None) { s.Shown = r.Source; s.Painted = s.Draft = null; }
            else if (rough) { s.Shown = s.Draft = draft = _paint.Paint(s.Draft, r.Kind, r.Size / 2, r.Source, r.Copies, r.Look); }
            else { s.Shown = s.Painted = painted = _paint.Paint(s.Painted, r.Kind, r.Size, r.Source, r.Copies, r.Look); s.Draft = null; }
            s.Made = r;
            Write();
            // Only now nothing shows these any more.
            if (s.Painted == null) GroundPaint.Remove(painted);
            if (s.Draft == null) GroundPaint.Remove(draft);
            Drop(ref s.Before);
            if (s.Loaded != null && s.Loaded != r.Source) { Drop(ref s.Loaded); s.LoadedFrom = null; }
        }

        private static void Drop(ref Texture2D t)
        {
            if (t != null) UnityEngine.Object.Destroy(t);
            t = null;
        }

        /// <summary>Hands everything to the shaders in one go, so that a texture never shows with the size of another.</summary>
        private void Write()
        {
            for (int i = 0; i < _numbers.Length; i++) _next[i] = _numbers[i].Own;
            float light = 1f;
            foreach (Slot s in _slots)
            {
                Texture t = _hidden ? s.Own : s.Shown;
                if (t != s.Set) { Shader.SetGlobalTexture(s.Id, t); s.Set = t; }
                _given[(int)s.Part] = _hidden ? Parts.Map : s.Made.From;
                if (_hidden) continue;
                if (s.Place != None) _next[s.Place >> 2][s.Place & 3] = s.Made.Often;
                if (s.Part == Part.Grass && s.Made.Kind != None) light = s.Made.Look.Light;
            }
            for (int i = 0; i < _numbers.Length; i++)
            {
                Number n = _numbers[i];
                string from = _given[(int)Owner[i]];
                Theme theme = IsTheme(from) && Fields[i] != null && _known[from].Numbers(Fields[i]) != null ? _known[from] : null;
                if (i >= Clean && theme != null)
                {
                    float[] color = theme.Numbers(Fields[i]);
                    Shader.SetGlobalColor(n.Id, new Color(color[0], color[1], color[2], n.Own.w));
                }
                else
                {
                    if (i >= Pollution && i < Clean && !_hidden)
                    {
                        float[] change = Added(i, from, theme, _given[(int)Part.Grass], i == Forest ? _sliders.Forest : _sliders.Fertile);
                        _next[i] = new Vector4(change[0] * light, change[1] * light, change[2] * light, _next[i].w);
                    }
                    Shader.SetGlobalVector(n.Id, _next[i]);
                }
                // Unity stores a color in another way than it is given.
                n.Seen = Shader.GetGlobalVector(n.Id);
            }
        }

        /// <summary>What to add to the grass for one of the numbers above, in plain light.</summary>
        /// <param name="from">Where the color comes from.</param>
        /// <param name="theme">What was read from there, or null when it is no theme.</param>
        /// <param name="grass">Where the grass comes from.</param>
        private float[] Added(int i, string from, Theme theme, string grass, Soil soil)
        {
            float[] color = theme == null ? null : theme.Numbers(Fields[i]);
            Vector3 v = color != null ? new Vector3(color[0], color[1], color[2]) : from == Parts.Natural ? Changes[i] : (Vector3)_numbers[i].Own;
            float[] added = { v.x, v.y, v.z };
            // Polluted ground always comes with its grass.
            if (i == Pollution) return added;
            // What a theme does not say is the map's own, and that was made for the map's own grass.
            string source = color != null || from == Parts.Natural ? from : Parts.Map;
            soil.Change(added, source == grass ? null : GrassOf(source), source == grass && !soil.Moved ? null : GrassOf(grass), i != Field);
            return added;
        }

        /// <summary>For a picture: what fertile land or trees add to the grass from another source.</summary>
        public float[] Added(Part part, string from, Theme theme, string grass, Soil soil) { return Added(part == Part.Forest ? Forest : Fertility, from, theme, grass, soil); }

        private int SourceLimit { get { return Math.Min(_maxTextureSize, _high && !_small ? 4096 : 2048); } }

        private bool Ready(Slot slot, string from)
        {
            if (slot.LoadedFrom != from) return false;
            ThemeTexture source = _known[from].Texture(slot.Field);
            return source == null || slot.LoadedLevel == Level(source, SourceLimit);
        }

        // Some workshop files have only the full-size image. Do not allocate it if it cannot fit.
        private static int Level(ThemeTexture t, int limit)
        {
            int level = t.LevelFor(limit);
            return Math.Max(t.Wide(level), t.High(level)) > limit ? None : level;
        }

        private void StartLoading()
        {
            foreach (Slot s in _slots)
            {
                string from = From(s.Part);
                if (!IsTheme(from) || Ready(s, from)) continue;
                Theme theme;
                if (_again.Contains(from) || !_known.TryGetValue(from, out theme)) theme = null;
                if (theme == null && Themes.PathOf(from, Folders) == null) { Break(from, "The file is gone."); continue; }
                Load l = new Load { Slot = s, From = from, Theme = theme, AsksGrass = (s.Part == Part.Grass || !s.Textured) && !_grass.ContainsKey(from) };
                // The largest ones have 8192 pixels, which nobody can see from the game's camera.
                int most = SourceLimit;
                l.Job = new Job(delegate { Read(l, Folders, most); });
                _load = l;
                return;
            }
        }

        /// <summary>Runs beside the game.</summary>
        private static void Read(Load l, ThemeFolders folders, int most)
        {
            using (PackageReader r = new PackageReader())
            {
                if (l.Theme == null) l.Theme = Themes.Read(r, l.From, folders);
                if (l.Theme == null) throw new InvalidOperationException("There is no map theme in it.");
                if (l.AsksGrass) l.Grass = AverageGrass(r, l.Theme);
                ThemeTexture t = l.Texture = l.Theme.Texture(l.Slot.Field);
                if (t == null) return;
                l.Level = Level(t, most);
                if (l.Level == None) return;
                r.Open(t.File);
                l.Complete = t.Complete;
                l.Bytes = l.Complete ? t.BytesFrom(l.Level) : t.Bytes(l.Level);
                // Not in memory that the game would have to clean up afterwards, because it stops for that.
                l.Data = Marshal.AllocHGlobal(l.Bytes);
                byte[] some = new byte[65536];
                for (int done = 0; done < l.Bytes; done += some.Length)
                {
                    int n = Math.Min(some.Length, l.Bytes - done);
                    r.Copy(t.Offset(l.Level) + done, some, 0, n);
                    Marshal.Copy(some, 0, new IntPtr(l.Data.ToInt64() + done), n);
                }
            }
        }

        /// <summary>The average of a theme's grass as red, green, blue and height, or null when it has none. Can run beside the game.</summary>
        public static float[] AverageGrass(PackageReader r, Theme theme)
        {
            ThemeTexture t = theme.Texture(GrassField);
            if (t == null) return null;
            GroundSample s = new GroundSample();
            byte[] space = GroundSample.Space();
            r.Open(t.File);
            // A small copy of all of it, or a piece when there are no smaller copies.
            s.Read(r, t, space, 1f, 1000f);
            if (s.Meters <= 0f) s.Read(r, t, space, 1f, 0f);
            return s.Meters > 0f ? GroundPicture.Average(s.Pixels, s.Width * s.Height) : null;
        }

        /// <summary>False for a theme whose grass has not been read. A picture then reads it, and hands it over with Know.</summary>
        public bool Knows(string from) { return !IsTheme(from) || _grass.ContainsKey(from); }

        public void Know(string from, float[] grass) { _grass[from] = grass; }

        /// <summary>The average of the grass that comes from a source, or null for a theme that has not been read.</summary>
        private float[] GrassOf(string from)
        {
            float[] average;
            bool known = _grass.TryGetValue(from, out average);
            if (average != null || !known && IsTheme(from)) return average;
            // A mix that has no grass leaves the map's own there.
            if (IsTheme(from)) return GrassOf(Parts.Map);
            Texture own = Array.Find(_slots, delegate(Slot s) { return s.Part == Part.Grass; }).Own;
            if (own == null) return null;
            if (from == Parts.Map || _paint == null) average = Average(own);
            else
            {
                RenderTexture natural = _paint.Paint(null, GroundPaint.Grass, 512, own, 1, GroundPaint.Look.Plain);
                average = Average(natural);
                GroundPaint.Remove(natural);
            }
            _grass[from] = average;
            return average;
        }

        /// <summary>The average of a texture. The graphics card has to finish its work first, so ask only when it is needed.</summary>
        private static float[] Average(Texture t)
        {
            const int size = 16;
            RenderTexture active = RenderTexture.active, small = RenderTexture.GetTemporary(size, size, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            Texture2D copy = new Texture2D(size, size, TextureFormat.RGBA32, false);
            bool srgb = GL.sRGBWrite;
            try
            {
                GL.sRGBWrite = true;
                Graphics.Blit(t, small);
                RenderTexture.active = small;
                copy.ReadPixels(new Rect(0, 0, size, size), 0, 0, false);
                return GroundPicture.Average(copy.GetRawTextureData(), size * size);
            }
            finally
            {
                RenderTexture.active = active;
                GL.sRGBWrite = srgb;
                UnityEngine.Object.Destroy(copy);
                RenderTexture.ReleaseTemporary(small);
            }
        }

        private void TakeIn()
        {
            Load l = _load;
            _load = null;
            try
            {
                Slot s = l.Slot;
                // A different theme or quality can have been selected while the file was being read.
                if (From(s.Part) != l.From) return;
                if (l.Texture != null && l.Level != Level(l.Texture, SourceLimit)) return;
                if (l.Job.Problem != null) { Break(l.From, l.Job.Problem.Message); return; }
                _known[l.From] = l.Theme;
                if (l.AsksGrass) _grass[l.From] = l.Grass;
                _again.Remove(l.From);
                Texture2D t = null;
                if (l.Level == None) _log("No texture level fits within " + SourceLimit + " pixels for " + s.Field + ". Using the map's own.");
                else if (l.Texture != null)
                {
                    try
                    {
                        TextureFormat format = Format(l.Texture.Packing);
                        if (!SystemInfo.SupportsTextureFormat(format)) throw new NotSupportedException(format.ToString());
                        t = new Texture2D(l.Texture.Wide(l.Level), l.Texture.High(l.Level), format, l.Complete, l.Texture.Linear);
                        t.name = "CS1_Visuals " + s.Field;
                        t.wrapMode = TextureWrapMode.Repeat;
                        t.filterMode = FilterMode.Trilinear;
                        t.anisoLevel = 8;
                        t.LoadRawTextureData(l.Data, l.Bytes);
                        t.Apply(false, true);
                    }
                    catch (Exception e) { Drop(ref t); Break(l.From, e.Message); return; }
                }
                if (s.Loaded != null && s.Loaded == s.Made.Source) s.Before = s.Loaded; else Drop(ref s.Loaded);
                s.LoadedFrom = l.From;
                s.LoadedLevel = l.Level;
                s.Loaded = t;
            }
            finally { Free(l); }
        }

        private static TextureFormat Format(Packing p) { return p == Packing.BC7 ? TextureFormat.BC7 : p == Packing.DXT5 ? TextureFormat.DXT5 : TextureFormat.DXT1; }

        private static void Free(Load l)
        {
            if (l.Data != IntPtr.Zero) Marshal.FreeHGlobal(l.Data);
            l.Data = IntPtr.Zero;
        }

        private void Break(string from, string why)
        {
            _broken.Add(from);
            _log((from == Parts.Recommended ? "The recommended ground" : "The map theme " + from) + " cannot be used. " + why);
        }

        /// <summary>The color of the map's own water, as plain light.</summary>
        public float[] OwnWater { get { Vector4 v = _numbers[Clean].Own; return new float[] { v.x, v.y, v.z }; } }

        /// <summary>A color from a theme the way the shaders get it, or null without one.</summary>
        public static float[] InPlainLight(float[] color)
        {
            if (color == null) return null;
            Color c = new Color(color[0], color[1], color[2]).linear;
            return new float[] { c.r, c.g, c.b };
        }

        /// <summary>Copies a piece of natural ground or of the map's own into the memory of the PC, for a picture in the panel.</summary>
        /// <param name="field">What a theme calls the texture.</param>
        public void Sample(string field, bool natural, GroundSample to)
        {
            to.Meters = 0f;
            Slot s = Array.Find(_slots, delegate(Slot x) { return x.Field == field; });
            if (s == null || s.Own == null) return;
            const int width = GroundSample.Most;
            int kind = natural && _paint != null ? s.Natural : None, size = kind == GroundPaint.Grass ? 4 * width : kind == GroundPaint.Earth ? 2 * width : width;
            float often = OwnOften(s);
            to.Meters = kind > GroundPaint.Given ? GroundPaint.Meters(kind) * width / size : often > 0f ? 1f / often : 16f;
            to.Cut = size > width;
            to.Width = to.Height = width;
            to.Directions = s.Part == Part.Water;
            RenderTexture active = RenderTexture.active, t = null;
            Texture2D copy = null;
            bool srgb = GL.sRGBWrite;
            try
            {
                if (kind == None)
                {
                    t = RenderTexture.GetTemporary(width, width, 0, RenderTextureFormat.ARGB32, to.Directions ? RenderTextureReadWrite.Linear : RenderTextureReadWrite.sRGB);
                    GL.sRGBWrite = !to.Directions;
                    Graphics.Blit(s.Own, t);
                }
                else t = _paint.Paint(null, kind, size, s.Own, 1, new GroundPaint.Look { Detail = 1f, Light = 1f, Variety = kind == GroundPaint.Given ? 0f : 1f, Calm = kind == GroundPaint.Given });
                copy = new Texture2D(width, width, TextureFormat.RGBA32, false, to.Directions);
                RenderTexture.active = t;
                copy.ReadPixels(new Rect(0, 0, width, width), 0, 0, false);
                to.Pixels = copy.GetRawTextureData();
            }
            finally
            {
                RenderTexture.active = active;
                GL.sRGBWrite = srgb;
                if (copy != null) UnityEngine.Object.Destroy(copy);
                if (t != null && kind == None) RenderTexture.ReleaseTemporary(t); else GroundPaint.Remove(t);
            }
        }

        /// <summary>Gives the map its own ground back.</summary>
        public void Remove()
        {
            _hidden = true;
            _dirty = false;
            if (!External) Write();
            if (_load != null) { _load.Job.Wait(); Free(_load); _load = null; }
            foreach (Slot s in _slots)
            {
                GroundPaint.Remove(s.Painted);
                GroundPaint.Remove(s.Draft);
                s.Painted = s.Draft = null;
                Drop(ref s.Loaded);
                Drop(ref s.Before);
            }
            if (_paint != null) _paint.Destroy();
        }
    }
}
