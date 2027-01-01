using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using ColossalFramework.UI;
#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
#endif
using UnityEngine;

namespace CS1Visuals
{
    /// <summary>
    /// Shows the real panel with the game's own interface code and fonts, clicks through it with a mouse of its own and saves pictures.
    /// </summary>
    public class PanelTest : MonoBehaviour
    {
        private static readonly string Out = Path.GetFullPath("Out");
        private Camera _camera;
        private UIView _view;
        private Controller _controller;
        private Panel _panel;
        private string _report = "", _workshop;
        private readonly Dictionary<string, Shader> _shaders = new Dictionary<string, Shader>();
        private int _passed, _failed;

        /// <summary>Started by the editor. The rest happens in play mode, where the interface behaves as in the game.</summary>
        public static void Run()
        {
#if UNITY_EDITOR
            PlayerSettings.colorSpace = ColorSpace.Linear;
            PlayerSettings.runInBackground = true;
            // The game's class for pictures needs this, and the game does it when it starts. In play mode it would look for Steam.
            Assembly game = typeof(ColossalFramework.Importers.Image).Assembly;
            game.GetType("ColossalFramework.BootStrapper").GetMethod("Preload", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic).Invoke(null, null);
            foreach (UnityEngine.Object b in Resources.FindObjectsOfTypeAll(game.GetType("ColossalFramework.PlatformServices.PlatformServiceBehaviour"))) DestroyImmediate(((Component)b).gameObject);
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            new GameObject("PanelTest").AddComponent<PanelTest>();
            EditorApplication.isPlaying = true;
#endif
        }

        private void Awake() { Application.logMessageReceived += OnLog; }

        private void OnLog(string message, string stack, LogType type)
        {
            // The game's texts are not here, and the panel does not use them.
            if (message.StartsWith("Localization")) return;
            if (type == LogType.Exception || type == LogType.Error || type == LogType.Assert) { _report += "ERROR " + message + "\n" + stack + "\n"; Finish(1); }
        }

        private void Finish(int code)
        {
            File.WriteAllText("test.txt", _report + _passed + " passed, " + _failed + " failed\n");
#if UNITY_EDITOR
            EditorApplication.Exit(code);
#endif
        }

        private void Check(bool ok, string name) { if (ok) _passed++; else { _failed++; _report += "FAILED: " + name + "\n"; } }

        private Settings Now { get { return _controller.Settings; } }

        private IEnumerator Start()
        {
            Directory.CreateDirectory(Out);
            int tall = int.Parse(File.ReadAllText("height.txt").Trim());
            yield return StartCoroutine(Open(tall));
            string[] pages = Panel.PagesForTest();
            for (int page = 0; page < pages.Length; page++)
            {
                _panel.ShowForTest(page);
                yield return StartCoroutine(WaitForPictures());
                yield return StartCoroutine(Shoot("page " + page + " " + pages[page]));
                CheckTexts("page " + pages[page]);
            }
            CheckHelp();
            _panel.ShowForTest(-1);
            yield return StartCoroutine(Play());
            yield return StartCoroutine(PlayList());
            yield return StartCoroutine(PlaySoil());
            yield return StartCoroutine(PlaySizes());
            yield return StartCoroutine(PlayMixes());
            yield return StartCoroutine(PlaySkies());
            yield return StartCoroutine(PlayView());
            yield return StartCoroutine(PlayTimeLapse());
            yield return StartCoroutine(Resize(tall == 1440 ? 1080 : 1440));
            yield return StartCoroutine(WithThemeMixer());
            yield return StartCoroutine(WithStoppedParts());
            Finish(_failed == 0 ? 0 : 1);
        }

        /// <summary>The game cuts off text that is too wide or too tall.</summary>
        private void CheckTexts(string page)
        {
            string cut = "";
            foreach (UILabel l in All<UILabel>()) if (!Fits(l, l.text)) cut += " | " + l.text;
            foreach (UIButton b in All<UIButton>()) if (!Fits(b, b.text)) cut += " | " + b.text;
            Check(cut == "", page + " shows all of its text" + cut);
        }

        /// <summary>Every part of something stands on whole pixels of the screen, so its lines and text are sharp.</summary>
        private void CheckSharp(string what, UIComponent root)
        {
            string blurred = "";
            int count = 0;
            foreach (UIComponent c in root.GetComponentsInChildren<UIComponent>())
            {
                // The knob of a slider is round and stands where the value is.
                UISlider s = c.GetComponentInParent<UISlider>();
                if (c.size.x * c.size.y == 0f || s != null && s.thumbObject != null && c.transform.IsChildOf(s.thumbObject.transform)) continue;
                Vector3 a = OnScreen(c, 0), b = OnScreen(c, 2);
                if (Whole(a) && Whole(b) || ++count > 3) continue;
                blurred += " | " + c.GetType().Name + " from " + a.x + ", " + a.y + " to " + b.x + ", " + b.y;
            }
            Check(count == 0, what + " is sharp" + (count > 0 ? ", but " + count + " parts are not" + blurred : ""));
        }

        private static bool Whole(Vector3 v) { return Mathf.Abs(v.x - Mathf.Round(v.x)) < 0.03f && Mathf.Abs(v.y - Mathf.Round(v.y)) < 0.03f; }

        private void CheckInside(string what, UIComponent c)
        {
            Vector3 a = OnScreen(c, 0), b = OnScreen(c, 2);
            // The game rounds the size of its interface up, so the edge can be a little outside.
            Check(a.x > -2 && b.x < Screen.width + 2 && b.y > -2 && a.y < Screen.height + 2, what + " is inside the screen, from " + a.x + ", " + a.y + " to " + b.x + ", " + b.y);
        }

        /// <summary>The corners go around: top left, top right, bottom right, bottom left.</summary>
        private Vector3 OnScreen(UIComponent c, int corner) { return _camera.WorldToScreenPoint(c.GetCorners()[corner]); }

        /// <summary>Tries every help text in the footer, and everything the guard can say in the header.</summary>
        private void CheckHelp()
        {
            _panel.ShowForTest(0);
            UILabel help = Label(Text.HelpPresets), status = new List<UILabel>(All<UILabel>()).Find(delegate(UILabel l) { return l.textAlignment == UIHorizontalAlignment.Right && l.width > 200 * Screen.height / 1080f; });
            List<string> texts = new List<string> { Text.Failed, string.Format(Text.PartFailed, "Skies, Distance"), string.Format(Text.Overlap, "Lumina, PostProcessFX"), string.Format(Text.Overlap, "Lumina (in A Mod with a Name That Does No...)") };
            foreach (FieldInfo f in typeof(Text).GetFields()) if (f.Name.EndsWith("Help") || f.Name.StartsWith("Help")) texts.Add((string)f.GetRawConstantValue());
            foreach (Param p in Params.All) texts.Add(p.Help);
            foreach (Look l in Looks.All) texts.Add(l.Description);
            foreach (PackedLut l in LutPack.All) texts.Add(l.Help);
            foreach (string w in new string[] { "Game", "Clear", "Fog", "Rain" }) texts.Add(Text.WeatherHelp(w));
            foreach (string q in new string[] { "Light", "Balanced", "High" }) texts.Add(Text.QualityHelp(q));
            foreach (P id in new P[] { P.Contours, P.Zones, P.Districts }) for (int i = 0; i < Params.Choices.Length; i++) texts.Add(Text.ChoiceHelp(id, i));
            foreach (Part p in Parts.All) texts.Add(string.Format(Text.PartNow, Text.PartHelp(p.ToString()), "A Very Realistic Map Theme"));
            // Names are shortened to the same width as in the panel.
            const string name = "A Map Theme from the Workshop with a Name That Does Not Want to End";
            string longest = Cut(help, name, 280), whole = Cut(help, name, 200), shorter = Cut(help, name, 120);
            texts.RemoveAll(delegate(string t) { return t.Contains("{"); });
            foreach (string used in new string[] { Text.UseGround, Text.GroundInUse, Text.UseMix }) texts.Add(string.Format(used, longest, Text.WholeCity));
            foreach (string made in new string[] { Text.UseMixWithLut, Text.MixWithLutInUse }) texts.Add(string.Format(made, Cut(help, name, 170), Text.WholeCity, Cut(help, name, 140)));
            string under = Text.PartName(Part.Forest.ToString());
            foreach (string used in new string[] { Text.UseGround, Text.GroundInUse, Text.UseMix }) texts.Add(string.Format(used, longest, under));
            foreach (string made in new string[] { Text.UseMixWithLut, Text.MixWithLutInUse }) texts.Add(string.Format(made, Cut(help, name, 170), under, Cut(help, name, 140)));
            foreach (string mine in new string[] { Text.UseMyMix, Text.MyMixInUse, Text.UseLut }) texts.Add(string.Format(mine, longest));
            foreach (string sky in new string[] { Text.WholeSkyHelp, Text.CloudSkyHelp, Text.NightSkyHelp }) texts.Add(string.Format(sky, whole));
            texts.Add(string.Format(Text.MixLacks, shorter, string.Format(Text.MixLacksMore, shorter, 12)));
            foreach (string more in new string[] { Text.MapThemes, Text.ThemeMixes, Text.SkyPhotos, Text.Clouds }) texts.Add(string.Format(Text.FindMoreHelp, more.ToLowerInvariant()));
            string cut = "";
            foreach (string t in texts) if (!Fits(help, t)) cut += "\n    " + t;
            Check(texts.Count > 80 && cut == "", "every help text fits in the footer" + cut);
            cut = "";
            foreach (string s in new string[] { Text.NothingHelps, Text.ProcessorIsSlow, Text.CardIsSlow, Text.ShadowsLowered, Text.DetailLowered, Text.CornersLowered, Text.BothLowered }) if (!Fits(status, s + ", 144 fps")) cut += " | " + s;
            Check(cut == "", "everything the guard says fits in the header" + cut);
        }

        /// <summary>Shortens a name to a width in units, as the panel does.</summary>
        private static string Cut(UILabel like, string name, float units)
        {
            float wide = units * Screen.height / 1080f;
            if (Wide(like, name) <= wide) return name;
            while (name.Length > 1 && Wide(like, name + "...") > wide) name = name.Substring(0, name.Length - 1);
            return name.TrimEnd() + "...";
        }

        private static float Wide(UILabel like, string text)
        {
            using (UIFontRenderer r = like.font.ObtainRenderer())
            {
                r.maxSize = new Vector2(9999f, 9999f);
                r.wordWrap = false;
                r.multiLine = true;
                r.pixelRatio = 1f;
                r.textScale = like.textScale;
                return r.MeasureString(text).x;
            }
        }

        private static bool Fits(UITextComponent c, string text)
        {
            if (string.IsNullOrEmpty(text)) return true;
            UILabel l = c as UILabel;
            bool wrap = l != null && l.wordWrap;
            float wide = c.width - (l == null ? ((UIButton)c).textPadding.horizontal : 0);
            using (UIFontRenderer r = c.font.ObtainRenderer())
            {
                r.maxSize = new Vector2(wrap ? wide : 9999f, 9999f);
                r.wordWrap = wrap;
                r.multiLine = true;
                r.pixelRatio = 1f;
                r.textScale = c.textScale;
                Vector2 size = r.MeasureString(text);
                return size.x <= wide && size.y <= c.height + 1f;
            }
        }

        /// <summary>The player chooses another resolution while the panel is open.</summary>
        private IEnumerator Resize(int tall)
        {
            Open("Light");
            Check(!_panel.Outdated, "the panel is drawn for this screen");
            // First it only gets narrower, and as odd as a window can be. Then the middle of the screen is between two pixels.
            Now.HasPosition = Now.HasButtonPosition = false;
            yield return StartCoroutine(Redraw("a narrower screen", Screen.width * 3 / 4 | 1, Screen.height));
            yield return StartCoroutine(Redraw("another screen", tall * 16 / 9, tall));
            yield return StartCoroutine(Shoot("use 8 other size"));
        }

