using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using ColossalFramework.IO;
using ColossalFramework.UI;
using UnityEngine;
using UnityEngine.Rendering;

namespace CS1Visuals
{
    /// <summary>
    /// Development tool. Shows every look and both ends of every slider, saves a small picture of each and measures how much
    /// the picture changed. A slider that changes nothing is listed in the report. The player's own choices come back afterwards.
    /// A short test shows only what has not been seen in the game since it was made or changed.
    /// </summary>
    public class TestRun : MonoBehaviour
    {
        private const int Wide = 1280;
        private const float Afternoon = 15f, Evening = 18.5f, Sunset = 19.5f, Night = 1f, Moonrise = 21.5f;
        /// <summary>What the camera can look at besides what the player had in view. Sky and water are looked at with the sun behind, glitter toward it.</summary>
        private const string Sky = "sky", Sun = "sun", Moon = "moon", River = "water", Sparkle = "glitter", Farmland = "fertile land", Woods = "forest";
        private const int CropWide = 1280, CropTall = 720;
        /// <summary>How long to wait for a ground or its pictures, in seconds.</summary>
        private const float Patience = 30f;
        /// <summary>These show only while something is being built or while time passes, so they have tests of their own.</summary>
        private static readonly P[] Elsewhere = { P.Strength, P.Time, P.TimeLapse, P.CitySpeed, P.DarkInfoViews, P.ToolColors, P.ToolText, P.ToolSizes, P.ToolViews };
        /// <summary>These need a picture of a sky.</summary>
        private static readonly P[] ForSkies = { P.SkyShare, P.SkyTurn, P.SkyLight, P.SkyDims, P.Daylight, P.FollowSun, P.MovingClouds };
        /// <summary>The sliders in the short test.</summary>
        private static readonly P[] Fresh = { P.Fertile, P.FertileLight, P.FertileColor, P.FertileWarmth, P.Forest, P.ForestLight, P.ForestColor, P.ForestWarmth, P.RoadEdges, P.RoadEdgeStrength };
        private static readonly string[] Steps = { "smaller shadow maps", "shorter shadow range", "trees become pictures nearer by", "less distant detail", "no corner shading", "the game's own shadow edges" };
        private static readonly FieldInfo TreesDrawnFrom = PrivateField(typeof(TreeManager)), GrassDrawnFrom = PrivateField(typeof(DecorationRenderer));

        private Controller _controller;
        private Panel _panel;
        private string _folder;
        private readonly StringBuilder _report = new StringBuilder();
        private readonly List<string> _silent = new List<string>();
        private readonly List<string> _errors = new List<string>();
        private Texture2D _full, _small;
        private RenderTexture _shrink;
        private Color32[] _last;
        private int _number, _sync, _limit;
        private bool _unlimited;
        /// <summary>From the last frames measured: time in milliseconds, and the share of it spent waiting for the graphics card.</summary>
        private float _median, _p99, _slowest, _waiting;
        /// <summary>How long the ground took to change, and the slowest frame meanwhile, in seconds.</summary>
        private float _groundTime, _groundFrame;
        /// <summary>Extra work for the graphics card.</summary>
        private CommandBuffer _work;
        /// <summary>The greyest picture of a sky so far, or null.</summary>
        private string _grey;
        private Camera _worker;
        /// <summary>Makes the game draw its pictures of trees and grass in every frame, as it does while the camera turns.</summary>
        private bool _turning;
        private int _cropLeft, _cropBottom;
        private bool _whole, _wasPaused, _paused, _broken, _stopped, _finished;
        /// <summary>The game's picture without grain, and how much two of it differ.</summary>
        private Color32[] _base;
        private float _noise;
        private SimulationManager _simulation;
        private GuideManager _guides;
        private CameraController _eye;
        /// <summary>What the player had in view, and what is in view now.</summary>
        private View _own, _view;
        /// <summary>What the camera looks at now, or null for the player's own view, and every view so far.</summary>
        private string _at;
        private readonly Dictionary<string, View> _views = new Dictionary<string, View>();
        /// <summary>The middle of the nearest wide water, and of what fertile land and forest there is.</summary>
        private readonly Dictionary<string, Vector3> _places = new Dictionary<string, Vector3>();
        /// <summary>How many more frames the game may take to move its camera.</summary>
        private int _settling;
        /// <summary>How far the camera turns in every frame, in degrees.</summary>
        private float _spin;
        private bool _tutorialsOff;
        private InputShield _shield;
        /// <summary>The tool the player had chosen.</summary>
        private ToolBase _tool;
        private int _begun;

        /// <summary>Where the game's camera stands, and where it is on its way to.</summary>
        private struct View
        {
            public Vector3 TargetPlace, Place;
            public Vector2 TargetAngle, Angle;
            public float TargetSize, Size, TargetHeight, Height;

            public static View Of(CameraController c)
            {
                return new View { TargetPlace = c.m_targetPosition, Place = c.m_currentPosition, TargetAngle = c.m_targetAngle, Angle = c.m_currentAngle, TargetSize = c.m_targetSize, Size = c.m_currentSize, TargetHeight = c.m_targetHeight, Height = c.m_currentHeight };
            }

            public void Give(CameraController c)
            {
                c.m_targetPosition = TargetPlace; c.m_currentPosition = Place;
                c.m_targetAngle = TargetAngle; c.m_currentAngle = Angle;
                c.m_targetSize = TargetSize; c.m_currentSize = Size;
                c.m_targetHeight = TargetHeight; c.m_currentHeight = Height;
            }
        }

        public static void Begin(Controller controller, Panel panel, bool whole)
        {
            TestRun run = controller.gameObject.AddComponent<TestRun>();
            run._whole = whole;
            run._controller = controller;
            run._panel = panel;
            run.StartCoroutine(run.Run());
        }

        private void OnEnable() { Application.logMessageReceived += OnLog; }

        private void OnDisable()
        {
            Application.logMessageReceived -= OnLog;
            RestoreCity();
            Limited();
            AddWork(0);
            if (_full != null) Destroy(_full);
            if (_small != null) Destroy(_small);
            if (_shrink != null) { _shrink.Release(); Destroy(_shrink); }
        }

        private void OnLog(string message, string stack, LogType type)
        {
            if (type == LogType.Exception && stack.Contains("TestRun")) _broken = true;
            if ((type == LogType.Error || type == LogType.Exception) && _errors.Count < 20) _errors.Add(message + " | " + stack.Replace("\n", " < "));
        }

