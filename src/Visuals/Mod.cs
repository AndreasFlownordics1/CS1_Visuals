using System;
using System.Reflection;
using ICities;
using UnityEngine;

[assembly: AssemblyTitle("CS1_Visuals")]
[assembly: AssemblyVersion("0.32.3." + CS1Visuals.Mod.Copy)]

namespace CS1Visuals
{
    public class Mod : IUserMod
    {
        /// <summary>
        /// The end of the version. The game takes two files with the same name and version for one, and then only the copy from the Workshop is
        /// there, also when that one is turned off. So the copy that install.ps1 puts in Addons\Mods has a version of its own.
        /// </summary>
#if WORKSHOP
        internal const string Copy = "0";
#else
        internal const string Copy = "1";
#endif

        public string Name { get { return Text.Name; } }
        public string Description { get { return Text.Description; } }

        public void OnSettingsUI(UIHelperBase helper) { OptionsPage.Build(helper); }

        /// <summary>The game calls this when the mod is turned off or its file is replaced while a city is open.</summary>
        public void OnDisabled() { Controller.Stop(); LodWorld.EndEditors(); }

        public static void Log(string message) { Debug.Log("[CS1_Visuals] " + message); }
    }

    public class Loading : LoadingExtensionBase
    {
        public override void OnLevelLoaded(LoadMode mode)
        {
            base.OnLevelLoaded(mode);
            Controller.Stop();
            LodWorld.EndEditors();
            bool city = mode == LoadMode.NewGame || mode == LoadMode.LoadGame || mode == LoadMode.NewGameFromScenario || mode == LoadMode.LoadScenario;
            bool editor = mode == LoadMode.NewAsset || mode == LoadMode.LoadAsset || mode == LoadMode.NewMap || mode == LoadMode.LoadMap;
            if (city) Controller.Begin();
            else if (editor) LodWorld.BeginEditors();
        }

        public override void OnLevelUnloading() { Controller.Stop(); LodWorld.EndEditors(); base.OnLevelUnloading(); }
        public override void OnReleased() { Controller.Stop(); LodWorld.EndEditors(); base.OnReleased(); }
    }

    public class GameTime : ThreadingExtensionBase
    {
        public override void OnUpdate(float realTimeDelta, float simulationTimeDelta)
        {
            if (Controller.Current != null) Controller.Current.AfterGameTime();
        }
    }
}
