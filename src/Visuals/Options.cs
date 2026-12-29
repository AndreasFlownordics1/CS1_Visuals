using System;
using ColossalFramework.UI;
using ICities;
using UnityEngine;

namespace CS1Visuals
{
    /// <summary>Shortcuts the player can choose between.</summary>
    public static class Shortcuts
    {
        public const string Off = "None";
        public static readonly string[] All = { "Ctrl+Shift+V", "Ctrl+Shift+G", "Alt+V", "F8", "F10", Off };

        public static bool Pressed(string name)
        {
            switch (name)
            {
                case "Ctrl+Shift+V": return Input.GetKeyDown(KeyCode.V) && Ctrl && Shift;
                case "Ctrl+Shift+G": return Input.GetKeyDown(KeyCode.G) && Ctrl && Shift;
                case "Alt+V": return Input.GetKeyDown(KeyCode.V) && Input.GetKey(KeyCode.LeftAlt);
                case "F8": return Input.GetKeyDown(KeyCode.F8);
                case "F10": return Input.GetKeyDown(KeyCode.F10);
                default: return false;
            }
        }

        public static bool TestPressed { get { return Input.GetKeyDown(KeyCode.T) && Ctrl && Shift; } }
        /// <summary>With Alt too the picture test shows everything, and without it only what is new.</summary>
        public static bool WholeTest { get { return Input.GetKey(KeyCode.LeftAlt) || Input.GetKey(KeyCode.RightAlt); } }
        /// <summary>Ctrl+. puts the city in screenshot mode, with every model in full.</summary>
        public static bool ScreenshotPressed { get { return Input.GetKeyDown(KeyCode.Period) && Ctrl && !Shift && !Alt; } }