        /// <summary>The page with signs, names and lines, and the one with distances.</summary>
        private IEnumerator PlayView()
        {
            _controller.Change(delegate(Settings x) { x.ResetChoices(); });
            Open(Params.View);
            yield return StartCoroutine(Frames(2));
            Check(Ticks() == 11 && Now[P.DarkInfoViews] == 0 && Label(Text.ToggleItToo) == null && Label(Text.ExternalView) == null, "the page View starts like the game");
            UIButton icons = Button("Problem icons");
            yield return StartCoroutine(Click(icons));
            Check(Now[P.ProblemIcons] == 0 && Ticks() == 10 && !Now.LookAdjusted && Help == Params.Get(P.ProblemIcons).Help, "a click hides the signs, and the preset stays");
            yield return StartCoroutine(Click(Button("Info views by tools"), 0.05f));
            Check(Now[P.ToolViews] == 0 && Ticks() == 9, "so does one on the box of the last one");
            UIComponent contours = Label("Contour lines").parent, zones = Label("Zones").parent;
            Check(Chosen(contours) == "Game" && Chosen(zones) == "Game", "lines and zones are left to the game");
            yield return StartCoroutine(Click(Within(contours, "Never")));
            Check(Now[P.Contours] == Params.Never && Now[P.Zones] == Params.AsGame && Chosen(contours) == "Never" && Chosen(zones) == "Game" && Help == Text.ChoiceHelp(P.Contours, Params.Never), "a choice counts for its own row only");
            yield return StartCoroutine(Click(Within(zones, "Always")));
            Check(Now[P.Zones] == Params.Always && Chosen(zones) == "Always", "and another row has its own");
            yield return StartCoroutine(Shoot("use 27 view"));
            yield return StartCoroutine(Click(Icon(Root, UiKit.Undo)));
            Check(Now[P.Zones] == Params.AsGame && Now[P.Contours] == Params.Never && Chosen(zones) == "Game", "undo knows choices");
            yield return StartCoroutine(Click(Button(Text.ResetPage)));
            Check(Now[P.Contours] == Params.AsGame && Now[P.ProblemIcons] == 1 && Ticks() == 11, "reset puts the page back");

            yield return StartCoroutine(Click(Button(Params.Distance)));
            Check(Label(Text.DistanceNote) != null && Label("Trees") != null && Label("People") != null, "each kind of thing has its own distance");
            yield return StartCoroutine(Click(Icon(Label("Trees").parent, UiKit.More)));
            Check(Now[P.FarTrees] == 105 && Label("105 %") != null && !Now.LookAdjusted, "a distance is not part of the preset");
            yield return StartCoroutine(Click(Slider("People"), 0.98f));
            Check(Now[P.FarPeople] >= 190, "and the slider for people goes to twice as far");
            yield return StartCoroutine(Shoot("use 28 distance"));
            yield return StartCoroutine(Click(Button(Text.ResetPage)));
            Check(Now[P.FarTrees] == 100 && Now[P.FarPeople] == 100, "and reset knows them");
        }

        private UIButton Within(UIComponent row, string text) { foreach (UIButton b in row.GetComponentsInChildren<UIButton>()) if (b.text == text) return b; return null; }

        /// <summary>The word that is chosen in a row, or all of them when there is more than one.</summary>
        private static string Chosen(UIComponent row)
        {
            List<string> all = new List<string>();
            foreach (UIButton b in row.GetComponentsInChildren<UIButton>()) if (b.normalBgSprite == UiKit.Box) all.Add(b.text);
            return string.Join("+", all.ToArray());
        }

        /// <summary>The day passes by itself, and it stays where it is when that ends.</summary>
        private IEnumerator PlayTimeLapse()
        {
            Open("Light");
            yield return StartCoroutine(Frames(2));
            UIComponent lapse = Label("Time lapse").parent, time = Label("Time of day").parent;
            float now = Params.Get(P.Time).Snap(SimulationManager.instance.m_currentDayTimeHour);
            Check(!Now.OwnTime && Shown(lapse) == "off", "the time follows the city");
            _controller.LapseHour = now;
            yield return StartCoroutine(Click(Icon(lapse, UiKit.More)));
            Check(Now[P.TimeLapse] == 1 && Now.OwnTime && Now[P.Time] == now && Shown(lapse) == "2 h" && _controller.Lapsing, "a time lapse begins at the hour of the city");
            _controller.LapseHour = 21.25f;
            yield return StartCoroutine(Frames(8));
            Check(Shown(time) == Params.Get(P.Time).Show(21.25f) && Now[P.Time] == now, "the clock follows it");
            yield return StartCoroutine(Shoot("use 29 time lapse"));
            yield return StartCoroutine(Click(Icon(lapse, UiKit.More)));
            Check(Now[P.TimeLapse] == 2 && Now[P.Time] == 21.25f, "another speed goes on from there");
            _controller.LapseHour = 5f;
            yield return StartCoroutine(Click(Icon(lapse, UiKit.Reset)));
            Check(Now[P.TimeLapse] == 0 && Now.OwnTime && Now[P.Time] == 5f && Shown(time) == Params.Get(P.Time).Show(5f), "and the light stays when it ends");
            yield return StartCoroutine(Click(Icon(lapse, UiKit.More)));
            yield return StartCoroutine(Click(Icon(time, UiKit.Reset)));
            Check(!Now.OwnTime && Now[P.TimeLapse] == 0 && Shown(lapse) == "off", "the city's own time ends it too");
            yield return StartCoroutine(Click(Icon(lapse, UiKit.More)));
            Open(Text.PresetsTab);
            yield return StartCoroutine(Click(Button(Text.FollowGame)));
            Check(!Now.OwnTime && Now[P.TimeLapse] == 0, "so does the button beside the day");
        }

        private static string Shown(UIComponent row) { foreach (UILabel l in row.GetComponentsInChildren<UILabel>()) if (l.textAlignment == UIHorizontalAlignment.Right) return l.text; return null; }

        /// <summary>Theme Mixer sets the ground, so the panel says so and has nothing to click there. Distances stay with Visuals.</summary>
        private IEnumerator WithThemeMixer()
        {
            _controller.Ground.LeaveToThemeMixer();
            _controller.ToggleItToo = true;
            _controller.Overlap = "ThemeMixer, VisibilityControl";
            _panel.Destroy();
            _controller.Panel = _panel = new Panel(_controller);
            Input.mousePosition = new Vector3(5, 5, 0);
            Open(Params.Ground);
            yield return StartCoroutine(Wait(0.3f));
            Check(Label(Text.ExternalGround) != null && Label("Variety") == null && Label(Text.Sprites) == null && Button(Text.ResetPage) == null, "the sliders for the ground give way to Theme Mixer");
            Check(Label(string.Format(Text.Overlap, "ThemeMixer, VisibilityControl")) != null, "and the footer tells that it is on");
            CheckTexts("the ground with Theme Mixer");
            yield return StartCoroutine(Shoot("use 12 theme mixer"));
            Open(Params.Distance);
            Check(Label("Trees") != null && Label(Text.DistanceNote) != null && Button(Text.ResetPage) != null, "the distances stay with Visuals");
            CheckTexts("the distances with Visibility Control");
            Open(Params.View);
            Check(Label(Text.ToggleItToo) != null && Button(Text.ResetPage) != null, "the page View tells that Toggle It! is on");
            CheckTexts("the page View with Toggle It!");
            yield return StartCoroutine(Shoot("use 30 toggle it"));
            _controller.ToggleItToo = false;
            _controller.BuildAssistToo = true;
            _panel.Destroy();
            _controller.Panel = _panel = new Panel(_controller);
            Open(Params.View);
            yield return StartCoroutine(Frames(2));
            Check(Label(Text.ExternalView) != null && Button("Problem icons") == null && Button(Text.ResetPage) == null, "the page View gives way to Build Assist");
            CheckTexts("the page View with Build Assist");
            yield return StartCoroutine(Shoot("use 31 build assist"));
            Open("Light");
            Check(Label("Moonlight") != null && Button(Text.ResetPage) != null, "the other sliders are still there");
            Open(Text.ThemesTab);
            yield return StartCoroutine(WaitForPictures());
            string before = Now.From(Part.Grass);
            yield return StartCoroutine(Click(Label(Text.MapGround).parent));
            yield return StartCoroutine(Click(Card(ThemePictures.Found[0])));
            Check(Now.From(Part.Grass) == before && Button(Text.ExternalGround) != null && Button(Text.ResetPage) == null, "a click on a theme changes nothing while Theme Mixer is on");
            yield return StartCoroutine(Click(Button(Text.SaveMix)));
            Check(Button(Text.SaveMix) != null, "and there is no mix to save");
            CheckTexts("the themes with Theme Mixer");
            Open(Text.ThemesTab + " " + Part.Forest);
            yield return StartCoroutine(WaitForPictures());
            Check(Label(Text.MapGround) != null && Label("Forest floor") == null, "and the sliders for the color under trees are gone");
        }

        /// <summary>A part can stop with an error while the rest goes on. The panel can be open then, and it is drawn again in the next frame without what is gone.</summary>
        private IEnumerator WithStoppedParts()
        {
            _controller.ToggleItToo = false;
            _controller.BuildAssistToo = false;
            Open(Text.SkiesTab);
            yield return StartCoroutine(WaitForPictures());
            SkyFile sky = SkyCards.Found.Find(delegate(SkyFile f) { return !f.Night; });
            Skies gone = _controller.Skies;
            _controller.Skies = null;
            gone.Remove();
            _controller.Stopped = Text.SkiesTab + ", " + Params.Distance + ", " + Params.View;
            yield return StartCoroutine(Click(SkyCard(sky)));
            yield return StartCoroutine(Wait(0.7f));
            Check(Root.isVisible && Now.Sky == sky.Key, "the panel goes on when a part stops while its page is open");
            Panel old = _panel;
            old.Destroy();
            _controller.Panel = _panel = new Panel(_controller);
            _panel.ContinueFrom(old);
            yield return StartCoroutine(Point(_view.transform, new Vector2(100, 100)));
            yield return StartCoroutine(Wait(0.3f));
            Check(Label(Text.NoSkyShader) != null && Label(string.Format(Text.PartFailed, _controller.Stopped)) != null, "then its page is empty, and the footer tells what has stopped");
            CheckTexts("the page of skies when they have stopped");
            yield return StartCoroutine(Shoot("use 31 stopped"));
            foreach (string page in new string[] { Params.Distance, Params.View })
            {
                Open(page);
                Check(Label(Text.PartOff) != null && Label("Trees") == null && Button(Params.Get(P.Borders).Name) == null && Button(Text.ResetPage) == null, "there is nothing to click on the page " + page + " when it has stopped");
                CheckTexts("the page " + page + " when it has stopped");
            }
            Open("Light");
            Check(Label("Moonlight") != null && Button(Text.ResetPage) != null, "the other sliders are still there when parts have stopped");
        }

