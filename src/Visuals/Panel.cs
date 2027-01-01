using System;
using System.Collections.Generic;
using ColossalFramework.UI;
using UnityEngine;

namespace CS1Visuals
{
    /// <summary>
    /// The part of the panel that moves it. The game's own one moves a panel in units of the game's interface, and when it is let go it moves
    /// everything in the panel to them too. On most screens they are not whole pixels, and then neither lines nor text are sharp.
    /// </summary>
    public class Grip : UIDragHandle
    {
        public Action Dropped;
        private Vector3 _mouse, _from;

        protected override void OnMouseDown(UIMouseEventParameter p)
        {
            base.OnMouseDown(p);
            _mouse = Input.mousePosition;
            _from = target.transform.position;
        }

        protected override void OnMouseMove(UIMouseEventParameter p)
        {
            p.Use();
            if ((p.buttons & UIMouseButton.Left) == 0) return;
            // The mouse is always on a whole pixel, so the panel stays on them.
            Camera camera = GetUIView().uiCamera;
            target.transform.position = _from + camera.ScreenToWorldPoint(Input.mousePosition) - camera.ScreenToWorldPoint(_mouse);
        }

        protected override void OnMouseUp(UIMouseEventParameter p) { p.Use(); Dropped(); }
    }

    /// <summary>The in-game panel. While a control is dragged, everything else fades so the city can be seen.</summary>
    public partial class Panel
    {
        private const float Width = 400, Height = 704, Pad = 20, Inner = Width - 2 * Pad, Top = 98, Content = 506, Foot = Top + Content + 8;
        private const float Gap = 8, Third = (Inner - 2 * Gap) / 3, HeroHeight = 146, PhotoHeight = 66;
        private const float RowHeight = 42, RowStep = 45, TrackLeft = 24, Track = Inner - 2 * TrackLeft, TrackTop = 31;
        private const float ChoiceLeft = 128, ChoiceHeight = 26, WordHeight = 24, DayTop = 25, DayHeight = 16;
        private const float RepeatAfter = 0.4f, RepeatEvery = 0.06f, FadeTime = 0.12f, WipeAtRest = 0.42f, ShadowDark = 0.66f;

        /// <summary>The tabs, from the left.</summary>
        private const int PresetsPage = 0, LutsPage = 1, ThemesPage = 2, SkiesPage = 3, SlidersPage = 4, Tabs = 5;

        public static readonly string[] RootNames = { "CS1_Visuals_Open", "CS1_Visuals_Panel" };
        private static readonly int[] Targets = { 0, 30, 45, 60 };

        private readonly Controller _controller;
        private readonly UiKit _kit;
        private readonly UIPanel _root;
        private readonly UISlicedSprite _shadow, _sheet;
        private readonly List<UIComponent> _blocks = new List<UIComponent>();

        // Header, tabs and footer
        private UIButton _open, _undo, _resetPage;
        private UIPanel _compare;
        private UILabel _status, _help;
        private readonly UIPanel[] _pages = new UIPanel[Tabs];
        private readonly UIButton[] _tabs = new UIButton[Tabs];
        private readonly UISlicedSprite[] _underlines = new UISlicedSprite[Tabs];
        private int _tab, _group;
        /// <summary>The help for what the mouse points at, or null.</summary>
        private Func<string> _pointed;

        // Presets
        private Card _hero;
        private UITextureSprite _game;
        private UISlicedSprite _wipe;
        private readonly List<Card> _moods = new List<Card>();
        private readonly List<UIButton> _slots = new List<UIButton>(), _clears = new List<UIButton>(), _weathers = new List<UIButton>(), _qualities = new List<UIButton>(), _smooths = new List<UIButton>();
        private UIPanel _day;
        private UILabel _clock;
        private UIButton _follow;
        private UISlicedSprite _nowBack, _now;

        // LUTs
        private readonly List<Card> _luts = new List<Card>();
        private UIButton _otherLut;
        private string _shownLut;

        // Sliders
        private readonly List<UIButton> _groups = new List<UIButton>();
        private readonly List<UISlicedSprite> _dots = new List<UISlicedSprite>();
        private readonly List<UIPanel> _groupPages = new List<UIPanel>();
        private readonly List<Row> _rows = new List<Row>();
        private readonly List<Switch> _switches = new List<Switch>();
        private readonly List<Pick> _picks = new List<Pick>();
        private bool _filling;
        private Row _stepRow;
        private int _stepDirection;
        private float _stepAt;

        // Fading: the panel when it opens, and everything around a control while it is dragged.
        private float _shown = 1f, _seen = 1f;
        private bool _pressed;
        private UIPanel _live;
        private UISlicedSprite _liveBack;

        private int _frames, _fps;
        private float _frameTime;
        private bool _held, _dragged, _wasOpen;
        private Vector3 _dragFrom, _dragStart;

        private class Row
        {
            public Param Param;
            public UIPanel Block;
            public UISlider Slider;
            public UISlicedSprite Fill, Mark;
            public UILabel Value;
            public UIButton Reset;
        }

        /// <summary>Something that is only on or off, with a box to tick.</summary>
        private class Switch
        {
            public Param Param;
            public UIButton Button;
            public UISlicedSprite Edge, Full, Tick;
        }

        /// <summary>Something with a few choices next to each other.</summary>
        private class Pick
        {
            public P Id;
            public readonly List<UIButton> Buttons = new List<UIButton>();
        }

        /// <summary>A picture that can be chosen.</summary>
        private class Card
        {
            /// <summary>The preset, the LUT or the ground it stands for.</summary>
            public string Key;
            public UIButton Button;
            public UITextureSprite Picture;
            public UISlicedSprite Edge;
            public UILabel Name, State;
            private bool _chosen, _over;

            public void Choose(bool chosen) { _chosen = chosen; Show(); }
            public void Point(bool over) { _over = over; Show(); }

            private void Show()
            {
                Edge.spriteName = _chosen ? UiKit.Thick : UiKit.Thin;
                Edge.color = _chosen ? UiKit.Accent : _over ? UiKit.Soft : UiKit.Line;
                if (Name != null) Name.textColor = _chosen || _over ? UiKit.Light : UiKit.Soft;
            }
        }

        public Panel(Controller controller)
        {
            _controller = controller;
            _kit = new UiKit();
            BuildOpenButton();

            _root = _kit.Root<UIPanel>(RootNames[1], Width, Height);
            _root.eventMouseWheel += delegate(UIComponent c, UIMouseEventParameter e) { e.Use(); };
            _root.eventKeyDown += OnKey;
            const float around = UiKit.ShadowSize;
            _shadow = _kit.Shape(_root, UiKit.Shadow, new Color(0f, 0f, 0f, ShadowDark), -around, 8 - around, Width + 2 * around, Height + 2 * around);
            _sheet = _kit.Shape(_root, UiKit.Sheet, UiKit.Ground, 0, 0, Width, Height);

            BuildHeader();
            BuildTabs();
            BuildPresets(_pages[PresetsPage]);
            BuildLuts(_pages[LutsPage]);
            BuildThemes(_pages[ThemesPage]);
            BuildSkies(_pages[SkiesPage]);
            BuildSliders(_pages[SlidersPage]);
            BuildFooter();

            ShowGroup(0);
            ShowTab(PresetsPage);
            ApplySetup();
            Refresh();
            Show(false);
        }

