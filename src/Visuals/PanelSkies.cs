using System;
using System.Collections.Generic;
using System.IO;
using ColossalFramework.UI;
using UnityEngine;

namespace CS1Visuals
{
    /// <summary>The page with pictures of skies: one for the day and one for the night.</summary>
    public partial class Panel
    {
        private static readonly P[] SkySliders = { P.SkyShare, P.SkyTurn, P.SkyLight, P.SkyDims };

        private readonly List<UIButton> _hours = new List<UIButton>();
        private readonly List<UISlicedSprite> _hourDots = new List<UISlicedSprite>();
        private readonly List<Card> _skies = new List<Card>();
        /// <summary>The game's own sky by day and at night, for its cards.</summary>
        private readonly Texture2D[] _living = new Texture2D[2];
        private SkyCards _skyCards;
        private UILabel _skiesAt, _skyHint;
        private UIPanel _skyPager, _skyControls;
        private UIButton _skiesBefore, _skiesAfter, _sky, _skyNote;
        /// <summary>The page on the Workshop that a click on the note opens, or null.</summary>
        private string _skyLink;
        private bool _atNight, _skiesSeen;
        private int _skyPage;

        private void BuildSkies(UIPanel page)
        {
            if (_controller.Skies == null)
            {
                _kit.Label(page, Text.NoSkyShader, 13, false, UiKit.Soft, Pad, 0, Inner, ChoiceHeight, UIHorizontalAlignment.Left);
                return;
            }
            const float words = 136, left = words + Gap, name = Inner - left - UiKit.IconSize - 6;
            Words(page, new string[] { Text.ByDay, Text.AtNight }, 1, words, _hours, _hourDots, delegate(int i) { ShowSkyFor(i == 1); });
            Explain(_hours[0], Text.ByDayHelp);
            Explain(_hours[1], Text.AtNightHelp);
            UIPanel names = Block(page, Pad + left, 0, Inner - left, 4 + WordHeight);
            _sky = Field(names, 0, 1, name, delegate { return Text.SkyFieldHelp; }, delegate { OpenList(Top + 1, SkyChoice()); });
            Explain(_kit.IconButton(names, UiKit.Folder, Inner - left - UiKit.IconSize, 2, OpenSkyFolder), Text.SkyFolderHelp);

            const int across = 3, down = 3;
            const float tall = 49, step = tall + 25, under = 42 + down * step, wide = 112;
            UIPanel cards = Block(page, Pad, 42, Inner, down * step - 3);
            cards.eventMouseWheel += delegate(UIComponent c, UIMouseEventParameter e) { e.Use(); TurnSkies(e.wheelDelta > 0f ? -1 : 1); };
            _skyCards = new SkyCards(across * down, _controller.SkyCardFolder);
            _living[0] = _kit.Own(Pictures.Sky(false));
            _living[1] = _kit.Own(Pictures.Sky(true));
            for (int i = 0; i < across * down; i++)
            {
                int place = i;
                _skies.Add(PhotoCard(cards, null, "", _skyCards.Picture(i), i % across * (Third + Gap), i / across * step, tall, delegate { return SkyHelp(_skies[place].Key); }, delegate { UseSky(_skies[place].Key); }));
            }

            UIPanel foot = Block(page, Pad, under, Inner, ChoiceHeight);
            _skyNote = Note(foot, wide, delegate { return _skyLink; }, delegate { return _skyLink == null ? Text.HelpSkies : Text.GetSkyHelp; });
            _skyPager = Pager(foot, wide, TurnSkies, out _skiesAt, out _skiesBefore, out _skiesAfter);

            // Only a picture can be turned or made brighter. For the living sky there are sliders on other pages.
            const float rows = under + ChoiceHeight + 9;
            _skyControls = _kit.Area(page, 0, rows, Width, Content - rows);
            float y = 0;
            foreach (P id in SkySliders) { AddRow(_skyControls, Params.Get(id), y); y += RowStep; }
            AddSwitches(_skyControls, null, null, new List<Param> { Params.Get(P.Daylight), Params.Get(P.FollowSun), Params.Get(P.MovingClouds) }, y - 1);
            _skyHint = _kit.Label(Block(page, Pad, rows, Inner, 40), Text.LivingHint, 12.5f, false, UiKit.Soft, 0, 0, Inner, 40, UIHorizontalAlignment.Left);
        }