        /// <summary>What the controller does when the panel is outdated.</summary>
        private IEnumerator Redraw(string screen, int wide, int tall)
        {
            Aim(wide, tall);
            Check(_panel.Outdated, screen + " is noticed");
            Panel old = _panel;
            old.Destroy();
            _panel = new Panel(_controller);
            _controller.Panel = _panel;
            _panel.ContinueFrom(old);
            yield return StartCoroutine(Wait(0.3f));
            Check(!_panel.Outdated && Root.isVisible && Label("Moonlight") != null && Mathf.Abs(Root.width - 400 * tall / 1080f) < 1f, "the panel is drawn again on the same page for " + screen);
            CheckTexts(screen);
            foreach (UIComponent c in new UIComponent[] { Root, Button(Text.OpenButton) })
            {
                CheckSharp(c.name + " on " + screen, c);
                CheckInside(c.name + " on " + screen, c);
            }
            Vector3 stood = Root.transform.position;
            bool still = true;
            for (int i = 0; i < 10; i++) { yield return StartCoroutine(Frames(1)); still &= Root.transform.position == stood; }
            Check(still, "nothing pulls the panel back and forth on " + screen);
        }

        /// <summary>Uses the panel the way a player would.</summary>
        private IEnumerator Play()
        {
            Look best = Looks.Get(Looks.Default), golden = Looks.Get("Golden");
            _panel.ShowForTest(0);
            _panel.ShowForTest(-1);
            Check(!Root.isVisible, "the panel starts closed");
            yield return StartCoroutine(Click(Button(Text.OpenButton)));
            yield return StartCoroutine(Wait(0.3f));
            Check(Root.isVisible && Root.opacity == 1f, "the button opens it");
            Check(Now.Look == best.Name && Now.Lut == best.Lut && !Now.LookAdjusted && Label(Text.InUse) != null, "it starts with the recommended preset");
            Check(Label(Text.HelpPresets) != null, "help for the page is shown");

            yield return StartCoroutine(Point(Label("Golden").parent, 0.5f));
            Check(Label(golden.Description) != null, "pointing at a preset tells what it is");
            yield return StartCoroutine(Shoot("use 1 point"));
            yield return StartCoroutine(Click(Label("Golden").parent));
            Check(Now.Look == "Golden" && Now.Lut == golden.Lut && Now[P.Warmth] == golden[P.Warmth] && !Now.LookAdjusted, "a preset brings its sliders and its LUT");

            // Everything but the row fades while its slider is dragged.
            UISlider strength = Slider("Strength");
            yield return StartCoroutine(Point(strength, 0.99f));
            yield return StartCoroutine(Press(true));
            yield return StartCoroutine(Point(strength, 0.4f));
            yield return StartCoroutine(Wait(0.3f));
            Check(Now[P.Strength] == 40 && Seen(strength) == 1f && Seen(Label("Weather")) == 0f && !_controller.CanUndo == false, "dragging a slider shows only that slider");
            yield return StartCoroutine(Shoot("use 2 drag"));
            yield return StartCoroutine(Press(false));
            yield return StartCoroutine(Wait(0.3f));
            Check(Seen(Label("Weather")) == 1f && Label("40 %") != null, "the rest comes back");
            yield return StartCoroutine(Click(Icon(Root, UiKit.Undo)));
            Check(Now[P.Strength] == 100 && Now.Look == "Golden", "undo takes back the drag");
            yield return StartCoroutine(Click(Icon(Root, UiKit.Undo)));
            Check(Now.Look == best.Name && !_controller.CanUndo, "undo takes back the preset");

            // LUTs
            yield return StartCoroutine(Click(Button(Text.LutsTab)));
            yield return StartCoroutine(Click(Label("Nordic").parent));
            Check(Now.Lut == LutPack.Key("Nordic") && Now[P.ColorTable] == 100 && Now.LookAdjusted, "a click chooses a LUT");
            yield return StartCoroutine(Click(Icon(Root, UiKit.Next)));
            Check(Now.Lut == "LUTSunny" && Button("Sunny") != null, "the arrow goes to the next of the other LUTs");
            yield return StartCoroutine(Click(Icon(Root, UiKit.Next)));
            Check(Now.Lut == "1.Long", "and on");
            CheckTexts("a long name");
            yield return StartCoroutine(Shoot("use 3 lut"));
            yield return StartCoroutine(Click(Icon(Root, UiKit.Before)));
            yield return StartCoroutine(Click(Icon(Root, UiKit.Before)));
            Check(Now.Lut == "", "and back to the game's own");
            yield return StartCoroutine(Click(Button(Text.ResetPage)));
            Check(Now.Lut == best.Lut && !Now.LookAdjusted, "reset brings the preset's LUT back");
            _controller.LutProblem = string.Format(Text.MissingLut, "Sunny");
            _panel.Refresh();
            Check(Button("Sunny is missing") != null, "a problem with a LUT is told");
            _controller.LutProblem = null;
            _panel.Refresh();
            Check(Button(Text.NoOtherLut) != null, "and gone again");

            // Sliders
            yield return StartCoroutine(Click(Button(Text.SlidersTab)));
            yield return StartCoroutine(Click(Button("Light")));
            UIComponent moon = Label("Moonlight").parent;
            yield return StartCoroutine(Point(moon, 0.5f));
            Check(Label(Params.Get(P.Moon).Help) != null, "pointing at a slider tells what it does");
            yield return StartCoroutine(Click(Icon(moon, UiKit.More)));
            Check(Now[P.Moon] == best[P.Moon] + 5 && Icon(moon, UiKit.Reset) != null, "plus moves one step");
            yield return StartCoroutine(Point(Icon(moon, UiKit.Less), 0.5f));
            yield return StartCoroutine(Press(true));
            yield return StartCoroutine(Wait(0.9f));
            yield return StartCoroutine(Press(false));
            yield return StartCoroutine(Wait(0.3f));
            Check(Now[P.Moon] < best[P.Moon] - 10 && Seen(Label("Sunlight")) == 1f, "holding minus keeps going");
            yield return StartCoroutine(Shoot("use 4 adjusted"));
            yield return StartCoroutine(Click(Icon(moon, UiKit.Reset)));
            Check(Now[P.Moon] == best[P.Moon] && Icon(moon, UiKit.Reset) == null, "reset puts one slider back");
            yield return StartCoroutine(Point(Slider("Moonlight"), 1f));
            yield return StartCoroutine(Click(Slider("Sky brightness"), 0.9f));
            Check(Now[P.Sky] > 170, "a click on the line moves the slider there");
            yield return StartCoroutine(Click(Button(Text.ResetPage)));
            Check(!Now.LookAdjusted, "reset puts the page back");

            // Fog and rain have a slider here and a button under Weather
            yield return StartCoroutine(Click(Button("Air")));
            UIComponent fog = Label("Fog").parent, rain = Label("Rain or snow").parent;
            Check(Now.Weather == "Game" && Shows(fog, "off") && Shows(rain, "off"), "the sliders for fog and rain say that there is none");
            yield return StartCoroutine(Click(Icon(fog, UiKit.More)));
            Check(Now.Weather == "Fog" && Now[P.Fog] == 75 && Shows(fog, "75 %") && Shows(rain, "off") && !Now.LookAdjusted, "moving the one for fog brings fog");
            yield return StartCoroutine(Shoot("use 12 fog"));
            yield return StartCoroutine(Click(Icon(rain, UiKit.Less)));
            Check(Now.Weather == "Rain" && Shows(rain, "55 %") && Shows(fog, "off"), "and the other one rain in its place");
            yield return StartCoroutine(Click(Icon(Root, UiKit.Undo)));
            yield return StartCoroutine(Click(Icon(Root, UiKit.Undo)));
            Check(Now.Weather == "Game" && Now[P.Fog] == 70 && Now[P.Rain] == 60 && Shows(fog, "off"), "undo takes both away again");

            // The three boxes below the sliders for the ground
            yield return StartCoroutine(Click(Button(Params.Ground)));
            UIButton hay = Button("Hay");
            yield return StartCoroutine(Point(Label(Text.Sprites), 0.5f));
            Check(Label(Text.SpritesHelp) != null && Ticks() == 0, "the ground starts without sprites");
            yield return StartCoroutine(Click(hay));
            Check(Now[P.HaySprites] == 1 && Now[P.GrassSprites] == 0 && Now[P.RockSprites] == 0 && Ticks() == 1 && Now.LookAdjusted && Label(Params.Get(P.HaySprites).Help) != null, "a click shows one kind of sprites");
            yield return StartCoroutine(Click(Button("Rock"), 0.1f));
            Check(Now[P.HaySprites] == 1 && Now[P.RockSprites] == 1 && Ticks() == 2, "and another one too");
            yield return StartCoroutine(Shoot("use 11 sprites"));
            yield return StartCoroutine(Click(hay));
            Check(Now[P.HaySprites] == 0 && Now[P.RockSprites] == 1 && Ticks() == 1, "a second click hides them again");
            yield return StartCoroutine(Click(Icon(Root, UiKit.Undo)));
            Check(Now[P.HaySprites] == 1 && Ticks() == 2, "undo knows them");
            yield return StartCoroutine(Click(Button(Text.ResetPage)));
            Check(!Now.LookAdjusted && Ticks() == 0, "and so does reset");

            yield return StartCoroutine(PlayThemes());

            // Own presets
            yield return StartCoroutine(Click(Button(Text.SlidersTab)));
            yield return StartCoroutine(Click(Button("Color")));
            yield return StartCoroutine(Click(Icon(Label("Warmth").parent, UiKit.More)));
            yield return StartCoroutine(Click(Button(Text.PresetsTab)));
            Check(Label(Text.Adjusted) != null, "a changed preset says so");
            yield return StartCoroutine(Click(Button(Text.SaveHere)));
            Check(Now.Look == "My preset 1" && Now.HasLook(0) && !Now.LookAdjusted && Button("My preset 1") != null, "the picture is saved as an own preset");
            Open("Color");
            yield return StartCoroutine(Click(Icon(Label("Warmth").parent, UiKit.More)));
            yield return StartCoroutine(Click(Button(Text.PresetsTab)));
            CheckTexts("own presets");
            yield return StartCoroutine(Shoot("use 5 own"));
            yield return StartCoroutine(Click(Button(Text.SaveChanges)));
            Check(Now.Normal(P.Warmth) == best[P.Warmth] + 2 && !Now.LookAdjusted, "changes are saved in it");
            UIComponent hero = Label(best.Name).parent;
            yield return StartCoroutine(Click(hero));
            Check(Now.Look == best.Name && !Now.LookAdjusted && Now[P.Warmth] == best[P.Warmth], "a click goes back to recommended");
            yield return StartCoroutine(Click(Button("My preset 1")));
            Check(Now.Look == "My preset 1" && Now[P.Warmth] == best[P.Warmth] + 2, "and to the own preset");
            yield return StartCoroutine(Click(Icon(Button("My preset 1").parent, UiKit.Close)));
            Check(!Now.HasLook(0) && Now[P.Warmth] == best[P.Warmth] + 2, "the cross empties the place and keeps the picture");
            yield return StartCoroutine(Click(hero));

            // Time, weather and speed
            UIComponent day = Label(Text.Time).parent;
            yield return StartCoroutine(Point(day, 0.25f, 0.8f));
            yield return StartCoroutine(Press(true));
            yield return StartCoroutine(Point(day, 0.75f, 0.8f));
            yield return StartCoroutine(Press(false));
            yield return StartCoroutine(Wait(0.3f));
            Check(Now.OwnTime && Mathf.Abs(Now[P.Time] - 18f) < 0.2f && Now[P.Time] == Params.Get(P.Time).Snap(Now[P.Time]), "the day can be dragged");
            yield return StartCoroutine(Click(Button("Fog")));
            yield return StartCoroutine(Click(Button("Balanced")));
            Check(Now.Quality == "Balanced" && !Now.LookAdjusted, "Balanced keeps the preset");
            yield return StartCoroutine(Click(Button("Light")));
            yield return StartCoroutine(Click(Button("60 fps")));
            Check(Now.Weather == "Fog" && Now.Quality == "Light" && Now.SmoothFps == 60 && !Now.LookAdjusted, "weather and speed are not part of the preset");
            _controller.GuardStatus = Text.BothLowered;
            yield return StartCoroutine(Wait(0.6f));
            yield return StartCoroutine(Shoot("use 6 choices"));
            yield return StartCoroutine(Click(Button(Text.FollowGame)));
            Check(!Now.OwnTime, "the time follows the game again");
            yield return StartCoroutine(Click(hero));
            Check(Now.Weather == "Fog" && Now.SmoothFps == 60, "recommended leaves them alone");

            yield return StartCoroutine(Point(Button(Text.Compare), 0.5f));
            yield return StartCoroutine(Press(true));
            Check(_controller.Comparing, "compare works while it is held");
            yield return StartCoroutine(Press(false));
            Check(!_controller.Comparing, "and stops when it is let go");

            // Places
            CheckSharp("a panel nobody has moved", Root);
            CheckSharp("the button that opens it", Button(Text.OpenButton));
            Vector3 was = Root.relativePosition;
            yield return StartCoroutine(Point(Label(Text.Name).parent, 0.3f));
            yield return StartCoroutine(Press(true));
            Input.mousePosition += new Vector3(-300, -5000, 0) * Screen.height / 1080f;
            Input.mousePosition = new Vector3(Input.mousePosition.x, 2, 0);
            yield return StartCoroutine(Wait(0.1f));
            CheckSharp("a panel on its way", Root);
            yield return StartCoroutine(Press(false));
            CheckSharp("a panel that has been moved", Root);
            Check(Now.HasPosition && Mathf.Abs(Now.PanelX - (was.x - 300)) < 2 && Mathf.Abs(Now.PanelY - (1080 - 704)) < 2, "the panel can be moved, but not out of the screen: " + Now.PanelX + ", " + Now.PanelY);
            _controller.Failed = true;
            _panel.Refresh();
            yield return StartCoroutine(Point(_view.transform, new Vector2(100, 100)));
            Check(Label(Text.Failed) != null, "a failure is told");
            yield return StartCoroutine(Shoot("use 7 failed"));
            _controller.Failed = false;
            yield return StartCoroutine(Click(Icon(Root, UiKit.Close)));
            Check(!Root.isVisible, "the cross closes the panel");
            UIButton opens = Button(Text.OpenButton);
            was = opens.relativePosition;
            yield return StartCoroutine(Point(opens, 0.5f));
            yield return StartCoroutine(Press(true));
            Input.mousePosition += new Vector3(-200, -40, 0) * Screen.height / 1080f;
            yield return StartCoroutine(Frames(2));
            yield return StartCoroutine(Press(false));
            Check(!Root.isVisible && Now.HasButtonPosition && Mathf.Abs(Now.ButtonX - (was.x - 200)) < 2 && Mathf.Abs(Now.ButtonY - (was.y + 40)) < 2, "the button can be moved without opening the panel: " + Now.ButtonX + ", " + Now.ButtonY);
            CheckSharp("a button that has been moved", opens);
        }