        // Building

        private void BuildOpenButton()
        {
            const float wide = 92, high = 32;
            _open = _kit.Root<UIButton>(RootNames[0], wide, high);
            _kit.Style(_open, Text.OpenButton, 13);
            _open.normalBgSprite = _open.hoveredBgSprite = _open.pressedBgSprite = _open.focusedBgSprite = UiKit.Box;
            _open.color = _open.focusedColor = UiKit.Ground;
            _open.hoveredColor = _open.pressedColor = UiKit.Raise;
            UiKit.Ink(_open, UiKit.Light);
            _kit.Inset(_open, 24, 0);
            _kit.Shape(_open, UiKit.Split, UiKit.Accent, 7, (high - UiKit.IconSize) / 2, UiKit.IconSize, UiKit.IconSize);
            _open.eventMouseDown += delegate { _dragFrom = Input.mousePosition; _dragStart = _open.relativePosition; _held = true; _dragged = false; };
            UiKit.OnClick(_open, delegate { if (!_dragged) Toggle(); });
        }

        private void BuildHeader()
        {
            UIPanel header = Block(_root, 0, 0, Width, 50);
            Grip drag = UiKit.Add<Grip>(header);
            drag.target = _root;
            // The game would measure the panel in the wrong pixels, so the edges of the screen are checked when it is let go.
            drag.constrainToScreen = false;
            _kit.Put(drag, 0, 0, Width, 50);
            drag.Dropped = RememberPlace;
            _kit.Label(header, Text.Name, 16, true, UiKit.Light, Pad, 13, 130, 24, UIHorizontalAlignment.Left);
            _status = _kit.Label(header, "", 12, false, UiKit.Soft, 112, 13, 212, 24, UIHorizontalAlignment.Right);
            _undo = _kit.IconButton(header, UiKit.Undo, 332, 13, delegate { _controller.Undo(); });
            Explain(_undo, Text.UndoHelp);
            Explain(_kit.IconButton(header, UiKit.Close, 361, 13, delegate { Show(false); }), Text.CloseHelp);
        }

        private void BuildTabs()
        {
            UIPanel tabs = Block(_root, Pad, 50, Inner, 38);
            _kit.Rule(tabs, 0, 36, Inner);
            string[] names = { Text.PresetsTab, Text.LutsTab, Text.ThemesTab, Text.SkiesTab, Text.SlidersTab };
            float left = 0;
            for (int i = 0; i < _tabs.Length; i++)
            {
                int tab = i;
                float wide = _kit.Measure(names[i], 14);
                _tabs[i] = _kit.Button(tabs, names[i], 14, left - 10, 2, wide + 20, 32, delegate { ShowTab(tab); });
                _underlines[i] = _kit.Shape(tabs, UiKit.Bar, UiKit.Accent, left, 35, wide, 2);
                left += wide + 28;
                _pages[i] = _kit.Area(_root, 0, Top, Width, Content);
            }
        }

        private void BuildPresets(UIPanel page)
        {
            Look best = Looks.Get(Looks.Default);
            UIPanel top = Block(page, Pad, 0, Inner, HeroHeight);
            _hero = StartCard(top, 0, 0, Inner, HeroHeight, delegate { Use(best); });
            _kit.Picture(_hero.Button, _kit.Own(Pictures.Of(best.Name)), 0, 0, Inner, HeroHeight);
            _game = _kit.Picture(_hero.Button, _kit.Own(Pictures.Of("Game")), 0, 0, Inner, HeroHeight);
            _game.fillDirection = UIFillDirection.Horizontal;
            _wipe = _kit.Shape(_hero.Button, UiKit.Bar, new Color32(255, 255, 255, 215), 0, 0, 1.5f, HeroHeight);
            _kit.Shape(_hero.Button, UiKit.Fade, new Color32(0, 0, 0, 215), 0, HeroHeight - 84, Inner, 84);
            Caption(_hero.Button, Text.Before, 10, UIHorizontalAlignment.Left);
            Caption(_hero.Button, Text.After, Inner - 90, UIHorizontalAlignment.Right);
            _kit.Label(_hero.Button, best.Name, 17, true, UiKit.Light, 14, HeroHeight - 50, 200, 24, UIHorizontalAlignment.Left);
            _kit.Label(_hero.Button, Text.RecommendedSub, 12, false, new Color32(205, 204, 201, 255), 14, HeroHeight - 28, 240, 18, UIHorizontalAlignment.Left);
            _hero.Key = best.Name;
            _hero.State = _kit.Label(_hero.Button, "", 12, true, UiKit.Accent, Inner - 134, HeroHeight - 28, 120, 18, UIHorizontalAlignment.Right);
            Frame(_hero, Inner, HeroHeight);
            _hero.Button.eventMouseMove += delegate(UIComponent c, UIMouseEventParameter e)
            {
                Vector2 hit;
                if (c.GetHitPosition(e.ray, out hit)) Wipe(Mathf.Clamp01(hit.x / c.width));
            };
            _hero.Button.eventMouseLeave += delegate { Wipe(WipeAtRest); };
            Explain(_hero.Button, delegate { return _controller.Settings.Look == best.Name && _controller.Settings.LookAdjusted ? Text.RestoreHelp : best.Description; });
            Wipe(WipeAtRest);

            float y = HeroHeight + 10;
            UIPanel moods = Block(page, Pad, y, Inner, PhotoHeight + 22);
            foreach (Look l in Looks.All)
            {
                if (l == best) continue;
                Look mood = l;
                Card c = PhotoCard(moods, l.Name, l.Name, Pictures.Of(l.Name), _moods.Count * (Third + Gap), 0, PhotoHeight, delegate { return mood.Description; }, delegate { Use(mood); });
                c.State = _kit.Label(c.Button, "", 11, false, UiKit.Accent, Third - 60, PhotoHeight + 3, 60, 18, UIHorizontalAlignment.Right);
                _moods.Add(c);
            }

            y += PhotoHeight + 30;
            UIPanel mine = Block(page, Pad, y, Inner, 26);
            for (int i = 0; i < Settings.Slots; i++)
            {
                int slot = i;
                float left = i * (Third + Gap);
                _kit.Shape(mine, UiKit.Thin, UiKit.Line, left, 0, Third, 26);
                UIButton b = _kit.Button(mine, "", 12, left, 0, Third, 26, delegate { ClickSlot(slot); });
                Explain(b, delegate { return SlotHelp(slot); });
                _slots.Add(b);
                // Placed after the slot, so it lies on top and gets its own clicks.
                UIButton clear = _kit.IconButton(mine, UiKit.Close, left + Third - 25, 1, delegate { _controller.Change(delegate(Settings x) { x.ClearLook(slot); }); });
                Explain(clear, Text.ClearHelp);
                _clears.Add(clear);
            }

            y += 38;
            AddRow(page, Params.Get(P.Strength), y);
            y += RowHeight + 10;
            _kit.Rule(Block(page, Pad, y, Inner, 2), 0, 0, Inner);
            y += 12;
            BuildDay(page, y);
            y += 57;
            Choices(page, y, Text.Weather, _weathers, new string[] { "Game", "Clear", "Fog", "Rain" }, Text.WeatherHelp, delegate(Settings x, int i) { x.Weather = _weathers[i].text; });
            y += 34;
            Choices(page, y, Text.Quality, _qualities, new string[] { "Light", "Balanced", "High" }, Text.QualityHelp, delegate(Settings x, int i) { x.Quality = _qualities[i].text; });
            y += 34;
            Choices(page, y, Text.Smooth, _smooths, new string[] { Text.SmoothOff, "30 fps", "45 fps", "60 fps" }, delegate { return Text.SmoothHelp; }, delegate(Settings x, int i) { x.SmoothFps = Targets[i]; });
        }

