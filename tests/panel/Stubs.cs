using System;
using System.Collections.Generic;
using System.IO;
using ColossalFramework.UI;
using UnityEngine;

/// <summary>Stands in for the game's own class. The panel only asks it what time it is.</summary>
public class SimulationManager
{
    public static readonly SimulationManager instance = new SimulationManager();
    public float m_currentDayTimeHour = 14.6f;
}

namespace CS1Visuals
{
    public static class Mod { public static void Log(string text) { Debug.Log("[test] " + text); } }

    public static class Shortcuts { public const string Off = "None"; }

    /// <summary>A mouse the test moves and presses. It hides Unity's class of the same name from the panel.</summary>
    public static class Input
    {
        private static Vector3 _place;
        public static bool Down;
        public static float Wheel;
        /// <summary>A real mouse is always on a whole pixel.</summary>
        public static Vector3 mousePosition { get { return _place; } set { _place = new Vector3(Mathf.Round(value.x), Mathf.Round(value.y), 0f); } }
        public static bool GetMouseButton(int button) { return button == 0 && Down; }
    }

    /// <summary>The size of the picture the test draws, instead of the editor's window.</summary>
    public static class Screen { public static int width, height; }

    /// <summary>Hands the same mouse to the game's own interface code.</summary>
    public class TestMouse : MonoBehaviour, IInputTranslator
    {
        private bool _was, _is;
        private void Update() { _was = _is; _is = Input.Down; }
        public bool GetKeyDown(KeyCode key) { return false; }
        public bool GetKeyUp(KeyCode key) { return false; }
        public float GetAxis(string axis) { return axis.Contains("ScrollWheel") ? Input.Wheel : 0f; }
        public Vector2 GetMousePosition() { return Input.mousePosition; }
        public bool GetMouseButton(int button) { return button == 0 && _is; }
        public bool GetMouseButtonDown(int button) { return button == 0 && _is && !_was; }
        public bool GetMouseButtonUp(int button) { return button == 0 && !_is && _was; }
    }

    /// <summary>The parts of the real controller the panel uses, without a game behind them.</summary>
    public class Controller
    {
        public Settings Settings = Settings.Defaults();
        public Panel Panel;
        public bool Failed, Comparing;
        public bool ExternalDistances, ToggleItToo, BuildAssistToo;
        public bool ViewElsewhere { get { return BuildAssistToo && !ToggleItToo; } }
        /// <summary>The names of parts that are off after an error.</summary>
        public string Stopped;
        public bool Has(Param p)
        {
            if (Stopped != null && p.Group != null && Stopped.Contains(p.Group)) return false;
            return p.Group == Params.Ground || Params.IsOfPart(p.Id) ? !Ground.External : p.Group != Params.Distance || !ExternalDistances;
        }
        public bool Lapsing { get { return Settings.OwnTime && Params.DayLength(Settings[P.TimeLapse]) > 0; } }
        /// <summary>The hour a time lapse has come to.</summary>
        public float LapseHour;
        public float Hour { get { return !Settings.OwnTime ? SimulationManager.instance.m_currentDayTimeHour : Lapsing ? LapseHour : Settings[P.Time]; } }
        public string LutProblem, Overlap, GuardStatus = Text.FullQuality;
        public Ground Ground;
        public Skies Skies;
        public string SkyFolder, SkyCardFolder;
        public string[] SkyPacks;
        public void FindSkies() { if (Skies != null) SkyCards.Search(SkyPacks, SkyFolder); }
        /// <summary>What the panel wanted to show on the Workshop last.</summary>
        public string Opened;
        public const string MapThemesThere = "themes", ThemeMixesThere = "mixes", SkiesThere = "skies", CloudsThere = "clouds";
        public void OpenWorkshop(string what) { Opened = what; }
        public int Changes, Saves;
        private readonly List<Settings> _undo = new List<Settings>();
        private Settings _before;

        public void EveryFrame()
        {
            Ground.Sliders look = Ground.Sliders.Neutral;
            look.Fertile = Settings.SoilOf(Part.Fertile);
            look.Forest = Settings.SoilOf(Part.Forest);
            Ground.Apply(Settings.From, look, true, Comparing);
            Ground.EveryFrame();
            if (Skies == null) return;
            Skies.Show(Settings.Sky, Settings.NightSky, new Skies.Look { Share = 1f }, 512);
            Skies.EveryFrame(1f);
        }

        public bool CanUndo { get { return _undo.Count > 0; } }
        public void Begin(Settings snapshot) { if (_before == null) _before = snapshot; }
        public void Changed() { Changes++; }
        public void Save() { Saves++; }
        public void Compare(bool on) { Comparing = on; }

        public void Commit()
        {
            if (_before != null && !_before.SameChoices(Settings)) _undo.Add(_before);
            _before = null;
        }

        public void Change(Action<Settings> change)
        {
            Begin(Settings.Clone());
            change(Settings);
            Changed();
            Commit();
            Panel.Refresh();
        }

        public void Undo()
        {
            if (_undo.Count == 0) return;
            Settings = _undo[_undo.Count - 1];
            _undo.RemoveAt(_undo.Count - 1);
            Panel.Refresh();
        }
    }

    public static class Luts
    {
        public class Item { public string Key, Name, Help, Packed; }

        public static string Folder { get { return Beside("LUTs"); } }
        public static string Beside(string name) { return Path.Combine(@"..\..\assets", name); }

        public static List<Item> Included()
        {
            List<Item> all = new List<Item>();
            foreach (PackedLut l in LutPack.All) all.Add(new Item { Key = l.Key, Name = l.Name, Help = l.Help, Packed = Folder + "\\" + l.Name });
            return all;
        }

        public static List<Item> Others()
        {
            return new List<Item>
            {
                new Item { Key = "", Name = Text.GameLut }, new Item { Key = "LUTSunny", Name = "Sunny" },
                new Item { Key = "1.Long", Name = "A_Table_From_The_Workshop_With_A_Name_That_Never_Seems_To_End" }
            };
        }

        public static string NameOf(string key)
        {
            Item i = Included().Find(delegate(Item x) { return x.Key == key; }) ?? Others().Find(delegate(Item x) { return x.Key == key; });
            return i == null ? string.Format(Text.MissingLut, key) : i.Name;
        }

        public static Texture2D Read(string file)
        {
            Texture2D t = new Texture2D(2, 2, TextureFormat.ARGB32, false);
            t.wrapMode = TextureWrapMode.Clamp;
            if (File.Exists(file)) t.LoadImage(File.ReadAllBytes(file)); else Debug.LogError("missing picture " + file);
            return t;
        }
    }
}