        /// <summary>Another ground for the whole city, then for parts of it.</summary>
        private IEnumerator PlayThemes()
        {
            yield return StartCoroutine(Click(Button(Text.ThemesTab)));
            yield return StartCoroutine(WaitForPictures());
            Check(ThemePictures.Found != null && ThemePictures.Found.Count > 12, "the themes on this PC are found");
            List<Theme> themes = ThemePictures.Found;
            string pages = string.Format(Text.PageOf, "{0}", (themes.Count + 2) / 12 + 1);
            int mixes = themes.FindAll(delegate(Theme t) { return t.Mixed; }).Count;
            string found = string.Format(mixes > 0 ? Text.ThemesAndMixes : Text.ThemesFound, themes.Count - mixes, mixes);
            Check(IsChosen(Text.RecommendedGround) && !IsChosen(Text.NaturalGround) && !IsChosen(Text.MapGround) && Button(found) != null && Label(string.Format(pages, 1)) != null, "it starts with the recommended ground: " + found);
            Check(Button(Text.RecommendedGround) != null, "and its name is in the field above");
            yield return StartCoroutine(Click(Label(Text.NaturalGround).parent));
            Check(Array.TrueForAll(Parts.All, delegate(Part p) { return Now.From(p) == Parts.Natural; }) && IsChosen(Text.NaturalGround) && !IsChosen(Text.RecommendedGround), "natural ground is there for the whole city");
            Theme first = themes[mixes], last = themes[themes.Count - 1];
            yield return StartCoroutine(Point(Card(first), 0.5f));
            // A long name is shortened there.
            Check(Help.StartsWith(first.Name.Substring(0, Math.Min(20, first.Name.Length))) && Help.Contains(Text.WholeCity), "pointing at a theme tells its name");
            yield return StartCoroutine(Click(Card(first)));
            Check(Array.TrueForAll(Parts.All, delegate(Part p) { return Now.From(p) == first.Key; }) && IsChosen(first.Name) && !IsChosen(Text.RecommendedGround) && !Now.LookAdjusted, "a click gives the whole city its ground");
            Check(FieldOf(first.Name) != null, "and its name to the field");

            // Only the water from another theme
            yield return StartCoroutine(Click(Button("Water")));
            yield return StartCoroutine(WaitForPictures());
            pages = string.Format(Text.PageOf, "{0}", (themes.Count + 1) / 12 + 1);
            Check(Label(Text.RecommendedGround) != null && Label(Text.NaturalGround) == null && Label(Text.MapGround) != null && IsChosen(first.Name), "there is no natural water to choose");
            yield return StartCoroutine(Shoot("use 9 water"));
            yield return StartCoroutine(Click(Icon(Root, UiKit.Next)));
            Check(Label(string.Format(pages, 2)) != null && Label(first.Name) == null, "the arrow turns the page");
            yield return StartCoroutine(Point(Card(themes[11]), 0.5f));
            Input.Wheel = 0.1f;
            yield return StartCoroutine(Frames(1));
            Input.Wheel = 0f;
            yield return StartCoroutine(Frames(2));
            Check(Label(string.Format(pages, 1)) != null, "and so does the wheel");
            for (int i = 0; i < 5; i++) if (Card(last) == null) yield return StartCoroutine(Click(Icon(Root, UiKit.Next)));
            yield return StartCoroutine(Click(Card(last)));
            Check(Now.From(Part.Water) == last.Key && Now.From(Part.Sand) == first.Key && IsChosen(last.Name), "one part can come from another theme");
            yield return StartCoroutine(Click(Button(Text.AllParts)));
            Check(Button(Text.PartsDiffer) != null && Button(Text.MixedGround) != null && !IsChosen(first.Name) && Dots() == 1, "a mix is told, and a dot marks what differs");
            yield return StartCoroutine(Point(Button("Water"), 0.5f));
            Check(Help.Contains(last.Name), "pointing at a part tells what it has");
            yield return StartCoroutine(WaitForPictures());
            yield return StartCoroutine(Shoot("use 10 mixed"));
            yield return StartCoroutine(Click(Icon(Root, UiKit.Undo)));
            Check(Now.From(Part.Water) == first.Key && Dots() == 0, "undo takes back the last choice");
            yield return StartCoroutine(Click(Button("Rock")));
            yield return StartCoroutine(Click(Button(Text.ResetPage)));
            Check(Now.From(Part.Rock) == Parts.Automatic && Now.From(Part.Grass) == first.Key && IsChosen(Text.RecommendedGround), "reset gives one part its first ground back");
            yield return StartCoroutine(Click(Button(Text.AllParts)));
            yield return StartCoroutine(Click(Button(Text.ResetPage)));
            Check(Array.TrueForAll(Parts.All, delegate(Part p) { return Now.From(p) == Parts.Automatic; }) && IsChosen(Text.RecommendedGround), "and on the first page all of them");

            // The player has unsubscribed from a theme that is in use.
            Now.Take(Part.Grass, "9999999/Gone_theme.crp");
            yield return StartCoroutine(Wait(0.7f));
            UIButton gone = Button(string.Format(Text.MissingTheme, "Gone theme"));
            Check(gone != null && IsChosen(Text.RecommendedGround), "a theme that is gone is told");
            yield return StartCoroutine(Click(gone));
            Check(_controller.Opened == "9999999" && Help == Text.GetThemeHelp, "and a click there leads to its page on the Workshop");
            Now.Take(Part.Grass, Parts.Automatic);
            yield return StartCoroutine(Wait(0.7f));
            _controller.Opened = null;
            Check(Button(found) != null, "until it is no longer chosen");
            yield return StartCoroutine(Click(Button(found)));
            Check(_controller.Opened == null, "then the line below the cards leads nowhere");
        }

