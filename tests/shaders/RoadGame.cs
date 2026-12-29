using System;
using CS1Visuals;
using UnityEngine;

// Stand-ins with the game's names, so src/Visuals/RoadMaps.cs itself runs in the Unity editor. The land is made up, but its maps come about like the
// game's: every frame looks at all patches, and only those that a change has reached write to their map.
public class TerrainArea
{
    public int m_minX, m_minZ, m_maxX, m_maxZ;

    public TerrainArea() { Reset(); }

    public void Reset() { m_minX = m_minZ = 10000; m_maxX = m_maxZ = -10000; }

    public void AddArea(int minX, int minZ, int maxX, int maxZ)
    {
        if (minX > maxX || minZ > maxZ) return;
        m_minX = Math.Min(m_minX, minX); m_minZ = Math.Min(m_minZ, minZ);
        m_maxX = Math.Max(m_maxX, maxX); m_maxZ = Math.Max(m_maxZ, maxZ);
    }
}

public class TerrainPatch
{
    public int m_x, m_z, m_rndDetailIndex;
    public Texture2D m_surfaceMapA = new Texture2D(128, 128, TextureFormat.ARGB32, false, true) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
    /// <summary>Whether the city may build here. The map is larger then, from the next frame on.</summary>
    public bool Mine;
    private TerrainArea _changed = new TerrainArea();

    /// <summary>The first cell that the map shows. It reaches 4 cells into the patches around it.</summary>
    private int FromX { get { return 120 * m_x - 4; } }
    private int FromZ { get { return 120 * m_z - 4; } }

    public void Change(int minX, int minZ, int maxX, int maxZ)
    {
        _changed.AddArea(Math.Max(minX, FromX), Math.Max(minZ, FromZ), Math.Min(maxX, FromX + 128), Math.Min(maxZ, FromZ + 128));
    }

    /// <summary>Returns true when something has been written to the map.</summary>
    public bool Refresh()
    {
        TerrainManager land = TerrainManager.instance;
        TerrainArea now = _changed;
        _changed = land.m_tmpSurfaceModified;
        _changed.Reset();
        land.m_tmpSurfaceModified = now;
        int fine = Mine ? 4 : 1, size = 128 * fine;
        if (m_surfaceMapA.width != size) m_surfaceMapA.Resize(size, size, TextureFormat.ARGB32, false);
        m_rndDetailIndex = Mine ? 1 : 0;
        int left = Math.Max(0, (now.m_minX - FromX) * fine), right = Math.Min(size - 1, (now.m_maxX - FromX) * fine + fine - 1);
        int low = Math.Max(0, (now.m_minZ - FromZ) * fine), high = Math.Min(size - 1, (now.m_maxZ - FromZ) * fine + fine - 1);
        if (left > right || low > high) return false;
        for (int z = low; z <= high; z++) for (int x = left; x <= right; x++) m_surfaceMapA.SetPixel(x, z, land.Next());
        m_surfaceMapA.Apply(false);
        return true;
    }
}

public class TerrainManager
{
    public static TerrainManager instance;
    public static bool exists { get { return instance != null; } }
    public TerrainPatch[] m_patches = new TerrainPatch[81];
    public TerrainArea m_tmpSurfaceModified = new TerrainArea();
    private uint _random = 1;

    /// <summary>The city owns the nine patches in the middle, and the whole land waits to be drawn for the first time.</summary>
    public TerrainManager()
    {
        for (int i = 0; i < 81; i++) m_patches[i] = new TerrainPatch { m_x = i % 9, m_z = i / 9, Mine = Math.Abs(i % 9 - 4) < 2 && Math.Abs(i / 9 - 4) < 2 };
        Change(0, 0, 1080, 1080);
    }

    /// <summary>Any slope at all, so every byte comes up.</summary>
    public Color32 Next()
    {
        _random = _random * 1664525 + 1013904223;
        return new Color32((byte)(_random >> 24), (byte)(_random >> 16), (byte)(_random >> 8), (byte)(_random >> 20));
    }

    /// <summary>Something is built, or the land gets another shape. In cells of 16 metres.</summary>
    public void Change(int minX, int minZ, int maxX, int maxZ) { for (int i = 0; i < 81; i++) m_patches[i].Change(minX, minZ, maxX, maxZ); }

    /// <summary>One frame, with our code after each patch as in the game. Returns how many maps the game has written to.</summary>
    public int Frame()
    {
        int written = 0;
        for (int i = 0; i < 81; i++)
        {
            if (m_patches[i].Refresh()) written++;
            RoadMaps.AfterRefresh(m_patches[i]);
        }
        return written;
    }
}

public class SimulationManager
{
    public static readonly SimulationManager instance = new SimulationManager();
    public static bool exists { get { return true; } }
    public void AddAction(Action action) { action(); }
}

public class NetManager
{
    public class Things { public readonly int[] m_buffer = new int[1]; }

    public static readonly NetManager instance = new NetManager();
    public static bool exists { get { return true; } }
    public readonly Things m_nodes = new Things(), m_segments = new Things();
    /// <summary>How many times all roads have been told to ask for their maps again.</summary>
    public int Asked;
    public void UpdateNodeRenderer(ushort node, bool group) { Asked++; }
    public void UpdateSegmentRenderer(ushort segment, bool group) { }
}

namespace CS1Visuals
{
    public static class Patches
    {
        public static bool On;
        public static void Apply() { On = true; }
        public static void Remove() { On = false; }
    }
}
