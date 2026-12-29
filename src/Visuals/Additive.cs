// Based in part on ManagedPrefab.cs in Visibility Control, https://github.com/algernon-A/VisibilityControl
// Copyright (c) algernon (K. Algernon A. Sheppard), Quistar (Simon Ueng), aubergine10, Ronyx69. MIT license, see THIRD-PARTY.txt.
using System;
using System.Collections.Generic;
using UnityEngine;

namespace CS1Visuals
{
    /// <summary>
    /// Lights on props, buildings and vehicles that use the additive shader. The mesh name holds when they shine.
    /// LOD models cannot use that shader, so the full model stays visible farther away.
    /// </summary>
    public static class Additive
    {
        private const float Far = 25000f;
        private static readonly List<Light> Lights = new List<Light>();
        private static float _hour = -1f;
        private static bool _night, _ready;

        private class Light
        {
            public PrefabInfo Prefab;
            public AdditiveProfile Profile;
            public float Reach;
            public bool Container;
        }

        public static int Count { get { return Lights.Count; } }

        public static void Begin()
        {
            End();
            Scan();
            _ready = true;
            Tick(HourNow(), NightNow());
            Mod.Log("Additive shader lights: " + Lights.Count + ".");
        }

        public static void End()
        {
            if (_ready)
            {
                foreach (Light light in Lights) Show(light, false);
            }
            Lights.Clear();
            _hour = -1f;
            _ready = false;
        }

        /// <summary>Turns lights on or off when the hour in the picture changes.</summary>
        public static void Tick(float hour, bool night)
        {
            if (!_ready) return;
            if (Math.Abs(hour - _hour) < 0.01f && night == _night) return;
            _hour = hour;
            _night = night;
            foreach (Light light in Lights) Show(light, light.Profile.Lit(hour, night));
        }

        public static bool Holds(PrefabInfo info)
        {
            foreach (Light light in Lights) if (ReferenceEquals(light.Prefab, info)) return true;
            return false;
        }

        /// <summary>Puts the long distances back after the game or the distance sliders have set them anew.</summary>
        public static void Hold()
        {
            if (!_ready) return;
            foreach (Light light in Lights) Reach(light);
        }

        private static void Scan()
        {
            PrefabInfo[] all = Resources.FindObjectsOfTypeAll<PrefabInfo>();
            for (int i = 0; i < all.Length; i++)
            {
                try { Take(all[i]); }
                catch (Exception e) { Mod.Log("An additive shader asset could not be read. " + e.Message); }
            }
        }

        private static void Take(PrefabInfo prefab)
        {
            PropInfo prop = prefab as PropInfo;
            if (prop != null) { TakeMesh(prop, prop.m_mesh, SizeReach(prop.m_generatedInfo == null ? Vector3.one : prop.m_generatedInfo.m_size), false); return; }
            BuildingInfo building = prefab as BuildingInfo;
            if (building != null)
            {
                TakeMesh(building, building.m_mesh, SizeReach(building.m_generatedInfo == null ? Vector3.one : building.m_generatedInfo.m_max), false);
                if (building.m_props == null) return;
                bool any = false;
                foreach (BuildingInfo.Prop p in building.m_props)
                    if (p.m_finalProp != null && p.m_finalProp.m_mesh != null && AdditiveProfile.Named(p.m_finalProp.m_mesh.name)) any = true;
                if (!any) return;
                building.m_maxPropDistance = Mathf.Max(building.m_maxPropDistance, Far);
                Lights.Add(new Light { Prefab = building, Profile = Container(), Reach = Far, Container = true });
                return;
            }
            BuildingInfoSub sub = prefab as BuildingInfoSub;
            if (sub != null) { TakeMesh(sub, sub.m_mesh, SizeReach(sub.m_generatedInfo == null ? Vector3.one : sub.m_generatedInfo.m_max), false); return; }
            VehicleInfoSub vehicle = prefab as VehicleInfoSub;
            if (vehicle != null) TakeMesh(vehicle, vehicle.m_mesh, SizeReach(vehicle.m_generatedInfo == null ? Vector3.one : vehicle.m_generatedInfo.m_size), false);
        }