        /// <summary>The lists that open from a field, with the mouse and with the keys.</summary>
        private IEnumerator PlayList()
        {
            Look best = Looks.Get(Looks.Default);
            _controller.Settings = Settings.Defaults();
            _panel.Refresh();
            // A short one, with three names and no line to search in.
            Open(Text.LutsTab);
            yield return StartCoroutine(Wait(0.3f));
            yield return StartCoroutine(Click(Button(Text.NoOtherLut)));
            Check(Line("Sunny") != null && Field == null && Marked() == null, "a click on the field opens a list of names");
            CheckTexts("a short list");
            CheckSharp("a short list", Line("Sunny").parent.parent);
            yield return StartCoroutine(Shoot("list 1 luts"));
            yield return StartCoroutine(Click(Line("Sunny")));
            Check(Now.Lut == "LUTSunny" && Line("Sunny") == null && Button("Sunny") != null, "a click on a name takes it and closes the list");
            yield return StartCoroutine(Click(Button("Sunny")));
            Check(Ticks() == 1 && Marked() == "Sunny", "the one in use has a tick");
            // The place beside the list, on a card that must not be chosen.
            yield return StartCoroutine(Click(Label("Nordic").parent, 0.05f));
            Check(Now.Lut == "LUTSunny" && Line("Sunny") == null, "a click beside the list only closes it");
            yield return StartCoroutine(Click(Icon(Root, UiKit.Undo)));
            Check(Now.Lut == best.Lut, "undo takes back what was chosen in a list");

            // A long one.
            Open(Text.ThemesTab);
            yield return StartCoroutine(WaitForPictures());
            List<Theme> themes = ThemePictures.Found;
            yield return StartCoroutine(Click(Button(Text.RecommendedGround)));
            Check(Field != null && Label(Text.SearchHint) != null && UIView.HasInputFocus(), "a long list has a line to search in, and the game leaves the keys to it");
            Check(Label(Text.MapThemes) != null && Line(Text.NaturalGround) != null && Marked() == Text.RecommendedGround, "it has headings, and begins where the one in use is");
            CheckTexts("a long list");
            CheckSharp("a long list", Line(Text.NaturalGround).parent.parent);
            CheckInside("a long list", Line(Text.NaturalGround).parent.parent);
            yield return StartCoroutine(Point(Line(Text.NaturalGround), 0.5f));
            Check(Help == Text.NaturalHelp && Marked() == Text.NaturalGround, "pointing at a name tells about it");
            yield return StartCoroutine(Shoot("list 2 grounds"));
            string top = TopLine();
            yield return StartCoroutine(Wheel(-0.1f));
            Check(TopLine() != top, "the wheel moves the list");
            yield return StartCoroutine(Wheel(0.1f));
            Check(TopLine() == top, "and back");

            // The keys
            yield return StartCoroutine(Key(KeyCode.PageDown));
            yield return StartCoroutine(Key(KeyCode.PageDown));
            yield return StartCoroutine(Key(KeyCode.PageDown));
            Check(Named(Marked(), themes[themes.Count - 1].Name), "page down goes to the end: " + Marked());
            yield return StartCoroutine(Shoot("list 3 end"));
            yield return StartCoroutine(Key(KeyCode.PageUp));
            yield return StartCoroutine(Key(KeyCode.PageUp));
            yield return StartCoroutine(Key(KeyCode.PageUp));
            yield return StartCoroutine(Key(KeyCode.UpArrow));
            Check(Marked() == Text.RecommendedGround, "and page up to the start");
            yield return StartCoroutine(Key(KeyCode.DownArrow));
            Check(Marked() == Text.NaturalGround && Help == Text.NaturalHelp, "the arrows go through the names, with their help");
            yield return StartCoroutine(Key(KeyCode.Return));
            Check(Now.From(Part.Grass) == Parts.Natural && Field == null && IsChosen(Text.NaturalGround), "Enter takes the marked one");

            // Searching
            Theme wanted = themes.FindAll(delegate(Theme t) { return !t.Mixed; })[6];
            string word = wanted.Name.Substring(0, Math.Min(6, wanted.Name.Length)).Trim();
            yield return StartCoroutine(Click(Button(Text.NaturalGround)));
            yield return StartCoroutine(TypeIn(word.ToUpperInvariant()));
            Check(Field.text == word.ToUpperInvariant() && Named(Marked(), wanted.Name) && Label(Text.SearchHint) == null && Label(Text.MapThemes) != null && Line(Text.NaturalGround) == null, "typing keeps the names with these letters: " + Marked());
            CheckTexts("a search");
            yield return StartCoroutine(Shoot("list 4 search"));
            yield return StartCoroutine(TypeIn("xqz"));
            Check(Label(Text.NothingFound) != null && Marked() == null, "a search without a result says so");
            yield return StartCoroutine(Key(KeyCode.Return));
            Check(Field != null, "then Enter does nothing");
            for (int i = 0; i < 3; i++) yield return StartCoroutine(Key(KeyCode.Backspace));
            Check(Named(Marked(), wanted.Name), "the names come back when the letters are taken away");
            // A click on a heading, which does nothing, but takes the keys away from the line.
            yield return StartCoroutine(Click(Label(Text.MapThemes)));
            Check(Field.hasFocus && Field.text == word.ToUpperInvariant() && Named(Marked(), wanted.Name), "a click inside the list keeps the search and the keys");
            yield return StartCoroutine(Key(KeyCode.Return));
            Check(Now.From(Part.Sand) == wanted.Key && Field == null && Card(wanted) != null && IsChosen(wanted.Name), "Enter takes the first of them, and its page of cards shows");
            yield return StartCoroutine(Click(FieldOf(wanted.Name)));
            yield return StartCoroutine(Key(KeyCode.Escape));
            Check(Field == null && Root.isVisible && Now.From(Part.Sand) == wanted.Key, "Esc closes only the list");
            yield return StartCoroutine(Click(FieldOf(wanted.Name)));
            Check(Field.text == "", "the next time the search is empty");
            yield return StartCoroutine(Point(_view.transform, new Vector2(100, 100)));
            yield return StartCoroutine(Press(true));
            yield return StartCoroutine(Press(false));
            Check(Field == null && !UIView.HasInputFocus(), "a click on the city closes the list and gives the keys back to the game");

            // More of them on the Workshop
            yield return StartCoroutine(Click(FieldOf(wanted.Name)));
            yield return StartCoroutine(Click(Button(string.Format(Text.FindMore, Text.ThemeMixes.ToLowerInvariant()))));
            Check(_controller.Opened == Controller.ThemeMixesThere && Field == null, "the list leads to more mixes on the Workshop");
            yield return StartCoroutine(Click(FieldOf(wanted.Name)));
            yield return StartCoroutine(Click(Button(string.Format(Text.FindMore, Text.MapThemes.ToLowerInvariant()))));
            Check(_controller.Opened == Controller.MapThemesThere, "and to more themes");

            // For one part of the ground
            yield return StartCoroutine(Click(Button("Rock")));
            yield return StartCoroutine(Click(FieldOf(wanted.Name)));
            yield return StartCoroutine(TypeIn(Text.MapGround));
            yield return StartCoroutine(Key(KeyCode.Return));
            Check(Now.From(Part.Rock) == Parts.Map && Now.From(Part.Sand) == wanted.Key, "a list can also be for one part");
            yield return StartCoroutine(Click(Button(Text.AllParts)));
        }

        /// <summary>Ore, oil, fertile land and what trees leave on the grass: each from a theme of its own, and the last two with sliders.</summary>
        private IEnumerator PlaySoil()
        {
            _controller.Settings = Settings.Defaults();
            Open(Params.Ground);
            _panel.Refresh();
            yield return StartCoroutine(Frames(2));
            Check(Label("Forest floor") == null && Label("Fertile land") == null && Button(Text.SoilThere) != null, "the sliders for the ground show the way to the colors in the grass");
            yield return StartCoroutine(Click(Button(Text.SoilThere)));
            yield return StartCoroutine(WaitForPictures());
            Check(Label("Forest floor") != null && Label("Forest floor warmth") != null && Label("Fertile land") == null && IsChosen(Text.RecommendedGround) && Label(Text.NaturalGround) != null && Dots() == 0, "a click there leads to the color under trees, with its sliders");
            CheckTexts("the color under trees");
            CheckSharp("the color under trees", Root);
            yield return StartCoroutine(Click(Slider("Forest floor color"), 0.9f));
            yield return StartCoroutine(WaitForPictures());
            Check(Now[P.ForestColor] > 60 && Now[P.FertileColor] == 0 && Dots() == 1 && !Now.LookAdjusted, "a slider changes only what trees leave, and a dot tells it: " + Now[P.ForestColor]);
            yield return StartCoroutine(Shoot("soil 1 slider"));

            // Two cards from the end of the list, so the pages of the few cards are in use too.
            List<Theme> themes = ThemePictures.Found;
            Theme some = themes[themes.Count - 1], other = themes[themes.Count - 2];
            for (int i = 0; i < 20 && Card(some) == null; i++) yield return StartCoroutine(Click(Icon(Root, UiKit.Next)));
            yield return StartCoroutine(Click(Card(some)));
            yield return StartCoroutine(WaitForPictures());
            Check(Now.From(Part.Forest) == some.Key && Now.From(Part.Fertile) == Parts.Automatic && Now.From(Part.Grass) == Parts.Automatic && IsChosen(some.Name) && Now[P.ForestColor] > 60, "its color can come from a theme while the grass stays, and the sliders too");
            yield return StartCoroutine(Shoot("soil 2 theme"));

            yield return StartCoroutine(Click(Button("Ore")));
            yield return StartCoroutine(WaitForPictures());
            Check(Label("Forest floor") == null && Label(Text.RecommendedGround) == null && Label(Text.NaturalGround) == null && Label("Ore size") != null && IsChosen(Text.MapGround), "ore has a slider for its size, and the mod has no ore of its own to choose");
            for (int i = 0; i < 20 && Card(some) == null; i++) yield return StartCoroutine(Click(Icon(Root, UiKit.Next)));
            yield return StartCoroutine(Click(Card(some)));
            yield return StartCoroutine(Click(Button("Oil")));
            for (int i = 0; i < 20 && Card(other) == null; i++) yield return StartCoroutine(Click(Icon(Root, UiKit.Next)));
            yield return StartCoroutine(Click(Card(other)));
            yield return StartCoroutine(WaitForPictures());
            Check(Now.From(Part.Ore) == some.Key && Now.From(Part.Oil) == other.Key && Now.From(Part.Earth) == Parts.Automatic && Now.From(Part.Sand) == Parts.Automatic && Dots() == 3, "ore and oil can come from two themes while earth and sand stay");
            yield return StartCoroutine(Shoot("soil 3 oil"));

            // A mix keeps all of it.
            yield return StartCoroutine(Click(Button(Text.AllParts)));
            Check(Button(Text.MixedGround) != null && Button(Text.PartsDiffer) != null, "the first page tells that it is a mix");
            yield return StartCoroutine(Click(Button(Text.SaveMix)));
            yield return StartCoroutine(TypeIn("Woods"));
            yield return StartCoroutine(Key(KeyCode.Return));
            float brown = Now[P.ForestColor];
            Check(IsChosen("Woods"), "it can be saved");
            yield return StartCoroutine(Click(Button("Forest")));
            yield return StartCoroutine(Click(Icon(Label("Forest floor").parent, UiKit.More)));
            yield return StartCoroutine(Click(Button(Text.AllParts)));
            Check(Now[P.Forest] > 100 && !IsChosen("Woods"), "with another strength it is no longer that mix");
            yield return StartCoroutine(Click(Button("Forest")));
            yield return StartCoroutine(Click(Button(Text.ResetPage)));
            Check(Now[P.Forest] == 100 && Now[P.ForestColor] == 0 && Now.From(Part.Forest) == Parts.Automatic && Now.From(Part.Ore) == some.Key, "reset puts back the choice and the sliders of this part only");
            yield return StartCoroutine(Click(Button(Text.AllParts)));
            yield return StartCoroutine(Click(Button(Text.ResetPage)));
            Check(Now.From(Part.Ore) == Parts.Automatic && Now.From(Part.Oil) == Parts.Automatic && Dots() == 0 && IsChosen(Text.RecommendedGround), "and on the first page all of them");
            yield return StartCoroutine(Click(Label("Woods").parent));
            Check(Now[P.ForestColor] == brown && Now[P.Forest] == 100 && Now.From(Part.Forest) == some.Key && Now.From(Part.Oil) == other.Key && IsChosen("Woods"), "the mix brings its colors back");
        }

        /// <summary>How large the texture of a part is, below the cards to choose it from.</summary>
        private IEnumerator PlaySizes()
        {
            _controller.Settings = Settings.Defaults();
            Open(Text.ThemesTab);
            _panel.Refresh();
            yield return StartCoroutine(Click(Button(Text.AllParts)));
            Check(Label("Grass size") == null, "all parts together have no size");
            yield return StartCoroutine(Click(Button("Gravel")));
            yield return StartCoroutine(WaitForPictures());
            Check(Label("Gravel size") != null && Label("Earth size") == null && Dots() == 0, "gravel has a slider for its size");
            CheckTexts("the size of gravel");
            CheckSharp("the size of gravel", Root);
            yield return StartCoroutine(Shoot("size 1 usual"));
            yield return StartCoroutine(Click(Slider("Gravel size"), 0.9f));
            yield return StartCoroutine(WaitForPictures());
            Check(Now[P.GravelSize] > 300 && Now[P.EarthSize] == 100 && Dots() == 1 && !Now.LookAdjusted, "it changes only the gravel, and a dot tells it: " + Now[P.GravelSize]);
            yield return StartCoroutine(Shoot("size 2 large"));
            yield return StartCoroutine(Click(Button("Roads")));
            yield return StartCoroutine(WaitForPictures());
            Check(Label("Gravel size") == null, "roads have no size");
            yield return StartCoroutine(Click(Button("Gravel")));
            yield return StartCoroutine(Click(Button(Text.ResetPage)));
            Check(Now[P.GravelSize] == 100 && Dots() == 0, "reset puts the size back");
        }

