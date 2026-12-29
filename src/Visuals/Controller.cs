using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using ColossalFramework.IO;
using ColossalFramework.Packaging;
using ColossalFramework.Plugins;
using ColossalFramework.UI;
using UnityEngine;
using Stopwatch = System.Diagnostics.Stopwatch;

namespace CS1Visuals
{
    /// <summary>Owns the settings for one loaded city and connects the panel to the picture.</summary>
    public class Controller : MonoBehaviour
    {
        private const float ApplyInterval = 0.04f;
        /// <summary>In frames.</summary>
        private const int HoldInterval = 32;
        private const int MaxUndo = 50;

        public static Controller Current { get; private set; }

        public Settings Settings { get; private set; }
        public bool Failed { get; private set; }
        /// <summary>The parts that had an error and are off until a city is opened again, or null. The rest of the mod goes on without them.</summary>
        public string Stopped { get; private set; }
        public bool Comparing { get; private set; }
        public bool CanUndo { get { return _undo.Count > 0; } }
        /// <summary>Whether a slider does something on this PC. Some need our own shaders.</summary>
        public bool Has(Param p)
        {
            if ((p.Group == Params.Ground || Params.IsSoil(p.Id)) && _themeMixer) return false;
            if (p.Id == P.CitySpeed) return true;
            if (p.Group == Params.Distance) return _distances != null;
            if (p.Group == Params.View) return _view != null;
            if (p.Id == P.NorthernLights) return _northern != null;
            if (p.Id == P.Reflections || p.Id == P.ReflectionLight || p.Id == P.RealWater || p.Id == P.WaterMirror) return _reflections != null;
            if (p.Id == P.Waves || p.Id == P.Foam) return _water.CanPaint;
            if (p.Id == P.SkyShare || p.Id == P.SkyTurn || p.Id == P.SkyLight || p.Id == P.SkyDims || p.Id == P.Daylight || p.Id == P.FollowSun || p.Id == P.MovingClouds) return Skies != null;
            if (p.Id == P.RoadEdges || p.Id == P.RoadEdgeStrength) return RoadMaps.Ready;
            return !p.NeedsShaders || (p.Group == Params.Ground ? Ground.CanPaint : _effects != null && _effects.Has(p.Id));
        }
        /// <summary>Whether another mod sets how far things are drawn. Visuals always owns that now.</summary>
        public bool ExternalDistances { get { return false; } }
        public bool ToggleItToo { get; private set; }
        public bool BuildAssistToo { get; private set; }
        /// <summary>True when Build Assist decides what the city shows. Toggle It! still comes first, because then Build Assist leaves that part off.</summary>
        public bool ViewElsewhere { get { return BuildAssistToo && !ToggleItToo; } }
        public Ground Ground { get; private set; }
        /// <summary>Pictures of a sky, or null when they do not run on this PC.</summary>
        public Skies Skies { get; private set; }
        /// <summary>The folder with the player's own pictures of skies, and the one for small copies of all of them.</summary>
        public string SkyFolder { get; private set; }
        public string SkyCardFolder { get { return Path.Combine(DataLocation.localApplicationData, "CS1_Visuals_Skies"); } }
        /// <summary>Looks for pictures of skies. Can be called in every frame, because it does something only when some have come or gone.</summary>
        public void FindSkies() { if (Skies != null) SkyCards.Search(_skyPacks, SkyFolder); }
        private string[] _skyPacks;

        /// <summary>What to open on the Workshop. Packs of skies and clouds have no mark of their own there, so it looks for words that are in their names.</summary>
        public const string MapThemesThere = "requiredtags%5B%5D=Map+Theme", ThemeMixesThere = "requiredtags%5B%5D=Theme+Mix", SkiesThere = "searchtext=cubemap", CloudsThere = "searchtext=%22AD+Clouds%22";

