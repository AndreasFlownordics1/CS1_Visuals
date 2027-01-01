using System;
using System.Collections.Generic;
using ColossalFramework.UI;
using UnityEngine;

namespace CS1Visuals
{
    /// <summary>The page with grounds: what comes with the mod and the map, every map theme on this PC, and mixes of them. Each part can come from another one.</summary>
    public partial class Panel
    {
        /// <summary>Begins the key of a mix that the player has saved. No theme has a colon in its key.</summary>
        private const string MixKey = "mix:";
        private const int GroundsAcross = 3;
        private const float GroundsTop = 98, GroundTall = 68, GroundStep = GroundTall + 25;

        private readonly List<UIButton> _parts = new List<UIButton>();
        private readonly List<UISlicedSprite> _partDots = new List<UISlicedSprite>();
        private readonly List<Card> _grounds = new List<Card>();
        private ThemePictures _pictures;
        private UILabel _groundsAt;
        private UIPanel _pager, _groundRow, _nameRow, _groundCards, _groundFoot;
        /// <summary>The sliders below the cards: four for a part that is only a color, and the size for one with a texture.</summary>
        private readonly Dictionary<Part, UIPanel> _ownSliders = new Dictionary<Part, UIPanel>();
        private UIButton _earlier, _later, _ground, _saveName, _groundNote;
        /// <summary>The page on the Workshop that a click on the note opens, or null.</summary>
        private string _noteLink;
        private UITextField _mixName;
        /// <summary>What has been typed. The game's own line forgets that when the player clicks somewhere else.</summary>
        private string _typed = "";
        /// <summary>The mix that the player chose last, whose name is offered again after changes to it.</summary>
        private string _lastMix;
        private bool _naming, _mixLacks, _themesSeen;
        private int _part = ThemePictures.Everything, _groundPage;

        private void BuildThemes(UIPanel page)
        {
            string[] names = new string[Parts.All.Length + 1];
            names[0] = Text.AllParts;
            foreach (Part p in Parts.All) names[(int)p + 1] = p.ToString();
            Words(page, names, 2, Inner, _parts, _partDots, delegate(int i) { ShowPart(i - 1); });
            for (int i = 0; i < names.Length; i++)
            {
                int part = i - 1;
                Explain(_parts[i], delegate { return string.Format(Text.PartNow, Text.PartHelp(names[part + 1]), Short(GroundOf(part))); });
            }

            const float save = 92, name = Inner - save - Gap, row = GroundsTop - ChoiceHeight - 10;
            _groundRow = Block(page, Pad, row, Inner, ChoiceHeight);
            _ground = Field(_groundRow, 0, 0, name, delegate { return Text.GroundFieldHelp; }, delegate { OpenList(Top + row, GroundChoice()); });
            _kit.Shape(_groundRow, UiKit.Thin, UiKit.Line, name + Gap, 0, save, ChoiceHeight);
            Explain(_kit.Button(_groundRow, Text.SaveMix, 12.5f, name + Gap, 0, save, ChoiceHeight, delegate { NameMix(true); }), Text.SaveMixHelp);
            _nameRow = Block(page, Pad, row, Inner, ChoiceHeight);
            const float ok = 72, typed = Inner - ok - Gap - UiKit.IconSize - 4;
            _kit.Shape(_nameRow, UiKit.Thin, UiKit.Accent, 0, 0, typed, ChoiceHeight);
            _mixName = _kit.TextField(_nameRow, 13, 0, 0, typed, ChoiceHeight);
            _mixName.eventTextChanged += delegate(UIComponent c, string text) { _typed = text; ShowSaveName(); };
            _mixName.eventTextCancelled += delegate { if (_naming) _mixName.text = _typed; };
            Explain(_mixName, Text.MixNameHelp);
            _kit.Shape(_nameRow, UiKit.Thin, UiKit.Line, typed + Gap, 0, ok, ChoiceHeight);
            _saveName = _kit.Button(_nameRow, "", 12.5f, typed + Gap, 0, ok, ChoiceHeight, SaveMix);
            Explain(_saveName, delegate { return _controller.Settings.FindMix(_typed.Trim()) == null ? Text.SaveMixHelp : Text.ReplaceMixHelp; });
            Explain(_kit.IconButton(_nameRow, UiKit.Close, Inner - UiKit.IconSize, 1, delegate { NameMix(false); }), Text.CancelHelp);
            _nameRow.isVisible = false;

            const int down = 4;
            const float wide = 112;
            _groundCards = Block(page, Pad, GroundsTop, Inner, down * GroundStep);
            _groundCards.eventMouseWheel += delegate(UIComponent c, UIMouseEventParameter e) { e.Use(); TurnPage(e.wheelDelta > 0f ? -1 : 1); };
            _pictures = new ThemePictures(_controller.Ground, GroundsAcross * down, Mathf.RoundToInt(Third * _kit.Scale), Mathf.RoundToInt(GroundTall * _kit.Scale));
            for (int i = 0; i < GroundsAcross * down; i++)
            {
                int place = i;
                _grounds.Add(PhotoCard(_groundCards, null, "", _pictures.Picture(i), i % GroundsAcross * (Third + Gap), i / GroundsAcross * GroundStep, GroundTall, delegate { return GroundHelp(_grounds[place].Key); }, delegate { UseGround(_grounds[place].Key); }));
            }

            _groundFoot = Block(page, Pad, GroundsTop + down * GroundStep + 5, Inner, ChoiceHeight);
            _groundNote = Note(_groundFoot, wide, delegate { return _noteLink; }, delegate { return _noteLink == null ? Text.HelpThemes : _mixLacks ? Text.GetMixHelp : Text.GetThemeHelp; });
            _pager = Pager(_groundFoot, wide, TurnPage, out _groundsAt, out _earlier, out _later);

            // The size of a texture and the color that fertile land and trees leave on the grass can be adjusted too, below fewer cards.
            foreach (Part p in Parts.All)
            {
                if (Params.OfPart(p) == null) continue;
                float rows = GroundsTop + RowsOver(p) * GroundStep + 5 + ChoiceHeight + 9;
                UIPanel sliders = _ownSliders[p] = _kit.Area(page, 0, rows, Width, Content - rows);
                float y = 0;
                foreach (P id in Params.OfPart(p)) { AddRow(sliders, Params.Get(id), y); y += RowStep; }
            }
        }

