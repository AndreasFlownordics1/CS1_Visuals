using System;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

// Small stand-ins for the game, so src/Visuals/Effects.cs itself runs in the Unity editor.
namespace ColossalFramework.Plugins
{
    public class PluginManager
    {
        public class PluginInfo { public string modPath; }
        public static PluginManager instance = new PluginManager();
        public PluginInfo FindPluginInfo(Assembly a) { return new PluginInfo { modPath = Path.GetFullPath("Bundle") }; }
    }
}
public class InfoManager
{
    public enum InfoMode { None }
    public static InfoManager instance = new InfoManager();
    public InfoMode CurrentMode { get { return InfoMode.None; } }
}
public class CameraController : MonoBehaviour { public Behaviour m_SMAA; }
/// <summary>Draws like the game: into a picture of its own after the city, which then lies on top of the finished picture.</summary>
[ExecuteInEditMode]
public class OverlayEffect : MonoBehaviour
{
    public Material Draw, Mix;
    public Mesh Shape;
    public Vector3[] Places = new Vector3[0];
    public Vector3 Number, Seen;
    public System.Action First;
    private RenderTexture m_overlayRGBA;
    private void OnPostRender()
    {
        m_overlayRGBA = RenderTexture.GetTemporary(RenderTexture.active.width, RenderTexture.active.height, 0, RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Linear);
        Graphics.SetRenderTarget(m_overlayRGBA.colorBuffer, Graphics.activeDepthBuffer);
        GL.Clear(false, true, Color.clear);
        if (First != null) First();
        Seen = GetComponent<Camera>().WorldToScreenPoint(Number);
        foreach (Vector3 p in Places) if (Draw.SetPass(0)) Graphics.DrawMeshNow(Shape, p, Quaternion.identity);
        Graphics.SetRenderTarget(null);
    }
    private void OnRenderImage(RenderTexture source, RenderTexture destination)
    {
        Mix.SetTexture("_Over", m_overlayRGBA);
        Graphics.Blit(source, destination, Mix);
        RenderTexture.ReleaseTemporary(m_overlayRGBA);
        m_overlayRGBA = null;
    }
}
namespace ColossalFramework
{
    public class FilmGrainEffect : MonoBehaviour { public bool m_MapToScreen; public float m_Scale = 1f, m_Amount = 0.5f, m_AmountScalar, m_MiddleRange = 0.5f; public Texture m_FilmGrainTexture; }
}
namespace CS1Visuals
{
    public static class Mod { public static void Log(string s) { Debug.Log("[test] " + s); } }
    public static class GameState
    {
        public struct Values
        {
            public float Corners, Size, Sharp, Soft, Edges;
            public float this[P p] { get { return p == P.Corners ? Corners : p == P.CornerSize ? Size : p == P.Softness ? Soft : p == P.Edges ? Edges : Sharp; } }
            public float Share(P p) { return this[p] / 100f; }
        }
    }

    /// <summary>Dynamic resolution works like this: the game's camera is off, and an empty camera draws with it by hand.</summary>
    [ExecuteInEditMode]
    public class DrawsByHand : MonoBehaviour
    {
        public Camera City;
        public RenderTexture Large;
        private void OnRenderImage(RenderTexture source, RenderTexture destination)
        {
            RenderTexture before = City.targetTexture;
            City.targetTexture = Large;
            City.Render();
            City.targetTexture = before;
            Graphics.Blit(Large, destination);
        }
    }

    public static class EffectsTest
    {
        private static Camera _camera;
        private static Effects _effects;
        private static string _report = "";

        public static void Run()
        {
            int code = 0;
            try { Test(); } catch (Exception e) { _report += "EXCEPTION " + e; code = 4; }
            File.WriteAllText("test.txt", _report);
            EditorApplication.Exit(code);
        }