        private void BuildDay(UIPanel page, float y)
        {
            UIPanel time = Block(page, Pad, y, Inner, DayTop + DayHeight + 6);
            _kit.Label(time, Text.Time, 14, false, UiKit.Light, 0, 0, 120, 20, UIHorizontalAlignment.Left);
            _clock = _kit.Label(time, "", 13, false, UiKit.Light, Inner - 50, 0, 50, 20, UIHorizontalAlignment.Right);
            _follow = _kit.Button(time, "", 12, Inner - 50 - 164, 0, 160, 20, delegate { _controller.Change(delegate(Settings x) { x.Reset(P.Time); }); });
            _follow.textHorizontalAlignment = UIHorizontalAlignment.Right;
            Explain(_follow, Text.FollowHelp);
            // Taller than the picture, so it is easy to hit.
            _day = _kit.Area(time, 0, DayTop - 5, Inner, DayHeight + 10);
            _kit.Picture(_day, _kit.Own(Pictures.Day(720, 32)), 0, 5, Inner, DayHeight);
            _kit.Shape(_day, UiKit.Corner, UiKit.Ground, 0, 5, Inner, DayHeight);
            _kit.Shape(_day, UiKit.Thin, UiKit.Line, 0, 5, Inner, DayHeight);
            _nowBack = _kit.Shape(_day, UiKit.Bar, UiKit.Ground, 0, 0, 6, DayHeight + 10);
            _now = _kit.Shape(_day, UiKit.Bar, UiKit.Light, 0, 1, 2, DayHeight + 8);
            _day.eventMouseDown += delegate(UIComponent c, UIMouseEventParameter e) { if ((e.buttons & UIMouseButton.Left) == 0) return; Press(time); DragDay(e); };
            _day.eventMouseMove += delegate(UIComponent c, UIMouseEventParameter e) { if ((e.buttons & UIMouseButton.Left) != 0 && _pressed) DragDay(e); };
            Explain(_day, Params.Get(P.Time).Help);
        }

        /// <summary>Cards for the LUTs that come with the mod. The others have no picture, so they are tried one at a time on the city.</summary>
        private void BuildLuts(UIPanel page)
        {
            List<Luts.Item> pack = Luts.Included();
            const float tall = 70, step = tall + 26;
            float y = (pack.Count + 2) / 3 * step;
            UIPanel cards = Block(page, Pad, 0, Inner, y);
            for (int i = 0; i < pack.Count; i++)
            {
                Luts.Item l = pack[i];
                _luts.Add(PhotoCard(cards, l.Key, l.Name, Luts.Read(l.Packed + ".jpg"), i % 3 * (Third + Gap), i / 3 * step, tall, delegate { return l.Help; }, delegate { _controller.Change(delegate(Settings x) { x.ChooseLut(l.Key); }); }));
            }
            y += 4;
            AddRow(page, Params.Get(P.ColorTable), y);
            y += RowHeight + 9;
            _kit.Rule(Block(page, Pad, y, Inner, 2), 0, 0, Inner);
            y += 11;

            const float under = 25;
            UIPanel block = Block(page, Pad, y, Inner, under + ChoiceHeight);
            Explain(block, Text.OtherLutsHelp);
            _kit.Label(block, Text.OtherLuts, 14, false, UiKit.Light, 0, 0, 120, 20, UIHorizontalAlignment.Left);
            UIButton folder = _kit.Button(block, Text.LutFolder, 12, Inner - 100, 0, 100, 20, delegate { ColossalFramework.Utils.OpenInFileBrowser(Luts.Folder); });
            folder.textHorizontalAlignment = UIHorizontalAlignment.Right;
            UiKit.Plain(folder, UiKit.Soft);
            Explain(folder, Text.LutFolderHelp);
            const float arrow = 30;
            _otherLut = Field(block, arrow, under, Inner - 2 * arrow, delegate { return Text.OtherLutsHelp; }, delegate { OpenList(Top + y + under, LutChoice()); });
            _kit.IconButton(block, UiKit.Before, 0, under + 1, delegate { NextLut(-1); });
            _kit.IconButton(block, UiKit.Next, Inner - UiKit.IconSize, under + 1, delegate { NextLut(1); });
        }

        private Choice LutChoice()
        {
            return new Choice
            {
                Lines = delegate { return Luts.Others().ConvertAll<Line>(delegate(Luts.Item l) { return new Line { Key = l.Key, Name = l.Name }; }); },
                Used = delegate { return _controller.Settings.Lut; },
                Help = delegate(string key) { return string.Format(Text.UseLut, _kit.Fit(Luts.NameOf(key), 12, 280)); },
                Take = delegate(string key) { _controller.Change(delegate(Settings x) { x.ChooseLut(key); }); }
            };
        }

        /// <summary>Words to choose between, each with a dot that can mark it. In more than one row they stand below each other. The widest word in each column gets the same air.</summary>
        private void Words(UIPanel page, string[] names, int rows, float all, List<UIButton> buttons, List<UISlicedSprite> dots, Action<int> choose)
        {
            int across = (names.Length + rows - 1) / rows;
            UIPanel block = Block(page, Pad, 0, all, 4 + rows * WordHeight);
            _kit.Shape(block, UiKit.Thin, UiKit.Line, 0, 0, all, 4 + rows * WordHeight);
            float[] widest = new float[across];
            for (int i = 0; i < names.Length; i++) widest[i % across] = Mathf.Max(widest[i % across], _kit.Measure(names[i], 12.5f));
            float air = all - 4, left = 2;
            foreach (float w in widest) air -= w;
            air /= across;
            for (int i = 0; i < names.Length; i++)
            {
                int index = i;
                float word = _kit.Measure(names[i], 12.5f), wide = widest[i % across] + air, top = 2 + i / across * WordHeight;
                if (i % across == 0) left = 2;
                buttons.Add(_kit.Button(block, names[i], 12.5f, left, top, wide, WordHeight, delegate { choose(index); }));
                dots.Add(_kit.Shape(block, UiKit.Dot, UiKit.Accent, rows == 1 ? left + wide - 8 : left + (wide + word) / 2 + 2, top + 3, 4, 4));
                left += wide;
            }
        }