        /// <summary>Shows a page of the Workshop, on top of the game where Steam allows it.</summary>
        /// <param name="what">The number of an item, or one of the constants above.</param>
        public void OpenWorkshop(string what)
        {
            FileSystemUtils.OpenURLInOverlayOrBrowser(char.IsDigit(what[0]) ? "https://steamcommunity.com/sharedfiles/filedetails/?id=" + what : "https://steamcommunity.com/workshop/browse/?appid=255710&" + what);
        }
        /// <summary>What water and windows mirror, or null when this does not run on this PC.</summary>
        public Reflections Mirror { get { return _reflections; } }
        /// <summary>The light, air and clouds of this moment.</summary>
        public bool Describe(out Reflections.Scene scene)
        {
            bool known = _state.Describe(out scene);
            scene.Pictures = Skies;
            return known;
        }
        /// <summary>For the report of the picture test.</summary>
        public string SkyState { get { return _state.SkyState; } }
        public int ViewsStopped { get { return _view == null ? 0 : _view.Stopped; } }
        /// <summary>Which kinds of rain the map has, for the test report.</summary>
        public string RainFound { get { return _state == null ? "" : _state.RainFound; } }
        public string MistState { get { return _state == null ? "" : _state.MistState; } }
        public int PlumesFound { get { return _effects == null ? 0 : _effects.PlumesFound; } }
        public int PlumesInAir(List<string> kinds) { return _effects == null ? 0 : _effects.PlumesInAir(kinds); }
        public string LutProblem { get { return _state == null ? null : _state.LutProblem; } }
        public string TreeState { get { return _trees == null ? "" : _trees.State; } }
        public string TextureState { get { return _effects == null ? "" : _effects.TextureState; } }
        /// <summary>For the picture test: work for the graphics card that is always the same, and distant trees as the game draws them.</summary>
        public Material Work { get { return _effects == null ? null : _effects.Work; } }
        public bool PlainTrees;
        /// <summary>How long the game had to wait for the graphics card before this frame could begin, in seconds.</summary>
        public float Waited { get; private set; }
        /// <summary>Other mods that change the same things, for the panel to warn about, and all visual mods that are on, for the test report.</summary>
        public string Overlap { get; private set; }
        public string OtherMods { get; private set; }

        /// <summary>One short line about what the guard is doing.</summary>
        public string GuardStatus { get; private set; }

        private readonly Guard _guard = new Guard();
        private string _finding;
        private Vector3 _stood;
        private Quaternion _looked = Quaternion.identity;
        private Camera _camera;
        private readonly List<Settings> _undo = new List<Settings>();
        private Settings _before;
        private GameState _state;
        private Effects _effects;
        private DistantTrees _trees;
        private TreeShade _treeShade;
        private Distances _distances;
        private CityView _view;
        private NorthernLights _northern;
        /// <summary>True when the panel shows a part that is off now.</summary>
        private bool _redraw;
        private Reflections _reflections;
        private Water _water;
        private long _frameEnd;
        /// <summary>The frame in which the last picture test ended, because the keys that end it also begin one.</summary>
        private int _testEnded;
        private bool _closed;
        private Panel _panel;
        private Settings _real;

        public static string FilePath { get { return Path.Combine(DataLocation.localApplicationData, "CS1_Visuals.xml"); } }
        private bool _dirty;
        private float _appliedAt;
        private bool _restored;
        private bool _effectsCleared;
        private readonly CityPace _pace = new CityPace();

        public static void Begin()
        {
            GameObject host = new GameObject("CS1_Visuals");
            Controller c = host.AddComponent<Controller>();
            Current = c;
            try { c.Open(); }
            catch (Exception e) { c.Fail(e); }
        }

        public static void Stop()
        {
            if (Current == null) return;
            Controller c = Current;
            Current = null;
            try { c.Shutdown(); }
            finally { Destroy(c.gameObject); }
        }