        private static void TakeMesh(PrefabInfo prefab, Mesh mesh, float reach, bool container)
        {
            if (mesh == null || !AdditiveProfile.Named(mesh.name)) return;
            AdditiveProfile profile;
            if (!AdditiveProfile.TryParse(mesh.name, out profile))
            {
                Mod.Log("The additive shader name cannot be read: " + mesh.name);
                return;
            }
            Light light = new Light { Prefab = prefab, Profile = profile, Reach = reach, Container = container };
            Prepare(light);
            Lights.Add(light);
        }

        private static void Prepare(Light light)
        {
            PropInfo prop = light.Prefab as PropInfo;
            if (prop != null)
            {
                if (prop.m_material != null) prop.m_material.SetFloat("_InvFade", light.Profile.Fade);
                prop.m_lodHasDifferentShader = false;
                return;
            }
            BuildingInfoBase building = light.Prefab as BuildingInfoBase;
            if (building != null)
            {
                if (building.m_material != null) building.m_material.SetFloat("_InvFade", light.Profile.Fade);
                building.m_lodHasDifferentShader = false;
                White(building.m_mesh);
                BuildingInfo main = building as BuildingInfo;
                if (main != null) main.m_lodMissing = true;
                return;
            }
            VehicleInfoSub vehicle = light.Prefab as VehicleInfoSub;
            if (vehicle != null)
            {
                if (vehicle.m_material != null) vehicle.m_material.SetFloat("_InvFade", light.Profile.Fade);
                White(vehicle.m_mesh);
            }
        }

        private static void Show(Light light, bool on)
        {
            Reach(light);
            float intensity = on || light.Container ? light.Profile.Intensity : 0f;
            Material material = MaterialOf(light.Prefab);
            if (material != null) material.SetFloat("_Intensity", intensity);
        }

        private static void Reach(Light light)
        {
            if (light.Container)
            {
                BuildingInfo building = light.Prefab as BuildingInfo;
                if (building != null) building.m_maxPropDistance = Mathf.Max(building.m_maxPropDistance, Far);
                return;
            }
            PropInfo prop = light.Prefab as PropInfo;
            if (prop != null)
            {
                prop.m_lodRenderDistance = prop.m_maxRenderDistance = Mathf.Max(prop.m_maxRenderDistance, light.Reach);
                return;
            }
            BuildingInfoBase buildingBase = light.Prefab as BuildingInfoBase;
            if (buildingBase != null)
            {
                buildingBase.m_minLodDistance = buildingBase.m_maxLodDistance = Mathf.Max(buildingBase.m_maxLodDistance, light.Reach);
                return;
            }
            VehicleInfoSub vehicle = light.Prefab as VehicleInfoSub;
            if (vehicle != null) vehicle.m_lodRenderDistance = vehicle.m_maxRenderDistance = Mathf.Max(vehicle.m_maxRenderDistance, light.Reach);
        }

        private static Material MaterialOf(PrefabInfo prefab)
        {
            PropInfo prop = prefab as PropInfo;
            if (prop != null) return prop.m_material;
            BuildingInfoBase building = prefab as BuildingInfoBase;
            if (building != null) return building.m_material;
            VehicleInfoSub vehicle = prefab as VehicleInfoSub;
            return vehicle == null ? null : vehicle.m_material;
        }

        private static void White(Mesh mesh)
        {
            if (mesh == null) return;
            Color[] colors = new Color[mesh.vertexCount];
            for (int i = 0; i < colors.Length; i++) colors[i] = Color.white;
            mesh.colors = colors;
        }

        private static float SizeReach(Vector3 size) { return (size.x + 30f) * (size.y + 30f) * (size.z + 30f) * 0.1f; }

        private static AdditiveProfile Container()
        {
            AdditiveProfile p = new AdditiveProfile();
            p.Type = AdditiveProfile.Kind.Container;
            p.Intensity = 1f;
            return p;
        }

        private static float HourNow()
        {
            return Controller.Current != null ? Controller.Current.Hour : SimulationManager.instance.m_currentDayTimeHour;
        }

        private static bool NightNow()
        {
            return Controller.Current != null ? Controller.Current.Night : SimulationManager.instance.m_isNightTime;
        }
    }
}