        /// <summary>Mixes the player saves under a name, and finished ones from the Workshop.</summary>
        private IEnumerator PlayMixes()
        {
            _controller.Settings = Settings.Defaults();
            Open(Text.ThemesTab);
            _panel.Refresh();
            yield return StartCoroutine(WaitForPictures());
            List<Theme> themes = ThemePictures.Found.FindAll(delegate(Theme t) { return !t.Mixed; });
            Now.Take(Part.Grass, themes[1].Key);
            Now.Take(Part.Rock, themes[2].Key);
            _panel.Refresh();
            Check(Button(Text.MixedGround) != null, "a mix without a name");
            yield return StartCoroutine(Click(Button(Text.SaveMix)));
            Check(Field != null && Field.text == string.Format(Text.NewMix, 1) && Button(Text.Save) != null && Button(Text.SaveMix) == null, "a name is offered for a new mix");
            CheckTexts("a name for a mix");
            CheckSharp("a name for a mix", Field.parent);
            yield return StartCoroutine(Shoot("mix 1 name"));
            // Everything is marked, so the first letter takes its place.
            yield return StartCoroutine(TypeIn("Green valley "));
            Check(Field.text == "Green valley ", "typing replaces it: " + Field.text);
            // The player clicks at something else, and the line loses the keys but not the name.
            yield return StartCoroutine(Click(Label(Text.Name).parent));
            Check(Field != null && Field.text == "Green valley ", "a click somewhere else keeps what was typed");
            yield return StartCoroutine(Click(Button(Text.Save)));
            Check(Now.Mixes.Length == 1 && Now.Mixes[0].Name == "Green valley" && Now.Mixes[0].From(Part.Grass) == themes[1].Key && Now.Mixes[0].From(Part.Earth) == Parts.Recommended, "the mix is saved with what every part has now");
            Check(Field == null && FieldOf("Green valley") != null && IsChosen("Green valley") && Button(Text.PartsDiffer) != null, "it has a card and is the one in use");
            yield return StartCoroutine(WaitForPictures());
            CheckTexts("an own mix");
            yield return StartCoroutine(Shoot("mix 2 saved"));

            // Another ground and back
            yield return StartCoroutine(Click(Label(Text.MapGround).parent));
            Check(Now.From(Part.Grass) == Parts.Map && !IsChosen("Green valley"), "another ground");
            yield return StartCoroutine(Point(Label("Green valley").parent, 0.5f));
            Check(Help == string.Format(Text.UseMyMix, "Green valley"), "the card tells whose mix it is");
            yield return StartCoroutine(Click(Label("Green valley").parent));
            Check(Now.From(Part.Grass) == themes[1].Key && Now.From(Part.Rock) == themes[2].Key && IsChosen("Green valley"), "a click brings the mix back");

            // Changing and saving under the same name
            Now.Take(Part.Sand, themes[3].Key);
            _panel.Refresh();
            Check(!IsChosen("Green valley") && Button(Text.MixedGround) != null, "a changed mix is no longer that mix");
            yield return StartCoroutine(Click(Button(Text.SaveMix)));
            Check(Field.text == "Green valley" && Button(Text.Replace) != null, "its name is offered again");
            yield return StartCoroutine(Key(KeyCode.Return));
            Check(Now.Mixes.Length == 1 && Now.Mixes[0].From(Part.Sand) == themes[3].Key && IsChosen("Green valley"), "Enter saves the changes");
            yield return StartCoroutine(Click(Button(Text.SaveMix)));
            yield return StartCoroutine(TypeIn("Second"));
            yield return StartCoroutine(Key(KeyCode.Escape));
            Check(Now.Mixes.Length == 1 && Field == null && Root.isVisible && Button(Text.SaveMix) != null, "Esc cancels and leaves the panel open");
            yield return StartCoroutine(Click(Button(Text.SaveMix)));
            for (int i = 0; i < 2; i++) yield return StartCoroutine(Key(KeyCode.Backspace));
            Check(Field.text == "" && !Button(Text.Save).isEnabled, "a mix needs a name");
            yield return StartCoroutine(Key(KeyCode.Return));
            Check(Now.Mixes.Length == 1, "without one Enter saves nothing");
            yield return StartCoroutine(TypeIn("A second mix with a name that is much too long"));
            yield return StartCoroutine(Key(KeyCode.Return));
            CheckTexts("a mix with a long name");
            Check(Now.Mixes.Length == 2, "two mixes");

            // Deleting in the list
            yield return StartCoroutine(Click(FieldOf(Now.Mixes[0].Name)));
            Check(Label(Text.MyMixes) != null && Line("Green valley") != null, "own mixes have their own place in the list");
            CheckTexts("a list with own mixes");
            yield return StartCoroutine(Shoot("mix 3 list"));
            yield return StartCoroutine(Click(CrossBeside(Line("Green valley"))));
            Check(Now.Mixes.Length == 1 && Now.Mixes[0].Name != "Green valley" && Line("Green valley") == null && Field != null, "the cross beside a mix deletes it and leaves the list open");
            yield return StartCoroutine(Key(KeyCode.Escape));
            yield return StartCoroutine(Click(Icon(Root, UiKit.Undo)));
            Check(Now.Mixes.Length == 2 && Label("Green valley") != null, "undo brings it back");

            // Finished ones. The test has made two of them, and real folders can have others.
            Theme full = ThemePictures.Found.Find(delegate(Theme t) { return t.Mixed && t.Missing.Count == 0; }), lacks = ThemePictures.Found.Find(delegate(Theme t) { return t.Mixed && t.Missing.Count > 0; });
            if (File.ReadAllText("workshop.txt").Trim().Length > 0) yield break;
            Check(full != null && lacks != null, "finished mixes are found");
            yield return StartCoroutine(Point(Card(full), 0.5f));
            Check(Help.StartsWith(full.Name) && Help.Contains(full.Lut), "pointing at one tells the LUT it was made for: " + Help);
            yield return StartCoroutine(Click(Card(full)));
            yield return StartCoroutine(WaitForPictures());
            Check(Array.TrueForAll(Parts.All, delegate(Part p) { return Now.From(p) == full.Key; }) && IsChosen(full.Name) && !Button(Text.SaveMix).text.Equals(""), "a click uses it for the whole city");
            yield return StartCoroutine(Point(Card(lacks), 0.5f));
            Check(Help == string.Format(Text.MixLacks, lacks.Name, "Gone Coast"), "one that lacks a theme says which: " + Help);
            yield return StartCoroutine(Click(Card(lacks)));
            yield return StartCoroutine(Wait(0.7f));
            UIButton note = Button(string.Format(Text.MissingInMix, 1));
            Check(note != null, "and so does the line below the cards");
            CheckTexts("a mix that lacks a theme");
            yield return StartCoroutine(WaitForPictures());
            yield return StartCoroutine(Shoot("mix 4 lacks"));
            yield return StartCoroutine(Click(note));
            Check(_controller.Opened == "2000000002" && Help == Text.GetMixHelp, "a click there leads to the mix on the Workshop");

            // The player subscribes to what is missing, and the panel stays open.
            int before = ThemePictures.Found.Count, page = 0;
            MakeTheme(Path.Combine(_workshop, "3000000003/Coast.crp"), "3000000003", "Gone_Coast", 5);
            for (; page < 100 && ThemePictures.Found.Count == before; page++) yield return StartCoroutine(Wait(0.1f));
            Theme now = ThemePictures.Found.Find(delegate(Theme t) { return t.Key == lacks.Key; });
            yield return StartCoroutine(Wait(0.7f));
            Check(ThemePictures.Found.Count == before + 1 && now != null && now.Missing.Count == 0 && Button(string.Format(Text.MissingInMix, 1)) == null, "a theme the player has just subscribed to is there after " + page / 10f + " s, and the mix is complete");
            Directory.Delete(Path.Combine(_workshop, "3000000003"), true);
            _controller.Settings = Settings.Defaults();
            _panel.Refresh();
        }

        /// <summary>Pictures of skies: cards, lists, day and night, sliders and files that are gone.</summary>
        private IEnumerator PlaySkies()
        {
            Open(Text.SkiesTab);
            yield return StartCoroutine(WaitForPictures());
            List<SkyFile> found = SkyCards.Found;
            int clouds = found.FindAll(delegate(SkyFile f) { return f.Clouds; }).Count;
            string note = string.Format(Text.SkiesFound, found.Count - clouds, clouds);
            Check(found.Count > 9 && Button(note) != null, "the skies on this PC are found: " + note);
            Check(IsChosen(Text.LivingSky) && FieldOf(Text.LivingSky) != null && Label(Text.LivingHint) != null && Label(Params.Get(P.SkyTurn).Name) == null, "it starts with the living sky, and without sliders for a picture");
            SkyFile first = found.Find(delegate(SkyFile f) { return !f.Night; });
            yield return StartCoroutine(Click(SkyCard(first)));
            Check(Now.Sky == first.Key && Now.NightSky == "" && SkyDots() == 1 && Label(Text.LivingHint) == null && Label(Params.Get(P.SkyTurn).Name) != null, "a click on a picture puts it behind the city, and the sliders for it appear");
            for (int i = 0; i < 200 && _controller.Skies.Busy; i++) yield return StartCoroutine(Frames(1));
            Check(_controller.Skies.Problem(false) == null && _controller.Skies.Covered == 1f, "the picture is read");
            yield return StartCoroutine(Wait(0.7f));
            CheckTexts("a picture of a sky");
            CheckSharp("the page of skies", Root);
            yield return StartCoroutine(Shoot("sky 1 day"));
            yield return StartCoroutine(Click(Button(Params.Get(P.FollowSun).Name)));
            Check(Now[P.FollowSun] == 0f && !Now.LookAdjusted, "the box for the sun can be cleared, and the preset stays the same");
            yield return StartCoroutine(Click(Button(Params.Get(P.Daylight).Name)));
            Check(Now[P.Daylight] == 0f && Now[P.FollowSun] == 0f && Now[P.MovingClouds] == 0f, "the box beside it changes only the colors");
            yield return StartCoroutine(Click(Icon(Label(Params.Get(P.SkyTurn).Name).parent, UiKit.More)));
            Check(Now[P.SkyTurn] == 1f, "the picture can be turned");

            // The night
            yield return StartCoroutine(Click(Button(Text.AtNight)));
            Check(FieldOf(Text.SameSky) != null && Label(Text.LivingSky) != null && IsChosen(Text.SameSky), "at night it is the same as by day");
            SkyFile night = found.Find(delegate(SkyFile f) { return f.Night; });
            Check(night == null || SkyCard(night) != null, "pictures of the night come first there");
            yield return StartCoroutine(Click(Label(Text.LivingSky).parent));
            Check(Now.NightSky == Skies.Living && Now.Sky == first.Key && SkyDots() == 2, "the living sky can be kept for the night");
            yield return StartCoroutine(WaitForPictures());
            CheckTexts("skies at night");
            yield return StartCoroutine(Shoot("sky 2 night"));

            // The list
            yield return StartCoroutine(Click(Button(Text.ByDay)));
            yield return StartCoroutine(Click(FieldOf(first.Name)));
            Check(Label(Text.SkyPhotos) != null && Named(Marked(), first.Name), "the list begins with the one in use");
            CheckTexts("a list of skies");
            CheckInside("a list of skies", Line(first.Name).parent.parent);
            yield return StartCoroutine(Shoot("sky 3 list"));
            SkyFile cloud = found.Find(delegate(SkyFile f) { return f.Clouds; });
            if (cloud != null)
            {
                yield return StartCoroutine(TypeIn(cloud.Name));
                yield return StartCoroutine(Key(KeyCode.Return));
                Check(Now.Sky == cloud.Key && SkyCard(cloud) != null, "a name can be typed, and the page with its card shows");
            }
            yield return StartCoroutine(Click(Button(Text.ByDay)));
            yield return StartCoroutine(Click(FieldOf(cloud == null ? first.Name : cloud.Name)));
            yield return StartCoroutine(Click(Button(string.Format(Text.FindMore, Text.Clouds.ToLowerInvariant()))));
            Check(_controller.Opened == Controller.CloudsThere, "the list leads to more clouds on the Workshop");
            yield return StartCoroutine(Click(Button(Text.ResetPage)));
            Check(Now.Sky == "" && Now.NightSky == "" && Now[P.SkyTurn] == 0f && Now[P.Daylight] == 1f && Now[P.FollowSun] == 1f && SkyDots() == 0, "reset brings the living sky back");
            yield return StartCoroutine(Click(Icon(Root, UiKit.Undo)));
            Check(Now.Sky != "" && Now[P.SkyTurn] == 1f, "undo takes that back");

            // The pack is gone.
            _controller.Change(delegate(Settings x) { x.Sky = "7777777/evening_glow"; });
            yield return StartCoroutine(Wait(1.2f));
            UIButton gone = Button(string.Format(Text.MissingTheme, "evening glow")) ?? Button(string.Format(Text.MissingTheme, "evening_glow"));
            Check(gone != null, "a sky whose pack is gone is told");
            yield return StartCoroutine(Shoot("sky 4 gone"));
            yield return StartCoroutine(Click(gone));
            Check(_controller.Opened == "7777777" && Help == Text.GetSkyHelp, "and a click leads to its page on the Workshop");
            if (File.ReadAllText("workshop.txt").Trim().Length == 0)
            {
                int before = SkyCards.Found.Count, waited = 0;
                MakeSkyPack(Path.Combine(_workshop, "7777777"), "evening_glow", "Evening glow", new Color(0.9f, 0.5f, 0.3f), new Color(0.3f, 0.3f, 0.5f), false);
                for (; waited < 100 && SkyCards.Found.Count == before; waited++) yield return StartCoroutine(Wait(0.1f));
                yield return StartCoroutine(Wait(1.5f));
                Check(SkyCards.Found.Count == before + 1 && _controller.Skies.Problem(false) == null && _controller.Skies.Covered == 1f, "it is back " + waited / 10f + " s after the player has subscribed to it again");
                Directory.Delete(Path.Combine(_workshop, "7777777"), true);
            }
            _controller.Settings = Settings.Defaults();
            _panel.Refresh();
        }