        private void Open()
        {
            Settings = Settings.Load(FilePath, Mod.Log);
            SimulationMetaData city = SimulationManager.instance.m_metaData;
            // Stored in the save, so it stays the same however often a city is saved, and under any name.
            if (city != null && city.m_gameInstanceIdentifier != null) Settings.City = city.m_gameInstanceIdentifier;
            // Nobody should open a city and find all buildings gone.
            Settings[P.Buildings] = 1f;
            FindOtherMods();
            string problem;
            _state = GameState.Capture(!_themeMixer, out problem);
            if (_state == null) throw new InvalidOperationException(problem);
            _camera = Camera.main;
            _effects = Effects.Load(_camera);
            _trees = new DistantTrees(_effects == null ? null : _effects.Shrink);
            _treeShade = new TreeShade();
            try { _distances = new Distances(); }
            catch (Exception e) { DropDistances(e); }
            try { Additive.Begin(); GlassLod.Use(Settings); GlassLod.Begin(); }
            catch (Exception e) { Mod.Log("Additive lights or glass models could not start. " + e); }
            try
            {
                _view = new CityView(gameObject, _camera, _effects == null ? null : _effects.Depth, AfterTools);
                _view.LeaveTo(ViewElsewhere);
                if (ViewElsewhere) Mod.Log("CS1_BuildAssist is on, so what the city shows is left to that mod.");
            }
            catch (Exception e) { DropView(e); }
            try { _northern = NorthernLights.Find(); }
            catch (Exception e) { DropNorthern(e); }
            _reflections = Reflections.Create(_effects == null ? null : _effects.Mirror);
            if (_reflections == null) Mod.Log("Real reflections and real water are not available on this PC.");
            _water = new Water(_effects == null ? null : _effects.Water);
            SkyFolder = Path.Combine(DataLocation.addonsPath, "Skies");
            _skyPacks = new string[] { Workshop(), DataLocation.modsPath };
            try { Skies = Skies.Create(_effects == null ? null : _effects.Sky, _skyPacks, SkyFolder, Mod.Log); }
            catch (Exception e) { DropSkies(e); }
            if (Skies == null) Mod.Log("Pictures of skies are not available on this PC.");
            Ground = new Ground(_effects == null ? null : _effects.Ground, Path.Combine(Luts.Beside("Ground"), "Ground.txt"),
                new ThemeFolders { Workshop = Workshop(), Own = DataLocation.mapThemesPath, Mods = DataLocation.modsPath, Settings = DataLocation.localApplicationData }, PlainMap(), SystemInfo.graphicsMemorySize, Mod.Log) { Listed = ListThemes };
            if (_themeMixer) Ground.LeaveToThemeMixer();
            if (!Ground.CanPaint) Mod.Log("Natural ground is not available on this PC.");
            try { if (!_rotterdam) RoadMaps.Begin(_effects == null ? null : _effects.Roads); }
            catch (Exception e) { DropRoadEdges(e); }
            if (_rotterdam) Mod.Log("ROTTERdam is on, so road edges are left to that mod.");
            else if (!RoadMaps.Ready) Mod.Log("Road edges are not available on this PC.");
            Camera.onPreCull += BeforeDrawing;
            Camera.onPostRender += AfterDrawing;
            GuardStatus = Text.FullQuality;
            _panel = new Panel(this);
            Apply();
            StartCoroutine(MarkFrameEnds());
            Mod.Log("Ready. Look " + Settings.Look + ", strength " + Settings[P.Strength] + ".");
        }

        private void Shutdown()
        {
            if (_real != null) { Settings = _real; _real = null; }
            Save();
            _closed = true;
            RestoreOnce();
            ClosePanel();
        }

        private void RedrawPanel()
        {
            Panel old = _panel;
            _redraw = false;
            Commit();
            old.Destroy();
            _panel = null;
            _panel = new Panel(this);
            _panel.ContinueFrom(old);
        }

        /// <summary>Also removes parts by name, in case the panel failed while it was being built.</summary>
        private void ClosePanel()
        {
            Panel panel = _panel;
            _panel = null;
            if (panel != null) { panel.Destroy(); return; }
            foreach (string name in Panel.RootNames)
            {
                GameObject part = GameObject.Find(name);
                if (part != null) Destroy(part);
            }
        }

        private void OnDestroy() { RestoreOnce(); }

        private void RestoreOnce()
        {
            Camera.onPreCull -= BeforeDrawing;
            Camera.onPostRender -= AfterDrawing;
            _pace.Restore();
            try { RoadMaps.End(); }
            catch (Exception e) { Mod.Log("Road edges could not be put back. " + e); }
            Effects effects = _effects;
            _effects = null;
            try { if (effects != null) effects.Remove(); }
            catch (Exception e) { Mod.Log("Camera effects could not be removed. " + e); }
            if (_restored || _state == null) return;
            _restored = true;
            try { _state.Restore(); }
            catch (Exception e) { Mod.Log("Restore failed. " + e); }
            try { if (_trees != null) _trees.Remove(); }
            catch (Exception e) { Mod.Log("The game's distant trees could not be put back. " + e); }
            try { if (_treeShade != null) _treeShade.Remove(); }
            catch (Exception e) { Mod.Log("The shade of distant trees could not be put back. " + e); }
            try { if (_distances != null) _distances.Restore(); }
            catch (Exception e) { Mod.Log("The game's distances could not be put back. " + e); }
            try { Additive.End(); GlassLod.End(); LodWorld.ClearScreenshot(); }
            catch (Exception e) { Mod.Log("Additive lights or glass models could not be put back. " + e); }
            try { if (_view != null) _view.Restore(); }
            catch (Exception e) { Mod.Log("The signs and lines in the city could not be put back. " + e); }
            try { if (_northern != null) _northern.Destroy(); }
            catch (Exception e) { Mod.Log("The northern lights could not be removed. " + e); }
            try { if (_water != null && TerrainManager.exists) _water.Remove(ref TerrainManager.instance.m_waterMaterial); }
            catch (Exception e) { Mod.Log("The game's water could not be put back. " + e); }
            try { if (Skies != null) Skies.Remove(); }
            catch (Exception e) { Mod.Log("The pictures of skies could not be removed. " + e); }
            try { if (_reflections != null) _reflections.Remove(); }
            catch (Exception e) { Mod.Log("The game's reflections could not be put back. " + e); }
            try { if (Ground != null) Ground.Remove(); }
            catch (Exception e) { Mod.Log("The map's own ground could not be put back. " + e); }
        }