        private void BuildSliders(UIPanel page)
        {
            const float under = 42 + WordHeight;
            Words(page, Params.Groups, 2, Inner, _groups, _dots, ShowGroup);
            for (int i = 0; i < Params.Groups.Length; i++)
            {
                UIPanel rows = _kit.Area(page, 0, under, Width, Content - under);
                _groupPages.Add(rows);
                if (Params.Groups[i] == Params.View) { BuildView(rows); continue; }
                float y = 0;
                List<Param> switches = new List<Param>();
                foreach (Param p in Params.All)
                {
                    if (p.Group != Params.Groups[i] || !_controller.Has(p)) continue;
                    if (p.Unit == Unit.Switch) { switches.Add(p); continue; }
                    AddRow(rows, p, y);
                    y += RowStep;
                }
                string note = Taken(Params.Groups[i]) ?? (Params.Groups[i] == Params.Distance ? Text.DistanceNote : null);
                if (note != null) Note(rows, note, y);
                if (switches.Count > 0)
                {
                    bool ground = Params.Groups[i] == Params.Ground;
                    AddSwitches(rows, ground ? Text.Sprites : null, ground ? Text.SpritesHelp : null, switches, y);
                    if (ground) WayToSoil(rows, y + ChoiceHeight + 10);
                }
            }
        }

        /// <summary>The colors in the grass come from map themes, so their sliders are there. Whoever looks for them here finds the way.</summary>
        private void WayToSoil(UIComponent page, float y)
        {
            UIPanel row = Block(page, Pad, y, Inner, ChoiceHeight);
            Action go = delegate { _part = (int)Part.Forest; ShowTab(ThemesPage); };
            UIButton b = _kit.Button(row, Text.SoilThere, 12.5f, 0, 0, Inner, ChoiceHeight, go);
            b.textHorizontalAlignment = UIHorizontalAlignment.Left;
            UiKit.Plain(b, UiKit.Soft);
            Explain(b, Text.SoilThereHelp);
            Explain(_kit.IconButton(row, UiKit.Next, _kit.Measure(Text.SoilThere, 12.5f) + 2, 1, go), Text.SoilThereHelp);
        }

        /// <summary>What to say on a page of sliders that another mod takes care of or that is off after an error, or null.</summary>
        private string Taken(string group)
        {
            if (group == Params.Ground && _controller.Ground.External) return Text.ExternalGround;
            if (group == Params.Distance && _controller.ExternalDistances) return Text.ExternalDistances;
            if (group == Params.View && _controller.ViewElsewhere) return Text.ExternalView;
            bool off = group == Params.Distance && !_controller.Has(Params.Get(P.FarTrees)) || group == Params.View && !_controller.Has(Params.Get(P.Borders));
            return off ? Text.PartOff : null;
        }

        private void Note(UIComponent page, string text, float y) { _kit.Label(Block(page, Pad, y, Inner, 20), text, 12, false, UiKit.Soft, 0, 0, Inner, 20, UIHorizontalAlignment.Left); }

        private void BuildFooter()
        {
            UIPanel footer = Block(_root, Pad, Foot, Inner, Height - Foot);
            _kit.Rule(footer, 0, 0, Inner);
            _help = _kit.Label(footer, "", 12, false, UiKit.Soft, 0, 10, Inner, 34, UIHorizontalAlignment.Left);
            // Never hidden, because the mouse is held down on it.
            _compare = _kit.Area(footer, 0, 48, Inner, 30);
            UISlicedSprite edge = _kit.Shape(_compare, UiKit.Thin, UiKit.Line, 0, 0, Inner, 30);
            edge.anchor = UIAnchorStyle.All;
            UIButton hold = _kit.Button(_compare, Text.Compare, 13, 0, 0, Inner, 30, null);
            hold.anchor = UIAnchorStyle.All;
            UiKit.Ink(hold, UiKit.Light);
            hold.eventMouseDown += delegate { _controller.Compare(true); };
            hold.eventMouseUp += delegate { _controller.Compare(false); };
            Explain(hold, Text.CompareHelp);
            _resetPage = _kit.Button(footer, Text.ResetPage, 13, Inner - 124, 48, 124, 30, delegate { ResetPage(); });
            Explain(_resetPage, delegate { return _tab == ThemesPage ? IsSoil ? Text.ResetSoilHelp : _part != ThemePictures.Everything && Params.OfPart((Part)_part) != null ? Text.ResetPartHelp : Text.ResetThemesHelp : _tab == SkiesPage ? Text.ResetSkiesHelp : Text.ResetPageHelp; });
        }

        private Card StartCard(UIComponent parent, float x, float y, float w, float h, Action click)
        {
            Card c = new Card();
            c.Button = _kit.Button(parent, "", 12, x, y, w, h, click);
            UiKit.ShowIcon(c.Button, "");
            c.Button.eventMouseEnter += delegate { c.Point(true); };
            c.Button.eventMouseLeave += delegate { c.Point(false); };
            return c;
        }

        /// <summary>Rounds the corners of a card's picture and draws its edge.</summary>
        private void Frame(Card c, float w, float h)
        {
            _kit.Shape(c.Button, UiKit.Corner, UiKit.Ground, 0, 0, w, h);
            c.Edge = _kit.Shape(c.Button, UiKit.Thin, UiKit.Line, 0, 0, w, h);
        }

        private Card PhotoCard(UIComponent parent, string key, string name, Texture2D photo, float x, float y, float tall, Func<string> help, Action click)
        {
            Card c = StartCard(parent, x, y, Third, tall + 22, click);
            c.Key = key;
            _kit.Shape(c.Button, UiKit.Bar, UiKit.Raise, 0, 0, Third, tall);
            c.Picture = _kit.Picture(c.Button, _kit.Own(photo), 0, 0, Third, tall);
            Frame(c, Third, tall);
            c.Name = _kit.Label(c.Button, name, 12, false, UiKit.Soft, 0, tall + 3, Third, 18, UIHorizontalAlignment.Left);
            Explain(c.Button, help);
            c.Choose(false);
            return c;
        }

        private void Caption(UIComponent parent, string text, float x, UIHorizontalAlignment align)
        {
            UILabel l = _kit.Label(parent, text, 11, false, UiKit.Light, x, 7, 80, 16, align);
            l.useDropShadow = true;
            l.dropShadowColor = new Color32(0, 0, 0, 170);
            l.dropShadowOffset = new Vector2(0, -Mathf.Max(1f, _kit.Scale));
        }

        /// <summary>A name on the left and a few choices next to each other on the right.</summary>
        private void Choices(UIComponent page, float y, string title, List<UIButton> list, string[] names, Func<string, string> help, Action<Settings, int> choose)
        {
            UIPanel block = Block(page, Pad, y, Inner, ChoiceHeight);
            _kit.Label(block, title, 14, false, UiKit.Light, 0, 0, ChoiceLeft, ChoiceHeight, UIHorizontalAlignment.Left);
            _kit.Shape(block, UiKit.Thin, UiKit.Line, ChoiceLeft, 0, Inner - ChoiceLeft, ChoiceHeight);
            float wide = (Inner - ChoiceLeft - 4) / names.Length;
            for (int i = 0; i < names.Length; i++)
            {
                int index = i;
                UIButton b = _kit.Button(block, names[i], 12.5f, ChoiceLeft + 2 + i * wide, 2, wide, ChoiceHeight - 4, delegate { _controller.Change(delegate(Settings x) { choose(x, index); }); });
                Explain(b, help(names[i]));
                list.Add(b);
            }
        }