        /// <summary>How many rows of cards there are above the sliders of a part.</summary>
        private static int RowsOver(Part p) { return Parts.IsColor(p) ? 2 : Params.OfPart(p) != null ? 3 : 4; }
        /// <summary>How many cards the page shows.</summary>
        private int GroundsShown { get { return _part == ThemePictures.Everything ? _grounds.Count : RowsOver((Part)_part) * GroundsAcross; } }
        private bool IsSoil { get { return _part != ThemePictures.Everything && Parts.IsColor((Part)_part); } }

        // The list with all names

        private Choice GroundChoice()
        {
            return new Choice
            {
                Lines = GroundLines,
                Used = delegate { return GroundOf(_part); },
                Help = GroundHelp,
                Take = delegate(string key) { UseGround(key); ShowPart(_part); },
                More = new string[][] { new string[] { Text.MapThemes, Controller.MapThemesThere }, new string[] { Text.ThemeMixes, Controller.ThemeMixesThere } },
                Delete = delegate(string key) { _controller.Change(delegate(Settings x) { x.DropMix(key.Substring(MixKey.Length)); }); }
            };
        }

        private List<Line> GroundLines()
        {
            List<Line> all = new List<Line>();
            string heading = null;
            foreach (string key in GroundKeys())
            {
                string kind = key.StartsWith(MixKey) ? Text.MyMixes : IsOwnGround(key) ? null : Mixes.IsMix(key) ? Text.FinishedMixes : Text.MapThemes;
                if (kind != null && kind != heading) all.Add(new Line { Name = kind });
                heading = kind;
                all.Add(new Line { Key = key, Name = GroundName(key), Own = key.StartsWith(MixKey) });
            }
            return all;
        }

        private static bool IsOwnGround(string key) { return key == Parts.Recommended || key == Parts.Natural || key == Parts.Map; }

        /// <summary>Everything there is to choose from, in the order of the cards: what comes with the mod and the map, the player's own mixes, finished ones, then every theme.</summary>
        private List<string> GroundKeys()
        {
            List<string> all = new List<string>();
            if (_controller.Ground.Recommended != null && !_controller.Ground.Broken(Parts.Recommended) && (_part == ThemePictures.Everything || _controller.Ground.Recommends((Part)_part))) all.Add(Parts.Recommended);
            if (_controller.Ground.CanPaint && (_part == ThemePictures.Everything || Parts.HasNatural((Part)_part))) all.Add(Parts.Natural);
            all.Add(Parts.Map);
            if (_part == ThemePictures.Everything) foreach (Settings.Mix m in _controller.Settings.Mixes) all.Add(MixKey + m.Name);
            if (ThemePictures.Found != null) foreach (Theme t in ThemePictures.Found) all.Add(t.Key);
            return all;
        }

