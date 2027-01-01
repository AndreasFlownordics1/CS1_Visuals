using System;
using System.Collections.Generic;
using System.IO;
using System.Xml.Serialization;

namespace CS1Visuals
{
    /// <summary>Everything the player can choose.</summary>
    public class Settings
    {
        public const int CurrentVersion = 7;

        public class Entry
        {
            [XmlAttribute] public string Name;
            [XmlAttribute] public float Value;
        }

        /// <summary>A look the player has saved. An empty slot has no sliders.</summary>
        public class SavedLook
        {
            public Entry[] Sliders;
            public string Lut = "";
        }

        /// <summary>Where one part of the ground comes from in one city, or in a mix. Never changed, only replaced.</summary>
        public class GroundChoice
        {
            [XmlAttribute] public string City, Part, From;
        }

        /// <summary>A ground that the player has put together from several themes and given a name. Never changed, only replaced.</summary>
        public class Mix
        {
            [XmlAttribute] public string Name;
            public GroundChoice[] Ground;
            /// <summary>Those for the parts of the ground, or null in a mix from before version 6. Mixes from before 0.32.0 have none for sizes.</summary>
            public Entry[] Sliders;

            public string From(Part p)
            {
                string part = p.ToString();
                foreach (GroundChoice c in Ground) if (c.Part == part) return c.From;
                return Parts.Automatic;
            }
        }

        public const int Slots = 3;

        public int Version = CurrentVersion;
        public string Look = Looks.Default;
        public string Quality = "High";
        /// <summary>Game, Clear, Fog or Rain.</summary>
        public string Weather = "Game";
        /// <summary>The frame rate to protect: 30, 45, 60, or 0 for off.</summary>
        public int SmoothFps = 30;
        public bool OwnTime;
        /// <summary>The chosen color table, or empty for the one the game uses.</summary>
        public string Lut = "";
        /// <summary>A picture of a sky for the day, or empty for the game's own sky.</summary>
        public string Sky = "";
        /// <summary>One for the night, Living for the game's own, or empty for the same as by day.</summary>
        public string NightSky = "";

        public SavedLook[] MyLooks = new SavedLook[] { new SavedLook(), new SavedLook(), new SavedLook() };

        public bool HasPosition;
        public float PanelX, PanelY;
        public bool HasButtonPosition;
        public float ButtonX, ButtonY;
        public bool ShowButton = true;
        public string Shortcut = "Ctrl+Shift+V";

        /// <summary>Farther away these change nothing. The game looks no farther for people and vehicles, and draws each square of buildings and roads as one simple model.</summary>
        public const float MostPeople = 1200f, MostVehicles = 5000f, MostSquares = 1000f, MostDistance = 10000f;
        /// <summary>When the simple model takes over. 0 keeps the game's own distance, stretched by the Distance page.</summary>
        public float LodTrees, LodPeople, PeopleMax, MinBuildings, MinProps, MinRoads, MinVehicles, DecalFade;
        /// <summary>Share of the farthest distance at which buildings, roads, vehicles and props become simple. 100 leaves that as the game has it.</summary>
        public float LodBuildings = 100, LodRoads = 100, LodVehicles = 100, LodProps = 100;
        /// <summary>Glass and other transparent models. LOD models cannot show that, so the full model stays this far.</summary>
        public float GlassBuildings = 1000, GlassBuildingMin = 100, GlassBuildingLod = 25;
        public float GlassProps = 1000, GlassPropMin = 100, GlassPropShare = 100, GlassPropLod = 25;

        /// <summary>The city that From and Take are about. Each keeps its own ground, because a theme that suits one map can look odd on another.</summary>
        [XmlIgnore] public string City = "";
        /// <summary>What has been chosen in all cities. Parts that follow the map are left out.</summary>
        public GroundChoice[] Ground = new GroundChoice[0];
        /// <summary>The player's own mixes, sorted by name. Every city can use them.</summary>
        public Mix[] Mixes = new Mix[0];

        private float[] _values = new float[Params.All.Length];
        private readonly bool[] _read = new bool[Params.All.Length];