        /// <summary>A line to the left of the pager. It can lead to a page on the Workshop.</summary>
        private UIButton Note(UIComponent foot, float pager, Func<string> link, Func<string> help)
        {
            UIButton b = _kit.Button(foot, "", 12.5f, 0, 0, Inner - pager - Gap, ChoiceHeight, delegate { string what = link(); if (what != null) _controller.OpenWorkshop(what); });
            b.textHorizontalAlignment = UIHorizontalAlignment.Left;
            Explain(b, help);
            return b;
        }

        private static void ShowNote(UIButton note, string text, bool problem, bool link)
        {
            note.text = text;
            UiKit.Plain(note, problem ? UiKit.Accent : UiKit.Soft);
            if (!link) note.hoveredTextColor = note.pressedTextColor = note.textColor;
        }

        /// <summary>An arrow to each side of the number of the page that shows.</summary>
        private UIPanel Pager(UIComponent foot, float wide, Action<int> turn, out UILabel at, out UIButton before, out UIButton after)
        {
            UIPanel pager = _kit.Area(foot, Inner - wide, 0, wide, ChoiceHeight);
            _kit.Shape(pager, UiKit.Thin, UiKit.Line, 0, 0, wide, ChoiceHeight);
            at = _kit.Label(pager, "", 12.5f, false, UiKit.Soft, 28, 1, wide - 56, ChoiceHeight - 2, UIHorizontalAlignment.Center);
            before = _kit.IconButton(pager, UiKit.Before, 2, 1, delegate { turn(-1); });
            after = _kit.IconButton(pager, UiKit.Next, wide - 26, 1, delegate { turn(1); });
            return pager;
        }

        private void OpenSkyFolder()
        {
            string folder = _controller.SkyFolder;
            try
            {
                Directory.CreateDirectory(Path.Combine(folder, SkyFiles.CloudFolder));
                ColossalFramework.Utils.OpenInFileBrowser(folder);
            }
            catch (IOException e) { Mod.Log("The folder for sky pictures could not be made. " + e.Message); }
            catch (UnauthorizedAccessException e) { Mod.Log("The folder for sky pictures could not be made. " + e.Message); }
        }

        private void TurnSkies(int direction) { _skyPage += direction; ShowSkies(); }

        private Choice SkyChoice()
        {
            return new Choice
            {
                Lines = SkyLines,
                Used = delegate { return SkyInUse; },
                Help = SkyHelp,
                Take = delegate(string key) { UseSky(key); ShowSkyFor(_atNight); },
                More = new string[][] { new string[] { Text.SkyPhotos, Controller.SkiesThere }, new string[] { Text.Clouds, Controller.CloudsThere } }
            };
        }

        private List<Line> SkyLines()
        {
            List<Line> all = new List<Line>();
            string heading = null;
            foreach (string key in SkyKeys())
            {
                SkyFile f = FindSky(key);
                string kind = f == null ? null : f.Night ? Text.SkiesAtNight : f.Clouds ? Text.CloudPhotos : Text.SkyPhotos;
                if (kind != null && kind != heading) all.Add(new Line { Name = kind });
                heading = kind;
                all.Add(new Line { Key = key, Name = SkyName(key) });
            }
            return all;
        }

        /// <summary>Shows what there is for the day or for the night, on the page with the one in use.</summary>
        private void ShowSkyFor(bool night)
        {
            if (_skyCards == null) return;
            _atNight = night;
            for (int i = 0; i < _hours.Count; i++) UiKit.Choose(_hours[i], i == 1 == night);
            int now = SkyKeys().IndexOf(SkyInUse);
            _skyPage = now < 0 ? 0 : now / _skies.Count;
            ShowSkies();
        }

        private string SkyInUse { get { return _atNight ? _controller.Settings.NightSky : _controller.Settings.Sky; } }

        /// <summary>The keys of everything there is to choose from, in the order of the cards. Pictures of the night come first at night and last by day.</summary>
        private List<string> SkyKeys()
        {
            List<string> all = new List<string> { "" };
            if (_atNight) all.Add(Skies.Living);
            List<SkyFile> found = SkyCards.Found;
            if (found == null) return all;
            foreach (SkyFile f in found) if (_atNight && f.Night) all.Add(f.Key);
            foreach (SkyFile f in found) if (!f.Night) all.Add(f.Key);
            foreach (SkyFile f in found) if (!_atNight && f.Night) all.Add(f.Key);
            return all;
        }