        // Own mixes

        /// <summary>Asks for a name for the ground of the moment, or stops asking.</summary>
        private void NameMix(bool on)
        {
            if (_naming == on || on && _controller.Ground.External) return;
            _naming = on;
            _groundRow.isVisible = !on;
            _nameRow.isVisible = on;
            if (!on) return;
            int n = 1;
            while (_controller.Settings.FindMix(string.Format(Text.NewMix, n)) != null) n++;
            _typed = _lastMix != null && _controller.Settings.FindMix(_lastMix) != null ? _lastMix : string.Format(Text.NewMix, n);
            _mixName.text = _typed;
            ShowSaveName();
            _mixName.Focus();
        }

        private void ShowSaveName()
        {
            string name = _typed.Trim();
            _saveName.text = _controller.Settings.FindMix(name) == null ? Text.Save : Text.Replace;
            _saveName.isEnabled = name.Length > 0;
        }

        private void SaveMix()
        {
            string name = _typed.Trim();
            if (name.Length == 0) return;
            NameMix(false);
            _lastMix = name;
            // What the player sees is what the mix gets, also where nothing was chosen.
            _controller.Change(delegate(Settings x) { x.SaveMix(name, delegate(Part p) { return _controller.Ground.Resolve(p, x.From(p)); }); });
            ShowPart(ThemePictures.Everything);
        }

        /// <summary>The saved mix that the city has now, or null.</summary>
        private Settings.Mix MixInUse()
        {
            return Array.Find(_controller.Settings.Mixes, delegate(Settings.Mix m)
            {
                return _controller.Settings.HasSliders(m) && Array.TrueForAll(Parts.All, delegate(Part p) { return GoesWith(p, m.From(p)); });
            });
        }

        // Showing

        /// <summary>Shows what can be chosen for one part of the ground, on the page with the one in use.</summary>
        private void ShowPart(int part)
        {
            _part = part;
            for (int i = 0; i < _parts.Count; i++) UiKit.Choose(_parts[i], i == part + 1);
            // A mix without a name has no card. Then the first page is the one with the choices everybody knows.
            _groundPage = Mathf.Max(0, GroundKeys().IndexOf(GroundOf(part))) / GroundsShown;
            ShowGrounds();
        }

        private void TurnPage(int direction) { _groundPage += direction; ShowGrounds(); }

        private void ShowGrounds()
        {
            List<string> keys = GroundKeys();
            int shown = GroundsShown, pages = (keys.Count - 1) / shown + 1;
            _groundPage = Mathf.Clamp(_groundPage, 0, pages - 1);
            string used = GroundOf(_part);
            Soil soil = _part == ThemePictures.Everything ? Soil.Plain : _controller.Settings.SoilOf((Part)_part);
            for (int i = 0; i < _grounds.Count; i++)
            {
                int n = i < shown ? _groundPage * shown + i : keys.Count;
                Card c = _grounds[i];
                c.Button.isVisible = n < keys.Count;
                c.Key = n < keys.Count ? keys[n] : null;
                c.Name.text = c.Key == null ? "" : _kit.Fit(GroundName(c.Key), 12, Third);
                c.Choose(c.Key != null && c.Key == used);
                _pictures.Show(i, Pictured(c.Key), _part, soil, SizesWith(c.Key));
            }
            float down = shown / GroundsAcross * GroundStep;
            _kit.Put(_groundCards, Pad, GroundsTop, Inner, down);
            _kit.Put(_groundFoot, Pad, GroundsTop + down + 5, Inner, ChoiceHeight);
            foreach (KeyValuePair<Part, UIPanel> s in _ownSliders) s.Value.isVisible = _part == (int)s.Key && !_controller.Ground.External;
            _pager.isVisible = pages > 1;
            _groundsAt.text = string.Format(Text.PageOf, _groundPage + 1, pages);
            _earlier.isEnabled = _groundPage > 0;
            _later.isEnabled = _groundPage < pages - 1;
            ShowName(_ground, used == null ? Text.MixedGround : GroundName(used));

            string main = MainGround();
            _partDots[0].isVisible = false;
            foreach (Part p in Parts.All) _partDots[(int)p + 1].isVisible = !GoesWith(p, main) || IsAdjusted(p);
            ShowGroundNote();
            ShowHelp();
        }