        private UIPanel Block(UIComponent parent, float x, float y, float w, float h)
        {
            UIPanel p = _kit.Area(parent, x, y, w, h);
            _blocks.Add(p);
            return p;
        }

        private void AddRow(UIComponent page, Param p, float y)
        {
            UIPanel block = Block(page, Pad, y, Inner, RowHeight);
            _kit.Label(block, p.Name, 14, false, UiKit.Light, 0, 0, 220, 20, UIHorizontalAlignment.Left);
            Row r = new Row();
            r.Param = p;
            r.Block = block;
            r.Value = _kit.Label(block, "", 13, false, UiKit.Light, Inner - 60, 0, 60, 20, UIHorizontalAlignment.Right);
            r.Reset = _kit.IconButton(block, UiKit.Reset, Inner - 80, -2, delegate { _controller.Change(delegate(Settings x) { if (p.Id == P.TimeLapse) StayHere(x); x.Reset(p.Id); }); });
            Stepper(r, UiKit.Less, -7, -1);
            Stepper(r, UiKit.More, Inner - 17, 1);

            _kit.Shape(block, UiKit.Bar, UiKit.Line, TrackLeft, TrackTop - 1, Track, 2);
            r.Fill = _kit.Shape(block, UiKit.Bar, UiKit.Soft, TrackLeft, TrackTop - 1, Track, 2);
            r.Mark = _kit.Shape(block, UiKit.Bar, UiKit.Soft, TrackLeft, TrackTop - 5, 1.5f, 10);

            UISlider s = UiKit.Add<UISlider>(block);
            s.atlas = _kit.Atlas;
            _kit.Put(s, TrackLeft, TrackTop - 11, Track, 22);
            s.minValue = p.Min;
            s.maxValue = p.Max;
            // The table snaps values itself: the slider would snap to multiples of the step instead of steps from the minimum.
            s.stepSize = 0f;
            // The wheel and the arrow keys belong to the camera.
            s.enableMouseWheel = false;
            // The dark ring keeps the knob apart from the line below it.
            UISlicedSprite thumb = _kit.Shape(s, UiKit.Dot, UiKit.Ground, 0, 3, 16, 16);
            _kit.Shape(thumb, UiKit.Dot, UiKit.Light, 2.5f, 2.5f, 11, 11);
            s.thumbObject = thumb;
            r.Slider = s;
            s.eventValueChanged += delegate(UIComponent c, float v)
            {
                if (_filling) return;
                // UISlider never raises eventMouseDown, so a drag is recognised by its first value change.
                bool dragging = Input.GetMouseButton(0);
                _controller.Begin(_controller.Settings.Clone());
                if (dragging) Press(block);
                Set(r, v);
                // A click can be shorter than a frame. Then there is no release to wait for.
                if (!dragging) { _controller.Commit(); Refresh(); }
            };
            Explain(block, p.Help);
            _rows.Add(r);
        }

        /// <summary>A name on the left and a few boxes to tick on the right. Each box and its word are one button.</summary>
        /// <param name="title">What they have in common. The first word of each is enough then. Without it they get the whole row and their full names.</param>
        private void AddSwitches(UIComponent page, string title, string help, List<Param> all, float y)
        {
            UIPanel block = Block(page, Pad, y, Inner, ChoiceHeight);
            float start = title == null ? 0f : ChoiceLeft, wide = (Inner - start) / all.Count, left = start;
            if (title != null)
            {
                _kit.Label(block, title, 14, false, UiKit.Light, 0, 0, ChoiceLeft, ChoiceHeight, UIHorizontalAlignment.Left);
                Explain(block, help);
            }
            List<string> names = all.ConvertAll<string>(delegate(Param p) { return title == null ? p.Name : p.Name.Split(' ')[0]; });
            // Columns are equal, unless a name is too long for that. Then each gets the room it needs.
            List<float> room = names.ConvertAll<float>(delegate(string name) { return UiKit.TickSize + 18 + _kit.Measure(name, 13); });
            float needed = 0f;
            foreach (float r in room) needed += r;
            bool equal = room.TrueForAll(delegate(float r) { return r <= wide; });
            for (int i = 0; i < all.Count; i++)
            {
                Param p = all[i];
                Switch s = new Switch { Param = p };
                float own = equal ? wide : room[i] + (Inner - start - needed) / all.Count;
                s.Button = _kit.Button(block, names[i], 13, left, 0, own, ChoiceHeight, delegate { _controller.Change(delegate(Settings x) { x[p.Id] = 1f - x[p.Id]; }); });
                left += own;
                s.Button.textHorizontalAlignment = UIHorizontalAlignment.Left;
                _kit.Inset(s.Button, UiKit.TickSize + 8, 0);
                s.Full = _kit.Shape(s.Button, UiKit.Box, UiKit.Accent, 0, 6, UiKit.TickSize, UiKit.TickSize);
                s.Tick = _kit.Shape(s.Button, UiKit.Tick, UiKit.Ground, 0, 6, UiKit.TickSize, UiKit.TickSize);
                s.Edge = _kit.Shape(s.Button, UiKit.Thin, UiKit.Faint, 0, 6, UiKit.TickSize, UiKit.TickSize);
                Explain(s.Button, p.Help);
                _switches.Add(s);
            }
        }

        /// <summary>A button that moves the slider one step, and keeps going while it is held.</summary>
        private void Stepper(Row r, string icon, float x, int direction)
        {
            UIButton b = _kit.IconButton(r.Block, icon, x, TrackTop - 12, null);
            b.eventMouseDown += delegate(UIComponent c, UIMouseEventParameter e)
            {
                if ((e.buttons & UIMouseButton.Left) == 0) return;
                _controller.Begin(_controller.Settings.Clone());
                _stepRow = r;
                _stepDirection = direction;
                _stepAt = Time.realtimeSinceStartup + RepeatAfter;
                Step();
            };
        }

        // Help at the bottom of the panel

        private void Explain(UIComponent c, string text) { Explain(c, delegate { return text; }); }

        private void Explain(UIComponent c, Func<string> text)
        {
            // A part inside another one gets the event first and uses it up, so its own help wins.
            c.eventMouseEnter += delegate(UIComponent x, UIMouseEventParameter e) { e.Use(); _pointed = text; ShowHelp(); };
            c.eventMouseLeave += delegate(UIComponent x, UIMouseEventParameter e) { e.Use(); _pointed = null; ShowHelp(); };
        }

