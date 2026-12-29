using System;
using System.Reflection;
using ColossalFramework.UI;
using UnityEngine;
using Mode = InfoManager.InfoMode;
using Area = DistrictPark.ParkGroup;

namespace CS1Visuals
{
    /// <summary>Calls something in every frame after the game's tools have done their work, and before the game draws the city.</summary>
    public class LateCall : MonoBehaviour
    {
        public Action Run;
        private void LateUpdate() { Run(); }
    }

    /// <summary>
    /// What the game shows on top of the city: signs, names, lines and colors, and the info views that tools open. None of it is saved with a
    /// city. Where the game keeps turning something on and off by itself, it keeps its own value, and ours is there only while a frame is drawn.
    /// </summary>
    public class CityView
    {
        /// <summary>Something the game shows as long as a property of its own is true.</summary>
        private class Sign
        {
            public P Id;
            public Func<bool> Shown;
            public Action<bool> Show;
            public bool Hidden;
        }

        /// <summary>A color that all of the game's shaders can read. The game sets it only when a city opens.</summary>
        private class Ink
        {
            private readonly int _id;
            private readonly Vector4 _ours;
            private Vector4 _own;
            private bool _changed;

            public Ink(string name, Vector4 ours) { _id = Shader.PropertyToID(name); _ours = ours; }

            public void Change(bool on)
            {
                if (on == _changed) return;
                _changed = on;
                if (on) _own = Shader.GetGlobalVector(_id);
                Shader.SetGlobalVector(_id, on ? _ours : _own);
            }
        }

        /// <summary>What an info view turns on that shows in the normal picture too: pipes, lines, tunnels, arrows and the land of parks.</summary>
        private struct Extras
        {
            public bool Pipes, Heating, Tunnels, Arrows;
            public int Lines;
            public Area Areas;
        }

        private static readonly FieldInfo Forced = typeof(ToolBase).GetField("m_forcedInfoMode", BindingFlags.Static | BindingFlags.NonPublic);
        /// <summary>What the game draws districts and parks with.</summary>
        private static readonly FieldInfo Areas = typeof(DistrictManager).GetField("m_areaMaterial", BindingFlags.Instance | BindingFlags.NonPublic);

        private readonly Camera _camera;
        /// <summary>Null when it does not run on this PC.</summary>
        private readonly DistrictLines _lines;
        private readonly UIView _ui = UIView.GetAView();
        private readonly ToolController _tools = ToolsModifierControl.toolController;
        private readonly LateCall _after;
        private readonly int _buildings = 1 << LayerMask.NameToLayer("Buildings");
        private readonly Ink[] _grid = { new Ink("_ZoneEdgeColor", Vector4.zero), new Ink("_ZoneEdgeColorInfo", Vector4.zero), new Ink("_ZoneEdgeColorOccupied", Vector4.zero), new Ink("_ZoneEdgeColorOccupiedInfo", Vector4.zero) };
        private readonly Ink[] _fill = { new Ink("_ZoneFillColor", Vector4.zero), new Ink("_ZoneFillColorInfo", Vector4.zero) };
        private readonly Ink _objects = new Ink("_InfoObjectColor", new Color(0.27f, 0.27f, 0.27f, 0f).linear);
        private readonly Sign[] _signs =
        {
            new Sign { Id = P.ProblemIcons, Shown = delegate { return NotificationManager.instance.NotificationsVisible; }, Show = delegate(bool on) { NotificationManager.instance.NotificationsVisible = on; } },
            new Sign { Id = P.Borders, Shown = delegate { return GameAreaManager.instance.BordersVisible; }, Show = delegate(bool on) { GameAreaManager.instance.BordersVisible = on; } },
            new Sign { Id = P.RoadNames, Shown = delegate { return NetManager.instance.RoadNamesVisible; }, Show = delegate(bool on) { NetManager.instance.RoadNamesVisible = on; } },
            new Sign { Id = P.DistrictNames, Shown = delegate { return DistrictManager.instance.NamesVisible; }, Show = delegate(bool on) { DistrictManager.instance.NamesVisible = on; } }
        };