        private void ShowSkies()
        {
            if (_skyCards == null) return;
            List<string> keys = SkyKeys();
            int pages = (keys.Count - 1) / _skies.Count + 1;
            _skyPage = Mathf.Clamp(_skyPage, 0, pages - 1);
            string used = SkyInUse;
            for (int i = 0; i < _skies.Count; i++)
            {
                int n = _skyPage * _skies.Count + i;
                Card c = _skies[i];
                c.Button.isVisible = n < keys.Count;
                c.Key = n < keys.Count ? keys[n] : null;
                c.Name.text = c.Key == null ? "" : _kit.Fit(SkyName(c.Key), 12, Third);
                c.Choose(c.Key != null && c.Key == used);
                SkyFile file = FindSky(c.Key);
                _skyCards.Show(i, file);
                c.Picture.texture = file != null || c.Key == null ? _skyCards.Picture(i) : _living[_atNight ? 1 : 0];
            }
            _skyPager.isVisible = pages > 1;
            _skiesAt.text = string.Format(Text.PageOf, _skyPage + 1, pages);
            _skiesBefore.isEnabled = _skyPage > 0;
            _skiesAfter.isEnabled = _skyPage < pages - 1;
            ShowName(_sky, SkyName(used));

            Settings s = _controller.Settings;
            _hourDots[0].isVisible = s.Sky.Length > 0;
            _hourDots[1].isVisible = s.NightSky.Length > 0;
            bool picture = s.Sky.Length > 0 || s.NightSky.Length > 0 && s.NightSky != Skies.Living;
            _skyControls.isVisible = picture;
            _skyHint.isVisible = !picture;
            ShowSkyNote();
            ShowHelp();
        }

        private static SkyFile FindSky(string key) { return string.IsNullOrEmpty(key) || SkyCards.Found == null ? null : SkyCards.Found.Find(delegate(SkyFile f) { return f.Key == key; }); }

        private string SkyName(string key)
        {
            if (key == Skies.Living || key == "" && !_atNight) return Text.LivingSky;
            if (key == "") return Text.SameSky;
            SkyFile f = FindSky(key);
            return f == null ? SkyFiles.NameOf(key) : f.Name;
        }

        private string SkyHelp(string key)
        {
            if (key == null) return "";
            if (key == "" && _atNight) return Text.SameSkyHelp;
            SkyFile f = FindSky(key);
            return f == null ? Text.LivingSkyHelp : string.Format(f.Night ? Text.NightSkyHelp : f.Clouds ? Text.CloudSkyHelp : Text.WholeSkyHelp, _kit.Fit(f.Name, 12, 200));
        }

        /// <summary>A line below the cards: what is wrong, or else what is going on.</summary>
        private void ShowSkyNote()
        {
            // It can have stopped with an error a moment ago.
            if (_controller.Skies == null) return;
            string problem = _controller.Skies.Problem(_atNight), key = SkyInUse, text;
            List<SkyFile> found = SkyCards.Found;
            _skyLink = problem != null && found != null && FindSky(key) == null ? Number(key) : null;
            if (_skyLink != null) text = string.Format(Text.MissingTheme, _kit.Fit(SkyName(key), 12.5f, 100));
            else if (problem != null) text = _kit.Fit(problem, 12.5f, _skyNote.width / _kit.Scale);
            else if (_controller.Skies.Busy) text = Text.ReadingSky;
            else if (found == null) text = Text.FindingSkies;
            else if (found.Count == 0) text = Text.NoSkies;
            else
            {
                int clouds = found.FindAll(delegate(SkyFile f) { return f.Clouds; }).Count;
                text = string.Format(Text.SkiesFound, found.Count - clouds, clouds);
            }
            ShowNote(_skyNote, text, problem != null, _skyLink != null);
        }

        private void UseSky(string key)
        {
            if (key == null) return;
            _controller.Change(delegate(Settings x) { if (_atNight) x.NightSky = key; else x.Sky = key; });
            ShowSkyNote();
        }

        private static void ResetSkies(Settings s)
        {
            s.Sky = s.NightSky = "";
            foreach (P id in SkySliders) s.Reset(id);
            s.Reset(P.Daylight);
            s.Reset(P.FollowSun);
            s.Reset(P.MovingClouds);
        }

        private void TickSkies()
        {
            if (_skyCards == null || _controller.Skies == null) return;
            _controller.FindSkies();
            if (_skyCards.EveryFrame())
            {
                // Only the first list turns to the page with the one in use. Later the player can be somewhere else.
                if (_skiesSeen) ShowSkies(); else ShowSkyFor(_atNight);
                _skiesSeen = true;
                _controller.Skies.LookAgain();
                RefreshList();
            }
            for (int i = 0; i < _skies.Count; i++)
            {
                bool ready = FindSky(_skies[i].Key) == null || _skyCards.Ready(i);
                if (_skies[i].Picture.isVisible != ready) _skies[i].Picture.isVisible = ready;
            }
        }
    }
}