        /// <summary>
        /// After this point Unity hands the picture over, and it waits there when the graphics card is behind. The next thing to run is
        /// FixedUpdate or Update of the next frame, so the time between is how long the game waited.
        /// </summary>
        private IEnumerator MarkFrameEnds()
        {
            WaitForEndOfFrame end = new WaitForEndOfFrame();
            while (true) { yield return end; _frameEnd = Stopwatch.GetTimestamp(); }
        }

        private void AfterTools()
        {
            if (Failed || _closed || _view == null) return;
            try { _view.AfterTools(); }
            catch (Exception e) { DropView(e); }
        }

        private void LateUpdate()
        {
            if (Failed || _closed || _northern == null) return;
            try { _northern.Draw(_state.Dark); }
            catch (Exception e) { DropNorthern(e); }
        }

        private void FixedUpdate() { FrameBegins(); }

        private void FrameBegins()
        {
            if (_frameEnd == 0) return;
            Waited = (float)((Stopwatch.GetTimestamp() - _frameEnd) / (double)Stopwatch.Frequency);
            _frameEnd = 0;
        }

        private void Update()
        {
            FrameBegins();
            // Unity removes this object at the end of the frame, so it can still be called after everything was put back.
            if (_closed) return;
            if (!_effectsCleared)
            {
                // In the first frame all mods have loaded, and the game has not drawn any props yet.
                _effectsCleared = true;
                try { LostEffects.Clear(); }
                catch (Exception e) { Mod.Log("Missing effects of props could not be taken out. " + e); }
            }
            LodWorld.WatchKeys();
            if (_panel != null)
            {
                if (_real == null && Shortcuts.Pressed(Settings.Shortcut)) _panel.Toggle();
                if (_real == null && !Failed && Shortcuts.TestPressed && Time.frameCount > _testEnded) { TestRun.Begin(this, _panel, Shortcuts.WholeTest); return; }
                try
                {
                    if (_real == null && (_redraw || _panel.Outdated)) RedrawPanel();
                    _panel.Tick();
                }
                catch (Exception e) { ClosePanel(); Fail(e); }
            }
            if (Failed || _state == null) return;
            // An error here would come back in every frame, so the first one gives the game its own picture again.
            try { EveryFrame(); }
            catch (Exception e) { Fail(e); }
        }

        private void EveryFrame()
        {
            bool testing = _real != null;
            if (!testing)
            {
                // The mouse can be released outside the button, so the button itself is not enough.
                if (Comparing && !Input.GetMouseButton(0)) Compare(false);
                if (_state.MapTableChanged) { _state.ReadNewMapTable(); _dirty = true; }
                Watch();
            }
            if (Skies != null)
            {
                try
                {
                    Skies.EveryFrame(_state.DayTime);
                    _state.BehindPicture(Skies.Covered, Skies.HidesStars, Skies.Dims);
                }
                catch (Exception e) { DropSkies(e); }
            }
            _state.EveryFrame();
            _trees.EveryFrame();
            // Others can set the distances of lights and glass too, so those are looked at now and then. In every frame it would cost more than it is worth.
            bool hold = Time.frameCount % HoldInterval == 0;
            if (_distances != null)
            {
                try { hold |= _distances.EveryFrame(); }
                catch (Exception e) { DropDistances(e); }
            }
            try
            {
                Additive.Tick(Hour, Night);
                if (hold) { GlassLod.Hold(); Additive.Hold(); }
            }
            catch (Exception e) { Mod.Log("Additive lights or glass models stopped. " + e); Additive.End(); GlassLod.End(); }
            if (_view != null)
            {
                try { _view.BeforeTools(); }
                catch (Exception e) { DropView(e); }
            }
            if (RoadMaps.Problem != null) DropRoadEdges(RoadMaps.Problem);
            Ground.EveryFrame();
            _water.EveryFrame(ref TerrainManager.instance.m_waterMaterial, _reflections == null ? null : _reflections.Water);
            if (!testing && _dirty && Time.realtimeSinceStartup - _appliedAt >= ApplyInterval) Apply();
        }