        private Settings _settings;
        /// <summary>True while Build Assist decides what the city shows. District lines still keep their color off the sky.</summary>
        private bool _left;
        private ToolBase _tool;
        /// <summary>What the tool is about to build.</summary>
        private PrefabInfo _what;
        private bool _noBuildings, _noText, _noSizes, _cleaned;
        /// <summary>True from after the tools until the city is drawn, and then the game's own values during that time.</summary>
        private bool _held;
        private bool _contours, _zones, _districts, _parks;
        private Color _valid, _validInfo;
        /// <summary>The info view that the tool would have, and the one that something of is shown for.</summary>
        private Mode _asked, _shown;
        private int _askedPart, _shownPart;
        /// <summary>An info view that was open with this tool, but not because the tool asked for it.</summary>
        private Mode _foreign;

        /// <param name="depth">Our own shader for the lines around districts, or null.</param>
        /// <param name="run">Has to call AfterTools.</param>
        public CityView(GameObject host, Camera camera, Shader depth, Action run)
        {
            _camera = camera;
            if (Areas != null) _lines = DistrictLines.Create(camera, depth);
            _after = host.AddComponent<LateCall>();
            _after.Run = run;
        }

        /// <summary>For the report of the picture test: how often a tool has been kept from opening an info view.</summary>
        public int Stopped { get; private set; }

        /// <summary>Gives the signs, names and lines to Build Assist, or takes them back. District lines stay here either way.</summary>
        public void LeaveTo(bool other)
        {
            if (other == _left) return;
            _left = other;
            if (other) GiveBackFlags();
        }

        public void Set(Settings s)
        {
            _settings = s;
            if (_left) return;
            Paint();
            bool text = s[P.ToolText] == 0f, sizes = s[P.ToolSizes] == 0f;
            if (text == _noText && sizes == _noSizes) return;
            _noText = text;
            _noSizes = sizes;
            // The game makes the second one as a copy of the first when it needs it, so both are always set.
            Fade(ToolBase.extraInfoLabel, sizes);
            Fade(ToolBase.cursorInfoLabel, text);
        }

        private static void Fade(UILabel label, bool hide) { if (label != null) label.opacity = hide ? 0f : 1f; }

        private void Paint()
        {
            // Whoever draws zones has to see them.
            bool zoning = _tool is ZoneTool;
            foreach (Ink i in _grid) i.Change(_settings[P.ZoneGrid] == 0f && !zoning);
            foreach (Ink i in _fill) i.Change(_settings[P.ZoneColors] == 0f && !zoning);
            _objects.Change(_settings[P.DarkInfoViews] > 0f);
        }

        /// <summary>Call in Update, when a click has chosen another tool and that tool has not done anything yet.</summary>
        public void BeforeTools()
        {
            if (_left) return;
            ToolBase tool = _tools.CurrentTool;
            PrefabInfo what = What(tool);
            bool other = !ReferenceEquals(tool, _tool);
            if (!other && ReferenceEquals(what, _what)) return;
            _tool = tool;
            _what = what;
            // The game does not ask twice for the same view, not even for another tool or to see another part of it.
            if (_asked != Mode.None && InfoManager.instance.NextMode == Mode.None) ToolBase.OverrideInfoMode = false;
            if (!other) return;
            _asked = Mode.None;
            // Scripts run in the order they were turned on, and the new tool was turned on a moment ago.
            _after.enabled = false;
            _after.enabled = true;
            Paint();
        }

        private static PrefabInfo What(ToolBase tool)
        {
            BuildingTool building = tool as BuildingTool;
            if (!ReferenceEquals(building, null)) return building.m_prefab;
            NetTool net = tool as NetTool;
            if (!ReferenceEquals(net, null)) return net.m_prefab;
            TransportTool line = tool as TransportTool;
            return ReferenceEquals(line, null) ? null : line.m_prefab;
        }

        public void AfterTools()
        {
            if (_left || _settings == null) return;
            InfoManager info = InfoManager.instance;
            // It is off in the free camera and in the game's cinematic one.
            bool interfaceShown = _ui.enabled, junctions = info.CurrentMode == Mode.TrafficRoutes && (int)info.CurrentSubMode == 1;
            foreach (Sign s in _signs)
            {
                // The view for traffic lights and stop signs is made of the same signs as the problems.
                if (_settings[s.Id] == 0f && !(s.Id == P.ProblemIcons && junctions))
                {
                    s.Hidden = true;
                    if (s.Shown()) s.Show(false);
                }
                else if (s.Hidden)
                {
                    s.Hidden = false;
                    s.Show(interfaceShown);
                }
            }
            HideBuildings(_settings[P.Buildings] == 0f && interfaceShown);
            StopViews(info);
            Hold(interfaceShown);
        }