        /// <summary>A problem stays until it is gone, except while the mouse points at something.</summary>
        private void ShowHelp()
        {
            string problem = _controller.Failed ? Text.Failed : _controller.Stopped != null ? string.Format(Text.PartFailed, _controller.Stopped) : _controller.Overlap != null ? string.Format(Text.Overlap, _controller.Overlap) : null;
            bool alarm = _pointed == null && problem != null;
            string help = _pointed != null ? _pointed() : problem ?? (_tab == PresetsPage ? Text.HelpPresets : _tab == LutsPage ? Text.HelpLuts : _tab == ThemesPage ? Text.HelpThemes : _tab == SkiesPage ? Text.HelpSkies : Text.HelpSliders);
            // A shortened name at the end of a sentence would get four dots.
            _help.text = help.Replace("....", "...");
            _help.textColor = alarm ? UiKit.Accent : UiKit.Soft;
        }

        private string SlotHelp(int slot)
        {
            Settings s = _controller.Settings;
            return s.HasLook(slot) && !(s.Look == Settings.SlotName(slot) && s.LookAdjusted) ? Text.UseOwnHelp : Text.SaveHelp;
        }

        // Places on the screen

        /// <summary>Places the button and the panel, always inside the screen.</summary>
        public void ApplySetup()
        {
            Settings s = _controller.Settings;
            Vector2 screen = UIView.GetAView().GetScreenResolution();
            Place(_root, s.HasPosition ? new Vector2(s.PanelX, s.PanelY) : new Vector2(screen.x - Width - 20, 70), screen);
            Place(_open, s.HasButtonPosition ? new Vector2(s.ButtonX, s.ButtonY) : new Vector2(screen.x - 300, 16), screen);
            // Without a shortcut the button is the only way in, so it stays.
            _open.isVisible = s.ShowButton || s.Shortcut == Shortcuts.Off;
            _open.tooltip = string.Format(Text.OpenTip, s.Shortcut);
        }

        private void Place(UIComponent c, Vector2 at, Vector2 screen)
        {
            float w = c.width / _kit.Scale, h = c.height / _kit.Scale;
            Vector2 p = new Vector2(Mathf.Clamp(at.x, 0, Mathf.Max(0, screen.x - w)), Mathf.Clamp(at.y, 0, Mathf.Max(0, screen.y - h)));
            c.relativePosition = new Vector3(p.x, p.y);
            Settle(c);
        }

        /// <summary>
        /// Moves the button or the panel to the nearest whole pixel, or every line in it would be blurred. The game's interface is often a
        /// little wider than the screen, and then the edge that places are counted from is between two pixels. So this is measured on the
        /// screen. It is done again in every frame, because the game puts everything back on its own units when the screen gets another size.
        /// </summary>
        private static void Settle(UIComponent c)
        {
            Camera camera = c.GetUIView().uiCamera;
            Vector3 now = camera.WorldToScreenPoint(c.GetCorners()[0]), to = new Vector3(Mathf.Round(now.x), Mathf.Round(now.y), now.z);
            if (Mathf.Abs(to.x - now.x) + Mathf.Abs(to.y - now.y) < 0.02f) return;
            c.transform.position += camera.ScreenToWorldPoint(to) - camera.ScreenToWorldPoint(now);
        }

        private void DragButton()
        {
            if (!_held) return;
            Vector2 screen = UIView.GetAView().GetScreenResolution();
            Vector3 moved = Input.mousePosition - _dragFrom;
            if (moved.sqrMagnitude > 64f) _dragged = true;
            if (_dragged) Place(_open, new Vector2(_dragStart.x + moved.x * screen.x / Screen.width, _dragStart.y - moved.y * screen.y / Screen.height), screen);
            if (Input.GetMouseButton(0)) return;
            _held = false;
            if (!_dragged) return;
            Settings s = _controller.Settings;
            s.HasButtonPosition = true;
            s.ButtonX = _open.relativePosition.x;
            s.ButtonY = _open.relativePosition.y;
            _controller.Save();
        }

        private void RememberPlace()
        {
            Place(_root, _root.relativePosition, UIView.GetAView().GetScreenResolution());
            Settings s = _controller.Settings;
            s.HasPosition = true;
            s.PanelX = _root.relativePosition.x;
            s.PanelY = _root.relativePosition.y;
            _controller.Save();
        }

        // Showing

        /// <summary>Parts of the ground whose cards the test of the panel (tests/panel) shows too.</summary>
        private static readonly Part[] PartsForTest = { Part.Ore, Part.Fertile, Part.Forest };

        /// <summary>The names of the pages for the test of the panel, which are the tabs, then the groups of sliders and then those parts.</summary>
        public static string[] PagesForTest()
        {
            List<string> all = new List<string> { Text.PresetsTab, Text.LutsTab, Text.ThemesTab, Text.SkiesTab };
            all.AddRange(Params.Groups);
            foreach (Part p in PartsForTest) all.Add(Text.ThemesTab + " " + p);
            return all.ToArray();
        }

        /// <summary>For the test of the panel: the number of one of these pages, or -1 to hide.</summary>
        public void ShowForTest(int page)
        {
            Show(page >= 0);
            _shown = 1f;
            _root.opacity = 1f;
            int part = page - SlidersPage - Params.Groups.Length;
            _part = part >= 0 ? (int)PartsForTest[part] : ThemePictures.Everything;
            ShowTab(part >= 0 ? ThemesPage : Mathf.Clamp(page, 0, SlidersPage));
            if (part < 0 && page >= SlidersPage) ShowGroup(page - SlidersPage);
        }

        public bool IsOpen { get { return _root.isVisible; } }

        /// <summary>False while there are still pictures on their way.</summary>
        public bool Complete { get { return _tab == ThemesPage ? !_pictures.Busy : _tab != SkiesPage || _skyCards == null || !_skyCards.Busy; } }

        /// <summary>True when the player has chosen another resolution. Everything in the panel is drawn and placed for one size.</summary>
        public bool Outdated { get { return _kit.Outdated; } }

        /// <summary>Opens on the same page as the panel this one replaces.</summary>
        public void ContinueFrom(Panel old)
        {
            ShowGroup(old._group);
            _part = old._part;
            _atNight = old._atNight;
            ShowTab(old._tab);
            Show(old._wasOpen);
        }

        public void Destroy()
        {
            _wasOpen = _root != null && _root.isVisible;
            // Unity removes them at the end of the frame, and a new panel can be there before that.
            if (_wasOpen) _root.isVisible = false;
            if (_open != null) _open.isVisible = false;
            if (_root != null) UnityEngine.Object.Destroy(_root.gameObject);
            if (_open != null) UnityEngine.Object.Destroy(_open.gameObject);
            _kit.Destroy();
        }

        public void Toggle() { Show(!_root.isVisible); }

        private void Show(bool on)
        {
            if (!on) { Release(); Settle(); CloseList(); NameMix(false); }
            _root.isVisible = on;
            if (!on) return;
            ThemePictures.Prepare(_controller.Ground);
            _controller.FindSkies();
            _root.BringToFront();
            _shown = 0f;
            _root.opacity = 0f;
            _frames = 0;
            _frameTime = 0;
            Refresh();
        }