        public Settings() { foreach (Param p in Params.All) _values[(int)p.Id] = p.Game; }

        [XmlIgnore]
        public float this[P id]
        {
            get { return _values[(int)id]; }
            set { _values[(int)id] = Params.Get(id).Snap(value); }
        }

        /// <summary>The sliders by name, so the file survives new or removed sliders.</summary>
        public Entry[] Sliders
        {
            get { return Array.ConvertAll(Params.All, delegate(Param p) { return new Entry { Name = p.Id.ToString(), Value = this[p.Id] }; }); }
            set
            {
                if (value == null) return;
                foreach (Entry e in value)
                {
                    Param p = Named(e);
                    if (p == null) continue;
                    this[p.Id] = e.Value;
                    _read[(int)p.Id] = true;
                }
            }
        }

        /// <summary>The slider that an entry is about, or null when this version has none with that name.</summary>
        private static Param Named(Entry e)
        {
            // Version 0.9 had another name for Pale sky.
            string name = e == null ? null : e.Name == "SkyBlue" ? "PaleSky" : e.Name;
            return Array.Find(Params.All, delegate(Param x) { return x.Id.ToString() == name; });
        }

        /// <summary>What the sliders make of a part that is only a color on the grass.</summary>
        public Soil SoilOf(Part p)
        {
            P[] s = Params.SoilOf(p);
            return s == null ? Soil.Plain : new Soil { Strength = this[s[0]] / 100f, Light = this[s[1]] / 100f, Color = this[s[2]] / 100f, Warmth = this[s[3]] / 100f };
        }

        /// <summary>How large the sliders make the textures of the ground.</summary>
        public Sizes Sizes { get { return SizesFrom(delegate(P id) { return this[id]; }); } }

        /// <summary>The same for a mix. One without sizes was made when every texture had its own.</summary>
        public static Sizes SizesOf(Mix mix) { return SizesFrom(delegate(P id) { return InMix(mix, id); }); }

        private static Sizes SizesFrom(Func<P, float> value)
        {
            return new Sizes
            {
                Grass = value(P.GrassSize) / 100f, Earth = value(P.EarthSize) / 100f, Gravel = value(P.GravelSize) / 100f, Paving = value(P.PavingSize) / 100f,
                Rock = value(P.RockSize) / 100f, Sand = value(P.SandSize) / 100f, Ore = value(P.OreSize) / 100f, Oil = value(P.OilSize) / 100f
            };
        }

        private static float InMix(Mix mix, P id)
        {
            Param p = Params.Get(id);
            Entry e = mix.Sliders == null ? null : Array.Find(mix.Sliders, delegate(Entry x) { return Named(x) == p; });
            return e == null ? p.Game : p.Snap(e.Value);
        }

        /// <summary>Recommended, Natural, Map, the key of a theme, or Automatic.</summary>
        public string From(Part p)
        {
            string part = p.ToString();
            foreach (GroundChoice c in Ground) if (c.Part == part && c.City == City) return c.From;
            return Parts.Automatic;
        }

        public void Take(Part p, string from)
        {
            List<GroundChoice> all = new List<GroundChoice>(Ground);
            string part = p.ToString();
            all.RemoveAll(delegate(GroundChoice c) { return c.Part == part && c.City == City; });
            if (from != Parts.Automatic) all.Add(new GroundChoice { City = City, Part = part, From = from });
            Ground = all.ToArray();
        }

        public Mix FindMix(string name) { return Array.Find(Mixes, delegate(Mix m) { return string.Equals(m.Name, name, StringComparison.OrdinalIgnoreCase); }); }

        /// <summary>Keeps a ground with its colors and sizes under a name. One with the same name is replaced.</summary>
        public void SaveMix(string name, Func<Part, string> from)
        {
            List<Mix> all = new List<Mix>(Array.FindAll(Mixes, delegate(Mix m) { return !string.Equals(m.Name, name, StringComparison.OrdinalIgnoreCase); }));
            all.Add(new Mix
            {
                Name = name,
                Ground = Array.ConvertAll<Part, GroundChoice>(Parts.All, delegate(Part p) { return new GroundChoice { Part = p.ToString(), From = from(p) }; }),
                Sliders = Array.FindAll(Sliders, delegate(Entry e) { return Params.IsOfPart(Named(e).Id); })
            });
            all.Sort(delegate(Mix a, Mix b) { return string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase); });
            Mixes = all.ToArray();
        }

