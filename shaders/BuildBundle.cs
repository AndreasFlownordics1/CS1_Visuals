using UnityEditor;
using UnityEngine;

/// <summary>Runs inside the Unity 5.6.7 editor. build-shaders.ps1 copies it into a temporary project.</summary>
public static class BuildBundle
{
    public static void Run()
    {
        string[] shaders = { "Assets/Corners.shader", "Assets/Sharpen.shader", "Assets/Plumes.shader", "Assets/Shrink.shader", "Assets/Shadows.shader", "Assets/Smooth.shader", "Assets/Ground.shader", "Assets/Mirror.shader", "Assets/Water.shader", "Assets/Sky.shader", "Assets/Depth.shader", "Assets/Roads.shader" };
        foreach (string path in shaders)
        {
            Shader s = AssetDatabase.LoadAssetAtPath<Shader>(path);
            if (s == null || !s.isSupported) { Debug.LogError("Shader failed: " + path); EditorApplication.Exit(2); return; }
        }
        PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.StandaloneWindows64, false);
        PlayerSettings.SetGraphicsAPIs(BuildTarget.StandaloneWindows64, new[] { UnityEngine.Rendering.GraphicsDeviceType.Direct3D11 });
        AssetBundleBuild build = new AssetBundleBuild { assetBundleName = "cs1_visuals", assetNames = shaders };
        AssetBundleManifest made = BuildPipeline.BuildAssetBundles("Out", new[] { build }, BuildAssetBundleOptions.ForceRebuildAssetBundle, BuildTarget.StandaloneWindows64);
        EditorApplication.Exit(made == null ? 3 : 0);
    }
}
