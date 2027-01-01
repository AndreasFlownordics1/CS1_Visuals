using System;
using System.Collections.Generic;
using System.IO;
#if UNITY_EDITOR
using UnityEditor;
#endif
using UnityEngine;
using Object = UnityEngine.Object;

namespace CS1Visuals
{
    /// <summary>
    /// Checks with the real src/Visuals/Effects.cs that what the game's tools draw on the ground leaves no trail when it moves, that the camera
    /// stands still when a tool asks where to put its numbers, and that tools which do not move stay as smooth as the city.
    /// </summary>
    public static class ToolTest
    {
        private const int W = 1280, H = 720;
        // Stand-ins for the game's two shaders: colors on the ground, and how they come onto the picture.
        private const string DrawCode = @"Shader ""Hidden/CS1VisualsTest/ToolDraw""
{
    Properties { _Color ("""", Color) = (1, 1, 1, 1) }
    SubShader { Cull Off ZWrite Off ZTest LEqual Blend One OneMinusSrcAlpha
        Pass { CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include ""UnityCG.cginc""
            float4 _Color;
            float4 vert(float4 p : POSITION) : SV_POSITION { return UnityObjectToClipPos(p); }
            float4 frag() : SV_Target { return float4(_Color.rgb * _Color.a, _Color.a); }
            ENDCG } }
}";
        private const string MixCode = @"Shader ""Hidden/CS1VisualsTest/ToolMix""
{
    Properties { _MainTex ("""", 2D) = ""black"" {} _Over ("""", 2D) = ""black"" {} }
    SubShader { Cull Off ZWrite Off ZTest Always
        Pass { CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            #include ""UnityCG.cginc""
            sampler2D _MainTex, _Over;
            float4 frag(v2f_img i) : SV_Target { float4 o = tex2D(_Over, i.uv); return tex2D(_MainTex, i.uv) * (1 - o.a) + o; }
            ENDCG } }
}";
        private static Camera _camera;
        private static OverlayEffect _tools;
        private static Effects _effects;
        private static string _report = "";
        private static bool _failed, _paused = true, _building = true;

        public static void Run()
        {
            try { Test(); } catch (Exception e) { _report += "EXCEPTION " + e; _failed = true; }
            File.WriteAllText("test.txt", _report);
            EditorApplication.Exit(_failed ? 4 : 0);
        }

        private static void Result(bool ok, string what) { if (!ok) _failed = true; _report += (ok ? "ok      " : "FAILED  ") + what + "\n"; }

        private static void Test()
        {
            File.WriteAllText("Assets/ToolDraw.shader", DrawCode); File.WriteAllText("Assets/ToolMix.shader", MixCode); AssetDatabase.Refresh();
            PlayerSettings.colorSpace = ColorSpace.Linear; QualitySettings.antiAliasing = 0;
            // Grass with much contrast, because there a faint color hides best.
            System.Random random = new System.Random(4);
            Texture2D grass = new Texture2D(256, 256, TextureFormat.RGB24, true);
            for (int y = 0; y < 256; y++) for (int x = 0; x < 256; x++) { float v = 0.2f + 0.5f * (float)random.NextDouble(); grass.SetPixel(x, y, new Color(v * 0.8f, v, v * 0.5f)); }
            grass.Apply();
            Material ground = new Material(Shader.Find("Legacy Shaders/Diffuse")) { mainTexture = grass, mainTextureScale = new Vector2(20, 20) }, wall = new Material(Shader.Find("Legacy Shaders/Diffuse")) { color = new Color(0.7f, 0.65f, 0.6f) };
            Box(new Vector3(0, -0.5f, 0), new Vector3(600, 1, 600), ground);
            for (int x = -3; x <= 3; x++) Box(new Vector3(x * 22, 5, 30), new Vector3(8, 10 + x, 8), wall);
            GameObject sun = new GameObject("sun"); sun.transform.rotation = Quaternion.Euler(50, 30, 0); sun.AddComponent<Light>().type = LightType.Directional;
            GameObject c = new GameObject("camera"); c.transform.position = new Vector3(0, 60, -80); c.transform.rotation = Quaternion.Euler(35, 0, 0);
            _camera = c.AddComponent<Camera>(); _camera.fieldOfView = 45; _camera.nearClipPlane = 1; _camera.farClipPlane = 5000; _camera.allowHDR = true; _camera.renderingPath = RenderingPath.DeferredLighting;
            _camera.depthTextureMode = DepthTextureMode.Depth;
            _camera.targetTexture = new RenderTexture(W, H, 24);
            c.AddComponent<CameraController>();
            _tools = c.AddComponent<OverlayEffect>();
            _tools.Draw = new Material(Shader.Find("Hidden/CS1VisualsTest/ToolDraw")); _tools.Mix = new Material(Shader.Find("Hidden/CS1VisualsTest/ToolMix"));
            _effects = Effects.Load(_camera);
            _effects.Apply(new GameState.Values { Edges = 100 }, false, false);
            _tools.First = _effects.AfterDrawing;

            foreach (float strong in new float[] { 0.1f, 0.25f, 0.8f })
                foreach (float wide in new float[] { 0.3f, 12f })
                {
                    _tools.Draw.color = new Color(0.2f, 0.7f, 1f, strong); _tools.Shape = Flat(40f, wide);
                    Vector3[] here = { new Vector3(-8, 0.05f, 0) }, there = { new Vector3(9, 0.05f, 14) };
                    Color[] old = Settled(here), aim = Settled(there);
                    Settled(here);
                    _tools.Places = there;
                    string name = (wide < 1f ? "a line, " : "an area, ") + (strong * 100f) + " % strong, moved: ";
                    string left = "";
                    float first = 0f, fifth = 0f;
                    for (int k = 1; k <= 20; k++) { Draw(1); if (k != 1 && k != 2 && k != 5 && k != 20) continue; float part = Left(old, aim, Read()); if (k == 1) first = part; if (k == 5) fifth = part; left += " " + k + ": " + (part * 100f).ToString("0") + " %"; }
                    Result(first < 0.25f && fifth < 0.12f, name + "left of the old place after picture" + left);
                }
            // The same when the tool moves on by a little in every picture, as it does with the mouse.
            _tools.Draw.color = new Color(0.2f, 0.7f, 1f, 0.25f); _tools.Shape = Flat(40f, 12f);
            Settled(new Vector3[] { new Vector3(-10, 0.05f, 0) });
            for (int k = 1; k <= 40; k++) { _tools.Places = new Vector3[] { new Vector3(-10, 0.05f, 0.5f * k) }; Draw(1); }
            Color[] moving = Read();
            Color[] goal = Settled(_tools.Places), start = Settled(new Vector3[] { new Vector3(-10, 0.05f, 18f) });
            Result(Left(start, goal, moving) < 0.35f, "half a meter per picture: " + (Left(start, goal, moving) * 100f).ToString("0") + " % as far away as four pictures ago");

            // The numbers.
            _tools.Number = new Vector3(12, 0, 5);
            Vector3 low = Vector3.one * 1e9f, high = -low;
            for (int k = 0; k < 16; k++) { Draw(1); low = Vector3.Min(low, _tools.Seen); high = Vector3.Max(high, _tools.Seen); }
            Result((high - low).magnitude < 1e-3f, "a number of a tool moves by " + Mathf.Max(high.x - low.x, high.y - low.y).ToString("0.000") + " pixels while nothing moves");

            // What does not move has to be as smooth as without the comparison.
            _building = false;
            List<Vector3> grid = new List<Vector3>(); for (int x = -4; x <= 4; x++) for (int z = -3; z <= 5; z++) grid.Add(new Vector3(x * 9, 0.05f, z * 9));
            _tools.Shape = Flat(8f, 8f);
            Settled(grid.ToArray());
            Color[] a = Read(); Draw(1); Color[] b = Read();
            Result(Apart(a, b) < 0.25f, "zones that stay change by " + Apart(a, b).ToString("0.000") + " of 255 per picture");
            _camera.GetComponent<FinishOnCamera>().Tools = null;
            Color[] d = Settled(grid.ToArray()); Draw(1);
            _report += "        without the comparison by " + Apart(d, Read()).ToString("0.000") + ", and the two pictures differ by " + Apart(b, d).ToString("0.000") + "\n";
            Save("tools-with", b); Save("tools-without", d);
            // How it was before the comparison, for a feeling of what it does.
            _tools.Draw.color = new Color(0.2f, 0.7f, 1f, 0.25f);
            foreach (float wide in new float[] { 0.3f, 12f })
            {
                _tools.Shape = Flat(40f, wide);
                Vector3[] here = { new Vector3(-8, 0.05f, 0) }, there = { new Vector3(9, 0.05f, 14) };
                Color[] old = Settled(here), aim = Settled(there);
                Settled(here); _tools.Places = there;
                _report += "        without the comparison " + (wide < 1f ? "a line" : "an area") + " leaves";
                for (int k = 1; k <= 30; k++) { Draw(1); if (k == 1 || k == 5 || k == 30) _report += " " + k + ": " + (Left(old, aim, Read()) * 100f).ToString("0") + " %"; }
                _report += "\n";
            }
            RenderTexture small = _camera.targetTexture, big = new RenderTexture(3840, 2160, 24);
            _camera.targetTexture = big;
            double with = 1e9, without = 1e9;
            for (int k = 0; k < 8; k++) { _camera.GetComponent<FinishOnCamera>().Tools = null; without = Math.Min(without, Cost(big)); _camera.GetComponent<FinishOnCamera>().Tools = _tools; with = Math.Min(with, Cost(big)); }
            _camera.targetTexture = small; Object.DestroyImmediate(big);
            Result(with - without < 0.4, "the comparison takes " + (with - without).ToString("0.00") + " ms at 4K, of " + with.ToString("0.00"));
            _effects.Remove();
            _camera.Render();
            _report += "removed\n";
        }

        /// <summary>How much of the way from the new picture back to the old one is left, where the two differ.</summary>
        private static float Left(Color[] old, Color[] aim, Color[] now)
        {
            double sum = 0, all = 0;
            for (int i = 0; i < old.Length; i++)
            {
                Vector3 way = new Vector3(old[i].r - aim[i].r, old[i].g - aim[i].g, old[i].b - aim[i].b), at = new Vector3(now[i].r - aim[i].r, now[i].g - aim[i].g, now[i].b - aim[i].b);
                if (way.magnitude < 0.02f) continue;
                sum += Vector3.Dot(way, at); all += way.sqrMagnitude;
            }
            return all == 0 ? 1f : (float)(sum / all);
        }

        private static float Apart(Color[] a, Color[] b)
        {
            double sum = 0; for (int i = 0; i < a.Length; i++) sum += Math.Abs(a[i].r - b[i].r) + Math.Abs(a[i].g - b[i].g) + Math.Abs(a[i].b - b[i].b);
            return (float)(sum / a.Length / 3 * 255);
        }

        private static double Cost(RenderTexture big)
        {
            Texture2D t = new Texture2D(1, 1, TextureFormat.RGB24, false);
            Draw(3);
            RenderTexture.active = big; t.ReadPixels(new Rect(0, 0, 1, 1), 0, 0);
            System.Diagnostics.Stopwatch w = System.Diagnostics.Stopwatch.StartNew();
            Draw(30);
            RenderTexture.active = big; t.ReadPixels(new Rect(0, 0, 1, 1), 0, 0);
            double ms = w.Elapsed.TotalMilliseconds / 30;
            RenderTexture.active = null; Object.DestroyImmediate(t);
            return ms;
        }

        private static Color[] Settled(Vector3[] places) { _tools.Places = places; Draw(160); return Read(); }

        private static void Draw(int count)
        {
            for (int i = 0; i < count; i++) { _effects.BeforeDrawing(0f, Color.black, _paused, false, _building); _camera.Render(); _effects.AfterDrawing(); }
        }

        private static Color[] Read()
        {
            RenderTexture.active = _camera.targetTexture;
            Texture2D t = new Texture2D(W, H, TextureFormat.RGB24, false); t.ReadPixels(new Rect(0, 0, W, H), 0, 0);
            RenderTexture.active = null;
            Color[] p = t.GetPixels(); Object.DestroyImmediate(t);
            return p;
        }

        private static void Save(string name, Color[] p) { Texture2D t = new Texture2D(W, H, TextureFormat.RGB24, false); t.SetPixels(p); File.WriteAllBytes(name + ".png", t.EncodeToPNG()); Object.DestroyImmediate(t); }

        private static Mesh Flat(float wide, float deep)
        {
            float x = wide / 2f, z = deep / 2f;
            return new Mesh { vertices = new Vector3[] { new Vector3(-x, 0, -z), new Vector3(-x, 0, z), new Vector3(x, 0, z), new Vector3(x, 0, -z) }, triangles = new int[] { 0, 1, 2, 0, 2, 3 } };
        }

        private static void Box(Vector3 at, Vector3 size, Material material) { GameObject g = GameObject.CreatePrimitive(PrimitiveType.Cube); g.transform.position = at; g.transform.localScale = size; g.GetComponent<Renderer>().sharedMaterial = material; }
    }
}