        /// <summary>Forgets a mix. A city that uses its ground keeps it.</summary>
        public void DropMix(string name) { Mixes = Array.FindAll(Mixes, delegate(Mix m) { return m.Name != name; }); }

        /// <summary>Gives this city the ground of a mix.</summary>
        public void UseMix(Mix mix)
        {
            foreach (Part p in Parts.All) Take(p, mix.From(p));
            Sliders = mix.Sliders;
            foreach (Param p in Params.All) if (Params.IsSize(p.Id)) this[p.Id] = InMix(mix, p.Id);
        }

        /// <summary>Whether the sliders are where a mix has them.</summary>
        public bool HasSliders(Mix mix)
        {
            return Sizes.Equals(SizesOf(mix)) && (mix.Sliders == null || Array.TrueForAll(mix.Sliders, delegate(Entry e) { Param p = Named(e); return p == null || this[p.Id] == p.Snap(e.Value); }));
        }

        public Settings Clone()
        {
            Settings s = (Settings)MemberwiseClone();
            s._values = (float[])_values.Clone();
            // Saved looks are replaced, never changed, so copying the slots is enough.
            s.MyLooks = (SavedLook[])MyLooks.Clone();
            return s;
        }

        /// <summary>Takes over where things are and how the panel opens. Undo must not change those.</summary>
        public void KeepSetup(Settings o)
        {
            HasPosition = o.HasPosition; PanelX = o.PanelX; PanelY = o.PanelY;
            HasButtonPosition = o.HasButtonPosition; ButtonX = o.ButtonX; ButtonY = o.ButtonY;
            ShowButton = o.ShowButton; Shortcut = o.Shortcut;
        }

        /// <summary>Back to a first start, except for saved looks and mixes and how the panel opens.</summary>
        public void ResetChoices()
        {
            Settings fresh = Defaults();
            Look = fresh.Look; Quality = fresh.Quality; Weather = fresh.Weather; SmoothFps = fresh.SmoothFps; OwnTime = fresh.OwnTime; Lut = fresh.Lut; Sky = fresh.Sky; NightSky = fresh.NightSky;
            _values = fresh._values;
            Ground = fresh.Ground;
            CopyLod(fresh);
        }

        /// <summary>Puts the distances for level of detail back to the game's own.</summary>
        public void ResetLod() { CopyLod(Defaults()); RepairLod(); }

        /// <summary>The value Reset goes back to.</summary>
        public float Normal(P id) { return Params.Get(id).PartOfLook ? LookValue(id) : Params.Get(id).Game; }

        public static string SlotName(int slot) { return "My preset " + (slot + 1); }

        public bool HasLook(int slot) { return MyLooks[slot].Sliders != null; }

        /// <summary>Saves the look sliders in a slot and makes it the current look.</summary>
        public void SaveLook(int slot)
        {
            SavedLook saved = new SavedLook();
            saved.Sliders = Array.FindAll(Sliders, delegate(Entry e) { return Array.Exists(Params.All, delegate(Param p) { return p.PartOfLook && p.Id.ToString() == e.Name; }); });
            saved.Lut = Lut;
            MyLooks[slot] = saved;
            Look = SlotName(slot);
        }

        public void UseLook(int slot)
        {
            Look = SlotName(slot);
            Lut = NormalLut;
            foreach (Param p in Params.All) if (p.PartOfLook) this[p.Id] = LookValue(p.Id);
        }

        /// <summary>Empties a slot. The picture stays as it is.</summary>
        public void ClearLook(int slot)
        {
            MyLooks[slot] = new SavedLook();
            if (Look == SlotName(slot)) Look = Looks.Default;
        }

        /// <summary>The color table that belongs to the current look.</summary>
        public string NormalLut
        {
            get
            {
                for (int i = 0; i < Slots; i++) if (Look == SlotName(i) && HasLook(i)) return MyLooks[i].Lut ?? "";
                return Looks.Get(Look).Lut;
            }
        }