        private IEnumerator Run()
        {
            _folder = Path.Combine(Path.Combine(DataLocation.localApplicationData, "CS1_Visuals_Test"), DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss"));
            Directory.CreateDirectory(_folder);
            _simulation = SimulationManager.instance;
            _guides = GuideManager.instance;
            _wasPaused = _simulation.SimulationPaused;
            _tutorialsOff = _guides.TutorialDisabled;
            _paused = true;
            _begun = Time.frameCount;
            Freeze();
            _controller.BeginTest();
            // Never advance a city that was paused when the player asked for pictures.
            List<string> smoke = new List<string>();
            int drawn = _controller.Mirror == null ? 0 : _controller.Mirror.Drawn;
            float since = Time.realtimeSinceStartup;
            if (_wasPaused) _controller.PlumesInAir(smoke);
            for (int seconds = 0, still = 0, most = 0; _whole && !_wasPaused && seconds < 30 && still < 5; seconds++)
            {
                yield return new WaitForSeconds(1f);
                smoke.Clear();
                int puffs = _controller.PlumesInAir(smoke);
                still = puffs > most ? 0 : still + 1;
                most = Math.Max(most, puffs);
            }
            if (_controller.Mirror != null) drawn = _controller.Mirror.Drawn - drawn;
            since = Time.realtimeSinceStartup - since;
            _simulation.SimulationPaused = true;
            // A message that came meanwhile would close by itself during the first pictures.
            if (ChirpPanel.instance != null) ChirpPanel.instance.Collapse();
            yield return new WaitForSeconds(1f);
            Line("CS1_Visuals " + typeof(Mod).Assembly.GetName().Version + ", screen " + Screen.width + " x " + Screen.height + (_whole ? "" : ", short test"));
            Line("other visual mods: " + _controller.OtherMods);
            Line("rain on this map: " + _controller.RainFound);
            Line("weather in the city: rain " + Number(WeatherManager.instance.m_currentRain) + ", fog " + Number(WeatherManager.instance.m_currentFog) + ", clouds " + Number(WeatherManager.instance.m_currentCloud));
            if (_whole) Line("smoke and steam in the air: " + (smoke.Count == 0 ? "NONE, so the pictures cannot show it. Point the camera at factories." : string.Join(", ", smoke.ToArray())));
            Line("distant trees: " + _controller.TreeState);
            Line("ground: " + _controller.Ground.State);
            Line("sky: " + _controller.SkyState);
            Line("real reflections: " + (_controller.Mirror == null ? "NOT AVAILABLE" : drawn + " sides drawn in " + Number(since) + " s with the player's own settings, city " + (_wasPaused ? "paused" : "running")));
            Vector3 found;
            if (_eye != null && FindRiver(_own.TargetPlace, _eye.m_unlimitedCamera, out found)) _places[River] = _places[Sparkle] = found;
            if (_eye != null && FindSoil(_own.TargetPlace, _eye.m_unlimitedCamera, false, out found)) _places[Farmland] = found;
            if (_eye != null && FindSoil(_own.TargetPlace, _eye.m_unlimitedCamera, true, out found)) _places[Woods] = found;
            foreach (string place in new string[] { River, Farmland, Woods })
                Line(place + ": " + (_places.ContainsKey(place) ? "the best place is " + Number(Vector3.Distance(_places[place], _own.TargetPlace)) + " m away" : "NONE, so there are no pictures of it"));
            Line("change = average difference per color channel, 0 to 255");

            // Panel first, over the untouched picture.
            string[] pages = Panel.PagesForTest();
            for (int i = 0; i < pages.Length; i++)
            {
                if (!_whole && !Array.Exists(Fresh, delegate(P fresh) { return Params.IsSoil(fresh) ? pages[i].StartsWith(Text.ThemesTab) : Params.Get(fresh).Group == pages[i]; })) continue;
                _panel.ShowForTest(i);
                float asked = Time.realtimeSinceStartup;
                while (!_panel.Complete && Time.realtimeSinceStartup < asked + Patience)
                {
                    // Nothing goes on while it is closed.
                    if (!_panel.IsOpen) _panel.ShowForTest(i);
                    yield return null;
                }
                yield return StartCoroutine(Shoot("panel " + pages[i], null));
                asked = Time.realtimeSinceStartup - asked;
                if (!_panel.Complete) Line("  PROBLEM the pictures were not ready");
                else if (asked > 1f) Line("  shown after " + Number(asked) + " s");
            }
            _panel.ShowForTest(-1);
            Line("map themes: " + (ThemePictures.Found == null ? "STILL SEARCHING" : ThemePictures.Found.Count + " found"));
            Line("pictures of skies: " + (_controller.Skies == null ? "NOT AVAILABLE" : SkyCards.Found == null ? "STILL SEARCHING" : SkyCards.Found.Count + " found"));
            DayNightCloudsProperties fixedClouds = FindObjectOfType<DayNightCloudsProperties>();
            Line("northern lights: " + (_controller.Has(Params.Get(P.NorthernLights)) ? "yes" : "NOT AVAILABLE") + ", clouds that stand still: " + (fixedClouds == null ? "none" : fixedClouds.name + (fixedClouds.isActiveAndEnabled ? "" : ", off")));

            // Two identical pictures show how much the scene moves by itself.
            Settings day = Base(Afternoon);
            _controller.ShowTest(day, true);
            yield return StartCoroutine(Shoot("game day", null));
            Save(_full, " whole");
            Color32[] gameDay = _last;
            yield return StartCoroutine(Shoot("game day again", gameDay));
            float noise = Difference(gameDay, _last);
            Line("noise " + Number(noise));
            yield return StartCoroutine(Measure("game"));
            yield return StartCoroutine(_whole ? Whole(day, gameDay, noise) : Short(day, gameDay));
            Finish(true);
        }

        /// <summary>The sliders in Fresh, and what else is new.</summary>
        private IEnumerator Short(Settings day, Color32[] gameDay)
        {
            Settings full = With(Looks.Get(Looks.Default), Afternoon);
            _controller.ShowTest(full, false);
            yield return StartCoroutine(Shoot("look " + Looks.Default, gameDay));
            yield return StartCoroutine(Measure("look " + Looks.Default));
            yield return StartCoroutine(Try("road edges", TryRoads(full)));
            yield return StartCoroutine(Try("distances", TryDistances(full)));
            yield return StartCoroutine(ShootBase(day));
            yield return StartCoroutine(TrySliders(delegate(Param p) { return Array.IndexOf(Fresh, p.Id) >= 0; }));
            yield return StartCoroutine(LookAt(null));
        }

        /// <summary>Whether roads read the right land, and whether the game stands still now and then because something leaves too much in its memory.</summary>
        private IEnumerator TryRoads(Settings full)
        {
            _controller.ShowTest(full, false);
            yield return null;
            int made = RoadMaps.Made, cleaned = GC.CollectionCount(0);
            float since = Time.realtimeSinceStartup;
            yield return StartCoroutine(Frames(15, 600));
            since = Time.realtimeSinceStartup - since;
            made = RoadMaps.Made - made;
            cleaned = GC.CollectionCount(0) - cleaned;
            Line("memory: the game cleaned it " + cleaned + " times in " + Number(since) + " s, slowest of 600 frames " + Number(_slowest) + " ms");
            if (!RoadMaps.Showing) { Line("road edges: NOT AVAILABLE"); yield break; }
            int wrong = RoadMaps.CountWrong();
            Line("road edges: " + wrong + " of 81 maps differ from the land" + (wrong > 0 ? "  PROBLEM" : "") + ", and " + made + " were made while nobody built" + (made > 0 ? "  SHOULD BE NONE" : ""));
            // The place where they show most, as the game draws it and as we do.
            Settings plain = full.Clone();
            plain[P.RoadEdges] = 0;
            _controller.ShowTest(plain, false);
            yield return StartCoroutine(Shoot("road edges as the game draws them", null));
            Color32[] dark = _last;
            Texture2D whole = Copy(_full);
            _controller.ShowTest(full, false);
            yield return StartCoroutine(Shoot("road edges hidden", dark));
            FindChange(dark, _last);
            Crop(_full, " in full size");
            Crop(whole, " in full size before");
            Destroy(whole);
        }

        /// <summary>
        /// Distances have to come back after screenshot mode and after the choices on the options page. Nothing is drawn meanwhile,
        /// because all of a large city in full can take the graphics card longer than Windows allows.
        /// </summary>
        private IEnumerator TryDistances(Settings full)
        {
            bool was = LodWorld.Screenshot;
            if (was) LodWorld.ToggleScreenshot();
            _controller.ShowTest(full, false);
            yield return null;
            double before = AllDistances();
            float began = Time.realtimeSinceStartup;
            LodWorld.ToggleScreenshot();
            double most = AllDistances();
            LodWorld.ToggleScreenshot();
            began = Time.realtimeSinceStartup - began;
            double after = AllDistances();
            Line("distances added up: " + Kilometres(before) + ", in screenshot mode " + Kilometres(most) + (most > before ? "" : "  PROBLEM") + ", afterwards " + Kilometres(after) + (after == before ? "" : "  SHOULD BE THE SAME") + ". On and off took " + Number(began * 1000f) + " ms");
            Settings own = full.Clone();
            own.LodTrees = 2000f;
            own.LodBuildings = 50f;
            own.MinProps = 900f;
            _controller.ShowTest(own, false);
            double chosen = AllDistances();
            _controller.ShowTest(full, false);
            after = AllDistances();
            Line("  with own distances " + Kilometres(chosen) + (chosen != before ? "" : "  PROBLEM") + ", afterwards " + Kilometres(after) + (after == before ? "" : "  SHOULD BE THE SAME"));
            Line("glass models that stay in full: " + GlassLod.Count + ", LOD models not drawn: " + GlassLod.HiddenCount + ", lights with the additive shader: " + Additive.Count);
            if (was) LodWorld.ToggleScreenshot();
        }

        private static string Kilometres(double metres) { return (metres / 1000.0).ToString("0.0", CultureInfo.InvariantCulture) + " km"; }

        /// <summary>Every distance at which something is drawn differently or no longer, added up. One number shows whether all are as before.</summary>
        private static double AllDistances()
        {
            double sum = 0.0;
            for (uint i = 0; i < PrefabCollection<TreeInfo>.LoadedCount(); i++)
            {
                TreeInfo t = PrefabCollection<TreeInfo>.GetLoaded(i);
                if (t != null) sum += t.m_lodRenderDistance;
            }
            for (uint i = 0; i < PrefabCollection<PropInfo>.LoadedCount(); i++)
            {
                PropInfo p = PrefabCollection<PropInfo>.GetLoaded(i);
                if (p != null) sum += p.m_lodRenderDistance + p.m_maxRenderDistance;
            }
            for (uint i = 0; i < PrefabCollection<NetInfo>.LoadedCount(); i++)
            {
                NetInfo n = PrefabCollection<NetInfo>.GetLoaded(i);
                if (n == null) continue;
                sum += n.m_maxPropDistance;
                if (n.m_segments != null) foreach (NetInfo.Segment s in n.m_segments) sum += s.m_lodRenderDistance;
                if (n.m_nodes != null) foreach (NetInfo.Node s in n.m_nodes) sum += s.m_lodRenderDistance;
            }
            for (uint i = 0; i < PrefabCollection<BuildingInfo>.LoadedCount(); i++)
            {
                BuildingInfo b = PrefabCollection<BuildingInfo>.GetLoaded(i);
                if (b == null) continue;
                sum += b.m_minLodDistance + b.m_maxLodDistance + b.m_maxPropDistance;
                if (b.m_subMeshes != null) foreach (BuildingInfo.MeshInfo m in b.m_subMeshes) if (m.m_subInfo != null) sum += m.m_subInfo.m_minLodDistance + m.m_subInfo.m_maxLodDistance;
            }
            for (uint i = 0; i < PrefabCollection<VehicleInfo>.LoadedCount(); i++)
            {
                VehicleInfo v = PrefabCollection<VehicleInfo>.GetLoaded(i);
                if (v != null) sum += v.m_lodRenderDistance + v.m_maxRenderDistance;
            }
            for (uint i = 0; i < PrefabCollection<CitizenInfo>.LoadedCount(); i++)
            {
                CitizenInfo c = PrefabCollection<CitizenInfo>.GetLoaded(i);
                if (c != null) sum += c.m_lodRenderDistance + c.m_maxRenderDistance;
            }
            return sum;
        }

        private IEnumerator ShootBase(Settings day)
        {
            _controller.ShowTest(day, false);
            yield return StartCoroutine(Shoot("base day", null));
            _base = _last;
            yield return StartCoroutine(Shoot("base day again", _base));
            _noise = Difference(_base, _last);
            Line("noise without grain " + Number(_noise));
        }

        /// <summary>Both ends of these sliders, each where it can show what it does.</summary>
        private IEnumerator TrySliders(Predicate<Param> which)
        {
            Dictionary<string, Color32[]> bases = new Dictionary<string, Color32[]>();
            foreach (Param p in Params.All)
            {
                if (Array.IndexOf(Elsewhere, p.Id) >= 0 || !which(p) || !_controller.Has(p)) continue;
                string scene, at;
                Settings start = Scene(p.Id, out scene, out at);
                if (!CanLookAt(at)) { Line(p.Name + " needs " + at); continue; }
                if (Array.IndexOf(ForSkies, p.Id) >= 0 && start.Sky.Length == 0) { Line(p.Name + " needs a picture of a sky"); continue; }
                Color32[] before = _base;
                if (at != _at)
                {
                    _controller.ShowTest(start, false);
                    yield return StartCoroutine(LookAt(at));
                }
                if (scene != null && !bases.TryGetValue(scene, out before))
                {
                    _controller.ShowTest(start, false);
                    yield return StartCoroutine(Shoot("base " + scene, null));
                    before = bases[scene] = _last;
                }
                // What the game shows only now and then can show all the time, and never is what the picture has already.
                foreach (float end in p.Unit == Unit.Choice ? new float[] { Params.Always } : new float[] { p.Min, p.Max })
                {
                    if (end == start[p.Id]) continue;
                    Settings s = start.Clone();
                    s[p.Id] = end;
                    float began = Time.realtimeSinceStartup;
                    _controller.ShowTest(s, false);
                    began = Time.realtimeSinceStartup - began;
                    string name = (p.Group == Params.Distance ? "distance of " + p.Name.ToLower() : p.Name) + " " + p.Show(end);
                    yield return StartCoroutine(Shoot(name, before));
                    Judge(name, before, _noise);
                    if (p.Group == Params.Distance) Line("  changed in " + Number(began * 1000f) + " ms");
                    if (p.Id == P.Blur || p.Group == Params.Distance && end == p.Max) yield return StartCoroutine(Measure(name));
                }
            }
        }

        private IEnumerator Whole(Settings day, Color32[] gameDay, float noise)
        {
            foreach (Look look in Looks.All)
            {
                Settings s = With(look, Afternoon);
                _controller.ShowTest(s, false);
                yield return StartCoroutine(Shoot("look " + look.Name, gameDay));
                Judge(look.Name, gameDay, noise);
                yield return StartCoroutine(Measure("look " + look.Name));
                foreach (string other in new string[] { "evening", "sunset", "night", "fog", "rain" })
                {
                    Settings t = s.Clone();
                    if (other == "evening") t[P.Time] = Evening;
                    else if (other == "sunset") t[P.Time] = Sunset;
                    else if (other == "night") t[P.Time] = Night;
                    else t.Weather = other == "fog" ? "Fog" : "Rain";
                    _controller.ShowTest(t, false);
                    yield return StartCoroutine(Shoot("look " + look.Name + " " + other, null));
                }
            }
            // The horizon, by day with the sun behind, in the evening toward the sun, and at night toward the moon. Then water by day and toward the
            // evening sun. First as the game makes it.
            for (int i = -1; i < Looks.All.Length; i++)
            {
                foreach (string at in new string[] { Sky, Sun, Moon, River, Sparkle })
                {
                    if (!CanLookAt(at)) continue;
                    float hour = at == Sky || at == River ? Afternoon : at == Moon ? Moonrise : Evening;
                    _controller.ShowTest(i < 0 ? Base(hour) : With(Looks.All[i], hour), i < 0);
                    yield return StartCoroutine(LookAt(at));
                    yield return StartCoroutine(Shoot((i < 0 ? "game" : "look " + Looks.All[i].Name) + ", " + at, null));
                    if (i <= 0) Save(_full, " whole");
                    if (i != 0 || at != River && at != Sparkle || _controller.Mirror == null) continue;
                    if (_controller.Mirror.Water == null) { Line("  PROBLEM water has no picture of its own"); continue; }
                    Texture2D sheet = Reflections.Sheet(_controller.Mirror.Water);
                    Save(sheet, " mirrored");
                    Destroy(sheet);
                }
            }
            yield return StartCoroutine(LookAt(null));
            Line("haze texture: " + _controller.MistState + ", materials for smoke and steam: " + _controller.PlumesFound);

            Settings same = day.Clone();
            same[P.Grain] = 100;
            _controller.ShowTest(same, false);
            yield return StartCoroutine(Shoot("neutral", gameDay));
            float neutral = Difference(gameDay, _last);
            Line("neutral sliders against the game " + Number(neutral) + (neutral > Limit(noise) ? "  SHOULD BE THE SAME" : ""));
            Settings none = With(Looks.Get(Looks.Default), Afternoon);
            none[P.Strength] = 0;
            _controller.ShowTest(none, false);
            yield return StartCoroutine(Shoot("strength 0", gameDay));
            neutral = Difference(gameDay, _last);
            Line("a preset with no strength against the game " + Number(neutral) + (neutral > Limit(noise) ? "  SHOULD BE THE SAME" : ""));
            yield return StartCoroutine(Try("skies", TrySkies(With(Looks.Get(Looks.Default), Afternoon))));
            yield return StartCoroutine(Try("road edges", TryRoads(With(Looks.Get(Looks.Default), Afternoon))));
            yield return StartCoroutine(Try("distances", TryDistances(With(Looks.Get(Looks.Default), Afternoon))));
            yield return StartCoroutine(ShootBase(day));
            Color32[] baseDay = _base;
            noise = _noise;
            yield return StartCoroutine(TrySliders(delegate { return true; }));
            yield return StartCoroutine(LookAt(null));
            yield return StartCoroutine(Try("tools", TryTools(day, noise)));
            LetGo();
            _tool = null;
            yield return StartCoroutine(Try("time lapse", TryTimeLapse(day)));

            // What water, windows and wet streets mirror: the game's picture, ours, and ours twice as strong.
            if (_controller.Mirror != null) foreach (string scene in new string[] { "day", "evening", "night", "rain" })
            {
                Settings s = With(Looks.Get(Looks.Default), scene == "evening" ? Evening : scene == "night" ? Night : Afternoon);
                if (scene == "rain") s.Weather = "Rain";
                s[P.Reflections] = 0;
                _controller.ShowTest(s, false);
                yield return StartCoroutine(Shoot("game reflections, " + scene, null));
                Color32[] fixedOne = _last;
                Texture2D whole = Copy(_full);
                s = s.Clone();
                s[P.Reflections] = 100;
                _controller.ShowTest(s, false);
                yield return StartCoroutine(Shoot("real reflections, " + scene, fixedOne));
                Judge("real reflections, " + scene, fixedOne, noise);
                FindChange(fixedOne, _last);
                Crop(_full, " in full size");
                Crop(whole, " in full size before");
                Destroy(whole);
                if (_controller.Mirror.Picture == null) Line("  PROBLEM nothing is drawn. The info views keep what was there before.");
                else
                {
                    Texture2D sheet = Reflections.Sheet(_controller.Mirror.Picture);
                    Save(sheet, " mirrored");
                    Destroy(sheet);
                }
                s = s.Clone();
                s[P.ReflectionLight] = 200;
                _controller.ShowTest(s, false);
                yield return StartCoroutine(Shoot("real reflections twice as strong, " + scene, fixedOne));
                Crop();
            }

            foreach (float hour in new float[] { 6.5f, 12f, 18.5f, 21f })
            {
                _controller.ShowTest(Base(hour), false);
                yield return StartCoroutine(Shoot("time " + Params.Get(P.Time).Show(hour), baseDay));
                Judge("time " + Params.Get(P.Time).Show(hour), baseDay, noise);
            }
            foreach (string weather in new string[] { "Clear", "Fog", "Rain" })
            {
                Settings s = day.Clone();
                s.Weather = weather;
                s[P.Overcast] = 100;
                _controller.ShowTest(s, false);
                yield return StartCoroutine(Shoot("weather " + weather, baseDay));
                // Clear looks like the game when the weather is already clear.
                if (weather != "Clear") Judge("weather " + weather, baseDay, noise);
            }
            _controller.ShowTest(day, false);
            // The LUTs that come with the mod, in the light of the recommended preset.
            Settings recommended = With(Looks.Get(Looks.Default), Afternoon);
            recommended[P.ColorTable] = 0;
            _controller.ShowTest(recommended, false);
            yield return StartCoroutine(Shoot("without lut", null));
            Color32[] plain = _last;
            foreach (Luts.Item lut in Luts.Included())
            {
                Settings s = recommended.Clone();
                s.ChooseLut(lut.Key);
                _controller.ShowTest(s, false);
                yield return StartCoroutine(Shoot("lut " + lut.Name, plain));
                Judge("LUT " + lut.Name, plain, noise);
                if (_controller.LutProblem != null) Line("  PROBLEM " + _controller.LutProblem);
            }
            Line("LUTs that come with the mod: " + Luts.Included().Count + " of " + LutPack.All.Length);

            foreach (Luts.Item lut in Luts.Others().GetRange(0, Mathf.Min(8, Luts.Others().Count)))
            {
                Settings s = day.Clone();
                s.ChooseLut(lut.Key);
                _controller.ShowTest(s, false);
                yield return StartCoroutine(Shoot("lut " + (lut.Key.Length == 0 ? "game" : _number.ToString()), baseDay));
                Line("  " + lut.Name + (_controller.LutProblem == null ? "" : "  PROBLEM " + _controller.LutProblem));
            }
            foreach (string quality in new string[] { "Light", "Balanced", "High" })
            {
                Settings s = day.Clone();
                s.Quality = quality;
                _controller.ShowTest(s, false);
                yield return StartCoroutine(Shoot("quality " + quality, baseDay));
                // The base uses High already.
                if (quality == "Light") Judge("quality " + quality, baseDay, noise);
                yield return StartCoroutine(Measure("quality " + quality));
            }

            // Every ground there is, with the recommended preset.
            Settings full = With(Looks.Get(Looks.Default), Afternoon);
            List<string> grounds = new List<string> { Parts.Natural, Parts.Map }, names = new List<string> { Text.NaturalGround, Text.MapGround };
            if (_controller.Ground.Recommended != null) { grounds.Insert(0, Parts.Recommended); names.Insert(0, Text.RecommendedGround); }
            int own = grounds.Count;
            if (ThemePictures.Found != null) foreach (Theme t in ThemePictures.Found) { grounds.Add(t.Key); names.Add(t.Name); }
            Color32[] ours = null;
            if (_controller.Ground.External) Line("Skipping ground choices while Theme Mixer is enabled.");
            for (int i = 0; !_controller.Ground.External && i < grounds.Count; i++)
            {
                Settings s = full.Clone();
                foreach (Part p in Parts.All) s.Take(p, grounds[i]);
                _controller.ShowTest(s, false);
                yield return StartCoroutine(Shoot("ground " + names[i], ours));
                Line("  ready after " + Number(_groundTime) + " s, slowest frame " + Number(_groundFrame * 1000f) + " ms. " + _controller.Ground.State);
                if (_controller.Ground.Broken(grounds[i])) Line("  PROBLEM " + grounds[i] + " cannot be used");
                if (i < own) Save(_full, " whole");
                if (i == 0) { ours = _last; continue; }
                Judge("ground " + names[i], ours, noise);
                if (i == own - 1) FindChange(ours, _last);
                Crop();
            }

            // What each step of "Keep it smooth" saves, and what it costs the picture.
            _controller.ShowTest(full, false);
            yield return StartCoroutine(Shoot("full quality", ours));
            Crop();
            Color32[] best = _last;
            yield return StartCoroutine(Measure("full quality"));
            // Distant trees are small, so the place where they change most is also saved in full size.
            Line("distant trees: " + _controller.TreeState);
            _controller.PlainTrees = true;
            _controller.ShowTest(full, false);
            yield return StartCoroutine(Shoot("distant trees as the game draws them", best));
            Judge("sharp distant trees", best, noise);
            FindChange(best, _last);
            Crop();
            _controller.PlainTrees = false;
            _controller.ShowTest(full, false);
            yield return StartCoroutine(Shoot("distant trees sharp", best));
            Crop();
            Line("textures: " + _controller.TextureState);
            // The same for edges and shadows: first as the game draws them, then ours.
            foreach (P id in new P[] { P.Edges, P.Softness })
            {
                if (!_controller.Has(Params.Get(id))) { Line(Params.Get(id).Name + " is not available"); continue; }
                Settings plainer = full.Clone();
                plainer[id] = 0;
                _controller.ShowTest(plainer, false);
                yield return StartCoroutine(Shoot("full quality without " + Params.Get(id).Name.ToLower(), best));
                FindChange(best, _last);
                Crop();
                _controller.ShowTest(full, false);
                yield return StartCoroutine(Shoot("full quality with " + Params.Get(id).Name.ToLower(), best));
                Crop();
            }
            // Fine detail while the camera turns, and the same view when it has stopped.
            if (_eye != null)
            {
                View still = _view;
                foreach (float speed in new float[] { 0.02f, 0.1f })
                {
                    _spin = speed;
                    yield return StartCoroutine(Shoot("camera turns " + Number(speed) + " degrees per picture", null));
                    _spin = 0f;
                    Crop();
                    Color32[] turned = _last;
                    yield return StartCoroutine(Shoot("camera has stopped", turned));
                    Crop();
                }
                _view = still;
            }
            _controller.ShowTest(full, false);
            for (int lever = 0; lever < Guard.Levers; lever++)
                for (int level = 1; _controller.LowerForTest(lever, level); level++)
                {
                    string name = Steps[lever] + ", step " + level;
                    yield return StartCoroutine(Shoot(name, best));
                    Crop();
                    yield return StartCoroutine(Measure(name));
                }
            _controller.ShowTest(full, false);
            yield return StartCoroutine(Shoot("full quality again", best));
            yield return StartCoroutine(Measure("full quality again"));

            // What it costs the graphics card. That only shows when it has more to do than the processor, so it gets extra work that is always the same.
            yield return StartCoroutine(FindWork());
            if (_work != null)
            {
                _controller.ShowTest(day, true);
                yield return StartCoroutine(Frames(15, 45));
                float game = _median;
                Line("with extra work a frame takes " + Number(game) + " ms, of which " + Number(_waiting * 100f) + " % is waiting");
                _controller.ShowTest(full, false);
                yield return StartCoroutine(Cost("full quality", game));
                if (_controller.Mirror != null)
                {
                    _controller.Mirror.Always = true;
                    yield return StartCoroutine(Cost("full quality with a side of the reflections in every frame", game));
                    _controller.Mirror.Always = false;
                }
                for (int lever = 0; lever < Guard.Levers; lever++)
                    for (int level = 1; _controller.LowerForTest(lever, level); level++) yield return StartCoroutine(Cost(Steps[lever] + ", step " + level, game));
                Settings plainGround = full.Clone();
                foreach (Part p in Parts.All) plainGround.Take(p, Parts.Map);
                plainGround[P.Variety] = 0f;
                _controller.ShowTest(plainGround, false);
                yield return StartCoroutine(Cost("full quality on the map's own ground", game));
                yield return StartCoroutine(Between("our ground against the map's own", full, plainGround));
                yield return StartCoroutine(CostOfSky(full));
                Settings rough = full.Clone();
                rough[P.Edges] = 0;
                _controller.ShowTest(rough, false);
                yield return StartCoroutine(Cost("the game's own smoothing of edges", game));
                Settings light = full.Clone();
                light.Quality = "Light";
                _controller.ShowTest(light, false);
                yield return StartCoroutine(Cost("quality Light", game));
                Settings balanced = full.Clone();
                balanced.Quality = "Balanced";
                _controller.ShowTest(balanced, false);
                yield return StartCoroutine(Cost("quality Balanced", game));
                _turning = true;
                yield return StartCoroutine(Cost("quality Balanced while the camera turns", game));
                foreach (bool old in new bool[] { true, false })
                {
                    _controller.PlainTrees = old;
                    _controller.ShowTest(full, false);
                    yield return StartCoroutine(Cost("full quality while the camera turns, distant trees " + (old ? "as the game draws them" : "sharp"), game));
                }
                _turning = false;
                _controller.ShowTest(day, true);
                yield return StartCoroutine(Cost("the game again", game));
                AddWork(0);
            }
        }

        /// <summary>Does a part of the test that the rest can go on without. Nothing can be caught around a yield, so the steps are taken here.</summary>
        private IEnumerator Try(string what, IEnumerator part)
        {
            for (bool more = true; more;)
            {
                object step = null;
                try
                {
                    more = part.MoveNext();
                    if (more) step = part.Current;
                }
                catch (Exception e)
                {
                    more = false;
                    _errors.Add("The test of " + what + " stopped. " + e);
                }
                if (more) yield return step;
            }
        }

        /// <summary>
        /// Holds a school and a water pipe the way a player does, and counts in how many frames an info view is open. Nothing can be built,
        /// because the tools do not get the mouse while the test keeps it from the city.
        /// </summary>
        private IEnumerator TryTools(Settings day, float noise)
        {
            _tool = ToolsModifierControl.toolController.CurrentTool;
            foreach (bool open in new bool[] { true, false })
            {
                Settings s = day.Clone();
                s[P.ToolViews] = open ? 1 : 0;
                _controller.ShowTest(s, false);
                foreach (bool pipe in new bool[] { false, true })
                {
                    int seen = 0, stopped = _controller.ViewsStopped;
                    if (!Hold(pipe)) continue;
                    for (int i = 0; i < 20; i++) { yield return null; if (InfoManager.instance.CurrentMode != InfoManager.InfoMode.None) seen++; }
                    yield return StartCoroutine(Shoot((pipe ? "a water pipe" : "a school") + (open ? " with" : " without") + " its info view", null));
                    Line("  an info view was open in " + seen + " of 20 frames, kept from opening " + (_controller.ViewsStopped - stopped) + " times" + (seen > 0 == open ? "" : _controller.ToggleItToo || _controller.ViewElsewhere ? ", and another mod decides too" : "  PROBLEM"));
                }
                LetGo();
                for (int i = 0; i < 5; i++) yield return null;
            }
            Color32[] light = null;
            foreach (bool dark in new bool[] { false, true })
            {
                Settings s = day.Clone();
                s[P.DarkInfoViews] = dark ? 1 : 0;
                _controller.ShowTest(s, false);
                InfoManager.instance.SetCurrentMode(InfoManager.InfoMode.Traffic, InfoManager.SubInfoMode.Default);
                yield return StartCoroutine(Shoot(dark ? "dark info view" : "info view", light));
                if (dark) Judge("dark info view", light, noise);
                light = _last;
            }
            LetGo();
            _tool = null;
        }

        private static bool Hold(bool pipe)
        {
            if (pipe)
            {
                NetInfo net = Loaded<NetInfo>(delegate(NetInfo n) { return n.m_netAI is WaterPipeAI; });
                if (net != null) ToolsModifierControl.SetTool<NetTool>().m_prefab = net;
                return net != null;
            }
            BuildingInfo school = Loaded<BuildingInfo>(delegate(BuildingInfo b) { return b.m_buildingAI is SchoolAI; });
            if (school != null) ToolsModifierControl.SetTool<BuildingTool>().m_prefab = school;
            return school != null;
        }

        private static T Loaded<T>(Predicate<T> wanted) where T : PrefabInfo
        {
            for (uint i = 0; i < PrefabCollection<T>.LoadedCount(); i++)
            {
                T info = PrefabCollection<T>.GetLoaded(i);
                if (info != null && wanted(info)) return info;
            }
            return null;
        }

        /// <summary>Closes the info view and gives the player's tool back.</summary>
        private void LetGo()
        {
            if (_tool == null || ToolsModifierControl.toolController == null || !InfoManager.exists) return;
            ToolsModifierControl.toolController.CurrentTool = _tool;
            InfoManager.instance.SetCurrentMode(InfoManager.InfoMode.None, InfoManager.SubInfoMode.Default);
        }

        /// <summary>The shortest day there is, so everything that follows the light has to follow as fast as it ever will.</summary>
        private IEnumerator TryTimeLapse(Settings day)
        {
            Settings s = day.Clone();
            s[P.TimeLapse] = Params.Get(P.TimeLapse).Max;
            _controller.ShowTest(s, false);
            yield return null;
            float hour = _controller.Hour, since = Time.realtimeSinceStartup;
            yield return StartCoroutine(Measure("time lapse"));
            since = Time.realtimeSinceStartup - since;
            hour = Mathf.Repeat(_controller.Hour - hour, 24f);
            float right = since * 24f / (60f * Params.DayLength(s[P.TimeLapse]));
            Line("  " + Number(hour) + " hours went by in " + Number(since) + " s" + (Mathf.Abs(hour - right) > 0.1f * right ? "  PROBLEM, it should be " + Number(right) : ""));
        }

        /// <summary>A few of the skies there are, by day or at night as they are meant, and one of them in the player's own view and over water.</summary>
        private IEnumerator TrySkies(Settings full)
        {
            if (_controller.Skies == null || SkyCards.Found == null || SkyCards.Found.Count == 0) yield break;
            List<SkyFile> all = new List<SkyFile>(SkyCards.Found);
            float grey = 0f;
            for (int i = 0; i < all.Count; i += Mathf.Max(1, all.Count / 8))
            {
                Settings s = full.Clone();
                if (all[i].Night) { s.NightSky = all[i].Key; s[P.Time] = Night; } else s.Sky = all[i].Key;
                yield return StartCoroutine(LookAt(Sky));
                float asked = Time.realtimeSinceStartup, slowest = 0f;
                _controller.ShowTest(s, false);
                yield return null;
                while (_controller.Skies.Busy && Time.realtimeSinceStartup < asked + Patience) { yield return null; slowest = Mathf.Max(slowest, Time.unscaledDeltaTime); }
                asked = Time.realtimeSinceStartup - asked;
                yield return StartCoroutine(Shoot("sky " + all[i].Name, null));
                Save(_full, " whole");
                SkyMeasure like = _controller.Skies.Measured(all[i].Night);
                if (like != null && !all[i].Clouds && !all[i].Night && like.Even > grey) { grey = like.Even; _grey = all[i].Key; }
                string problem = _controller.Skies.Problem(all[i].Night);
                Line("  ready after " + Number(asked) + " s, slowest frame " + Number(slowest * 1000f) + " ms" + (problem == null ? "" : "  PROBLEM " + problem));
            }
            // From the middle of the day to sunset, and then over the city.
            foreach (string place in new string[] { "18:00", "18:45", "sunset", "city", "city, sunset", "water" })
            {
                Settings s = full.Clone();
                s.Sky = place == "city" ? SomeSky() : GoldenSky();
                s[P.Time] = place == "18:00" ? 18f : place == "18:45" ? 18.75f : place.EndsWith("sunset") ? Sunset : Afternoon;
                string at = place == "water" ? River : place.StartsWith("city") ? null : Sky;
                if (s.Sky.Length == 0 || !CanLookAt(at)) continue;
                yield return StartCoroutine(LookAt(at));
                _controller.ShowTest(s, false);
                yield return StartCoroutine(Shoot(at == Sky ? "sky at " + place.Replace(':', '.') : "sky over the " + place, null));
                if (place == "city") yield return StartCoroutine(Measure("a picture of a sky"));
            }
            yield return StartCoroutine(LookAt(null));
        }

        /// <summary>The first sky that is a whole one for the day, or empty.</summary>
        private static string SomeSky()
        {
            SkyFile sky = SkyCards.Found == null ? null : SkyCards.Found.Find(delegate(SkyFile f) { return !f.Clouds && !f.Night; });
            return sky == null ? "" : sky.Key;
        }

        /// <summary>One with golden clouds, which are white while the sun is high.</summary>
        private static string GoldenSky()
        {
            SkyFile sky = SkyCards.Found == null ? null : SkyCards.Found.Find(delegate(SkyFile f) { return !f.Clouds && !f.Night && f.Name.StartsWith("Kloppenheim"); });
            return sky == null ? SomeSky() : sky.Key;
        }

        /// <summary>An error ends a coroutine without a word, so look for it here and still give everything back.</summary>
        private void Update()
        {
            if (_broken || _controller.Failed) { Finish(false); return; }
            // The same keys again end the test. Everything else is held back until then.
            if (Shortcuts.TestPressed && Time.frameCount > _begun + 5) { _stopped = true; Finish(false); return; }
            HoldCamera();
            if (!_turning) return;
            TreesDrawnFrom.SetValue(TreeManager.instance, new Quaternion(0f, 0f, 0f, 0f));
            DecorationRenderer grass = TerrainManager.instance.GetComponent<DecorationRenderer>();
            if (grass != null) GrassDrawnFrom.SetValue(grass, new Quaternion(0f, 0f, 0f, 0f));
        }

        private static FieldInfo PrivateField(Type type) { return type.GetField("m_lastCameraRotation", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic); }

        /// <summary>A mouse at the edge of the screen moves the camera, a click opens something and the game can open a tutorial. All of that spoils the comparison.</summary>
        private void Freeze()
        {
            _guides.TutorialDisabled = true;
            TutorialPanel.Hide();
            _shield = InputShield.Raise();
            CameraController eye = Camera.main == null ? null : Camera.main.GetComponent<CameraController>();
            if (eye == null) return;
            _own = _view = View.Of(eye);
            _eye = eye;
        }

        /// <summary>The game moves its camera after this, so a push can be seen for one frame at most.</summary>
        private void HoldCamera()
        {
            if (_eye == null || _finished) return;
            if (_settling > 0)
            {
                _eye.m_targetAngle = _view.TargetAngle;
                _eye.m_targetSize = _view.TargetSize;
                if (--_settling == 0) _view = _views[_at] = View.Of(_eye);
                return;
            }
            _view.Angle.x += _spin;
            if (_spin != 0f) _view.TargetAngle.x = _view.Angle.x;
            _view.Give(_eye);
        }

        private bool CanLookAt(string at) { return at == null || at == Sky || at == Sun || at == Moon || _places.ContainsKey(at); }

        /// <summary>Finds where the game colors the grass most for fertile land or for trees, rather near than far.</summary>
        /// <param name="anywhere">False when the game keeps the camera over the land of the city.</param>
        private static bool FindSoil(Vector3 from, bool anywhere, bool forest, out Vector3 found)
        {
            const int n = NaturalResourceManager.RESOURCEGRID_RESOLUTION;
            const float size = NaturalResourceManager.RESOURCEGRID_CELL_SIZE;
            NaturalResourceManager.ResourceCell[] cells = NaturalResourceManager.instance.m_naturalResources;
            float best = 0f;
            found = from;
            for (int z = 8; z < n - 8; z++)
                for (int x = 8; x < n - 8; x++)
                {
                    int sum = 0;
                    for (int i = 0; i < 9; i++)
                    {
                        NaturalResourceManager.ResourceCell c = cells[(z + i / 3 - 1) * n + x + i % 3 - 1];
                        sum += forest ? c.m_forest : c.m_fertility;
                    }
                    Vector3 place = new Vector3((x + 0.5f - n / 2) * size, from.y, (z + 0.5f - n / 2) * size), kept = place;
                    float worth = sum / 9f - Vector3.Distance(place, from) / 40f;
                    if (worth <= best) continue;
                    if (!anywhere) GameAreaManager.instance.ClampPoint(ref kept);
                    if (kept != place) continue;
                    best = worth;
                    found = place;
                }
            WaterAt(ref found);
            return best > 0f;
        }

        /// <summary>Finds the middle of the nearest water that fills a good part of the picture.</summary>
        /// <param name="anywhere">False when the game keeps the camera over the land of the city.</param>
        private static bool FindRiver(Vector3 from, bool anywhere, out Vector3 found)
        {
            const float step = 32f, wide = 64f;
            foreach (float deep in new float[] { 4f, 1f })
                // In squares around the place, each larger than the one before, up to 8 km away.
                for (int ring = 0; ring < 250; ring++)
                    for (int side = 0; side < 4; side++)
                        for (int i = -ring; i < Mathf.Max(ring, 1 - ring); i++)
                        {
                            Vector3 way = side == 0 ? new Vector3(i, 0f, ring) : side == 1 ? new Vector3(ring, 0f, -i) : side == 2 ? new Vector3(-i, 0f, -ring) : new Vector3(-ring, 0f, i);
                            found = from + step * way;
                            if (Mathf.Abs(found.x) > 8000f || Mathf.Abs(found.z) > 8000f || WaterAt(ref found) < deep) continue;
                            bool all = true;
                            for (int k = 0; k < 8 && all; k++)
                            {
                                Vector3 near = found + Quaternion.Euler(0f, 45f * k, 0f) * new Vector3(0f, 0f, wide);
                                all = WaterAt(ref near) >= deep;
                            }
                            Vector3 kept = found;
                            if (all && !anywhere) GameAreaManager.instance.ClampPoint(ref kept);
                            if (all && kept == found) return true;
                        }
            found = from;
            return false;
        }

        /// <summary>How deep the water is at a place, which is moved up to its surface.</summary>
        private static float WaterAt(ref Vector3 place)
        {
            float bottom = TerrainManager.instance.SampleRawHeightSmooth(place);
            place.y = TerrainManager.instance.SampleRawHeightSmoothWithWater(place, false, 0f);
            return place.y - bottom;
        }

        /// <summary>Lifts the camera from the ground to the horizon, below the sun or the moon, takes it to water or to a place in the city, or gives back the player's own view.</summary>
        private IEnumerator LookAt(string at)
        {
            if (at == _at || _eye == null) yield break;
            // The light has to be in its place first.
            for (int i = 0; i < 3; i++) yield return null;
            Reflections.Scene light;
            if (at != null && !_views.ContainsKey(at) && _controller.Describe(out light))
            {
                Vector3 d = at == Moon ? light.ToMoon : light.ToSun;
                float across = Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg, high = Mathf.Asin(d.y) * Mathf.Rad2Deg;
                Line("the " + (at == Moon ? "moon" : "sun") + " stands " + Number(high) + " degrees above the horizon");
                Vector3 place;
                bool below = _places.TryGetValue(at, out place), soil = at == Farmland || at == Woods;
                // The horizon stays in the picture too. Water mirrors the sun where it lies as far below the eye as the sun stands above it.
                float up = soil ? -55f : at == River ? -35f : at == Sparkle ? -Mathf.Clamp(high, 12f, 40f) : at == Sky ? 6f : Mathf.Clamp(high - 8f, 0f, 14f);
                _view = _own;
                _view.TargetSize = 200f;
                if (below)
                {
                    _view.TargetPlace = _view.Place = place;
                    _view.TargetHeight = _view.Height = place.y;
                }
                _view.Give(_eye);
                // The game looks down more steeply the farther away its camera is.
                float half = _eye.m_maxTiltDistance * 0.5f, more = _eye.m_freeCamera ? 1f : (half + _view.TargetSize) / half;
                _view.TargetAngle = new Vector2(at == Sky ? across + 180f : at == River || soil ? across + 150f : across, 90f - (90f + up) * more);
                _settling = 30;
            }
            else _view = at == null ? _own : _views.ContainsKey(at) ? _views[at] : _view;
            _at = at;
            // Then everything in view gets its full detail.
            for (int i = 0; i < 60; i++) yield return null;
        }

        private void RestoreCity()
        {
            if (!_paused) return;
            _paused = false;
            if (_simulation != null) _simulation.SimulationPaused = _wasPaused;
            if (_guides != null) _guides.TutorialDisabled = _tutorialsOff;
            if (_eye != null) _own.Give(_eye);
            LetGo();
            if (_shield != null) _shield.Lower();
        }

        private void Finish(bool complete)
        {
            if (_finished) return;
            _finished = true;
            StopAllCoroutines();
            RestoreCity();
            Destroy(this);
            _controller.EndTest();
            _panel.ShowForTest(-1);
            Line("");
            if (!complete) Line("STOPPED EARLY " + (_stopped ? "by the player" : "by an error"));
            Line("NO VISIBLE CHANGE: " + (_silent.Count == 0 ? "none" : string.Join(", ", _silent.ToArray())) + "\nPollution haze and polluted water need pollution. Sprites need bare grass, fertile land or cliffs near the camera, and reflections need water, windows or rain. A sky dims the sun only when it is grey, and signs show nothing when the view has none or another mod hides them. Road edges need two roads close together at different heights.");
            Line("ERRORS: " + _errors.Count);
            foreach (string e in _errors) Line("  " + e);
            try
            {
                File.WriteAllText(Path.Combine(_folder, "report.txt"), _report.ToString());
                Mod.Log("Picture test saved in " + _folder);
            }
            catch (Exception e) { Mod.Log("The report could not be saved. " + e + "\n" + _report); }
            UIView.library.ShowModal<ExceptionPanel>("ExceptionPanel").SetMessage(Text.Name, string.Format(complete ? Text.TestDone : _stopped ? Text.TestEnded : Text.TestStopped, _number, _folder), false);
        }

        /// <summary>The game's own picture at this hour, with its own ground.</summary>
        private static Settings Base(float hour)
        {
            Settings s = new Settings();
            // Grain moves in every picture and would hide small changes.
            s[P.Grain] = 0;
            s.OwnTime = true;
            s[P.Time] = hour;
            foreach (Part p in Parts.All) s.Take(p, Parts.Map);
            return s;
        }

        /// <summary>A preset the way a new player sees it.</summary>
        private static Settings With(Look look, float hour)
        {
            Settings s = Base(hour);
            look.CopyTo(s);
            foreach (Part p in Parts.All) s.Take(p, Parts.Automatic);
            return s;
        }

        /// <summary>The light and weather in which a slider can show what it does, a name for that, or null for a plain day, and what to look at.</summary>
        private Settings Scene(P id, out string name, out string at)
        {
            Settings s = Base(Afternoon);
            name = at = null;
            switch (id)
            {
                case P.DuskWarmth: name = "evening"; s[P.Time] = 19f; break;
                case P.Moon: case P.MoonWarmth: case P.MoonTint: case P.Glow: name = "night"; s[P.Time] = Night; break;
                case P.BlueSky: case P.PaleSky: case P.Haze: case P.Clouds: name = at = Sky; break;
                case P.SunHaze: case P.SunAnisotropy: case P.SunSize: name = at = Sun; s[P.Time] = Evening; break;
                case P.MoonSize: case P.Stars: case P.NightSky: case P.NightWarmth: name = at = Moon; s[P.Time] = Moonrise; break;
                // The game's own haze is patchy and moves with the wind, so there may be none near the camera.
                case P.HazeStart: name = "haze"; at = Sky; s[P.Haze] = 60; break;
                // Size and sensitivity show nothing while there is little glow.
                case P.GlowReach: case P.GlowSense: name = "night with glow"; s[P.Time] = Night; s[P.Glow] = 100; break;
                // The map's own ground stays as it is.
                case P.Variety: name = "recommended ground"; s[P.Variety] = 100; foreach (Part p in Parts.All) s.Take(p, Parts.Recommended); break;
                case P.Fertile: case P.FertileLight: case P.FertileColor: case P.FertileWarmth: name = at = Farmland; foreach (Part p in Parts.All) s.Take(p, Parts.Recommended); break;
                case P.Forest: case P.ForestLight: case P.ForestColor: case P.ForestWarmth: name = at = Woods; foreach (Part p in Parts.All) s.Take(p, Parts.Recommended); break;
                case P.CornerSize: name = "corner shading"; s[P.Corners] = 100; break;
                case P.RoadEdgeStrength: name = "road edges"; s[P.RoadEdges] = 1; break;
                case P.CloudWhite: name = "clouds"; at = Sky; s[P.Clouds] = 170; break;
                case P.SkyShare: case P.SkyTurn: case P.SkyLight: case P.FollowSun: name = "a picture of a sky"; at = Sky; s.Sky = SomeSky(); break;
                case P.Daylight: name = "a golden sky"; at = Sky; s.Sky = GoldenSky(); break;
                // Only a grey sky dims the sun, and on many maps the game has hardly any clouds of its own.
                case P.SkyDims: name = "a grey sky"; at = Sky; s.Sky = _grey ?? SomeSky(); break;
                case P.MovingClouds: name = "a picture of a sky with clouds before it"; at = Sky; s.Sky = SomeSky(); s[P.Clouds] = 170; break;
                case P.NorthernLights: name = "night sky"; at = Sky; s[P.Time] = Night; break;
                case P.Overcast: name = "rain in sunshine"; s.Weather = "Rain"; break;
                case P.Fog: name = "fog"; at = Sky; s.Weather = "Fog"; s[P.Overcast] = 100; break;
                case P.Rain: case P.Reflections: case P.ReflectionLight: name = "rain"; s.Weather = "Rain"; s[P.Overcast] = 100; break;
                case P.Glitter: name = at = Sparkle; s[P.Time] = Evening; s[P.RealWater] = 100; break;
                case P.RealWater: case P.WaterMirror: case P.WaterBlue: case P.WaterLight: case P.ClearWater: case P.DirtyWater: case P.Waves: case P.Foam: name = at = River; s[P.RealWater] = 100; break;
            }
            return s;
        }

        /// <summary>Waits until the ground is painted or loaded and the sky is read, and remembers how long that took.</summary>
        private IEnumerator WaitForGround()
        {
            float asked = Time.realtimeSinceStartup;
            _groundFrame = 0f;
            // The first frame still has the last picture to save.
            yield return null;
            while ((_controller.Ground.Busy || _controller.Skies != null && _controller.Skies.Busy) && Time.realtimeSinceStartup < asked + Patience)
            {
                yield return null;
                _groundFrame = Mathf.Max(_groundFrame, Time.unscaledDeltaTime);
            }
            _groundTime = Time.realtimeSinceStartup - asked;
            if (_controller.Ground.Busy) Line("  PROBLEM the ground was not ready");
        }

        /// <summary>Waits until the game has used the new values, then saves a small copy of the screen.</summary>
        private IEnumerator Shoot(string name, Color32[] against)
        {
            yield return StartCoroutine(WaitForGround());
            // Smooth edges are made of many pictures.
            for (int i = _controller.Settings[P.Edges] > 0f && !_controller.Comparing ? 35 : 5; i > 0; i--) yield return null;
            yield return new WaitForEndOfFrame();
            int tall = Wide * Screen.height / Screen.width;
            if (_full == null || _full.width != Screen.width || _full.height != Screen.height)
            {
                if (_full != null) Destroy(_full);
                _full = new Texture2D(Screen.width, Screen.height, TextureFormat.RGB24, false);
            }
            if (_small == null)
            {
                _small = new Texture2D(Wide, tall, TextureFormat.RGB24, false);
                _shrink = new RenderTexture(Wide, tall, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            }
            _full.ReadPixels(new Rect(0, 0, Screen.width, Screen.height), 0, 0, false);
            _full.Apply(false);
            RenderTexture before = RenderTexture.active;
            Graphics.Blit(_full, _shrink);
            RenderTexture.active = _shrink;
            _small.ReadPixels(new Rect(0, 0, _small.width, _small.height), 0, 0, false);
            _small.Apply(false);
            RenderTexture.active = before;
            _last = _small.GetPixels32();

            _number++;
            string file = _number.ToString("00") + " " + name.Replace(":", ".").Replace("%", "pct").Replace("\u00b0", "deg") + ".jpg";
            foreach (char c in Path.GetInvalidFileNameChars()) file = file.Replace(c, '-');
            File.WriteAllBytes(Path.Combine(_folder, file), _small.EncodeToJPG(80));
            Line(file + (against == null ? "" : "  change " + Number(Difference(against, _last))));
        }

        /// <summary>Finds the part of the picture that differs most, for Crop.</summary>
        private void FindChange(Color32[] a, Color32[] b)
        {
            const int Block = 16;
            int across = _small.width / Block, up = _small.height / Block;
            float[,] sums = new float[across, up];
            for (int y = 0; y < up * Block; y++) for (int x = 0; x < across * Block; x++)
            {
                Color32 p = a[y * _small.width + x], q = b[y * _small.width + x];
                sums[x / Block, y / Block] += Math.Abs(p.r - q.r) + Math.Abs(p.g - q.g) + Math.Abs(p.b - q.b);
            }
            float scale = (float)Screen.width / _small.width * Block, most = -1f;
            int wide = Mathf.Clamp(Mathf.RoundToInt(CropWide / scale), 1, across), tall = Mathf.Clamp(Mathf.RoundToInt(CropTall / scale), 1, up);
            for (int y = 0; y <= up - tall; y++) for (int x = 0; x <= across - wide; x++)
            {
                float sum = 0f;
                for (int j = 0; j < tall; j++) for (int i = 0; i < wide; i++) sum += sums[x + i, y + j];
                if (sum <= most) continue;
                most = sum;
                _cropLeft = Mathf.RoundToInt(x * scale);
                _cropBottom = Mathf.RoundToInt(y * scale);
            }
        }

        /// <summary>Saves the part found by FindChange from the last picture, pixel by pixel.</summary>
        private void Crop() { Crop(_full, " in full size"); }

        private void Crop(Texture2D whole, string name)
        {
            int wide = Mathf.Min(CropWide, whole.width), tall = Mathf.Min(CropTall, whole.height);
            Texture2D part = new Texture2D(wide, tall, TextureFormat.RGB24, false);
            part.SetPixels(whole.GetPixels(Mathf.Min(_cropLeft, whole.width - wide), Mathf.Min(_cropBottom, whole.height - tall), wide, tall));
            Save(part, name);
            Destroy(part);
        }

        private static Texture2D Copy(Texture2D whole)
        {
            Texture2D copy = new Texture2D(whole.width, whole.height, whole.format, false);
            copy.LoadRawTextureData(whole.GetRawTextureData());
            copy.Apply(false);
            return copy;
        }

        /// <summary>Saves something that belongs to the last picture.</summary>
        private void Save(Texture2D t, string name) { File.WriteAllBytes(Path.Combine(_folder, _number.ToString("00") + name + ".jpg"), t.EncodeToJPG(95)); }

        private IEnumerator Measure(string name)
        {
            yield return StartCoroutine(Frames(40, 120));
            Line("frame time, " + name + ": median " + Number(_median) + " ms, p99 " + Number(_p99) + " ms, slowest of 120 " + Number(_slowest) + " ms, waiting for the graphics card " + Number(_waiting * 100f) + " %");
            Line("  " + Drawn());
        }

        private IEnumerator Cost(string name, float game)
        {
            yield return StartCoroutine(Frames(15, 45));
            Line("graphics card, " + name + ": " + (_median < game ? "" : "+") + Number(_median - game) + " ms");
        }

        private IEnumerator CostOfSky(Settings full)
        {
            Settings sky = full.Clone();
            sky.Sky = SomeSky();
            if (_controller.Skies != null && sky.Sky.Length > 0) yield return StartCoroutine(Between("a picture of a sky against the living one", sky, full));
        }

        /// <summary>For what costs less than frames differ by themselves. Both are measured in turn.</summary>
        private IEnumerator Between(string name, Settings one, Settings other)
        {
            float more = 0f;
            for (int i = 0; i < 6; i++)
            {
                _controller.ShowTest(i % 2 == 0 ? one : other, false);
                yield return StartCoroutine(Frames(15, 45));
                more += i % 2 == 0 ? _median : -_median;
            }
            Line("graphics card, " + name + ", three times each: " + (more < 0f ? "" : "+") + Number(more / 3f) + " ms");
        }

        /// <summary>What the game drew in the last frame. Single objects cost the processor most, groups hold up to 16 or a whole area.</summary>
        private static string Drawn()
        {
            IRenderableManager[] managers;
            int count;
            RenderManager.GetManagers(out managers, out count);
            string s = "";
            for (int i = 0; i < count; i++)
            {
                DrawCallData d = managers[i].GetDrawCallData();
                if (d.m_defaultCalls + d.m_lodCalls > 0) s += (s.Length == 0 ? "" : ", ") + managers[i].GetName() + " " + d.m_defaultCalls + " single and " + d.m_lodCalls + " groups";
            }
            return s;
        }

        /// <summary>Adds work until the graphics card is well behind the processor.</summary>
        private IEnumerator FindWork()
        {
            if (_controller.Work == null) yield break;
            yield return StartCoroutine(Frames(15, 45));
            float free = _median;
            for (int times = 8; times < 600; times += times / 2)
            {
                AddWork(times);
                yield return StartCoroutine(Frames(8, 12));
                if (_median > free + 15f) yield break;
            }
        }

        private void AddWork(int times)
        {
            if (_work != null)
            {
                if (_worker != null) _worker.RemoveCommandBuffer(CameraEvent.AfterEverything, _work);
                _work.Release();
                _work = null;
            }
            if (times == 0) return;
            _worker = Camera.main;
            int from = Shader.PropertyToID("_CS1VWorkA"), to = Shader.PropertyToID("_CS1VWorkB");
            _work = new CommandBuffer { name = "CS1_Visuals test" };
            _work.GetTemporaryRT(from, Screen.width, Screen.height, 0, FilterMode.Bilinear, RenderTextureFormat.ARGB32);
            _work.GetTemporaryRT(to, Screen.width, Screen.height, 0, FilterMode.Bilinear, RenderTextureFormat.ARGB32);
            for (int i = 0; i < times; i++) _work.Blit(i % 2 == 0 ? from : to, i % 2 == 0 ? to : from, _controller.Work);
            _work.ReleaseTemporaryRT(from);
            _work.ReleaseTemporaryRT(to);
            _worker.AddCommandBuffer(CameraEvent.AfterEverything, _work);
        }

        private IEnumerator Frames(int skip, int count)
        {
            yield return StartCoroutine(WaitForGround());
            float[] times = new float[count];
            // Without a limit, or every setting looks equally fast.
            _sync = QualitySettings.vSyncCount;
            _limit = Application.targetFrameRate;
            _unlimited = true;
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = -1;
            for (int i = 0; i < skip; i++) yield return null;
            float waited = 0f, all = 0f;
            for (int i = 0; i < count; i++)
            {
                yield return null;
                times[i] = Time.unscaledDeltaTime * 1000f;
                all += times[i];
                waited += _controller.Waited * 1000f;
            }
            Limited();
            Array.Sort(times);
            _median = times[count / 2];
            _p99 = times[(count * 99 - 1) / 100];
            _slowest = times[count - 1];
            _waiting = waited / all;
        }

        private void Limited()
        {
            if (!_unlimited) return;
            _unlimited = false;
            QualitySettings.vSyncCount = _sync;
            Application.targetFrameRate = _limit;
        }

        private void Judge(string name, Color32[] against, float noise)
        {
            if (Difference(against, _last) <= Limit(noise)) _silent.Add(name);
        }

        private static float Limit(float noise) { return Mathf.Max(0.15f, noise * 2f); }

        private static float Difference(Color32[] a, Color32[] b)
        {
            long sum = 0;
            for (int i = 0; i < a.Length; i++) sum += Math.Abs(a[i].r - b[i].r) + Math.Abs(a[i].g - b[i].g) + Math.Abs(a[i].b - b[i].b);
            return sum / (a.Length * 3f);
        }

        private static string Number(float v) { return v.ToString("0.00", CultureInfo.InvariantCulture); }

        private void Line(string s) { _report.AppendLine(s); }
    }

    /// <summary>Keeps mouse and keyboard away from the city the way the game's own messages do, but shows nothing.</summary>
    public class InputShield : MonoBehaviour
    {
        private UIComponent _panel;
        private bool _done;

        public static InputShield Raise()
        {
            UIComponent panel = UIView.GetAView().AddUIComponent(typeof(UIPanel));
            panel.size = Vector2.zero;
            InputShield shield = panel.gameObject.AddComponent<InputShield>();
            shield._panel = panel;
            UIView.PushModal(panel);
            return shield;
        }

        public void Lower()
        {
            _done = true;
            Update();
        }

        private void Update()
        {
            // A message of the game can lie on top, and that one has to go first.
            if (!_done || UIView.GetModalComponent() != _panel) return;
            UIView.PopModal();
            Destroy(gameObject);
        }
    }
}
