using System;
using System.Collections.Generic;
using System.IO;
#if UNITY_EDITOR
using UnityEditor;
#endif
using UnityEngine;
using UnityEngine.Rendering;

namespace CS1Visuals
{
    /// <summary>Draws over the whole picture where the game draws its districts: after the city, and before the effects of the camera.</summary>
    [ExecuteInEditMode]
    public class LinePainter : MonoBehaviour
    {
        public Material Areas;
        public Mesh Whole;
        private void OnPostRender() { if (Areas != null && Areas.SetPass(0)) Graphics.DrawMeshNow(Whole, Matrix4x4.identity); }
    }

    /// <summary>
    /// Checks on the graphics card that src/Visuals/DistrictLines.cs gives the game's material a depth in which the sky is only 11 km away and
    /// everything nearer stays where it is, and that nothing is left afterwards.
    /// </summary>
    public static class LineTest
    {
        // Stands in for the game's shader. It reads the depth the same way, and writes down how far away it takes everything to be. Like the game's
        // it names the color that stays the same. The game sets all others, which the shader does not name, in every frame.
        private const string StandIn = @"Shader ""Hidden/StandInAreas""
{
    Properties { _TestMark (""Mark"", Vector) = (0, 0, 0, 0) }
    SubShader
    {
        Cull Off ZWrite Off ZTest Always
        Pass
        {
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #include ""UnityCG.cginc""
            sampler2D_float _CameraDepthTexture;
            float4 _TestMark;
            struct Out { float4 pos : SV_POSITION; float4 screen : TEXCOORD0; };
            Out vert(float4 at : POSITION) { Out o; o.pos = float4(at.xy * 2, 0.5, 1); o.screen = ComputeScreenPos(o.pos); return o; }
            float4 frag(Out i) : SV_Target { return float4(Linear01Depth(tex2D(_CameraDepthTexture, i.screen.xy / i.screen.w).r) * _ProjectionParams.z, _TestMark.x, 0, 1); }
            ENDCG
        }
    }
}";

        private const float Farthest = 11000f, Far = 16000f;
        private static ColorSpace _before;
        private static string _report = "";
        private static bool _failed;
        private static Camera _camera;
        private static LinePainter _painter;

        public static void Run()
        {
            _before = PlayerSettings.colorSpace;
            PlayerSettings.colorSpace = ColorSpace.Linear;
            try { Test(); }
            catch (Exception e) { _report += "EXCEPTION " + e; _failed = true; }
            PlayerSettings.colorSpace = _before;
            File.WriteAllText("test.txt", _report);
            EditorApplication.Exit(_failed ? 4 : 0);
        }

        private static void Result(bool ok, string what) { if (!ok) _failed = true; _report += (ok ? "ok      " : "FAILED  ") + what + "\n"; }