        /// <summary>A newly chosen table is used in full, whatever the look does with its own.</summary>
        public void ChooseLut(string key)
        {
            Lut = key;
            if (key == NormalLut) Reset(P.ColorTable); else this[P.ColorTable] = 100;
        }

        private float LookValue(P id)
        {
            for (int i = 0; i < Slots; i++)
            {
                if (Look != SlotName(i) || !HasLook(i)) continue;
                Entry e = Array.Find(MyLooks[i].Sliders, delegate(Entry x) { return x != null && x.Name == id.ToString(); });
                if (e != null) return Params.Get(id).Snap(e.Value);
                // A preset from before there were switches is without sprites too, like all others.
                return Params.Get(id).Unit == Unit.Switch ? Looks.Get(Looks.Default)[id] : Params.Get(id).Game;
            }
            return Looks.Get(Look)[id];
        }

        public bool IsNormal(P id) { return id == P.Time ? !OwnTime : Math.Abs(this[id] - Normal(id)) < 0.001f; }

        public void Reset(P id)
        {
            if (id != P.Time) { this[id] = Normal(id); return; }
            // Then the city's own clock says what time it is, and it has its own pace.
            OwnTime = false;
            this[P.TimeLapse] = 0;
        }

        // Null when the file does not say. Then all its values stay.
        private string[] _own;

        /// <summary>The names of what the player has changed in the current look, for the file. The rest gets the look's new values when the mod is updated.</summary>
        public string Own
        {
            get
            {
                List<string> names = new List<string>();
                bool lut = Lut != NormalLut;
                if (lut) names.Add("Lut");
                foreach (Param p in Params.All) if (p.PartOfLook && (!IsNormal(p.Id) || lut && p.Id == P.ColorTable)) names.Add(p.Id.ToString());
                return string.Join(" ", names.ToArray());
            }
            set { _own = value.Split(' '); }
        }

        /// <summary>Only for files from before version 4. They said whether anything was changed, but not what.</summary>
        public bool Adjusted { get { return LookAdjusted; } set { if (!value) _own = new string[0]; } }
        public bool ShouldSerializeAdjusted() { return false; }

        private bool IsOwn(string name) { return _own == null || Array.IndexOf(_own, name) >= 0; }

        /// <summary>True when a slider that belongs to the look has been moved.</summary>
        public bool LookAdjusted { get { return Lut != NormalLut || Array.Exists(Params.All, delegate(Param p) { return p.PartOfLook && !IsNormal(p.Id); }); } }

        public bool SameChoices(Settings o)
        {
            for (int i = 0; i < _values.Length; i++) if (_values[i] != o._values[i]) return false;
            for (int i = 0; i < Slots; i++) if (MyLooks[i] != o.MyLooks[i]) return false;
            if (Mixes.Length != o.Mixes.Length) return false;
            for (int i = 0; i < Mixes.Length; i++) if (Mixes[i] != o.Mixes[i]) return false;
            foreach (Part p in Parts.All) if (From(p) != o.From(p)) return false;
            return Look == o.Look && Lut == o.Lut && Sky == o.Sky && NightSky == o.NightSky && Quality == o.Quality && OwnTime == o.OwnTime && Weather == o.Weather && SmoothFps == o.SmoothFps && SameLod(o);
        }

        public bool SameLod(Settings o)
        {
            return LodTrees == o.LodTrees && LodPeople == o.LodPeople && PeopleMax == o.PeopleMax && MinBuildings == o.MinBuildings && MinProps == o.MinProps && MinRoads == o.MinRoads && MinVehicles == o.MinVehicles && DecalFade == o.DecalFade
                && LodBuildings == o.LodBuildings && LodRoads == o.LodRoads && LodVehicles == o.LodVehicles && LodProps == o.LodProps
                && GlassBuildings == o.GlassBuildings && GlassBuildingMin == o.GlassBuildingMin && GlassBuildingLod == o.GlassBuildingLod
                && GlassProps == o.GlassProps && GlassPropMin == o.GlassPropMin && GlassPropShare == o.GlassPropShare && GlassPropLod == o.GlassPropLod;
        }