        // The keys go to what has the focus, as in the game.

        private static readonly Type[] KeyParts = { typeof(UIComponent), typeof(KeyCode), typeof(char), typeof(bool), typeof(bool), typeof(bool) };

        private static void Send(string how, KeyCode key, char letter)
        {
            UIComponent c = UIView.activeComponent;
            if (c == null) return;
            const BindingFlags all = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            object e = typeof(UIKeyEventParameter).GetConstructor(all, null, KeyParts, null).Invoke(new object[] { c, key, letter, false, false, false });
            c.GetType().GetMethod(how, all).Invoke(c, new object[] { e });
        }

        private IEnumerator Key(KeyCode key) { Send("OnKeyDown", key, '\0'); return Frames(1); }

        private IEnumerator TypeIn(string text)
        {
            foreach (char letter in text) { Send("OnKeyPress", KeyCode.None, letter); yield return StartCoroutine(Frames(1)); }
        }

        private IEnumerator Wheel(float by)
        {
            Input.Wheel = by;
            yield return StartCoroutine(Frames(1));
            Input.Wheel = 0f;
            yield return StartCoroutine(Frames(2));
        }

        // Parts of the lists

        /// <summary>The line to type in that shows, or null.</summary>
        private UITextField Field { get { foreach (UITextField t in All<UITextField>()) return t; return null; } }

        private static bool Named(string shown, string name) { return shown != null && (shown == name || shown.EndsWith("...") && name.StartsWith(shown.Substring(0, shown.Length - 3).TrimEnd())); }

        /// <summary>The names in the open list. They have a tick, which can be hidden, and stand below each other.</summary>
        private List<UIButton> Lines()
        {
            List<UIButton> all = new List<UIButton>();
            foreach (UIButton b in All<UIButton>())
                foreach (UISlicedSprite s in b.GetComponentsInChildren<UISlicedSprite>()) if (s.spriteName == UiKit.Tick && b.textPadding.left > 20f * Screen.height / 1080f && b.text.Length > 0 && !all.Contains(b)) all.Add(b);
            all.Sort(delegate(UIButton a, UIButton b) { return a.relativePosition.y.CompareTo(b.relativePosition.y); });
            return all;
        }

        private UIButton Line(string name) { return Lines().Find(delegate(UIButton b) { return Named(b.text, name); }); }
        private string TopLine() { List<UIButton> all = Lines(); return all.Count == 0 ? null : all[0].text; }
        private string Marked() { UIButton b = Lines().Find(delegate(UIButton x) { return x.normalBgSprite == UiKit.Box; }); return b == null ? null : b.text; }

        /// <summary>The field above the cards with this name, which can be shortened there.</summary>
        private UIButton FieldOf(string name)
        {
            foreach (UIButton b in All<UIButton>())
                if (Named(b.text, name)) foreach (UISlicedSprite s in b.GetComponentsInChildren<UISlicedSprite>()) if (s.spriteName == UiKit.Down) return b;
            return null;
        }

        private UIButton CrossBeside(UIButton line)
        {
            foreach (UIButton b in All<UIButton>()) if (b.normalFgSprite == UiKit.Close && b.parent == line.parent && Mathf.Abs(b.relativePosition.y - line.relativePosition.y) < 2f) return b;
            return null;
        }

        private UIComponent SkyCard(SkyFile f) { return Card(new Theme { Name = f.Name }); }

        private int SkyDots()
        {
            int n = 0;
            foreach (UISlicedSprite s in All<UISlicedSprite>()) if (s.spriteName == UiKit.Dot && s.parent == Button(Text.ByDay).parent) n++;
            return n;
        }

        private void Open(string page) { _panel.ShowForTest(Array.IndexOf(Panel.PagesForTest(), page)); }

        /// <summary>The pictures of ground come one after another.</summary>
        private IEnumerator WaitForPictures()
        {
            float began = Time.realtimeSinceStartup;
            // The player's own packs can hold pictures of 8192 pixels, and each has to be made small once.
            while (!_panel.Complete && Time.realtimeSinceStartup < began + 60f) yield return StartCoroutine(Frames(1));
            began = Time.realtimeSinceStartup - began;
            if (began > 10f) Debug.Log("The pictures of a page took " + began.ToString("0.0") + " s");
            Check(_panel.Complete, "all pictures of the page arrive");
            yield return StartCoroutine(Frames(1));
        }

        private string Help { get { return new List<UILabel>(All<UILabel>()).Find(delegate(UILabel l) { return l.wordWrap; }).text; } }

        /// <summary>The card of a theme, whose name can be shortened.</summary>
        private UIComponent Card(Theme t)
        {
            foreach (UILabel l in All<UILabel>()) if (l.text.Length > 0 && (l.text == t.Name || l.text.EndsWith("...") && t.Name.StartsWith(l.text.Substring(0, l.text.Length - 3)))) return l.parent;
            return null;
        }

        private bool IsChosen(string name)
        {
            UIComponent card = Card(new Theme { Name = name });
            return card != null && new List<UISlicedSprite>(card.GetComponentsInChildren<UISlicedSprite>()).Exists(delegate(UISlicedSprite s) { return s.spriteName == UiKit.Thick; });
        }

        /// <summary>How many words in the row at the top have a dot.</summary>
        private int Dots()
        {
            int n = 0;
            foreach (UISlicedSprite s in All<UISlicedSprite>()) if (s.spriteName == UiKit.Dot && s.parent == Button("Water").parent) n++;
            return n;
        }

        /// <summary>How many boxes are ticked.</summary>
        private int Ticks() { return new List<UISlicedSprite>(All<UISlicedSprite>()).FindAll(delegate(UISlicedSprite s) { return s.spriteName == UiKit.Tick; }).Count; }

        // Finding things

        private UIPanel Root { get { return GameObject.Find(Panel.RootNames[1]).GetComponent<UIPanel>(); } }

        private IEnumerable<T> All<T>() where T : UIComponent
        {
            foreach (T c in _view.GetComponentsInChildren<T>()) if (c.isVisible) yield return c;
        }

        private UIButton Button(string text) { foreach (UIButton b in All<UIButton>()) if (b.text == text) return b; return null; }
        private UILabel Label(string text) { foreach (UILabel l in All<UILabel>()) if (l.text == text) return l; return null; }
        private UISlider Slider(string name) { return Label(name).parent.GetComponentInChildren<UISlider>(); }

        private bool Shows(UIComponent row, string text) { return new List<UILabel>(All<UILabel>()).Exists(delegate(UILabel l) { return l.text == text && l.transform.IsChildOf(row.transform); }); }

        private UIButton Icon(UIComponent inside, string icon)
        {
            foreach (UIButton b in All<UIButton>()) if (b.normalFgSprite == icon && b.transform.IsChildOf(inside.transform)) return b;
            return null;
        }

        private static float Seen(UIComponent c) { float o = 1f; for (; c != null; c = c.parent) o *= c.opacity; return o; }

        // Moving the mouse. The game reads it once in each frame.

        private IEnumerator Point(UIComponent c, float across) { return Point(c, across, 0.5f); }

        private IEnumerator Point(UIComponent c, float across, float down)
        {
            Check(c != null, "the test finds what it points at");
            Vector3[] corners = c.GetCorners();
            return Point(corners[0] + (corners[1] - corners[0]) * across + (corners[3] - corners[0]) * down);
        }

        private IEnumerator Point(Transform view, Vector2 at) { Input.mousePosition = at; return Frames(2); }

        private IEnumerator Point(Vector3 world) { Input.mousePosition = _camera.WorldToScreenPoint(world); return Frames(2); }

        private IEnumerator Press(bool down) { Input.Down = down; return Frames(2); }

        private IEnumerator Click(UIComponent c) { return Click(c, 0.5f); }

        private IEnumerator Click(UIComponent c, float across)
        {
            yield return StartCoroutine(Point(c, across));
            yield return StartCoroutine(Press(true));
            yield return StartCoroutine(Press(false));
        }

        private IEnumerator Frames(int n) { for (int i = 0; i < n; i++) { yield return null; Tick(); } }

        private void Tick() { _panel.Tick(); _controller.EveryFrame(); }

        private IEnumerator Wait(float seconds)
        {
            for (float until = Time.realtimeSinceStartup + seconds; Time.realtimeSinceStartup < until;) { yield return null; Tick(); }
        }