        private void BeforeDrawing(Camera camera)
        {
            if (Failed || camera != _camera) return;
            try
            {
                _state.BeforeDrawing();
                _trees.BeforeDrawing();
                _treeShade.BeforeDrawing();
                if (_view != null)
                {
                    try { _view.BeforeDrawing(); }
                    catch (Exception e) { DropView(e); }
                }
                Reflections.Scene scene;
                bool plain = _state.Describe(out scene);
                if (Skies != null)
                {
                    try { Skies.BeforeDrawing(_camera, _state.Moment, plain); }
                    catch (Exception e) { DropSkies(e); }
                }
                scene.Pictures = Skies;
                if (_reflections != null && plain) _reflections.BeforeDrawing(scene);
                if (_effects != null) _effects.BeforeDrawing(_state.PlumeHaze, _state.PlumeLight, SimulationManager.instance.SimulationPaused, _state.Falling);
            }
            catch (Exception e) { Fail(e); }
        }

        private void AfterDrawing(Camera camera)
        {
            if (Failed || camera != _camera) return;
            try { if (_view != null) _view.AfterDrawing(); }
            catch (Exception e) { DropView(e); }
            try { if (_effects != null) _effects.AfterDrawing(); }
            catch (Exception e) { Fail(e); }
        }

        /// <summary>Feeds the guard with frames that say something about the city, and applies what it decides.</summary>
        private void Watch()
        {
            float seconds = Time.unscaledDeltaTime;
            bool changed = LimitGuard();
            if (Settings.SmoothFps == 0)
            {
                if (_guard.Reduced || _guard.OutOfSteps) changed |= _guard.Reset();
                else _guard.Interrupt();
            }
            else if (Comparing || SimulationManager.instance.SimulationPaused || Settings[P.Strength] == 0f ||
                seconds > 0.5f || !Application.isFocused || UIView.GetModalComponent() != null) changed |= _guard.Interrupt();
            else
            {
                _guard.Synced = QualitySettings.vSyncCount > 0;
                changed |= _guard.Feed(seconds, Waited, 1f / Goal(), StandsStill(), Drawn());
            }
            if (changed) _dirty = true;
            if (_finding != _guard.Finding) Mod.Log("Keep it smooth: " + (_finding = _guard.Finding) + ", waiting " + (_guard.Waiting * 100f).ToString("0") + " %.");
            string status = DescribeGuard();
            // A trial is over in a moment, so nothing is told about it.
            if (_guard.Trying || status == GuardStatus) return;
            GuardStatus = status;
            Mod.Log("Keep it smooth: " + status + ".");
            _panel.Refresh();
        }

        /// <summary>Whether the camera stands still, or so nearly that the view stays the same.</summary>
        private bool StandsStill()
        {
            Transform t = _camera.transform;
            if ((t.position - _stood).sqrMagnitude < 1f && Quaternion.Angle(t.rotation, _looked) < 0.2f) return true;
            _stood = t.position;
            _looked = t.rotation;
            return false;
        }

        /// <summary>How many things the game drew in the last frame. It counts them itself.</summary>
        private static int Drawn()
        {
            IRenderableManager[] managers;
            int count, drawn = 0;
            RenderManager.GetManagers(out managers, out count);
            for (int i = 0; i < count; i++)
            {
                DrawCallData d = managers[i].GetDrawCallData();
                drawn += d.m_defaultCalls + d.m_lodCalls;
            }
            return drawn;
        }

        /// <summary>The frame rate to keep. A limit the player has set in the game cannot be passed, so it is no reason to lower anything.</summary>
        private float Goal() { return Application.targetFrameRate > 0 ? Mathf.Min(Settings.SmoothFps, Application.targetFrameRate) : Settings.SmoothFps; }

        /// <summary>Tells the guard how far each thing can be lowered. Returns true when that changed something.</summary>
        private bool LimitGuard()
        {
            bool changed = _guard.SetMax(Guard.ShadowSize, GameState.QualitySteps(Settings.Quality));
            changed |= _guard.SetMax(Guard.ShadowRange, 2);
            changed |= _guard.SetMax(Guard.Trees, _distances == null || LodWorld.Screenshot ? 0 : Distances.TreeSteps);
            changed |= _guard.SetMax(Guard.Details, _distances == null || LodWorld.Screenshot ? 0 : _distances.Steps);
            changed |= _guard.SetMax(Guard.Corners, InUse(P.Corners) ? 1 : 0);
            return changed | _guard.SetMax(Guard.Softness, InUse(P.Softness) ? 1 : 0);
        }

        private bool InUse(P id) { return Has(Params.Get(id)) && Settings[id] > 0f; }

