using System;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using UnityEngine;

namespace CS1Visuals
{
    /// <summary>
    /// The two places in the game's code that road edges need: where the maps of the land are written, and where roads are given one.
    /// Only this file knows Harmony, so the rest of the mod can load when Harmony is missing.
    /// </summary>
    public static class Patches
    {
        private const string Id = "cs1.visuals.roadedges";
        /// <summary>As a plain object, so the game can read this type also when Harmony is not there.</summary>
        private static object _harmony;

        public static void Apply()
        {
            if (_harmony != null) return;
            Harmony h = new Harmony(Id);
            try
            {
                Put(h, typeof(TerrainPatch).GetMethod("Refresh"), "AfterRefresh");
                Put(h, typeof(TerrainManager).GetMethod("GetSurfaceMapping"), "AfterMapping");
            }
            catch (Exception)
            {
                h.UnpatchAll(Id);
                throw;
            }
            _harmony = h;
        }

        public static void Remove()
        {
            if (_harmony != null) TakeOff();
            _harmony = null;
        }

        /// <summary>The game calls this 81 times in every frame.</summary>
        public static void AfterRefresh(TerrainPatch __instance) { RoadMaps.AfterRefresh(__instance); }

        public static void AfterMapping(Vector3 worldPos, ref Texture _SurfaceTexA)
        {
            Texture copy = RoadMaps.ForWorld(worldPos);
            if (copy != null) _SurfaceTexA = copy;
        }

        private static void Put(Harmony h, MethodInfo method, string after)
        {
            if (method == null) throw new MissingMethodException("A terrain method for road edges is missing.");
            MethodInfo mine = typeof(Patches).GetMethod(after, BindingFlags.Static | BindingFlags.Public);
            if (mine == null) throw new MissingMethodException(typeof(Patches).Name, after);
            h.Patch(method, null, new HarmonyMethod(mine), null, null);
        }

        /// <summary>For itself, so that a part can stop without a second line in the log when Harmony is not there.</summary>
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void TakeOff() { ((Harmony)_harmony).UnpatchAll(Id); }
    }
}
