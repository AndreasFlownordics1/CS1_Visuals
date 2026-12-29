using System;
using System.Collections.Generic;
using UnityEngine;

// Stand-ins with the game's names, so src/Visuals/DistantTrees.cs itself runs in the Unity editor. They draw at the same moments as the game:
// when the camera has turned, or when a picture is gone.
public class TreeInfo { public Material m_lodMaterial; }

public static class PrefabCollection<T> where T : class
{
    public static List<T> All = new List<T>();
    public static int PrefabCount() { return All.Count; }
    public static T GetPrefab(uint i) { return All[(int)i]; }
}

public class RenderManager
{
    public static RenderManager instance = new RenderManager();
    public Material[] m_groupLayerMaterials = new Material[32];
}

[ExecuteInEditMode]
public class TreeManager : MonoBehaviour
{
    public static TreeManager instance;
    public RenderTexture m_renderDiffuseTexture, m_renderXycaTexture, m_renderShadowTexture;
    public int ID_XYCAMap, ID_ShadowAMap, m_treeLayer = 15;
    /// <summary>Draws all trees: 0 color, 1 directions, 3 shadows.</summary>
    public Action<int> Paint;
    public int Times;
    private Camera _camera;
    private Quaternion _view = Quaternion.identity;
    private int _pass;

    public void Open(Camera camera)
    {
        instance = this;
        _camera = camera;
        ID_XYCAMap = Shader.PropertyToID("_XYCAMap");
        ID_ShadowAMap = Shader.PropertyToID("_ShadowAMap");
        m_renderDiffuseTexture = Picture(512, FilterMode.Trilinear);
        m_renderXycaTexture = Picture(512, FilterMode.Trilinear);
        m_renderShadowTexture = Picture(512, FilterMode.Point);
    }

    public static RenderTexture Picture(int size, FilterMode filter)
    {
        RenderTexture t = new RenderTexture(size, size, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear);
        t.filterMode = filter;
        return t;
    }

    public void BeginRendering(Quaternion view)
    {
        bool turned = Quaternion.Angle(_view, view) > 0.1f, shadows = !m_renderShadowTexture.IsCreated();
        bool color = turned || !m_renderDiffuseTexture.IsCreated(), directions = turned || !m_renderXycaTexture.IsCreated();
        _view = view;
        if (shadows) Draw(m_renderShadowTexture, 3);
        if (directions) Draw(m_renderXycaTexture, 1);
        if (shadows || color) Draw(m_renderDiffuseTexture, 0);
        _camera.targetTexture = null;
    }

    private void Draw(RenderTexture target, int pass)
    {
        _camera.targetTexture = target;
        _pass = pass;
        Times++;
        _camera.Render();
    }

    private void OnPostRender() { if (Paint != null) Paint(_pass); }
}

public class DecorationRenderer : MonoBehaviour { public RenderTexture m_renderDiffuseTexture, m_renderXycaTexture; }