        private static void Test()
        {
            _report += SystemInfo.graphicsDeviceType + " " + SystemInfo.graphicsDeviceName + "\n";
            GraphicsSettings.SetShaderMode(BuiltinShaderType.ScreenSpaceShadows, BuiltinShaderMode.UseBuiltin);
            GraphicsSettings.SetCustomShader(BuiltinShaderType.ScreenSpaceShadows, Shader.Find("Hidden/Internal-ScreenSpaceShadows"));
            Box(new Vector3(0, -0.5f, 0), new Vector3(400, 1, 400), new Color(0.5f, 0.5f, 0.5f));
            System.Random random = new System.Random(3);
            for (int x = -4; x <= 4; x++) for (int z = -4; z <= 4; z++)
            {
                float h = 5 + 20 * (float)random.NextDouble();
                Box(new Vector3(x * 24, h / 2, z * 24), new Vector3(15, h, 15), new Color(0.6f, 0.45f + 0.03f * x, 0.45f + 0.03f * z));
            }
            GameObject sun = new GameObject("sun"); sun.transform.rotation = Quaternion.Euler(50, 30, 0);
            Light l = sun.AddComponent<Light>(); l.type = LightType.Directional; l.shadows = LightShadows.Soft;
            GameObject c = new GameObject("camera"); c.transform.position = new Vector3(0, 60, -110); c.transform.rotation = Quaternion.Euler(28, 0, 0);
            _camera = c.AddComponent<Camera>(); _camera.fieldOfView = 45; _camera.farClipPlane = 5000; _camera.nearClipPlane = 1;
            _camera.hdr = true; _camera.renderingPath = RenderingPath.DeferredLighting; _camera.backgroundColor = new Color(0.5f, 0.7f, 0.9f); _camera.clearFlags = CameraClearFlags.SolidColor;
            _camera.targetTexture = new RenderTexture(1600, 900, 24);
            // Stands in for the game's own smoothing of edges, and its film grain.
            Behaviour edges = c.AddComponent<FlareLayer>();
            CameraController controller = c.AddComponent<CameraController>(); controller.m_SMAA = edges;
            ColossalFramework.FilmGrainEffect film = c.AddComponent<ColossalFramework.FilmGrainEffect>(); film.m_FilmGrainTexture = Dots();
            _effects = Effects.Load(_camera);
            _report += "loaded " + (_effects != null) + "\n";
            if (_effects == null) return;
            Color32[] none = Shot("1-off", 0, 6, 0);
            Compare("off again", none, Shot("1-off-again", 0, 6, 0));
            Compare("corners", none, Shot("2-corners", 100, 6, 0));
            Compare("corners wide", none, Shot("3-corners-wide", 100, 20, 0));
            Compare("sharp", none, Shot("4-sharp", 0, 6, 100));
            Compare("both", none, Shot("5-both", 60, 6, 35));
            Compare("off after", none, Shot("6-off-after", 0, 6, 0));
            _report += "soft shadows " + _effects.Has(P.Softness) + ", smooth edges " + _effects.Has(P.Edges) + "\n";
            Compare("soft shadows", none, Shot("8-soft", 0, 6, 0, 35, 0));
            Compare("off after soft shadows", none, Shot("8-soft-off", 0, 6, 0));
            Compare("smooth edges", none, Shot("9-edges", 0, 6, 0, 0, 100));
            _report += "the game's own smoothing is hidden: " + (controller.m_SMAA == null && !edges.enabled) + ", and the lens is put back: " + Straight() + "\n";
            Color32[] all = Shot("9-everything", 60, 8, 35, 35, 100);
            Compare("everything", none, all);
            film.m_AmountScalar = 0.4f;
            Compare("film grain on top", all, Shot("9-grain", 60, 8, 35, 35, 100, 1));
            _report += "the game's own grain is off meanwhile: " + (film.m_AmountScalar == 0f) + "\n";
            Compare("off after edges", none, Shot("9-edges-off", 0, 6, 0));
            _report += "the game has its own smoothing back: " + (controller.m_SMAA == edges) + "\n";
            ByHand();
            Shot("9-again", 60, 8, 35, 35, 100);
            Matrix4x4 offset = _camera.projectionMatrix;
            offset[0, 2] = 0.125f;
            _camera.projectionMatrix = offset;
            _effects.BeforeDrawing(0f, Color.black, false, false, false);
            _effects.AfterDrawing();
            if (_camera.projectionMatrix != offset || controller.m_SMAA != edges) throw new Exception("Off-centre camera was changed");
            _camera.ResetProjectionMatrix();
            // Force a resize and fail the second history allocation.
            RenderTexture target = _camera.targetTexture;
            _camera.targetTexture = new RenderTexture(800, 450, 24);
            int calls = 0;
            Smoothing.TryCreate = delegate(RenderTexture t) { return ++calls == 1 && t.Create(); };
            for (int i = 0; i < 3; i++)
            {
                _effects.BeforeDrawing(0f, Color.black, false, false, false);
                _camera.Render();
                _effects.AfterDrawing();
            }
            if (calls != 2 || _effects.Has(P.Edges) || !_effects.Has(P.Corners) || !Straight() || controller.m_SMAA != edges || !edges.enabled)
                throw new Exception("Failed to fall back to the game's smoothing");
            _report += "off-centre lens preserved, smoothing fallback after resize and no retries\n";
            RenderTexture small = _camera.targetTexture;
            _camera.targetTexture = target;
            UnityEngine.Object.DestroyImmediate(small);
            _effects.Remove();
            Compare("removed", none, Shot("7-removed", -1, 0, 0));
            Wire();
            _report += "the game has its own smoothing back: " + (controller.m_SMAA == edges) + ", and the lens: " + Straight() + ", nothing is left on the camera: " + (_camera.GetComponent<FinishOnCamera>() == null) + "\n";
        }

