using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
#if UNITY_EDITOR
using UnityEditor;
#endif
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace CS1Visuals
{
    /// <summary>
    /// Compares pictures with and without smooth edges with a reference: the average of many pictures of the same moment.
    /// Looks at a camera that stands still, one that moves, cars that drive while it stands still, and falling rain. DetailTest looks at the
    /// detail in textures and at how much to sharpen.
    /// </summary>
    public static class SmoothTest
    {
        private const int W = 1920, H = 1080;
        private static Camera _camera;
        private static SmoothOnCamera _last;
        private static Smoothing _smoothing;
        private static readonly List<Transform> _cars = new List<Transform>();
        private static readonly List<Texture> _textures = new List<Texture>();
        private static Mesh _drops;
        private static GameObject _rain;
        private static Vector3 _place;
        private static Quaternion _turn;

        public static void Run() { Run(false); }

        public static void Run(bool detail)
        {
            string report = "";
            int code = 0;
            try { report = Test(detail); } catch (Exception e) { report = "EXCEPTION " + e; code = 4; }
            File.WriteAllText("test.txt", report);
            EditorApplication.Exit(code);
        }

        private static string Test(bool detail)
        {
            string r = "";
            PlayerSettings.colorSpace = ColorSpace.Linear;
            QualitySettings.antiAliasing = 0;
            Shader shader = null, shadows = null, finish = null;
            foreach (Shader s in AssetBundle.LoadFromFile("Bundle/cs1_visuals").LoadAllAssets<Shader>()) { if (s.name.EndsWith("/Smooth")) shader = s; if (s.name.EndsWith("/Shadows")) shadows = s; if (s.name.EndsWith("/Sharpen")) finish = s; }
            if (shader == null || !shader.isSupported) return "NO SHADER";
            Build();
            QualitySettings.shadows = UnityEngine.ShadowQuality.All; QualitySettings.shadowProjection = ShadowProjection.StableFit; QualitySettings.shadowCascades = 4; QualitySettings.shadowDistance = 700;
            QualitySettings.anisotropicFiltering = AnisotropicFiltering.Enable;
            GraphicsSettings.SetCustomShader(BuiltinShaderType.ScreenSpaceShadows, shadows); GraphicsSettings.SetShaderMode(BuiltinShaderType.ScreenSpaceShadows, BuiltinShaderMode.UseCustom);
            _smoothing = new Smoothing(_camera, shader);
            _last = _camera.gameObject.AddComponent<SmoothOnCamera>(); _last.Smoothing = _smoothing; _last.Finish = new Material(finish);
            _place = new Vector3(5, 70, -60); _turn = Quaternion.Euler(32, 0, 0);
            r = detail ? Textures() : Edges();
            _smoothing.Remove();
            GraphicsSettings.SetShaderMode(BuiltinShaderType.ScreenSpaceShadows, BuiltinShaderMode.UseBuiltin);
            GraphicsSettings.SetCustomShader(BuiltinShaderType.ScreenSpaceShadows, Shader.Find("Hidden/Internal-ScreenSpaceShadows"));
            return r;
        }

        private static string Edges()
        {
            string r = "";
            // Standing still.
            Pose(0); Cars(0);
            float[] real = Reference("smooth-1-still-reference"), plain = Shot("smooth-1-still-0", false);
            r += "standing still: without " + Error(real, plain) + "\n";
            _smoothing.Restart();
            float[] old = null;
            for (int k = 1; k <= 96; k++)
            {
                bool look = k == 1 || k == 2 || k == 4 || k == 8 || k == 16 || k == 32 || k == 64 || k == 96;
                if (!look && k != 15 && k != 31 && k != 95) { Draw(true); continue; }
                float[] p = Shot(look ? "smooth-1-still-" + k : null, true);
                if (look) r += "  after " + k + ": " + Error(real, p) + (old == null ? "" : ", changes per picture " + Error(old, p) + ", places that change by more than 8 of 255: " + Many(old, p, 8f)) + "\n";
                old = p;
            }
            float[] a = Plain(3), b = Plain(4);
            r += "  without it, a move of a part of a pixel changes " + Error(a, b) + ", places that change by more than 8 of 255: " + Many(a, b, 8f) + "\n";

            // The camera moves.
            foreach (float speed in new float[] { 1f, 6f })
            {
                for (int k = 0; k <= 40; k++) { Pose(k * speed); if (k < 40) Draw(true); }
                float[] moving = Shot("smooth-2-moving-" + speed, true);
                real = Reference("smooth-2-moving-" + speed + "-reference");
                r += "camera moves " + (speed * 0.05f).ToString("0.00") + " m per picture: without " + Error(real, Shot("smooth-2-moving-" + speed + "-0", false)) + ", with " + Error(real, moving) + "\n";
            }

            // Cars drive past.
            Pose(0);
            foreach (float speed in new float[] { 0.1f, 0.5f })
            {
                for (int k = 0; k <= 50; k++) { Cars(k * speed); if (k < 50) Draw(true); }
                float[] cars = Shot("smooth-3-cars-" + speed, true);
                real = Reference("smooth-3-cars-" + speed + "-reference");
                r += "cars drive " + speed + " m per picture: without " + Error(real, Shot("smooth-3-cars-" + speed + "-0", false)) + ", with " + Error(real, cars) + "\n";
            }
            return r + Rain() + Cost();
        }

        /// <summary>Drops are at another place in every picture, so adding pictures up would make the rain disappear.</summary>
        private static string Rain()
        {
            string r = "";
            Pose(0); Cars(0);
            float[] dry = Reference(null);
            foreach (float size in new float[] { 1f, 2.5f })
            {
                for (int k = 0; k <= 40; k++) { Drops(k, size); if (k < 40) Draw(true); }
                float[] smooth = Shot("smooth-4-rain-" + size, true);
                for (int k = 41; k <= 50; k++) { Drops(k, size); Draw(true); }
                Drops(40, size);
                _last.Drops = true; float[] ours = Shot("smooth-4-rain-" + size + "-kept", true); _last.Drops = false;
                float[] real = Reference("smooth-4-rain-" + size + "-reference"), raw = Shot("smooth-4-rain-" + size + "-0", false);
                r += "rain, drops " + size + " cm wide: without " + Error(real, raw) + ", smooth " + Error(real, smooth) + ", with the drops kept " + Error(real, ours)
                    + "; the rain changes the picture by " + Error(dry, real) + ", smooth " + Error(dry, smooth) + ", with the drops kept " + Error(dry, ours) + "\n";
            }
            _rain.SetActive(false);
            for (int k = 0; k < 40; k++) Draw(true);
            _last.Drops = true; r += "keeping drops when none fall changes " + Error(Shot(null, true), dry); _last.Drops = false;
            return r + ", without " + Error(Shot(null, true), dry) + "\n";
        }

        private static void Drops(int seed, float size)
        {
            const int count = 5000;
            System.Random random = new System.Random(seed);
            Vector3[] v = new Vector3[count * 4]; int[] t = new int[count * 6];
            for (int i = 0; i < count; i++)
            {
                float z = 7f + 50f * (float)random.NextDouble(), w = 0.005f * size, h = 0.15f;
                Vector3 p = new Vector3(z * 1.5f * ((float)random.NextDouble() - 0.5f), z * 0.85f * ((float)random.NextDouble() - 0.5f), z);
                v[i * 4] = p + new Vector3(-w, -h, 0); v[i * 4 + 1] = p + new Vector3(-w, h, 0); v[i * 4 + 2] = p + new Vector3(w, h, 0); v[i * 4 + 3] = p + new Vector3(w, -h, 0);
                int[] order = { 0, 1, 2, 0, 2, 3 }; for (int k = 0; k < 6; k++) t[i * 6 + k] = i * 4 + order[k];
            }
            if (_drops == null)
            {
                _drops = new Mesh(); _rain = new GameObject("rain"); _rain.transform.SetParent(_camera.transform, false); _rain.AddComponent<MeshFilter>().sharedMesh = _drops;
                Material m = new Material(Shader.Find("Unlit/Color")); m.color = new Color(0.75f, 0.8f, 0.85f); m.renderQueue = 3000; _rain.AddComponent<MeshRenderer>().sharedMaterial = m;
            }
            _drops.vertices = v; _drops.triangles = t; _drops.RecalculateBounds();
        }

        /// <summary>
        /// Textures are made smaller with distance so that they do not flicker. Many pictures together can show more of them than one.
        /// The reference uses the textures in full size, and the average of its pictures is what a camera would see.
        /// </summary>
        private static string Textures()
        {
            string r = "";
            Cars(0);
            foreach (float t in new float[] { 0f, 10f })
            {
                Pose(t);
                Detail(-3f); float[] real = Reference("smooth-5-textures-reference");
                r += (t == 0f ? "textures, standing still:" : "textures, moving:");
                foreach (float bias in new float[] { 0f, -0.3f, -0.6f, -1f, -1.5f })
                {
                    Detail(bias);
                    for (int k = 40; k > 0; k--) { Pose(t == 0f ? 0f : t - k); Draw(true); }
                    Pose(t);
                    float[] p = Shot("smooth-5-textures-" + t + "-" + -bias, true);
                    r += (bias == 0f ? " " : ", ") + bias + " gives " + Error(real, p);
                    if (t == 0f) r += " and changes " + Many(p, Shot(null, true), 8f) + " places";
                    r += " (without smoothing " + Error(real, Shot(null, false)) + ")";
                }
                // Adding pictures up makes the picture a little softer than the reference, and the sharpening makes up for it.
                Detail(-0.6f);
                r += "\n  sharpness:";
                foreach (float sharp in new float[] { 0f, 0.15f, 0.25f, 0.35f, 0.5f, 0.7f, 1f })
                {
                    for (int k = 40; k > 0; k--) { Pose(t == 0f ? 0f : t - k); Draw(true); }
                    Pose(t);
                    _last.Sharp = sharp; r += " " + sharp + " gives " + Error(real, Shot("smooth-6-sharp-" + t + "-" + sharp, true)); _last.Sharp = 0f;
                }
                r += "\n";
            }
            Detail(0f);
            return r;
        }

        private static void Detail(float bias) { foreach (Texture t in _textures) t.mipMapBias = bias; }

        private static void Pose(float t) { _camera.transform.position = _place + new Vector3(0.05f * t, 0.01f * t, 0.03f * t); _camera.transform.rotation = _turn * Quaternion.Euler(0, 0.004f * t, 0); }
        private static void Cars(float t) { for (int i = 0; i < _cars.Count; i++) { Vector3 p = _cars[i].position; p.z = -40 + i * 13 % 300 + (i % 2 == 0 ? t : -t); _cars[i].position = p; } }

        private static void Build()
        {
            System.Random random = new System.Random(3);
            Material wall = new Material(Shader.Find("Legacy Shaders/Diffuse")), roof = new Material(Shader.Find("Legacy Shaders/Diffuse")), wire = new Material(Shader.Find("Legacy Shaders/Diffuse"));
            Material leaf = new Material(Shader.Find("Legacy Shaders/Transparent/Cutout/Diffuse")), ground = new Material(Shader.Find("Legacy Shaders/Diffuse")), red = new Material(Shader.Find("Legacy Shaders/Diffuse"));
            wall.color = new Color(0.8f, 0.78f, 0.75f); wire.color = new Color(0.1f, 0.1f, 0.1f); ground.color = new Color(0.4f, 0.42f, 0.38f); red.color = new Color(0.8f, 0.1f, 0.08f); leaf.color = new Color(0.35f, 0.5f, 0.25f);
            Texture2D stripes = new Texture2D(256, 256, TextureFormat.RGB24, true), dots = new Texture2D(256, 256, TextureFormat.ARGB32, true);
            for (int y = 0; y < 256; y++) for (int x = 0; x < 256; x++)
            {
                float v = y % 8 < 3 ? 0.25f : 0.75f; stripes.SetPixel(x, y, new Color(v, v * 0.7f, v * 0.55f));
                double n = random.NextDouble(); bool hole = (x / 6 * 7 + y / 6 * 13) % 5 < 2; dots.SetPixel(x, y, new Color(1f - 0.3f * (float)n, 1f - 0.2f * (float)n, 1f, hole ? 0f : 1f));
            }
            stripes.anisoLevel = 4; stripes.Apply(); dots.Apply(); _textures.Add(stripes); _textures.Add(dots); roof.mainTexture = stripes; roof.mainTextureScale = new Vector2(2, 2); leaf.mainTexture = dots;
            Box(new Vector3(0, -0.5f, 0), new Vector3(2000, 1, 2000), ground, 0);
            for (int x = -8; x <= 8; x++) for (int z = -4; z <= 14; z++)
            {
                float h = 4 + 9 * (float)random.NextDouble();
                Box(new Vector3(x * 26, h / 2, z * 24), new Vector3(12, h, 12), wall, 0);
                Box(new Vector3(x * 26, h + 1f, z * 24), new Vector3(13, 0.4f, 13), roof, 14);
                Box(new Vector3(x * 26 + 9, 4.5f, z * 24), new Vector3(0.12f, 9, 0.12f), wire, 0);
                Box(new Vector3(x * 26 + 9, 9f, z * 24 + 12), new Vector3(0.05f, 0.05f, 24), wire, 0);
                Box(new Vector3(x * 26 + 9.6f, 9f, z * 24 + 12), new Vector3(0.05f, 0.05f, 24), wire, 0);
                for (int k = 0; k < 7; k++)
                {
                    GameObject g = GameObject.CreatePrimitive(PrimitiveType.Quad);
                    g.transform.position = new Vector3(x * 26 - 9, 3f + 0.7f * k, z * 24 + 8); g.transform.localScale = new Vector3(6f - 0.6f * k, 6f - 0.6f * k, 1f);
                    g.transform.rotation = Quaternion.Euler(50f, 55f * k, 0f); g.GetComponent<Renderer>().sharedMaterial = leaf;
                }
                if (z % 2 == 0) _cars.Add(Box(new Vector3(x * 26 + 12.5f + (z % 4 == 0 ? 2.5f : 0f), 0.7f, 0), new Vector3(1.8f, 1.4f, 4.2f), x % 2 == 0 ? red : wall, 0).transform);
            }
            GameObject sun = new GameObject("sun"); sun.transform.rotation = Quaternion.Euler(40, 40, 0);
            Light l = sun.AddComponent<Light>(); l.type = LightType.Directional; l.shadows = LightShadows.Soft; l.shadowBias = 0.0567f; l.shadowNormalBias = 0.4f; l.shadowStrength = 0.9f; l.shadowCustomResolution = 4096;
            RenderSettings.ambientMode = AmbientMode.Flat; RenderSettings.ambientLight = new Color(0.4f, 0.45f, 0.55f);
            _camera = new GameObject("camera").AddComponent<Camera>(); _camera.fieldOfView = 45; _camera.farClipPlane = 23006; _camera.nearClipPlane = 5; _camera.hdr = true;
            _camera.clearFlags = CameraClearFlags.SolidColor; _camera.backgroundColor = new Color(0.55f, 0.7f, 0.9f); _camera.depthTextureMode = DepthTextureMode.Depth;
            _camera.renderingPath = RenderingPath.DeferredLighting; _camera.targetTexture = new RenderTexture(W, H, 24, RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Linear);
        }

        private static GameObject Box(Vector3 at, Vector3 size, Material material, float slope)
        {
            GameObject g = GameObject.CreatePrimitive(PrimitiveType.Cube); g.transform.position = at; g.transform.localScale = size; g.transform.rotation = Quaternion.Euler(slope, 0, 0); g.GetComponent<Renderer>().sharedMaterial = material;
            return g;
        }

        private static float[] Shot(string name, bool smooth) { Draw(smooth); return Read(name); }

        private static void Draw(bool smooth)
        {
            Soft(smooth ? _smoothing.Step : 0);
            _last.enabled = smooth;
            if (smooth) _smoothing.Begin(1f); else _camera.ResetProjectionMatrix();
            _camera.Render();
            if (smooth) _smoothing.End();
        }

        private static float[] Plain(int step) { Moved(step); return Read(null); }

        private static void Moved(int step)
        {
            Soft(step);
            _last.enabled = false; _camera.ResetProjectionMatrix(); Matrix4x4 m = _camera.projectionMatrix;
            m[0, 2] += (Smoothing.Spread(step, 2) - 0.5f) * 2f / W; m[1, 2] += (Smoothing.Spread(step, 3) - 0.5f) * 2f / H; _camera.projectionMatrix = m; _camera.Render(); _camera.ResetProjectionMatrix();
        }

        private static void Soft(int step) { Shader.SetGlobalVector("_CS1VSoft", new Vector4(0.02f, 3f, 1f, step)); }

        private static float[] Reference(string name)
        {
            const int count = 256;
            Material add = new Material(Shader.Find("Hidden/CS1_Visuals_Tests/Sum")); add.SetFloat("_Share", 1f / count);
            RenderTexture sum = new RenderTexture(W, H, 0, RenderTextureFormat.ARGBFloat, RenderTextureReadWrite.Linear);
            RenderTexture.active = sum; GL.Clear(false, true, Color.clear);
            for (int k = 0; k < count; k++) { Moved(k + 1); Graphics.Blit(_camera.targetTexture, sum, add); }
            Graphics.Blit(sum, _camera.targetTexture);
            Object.DestroyImmediate(sum); Object.DestroyImmediate(add);
            return Read(name);
        }

        private static float[] Read(string name)
        {
            RenderTexture.active = _camera.targetTexture;
            Texture2D t = new Texture2D(W, H, TextureFormat.RGBAHalf, false, true); t.ReadPixels(new Rect(0, 0, W, H), 0, 0); t.Apply();
            Color[] p = t.GetPixels(); Object.DestroyImmediate(t);
            float[] g = new float[p.Length * 3]; for (int i = 0; i < p.Length; i++) { g[i * 3] = p[i].r; g[i * 3 + 1] = p[i].g; g[i * 3 + 2] = p[i].b; }
            if (name != null) Save(name, g);
            return g;
        }

        private static byte Level(float v) { return (byte)Mathf.Clamp(Mathf.LinearToGammaSpace(Mathf.Clamp01(v)) * 255f + 0.5f, 0f, 255f); }

        private static void Save(string name, float[] g)
        {
            Texture2D t = new Texture2D(W, H, TextureFormat.RGB24, false);
            Color32[] c = new Color32[W * H];
            for (int i = 0; i < c.Length; i++) c[i] = new Color32(Level(g[i * 3]), Level(g[i * 3 + 1]), Level(g[i * 3 + 2]), 255);
            t.SetPixels32(c); t.Apply();
            File.WriteAllBytes(name + ".png", t.EncodeToPNG()); Object.DestroyImmediate(t);
        }

        private static string Error(float[] a, float[] b)
        {
            double sum = 0; for (int i = 0; i < a.Length; i++) sum += Math.Abs(Level(a[i]) - Level(b[i]));
            return (sum / a.Length).ToString("0.000");
        }

        private static int Many(float[] a, float[] b, float limit)
        {
            int n = 0; for (int i = 1; i < a.Length; i += 3) if (Math.Abs(Level(a[i]) - Level(b[i])) > limit) n++;
            return n;
        }

        private static string Cost()
        {
            RenderTexture big = new RenderTexture(3840, 1933, 24, RenderTextureFormat.ARGBHalf);
            _camera.targetTexture = big;
            double with = 1e9, without = 1e9;
            for (int round = 0; round < 8; round++) { Time1(big, 3, false); without = Math.Min(without, Time1(big, 25, false)); Time1(big, 3, true); with = Math.Min(with, Time1(big, 25, true)); }
            return "cost at 3840 x 1933: without " + without.ToString("0.00") + " ms, with " + with.ToString("0.00") + " ms\n";
        }

        private static double Time1(RenderTexture big, int count, bool smooth)
        {
            Texture2D t = new Texture2D(1, 1, TextureFormat.RGBAHalf, false);
            _last.enabled = smooth;
            RenderTexture.active = big; t.ReadPixels(new Rect(0, 0, 1, 1), 0, 0);
            Stopwatch w = Stopwatch.StartNew();
            for (int i = 0; i < count; i++) { if (smooth) _smoothing.Begin(1f); _camera.Render(); if (smooth) _smoothing.End(); }
            RenderTexture.active = big; t.ReadPixels(new Rect(0, 0, 1, 1), 0, 0);
            double ms = w.Elapsed.TotalMilliseconds / count;
            Object.DestroyImmediate(t);
            return ms;
        }
    }

    public static class DetailTest { public static void Run() { SmoothTest.Run(true); } }

    [ExecuteInEditMode]
    public class SmoothOnCamera : MonoBehaviour
    {
        public Smoothing Smoothing;
        public float Still = 24f, Moving = 5f;
        public Material Finish;
        public bool Drops;
        public float Sharp;
        private void OnRenderImage(RenderTexture source, RenderTexture destination)
        {
            if (Smoothing == null) { Graphics.Blit(source, destination); return; }
            RenderTexture smooth = Smoothing.Add(source, Still, Moving);
            if (!Drops && Sharp == 0f) { Graphics.Blit(smooth, destination); return; }
            Finish.SetVector("_Full", new Vector4(source.width, source.height, 1f / source.width, 1f / source.height)); Finish.SetVector("_Sharp", new Vector4(Sharp, Drops ? 1f : 0f, 0f, 0f));
            Finish.SetTexture("_CS1VRaw", source);
            Graphics.Blit(smooth, destination, Finish);
        }
    }
}