        private void CopyLod(Settings o)
        {
            LodTrees = o.LodTrees; LodPeople = o.LodPeople; PeopleMax = o.PeopleMax; MinBuildings = o.MinBuildings; MinProps = o.MinProps; MinRoads = o.MinRoads; MinVehicles = o.MinVehicles; DecalFade = o.DecalFade;
            LodBuildings = o.LodBuildings; LodRoads = o.LodRoads; LodVehicles = o.LodVehicles; LodProps = o.LodProps;
            GlassBuildings = o.GlassBuildings; GlassBuildingMin = o.GlassBuildingMin; GlassBuildingLod = o.GlassBuildingLod;
            GlassProps = o.GlassProps; GlassPropMin = o.GlassPropMin; GlassPropShare = o.GlassPropShare; GlassPropLod = o.GlassPropLod;
        }

        /// <summary>Puts every choice back in range. A hand-edited or damaged file must not break the picture.</summary>
        public void Repair()
        {
            SavedLook[] slots = new SavedLook[Slots];
            for (int i = 0; i < Slots; i++) slots[i] = (MyLooks != null && i < MyLooks.Length ? MyLooks[i] : null) ?? new SavedLook();
            MyLooks = slots;
            bool mine = false;
            for (int i = 0; i < Slots; i++)
            {
                // Until version 3 they had another name.
                if (Look == "My look " + (i + 1)) Look = SlotName(i);
                mine |= HasLook(i) && Look == SlotName(i);
            }
            if (!mine && !Looks.Exists(Look)) Look = Looks.Default;
            float smog = this[P.Smog];
            // The look can have new values, and a slider can be newer than the file. Only what the player has changed stays.
            if (!IsOwn("Lut")) Lut = NormalLut;
            foreach (Param p in Params.All) if (p.PartOfLook && !(_read[(int)p.Id] && IsOwn(p.Id.ToString()))) this[p.Id] = LookValue(p.Id);
            if (Quality != "Light" && Quality != "Balanced") Quality = "High";
            if (Weather != "Game" && Weather != "Clear" && Weather != "Fog" && Weather != "Rain") Weather = "Game";
            if (SmoothFps != 0 && SmoothFps != 30 && SmoothFps != 45 && SmoothFps != 60) SmoothFps = 30;
            if (Lut == null) Lut = "";
            if (!OwnTime) this[P.TimeLapse] = 0;
            if (Sky == null) Sky = "";
            if (NightSky == null) NightSky = "";
            Ground = Array.FindAll(Ground ?? new GroundChoice[0], delegate(GroundChoice c) { return c != null && c.City != null && c.From != null; });
            Mixes = Array.FindAll(Mixes ?? new Mix[0], delegate(Mix m) { return m != null && !string.IsNullOrEmpty(m.Name) && m.Ground != null; });
            foreach (Mix m in Mixes) m.Ground = Array.FindAll(m.Ground, delegate(GroundChoice c) { return c != null && c.Part != null && c.From != null; });
            if (Shortcut == null) Shortcut = "Ctrl+Shift+V";
            PanelX = Finite(PanelX); PanelY = Finite(PanelY); ButtonX = Finite(ButtonX); ButtonY = Finite(ButtonY);
            RepairLod();
            // Version 3 brought new presets. The picture from before moves to a free slot, and without one it stays in use.
            int free = Array.FindIndex(MyLooks, delegate(SavedLook l) { return l.Sliders == null; });
            if (Version < 3 && !mine && free >= 0)
            {
                SaveLook(free);
                Looks.Get(Looks.Default).CopyTo(this);
            }
            // Until version 4 pollution haze was not part of a preset. If the player moved it, that choice stays.
            if (Version < 4) this[P.Smog] = smog != Params.Get(P.Smog).Game ? smog : LookValue(P.Smog);
            // Version 5 added the distances for level of detail. An older file has none of them.
            if (Version < 5) CopyLod(Defaults());
            // Until version 6 ore and oil came with the earth, and the color of fertile land and under trees with the grass.
            if (Version < 6)
            {
                Split(Part.Earth, Part.Ore, Part.Oil);
                Split(Part.Grass, Part.Fertile, Part.Forest);
                this[P.Forest] = this[P.Fertile];
            }
            // Until version 7 gravel came with the earth too.
            if (Version < 7) Split(Part.Earth, Part.Gravel);
            Version = CurrentVersion;
        }