        private static void Test()
        {
            File.WriteAllText("Assets/StandInAreas.shader", StandIn);
            AssetDatabase.Refresh();
            Shader standIn = Shader.Find("Hidden/StandInAreas"), ours = null;
            if (standIn == null) throw new Exception("The test's own shader is missing. See test.log.");
            AssetBundle bundle = AssetBundle.LoadFromFile("Bundle/cs1_visuals");
            foreach (Shader s in bundle.LoadAllAssets<Shader>()) if (s.name.EndsWith("/Depth")) ours = s;
            bundle.Unload(false);
            Result(ours != null, "the shader is in the file");
            _report += SystemInfo.graphicsDeviceName + "\n";

            // A plain with something tall at one side only, seen like the city: light and depth before color, and more light than a screen can show.
            _camera = new GameObject("Camera").AddComponent<Camera>();
            _camera.renderingPath = RenderingPath.DeferredLighting;
            _camera.allowHDR = true;
            _camera.nearClipPlane = 5f; _camera.farClipPlane = Far; _camera.fieldOfView = 45f;
            _camera.depthTextureMode = DepthTextureMode.Depth;
            _camera.clearFlags = CameraClearFlags.SolidColor;
            _camera.transform.position = new Vector3(0f, 400f, 0f);
            _camera.transform.rotation = Quaternion.Euler(8f, 0f, 0f);
            Box(new Vector3(0f, -50f, 0f), new Vector3(60000f, 100f, 60000f));
            Box(new Vector3(-600f, 300f, 2000f), new Vector3(300f, 600f, 300f));
            Box(new Vector3(-3000f, 700f, 9000f), new Vector3(900f, 1400f, 900f));
            GameObject.CreatePrimitive(PrimitiveType.Sphere).transform.position = new Vector3(3f, 396f, 40f);
            // Is drawn after the depth has been copied, like the game's water and lights.
            GameObject glass = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            glass.transform.position = new Vector3(-6f, 396f, 40f);
            glass.transform.localScale = new Vector3(6f, 6f, 6f);
            glass.GetComponent<Renderer>().sharedMaterial = new Material(Shader.Find("Sprites/Default")) { color = new Color(0.9f, 0.2f, 0.1f, 0.5f) };
            _painter = _camera.gameObject.AddComponent<LinePainter>();
            _painter.Whole = new Mesh { vertices = new Vector3[] { new Vector3(-0.5f, -0.5f), new Vector3(-0.5f, 0.5f), new Vector3(0.5f, 0.5f), new Vector3(0.5f, -0.5f) }, triangles = new int[] { 0, 1, 2, 0, 2, 3 }, bounds = new Bounds(Vector3.zero, 1e6f * Vector3.one) };
            RenderTexture small = Screen(640, 360), large = Screen(1000, 700);

            Material game = new Material(standIn), areas = game;
            game.SetVector("_TestMark", new Vector4(1f, 0f));
            _camera.targetTexture = small;
            Color[] plain = Shot(game);
            plain = Shot(game);
            Color[] city = Shot(null);
            int red = 0;
            foreach (Color c in city) if (c.r > 2f * c.b) red++;
            Result(red > 500, "something can be seen through in " + red + " places of the city");
            int sky = 0, tall = 0, land = 0;
            for (int i = 0; i < plain.Length; i++) { if (plain[i].r > Farthest) sky++; else if (plain[i].r < 2300f && i / 640 > 240) tall++; else land++; }
            Result(sky > plain.Length / 5 && tall > 500 && land > plain.Length / 3, "the game's material sees " + sky + " places farther than 11 km away, " + tall + " of the tall box and " + land + " others");

            DistrictLines lines = DistrictLines.Create(_camera, ours);
            Result(lines != null && DistrictLines.Create(_camera, null) == null, "runs on this graphics card, and a missing shader is no problem");
            lines.BeforeDrawing();
            Result(areas == game && Buffers() == 0 && Left() == 0, "does nothing before the game shows districts");
            lines.Begin(ref areas);
            lines.BeforeDrawing();
            Result(areas != game && areas != null && Buffers() == 1 && Left() == 1, "then the game has a copy of its material");
            Compare(plain, Shot(areas), "in a small picture");
            Result(Apart(city, Shot(null)) == 0f, "the city itself looks as before, also what is drawn afterwards");
            Material copy = areas;
            lines.Begin(ref areas);
            lines.BeforeDrawing();
            Result(areas == copy && Buffers() == 1 && Left() == 1, "the same copy is used on and on");

            _camera.targetTexture = large;
            Color[] plainLarge = Shot(game);
            lines.BeforeDrawing();
            Compare(plainLarge, Shot(areas), "after the window got another size");
            Result(Buffers() == 1 && Left() == 1, "and the old one is gone");
            foreach (RenderTexture t in Ours()) t.Release();
            lines.BeforeDrawing();
            Compare(plainLarge, Shot(areas), "after the graphics card lost it");

            lines.End(ref areas);
            Result(areas == game && Buffers() == 0 && Left() == 0 && copy == null, "at the end the game has its own material again");
            _camera.targetTexture = small;
            Result(Apart(plain, Shot(game)) == 0f, "and draws as before");

            // Another mod puts in a material of its own meanwhile.
            lines.Begin(ref areas);
            Material other = new Material(game);
            areas = other;
            lines.End(ref areas);
            Result(areas == other && Buffers() == 0 && Left() == 0, "a material from another mod stays");
            lines.Begin(ref areas);
            lines.BeforeDrawing();
            Compare(plain, Shot(areas), "with that one too");
            lines.End(ref areas);
            Result(areas == other, "and it comes back");
            areas = null;
            lines.Begin(ref areas);
            lines.BeforeDrawing();
            lines.End(ref areas);
            Result(areas == null && Buffers() == 0 && Left() == 0, "a missing material is no problem");
            lines.Destroy();
            Result(Buffers() == 0 && Left() == 0, "removed without a trace");
        }

        private static void Box(Vector3 place, Vector3 size)
        {
            Transform t = GameObject.CreatePrimitive(PrimitiveType.Cube).transform;
            t.position = place;
            t.localScale = size;
        }

        private static RenderTexture Screen(int wide, int high) { return new RenderTexture(wide, high, 24, RenderTextureFormat.ARGBFloat, RenderTextureReadWrite.Linear); }

        /// <summary>How far away the material takes each place in the picture to be, in meters.</summary>
        private static Color[] Shot(Material areas)
        {
            _painter.Areas = areas;
            _camera.Render();
            RenderTexture from = _camera.targetTexture;
            RenderTexture.active = from;
            Texture2D t = new Texture2D(from.width, from.height, TextureFormat.RGBAFloat, false, true);
            t.ReadPixels(new Rect(0, 0, from.width, from.height), 0, 0);
            RenderTexture.active = null;
            Color[] p = t.GetPixels();
            UnityEngine.Object.DestroyImmediate(t);
            return p;
        }

        private static float Apart(Color[] a, Color[] b)
        {
            float most = 0f;
            for (int i = 0; i < a.Length; i++) most = Mathf.Max(most, Mathf.Max(Mathf.Abs(a[i].r - b[i].r), Mathf.Max(Mathf.Abs(a[i].g - b[i].g), Mathf.Abs(a[i].b - b[i].b))));
            return most;
        }

        private static void Compare(Color[] before, Color[] after, string when)
        {
            float near = 0f, far = 0f;
            int beyond = 0;
            bool marked = true;
            for (int i = 0; i < before.Length; i++)
            {
                if (before[i].r > Farthest * 1.001f) { beyond++; far = Mathf.Max(far, Mathf.Abs(after[i].r / Farthest - 1f)); }
                else if (before[i].r < Farthest * 0.999f) near = Mathf.Max(near, Mathf.Abs(after[i].r / before[i].r - 1f));
                marked &= after[i].g == before[i].g;
            }
            Result(beyond > before.Length / 5 && far < 0.002f && near < 1e-4f && marked, when + " the sky is 11 km away, at most " + (far * 100f).ToString("0.000") + " % off, and nothing nearer moved, at most " + (near * 100f).ToString("0.0000") + " %");
        }

        private static int Buffers() { return _camera.GetCommandBuffers(CameraEvent.BeforeImageEffectsOpaque).Length; }
        private static List<RenderTexture> Ours() { return new List<RenderTexture>(Resources.FindObjectsOfTypeAll<RenderTexture>()).FindAll(delegate(RenderTexture t) { return t.name == "CS1_Visuals districts"; }); }
        private static int Left() { return Ours().Count; }
    }
}