        private static void ByHand()
        {
            Camera city = _camera;
            GameObject o = new GameObject("dynamic resolution");
            Camera empty = o.AddComponent<Camera>(); empty.cullingMask = 0; empty.targetTexture = new RenderTexture(1600, 900, 24);
            DrawsByHand hand = o.AddComponent<DrawsByHand>(); hand.City = city; hand.Large = new RenderTexture(2400, 1350, 24, RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Linear);
            city.enabled = false;
            // In the game these come from Unity's events for the city's camera.
            Camera.CameraCallback first = delegate(Camera c) { if (c == city) _effects.BeforeDrawing(0f, Color.black, false, false, false); };
            Camera.CameraCallback last = delegate(Camera c) { if (c == city) _effects.AfterDrawing(); };
            Camera.onPreCull += first; Camera.onPostRender += last;
            _camera = empty;
            try
            {
                float[][] all = { new float[] { 0, 100, 0, 0 }, new float[] { 100, 0, 0, 0 }, new float[] { 0, 0, 0, 100 }, new float[] { 0, 0, 35, 0 } };
                string[] names = { "sharp", "corners", "smooth edges", "soft shadows" };
                Color32[] none = Drawn("10-hand-off", new float[4]);
                for (int i = 0; i < all.Length; i++)
                {
                    float[] v = { all[i][0], all[i][1], all[i][2], all[i][3] };
                    Color32[] now = Drawn("10-hand-" + names[i].Replace(' ', '-'), v);
                    int changed = 0;
                    for (int k = 0; k < now.Length; k++) if (Math.Abs(now[k].g - none[k].g) > 2) changed++;
                    Compare("drawn by hand, " + names[i], none, now);
                    if (changed < 1000) throw new Exception("Drawn by hand, " + names[i] + " does nothing");
                }
                if (!Lens(city)) throw new Exception("The lens was not put back after drawing by hand");
            }
            finally
            {
                Camera.onPreCull -= first; Camera.onPostRender -= last;
                _camera = city; city.enabled = true;
                UnityEngine.Object.DestroyImmediate(o);
            }
        }

        private static bool Lens(Camera c) { Matrix4x4 m = c.projectionMatrix; return m[0, 2] == 0f && m[1, 2] == 0f; }

        /// <param name="v">Corners, sharpness, soft shadows, smooth edges.</param>
        private static Color32[] Drawn(string name, float[] v)
        {
            _effects.Apply(new GameState.Values { Corners = v[0], Size = 8, Sharp = v[1], Soft = v[2], Edges = v[3] }, false, false);
            return Shot(name, -1, 0, 0, 0, 1);
        }