        private IEnumerator Open(int tall)
        {
            GameObject host = new GameObject("UIView");
            host.SetActive(false);
            _camera = host.AddComponent<Camera>();
            _camera.orthographic = true;
            _camera.orthographicSize = 1f;
            _camera.nearClipPlane = -10f;
            Aim(tall);
            host.AddComponent<MeshFilter>();
            host.AddComponent<MeshRenderer>();
            _view = host.AddComponent<UIView>();
            _view.uiCamera = _camera;
            // As in the game: the interface is 1080 high on every screen and grows with it.
            _view.preserveSizes = false;
            _view.fixedHeight = 1080;
            _view.fixedWidth = 1920;
            _view.defaultFont = MakeFont("OpenSans-Semibold", "OpenSansSemibold");
            MakeFont("OpenSans-Regular", "OpenSans");
            UITextureAtlas atlas = ScriptableObject.CreateInstance<UITextureAtlas>();
            atlas.material = new Material(Shader.Find("UI/Default UI Shader"));
            atlas.material.mainTexture = Texture2D.whiteTexture;
            _view.defaultAtlas = atlas;
            host.AddComponent<TestMouse>();
            UIInput input = host.AddComponent<UIInput>();
            input.view = _view;
            input.uiCamera = _camera;
            host.SetActive(true);
            yield return null;
            yield return null;
            UITextureSprite city = _view.AddUIComponent(typeof(UITextureSprite)) as UITextureSprite;
            city.texture = Luts.Read("city.jpg");
            city.size = new Vector2(1920, 1080);
            city.relativePosition = Vector3.zero;
            foreach (Shader s in AssetBundle.LoadFromFile(Path.GetFullPath("cs1_visuals")).LoadAllAssets<Shader>()) _shaders[s.name.Substring(s.name.LastIndexOf('/') + 1)] = s;
            _workshop = File.ReadAllText("workshop.txt").Trim();
            if (_workshop.Length == 0)
            {
                _workshop = Path.GetFullPath("Workshop");
                // Themes that an older test made can have the same names.
                if (Directory.Exists(_workshop)) Directory.Delete(_workshop, true);
                MakeThemes(_workshop);
                MakeSkies(_workshop);
            }
            if (Directory.Exists("SkyCards")) Directory.Delete("SkyCards", true);
            _controller = new Controller { Ground = MakeGround(), SkyFolder = Path.GetFullPath("Skies"), SkyCardFolder = Path.GetFullPath("SkyCards"), SkyPacks = new string[] { _workshop } };
            _controller.Skies = Skies.Create(_shaders["Sky"], _controller.SkyPacks, _controller.SkyFolder, Mod.Log);
            _panel = new Panel(_controller);
            _controller.Panel = _panel;
            yield return null;
        }

        /// <summary>The real ground with our own shaders, on a map with plain colors, and a folder with themes.</summary>
        private Ground MakeGround()
        {
            string[] places = { "_TerrainGrassDiffuse", "_TerrainRuinedDiffuse", "_TerrainGravelDiffuse", "_TerrainPavementDiffuse", "_RoadUpwardDiffuse", "_TerrainCliffDiffuse", "_TerrainSandDiffuse", "_WaterNormal" };
            Color32[] colors = { new Color32(50, 75, 25, 128), new Color32(120, 100, 75, 128), new Color32(130, 125, 115, 128), new Color32(140, 140, 135, 128), new Color32(110, 110, 110, 128),
                new Color32(110, 100, 90, 128), new Color32(170, 155, 120, 128), new Color32(255, 128, 128, 128) };
            for (int i = 0; i < places.Length; i++)
            {
                Texture2D t = new Texture2D(64, 64, TextureFormat.ARGB32, true, places[i] == "_WaterNormal");
                Color32[] pixels = new Color32[64 * 64];
                for (int k = 0; k < pixels.Length; k++)
                {
                    float shade = 0.8f + 0.4f * Mathf.PerlinNoise(k % 64 / 5f, k / 64 / 5f);
                    pixels[k] = i == places.Length - 1 ? colors[i] : new Color32((byte)(colors[i].r * shade), (byte)(colors[i].g * shade), (byte)(colors[i].b * shade), (byte)(128 * shade));
                }
                t.SetPixels32(pixels);
                t.Apply();
                Shader.SetGlobalTexture(places[i], t);
            }
            Shader.SetGlobalVector("_TerrainTextureTiling1", new Vector4(0.06f, 0.05f, 0.05f, 0.02f));
            Shader.SetGlobalVector("_TerrainTextureTiling2", new Vector4(0.05f, 0.06f, 0.05f, 0.05f));
            Shader.SetGlobalVector("_WaterColorClean", new Vector4(0.02f, 0.06f, 0.07f, 1f));
            return new Ground(_shaders["Ground"], Path.GetFullPath("../../assets/Ground/Ground.txt"), new ThemeFolders { Workshop = _workshop }, true, 12000, Mod.Log);
        }

        /// <summary>Map themes of one color each, enough to fill more than one page.</summary>
        private static void MakeThemes(string folder)
        {
            string[] names = { "Alpine", "Bay", "Cliffside", "Desert", "Evergreen", "Fjord", "Grassland", "Heath", "Island", "Jungle", "Karst", "Lakes", "Moor", "A map theme with a name that never seems to end" };
            for (int i = 0; i < names.Length; i++)
            {
                string file = Path.Combine(folder, (1000000100 + i) + "/" + names[i] + ".crp");
                if (!File.Exists(file)) MakeTheme(file, (1000000100 + i).ToString(), names[i], i);
            }
            // Two mixes as Theme Mixer writes them. The second one also needs a theme that is not there.
            WriteMix(Path.Combine(folder, "2000000001"), "Autumn coast", "Clear day", "1000000102.Cliffside", "1000000101.Bay", "1000000104.Evergreen");
            WriteMix(Path.Combine(folder, "2000000002"), "Bay of wind", null, "1000000103.Desert", "3000000003.Gone_Coast", "1000000105.Fjord");
        }

        private static void MakeTheme(string file, string item, string name, int i)
        {
            TestPackage t = new TestPackage { Package = item }.Word("name", name.Replace('_', ' ')).Number("grassTiling", 0.02f).Numbers("waterClean", 0.05f + 0.02f * i, 0.3f, 0.35f, 1f);
            t.Texture("grassDiffuseAsset", 2048, 2048, false, false, 0, 40 + 9 * i, 90, 30, 0).Texture("ruinedDiffuseAsset", 256, 256, false, false, 0, 130, 105 - 3 * i, 70, 0);
            t.Texture("gravelDiffuseAsset", 256, 256, false, false, 0, 140, 135, 120, 0).Texture("pavementDiffuseAsset", 256, 256, false, false, 0, 120 + 5 * i, 140, 140, 0);
            t.Texture("upwardRoadDiffuse", 256, 256, false, false, 0, 90 + 5 * i, 100, 105, 0).Texture("cliffDiffuseAsset", 256, 256, false, false, 0, 110, 90 + 4 * i, 90, 0);
            t.Texture("sandDiffuseAsset", 256, 256, false, false, 0, 180, 170, 100 + 5 * i, 0).Texture("waterNormalAsset", 256, 256, true, true, 0, 255, 128, 128, 128);
            t.Save(file, name, true);
        }

        private static void WriteMix(string folder, string name, string lut, string grass, string sand, string rest)
        {
            Directory.CreateDirectory(folder);
            string all = "";
            foreach (string[] part in new string[][] { new string[] { "GrassDiffuseTexture", grass }, new string[] { "SandDiffuseTexture", sand }, new string[] { "RuinedDiffuseTexture", rest }, new string[] { "PavementDiffuseTexture", rest }, new string[] { "CliffDiffuseTexture", rest } })
                all += "<" + part[0] + "><ThemeID>" + part[1] + "</ThemeID><Name>" + part[0] + "</Name></" + part[0] + ">";
            File.WriteAllText(Path.Combine(folder, "ThemeMix.xml"), "<?xml version=\"1.0\" encoding=\"utf-8\"?><ThemeMix><ID>" + name + "_1</ID><Name>" + name + "</Name>" + (lut == null ? "" : "<Lut>" + lut + "</Lut>") + "<Terrain>" + all + "</Terrain>"
                + "<Structures><UpwardRoadDiffuse><ThemeID>" + rest + "</ThemeID></UpwardRoadDiffuse></Structures></ThemeMix>");
        }

        /// <summary>Packs of skies for the day and the night, and one of clouds. Enough to fill more than one page.</summary>
        private static void MakeSkies(string folder)
        {
            if (Directory.Exists(Path.Combine(folder, "4000000001"))) return;
            string[] day = { "Clear Noon", "Harbor Morning", "High Clouds", "Late Summer", "Open Plains", "Quiet Lake", "Storm Front", "A sky with a name that never seems to end" };
            for (int i = 0; i < day.Length; i++) MakeSkyPack(Path.Combine(folder, (4000000001 + i).ToString()), "day_" + i, day[i], new Color(0.8f, 0.8f - 0.05f * i, 0.8f), new Color(0.15f + 0.04f * i, 0.3f, 0.7f - 0.05f * i), false);
            MakeSkyPack(Path.Combine(folder, "4100000001"), "night_1", "Milky Way", new Color(0.05f, 0.05f, 0.09f), new Color(0.01f, 0.01f, 0.03f), true);
            string clouds = Path.Combine(Path.Combine(folder, "4200000001"), "ADClouds");
            Directory.CreateDirectory(clouds);
            foreach (string name in new string[] { "Fluffy", "Streaks" })
            {
                Texture2D t = new Texture2D(512, 128, TextureFormat.RGB24, false);
                Color[] p = new Color[512 * 128];
                for (int i = 0; i < p.Length; i++) { float v = Mathf.Clamp01(2.4f * Mathf.PerlinNoise(i % 512 / (name == "Fluffy" ? 30f : 90f), i / 512 / 12f) - 0.9f); p[i] = new Color(v, v, v); }
                t.SetPixels(p);
                File.WriteAllBytes(Path.Combine(clouds, name + ".png"), t.EncodeToPNG());
                Destroy(t);
            }
        }

        private static void MakeSkyPack(string folder, string code, string name, Color low, Color high, bool night)
        {
            Directory.CreateDirectory(folder);
            Texture2D t = new Texture2D(256, 192, TextureFormat.RGB24, false);
            Color[] p = new Color[256 * 192];
            for (int i = 0; i < p.Length; i++)
            {
                int row = i / 256;
                // Brighter in one place, where the sun is.
                float up = row >= 128 ? 1f : Mathf.Clamp01((row - 96) / 32f), sun = Mathf.Exp(-((i % 256 - 90) * (i % 256 - 90) + (row - 112) * (row - 112)) / 60f);
                p[i] = Color.Lerp(low, high, up) + (night ? Color.black : Color.white * sun);
            }
            t.SetPixels(p);
            File.WriteAllBytes(Path.Combine(folder, code + "_cubemap.png"), t.EncodeToPNG());
            Destroy(t);
            File.WriteAllText(Path.Combine(folder, "CubemapReplacements.xml"), "<CubemapReplacementsConfig><Replacements><CubemapReplacement size='64' code='" + code + "' description='" + name + "' file_prefix='" + code + "_' is_split_format='false' time_period='" + (night ? "night" : "day") + "'/></Replacements></CubemapReplacementsConfig>");
        }

        private void Aim(int tall) { Aim(tall * 16 / 9, tall); }

        private void Aim(int wide, int tall)
        {
            // The editor complains when a camera in use gets another target.
            _camera.enabled = false;
            _camera.targetTexture = new RenderTexture(wide, tall, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            _camera.enabled = true;
            Screen.width = wide;
            Screen.height = tall;
        }

        private static UIFont MakeFont(string name, string file)
        {
            UIDynamicFont f = ScriptableObject.CreateInstance<UIDynamicFont>();
            f.name = name;
#if UNITY_EDITOR
            f.baseFont = AssetDatabase.LoadAssetAtPath<Font>("Assets/Fonts/" + file + ".ttf");
#endif
            f.material = new Material(Shader.Find("UI/Dynamic Font Shader"));
            f.size = 16;
            f.baseline = 18;
            f.lineHeight = 22;
            return f;
        }

        private IEnumerator Shoot(string name)
        {
            yield return StartCoroutine(Frames(3));
            _camera.Render();
            RenderTexture was = RenderTexture.active;
            RenderTexture.active = _camera.targetTexture;
            Texture2D t = new Texture2D(_camera.pixelWidth, _camera.pixelHeight, TextureFormat.RGB24, false);
            t.ReadPixels(new Rect(0, 0, t.width, t.height), 0, 0);
            RenderTexture.active = was;
            File.WriteAllBytes(Path.Combine(Out, name + ".png"), t.EncodeToPNG());
            Destroy(t);
        }
    }
}