        private string DescribeGuard()
        {
            bool shadows = _guard.Level(Guard.ShadowSize) + _guard.Level(Guard.ShadowRange) + _guard.Level(Guard.Softness) > 0, detail = _guard.Level(Guard.Trees) + _guard.Level(Guard.Details) > 0;
            if (!shadows && !detail && _guard.Level(Guard.Corners) > 0) return Text.CornersLowered;
            if (shadows || detail) return shadows && detail ? Text.BothLowered : shadows ? Text.ShadowsLowered : Text.DetailLowered;
            if (!_guard.OutOfSteps) return Text.FullQuality;
            return _guard.Waiting < 0f ? Text.NothingHelps : _guard.Waiting > Guard.MuchWaiting ? Text.CardIsSlow : Text.ProcessorIsSlow;
        }

        /// <summary>Runs right after the game has set its own time of day.</summary>
        public void AfterGameTime()
        {
            if (Failed || _closed || _state == null) return;
            _pace.EveryFrame(Settings[P.CitySpeed] / 100f);
            if (!Settings.OwnTime) { _lapseFrom = float.NaN; return; }
            _hour = Hour;
            _lapseFrom = Settings[P.Time];
            int minutes = Params.DayLength(Settings[P.TimeLapse]);
            // The light waits while the player moves a slider.
            if (minutes > 0 && _before == null) _hour = Mathf.Repeat(_hour + Time.unscaledDeltaTime * 24f / (60f * minutes), 24f);
            try { _state.ShowTime(_hour); }
            catch (Exception e) { Fail(e); }
        }

        public bool Lapsing { get { return Settings.OwnTime && Params.DayLength(Settings[P.TimeLapse]) > 0; } }

        /// <summary>The hour in the picture. A time lapse starts at the chosen hour, and a newly chosen hour starts it from there.</summary>
        public float Hour
        {
            get
            {
                if (!Settings.OwnTime) return SimulationManager.instance.m_currentDayTimeHour;
                return Lapsing && Settings[P.Time] == _lapseFrom ? _hour : Settings[P.Time];
            }
        }

        private float _hour, _lapseFrom = float.NaN;

        /// <summary>True when the picture is at night. Additive lights that follow twilight use this, not the city's clock.</summary>
        public bool Night
        {
            get
            {
                if (!Settings.OwnTime) return SimulationManager.instance.m_isNightTime;
                return _state != null ? _state.DayTime < 0.5f : Hour < 6f || Hour >= 18f;
            }
        }

        /// <summary>Screenshot mode has changed how far things are drawn.</summary>
        public void ScreenshotChanged() { _dirty = true; Apply(); }

        /// <summary>Call before a change. Everything until Commit counts as one step for Undo.</summary>
        public void Begin(Settings snapshot) { if (_before == null) _before = snapshot; }

        public void Changed() { _dirty = true; }

        public void Commit()
        {
            if (_before != null && !_before.SameChoices(Settings))
            {
                _undo.Add(_before);
                if (_undo.Count > MaxUndo) _undo.RemoveAt(0);
                Save();
            }
            _before = null;
        }

        public void Change(Action<Settings> change)
        {
            Begin(Settings.Clone());
            change(Settings);
            Changed();
            Commit();
            if (_panel != null) _panel.Refresh();
        }

        public void Undo()
        {
            if (_undo.Count == 0) return;
            Settings last = _undo[_undo.Count - 1];
            _undo.RemoveAt(_undo.Count - 1);
            last.KeepSetup(Settings);
            Settings = last;
            Changed();
            Save();
            _panel.Refresh();
        }

        /// <summary>A change from the game's options page.</summary>
        public void Configure(Action<Settings> change)
        {
            if (_real != null) return;
            Change(change);
            // Placement and shortcut are not part of Undo, so Change does not save them by itself.
            Save();
            if (_panel != null) _panel.ApplySetup();
        }

        /// <summary>From here until EndTest nothing is saved, and the player's own choices are kept aside.</summary>
        public void BeginTest()
        {
            Commit();
            _real = Settings;
            _guard.Reset();
            GuardStatus = Text.FullQuality;
        }

        public void ShowTest(Settings s, bool original)
        {
            Settings = s;
            Comparing = original;
            Apply();
        }

        /// <summary>Lowers one thing like "Keep it smooth" does. Returns false when it cannot go that low.</summary>
        public bool LowerForTest(int lever, int level)
        {
            LimitGuard();
            bool can = _guard.Force(lever, level);
            Apply();
            return can;
        }

        public void EndTest()
        {
            if (_real == null) return;
            _guard.Reset();
            Settings = _real;
            _real = null;
            _testEnded = Time.frameCount;
            Comparing = PlainTrees = false;
            Apply();
            if (_panel != null) _panel.Refresh();
        }

