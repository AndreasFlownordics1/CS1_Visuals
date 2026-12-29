using System;
using System.Collections.Generic;
using UnityEngine;

// Small stand-ins for Unity and the game, so src/Visuals/Distances.cs, GlassLod.cs and Additive.cs themselves run without either.
// The distances are made up. Only what they depend on is as in the game: its level of detail, and for roads the things beside them.
namespace UnityEngine
{
    public static class Mathf
    {
        public static float Min(float a, float b) { return a < b ? a : b; }
        public static int Min(int a, int b) { return a < b ? a : b; }
        public static float Max(float a, float b) { return a > b ? a : b; }
        public static int Max(int a, int b) { return a > b ? a : b; }
        public static float Max(params float[] all) { float m = all[0]; foreach (float v in all) m = Max(m, v); return m; }
        public static int Clamp(int v, int min, int max) { return Max(min, Min(max, v)); }
        public static float Abs(float v) { return Math.Abs(v); }
        public static float Pow(float a, float b) { return (float)Math.Pow(a, b); }
        public static float Sqrt(float v) { return (float)Math.Sqrt(v); }
    }

    public struct Vector3 { public float x, y, z; public static Vector3 one { get { return new Vector3 { x = 1f, y = 1f, z = 1f }; } } }
    public struct Color { public float r, g, b, a; public static Color white { get { return new Color(); } } }
    public class Shader { public string name = ""; }
    public class Material
    {
        public Shader shader = new Shader();
        public readonly Dictionary<string, float> Numbers = new Dictionary<string, float>();
        public void SetFloat(string name, float value) { Numbers[name] = value; }
    }
    public class Mesh { public string name = ""; public int vertexCount = 4; public Color[] colors; }
    public static class Time { public static float realtimeSinceStartup, fixedDeltaTime = 1f / 60f; }
    public static class LayerMask { public static int NameToLayer(string name) { return 20; } }
    public static class Resources
    {
        public static T[] FindObjectsOfTypeAll<T>() where T : class { return PrefabInfo.All.ConvertAll(delegate(PrefabInfo p) { return p as T; }).ToArray(); }
    }
    public class MonoBehaviour { }
}

namespace ColossalFramework
{
    public class SavedInt
    {
        /// <summary>What the player has chosen in the game's options.</summary>
        public static int Chosen = 2;
        public SavedInt(string name, string file, int usual, bool update) { }
        public int value { get { return Chosen; } }
    }
}

public static class Settings { public const string levelOfDetail = "", gameSettingsFile = ""; }
public static class DefaultSettings { public const int levelOfDetail = 2; }

public class PrefabInfo
{
    public static readonly List<PrefabInfo> All = new List<PrefabInfo>();
    /// <summary>How many times the game has worked out the distances of anything.</summary>
    public static int Refreshed;
    public string name = "";
    public PrefabInfo() { All.Add(this); }
    public virtual void RefreshLevelOfDetail() { Refreshed++; }
    protected static float Factor { get { return RenderManager.LevelOfDetailFactor; } }
}

public static class PrefabCollection<T> where T : PrefabInfo
{
    public static readonly List<T> Loaded = new List<T>();
    public static int LoadedCount() { return Loaded.Count; }
    public static T GetLoaded(uint i) { return Loaded[(int)i]; }
}

public class TreeInfo : PrefabInfo
{
    public float m_lodRenderDistance;
    public override void RefreshLevelOfDetail() { base.RefreshLevelOfDetail(); m_lodRenderDistance = 300f * Factor; }
}

public class EffectInfo { public float Seen; public float RenderDistance() { return Seen; } }
public class PropInfoGen { public float m_triangleArea = 100f; public Vector3 m_size = Vector3.one; }

