using System;
using System.Collections.Generic;
using System.IO;
#if UNITY_EDITOR
using UnityEditor;
#endif
using UnityEngine;

namespace CS1Visuals
{
    /// <summary>
    /// Draws 64 kinds of trees into one picture the way the game does, and checks that our larger one keeps their leaves and colors in all
    /// its smaller copies. With a file trees.bin in the project folder it uses those trees instead, to look at them.
    /// </summary>
    [ExecuteInEditMode]
    public class TreeTest : MonoBehaviour
    {
        // Does what the game's shader does with leaves: 0 color, 1 directions, 2 the greatest opacity of all leaves in a pixel.
        private const string Painter = @"Shader ""Hidden/TreePainter""
{
    Properties { _MainTex ("""", 2D) = ""white"" {} _XYCAMap ("""", 2D) = ""white"" {} }
    CGINCLUDE
    #include ""UnityCG.cginc""
    sampler2D _MainTex, _XYCAMap;
    v2f_img vert(appdata_img v) { v2f_img o; o.pos = mul(UNITY_MATRIX_VP, mul(unity_ObjectToWorld, v.vertex)); o.uv = v.texcoord; return o; }
    ENDCG
    SubShader
    {
        Cull Off
        Pass { CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            float4 frag(v2f_img i) : SV_Target { clip(0.5 - tex2D(_XYCAMap, i.uv).a); return float4(tex2D(_MainTex, i.uv).rgb, 1); }
            ENDCG }
        Pass { CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            float4 frag(v2f_img i) : SV_Target { clip(0.5 - tex2D(_XYCAMap, i.uv).a); return float4(0.25, 0.75, 1, 0); }
            ENDCG }
        Pass { Blend One One BlendOp Max ZTest Always ZWrite Off CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            float4 frag(v2f_img i) : SV_Target { return float4(0, 0, 0, 1 - tex2D(_XYCAMap, i.uv).a); }
            ENDCG }
    }
}";
        // Shows one tree from the picture. The game hides a pixel below 0.55, and more where the ground is polluted.
        private const string Shower = @"Shader ""Hidden/TreeShower""
{
    Properties { _MainTex ("""", 2D) = ""white"" {} _XYCAMap ("""", 2D) = ""white"" {} _Lost ("""", Float) = 0 }
    SubShader
    {
        Cull Off ZTest Always ZWrite Off
        Pass { CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            #include ""UnityCG.cginc""
            sampler2D _MainTex, _XYCAMap;
            float _Lost;
            float4 frag(v2f_img i) : SV_Target { clip(tex2D(_XYCAMap, i.uv).a - 0.55 - _Lost); return float4(tex2D(_MainTex, i.uv).rgb, 1); }
            ENDCG }
    }
}";
        private const int Row = 8;

        private class Kind { public string Name; public Mesh Mesh; public Material Paint; public Vector3 Middle; public float Scale; }

        private static readonly Quaternion View = Quaternion.Euler(30f, 20f, 0f);
        private List<Kind> _kinds;
        private int _pass;
        private Camera _eye;

        public static void Run()
        {
            string report = "";
            int code = 0;
            // As in the game: it calculates with plain light and does not smooth edges while drawing.
            QualitySettings.antiAliasing = 0;
            ColorSpace before = PlayerSettings.colorSpace;
            PlayerSettings.colorSpace = ColorSpace.Linear;
            try { report = Test(); } catch (Exception e) { report = "EXCEPTION " + e; code = 4; }
            PlayerSettings.colorSpace = before;
            File.WriteAllText("test.txt", report);
            EditorApplication.Exit(code);
        }

        private static string Test()
        {
            File.WriteAllText("Assets/TreePainter.shader", Painter);
            File.WriteAllText("Assets/TreeShower.shader", Shower);
            AssetDatabase.Refresh();
            Shader paint = Shader.Find("Hidden/TreePainter"), show = Shader.Find("Hidden/TreeShower"), shrink = null;
            AssetBundle bundle = AssetBundle.LoadFromFile(Path.GetFullPath("Bundle/cs1_visuals"));
            foreach (Shader s in bundle.LoadAllAssets<Shader>()) if (s.name.EndsWith("/Shrink")) shrink = s;
            bundle.Unload(false);
            if (paint == null || show == null || shrink == null || !shrink.isSupported) throw new Exception("A shader is missing. See test.log.");

            GameObject host = new GameObject("trees");
            TreeTest game = host.AddComponent<TreeTest>();
            game._eye = host.AddComponent<Camera>();
            game._eye.enabled = false;
            game._eye.orthographic = true;
            game._eye.orthographicSize = 0.5f;
            game._eye.nearClipPlane = 1f;
            game._eye.farClipPlane = 100f;
            game._eye.cullingMask = 0;
            game._eye.clearFlags = CameraClearFlags.SolidColor;
            game._eye.renderingPath = RenderingPath.VertexLit;
            game._eye.useOcclusionCulling = false;
            game._eye.backgroundColor = new Color(0f, 0f, 0f, 0f);
            bool real = File.Exists("trees.bin");
            game._kinds = real ? Read(paint) : Grow(paint);

            string r = Result(QualitySettings.activeColorSpace == ColorSpace.Linear, "calculates with plain light like the game");
            AtlasCamera watch = host.AddComponent<AtlasCamera>();
            RenderTexture oldColor = Plain(512, FilterMode.Trilinear), oldDirections = Plain(512, FilterMode.Trilinear);
            // The very first drawing in a new editor comes before its shaders are ready.
            for (int i = 0; i < 2; i++) game.Draw(oldColor, oldDirections);
            r += Result(watch.Drawn, "tells when the game has drawn the picture");
            Atlas own = new Atlas(2048, 1024, new Material(shrink)), plain = new Atlas(2048, 0, null);
            watch.Atlas = own;
            watch.Drawn = false;
            game.Draw(own.Color, own.Directions);
            Color[] painted = Pixels(own.Color, 0), facing = Pixels(own.Directions, 0);
            own.MakeSmaller();
            watch.Atlas = plain;
            game.Draw(plain.Color, plain.Directions);
            watch.Atlas = null;
            r += Result(watch.Drawn, "and when it draws a new one");
            Color[] filled = Pixels(own.Color, 0);

            int empty = 0, wrong = 0, kept = 0, changed = 0;
            for (int i = 0; i < facing.Length; i++)
            {
                if (facing[i].a < 0.45f) { empty++; if (Mathf.Abs(facing[i].r - 0.5f) + Mathf.Abs(facing[i].g - 0.5f) > 0.02f) wrong++; }
                else if (facing[i].a > 0.52f) { kept++; if (Far(painted[i], filled[i]) > 0.012f) changed++; }
            }
            r += Result(wrong < empty / 100, "empty space faces the camera, " + wrong + " of " + empty + " do not");
            r += Result(changed == 0, "the leaves keep their colors, " + changed + " of " + kept + " changed");

            // The share of leaves in every smaller copy, against the full size.
            double full = Leaves(facing, 0.55f), half = Leaves(facing, 0.8f);
            string ours = "", unity = "", few = "", unityFew = "";
            double worst = 0.0, worstFew = 0.0;
            for (int level = 1; level <= 4; level++)
            {
                Color[] a = Pixels(own.Directions, level), b = Pixels(plain.Directions, level);
                double x = Leaves(a, 0.55f) / full, y = Leaves(a, 0.8f) / half;
                ours += " " + x.ToString("0.00"); few += " " + y.ToString("0.00");
                unity += " " + (Leaves(b, 0.55f) / full).ToString("0.00"); unityFew += " " + (Leaves(b, 0.8f) / half).ToString("0.00");
                worst = Math.Max(worst, Math.Abs(x - 1.0)); worstFew = Math.Max(worstFew, Math.Abs(y - 1.0));
            }
            r += Result(worst < 0.1, "the smaller copies keep the leaves:" + ours + ", plain ones:" + unity);
            r += Result(worstFew < 0.2, "also those that polluted ground leaves over:" + few + ", plain ones:" + unityFew);

            // Leaves next to empty space must not turn dark. All trees that grow here have one color.
            if (!real)
                for (int level = 0; level <= 5; level += level == 0 ? 1 : 2)
                {
                    Vector2 mine = Range(Pixels(own.Color, level), Pixels(own.Directions, level)), other = Range(Pixels(plain.Color, level), Pixels(plain.Directions, level));
                    r += Result(mine.x > 0.93f && mine.y < 1.07f, "copy " + level + " has clean colors, " + mine.x.ToString("0.00") + " to " + mine.y.ToString("0.00") + ", plain ones " + other.x.ToString("0.00") + " to " + other.y.ToString("0.00"));
                }

            r += Swap(shrink, new Material(show), game._kinds);
            r += Shade();
            r += Look(game, new Material(show), new Material[] { null, null }, oldColor, oldDirections, own, plain);
            r += "all copies in " + Time(delegate { own.MakeSmaller(); }, own.Color).ToString("0.00") + " ms, the picture itself in " + Time(delegate { game.Draw(own.Color, own.Directions); }, own.Color).ToString("0.00") + " ms at 2048, " + Time(delegate { game.Draw(oldColor, oldDirections); }, oldColor).ToString("0.00") + " ms at 512\r\n";
            Atlas large = new Atlas(4096, 0, new Material(shrink));
            r += "at 4096: copies " + Time(delegate { large.MakeSmaller(); }, large.Color).ToString("0.00") + " ms, picture " + Time(delegate { game.Draw(large.Color, large.Directions); }, large.Color).ToString("0.00") + " ms\r\n";
            return r;
        }

        /// <summary>Runs the real DistantTrees against a stand-in for the game, frame by frame.</summary>
        private static string Swap(Shader shrink, Material show, List<Kind> kinds)
        {
            GameObject host = new GameObject("game");
            Camera drawer = host.AddComponent<Camera>();
            drawer.enabled = false; drawer.orthographic = true; drawer.orthographicSize = 0.5f; drawer.nearClipPlane = 1f; drawer.farClipPlane = 100f;
            drawer.cullingMask = 0; drawer.clearFlags = CameraClearFlags.SolidColor; drawer.renderingPath = RenderingPath.VertexLit;
            TreeManager game = host.AddComponent<TreeManager>();
            game.Open(drawer);
            Quaternion view = View;
            game.Paint = delegate(int pass) { Paint(kinds, view, pass); };
            DecorationRenderer grass = host.AddComponent<DecorationRenderer>();
            grass.m_renderDiffuseTexture = TreeManager.Picture(128, FilterMode.Trilinear);
            grass.m_renderXycaTexture = TreeManager.Picture(128, FilterMode.Trilinear);
            RenderTexture color = game.m_renderDiffuseTexture, directions = game.m_renderXycaTexture, shadows = game.m_renderShadowTexture, grassColor = grass.m_renderDiffuseTexture;
            PrefabCollection<TreeInfo>.All.Clear();
            for (int i = 0; i < Row * Row; i++)
            {
                TreeInfo t = new TreeInfo { m_lodMaterial = new Material(show) };
                t.m_lodMaterial.mainTexture = color;
                t.m_lodMaterial.SetTexture("_XYCAMap", directions);
                PrefabCollection<TreeInfo>.All.Add(t);
            }
            PrefabCollection<TreeInfo>.All[5].m_lodMaterial = null;
            game.BeginRendering(view);

            // A main camera that looks at one distant tree, 32 pixels tall.
            GameObject far = GameObject.CreatePrimitive(PrimitiveType.Quad);
            Mesh one = Instantiate(far.GetComponent<MeshFilter>().sharedMesh);
            Vector2[] corners = one.uv;
            for (int i = 0; i < corners.Length; i++) corners[i] = (corners[i] + new Vector2(2f, 0f)) / Row;
            one.uv = corners;
            far.GetComponent<MeshFilter>().sharedMesh = one;
            far.GetComponent<Renderer>().sharedMaterial = PrefabCollection<TreeInfo>.All[2].m_lodMaterial;
            far.transform.position = new Vector3(0f, 0f, 1000f);
            Camera eye = new GameObject("eye").AddComponent<Camera>();
            eye.enabled = false; eye.orthographic = true; eye.orthographicSize = 0.5f; eye.farClipPlane = 2000f;
            eye.clearFlags = CameraClearFlags.SolidColor; eye.backgroundColor = new Color(0f, 0f, 0f, 0f);
            RenderTexture seen = eye.targetTexture = new RenderTexture(32, 32, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);

            DistantTrees trees = new DistantTrees(shrink);
            Camera.CameraCallback before = delegate(Camera c) { if (c == eye) trees.BeforeDrawing(); };
            Camera.onPreCull += before;
            string r = "";
            try
            {
                trees.Show("High", false);
                r += Result(game.m_renderDiffuseTexture == color, "nothing changes before the next frame");
                trees.EveryFrame();
                TreeInfo some = PrefabCollection<TreeInfo>.All[63];
                bool all = game.m_renderDiffuseTexture.width == 2048 && game.m_renderXycaTexture.width == 2048 && game.m_renderShadowTexture.width == 1024 && grass.m_renderDiffuseTexture.width == 512;
                r += Result(all && some.m_lodMaterial.mainTexture == game.m_renderDiffuseTexture && some.m_lodMaterial.GetTexture("_XYCAMap") == game.m_renderXycaTexture, "the game gets the larger pictures, " + trees.State);
                int times = game.Times;
                game.BeginRendering(view);
                eye.Render();
                Color[] first = Pixels(seen, 0);
                r += Result(game.Times == times + 3 && Leaves(first, 0.5f) > 0.1, "it draws into them in the same frame, and they show, " + (100.0 * Leaves(first, 0.5f)).ToString("0") + " % leaves");
                eye.Render();
                r += Result(Same(first, Pixels(seen, 0)), "the next frame looks the same");
                times = game.Times;
                trees.EveryFrame();
                game.BeginRendering(view);
                r += Result(game.Times == times, "and nothing is drawn again while the camera stands still");

                view = Quaternion.Euler(30f, 110f, 0f);
                trees.EveryFrame();
                game.BeginRendering(view);
                eye.Render();
                Color[] turned = Pixels(seen, 0);
                eye.Render();
                r += Result(!Same(first, turned) && Same(turned, Pixels(seen, 0)), "the smaller copies follow the camera in the same frame");

                trees.Show("High", true);
                trees.EveryFrame();
                times = game.Times;
                game.BeginRendering(view);
                eye.Render();
                bool back = game.m_renderDiffuseTexture == color && game.m_renderXycaTexture == directions && game.m_renderShadowTexture == shadows && grass.m_renderDiffuseTexture == grassColor;
                r += Result(back && some.m_lodMaterial.mainTexture == color && game.Times == times + 3 && Leaves(Pixels(seen, 0), 0.5f) > 0.1, "Hold to compare shows the game's own pictures, drawn anew, " + trees.State);
                trees.Show("High", false);
                trees.EveryFrame();
                game.BeginRendering(view);
                eye.Render();
                r += Result(Same(turned, Pixels(seen, 0)), "and letting go gives the sharp ones back");

                RenderTexture large = game.m_renderDiffuseTexture;
                trees.Show("Light", false);
                trees.EveryFrame();
                game.BeginRendering(view);
                eye.Render();
                r += Result(large == null && game.m_renderDiffuseTexture.width == 1024 && grass.m_renderDiffuseTexture.width == 256 && Leaves(Pixels(seen, 0), 0.5f) > 0.1, "light quality uses smaller pictures and frees the large ones, " + trees.State);
                RenderTexture small = game.m_renderDiffuseTexture;
                trees.Remove();
                game.BeginRendering(view);
                eye.Render();
                back = game.m_renderDiffuseTexture == color && game.m_renderXycaTexture == directions && game.m_renderShadowTexture == shadows && grass.m_renderDiffuseTexture == grassColor;
                r += Result(back && some.m_lodMaterial.mainTexture == color && small == null && host.GetComponent<AtlasCamera>() == null && Leaves(Pixels(seen, 0), 0.5f) > 0.1, "turning the mod off gives everything back");

                game.m_renderDiffuseTexture = TreeManager.Picture(1024, FilterMode.Trilinear);
                DistantTrees other = new DistantTrees(shrink);
                other.Show("High", false);
                other.EveryFrame();
                other.BeforeDrawing();
                r += Result(game.m_renderDiffuseTexture.width == 1024 && other.State == "left alone", "another mod's pictures are left alone");
                other.Remove();
            }
            finally { Camera.onPreCull -= before; }
            foreach (GameObject g in new GameObject[] { host, far, eye.gameObject }) DestroyImmediate(g);
            return r;
        }

        // Like the game's shader for distant trees: the color of the shade is not among its properties.
        private const string Shaded = @"Shader ""Hidden/TreeShaded""
{
    Properties { _MainTex ("""", 2D) = ""white"" {} _XYCAMap ("""", 2D) = ""white"" {} _ShadowAMap ("""", 2D) = ""white"" {} }
    SubShader
    {
        Cull Off ZTest Always ZWrite Off
        Pass { CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            #include ""UnityCG.cginc""
            float4 _AmbientColor;
            float4 frag(v2f_img i) : SV_Target { return _AmbientColor; }
            ENDCG }
    }
}";

        /// <summary>Runs the real TreeShade: trees get the new light, everything else keeps the game's, and afterwards trees do too.</summary>
        private static string Shade()
        {
            File.WriteAllText("Assets/TreeShaded.shader", Shaded);
            AssetDatabase.Refresh();
            Shader shaded = Shader.Find("Hidden/TreeShaded");
            GameObject host = new GameObject("game");
            TreeManager.instance = host.AddComponent<TreeManager>();
            Material group = RenderManager.instance.m_groupLayerMaterials[15] = new Material(shaded), lod = new Material(shaded), smoke = new Material(shaded);
            Texture2D old = new Texture2D(4, 4), later = new Texture2D(4, 4);
            lod.mainTexture = old;
            lod.EnableKeyword("MULTI_INSTANCE");
            PrefabCollection<TreeInfo>.All.Clear();
            PrefabCollection<TreeInfo>.All.Add(new TreeInfo { m_lodMaterial = lod });
            PrefabCollection<TreeInfo>.All.Add(new TreeInfo());
            UnityEngine.Rendering.AmbientMode mode = RenderSettings.ambientMode;
            Color sky = RenderSettings.ambientSkyColor, dark = new Color(0.2f, 0.25f, 0.3f), light = new Color(0.5f, 0.55f, 0.6f);
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
            // What the game does with the light of the frame, and what a shader then gets.
            Color wanted = Game(light, 0.7f, smoke), before = Game(dark, 0.7f, smoke);
            RenderSettings.ambientSkyColor = light;
            TreeShade shade = new TreeShade();
            shade.BeforeDrawing();
            shade.BeforeDrawing();
            string r = Result(Far(wanted, before) > 0.05f && Far(Seen(group), wanted) < 0.004f && Far(Seen(lod), wanted) < 0.004f, "distant trees get the light in the shade of this frame, " + Seen(group) + " in place of " + before);
            r += Result(Mathf.Abs(Seen(group).a - 0.7f) < 0.004f, "and keep how dark the game's shadows are, " + Seen(group).a.ToString("0.00"));
            r += Result(Far(Seen(smoke), before) < 0.004f, "smoke keeps the game's color");
            lod.mainTexture = later;
            shade.Remove();
            r += Result(Far(Seen(group), before) < 0.004f && Far(Seen(lod), before) < 0.004f, "turning the mod off gives distant trees the game's color again");
            Color next = Game(light, 0.4f, smoke);
            r += Result(Far(Seen(lod), next) < 0.004f && Mathf.Abs(Seen(lod).a - 0.4f) < 0.004f, "and they follow the game from then on");
            r += Result(lod.mainTexture == later && lod.IsKeywordEnabled("MULTI_INSTANCE"), "with the pictures they had last");
            RenderSettings.ambientSkyColor = sky;
            RenderSettings.ambientMode = mode;
            DestroyImmediate(host);
            return r;
        }

        private static Color Game(Color light, float shadows, Material plain)
        {
            Color c = light.linear;
            c.a = shadows;
            Shader.SetGlobalColor("_AmbientColor", c);
            return Seen(plain);
        }

        private static Color Seen(Material m)
        {
            RenderTexture t = new RenderTexture(4, 4, 0, RenderTextureFormat.ARGBFloat, RenderTextureReadWrite.Linear);
            Graphics.Blit(Texture2D.whiteTexture, t, m);
            RenderTexture.active = t;
            Texture2D p = new Texture2D(4, 4, TextureFormat.RGBAFloat, false, true);
            p.ReadPixels(new Rect(0, 0, 4, 4), 0, 0);
            RenderTexture.active = null;
            return p.GetPixel(1, 1);
        }

        private static bool Same(Color[] a, Color[] b)
        {
            for (int i = 0; i < a.Length; i++) if (Far(a[i], b[i]) > 0.004f || Mathf.Abs(a[i].a - b[i].a) > 0.004f) return false;
            return true;
        }

        private static string Result(bool ok, string what) { return (ok ? "ok      " : "FAILED  ") + what + "\r\n"; }

        private static float Far(Color a, Color b) { return Mathf.Max(Mathf.Abs(a.r - b.r), Mathf.Max(Mathf.Abs(a.g - b.g), Mathf.Abs(a.b - b.b))); }

        private static double Leaves(Color[] c, float above) { int n = 0; foreach (Color x in c) if (x.a > above) n++; return n / (double)c.Length; }

        /// <summary>The least and the greatest share of the right green in all leaves.</summary>
        private static Vector2 Range(Color[] color, Color[] directions)
        {
            Vector2 r = new Vector2(9f, 0f);
            for (int i = 0; i < color.Length; i++) if (directions[i].a > 0.55f) r = new Vector2(Mathf.Min(r.x, color[i].g / Leaf.g), Mathf.Max(r.y, color[i].g / Leaf.g));
            return r;
        }

        /// <summary>Of all trees that grow here, as light.</summary>
        private static readonly Color Leaf = new Color(0.05f, 0.12f, 0.03f);

        private static RenderTexture Plain(int size, FilterMode filter)
        {
            RenderTexture t = new RenderTexture(size, size, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear);
            t.filterMode = filter;
            return t;
        }

        /// <summary>The order the game uses: directions first, then color.</summary>
        private void Draw(RenderTexture color, RenderTexture directions)
        {
            _pass = 1;
            _eye.targetTexture = directions;
            _eye.Render();
            _pass = 0;
            _eye.targetTexture = color;
            _eye.Render();
            _eye.targetTexture = null;
        }

        private void OnPostRender() { Paint(_kinds, View, _pass); }

        private static void Paint(List<Kind> kinds, Quaternion view, int pass)
        {
            for (int i = 0; i < Row * Row; i++)
            {
                Kind k = kinds[i % kinds.Count];
                float s = k.Scale / Row;
                Vector3 place = new Vector3((i % Row + 0.5f) / Row - 0.5f, (i / Row + 0.5f) / Row - 0.5f, 50f);
                Quaternion turn = Quaternion.Inverse(view);
                Matrix4x4 m = Matrix4x4.TRS(place - turn * k.Middle * s, turn, Vector3.one * s);
                k.Paint.SetPass(pass == 3 ? 0 : pass);
                Graphics.DrawMeshNow(k.Mesh, m);
                if (pass != 1) continue;
                k.Paint.SetPass(2);
                Graphics.DrawMeshNow(k.Mesh, m);
            }
        }

        /// <summary>Reads one copy as plain values, the way the graphics card gives them to a shader.</summary>
        private static Color[] Pixels(RenderTexture from, int level)
        {
            int w = from.width >> level;
            RenderTexture whole = new RenderTexture(w, w, 0, RenderTextureFormat.ARGBFloat, RenderTextureReadWrite.Linear);
            RenderTexture same = new RenderTexture(w, w, 0, RenderTextureFormat.ARGB32, from.sRGB ? RenderTextureReadWrite.sRGB : RenderTextureReadWrite.Linear);
            same.filterMode = FilterMode.Point;
            same.Create();
            Graphics.CopyTexture(from, 0, level, same, 0, 0);
            Graphics.Blit(same, whole);
            Texture2D t = new Texture2D(w, w, TextureFormat.RGBAFloat, false, true);
            RenderTexture.active = whole;
            t.ReadPixels(new Rect(0, 0, w, w), 0, 0);
            RenderTexture.active = null;
            Color[] c = t.GetPixels();
            DestroyImmediate(t); whole.Release(); same.Release();
            return c;
        }

        /// <summary>The real tree, the game's picture of it, and ours, at the sizes they have on the screen.</summary>
        private static string Look(TreeTest game, Material show, Material[] unused, RenderTexture oldColor, RenderTexture oldDirections, Atlas own, Atlas plain)
        {
            int[] sizes = { 256, 128, 64, 32 };
            double truth = 0.0;
            int across = Mathf.Min(8, game._kinds.Count), tall = 0;
            foreach (int s in sizes) tall += s;
            string r = "";
            foreach (float lost in new float[] { 0f, 0.2f })
            {
                RenderTexture sheet = new RenderTexture(across * 256, tall * 4, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
                RenderTexture.active = sheet;
                GL.Clear(true, true, new Color(0.35f, 0.45f, 0.6f));
                int top = 0;
                foreach (int s in sizes)
                {
                    double[] seen = new double[4];
                    if (truth == 0.0) for (int k = 0; k < across; k++) truth += Large(game._kinds[k]);
                    for (int way = 0; way < 4; way++)
                    {
                        for (int k = 0; k < across; k++)
                        {
                            RenderTexture one = RenderTexture.GetTemporary(s, s, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
                            RenderTexture.active = one;
                            GL.Clear(true, true, new Color(0f, 0f, 0f, 0f));
                            GL.sRGBWrite = true;
                            GL.PushMatrix();
                            if (way == 0) Real(game._kinds[k]);
                            else
                            {
                                show.SetTexture("_MainTex", way == 1 ? oldColor : way == 2 ? plain.Color : own.Color);
                                show.SetTexture("_XYCAMap", way == 1 ? oldDirections : way == 2 ? plain.Directions : own.Directions);
                                show.SetFloat("_Lost", lost);
                                show.SetPass(0);
                                GL.LoadOrtho();
                                float u = (float)k / Row, w = 1f / Row;
                                GL.Begin(GL.QUADS);
                                GL.TexCoord2(u, 0f); GL.Vertex3(0f, 0f, 0.1f); GL.TexCoord2(u, w); GL.Vertex3(0f, 1f, 0.1f);
                                GL.TexCoord2(u + w, w); GL.Vertex3(1f, 1f, 0.1f); GL.TexCoord2(u + w, 0f); GL.Vertex3(1f, 0f, 0.1f);
                                GL.End();
                            }
                            GL.PopMatrix();
                            seen[way] += Leaves(Pixels(one, 0), 0.5f);
                            Texture2D t = new Texture2D(s, s, TextureFormat.ARGB32, false, false);
                            RenderTexture.active = one;
                            t.ReadPixels(new Rect(0, 0, s, s), 0, 0);
                            Color32[] p = t.GetPixels32();
                            for (int i = 0; i < p.Length; i++) if (p[i].a < 128) p[i] = new Color32(160, 178, 203, 255);
                            t.SetPixels32(p);
                            t.Apply();
                            RenderTexture.active = sheet;
                            GL.sRGBWrite = true;
                            GL.PushMatrix();
                            GL.LoadPixelMatrix(0, sheet.width, sheet.height, 0);
                            Graphics.DrawTexture(new Rect(k * 256, top + way * s, s, s), t);
                            GL.PopMatrix();
                            RenderTexture.active = null;
                            RenderTexture.ReleaseTemporary(one);
                            DestroyImmediate(t);
                        }
                    }
                    top += s * 4;
                    r += "        " + s + " pixels tall" + (lost > 0f ? " on polluted ground" : "") + ": the game shows " + (100.0 * seen[1] / truth).ToString("0") + " % of the real tree, plain copies " + (100.0 * seen[2] / truth).ToString("0") + " %, ours " + (100.0 * seen[3] / truth).ToString("0") + " %\r\n";
                    if (lost == 0f && s < 256) r += Result(Math.Abs(seen[3] / truth - 1.0) < 0.15, "distant trees are as full as real ones at " + s + " pixels");
                }
                Texture2D all = new Texture2D(sheet.width, sheet.height, TextureFormat.RGB24, false);
                RenderTexture.active = sheet;
                all.ReadPixels(new Rect(0, 0, sheet.width, sheet.height), 0, 0);
                File.WriteAllBytes("trees" + (lost > 0f ? "-polluted" : "") + ".png", all.EncodeToPNG());
                RenderTexture.active = null;
            }
            return r;
        }

        private static void Real(Kind kind)
        {
            GL.LoadProjectionMatrix(Matrix4x4.Ortho(-0.5f, 0.5f, -0.5f, 0.5f, 1f, 100f));
            GL.modelview = Matrix4x4.Scale(new Vector3(1f, 1f, -1f));
            Quaternion turn = Quaternion.Inverse(View);
            kind.Paint.SetPass(0);
            Graphics.DrawMeshNow(kind.Mesh, Matrix4x4.TRS(new Vector3(0f, 0f, 50f) - turn * kind.Middle * kind.Scale, turn, Vector3.one * kind.Scale));
        }

        /// <summary>The share of its square that a tree covers. It is the same at every size, and a large one shows it best.</summary>
        private static double Large(Kind kind)
        {
            RenderTexture one = RenderTexture.GetTemporary(1024, 1024, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            RenderTexture.active = one;
            GL.Clear(true, true, new Color(0f, 0f, 0f, 0f));
            GL.PushMatrix();
            Real(kind);
            GL.PopMatrix();
            RenderTexture.active = null;
            double share = Leaves(Pixels(one, 0), 0.5f);
            RenderTexture.ReleaseTemporary(one);
            return share;
        }

        /// <summary>Time on the graphics card, by waiting for the result.</summary>
        private static double Time(Action work, RenderTexture result)
        {
            Texture2D one = new Texture2D(1, 1, TextureFormat.ARGB32, false);
            double[] t = new double[2];
            foreach (int times in new int[] { 1, 21 })
            {
                double best = 1e9;
                for (int k = 0; k < 5; k++)
                {
                    System.Diagnostics.Stopwatch w = System.Diagnostics.Stopwatch.StartNew();
                    for (int i = 0; i < times; i++) work();
                    RenderTexture.active = result;
                    one.ReadPixels(new Rect(0, 0, 1, 1), 0, 0);
                    RenderTexture.active = null;
                    best = Math.Min(best, w.Elapsed.TotalMilliseconds);
                }
                t[times == 1 ? 0 : 1] = best;
            }
            return (t[1] - t[0]) / 20.0;
        }

        /// <summary>Trees of 150 leaves in a round crown. The leaves are full of holes, like the game's.</summary>
        private static List<Kind> Grow(Shader paint)
        {
            System.Random random = new System.Random(7);
            Texture2D color = new Texture2D(256, 256, TextureFormat.ARGB32, true, true), leaf = new Texture2D(256, 256, TextureFormat.ARGB32, true, true);
            Color[] c = new Color[256 * 256], d = new Color[256 * 256];
            for (int i = 0; i < c.Length; i++) { c[i] = Leaf; d[i] = new Color(0.5f, 0.5f, 1f, 1f); }
            for (int n = 0; n < 36; n++)
            {
                int x = random.Next(32, 224), y = random.Next(32, 224), radius = random.Next(12, 30);
                for (int j = -radius; j <= radius; j++) for (int i = -radius; i <= radius; i++) if (i * i + j * j * 3 < radius * radius) d[(y + j) * 256 + x + i].a = 0f;
            }
            color.SetPixels(c); color.Apply(); leaf.SetPixels(d); leaf.Apply();
            color.filterMode = leaf.filterMode = FilterMode.Trilinear;
            List<Kind> kinds = new List<Kind>();
            for (int n = 0; n < 8; n++)
            {
                List<Vector3> v = new List<Vector3>();
                List<Vector2> u = new List<Vector2>();
                List<int> t = new List<int>();
                for (int l = 0; l < 150; l++)
                {
                    Vector3 out_ = new Vector3((float)random.NextDouble() - 0.5f, (float)random.NextDouble() - 0.5f, (float)random.NextDouble() - 0.5f).normalized;
                    Quaternion q = Quaternion.LookRotation(out_) * Quaternion.Euler(random.Next(-40, 40), random.Next(-40, 40), random.Next(360));
                    Vector3 at = out_ * (4f + 2f * (float)random.NextDouble()) + new Vector3(0f, 9f, 0f);
                    int b = v.Count;
                    foreach (Vector2 k in new Vector2[] { new Vector2(0, 0), new Vector2(0, 1), new Vector2(1, 1), new Vector2(1, 0) }) { v.Add(at + q * ((Vector3)(k - Vector2.one * 0.5f) * 2.6f)); u.Add(k); }
                    t.AddRange(new int[] { b, b + 1, b + 2, b, b + 2, b + 3 });
                }
                kinds.Add(Make("grown " + n, v.ToArray(), u.ToArray(), t.ToArray(), color, leaf, paint));
            }
            return kinds;
        }

        private static Kind Make(string name, Vector3[] v, Vector2[] u, int[] t, Texture2D color, Texture2D leaf, Shader paint)
        {
            Mesh m = new Mesh();
            m.vertices = v; m.uv = u; m.triangles = t;
            m.RecalculateBounds();
            Material p = new Material(paint);
            p.SetTexture("_MainTex", color);
            p.SetTexture("_XYCAMap", leaf);
            // As large as fits in its part of the picture, seen from this side.
            Vector3 low = Vector3.one * 1e9f, high = -low;
            foreach (Vector3 x in v) { Vector3 y = Quaternion.Inverse(View) * x; low = Vector3.Min(low, y); high = Vector3.Max(high, y); }
            return new Kind { Name = name, Mesh = m, Paint = p, Middle = View * ((low + high) * 0.5f), Scale = 0.92f / Mathf.Max(high.x - low.x, high.y - low.y) };
        }

        private static List<Kind> Read(Shader paint)
        {
            List<Kind> kinds = new List<Kind>();
            using (BinaryReader b = new BinaryReader(File.OpenRead("trees.bin")))
            {
                int n = b.ReadInt32();
                for (int k = 0; k < n; k++)
                {
                    string name = new string(b.ReadChars(b.ReadInt32()));
                    Vector3[] v = new Vector3[b.ReadInt32()];
                    Vector2[] u = new Vector2[v.Length];
                    for (int i = 0; i < v.Length; i++) v[i] = new Vector3(b.ReadSingle(), b.ReadSingle(), b.ReadSingle());
                    for (int i = 0; i < v.Length; i++) u[i] = new Vector2(b.ReadSingle(), b.ReadSingle());
                    int[] t = new int[b.ReadInt32()];
                    for (int i = 0; i < t.Length; i++) t[i] = b.ReadUInt16();
                    Texture2D[] pictures = new Texture2D[2];
                    for (int i = 0; i < 2; i++)
                    {
                        int w = b.ReadInt32(), h = b.ReadInt32();
                        pictures[i] = new Texture2D(w, h, TextureFormat.RGBA32, true, i == 1);
                        Color32[] c = new Color32[w * h];
                        byte[] raw = b.ReadBytes(w * h * 4);
                        for (int j = 0; j < c.Length; j++) c[j] = new Color32(raw[j * 4], raw[j * 4 + 1], raw[j * 4 + 2], raw[j * 4 + 3]);
                        pictures[i].SetPixels32(c);
                        pictures[i].Apply();
                        pictures[i].filterMode = FilterMode.Trilinear;
                        pictures[i].anisoLevel = 4;
                    }
                    kinds.Add(Make(name, v, u, t, pictures[0], pictures[1], paint));
                }
            }
            return kinds;
        }
    }
}