        private void HideBuildings(bool hide)
        {
            if (hide && (_camera.cullingMask & _buildings) != 0) _camera.cullingMask &= ~_buildings;
            else if (!hide && _noBuildings) _camera.cullingMask |= _buildings;
            _noBuildings = hide;
        }

        /// <summary>Takes back the info view that a tool has just asked for, before the game opens it. One that the player opens stays.</summary>
        private void StopViews(InfoManager info)
        {
            bool stop = _settings[P.ToolViews] == 0f;
            if (info.NextMode == Mode.None) _foreign = Mode.None;
            if (stop && info.NextMode != Mode.None && !ToolBase.OverrideInfoMode && AskedByTool(info.NextMode))
            {
                _asked = info.NextMode;
                _askedPart = (int)info.NextSubMode;
                // To the tool this looks as if the player had closed the view, so it does not ask again.
                ToolBase.OverrideInfoMode = true;
                info.SetCurrentMode(Mode.None, InfoManager.SubInfoMode.Default);
                Stopped++;
            }
            else if (!ToolBase.OverrideInfoMode) _asked = Mode.None;
            else if (!stop && _asked != Mode.None)
            {
                _asked = Mode.None;
                ToolBase.OverrideInfoMode = false;
            }
            // In an info view the game sets all of this by itself.
            if (info.CurrentMode != Mode.None) { _shown = Mode.None; return; }
            if (_shown == _asked && (_shown == Mode.None || _shownPart == _askedPart)) return;
            Give(Of(_asked, _askedPart));
            _shown = _asked;
            _shownPart = _askedPart;
        }

        /// <summary>Only these tools open info views. While one of them is in use, another mod can open a view too.</summary>
        private bool AskedByTool(Mode mode)
        {
            if (mode == _foreign || !(_tool is BuildingTool || _tool is NetTool || _tool is TransportTool || _tool is DistrictTool)) return false;
            if (Forced == null || (Mode)Forced.GetValue(null) == mode) return true;
            _foreign = mode;
            return false;
        }

        private static Extras Of(Mode mode, int part)
        {
            Extras e = new Extras();
            switch (mode)
            {
                case Mode.Water: e.Pipes = true; break;
                case Mode.Heating: e.Heating = true; break;
                case Mode.Underground: if (part == 1) e.Pipes = true; else e.Tunnels = true; break;
                case Mode.Transport: e.Lines = -35969; e.Tunnels = e.Arrows = true; if (part == 1) e.Areas = Area.Airport; break;
                case Mode.EscapeRoutes: e.Lines = 128; e.Tunnels = e.Arrows = true; break;
                case Mode.Tours: e.Lines = 3072; e.Tunnels = e.Arrows = true; break;
                case Mode.Fishing: e.Lines = 32768; break;
                case Mode.Traffic: e.Tunnels = true; break;
                case Mode.Education: if (part >= 2) e.Areas = Area.Campus; break;
                case Mode.Entertainment: if (part % 2 == 0) e.Areas = Area.ParkLife; break;
                case Mode.Industry: e.Areas = Area.Industry; break;
                case Mode.ServicePoint: e.Areas = Area.PedestrianZone; break;
            }
            return e;
        }

        private static void Give(Extras e)
        {
            TransportManager.instance.LinesVisible = e.Lines;
            TransportManager.instance.TunnelsVisibleInfo = e.Tunnels;
            NetManager.instance.RenderDirectionArrowsInfo = e.Arrows;
            WaterManager.instance.WaterMapVisible = e.Pipes;
            WaterManager.instance.HeatingMapVisible = e.Heating;
            DistrictManager.instance.ParksInfoVisible = e.Areas != Area.None;
            DistrictManager.instance.ParkGroupsInfoVisible = e.Areas;
        }