public class PropInfo : PrefabInfo
{
    public struct Effect { public EffectInfo m_effect; }
    public Mesh m_mesh = new Mesh(), m_lodMesh = new Mesh(), m_lodMeshCombined1 = new Mesh(), m_lodMeshCombined4 = new Mesh(), m_lodMeshCombined8 = new Mesh(), m_lodMeshCombined16 = new Mesh();
    public Material m_material = new Material(), m_lodMaterialCombined = new Material { shader = new Shader { name = "Custom/Props/Prop/Default" } };
    public PropInfoGen m_generatedInfo = new PropInfoGen();
    public Effect[] m_effects;
    public bool m_isDecal, m_isMarker, m_lodHasDifferentShader, m_hasEffects;
    public float m_maxRenderDistance, m_lodRenderDistance, Size = 1f;
    public override void RefreshLevelOfDetail()
    {
        base.RefreshLevelOfDetail();
        m_maxRenderDistance = 200f * Size * Factor;
        m_lodRenderDistance = m_lodMesh == null ? m_maxRenderDistance : 0.25f * m_maxRenderDistance;
        if (m_effects != null) foreach (Effect e in m_effects) m_maxRenderDistance = Math.Max(m_maxRenderDistance, e.m_effect.Seen);
    }
}

public class NetInfo : PrefabInfo
{
    public class Segment { public Mesh m_lodMesh = new Mesh(); public float m_lodRenderDistance; }
    public class Node { public Mesh m_lodMesh = new Mesh(); public float m_lodRenderDistance; }
    public Segment[] m_segments = { new Segment() };
    public Node[] m_nodes = { new Node() };
    public PropInfo Beside;
    public float m_maxPropDistance;
    public override void RefreshLevelOfDetail()
    {
        base.RefreshLevelOfDetail();
        foreach (Segment s in m_segments) s.m_lodRenderDistance = 400f * Factor;
        foreach (Node n in m_nodes) n.m_lodRenderDistance = 400f * Factor;
        m_maxPropDistance = Beside == null ? 0f : Beside.m_maxRenderDistance;
    }
}

public class BuildingInfoGen { public float m_triangleArea = 100f; public Vector3 m_max = Vector3.one; }

public class BuildingInfoBase : PrefabInfo
{
    public Mesh m_mesh = new Mesh(), m_lodMesh = new Mesh(), m_lodMeshCombined1 = new Mesh(), m_lodMeshCombined4 = new Mesh(), m_lodMeshCombined8 = new Mesh();
    public Material m_material = new Material(), m_lodMaterialCombined = new Material { shader = new Shader { name = "Custom/Buildings/Building/Default" } };
    public BuildingInfoGen m_generatedInfo = new BuildingInfoGen();
    public bool m_lodHasDifferentShader;
    public float m_minLodDistance, m_maxLodDistance;
    public override void RefreshLevelOfDetail()
    {
        base.RefreshLevelOfDetail();
        m_minLodDistance = 350f * Factor;
        m_maxLodDistance = 450f * Factor;
    }
}

public class BuildingInfo : BuildingInfoBase
{
    public class Prop { public PropInfo m_finalProp; }
    public class MeshInfo { public BuildingInfoBase m_subInfo; }
    public Prop[] m_props;
    public MeshInfo[] m_subMeshes;
    public bool m_lodMissing;
    /// <summary>The game works this out once, when everything has been loaded.</summary>
    public float m_maxPropDistance;
    public override void RefreshLevelOfDetail() { base.RefreshLevelOfDetail(); if (m_subMeshes != null) foreach (MeshInfo m in m_subMeshes) m.m_subInfo.RefreshLevelOfDetail(); }
}

public class BuildingInfoSub : BuildingInfoBase { public BuildingInfo.MeshInfo[] m_subMeshes; public bool m_hasLodData = true; }

public class VehicleInfoGen { public Vector3 m_size = Vector3.one; }

