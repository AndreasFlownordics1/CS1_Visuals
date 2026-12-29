// Based in part on TransparentLODFix.cs in Visibility Control, https://github.com/algernon-A/VisibilityControl
// Copyright (c) algernon (K. Algernon A. Sheppard). MIT license, see THIRD-PARTY.txt.
using System.Collections.Generic;
using UnityEngine;

namespace CS1Visuals
{
    /// <summary>
    /// Buildings and props with glass or other transparent faces. Their LOD models cannot show that, so the full model stays.
    /// The shader is the one the game uses for helicopter rotors.
    /// The game draws LOD models many at a time from the middle of the map, and the shader moves each to its place.
    /// Only the game's building shaders know the places of buildings, and only its prop shaders those of props. With any other shader
    /// the LOD model would stand in the middle of the map, so it is never drawn, however far away the building or prop is.
    /// </summary>
    public static class GlassLod
    {
        private const string Rotors = "Custom/Vehicles/Vehicle/Rotors";
        private static readonly HashSet<BuildingInfo> Buildings = new HashSet<BuildingInfo>();
        private static readonly HashSet<BuildingInfoSub> Subs = new HashSet<BuildingInfoSub>();
        private static readonly HashSet<PropInfo> Props = new HashSet<PropInfo>();
        private static readonly List<Lost> Hidden = new List<Lost>();
        private static Settings _settings;
        private static bool _ready;

        /// <summary>A building or prop whose LOD model would stand in the middle of the map, and the meshes the game would draw there.</summary>
        private class Lost
        {
            public BuildingInfoBase Building;
            public PropInfo Prop;
            private Mesh _one, _four, _eight, _sixteen;

            /// <summary>Without these meshes the game draws nothing. It can make them anew, so this is done again now and then.</summary>
            public void Hide()
            {
                if (Building != null)
                {
                    Take(ref Building.m_lodMeshCombined1, ref _one);
                    Take(ref Building.m_lodMeshCombined4, ref _four);
                    Take(ref Building.m_lodMeshCombined8, ref _eight);
                }
                if (Prop != null)
                {
                    Take(ref Prop.m_lodMeshCombined1, ref _one);
                    Take(ref Prop.m_lodMeshCombined4, ref _four);
                    Take(ref Prop.m_lodMeshCombined8, ref _eight);
                    Take(ref Prop.m_lodMeshCombined16, ref _sixteen);
                }
            }

            public void Show()
            {
                if (Building != null)
                {
                    Give(ref Building.m_lodMeshCombined1, _one);
                    Give(ref Building.m_lodMeshCombined4, _four);
                    Give(ref Building.m_lodMeshCombined8, _eight);
                }
                if (Prop != null)
                {
                    Give(ref Prop.m_lodMeshCombined1, _one);
                    Give(ref Prop.m_lodMeshCombined4, _four);
                    Give(ref Prop.m_lodMeshCombined8, _eight);
                    Give(ref Prop.m_lodMeshCombined16, _sixteen);
                }
            }

            private static void Take(ref Mesh from, ref Mesh kept) { if (from != null) { kept = from; from = null; } }
            private static void Give(ref Mesh to, Mesh kept) { if (to == null) to = kept; }
        }

        public static int Count { get { return Buildings.Count + Subs.Count + Props.Count; } }
        /// <summary>How many LOD models are never drawn.</summary>
        public static int HiddenCount { get { return Hidden.Count; } }

        public static void Begin()
        {
            End();
            PrefabInfo[] all = Resources.FindObjectsOfTypeAll<PrefabInfo>();
            Dictionary<string, int> shaders = new Dictionary<string, int>();
            for (int i = 0; i < all.Length; i++)
            {
                BuildingInfoBase any = all[i] as BuildingInfoBase;
                if (any != null)
                {
                    bool lost = Misplaced(any.m_lodMaterialCombined, "Custom/Buildings/", shaders);
                    if (lost) Hidden.Add(new Lost { Building = any });
                    if (!HasRotors(any.m_material) && !(lost && !IsLight(any.m_mesh))) continue;
                    BuildingInfo building = any as BuildingInfo;
                    if (building != null) { Buildings.Add(building); continue; }
                    BuildingInfoSub sub = any as BuildingInfoSub;
                    if (sub != null) Subs.Add(sub);
                    continue;
                }
                PropInfo prop = all[i] as PropInfo;
                if (prop == null) continue;
                bool lostProp = Misplaced(prop.m_lodMaterialCombined, "Custom/Props/", shaders);
                if (lostProp) Hidden.Add(new Lost { Prop = prop });
                if (HasRotors(prop.m_material) || lostProp && !IsLight(prop.m_mesh)) Props.Add(prop);
            }
            _ready = true;
            Hold();
            Mod.Log("Transparent models without a usable LOD: " + Count + ".");
            string list = "";
            foreach (KeyValuePair<string, int> shader in shaders) list += (list == "" ? "" : ", ") + shader.Key + " " + shader.Value;
            Mod.Log("LOD models that would stand in the middle of the map and are not drawn: " + Hidden.Count + (list == "" ? "." : " (" + list + ")."));
        }

