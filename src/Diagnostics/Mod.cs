using System;
using System.Reflection;
using ICities;
using UnityEngine;

[assembly: AssemblyTitle("CS1_Visuals.Diagnostics")]
[assembly: AssemblyVersion("0.2.0.0")]

namespace CS1Visuals.Diagnostics
{
    public class Mod : IUserMod
    {
        public const string LogPrefix = "[CS1_Visuals.Diagnostics] ";

        public string Name { get { return "CS1_Visuals Diagnostics"; } }

        public string Description
        {
            get { return "Reads and logs how the game renders. Load a city, then press Ctrl+Shift+D. Changes no settings and saves nothing in your city."; }
        }
    }

    public class Loading : LoadingExtensionBase
    {
        private GameObject _host;

        public override void OnLevelLoaded(LoadMode mode)
        {
            base.OnLevelLoaded(mode);
            try
            {
                DestroyHost();
                _host = new GameObject("CS1_Visuals.Diagnostics");
                _host.AddComponent<Probe>().LoadedAs = mode.ToString();
            }
            catch (Exception e)
            {
                Debug.LogError(Mod.LogPrefix + e);
            }
        }

        public override void OnLevelUnloading()
        {
            DestroyHost();
            base.OnLevelUnloading();
        }

        public override void OnReleased()
        {
            DestroyHost();
            base.OnReleased();
        }

        private void DestroyHost()
        {
            if (_host != null) UnityEngine.Object.Destroy(_host);
            _host = null;
        }
    }
}