        private void Hold(bool interfaceShown)
        {
            // Only for a frame in which the city was not drawn.
            AfterDrawing();
            bool colors = _settings[P.ToolColors] > 0f;
            if (colors && _settings[P.Contours] == Params.AsGame && _settings[P.Zones] == Params.AsGame && _settings[P.Districts] == Params.AsGame) return;
            _held = true;
            TerrainManager terrain = TerrainManager.instance;
            DistrictManager land = DistrictManager.instance;
            terrain.RenderTopography = Choose(P.Contours, _contours = terrain.RenderTopography, interfaceShown, false);
            terrain.RenderZones = Choose(P.Zones, _zones = terrain.RenderZones, interfaceShown, _tool is ZoneTool);
            bool drawing = _tool is DistrictTool;
            land.DistrictsVisible = Choose(P.Districts, _districts = land.DistrictsVisible, interfaceShown, drawing);
            land.ParksVisible = Choose(P.Districts, _parks = land.ParksVisible, interfaceShown, drawing);
            _valid = _tools.m_validColor;
            _validInfo = _tools.m_validColorInfo;
            if (colors) return;
            _tools.m_validColor.a = 0f;
            _tools.m_validColorInfo.a = 0f;
        }

        /// <summary>Call right before the city is drawn, when the game has decided what to show in this frame.</summary>
        public void BeforeDrawing()
        {
            if (_lines == null) return;
            DistrictManager land = DistrictManager.instance;
            Clean(land.DistrictsVisible || land.ParksVisible || land.DistrictsInfoVisible || land.ParksInfoVisible);
            if (_cleaned) _lines.BeforeDrawing();
        }

        private void Clean(bool on)
        {
            if (on == _cleaned) return;
            _cleaned = on;
            Material areas = (Material)Areas.GetValue(DistrictManager.instance);
            if (on) _lines.Begin(ref areas); else _lines.End(ref areas);
            Areas.SetValue(DistrictManager.instance, areas);
        }

        private bool Choose(P id, bool game, bool interfaceShown, bool needed)
        {
            float choice = _settings[id];
            return needed || choice == Params.AsGame ? game : choice == Params.Always && interfaceShown;
        }

        /// <summary>
        /// Gives the game its own values back. Call as soon as the city is drawn: the game looks at the keys right after that, and then a tool
        /// can already set some of them to something else.
        /// </summary>
        public void AfterDrawing()
        {
            if (!_held) return;
            _held = false;
            TerrainManager.instance.RenderTopography = _contours;
            TerrainManager.instance.RenderZones = _zones;
            DistrictManager.instance.DistrictsVisible = _districts;
            DistrictManager.instance.ParksVisible = _parks;
            bool hidden = _tools.m_validColor.a == 0f && _valid.a > 0f;
            _tools.m_validColor = _valid;
            _tools.m_validColorInfo = _validInfo;
            // The numbers along a road have the same color, and they have a switch of their own.
            if (!hidden || !(_tool is NetTool) || ToolBase.extraInfoLabel == null || ToolBase.extraInfoLabel.textColor.a > 0) return;
            ToolBase.extraInfoLabel.textColor = InfoManager.instance.CurrentMode == Mode.None ? _valid : _validInfo;
        }

        public void Restore()
        {
            _after.enabled = false;
            try { Undo(); }
            finally { if (_lines != null) _lines.Destroy(); }
        }

        private void Undo()
        {
            GiveBackFlags();
            if (_lines != null) Clean(false);
        }

        /// <summary>Puts back what this class had changed on top of the city. The lines around districts stay as they are.</summary>
        private void GiveBackFlags()
        {
            // While the game closes, some of its managers are gone already. Asking for one would make a new one.
            if (!InfoManager.exists || !NotificationManager.exists || !GameAreaManager.exists || !NetManager.exists || !DistrictManager.exists || !TransportManager.exists || !WaterManager.exists || !TerrainManager.exists) return;
            AfterDrawing();
            bool interfaceShown = _ui != null && _ui.enabled;
            foreach (Sign s in _signs) if (s.Hidden) { s.Hidden = false; s.Show(interfaceShown); }
            if (_camera != null) HideBuildings(false);
            foreach (Ink i in _grid) i.Change(false);
            foreach (Ink i in _fill) i.Change(false);
            _objects.Change(false);
            if (_noText || _noSizes) { Fade(ToolBase.extraInfoLabel, false); Fade(ToolBase.cursorInfoLabel, false); }
            _noText = _noSizes = false;
            if (_shown != Mode.None && InfoManager.instance.CurrentMode == Mode.None) Give(new Extras());
            if (_asked != Mode.None) ToolBase.OverrideInfoMode = false;
            _shown = _asked = Mode.None;
        }
    }
}