        private static bool Straight() { Matrix4x4 m = _camera.projectionMatrix; return m[0, 2] == 0f && m[1, 2] == 0f; }

        private static void Wire()
        {
            Material wire = new Material(Shader.Find("Hidden/CS1VisualsTest/Wire"));
            wire.SetVector("_AoSize", new Vector4(4, 2, 0.25f, 0.5f));
            wire.SetVector("_Ao", new Vector4(1, 1, 1, 1000));
            RenderTexture target = RenderTexture.GetTemporary(8, 4, 0, RenderTextureFormat.ARGBFloat, RenderTextureReadWrite.Linear);
            RenderTexture before = RenderTexture.active;
            Texture2D pixels = new Texture2D(8, 4, TextureFormat.RGBAFloat, false, true);
            Graphics.Blit(null, target, wire);
            RenderTexture.active = target;
            pixels.ReadPixels(new Rect(0, 0, 8, 4), 0, 0);
            RenderTexture.active = before;
            float thin = pixels.GetPixel(3, 1).r, wall = pixels.GetPixel(4, 1).r;
            UnityEngine.Object.DestroyImmediate(pixels);
            UnityEngine.Object.DestroyImmediate(wire);
            RenderTexture.ReleaseTemporary(target);
            _report += "wire openness " + thin + ", wall " + wall + "\n";
            if (thin < 0.99f || Mathf.Abs(wall - 0.25f) > 0.01f) throw new Exception("Shading leaked across depth");
        }

        private static Texture Dots()
        {
            System.Random random = new System.Random(5);
            Texture2D t = new Texture2D(256, 256, TextureFormat.RGB24, false, true);
            for (int y = 0; y < 256; y++) for (int x = 0; x < 256; x++) { float v = (float)random.NextDouble(); t.SetPixel(x, y, new Color(v, v, v)); }
            t.Apply(); return t;
        }

        private static void Box(Vector3 at, Vector3 size, Color color)
        {
            GameObject g = GameObject.CreatePrimitive(PrimitiveType.Cube); g.transform.position = at; g.transform.localScale = size;
            Material m = new Material(Shader.Find("Legacy Shaders/Diffuse")); m.color = color; g.GetComponent<Renderer>().sharedMaterial = m;
        }

        private static Color32[] Shot(string name, float corners, float size, float sharp) { return Shot(name, corners, size, sharp, 0, 0); }
        private static Color32[] Shot(string name, float corners, float size, float sharp, float soft, float edges) { return Shot(name, corners, size, sharp, soft, edges, 40); }

        private static Color32[] Shot(string name, float corners, float size, float sharp, float soft, float edges, int pictures)
        {
            if (corners >= 0) _effects.Apply(new GameState.Values { Corners = corners, Size = size, Sharp = sharp, Soft = soft, Edges = edges }, false, false);
            for (int i = 0; i < (edges > 0 ? pictures : 2); i++)
            {
                if (corners >= 0) _effects.BeforeDrawing(0f, Color.black, false, false, false);
                _camera.Render();
                if (corners >= 0) _effects.AfterDrawing();
            }
            RenderTexture.active = _camera.targetTexture;
            Texture2D t = new Texture2D(1600, 900, TextureFormat.RGB24, false); t.ReadPixels(new Rect(0, 0, 1600, 900), 0, 0); t.Apply();
            File.WriteAllBytes(name + ".png", t.EncodeToPNG());
            return t.GetPixels32();
        }

        private static void Compare(string name, Color32[] a, Color32[] b)
        {
            double sum = 0; int darker = 0, brighter = 0, sky = 0;
            for (int i = 0; i < a.Length; i++)
            {
                int d = b[i].g - a[i].g; sum += Math.Abs(d); if (d < -2) darker++; if (d > 2) brighter++;
                if (i / 1600 > 880 && d != 0) sky++;
            }
            _report += name + ": mean " + (sum / a.Length).ToString("0.000") + ", darker " + darker + ", brighter " + brighter + ", top rows changed " + sky + "\n";
        }
    }
}