        public static void End()
        {
            foreach (Lost lost in Hidden) lost.Show();
            Hidden.Clear();
            Buildings.Clear();
            Subs.Clear();
            Props.Clear();
            _settings = null;
            _ready = false;
        }

        public static void Use(Settings settings) { _settings = settings; }

        public static bool Holds(PrefabInfo info)
        {
            BuildingInfo building = info as BuildingInfo;
            PropInfo prop = info as PropInfo;
            return building != null && Buildings.Contains(building) || prop != null && Props.Contains(prop);
        }

        /// <summary>Keeps the full model after distances have been set, and LOD models out of the middle of the map.</summary>
        public static void Hold()
        {
            if (!_ready) return;
            foreach (Lost lost in Hidden) lost.Hide();
            Settings s = _settings ?? Settings.Defaults();
            foreach (BuildingInfo building in Buildings) HoldBuilding(building, s);
            foreach (BuildingInfoSub sub in Subs) HoldSub(sub, s);
            foreach (PropInfo prop in Props) HoldProp(prop, s);
        }

        private static void HoldBuilding(BuildingInfo building, Settings s)
        {
            building.m_lodMissing = true;
            float far = BuildingReach(building.m_generatedInfo, s);
            building.m_minLodDistance = building.m_maxLodDistance = far;
        }

        private static void HoldSub(BuildingInfoSub sub, Settings s)
        {
            sub.m_hasLodData = false;
            float far = BuildingReach(sub.m_generatedInfo, s);
            sub.m_minLodDistance = sub.m_maxLodDistance = far;
        }

        private static void HoldProp(PropInfo prop, Settings s)
        {
            if (prop.m_generatedInfo == null || prop.m_generatedInfo.m_triangleArea == 0f || float.IsNaN(prop.m_generatedInfo.m_triangleArea))
                prop.m_maxRenderDistance = s.GlassProps;
            else
                prop.m_maxRenderDistance = Mathf.Min(100000f, Mathf.Sqrt(prop.m_generatedInfo.m_triangleArea) * RenderManager.LevelOfDetailFactor * (s.GlassPropShare / 100f) + s.GlassPropMin);
            if (prop.m_isDecal || prop.m_isMarker) prop.m_lodRenderDistance = 0f;
            else if (prop.m_lodMesh == null) prop.m_lodRenderDistance = prop.m_maxRenderDistance;
            else prop.m_lodRenderDistance = prop.m_maxRenderDistance * (s.GlassPropLod / 100f);
            if (prop.m_effects != null)
            {
                foreach (PropInfo.Effect e in prop.m_effects)
                    if (e.m_effect != null) prop.m_maxRenderDistance = Mathf.Max(prop.m_maxRenderDistance, e.m_effect.RenderDistance());
            }
            prop.m_maxRenderDistance = Mathf.Min(100000f, prop.m_maxRenderDistance);
        }

        private static float BuildingReach(BuildingInfoGen generated, Settings s)
        {
            float far;
            if (generated == null || generated.m_triangleArea == 0f || float.IsNaN(generated.m_triangleArea)) far = s.GlassBuildings;
            else far = Mathf.Sqrt(generated.m_triangleArea) * RenderManager.LevelOfDetailFactor * (s.GlassBuildingLod / 100f) + s.GlassBuildingMin;
            return Mathf.Max(s.GlassBuildings, far);
        }

        /// <summary>Whether the game's LOD model has a shader that does not know where to put it.</summary>
        private static bool Misplaced(Material lod, string family, Dictionary<string, int> shaders)
        {
            if (lod == null || lod.shader == null || lod.shader.name.StartsWith(family, System.StringComparison.Ordinal)) return false;
            int count;
            shaders.TryGetValue(lod.shader.name, out count);
            shaders[lod.shader.name] = count + 1;
            return true;
        }

        /// <summary>Lights get a reach of their own in Additive.</summary>
        private static bool IsLight(Mesh mesh) { return mesh != null && AdditiveProfile.Named(mesh.name); }

        private static bool HasRotors(Material material)
        {
            return material != null && material.shader != null && material.shader.name == Rotors;
        }
    }
}