        public void Compare(bool on)
        {
            if (Comparing == on) return;
            Comparing = on;
            Apply();
        }

        public void Save()
        {
            if (Settings == null || _real != null) return;
            try { Settings.Save(FilePath); }
            catch (Exception e) { Mod.Log("Settings could not be saved. " + e); }
        }

        private void Apply()
        {
            _dirty = false;
            _appliedAt = Time.realtimeSinceStartup;
            if (Failed || _closed) return;
            try
            {
                bool original = Comparing || Settings[P.Strength] == 0f;
                GameState.Values v = new GameState.Values(Settings, original);
                _state.Apply(Settings, original, _guard);
                _trees.Show(Settings.Quality, original || PlainTrees);
                // A test does not wait for a slider to rest.
                if (_distances != null)
                {
                    try { _distances.Set(v, Settings, original, _guard.Level(Guard.Details), _guard.Level(Guard.Trees), _real != null, LodWorld.Screenshot); }
                    catch (Exception e) { DropDistances(e); }
                }
                try { GlassLod.Use(Settings); GlassLod.Hold(); Additive.Hold(); }
                catch (Exception e) { Mod.Log("Additive lights or glass models could not be held. " + e); }
                if (_view != null)
                {
                    try { _view.Set(Settings); }
                    catch (Exception e) { DropView(e); }
                }
                if (_northern != null) _northern.Share = v.Share(P.NorthernLights);
                Ground.Apply(Settings.From, GroundSliders(v, Settings), Settings.Quality == "High", original);
                if (Skies != null)
                {
                    try { Skies.Show(Settings.Sky, Settings.NightSky, SkyLook(v, original), LargeTextures ? 2048 : 1024); }
                    catch (Exception e) { DropSkies(e); }
                }
                if (_reflections != null) _reflections.Show(v.Share(P.Reflections), v.Share(P.ReflectionLight), v.Share(P.RealWater), v.Share(P.WaterMirror));
                _water.Set(WaterSliders(v), LargeTextures ? 2048 : 1024);
                if (_effects != null) _effects.Apply(v, _guard.Level(Guard.Corners) > 0, _guard.Level(Guard.Softness) > 0);
                try { RoadMaps.Show(original || Settings[P.RoadEdges] == 0f ? 0 : Mathf.RoundToInt(Settings[P.RoadEdgeStrength])); }
                catch (Exception e) { DropRoadEdges(e); }
            }
            catch (Exception e) { Fail(e); }
        }

        private bool LargeTextures { get { return Settings.Quality == "High" && SystemInfo.graphicsMemorySize >= 4000; } }

        private static Skies.Look SkyLook(GameState.Values v, bool original)
        {
            return new Skies.Look { Share = v.Share(P.SkyShare), Light = v.Balance(P.SkyLight), Turn = v[P.SkyTurn] * Mathf.Deg2Rad, Dims = v.Share(P.SkyDims), Daylight = v[P.Daylight] > 0f, FollowSun = v[P.FollowSun] > 0f, Hidden = original };
        }

        private static Ground.Sliders GroundSliders(GameState.Values v, Settings s)
        {
            return new Ground.Sliders
            {
                Variety = v.Share(P.Variety), Detail = 1f + v.Balance(P.GroundDetail), Dry = v.Balance(P.DryGrass), Fertile = s.SoilOf(Part.Fertile), Forest = s.SoilOf(Part.Forest),
                Grass = Light(v, P.GrassLight), Earth = Light(v, P.EarthLight), Paving = Light(v, P.PavingLight), Roads = Light(v, P.RoadLight), Rock = Light(v, P.RockLight)
            };
        }

        private Water.Sliders WaterSliders(GameState.Values v)
        {
            return new Water.Sliders
            {
                // Without the picture of real water its own color alone would be too bright.
                Real = _reflections == null ? 0f : v.Share(P.RealWater), Glitter = v.Share(P.Glitter), Blue = v.Balance(P.WaterBlue), Light = v.Balance(P.WaterLight), Clear = v.Balance(P.ClearWater),
                Dirt = v.Share(P.DirtyWater), Waves = v.Share(P.Waves), Foam = v.Share(P.Foam)
            };
        }

        /// <summary>From half as bright to twice as bright.</summary>
        private static float Light(GameState.Values v, P id) { return Mathf.Pow(2f, v.Balance(id)); }

        private void DropDistances(Exception e)
        {
            Distances part = _distances;
            _distances = null;
            Drop(Params.Distance, part == null ? (Action)null : part.Restore, e);
        }

        private void DropView(Exception e)
        {
            CityView part = _view;
            _view = null;
            Drop(Params.View, part == null ? (Action)null : part.Restore, e);
        }