        private static bool Ctrl { get { return Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl); } }
        private static bool Shift { get { return Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift); } }
        private static bool Alt { get { return Input.GetKey(KeyCode.LeftAlt) || Input.GetKey(KeyCode.RightAlt); } }
    }

    /// <summary>The page in the game's own options. It works both in the main menu and in a city.</summary>
    public static class OptionsPage
    {
        private static readonly UISlider[] LodSliders = new UISlider[14];
        private static readonly UILabel[] LodLabels = new UILabel[14];
        private static readonly string[] LodNames = new string[14];
        private static readonly bool[] LodPercent = new bool[14];
        private static readonly bool[] LodZeroIsGame = new bool[14];
        private static bool _showing;

        public static void Build(UIHelperBase helper)
        {
            Settings now = Now();
            UIHelperBase open = helper.AddGroup(Text.OptionsOpen);
            open.AddDropdown(Text.OptionsShortcut, Shortcuts.All, Math.Max(0, Array.IndexOf(Shortcuts.All, now.Shortcut)), delegate(int i) { Edit(delegate(Settings s) { s.Shortcut = Shortcuts.All[i]; }); });
            open.AddCheckbox(Text.OptionsButton, now.ShowButton, delegate(bool on) { Edit(delegate(Settings s) { s.ShowButton = on; }); });
            open.AddButton(Text.OptionsPlaces, delegate { Edit(delegate(Settings s) { s.HasPosition = s.HasButtonPosition = false; }); });
            UIHelperBase lod = helper.AddGroup(Text.OptionsLod);
            Keep(0, lod.AddSlider(Text.OptionsLodTrees, 0f, Settings.MostDistance, 25f, now.LodTrees, delegate(float v) { Edit(delegate(Settings s) { s.LodTrees = v; }); }), Text.OptionsLodTrees, false, true);
            Keep(1, lod.AddSlider(Text.OptionsLodBuildings, 5f, 100f, 5f, now.LodBuildings, delegate(float v) { Edit(delegate(Settings s) { s.LodBuildings = v; }); }), Text.OptionsLodBuildings, true, false);
            Keep(2, lod.AddSlider(Text.OptionsLodRoads, 5f, 100f, 5f, now.LodRoads, delegate(float v) { Edit(delegate(Settings s) { s.LodRoads = v; }); }), Text.OptionsLodRoads, true, false);
            Keep(3, lod.AddSlider(Text.OptionsLodVehicles, 5f, 100f, 5f, now.LodVehicles, delegate(float v) { Edit(delegate(Settings s) { s.LodVehicles = v; }); }), Text.OptionsLodVehicles, true, false);
            Keep(4, lod.AddSlider(Text.OptionsLodProps, 5f, 100f, 5f, now.LodProps, delegate(float v) { Edit(delegate(Settings s) { s.LodProps = v; }); }), Text.OptionsLodProps, true, false);
            Keep(5, lod.AddSlider(Text.OptionsLodPeople, 0f, Settings.MostPeople, 25f, now.LodPeople, delegate(float v) { Edit(delegate(Settings s) { s.LodPeople = v; }); }), Text.OptionsLodPeople, false, true);
            Keep(6, lod.AddSlider(Text.OptionsPeopleMax, 0f, Settings.MostPeople, 25f, now.PeopleMax, delegate(float v) { Edit(delegate(Settings s) { s.PeopleMax = v; }); }), Text.OptionsPeopleMax, false, true);
            Keep(7, lod.AddSlider(Text.OptionsMinBuildings, 0f, Settings.MostSquares, 25f, now.MinBuildings, delegate(float v) { Edit(delegate(Settings s) { s.MinBuildings = v; }); }), Text.OptionsMinBuildings, false, true);
            Keep(8, lod.AddSlider(Text.OptionsMinProps, 0f, Settings.MostDistance, 25f, now.MinProps, delegate(float v) { Edit(delegate(Settings s) { s.MinProps = v; }); }), Text.OptionsMinProps, false, true);
            Keep(9, lod.AddSlider(Text.OptionsMinRoads, 0f, Settings.MostSquares, 25f, now.MinRoads, delegate(float v) { Edit(delegate(Settings s) { s.MinRoads = v; }); }), Text.OptionsMinRoads, false, true);
            Keep(10, lod.AddSlider(Text.OptionsMinVehicles, 0f, Settings.MostVehicles, 25f, now.MinVehicles, delegate(float v) { Edit(delegate(Settings s) { s.MinVehicles = v; }); }), Text.OptionsMinVehicles, false, true);
            Keep(11, lod.AddSlider(Text.OptionsDecalFade, 0f, Settings.MostDistance, 25f, now.DecalFade, delegate(float v) { Edit(delegate(Settings s) { s.DecalFade = v; }); }), Text.OptionsDecalFade, false, true);
            Keep(12, lod.AddSlider(Text.OptionsGlassBuildings, 500f, 100000f, 100f, now.GlassBuildings, delegate(float v) { Edit(delegate(Settings s) { s.GlassBuildings = v; }); }), Text.OptionsGlassBuildings, false, false);
            Keep(13, lod.AddSlider(Text.OptionsGlassProps, 500f, 100000f, 100f, now.GlassProps, delegate(float v) { Edit(delegate(Settings s) { s.GlassProps = v; }); }), Text.OptionsGlassProps, false, false);
            lod.AddButton(Text.OptionsLodReset, delegate { Edit(delegate(Settings s) { s.ResetLod(); }); RefreshLod(); });
            UIHelperBase reset = helper.AddGroup(Text.OptionsReset);
            reset.AddButton(Text.OptionsResetAll, delegate { Edit(delegate(Settings s) { s.ResetChoices(); }); RefreshLod(); });
        }

        /// <summary>The game's slider has no number, so the metres or percent sit in the name.</summary>
        private static void Keep(int index, object made, string name, bool percent, bool zeroIsGame)
        {
            UISlider slider = made as UISlider;
            LodSliders[index] = slider;
            LodNames[index] = name;
            LodPercent[index] = percent;
            LodZeroIsGame[index] = zeroIsGame;
            LodLabels[index] = null;
            if (slider == null) return;
            UIPanel panel = slider.parent as UIPanel;
            if (panel == null) return;
            UILabel label = panel.Find<UILabel>("Label");
            if (label == null) return;
            LodLabels[index] = label;
            Write(index, slider.value);
            slider.eventValueChanged += delegate(UIComponent c, float v) { Write(index, v); };
        }

        private static void Write(int index, float value)
        {
            if (LodLabels[index] == null) return;
            LodLabels[index].text = LodNames[index] + ": " + Text.LodValue(value, LodPercent[index], LodZeroIsGame[index]);
        }

        /// <summary>Reset changes the saved distances. The sliders on the page have to show that too.</summary>
        private static void RefreshLod()
        {
            Settings now = Now();
            float[] values = {
                now.LodTrees, now.LodBuildings, now.LodRoads, now.LodVehicles, now.LodProps, now.LodPeople, now.PeopleMax,
                now.MinBuildings, now.MinProps, now.MinRoads, now.MinVehicles, now.DecalFade, now.GlassBuildings, now.GlassProps
            };
            _showing = true;
            try
            {
                for (int i = 0; i < LodSliders.Length; i++)
                {
                    if (LodSliders[i] != null) LodSliders[i].value = values[i];
                    Write(i, values[i]);
                }
            }
            finally { _showing = false; }
        }

        private static Settings Now()
        {
            return Controller.Current != null && Controller.Current.Settings != null ? Controller.Current.Settings : Settings.Load(Controller.FilePath, Mod.Log);
        }

        private static void Edit(Action<Settings> change)
        {
            if (_showing) return;
            if (Controller.Current != null && Controller.Current.Settings != null) { Controller.Current.Configure(change); return; }
            Settings s = Settings.Load(Controller.FilePath, Mod.Log);
            change(s);
            try { s.Save(Controller.FilePath); }
            catch (Exception e) { Mod.Log("Settings could not be saved. " + e); }
        }
    }
}