        private void ShowTab(int tab)
        {
            CloseList();
            NameMix(false);
            _tab = tab;
            for (int i = 0; i < _tabs.Length; i++)
            {
                _pages[i].isVisible = _underlines[i].isVisible = i == tab;
                UiKit.Plain(_tabs[i], i == tab ? UiKit.Light : UiKit.Soft);
            }
            if (tab == ThemesPage) ShowPart(_part);
            if (tab == SkiesPage) ShowSkyFor(_atNight);
            ShowReset();
            ShowHelp();
        }

        /// <summary>The first page starts over with a click on the preset, and nothing here changes what another mod sets. So they have no button for that.</summary>
        private void ShowReset()
        {
            bool shown = _tab != PresetsPage && Taken(_tab == ThemesPage ? Params.Ground : _tab == SlidersPage ? Params.Groups[_group] : null) == null;
            _resetPage.isVisible = shown;
            _kit.Put(_compare, 0, 48, shown ? Inner - 132 : Inner, 30);
        }

        private void ShowGroup(int index)
        {
            _group = index;
            for (int i = 0; i < _groups.Count; i++)
            {
                UiKit.Choose(_groups[i], i == index);
                _groupPages[i].isVisible = i == index;
            }
            ShowReset();
        }

        /// <summary>Called every frame. Does next to nothing while the panel is closed.</summary>
        public void Tick()
        {
            DragButton();
            if (!_held && _open.isVisible) Settle(_open);
            if (!_root.isVisible) return;
            Settle(_root);
            RepeatStep();
            if (_pressed && !Input.GetMouseButton(0)) Release();
            FadeParts();
            // The clock runs fast, and nobody can read it faster than this.
            if (_controller.Lapsing && !_pressed && Time.frameCount % 6 == 0) ShowTime();
            TickList();
            if (_tab == ThemesPage && !_controller.Failed) TickThemes();
            if (_tab == SkiesPage && !_controller.Failed) TickSkies();
            _frames++;
            _frameTime += Time.unscaledDeltaTime;
            if (_frameTime < 0.5f) return;
            _fps = Mathf.RoundToInt(_frames / _frameTime);
            _frames = 0;
            _frameTime = 0;
            ShowStatus();
            // The table is read after the click, so a problem with it is known only now.
            ShowLut(_controller.Settings.Lut);
            if (_tab == ThemesPage) ShowGroundNote();
            if (_tab == SkiesPage && _skyCards != null) ShowSkyNote();
            if (!_controller.Settings.OwnTime) ShowTime();
        }

        private void ShowTime()
        {
            ShowClock();
            foreach (Row r in _rows) if (r.Param.Id == P.Time) ShowValue(r);
        }

        public void Refresh()
        {
            Settings s = _controller.Settings;
            bool best = s.Look == _hero.Key;
            _hero.Choose(best);
            _hero.State.text = !best ? Text.Use : s.LookAdjusted ? Text.Adjusted : Text.InUse;
            _hero.State.textColor = best ? UiKit.Accent : UiKit.Light;
            foreach (Card c in _moods)
            {
                c.Choose(c.Key == s.Look);
                c.State.text = c.Key == s.Look && s.LookAdjusted ? Text.Adjusted : "";
            }
            bool offered = false;
            for (int i = 0; i < _slots.Count; i++)
            {
                bool full = s.HasLook(i), current = full && s.Look == Settings.SlotName(i);
                UiKit.Choose(_slots[i], current);
                // Only the first empty place asks for a preset. All of them take one.
                if (!full && offered) UiKit.Ink(_slots[i], UiKit.Faint);
                _slots[i].text = !full ? offered ? Text.EmptySlot : Text.SaveHere : current && s.LookAdjusted ? Text.SaveChanges : Settings.SlotName(i);
                offered |= !full;
                _kit.Inset(_slots[i], 0, full ? 16 : 0);
                _clears[i].isVisible = full;
            }
            foreach (UIButton b in _weathers) UiKit.Choose(b, b.text == s.Weather);
            foreach (UIButton b in _qualities) UiKit.Choose(b, b.text == s.Quality);
            for (int i = 0; i < _smooths.Count; i++) UiKit.Choose(_smooths[i], Targets[i] == s.SmoothFps);
            foreach (Row r in _rows) ShowValue(r);
            foreach (Pick x in _picks) for (int i = 0; i < x.Buttons.Count; i++) UiKit.Choose(x.Buttons[i], (int)s[x.Id] == i);
            foreach (Switch x in _switches)
            {
                bool on = s[x.Param.Id] > 0f;
                x.Full.isVisible = x.Tick.isVisible = on;
                x.Edge.isVisible = !on;
                UiKit.Plain(x.Button, on ? UiKit.Light : UiKit.Soft);
            }
            for (int i = 0; i < _dots.Count; i++)
            {
                string group = Params.Groups[i];
                _dots[i].isVisible = Array.Exists(Params.All, delegate(Param p) { return p.Group == group && !s.IsNormal(p.Id); });
            }
            foreach (Card c in _luts) c.Choose(c.Key == s.Lut);
            ShowLut(s.Lut);
            if (_tab == ThemesPage) ShowGrounds();
            if (_tab == SkiesPage) ShowSkies();
            _undo.isEnabled = _controller.CanUndo;
            ShowClock();
            ShowStatus();
            ShowHelp();
        }

        /// <summary>The frame rate, and what "Keep it smooth" is doing about it.</summary>
        private void ShowStatus()
        {
            string rate = _fps == 0 ? "" : _fps + " fps", guard = _controller.Settings.SmoothFps == 0 || _controller.GuardStatus == Text.FullQuality ? "" : _controller.GuardStatus;
            _status.text = rate.Length > 0 && guard.Length > 0 ? guard + ", " + rate : guard + rate;
        }

        private void ShowLut(string key)
        {
            string problem = _controller.LutProblem;
            if (key == _shownLut && problem == null) return;
            bool packed = _luts.Exists(delegate(Card c) { return c.Key == key; });
            ShowName(_otherLut, problem ?? (packed ? Text.NoOtherLut : Luts.NameOf(key)));
            UiKit.Ink(_otherLut, problem != null ? UiKit.Accent : packed ? UiKit.Faint : UiKit.Light);
            _shownLut = problem == null ? key : null;
        }

        // What the controls do

        private void Use(Look look) { _controller.Change(delegate(Settings x) { look.CopyTo(x); }); }

        private void ClickSlot(int slot)
        {
            _controller.Change(delegate(Settings x)
            {
                bool changed = x.Look == Settings.SlotName(slot) && x.LookAdjusted;
                if (!x.HasLook(slot) || changed) x.SaveLook(slot); else x.UseLook(slot);
            });
        }

        private void NextLut(int direction)
        {
            List<Luts.Item> all = Luts.Others();
            int now = Mathf.Max(0, all.FindIndex(delegate(Luts.Item x) { return x.Key == _controller.Settings.Lut; }));
            string key = all[(now + direction + all.Count) % all.Count].Key;
            _controller.Change(delegate(Settings x) { x.ChooseLut(key); });
        }