        private void DropNorthern(Exception e)
        {
            NorthernLights part = _northern;
            _northern = null;
            Drop(Params.Get(P.NorthernLights).Name, part == null ? (Action)null : part.Destroy, e);
        }

        private void DropSkies(Exception e)
        {
            Skies part = Skies;
            Skies = null;
            _state.BehindPicture(0f, 0f, 0f);
            Drop(Text.SkiesTab, part == null ? (Action)null : part.Remove, e);
        }

        private void DropRoadEdges(Exception e) { Drop(Params.Get(P.RoadEdges).Name, RoadMaps.End, e); }

        /// <summary>Puts away one of the parts that the rest can do without. Its error would come back in every frame.</summary>
        private void Drop(string what, Action putBack, Exception e)
        {
            Debug.LogError("[CS1_Visuals] " + what + " stopped, and the rest goes on. " + e);
            Stopped = Stopped == null ? what : Stopped + ", " + what;
            _redraw = true;
            try { if (putBack != null) putBack(); }
            catch (Exception again) { Mod.Log(what + " could not be put back. " + again); }
        }

        private void Fail(Exception e)
        {
            Failed = true;
            Debug.LogError("[CS1_Visuals] " + e);
            RestoreOnce();
            if (_panel == null) { ClosePanel(); return; }
            try { _panel.Refresh(); }
            catch (Exception) { ClosePanel(); }
        }

        /// <summary>True when nobody has given this map a ground of its own: it has no map theme, there is no snow on it and no other mod changes it.</summary>
        private bool PlainMap()
        {
            SimulationMetaData map = SimulationManager.instance.m_metaData;
            return map != null && map.m_MapThemeMetaData == null && map.m_environment != "Winter" && !_themeMixer;
        }

        /// <summary>The files of all map themes the game knows. When it was started without the Workshop, those from there are missing.</summary>
        private static List<string> ListThemes()
        {
            List<string> files = new List<string>();
            foreach (Package.Asset a in PackageManager.FilterAssets(new Package.AssetType[] { UserAssetType.MapThemeMetaData }))
                if (a != null && a.package != null && !string.IsNullOrEmpty(a.package.packagePath)) files.Add(a.package.packagePath);
            return files;
        }

        /// <summary>The folder with everything the player subscribes to. Empty for a game that is not from Steam.</summary>
        private static string Workshop()
        {
            for (DirectoryInfo d = new DirectoryInfo(Application.dataPath); d != null; d = d.Parent)
            {
                string folder = Path.Combine(Path.Combine(Path.Combine(d.FullName, "workshop"), "content"), "255710");
                if (Directory.Exists(folder)) return folder;
            }
            return "";
        }

        private const string ThemeMixer = "ThemeMixer", VisibilityControl = "VisibilityControl", ToggleIt = "ToggleIt", BuildAssist = "CS1_BuildAssist", Rotterdam = "RoadTextureTerrainEdgeRemover";
        private bool _themeMixer, _rotterdam;

        private void FindOtherMods()
        {
            string[] same = { "RenderIt", "Lumina", "Relight", "DaylightClassic", "PostProcessFX", "PlayIt", "UltimateEyecandy", "ShadowStrengthAdjuster", "ADCloudReplacer", ThemeMixer, Rotterdam, VisibilityControl };
            // These run well together with this mod. None of them touches the grass, hay and rocks on the ground.
            string[] beside = { ToggleIt, BuildAssist };
            List<string> overlap = new List<string>(), others = new List<string>();
            foreach (PluginManager.PluginInfo p in PluginManager.instance.GetPluginsInfo())
            {
                if (!p.isEnabled) continue;
                foreach (System.Reflection.Assembly a in p.GetAssemblies())
                {
                    string name = a.GetName().Name.Replace(" ", "").Replace(".", "");
                    Predicate<string> isIt = delegate(string k) { return name.StartsWith(k, StringComparison.OrdinalIgnoreCase); };
                    string clash = Array.Find(same, isIt), other = clash ?? Array.Find(beside, isIt);
                    if (other == null || others.Contains(other)) continue;
                    others.Add(other);
                    if (clash != null) overlap.Add(clash);
                }
            }
            _themeMixer = others.Contains(ThemeMixer);
            _rotterdam = others.Contains(Rotterdam);
            ToggleItToo = others.Contains(ToggleIt);
            BuildAssistToo = others.Contains(BuildAssist);
            Overlap = overlap.Count == 0 ? null : string.Join(", ", overlap.ToArray());
            OtherMods = others.Count == 0 ? "none" : string.Join(", ", others.ToArray());
        }
    }
}