        /// <summary>Gives new parts what every city and mix has for the part they were in before.</summary>
        private void Split(Part before, params Part[] more)
        {
            Ground = Split(Ground, before, more);
            foreach (Mix m in Mixes) m.Ground = Split(m.Ground, before, more);
        }

        private static GroundChoice[] Split(GroundChoice[] ground, Part before, Part[] more)
        {
            List<GroundChoice> all = new List<GroundChoice>(ground);
            foreach (GroundChoice c in ground)
                if (c.Part == before.ToString()) foreach (Part p in more) all.Add(new GroundChoice { City = c.City, Part = p.ToString(), From = c.From });
            return all.ToArray();
        }

        private void RepairLod()
        {
            LodTrees = Clamp(LodTrees, 0f, MostDistance);
            LodPeople = Clamp(LodPeople, 0f, MostPeople);
            PeopleMax = Clamp(PeopleMax, 0f, MostPeople);
            MinBuildings = Clamp(MinBuildings, 0f, MostSquares);
            MinProps = Clamp(MinProps, 0f, MostDistance);
            MinRoads = Clamp(MinRoads, 0f, MostSquares);
            MinVehicles = Clamp(MinVehicles, 0f, MostVehicles);
            DecalFade = Clamp(DecalFade, 0f, MostDistance);
            LodBuildings = Clamp(LodBuildings, 5f, 100f);
            LodRoads = Clamp(LodRoads, 5f, 100f);
            LodVehicles = Clamp(LodVehicles, 5f, 100f);
            LodProps = Clamp(LodProps, 5f, 100f);
            GlassBuildings = Clamp(GlassBuildings, 500f, 100000f);
            GlassBuildingMin = Clamp(GlassBuildingMin, 1f, 1000f);
            GlassBuildingLod = Clamp(GlassBuildingLod, 5f, 100f);
            GlassProps = Clamp(GlassProps, 500f, 100000f);
            GlassPropMin = Clamp(GlassPropMin, 1f, 1000f);
            GlassPropShare = Clamp(GlassPropShare, 1f, 1000f);
            GlassPropLod = Clamp(GlassPropLod, 5f, 100f);
        }

        private static float Clamp(float v, float min, float max)
        {
            v = Finite(v);
            return v < min ? min : v > max ? max : v;
        }

        private static float Finite(float v) { return float.IsNaN(v) || float.IsInfinity(v) ? 0f : v; }

        public static Settings Defaults()
        {
            Settings s = new Settings();
            Looks.Get(s.Look).CopyTo(s);
            return s;
        }

        /// <summary>Reads the file. A damaged file is kept as .bad and defaults are used.</summary>
        public static Settings Load(string path, Action<string> log)
        {
            // A crash between the two steps in Save leaves only the finished new file.
            if (!File.Exists(path) && File.Exists(path + ".new")) File.Move(path + ".new", path);
            if (!File.Exists(path)) return Defaults();
            try
            {
                using (StreamReader r = new StreamReader(path))
                {
                    Settings s = (Settings)new XmlSerializer(typeof(Settings)).Deserialize(r);
                    s.Repair();
                    return s;
                }
            }
            catch (Exception e)
            {
                log("Settings could not be read, using defaults. " + e);
                try { File.Copy(path, path + ".bad", true); } catch (IOException x) { log(x.ToString()); }
                return Defaults();
            }
        }

        /// <summary>Writes a new file first and then swaps it in, so a crash cannot leave half a file.</summary>
        public void Save(string path)
        {
            string temp = path + ".new";
            using (StreamWriter w = new StreamWriter(temp)) new XmlSerializer(typeof(Settings)).Serialize(w, this);
            if (File.Exists(path)) File.Delete(path);
            File.Move(temp, path);
        }
    }
}
