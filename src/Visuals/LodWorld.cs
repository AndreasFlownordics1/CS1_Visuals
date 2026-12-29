using ColossalFramework.UI;
using UnityEngine;

namespace CS1Visuals
{
    /// <summary>
    /// Screenshot mode, additive lights and glass models. In a city the controller runs this.
    /// In the asset editor and the map editor it runs on its own, so those assets still light up.
    /// </summary>
    public class LodWorld : MonoBehaviour
    {
        public static LodWorld Current { get; private set; }
        public static bool Screenshot { get; private set; }
        private static bool _shotHeld;
        private static Color32 _cameraWas;
        private static bool _cameraKnown;
        private static string _tooltipWas;

        public static void BeginEditors()
        {
            if (Current != null) return;
            GameObject host = new GameObject("CS1_Visuals_Lod");
            Current = host.AddComponent<LodWorld>();
            GlassLod.Use(Settings.Load(Controller.FilePath, Mod.Log));
            Additive.Begin();
            GlassLod.Begin();
        }

        public static void EndEditors()
        {
            if (Current == null) return;
            LodWorld world = Current;
            Current = null;
            Additive.End();
            GlassLod.End();
            ClearScreenshot();
            Destroy(world.gameObject);
        }

        /// <summary>Reads Ctrl+. once per press, in a city and in the editors.</summary>
        public static void WatchKeys()
        {
            if (Shortcuts.ScreenshotPressed)
            {
                if (!_shotHeld) { _shotHeld = true; ToggleScreenshot(); }
            }
            else _shotHeld = false;
        }

        public static void ToggleScreenshot()
        {
            Screenshot = !Screenshot;
            ShowScreenshot(Screenshot);
            if (Controller.Current != null) Controller.Current.ScreenshotChanged();
            Mod.Log(Screenshot ? "Screenshot mode on." : "Screenshot mode off.");
        }

        public static void ClearScreenshot()
        {
            if (!Screenshot && !_cameraKnown) return;
            Screenshot = false;
            ShowScreenshot(false);
            _cameraKnown = false;
        }

        private void Update()
        {
            WatchKeys();
            Additive.Tick(SimulationManager.instance.m_currentDayTimeHour, SimulationManager.instance.m_isNightTime);
            Additive.Hold();
            GlassLod.Hold();
        }

        private void OnDestroy()
        {
            if (Current == this) Current = null;
            ClearScreenshot();
        }

        private static void ShowScreenshot(bool on)
        {
            GameObject found = GameObject.Find("Freecamera");
            UIButton button = found == null ? null : found.GetComponent<UIButton>();
            if (button == null) return;
            if (!_cameraKnown) { _cameraWas = button.color; _tooltipWas = button.tooltip; _cameraKnown = true; }
            button.color = on ? new Color32(255, 128, 128, 255) : _cameraWas;
            button.tooltip = on ? Text.ScreenshotOn : _tooltipWas;
        }
    }
}