        /// <summary>Whether a slider of this part has been moved.</summary>
        private bool IsAdjusted(Part p)
        {
            P[] sliders = Params.OfPart(p);
            return sliders != null && Array.Exists(sliders, delegate(P id) { return _controller.Settings[id] != Params.Get(id).Game; });
        }

        /// <summary>How large the textures are on a card. A mix of the player has sizes of its own.</summary>
        private Sizes SizesWith(string key) { return key != null && key.StartsWith(MixKey) ? Settings.SizesOf(_controller.Settings.FindMix(key.Substring(MixKey.Length))) : _controller.Settings.Sizes; }

        /// <summary>What a card shows. A mix has a source for each part of the picture, and what lies in the grass is shown in the one the city has.</summary>
        private string Pictured(string key)
        {
            if (key != null && _part != ThemePictures.Everything && Parts.IsInGrass((Part)_part)) return ThemePictures.Join(GroundOf((int)Part.Grass), key);
            if (key == null || !key.StartsWith(MixKey)) return key;
            Settings.Mix mix = _controller.Settings.FindMix(key.Substring(MixKey.Length));
            return ThemePictures.Join(delegate(Part p) { return _controller.Ground.Resolve(p, mix.From(p)); });
        }

        /// <summary>A line below the cards: what is wrong and how to put it right, or else how many themes there are.</summary>
        private void ShowGroundNote()
        {
            string gone = null, text;
            Theme lacks = null;
            foreach (Part p in Parts.All)
            {
                if (_part != ThemePictures.Everything && _part != (int)p) continue;
                string from = _controller.Settings.From(p);
                if (_controller.Ground.Broken(from)) gone = from;
                Theme t = FindTheme(from);
                if (t != null && t.Mixed && t.Missing.Count > 0) lacks = t;
            }
            _mixLacks = gone == null && lacks != null;
            _noteLink = null;
            List<Theme> themes = ThemePictures.Found;
            if (_controller.Ground.External) text = Text.ExternalGround;
            else if (gone != null) { text = string.Format(Text.MissingTheme, _kit.Fit(GroundName(gone), 12.5f, 100)); _noteLink = Number(gone); }
            else if (lacks != null) { text = string.Format(Text.MissingInMix, lacks.Missing.Count); _noteLink = Number(lacks.Key) ?? Number(lacks.Missing[0]); }
            else if (_part == ThemePictures.Everything && Differs()) text = Text.PartsDiffer;
            else if (themes == null) text = Text.FindingThemes;
            else
            {
                int mixes = themes.FindAll(delegate(Theme t) { return t.Mixed; }).Count;
                text = themes.Count == 0 ? Text.NoThemes : string.Format(mixes > 0 ? Text.ThemesAndMixes : Text.ThemesFound, themes.Count - mixes, mixes);
            }
            ShowNote(_groundNote, text, _controller.Ground.External || gone != null || lacks != null, _noteLink != null);
        }

        /// <summary>The number of an item on the Workshop at the start of a key or of a theme's name, or null.</summary>
        private static string Number(string key)
        {
            int n = 0;
            while (n < key.Length && char.IsDigit(key[n])) n++;
            return n > 5 ? key.Substring(0, n) : null;
        }

        private static Theme FindTheme(string key) { return ThemePictures.Found == null ? null : ThemePictures.Found.Find(delegate(Theme t) { return t.Key == key; }); }

        private bool Differs() { return _partDots.Exists(delegate(UISlicedSprite s) { return s.isVisible; }); }

        /// <summary>What a part of the ground has now. For all of them it is a saved mix, or null when they differ in another way.</summary>
        private string GroundOf(int part)
        {
            if (part != ThemePictures.Everything) return _controller.Ground.Resolve((Part)part, _controller.Settings.From((Part)part));
            string main = MainGround();
            if (Array.TrueForAll(Parts.All, delegate(Part p) { return GoesWith(p, main); })) return main;
            Settings.Mix mix = MixInUse();
            return mix == null ? null : MixKey + mix.Name;
        }

        /// <summary>What most parts have.</summary>
        private string MainGround()
        {
            string main = null;
            int most = 0;
            foreach (Part p in Parts.All)
            {
                string ground = GroundOf((int)p);
                int count = 0;
                foreach (Part other in Parts.All) if (GoesWith(other, ground)) count++;
                if (count > most) { most = count; main = ground; }
            }
            return main;
        }

