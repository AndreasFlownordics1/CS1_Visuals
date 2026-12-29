using System;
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
    /// Compares Unity's own soft shadows and ours with what a sun that is a disc would give, and measures what they cost.
    /// The reference is the average of many pictures with hard shadows, each with the sun at another place on its disc.
    /// </summary>
    public static class SoftTest
    {
        private const int W = 1920, H = 1080;
        private static Camera _camera;
        private static Light _sun;
        private static Shader _shader, _own;
        private static Quaternion _sunAt;

        public static void Run()
        {
            string report = "";
            int code = 0;
            try { report = Test(); } catch (Exception e) { report = "EXCEPTION " + e; code = 4; }
            File.WriteAllText("test.txt", report);
            EditorApplication.Exit(code);
        }

        private static string Test()
        {
            string r = "";
            PlayerSettings.colorSpace = ColorSpace.Linear;
            QualitySettings.antiAliasing = 0;
            foreach (Shader s in AssetBundle.LoadFromFile("Bundle/cs1_visuals").LoadAllAssets<Shader>()) if (s.name.EndsWith("/Shadows")) _shader = s;
            if (_shader == null || !_shader.isSupported) return "NO SHADER";
            Build();
            QualitySettings.shadows = UnityEngine.ShadowQuality.All; QualitySettings.shadowProjection = ShadowProjection.StableFit; QualitySettings.shadowCascades = 4;
            QualitySettings.shadowResolution = UnityEngine.ShadowResolution.VeryHigh; RenderSettings.ambientMode = AmbientMode.Flat; RenderSettings.ambientLight = Color.black;
            r += Switching();
            float soft = 0.03f;
            foreach (float[] view in new float[][] { new float[] { 14, 12, 400 }, new float[] { 110, 35, 1168 }, new float[] { 350, 45, 2200 } })
            {
                string name = "soft-" + view[0];
                _camera.transform.position = new Vector3(5, view[0], -100); _camera.transform.rotation = Quaternion.Euler(view[1], 0, 0);
                QualitySettings.shadowDistance = view[2];
                float near = Cascades.Nearest(view[0], view[1], 45);
                int step = Cascades.FirstStep(near, view[2], 99);
                QualitySettings.shadowCascade4Split = new Vector3(Cascades.End(step, 0), Cascades.End(step, 1), Cascades.End(step, 2));
                _sun.shadowCustomResolution = 4096;
                Use(null, 0f);
                float[] game = Shot(name + "-1-unity");
                Use(_shader, soft);
                float[] ours = Shot(name + "-2-ours");
                Use(_shader, 0.0046f);
                float[] thin = Shot(name + "-3-real-sun");
                float[] real = Reference(name + "-4-reference", soft);
                r += "height " + view[0] + ": Unity " + Error(real, game) + ", ours " + Error(real, ours) + ", ours with a small sun against Unity " + Error(game, thin) + "\n";
            }
            r += Cost();
            Use(null, 0f);
            return r;
        }

        /// <summary>Asking for Unity's own shader again is not enough. It must be handed back as well.</summary>
        private static string Switching()
        {
            _own = GraphicsSettings.GetCustomShader(BuiltinShaderType.ScreenSpaceShadows);
            _camera.transform.position = new Vector3(5, 14, -100); _camera.transform.rotation = Quaternion.Euler(12, 0, 0); QualitySettings.shadowDistance = 400; _sun.shadowCustomResolution = 4096;
            float[] before = Shot("switch");
            Use(_shader, 0.03f); string r = "ours differs by " + Error(before, Shot("switch"));
            Use(null, 0f); return r + ", and after going back by " + Error(before, Shot("switch")) + "\n";
        }

        private static void Use(Shader shader, float soft)
        {
            Shader.SetGlobalVector("_CS1VSoft", new Vector4(soft, 3f, 1f, 0f));
            GraphicsSettings.SetCustomShader(BuiltinShaderType.ScreenSpaceShadows, shader != null ? shader : _own);
            GraphicsSettings.SetShaderMode(BuiltinShaderType.ScreenSpaceShadows, shader != null ? BuiltinShaderMode.UseCustom : BuiltinShaderMode.UseBuiltin);
        }

        private static void Build()
        {
            System.Random random = new System.Random(3);
            Material wall = new Material(Shader.Find("Legacy Shaders/Diffuse")); wall.color = new Color(0.8f, 0.8f, 0.8f);
            Material leaf = new Material(Shader.Find("Legacy Shaders/Transparent/Cutout/Diffuse")); leaf.color = new Color(0.5f, 0.7f, 0.4f);
            Texture2D dots = new Texture2D(64, 64, TextureFormat.ARGB32, true);
            for (int y = 0; y < 64; y++) for (int x = 0; x < 64; x++)
            {
                float a = (x % 16 - 7.5f) * (x % 16 - 7.5f) + (y % 16 - 7.5f) * (y % 16 - 7.5f) < 30f ? 1f : 0f;
                dots.SetPixel(x, y, new Color(1, 1, 1, a));
            }
            dots.Apply(); leaf.mainTexture = dots;
            Box(new Vector3(0, -0.5f, 0), new Vector3(3000, 1, 3000), wall);
            for (int x = -14; x <= 14; x++) for (int z = -6; z <= 25; z++)
            {
                double kind = random.NextDouble();
                float h = kind < 0.1 ? 45 : 5 + 14 * (float)random.NextDouble();
                Box(new Vector3(x * 24, h / 2, z * 24), new Vector3(12, h, 12), wall);
                Box(new Vector3(x * 24 + 9, 3, z * 24), new Vector3(0.3f, 6, 0.3f), wall);
                for (int k = 0; k < 6; k++)
                {
                    GameObject g = GameObject.CreatePrimitive(PrimitiveType.Quad);
                    g.transform.position = new Vector3(x * 24 + 9, 4f + 0.7f * k, z * 24 + 10); g.transform.localScale = new Vector3(5f - 0.5f * k, 5f - 0.5f * k, 1f);
                    g.transform.rotation = Quaternion.Euler(60f, 60f * k, 0f); g.GetComponent<Renderer>().sharedMaterial = leaf;
                }
            }
            GameObject sun = new GameObject("sun"); _sunAt = Quaternion.Euler(40, 40, 0); sun.transform.rotation = _sunAt;
            _sun = sun.AddComponent<Light>(); _sun.type = LightType.Directional; _sun.shadows = LightShadows.Soft; _sun.shadowBias = 0.0567f; _sun.shadowNormalBias = 0.4f; _sun.shadowStrength = 1f; _sun.intensity = 1f;
            _camera = new GameObject("camera").AddComponent<Camera>(); _camera.fieldOfView = 45; _camera.farClipPlane = 23006; _camera.nearClipPlane = 5; _camera.hdr = true;
            _camera.clearFlags = CameraClearFlags.SolidColor; _camera.backgroundColor = Color.black; _camera.depthTextureMode = DepthTextureMode.Depth;
            _camera.renderingPath = RenderingPath.DeferredLighting; _camera.targetTexture = new RenderTexture(W, H, 24, RenderTextureFormat.ARGBFloat, RenderTextureReadWrite.Linear);
        }

        private static void Box(Vector3 at, Vector3 size, Material material)
        {
            GameObject g = GameObject.CreatePrimitive(PrimitiveType.Cube); g.transform.position = at; g.transform.localScale = size; g.GetComponent<Renderer>().sharedMaterial = material;
        }

        private static float[] Reference(string name, float soft)
        {
            Use(null, 0f);
            _sun.shadows = LightShadows.Hard; _sun.shadowCustomResolution = 8192;
            float[] sum = new float[W * H];
            const int count = 96;
            for (int k = 0; k < count; k++)
            {
                float turn = k * 2.3999632f, far = Mathf.Sqrt((k + 0.5f) / count) * soft;
                _sun.transform.rotation = _sunAt * Quaternion.LookRotation(new Vector3(Mathf.Cos(turn) * far, Mathf.Sin(turn) * far, 1f));
                float[] one = Shot(null);
                for (int i = 0; i < sum.Length; i++) sum[i] += one[i] / count;
            }
            _sun.transform.rotation = _sunAt; _sun.shadows = LightShadows.Soft;
            Save(name, sum);
            return sum;
        }

        private static float[] Shot(string name)
        {
            _camera.Render();
            if (name != null) _camera.Render();
            RenderTexture.active = _camera.targetTexture;
            Texture2D t = new Texture2D(W, H, TextureFormat.RGBAFloat, false, true); t.ReadPixels(new Rect(0, 0, W, H), 0, 0); t.Apply();
            Color[] p = t.GetPixels(); Object.DestroyImmediate(t);
            float[] g = new float[p.Length]; for (int i = 0; i < g.Length; i++) g[i] = p[i].g;
            if (name != null) Save(name, g);
            return g;
        }

        private static void Save(string name, float[] g)
        {
            Texture2D t = new Texture2D(W, H, TextureFormat.RGB24, false);
            Color32[] c = new Color32[g.Length];
            for (int i = 0; i < g.Length; i++) { byte v = (byte)Mathf.Clamp(Mathf.LinearToGammaSpace(Mathf.Clamp01(g[i])) * 255f + 0.5f, 0f, 255f); c[i] = new Color32(v, v, v, 255); }
            t.SetPixels32(c); t.Apply();
            File.WriteAllBytes(name + ".png", t.EncodeToPNG()); Object.DestroyImmediate(t);
        }

        private static string Error(float[] a, float[] b)
        {
            double sum = 0; for (int i = 0; i < a.Length; i++) sum += Math.Abs(Mathf.LinearToGammaSpace(Mathf.Clamp01(a[i])) - Mathf.LinearToGammaSpace(Mathf.Clamp01(b[i]))) * 255;
            return (sum / a.Length).ToString("0.000");
        }

        /// <summary>The time for one picture at the size of the player's screen, with and without our shader.</summary>
        private static string Cost()
        {
            RenderTexture big = new RenderTexture(3840, 1933, 24, RenderTextureFormat.ARGBHalf);
            _camera.targetTexture = big; _camera.transform.position = new Vector3(5, 110, -100); _camera.transform.rotation = Quaternion.Euler(35, 0, 0);
            QualitySettings.shadowDistance = 1168; _sun.shadowCustomResolution = 4096;
            string r = "cost at 3840 x 1933:";
            double[] best = { 1e9, 1e9, 1e9, 1e9 };
            float[] softs = { 0f, 0.0046f, 0.015f, 0.03f };
            for (int round = 0; round < 6; round++)
                for (int k = 0; k < 4; k++)
                {
                    Use(k == 0 ? null : _shader, softs[k]);
                    Time1(big, 3);
                    best[k] = Math.Min(best[k], Time1(big, 25));
                }
            for (int k = 0; k < 4; k++) r += (k == 0 ? " Unity " : ", soft " + softs[k] + " ") + best[k].ToString("0.00") + " ms";
            return r + "\n";
        }

        private static double Time1(RenderTexture big, int count)
        {
            Texture2D t = new Texture2D(1, 1, TextureFormat.RGBAHalf, false);
            RenderTexture.active = big; t.ReadPixels(new Rect(0, 0, 1, 1), 0, 0);
            Stopwatch w = Stopwatch.StartNew();
            for (int i = 0; i < count; i++) _camera.Render();
            RenderTexture.active = big; t.ReadPixels(new Rect(0, 0, 1, 1), 0, 0);
            double ms = w.Elapsed.TotalMilliseconds / count;
            Object.DestroyImmediate(t);
            return ms;
        }
    }
}