        private void ResetPage()
        {
            string group = Params.Groups[_group];
            _controller.Change(delegate(Settings x)
            {
                if (_tab == LutsPage) x.ChooseLut(x.NormalLut);
                else if (_tab == ThemesPage) ResetGround(x);
                else if (_tab == SkiesPage) ResetSkies(x);
                else foreach (Param p in Params.All) if (p.Group == group) x.Reset(p.Id);
            });
            // The card that is in use now can be on another page.
            if (_tab == ThemesPage) ShowPart(_part);
        }

        /// <summary>Also gets the keys of everything inside the panel, before a line to type in does something with them.</summary>
        private void OnKey(UIComponent c, UIKeyEventParameter e)
        {
            if (_choice != null && PressInList(e.keycode)) { e.Use(); return; }
            if (_naming && (e.keycode == KeyCode.Return || e.keycode == KeyCode.KeypadEnter)) { e.Use(); SaveMix(); return; }
            if (e.keycode != KeyCode.Escape) return;
            e.Use();
            if (_choice != null) CloseList(); else if (_naming) NameMix(false); else Show(false);
        }

        /// <summary>Moves the line between the game's own picture and the recommended one.</summary>
        private void Wipe(float share)
        {
            _game.fillAmount = share;
            _kit.Put(_wipe, share * Inner - 0.75f, 0, 1.5f, HeroHeight);
        }

        private void Step() { Set(_stepRow, Current(_stepRow.Param) + _stepDirection * _stepRow.Param.Step); }

        private void RepeatStep()
        {
            if (_stepRow == null) return;
            if (!Input.GetMouseButton(0))
            {
                _stepRow = null;
                // While faded, Release does the same for both.
                if (!_pressed) { _controller.Commit(); Refresh(); }
                return;
            }
            if (Time.realtimeSinceStartup < _stepAt) return;
            _stepAt = Time.realtimeSinceStartup + RepeatEvery;
            Press(_stepRow.Block);
            Step();
        }

        private void Set(Row r, float v)
        {
            Settings s = _controller.Settings;
            // Before the change, or the hour of a time lapse is lost.
            if (r.Param.Id == P.TimeLapse && r.Param.Snap(v) != s[P.TimeLapse]) { StayHere(s); ShowClock(); }
            s[r.Param.Id] = v;
            if (r.Param.Id == P.Time) { s.OwnTime = true; ShowClock(); }
            s.Weather = Params.WeatherOf(r.Param.Id) ?? s.Weather;
            ShowValue(r);
            _controller.Changed();
        }

        /// <summary>The time of day in the picture becomes the player's own, so a time lapse begins and ends without a jump.</summary>
        private void StayHere(Settings s)
        {
            s[P.Time] = _controller.Hour;
            s.OwnTime = true;
        }

        private float Current(Param p) { return p.Id == P.Time ? _controller.Hour : _controller.Settings[p.Id]; }

        private static float Position(Param p, float v) { return Mathf.Clamp01((v - p.Min) / (p.Max - p.Min)) * Track; }

        private void ShowValue(Row r)
        {
            Param p = r.Param;
            float v = Current(p);
            _filling = true;
            r.Slider.value = v;
            _filling = false;
            // A share of fog or rain would say that there is some, also while the weather is another.
            bool off = (Params.WeatherOf(p.Id) ?? _controller.Settings.Weather) != _controller.Settings.Weather;
            r.Value.text = off ? "off" : p.Show(v);
            bool changed = !_controller.Settings.IsNormal(p.Id);
            r.Value.textColor = off ? UiKit.Soft : changed ? UiKit.Accent : UiKit.Light;
            r.Reset.isVisible = changed;
            // The line is filled from the game's own value to the chosen one. Time and sliders that only take away start at the left end.
            float from = Position(p, p.Id == P.Time || p.Game == p.Max ? p.Min : p.Game), to = Position(p, v);
            r.Fill.isVisible = Mathf.Abs(to - from) >= 0.5f;
            r.Fill.color = changed ? UiKit.Accent : UiKit.Soft;
            _kit.Put(r.Fill, TrackLeft + Mathf.Min(from, to), TrackTop - 1, Mathf.Max(1f, Mathf.Abs(to - from)), 2);
            // The mark is where Reset goes. Time has no value of its own to go back to.
            r.Mark.isVisible = changed && p.Id != P.Time;
            _kit.Put(r.Mark, TrackLeft + Position(p, _controller.Settings.Normal(p.Id)) - 0.75f, TrackTop - 5, 1.5f, 10);
        }

        private void DragDay(UIMouseEventParameter e)
        {
            Vector2 hit;
            if (!_day.GetHitPosition(e.ray, out hit)) return;
            Settings s = _controller.Settings;
            _controller.Begin(s.Clone());
            s[P.Time] = hit.x / _day.width * 24f;
            s.OwnTime = true;
            ShowClock();
        }

        private void ShowClock()
        {
            Settings s = _controller.Settings;
            float hour = Current(Params.Get(P.Time));
            _clock.text = Params.Get(P.Time).Show(hour);
            _clock.textColor = s.OwnTime ? UiKit.Accent : UiKit.Light;
            _follow.text = s.OwnTime ? Text.FollowGame : Text.FollowingGame;
            _follow.isEnabled = s.OwnTime;
            UiKit.Plain(_follow, UiKit.Soft);
            float x = Mathf.Clamp(hour / 24f * Inner, 1f, Inner - 1f);
            _kit.Put(_nowBack, x - 3, 0, 6, DayHeight + 10);
            _kit.Put(_now, x - 1, 1, 2, DayHeight + 8);
        }

        // Fading

        private void Press(UIPanel block)
        {
            if (_pressed) return;
            if (_live != block) Settle();
            _pressed = true;
            _controller.Begin(_controller.Settings.Clone());
            if (_live != null) return;
            _live = block;
            _liveBack = _kit.Shape(block, UiKit.Sheet, UiKit.Ground, -14, -10, block.width / _kit.Scale + 28, block.height / _kit.Scale + 20);
            _liveBack.SendToBack();
        }

        private void Release()
        {
            if (!_pressed) return;
            _pressed = false;
            _controller.Commit();
            Refresh();
        }

        private void FadeParts()
        {
            float step = Time.unscaledDeltaTime / FadeTime;
            if (_shown < 1f) { _shown = Mathf.Min(1f, _shown + step); _root.opacity = _shown; }
            float want = _pressed ? 0f : 1f;
            if (_live == null || _seen == want) return;
            _seen = Mathf.MoveTowards(_seen, want, step);
            ShowAround(_seen);
            if (_seen == 1f) Settle();
        }

        /// <summary>Ends a fade at once, with everything visible.</summary>
        private void Settle()
        {
            if (_live == null) return;
            UnityEngine.Object.Destroy(_liveBack.gameObject);
            _liveBack = null;
            _seen = 1f;
            ShowAround(1f);
            _live = null;
        }

        private void ShowAround(float opacity)
        {
            foreach (UIComponent b in _blocks) if (b != _live) b.opacity = opacity;
            _sheet.opacity = opacity;
            _shadow.opacity = opacity * ShadowDark;
        }
    }
}