        /// <summary>Whether a part has what it would get if all of them had this ground. There is no natural water, for example, so there the map's own belongs to it.</summary>
        private bool GoesWith(Part p, string ground) { return GroundOf((int)p) == _controller.Ground.Resolve(p, ground); }

        private string GroundName(string key)
        {
            if (key == Parts.Recommended) return Text.RecommendedGround;
            if (key == Parts.Natural) return Text.NaturalGround;
            if (key == Parts.Map) return Text.MapGround;
            if (key.StartsWith(MixKey)) return key.Substring(MixKey.Length);
            Theme theme = FindTheme(key);
            return theme == null ? Themes.NameOf(key) : theme.Name.Length == 0 ? Text.LastMix : theme.Name;
        }

        /// <summary>A name that leaves space for a sentence around it.</summary>
        private string Short(string key) { return key == null ? Text.Mixed : _kit.Fit(GroundName(key), 12, 160); }

        private string GroundHelp(string key)
        {
            if (_controller.Ground.External) return Text.ExternalGround;
            if (key == null) return "";
            if (key == Parts.Recommended) return Text.RecommendedGroundHelp;
            if (key == Parts.Map) return Text.MapGroundHelp;
            if (key == Parts.Natural) return IsSoil ? Text.NaturalColorHelp : _part == (int)Part.Rock || _part == (int)Part.Sand ? Text.NaturalOwnHelp : Text.NaturalHelp;
            bool used = key == GroundOf(_part);
            string part = _part == ThemePictures.Everything ? Text.WholeCity : Text.PartName(((Part)_part).ToString()), name = _kit.Fit(GroundName(key), 12, 280);
            if (key.StartsWith(MixKey)) return string.Format(used ? Text.MyMixInUse : Text.UseMyMix, name);
            Theme theme = FindTheme(key);
            if (theme == null || !theme.Mixed) return string.Format(used ? Text.GroundInUse : Text.UseGround, name, part);
            if (theme.Missing.Count > 0) return string.Format(Text.MixLacks, _kit.Fit(name, 12, 120), Named(theme.Missing));
            if (string.IsNullOrEmpty(theme.Lut)) return string.Format(used ? Text.GroundInUse : Text.UseMix, name, part);
            return string.Format(used ? Text.MixWithLutInUse : Text.UseMixWithLut, _kit.Fit(name, 12, 170), part, _kit.Fit(theme.Lut, 12, 140));
        }

        /// <summary>The first of a few themes by name, and how many more there are.</summary>
        private string Named(List<string> ids)
        {
            string first = _kit.Fit(Mixes.NameOf(ids[0]), 12, 120);
            return ids.Count == 1 ? first : string.Format(Text.MixLacksMore, first, ids.Count - 1);
        }

        private void UseGround(string key)
        {
            if (_controller.Ground.External || key == null) return;
            Settings.Mix mix = key.StartsWith(MixKey) ? _controller.Settings.FindMix(key.Substring(MixKey.Length)) : null;
            if (_part == ThemePictures.Everything) _lastMix = mix == null ? null : mix.Name;
            _controller.Change(delegate(Settings x)
            {
                if (mix != null) x.UseMix(mix);
                else foreach (Part p in Parts.All) if (_part == ThemePictures.Everything || _part == (int)p) x.Take(p, key);
            });
        }

        /// <summary>Puts back what the page is about: one part or all of them, and their sliders.</summary>
        private void ResetGround(Settings s)
        {
            foreach (Part p in Parts.All)
            {
                if (_part != ThemePictures.Everything && _part != (int)p) continue;
                s.Take(p, Parts.Automatic);
                P[] sliders = Params.OfPart(p);
                if (sliders != null) foreach (P id in sliders) s.Reset(id);
            }
        }

        /// <summary>New pictures appear as soon as they are drawn.</summary>
        private void TickThemes()
        {
            if (_pictures.EveryFrame())
            {
                // Only the first list turns to the page with the one in use. Later the player can be somewhere else.
                if (_themesSeen) ShowGrounds(); else ShowPart(_part);
                _themesSeen = true;
                RefreshList();
            }
            for (int i = 0; i < _grounds.Count; i++)
            {
                bool ready = _pictures.Ready(i);
                if (_grounds[i].Picture.isVisible != ready) _grounds[i].Picture.isVisible = ready;
            }
        }
    }
}