public class VehicleInfoBase : PrefabInfo
{
    public Mesh m_mesh = new Mesh(), m_lodMesh = new Mesh();
    public Material m_material = new Material();
    public VehicleInfoGen m_generatedInfo = new VehicleInfoGen();
    public float m_maxRenderDistance, m_lodRenderDistance;
    public override void RefreshLevelOfDetail()
    {
        base.RefreshLevelOfDetail();
        m_maxRenderDistance = 700f * Factor;
        m_lodRenderDistance = 0.2f * m_maxRenderDistance;
    }
}

public class VehicleInfo : VehicleInfoBase
{
    public class MeshInfo { public VehicleInfoBase m_subInfo; }
    public MeshInfo[] m_subMeshes;
    public override void RefreshLevelOfDetail() { base.RefreshLevelOfDetail(); if (m_subMeshes != null) foreach (MeshInfo m in m_subMeshes) m.m_subInfo.RefreshLevelOfDetail(); }
}

public class VehicleInfoSub : VehicleInfoBase { }

public class CitizenInfo : PrefabInfo
{
    public float m_maxRenderDistance, m_lodRenderDistance;
    public override void RefreshLevelOfDetail() { base.RefreshLevelOfDetail(); m_lodRenderDistance = 150f * Factor; m_maxRenderDistance = 400f * Factor; }
}

public class TreeManager { public static readonly TreeManager instance = new TreeManager(); public int m_treeLayer = 10; }

public class SimulationManager { public static readonly SimulationManager instance = new SimulationManager(); public float m_currentDayTimeHour = 12f; public bool m_isNightTime; public int FinalSimulationSpeed = 1; public float m_simulationTimeDelta, m_simulationTimeSpeed; }

/// <summary>One square of the city.</summary>
public class RenderGroup
{
    public class MeshLayer { public int m_layer; public float m_maxRenderDistance, m_maxInstanceDistance; public MeshLayer m_nextLayer; }
    public MeshLayer m_layers;
}

public class RenderManager
{
    public static readonly RenderManager instance = new RenderManager();
    public static bool exists { get { return true; } }
    public RenderGroup[] m_groups = new RenderGroup[2025];
    private static int _level = 2;

    public static float LevelOfDetailFactor { get { return Mathf.Pow(2f, (_level - 2) * 0.5f); } }

    /// <summary>The game gives everything its own distances again when this changes.</summary>
    public static int LevelOfDetail
    {
        get { return _level; }
        set
        {
            _level = value;
            foreach (PropInfo p in PrefabCollection<PropInfo>.Loaded) p.RefreshLevelOfDetail();
            foreach (PrefabInfo p in PrefabInfo.All) if (!(p is PropInfo)) p.RefreshLevelOfDetail();
        }
    }

    public RenderManager()
    {
        for (int i = 0; i < m_groups.Length; i += 2)
        {
            RenderGroup.MeshLayer things = new RenderGroup.MeshLayer { m_layer = 20 };
            m_groups[i] = new RenderGroup { m_layers = new RenderGroup.MeshLayer { m_layer = 10, m_nextLayer = things } };
        }
    }

    /// <summary>The game draws these squares anew, and looks up how far away the things in them can be seen.</summary>
    public void UpdateGroups(int layer)
    {
        float far = 0f;
        foreach (PropInfo p in PrefabCollection<PropInfo>.Loaded) far = Mathf.Max(far, p.m_maxRenderDistance);
        foreach (RenderGroup g in m_groups)
            for (RenderGroup.MeshLayer l = g == null ? null : g.m_layers; l != null; l = l.m_nextLayer)
            {
                if (l.m_layer != layer) continue;
                l.m_maxInstanceDistance = l.m_maxRenderDistance = layer == 10 ? 425f : far;
            }
    }
}

namespace CS1Visuals
{
    public static class Mod { public static void Log(string s) { } }

    public class Controller { public static Controller Current; public float Hour = 12f; public bool Night; }

    public static class GameState
    {
        public struct Values
        {
            public Dictionary<P, float> Shares;
            public float Share(P p) { float v; return Shares.TryGetValue(p, out v) ? v : 1f; }
        }
    }
}
