using System;
using System.IO;
#if UNITY_EDITOR
using UnityEditor;
#endif
using UnityEngine;

namespace CS1Visuals
{
    /// <summary>
    /// Checks on the graphics card that src/Visuals/Water.cs gives water its own picture, colors, waves and foam while everything else keeps
    /// what it had, that it follows the map theme, and that the game's own material comes back untouched.
    /// </summary>
    public static class WaterTest
    {
        // Has the names of the game's water and shows one of its values at a time. Like in the game, only the color of the glitter is declared.
        private const string StandIn = @"Shader ""Hidden/StandInWater""
{
    Properties { _SpecColor (""Glitter"", Color) = (0.5,0.5,0.5,1) }
    SubShader
    {
        Pass
        {
            ZTest Always Cull Off ZWrite Off
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex vert_img
            #pragma fragment frag
            #include ""UnityCG.cginc""
            samplerCUBE _EnvironmentCubemap;
            sampler2D _WaterNormal, _WaterFoam;
            float4 _WaterColorClean, _WaterColorDirty, _WaterColorUnder, _SpecColor;
            float _TestWhat, _TestLod;
            float4 frag(v2f_img i) : SV_Target
            {
                if (_TestWhat < 0.5) return texCUBElod(_EnvironmentCubemap, float4(0, 1, 0, 0));
                if (_TestWhat < 1.5) return _WaterColorClean;
                if (_TestWhat < 2.5) return _WaterColorDirty;
                if (_TestWhat < 3.5) return _WaterColorUnder;
                if (_TestWhat < 4.5) return _SpecColor;
                if (_TestWhat < 5.5) return tex2Dlod(_WaterNormal, float4(i.uv, 0, _TestLod));
                return tex2Dlod(_WaterFoam, float4(i.uv, 0, _TestLod));
            }
            ENDCG
        }
    }
}";
        private const int Picture = 0, Clean = 1, Dirty = 2, Under = 3, Glitter = 4, Waves = 5, Foam = 6, Wide = 64;

        /// <summary>The results so far, so an exception does not hide them.</summary>
        private static string r = "";

        public static void Run()
        {
            int code = 0;
            try { Test(); } catch (Exception e) { r += "EXCEPTION " + e; code = 4; }
            File.WriteAllText("test.txt", r);
            EditorApplication.Exit(code);
        }

        private static string Result(bool ok, string what) { return (ok ? "ok      " : "FAILED  ") + what + "\n"; }

        private static Cubemap Plain(Color c)
        {
            Cubemap cube = new Cubemap(4, TextureFormat.RGBAFloat, false);
            Color[] p = new Color[16];
            for (int i = 0; i < 16; i++) p[i] = c;
            for (int side = 0; side < 6; side++) cube.SetPixels(p, (CubemapFace)side);
            cube.Apply();
            return cube;
        }

        /// <summary>Slopes of a wave to the side and of one forward, stored as the game does, and foam that gets brighter to the right.</summary>
        private static Texture2D Pattern(bool waves, float steep)
        {
            Texture2D t = new Texture2D(Wide, Wide, TextureFormat.RGBA32, true, true);
            Color[] p = new Color[Wide * Wide];
            for (int i = 0; i < p.Length; i++)
            {
                float x = i % Wide / (float)Wide, y = i / Wide / (float)Wide;
                p[i] = waves ? new Color(1f, 0.5f + 0.5f * steep * Mathf.Cos(6.2831853f * 2f * y), 1f, 0.5f + 0.5f * steep * Mathf.Sin(6.2831853f * 3f * x)) : new Color(i % Wide / (Wide - 1f), 0.25f, 0.5f, 1f);
            }
            t.SetPixels(p);
            t.Apply();
            t.wrapMode = TextureWrapMode.Repeat;
            t.filterMode = FilterMode.Point;
            return t;
        }

        private static Color[] Show(Material m, int what, float copy)
        {
            m.SetFloat("_TestWhat", what);
            m.SetFloat("_TestLod", copy);
            RenderTexture target = RenderTexture.GetTemporary(Wide, Wide, 0, RenderTextureFormat.ARGBFloat, RenderTextureReadWrite.Linear);
            Graphics.Blit(null, target, m);
            RenderTexture.active = target;
            Texture2D t = new Texture2D(Wide, Wide, TextureFormat.RGBAFloat, false, true);
            t.ReadPixels(new Rect(0, 0, Wide, Wide), 0, 0);
            RenderTexture.active = null;
            RenderTexture.ReleaseTemporary(target);
            Color[] p = t.GetPixels();
            UnityEngine.Object.DestroyImmediate(t);
            return p;
        }

        private static Color See(Material m, int what) { return Show(m, what, 0f)[0]; }

        private static float Apart(Color a, Color b) { return Mathf.Max(Mathf.Abs(a.r - b.r), Mathf.Max(Mathf.Abs(a.g - b.g), Mathf.Abs(a.b - b.b))); }

        /// <summary>The waves or the foam that our water has painted, or null.</summary>
        private static RenderTexture Painted() { return Array.Find(Resources.FindObjectsOfTypeAll<RenderTexture>(), delegate(RenderTexture t) { return t.name == "CS1_Visuals water"; }); }

        private static string Tell(Color c) { return c.r.ToString("0.0000") + " " + c.g.ToString("0.0000") + " " + c.b.ToString("0.0000"); }

        private static void Test()
        {
            // The game calculates with plain light. Other tests in this project do not, and the project keeps what was last chosen.
            PlayerSettings.colorSpace = ColorSpace.Linear;
            File.WriteAllText("Assets/StandInWater.shader", StandIn);
            AssetDatabase.Refresh();
            Shader standIn = Shader.Find("Hidden/StandInWater");
            if (standIn == null) throw new Exception("The test's own shader is missing. See test.log.");
            AssetBundle bundle = AssetBundle.LoadFromFile("Bundle/cs1_visuals");
            Shader ours = null;
            foreach (Shader each in bundle.LoadAllAssets<Shader>()) if (each.name.EndsWith("/Water")) ours = each;
            bundle.Unload(false);
            if (ours == null) { r = "NO SHADER"; return; }
            r = SystemInfo.graphicsDeviceName + ", " + QualitySettings.activeColorSpace + " color space\n";

            Color everywhere = new Color(0.2f, 0.4f, 0.8f), forWater = new Color(0.7f, 0.1f, 0.3f);
            Color clean = new Color(0.02f, 0.05f, 0.08f), dirty = new Color(0.03f, 0.02f, 0.01f), under = new Color(0.06f, 0.12f, 0.1f);
            Cubemap all = Plain(everywhere), own = Plain(forWater);
            Texture2D waves = Pattern(true, 0.35f), foam = Pattern(false, 0f);
            Shader.SetGlobalTexture("_EnvironmentCubemap", all);
            Shader.SetGlobalTexture("_WaterNormal", waves);
            Shader.SetGlobalTexture("_WaterFoam", foam);
            Shader.SetGlobalVector("_WaterColorClean", new Vector4(clean.r, clean.g, clean.b, 0.35f));
            Shader.SetGlobalVector("_WaterColorDirty", dirty);
            Shader.SetGlobalVector("_WaterColorUnder", under);
            Material game = new Material(standIn), window = new Material(standIn), drawn = game;
            game.name = "the game's";

            Water it = new Water(ours);
            r += Result(it.CanPaint, "runs on this graphics card");
            Water.Sliders plain = Water.Sliders.Neutral;
            it.Set(plain, 1024);
            it.EveryFrame(ref drawn, null);
            r += Result(drawn == game, "nothing is changed before it is asked for");
            it.EveryFrame(ref drawn, own);
            r += Result(drawn != game && drawn != null, "with a picture of its own the water has a copy of the material");
            Color seen = See(drawn, Picture);
            r += Result(Apart(seen, forWater) < 0.001f, "the water shows its own picture, " + Tell(seen));
            seen = See(window, Picture);
            r += Result(Apart(seen, everywhere) < 0.001f, "everything else keeps the other one, " + Tell(seen));
            r += Result(Apart(See(drawn, Clean), clean) < 1e-5f && Apart(See(drawn, Dirty), dirty) < 1e-5f && Apart(See(drawn, Under), under) < 1e-5f && Mathf.Abs(See(drawn, Clean).a - 0.35f) < 1e-5f, "the map's own colors are not changed by that");
            Color sparkle = See(window, Glitter);
            r += Result(Apart(See(drawn, Glitter), sparkle) < 1e-4f && sparkle.r > 0.2f && sparkle.r < 0.23f, "nor is the glitter, " + Tell(sparkle));
            Material copy = drawn;
            it.EveryFrame(ref drawn, own);
            r += Result(drawn == copy, "the same copy is used on and on");

            Water.Sliders s = plain;
            s.Real = 1f; s.Glitter = 3f; s.Dirt = 0.5f; s.Clear = 0.5f;
            it.Set(s, 1024);
            it.EveryFrame(ref drawn, own);
            Color river = new Color(clean.r + WaterTone.River[0], clean.g + WaterTone.River[1], clean.b + WaterTone.River[2]), sewage = new Color(dirty.r + WaterTone.Sewage[0], dirty.g + WaterTone.Sewage[1], dirty.b + WaterTone.Sewage[2]);
            seen = See(drawn, Clean);
            r += Result(Apart(seen, river) < 1e-4f && Mathf.Abs(seen.a - 0.35f) < 1e-5f, "real water has the color of a river, " + Tell(seen));
            r += Result(Apart(See(drawn, Dirty), (river + sewage) * 0.5f) < 1e-4f, "half as much pollution lies halfway to clean water");
            r += Result(Apart(See(drawn, Under), under * 2f) < 1e-4f, "clear water lets twice as much of the bottom through");
            seen = See(drawn, Glitter);
            r += Result(Apart(seen, sparkle * 3f) < 0.003f, "three times the glitter in plain light, " + Tell(seen));
            r += Result(Apart(See(game, Glitter), sparkle) < 1e-5f && Apart(See(game, Clean), clean) < 1e-5f, "the game's own material still has its own values");

            s.Waves = 2f; s.Foam = 0.5f;
            it.Set(s, 1024);
            it.EveryFrame(ref drawn, own);
            Color[] before = Show(window, Waves, 0f), after = Show(drawn, Waves, 0f);
            float most = 0f, steepest = 0f;
            for (int i = 0; i < before.Length; i++)
            {
                most = Mathf.Max(most, Mathf.Abs((after[i].a - 0.5f) - 2f * (before[i].a - 0.5f)), Mathf.Abs((after[i].g - 0.5f) - 2f * (before[i].g - 0.5f)));
                steepest = Mathf.Max(steepest, Mathf.Abs(after[i].a * 2f - 1f));
            }
            r += Result(most < 0.01f && steepest > 0.65f, "waves twice as steep, at most " + most.ToString("0.000") + " away");
            Color far = Show(drawn, Waves, 6f)[0];
            r += Result(Mathf.Abs(far.a - 0.5f) < 0.02f && Mathf.Abs(far.g - 0.5f) < 0.02f, "they even out in the distance");
            before = Show(window, Foam, 0f); after = Show(drawn, Foam, 0f);
            most = 0f;
            for (int i = 0; i < before.Length; i++) most = Mathf.Max(most, Mathf.Abs(after[i].r - Mathf.Clamp01(1f - 2f * (1f - before[i].r))), Mathf.Abs(after[i].g - before[i].g));
            r += Result(most < 0.01f, "half the foam keeps the brightest parts, at most " + most.ToString("0.000") + " away");
            s.Foam = 2f;
            it.Set(s, 1024);
            it.EveryFrame(ref drawn, own);
            after = Show(drawn, Foam, 0f);
            most = 0f;
            float added = 0f;
            for (int i = 0; i < before.Length; i++)
            {
                most = Mathf.Max(most, Mathf.Abs(after[i].r - (1f - (1f - before[i].r) * (1f - before[i].r))));
                if (before[i].r < 0.01f) added = Mathf.Max(added, after[i].r);
            }
            r += Result(most < 0.01f && added < 0.025f, "twice the foam makes the foam there is stronger, at most " + most.ToString("0.000") + " away, and adds " + added.ToString("0.000") + " where there is none");
            s.Waves = 0f; s.Foam = 0f;
            it.Set(s, 1024);
            it.EveryFrame(ref drawn, own);
            after = Show(drawn, Waves, 0f); before = Show(drawn, Foam, 0f);
            most = 0f;
            for (int i = 0; i < after.Length; i++) most = Mathf.Max(most, Mathf.Abs(after[i].a - 0.5f), Mathf.Max(Mathf.Abs(after[i].g - 0.5f), before[i].r));
            r += Result(most < 0.005f, "no waves and no foam at 0");
            s.Waves = 3f;
            Texture2D steep = Pattern(true, 1f);
            Shader.SetGlobalTexture("_WaterNormal", steep);
            it.Set(s, 1024);
            it.EveryFrame(ref drawn, own);
            after = Show(drawn, Waves, 0f);
            most = 0f;
            for (int i = 0; i < after.Length; i++) most = Mathf.Max(most, new Vector2(after[i].a * 2f - 1f, after[i].g * 2f - 1f).magnitude);
            r += Result(most > 0.98f && most < 1.02f, "the steepest waves are not steeper than the game can show, " + most.ToString("0.000"));

            // The map theme changes, and the graphics card starts over.
            s.Waves = 1f; s.Foam = 1f; s.Real = 0f; s.Dirt = 1f; s.Clear = 0f;
            it.Set(s, 1024);
            Shader.SetGlobalTexture("_WaterNormal", waves);
            Color other = new Color(0.1f, 0.2f, 0.05f);
            Shader.SetGlobalVector("_WaterColorClean", other);
            it.EveryFrame(ref drawn, own);
            before = Show(window, Waves, 0f); after = Show(drawn, Waves, 0f);
            most = 0f;
            for (int i = 0; i < after.Length; i++) most = Mathf.Max(most, Mathf.Abs(after[i].a - before[i].a), Mathf.Abs(after[i].g - before[i].g));
            r += Result(Apart(See(drawn, Clean), other) < 1e-5f && most < 1e-5f && Painted() == null, "follows another map theme, and paints nothing without need");
            it.EveryFrame(ref drawn, null);
            r += Result(drawn == copy && Apart(See(drawn, Picture), everywhere) < 0.001f, "without a picture of its own it mirrors what everything does");
            Cubemap later = Plain(new Color(0.5f, 0.5f, 0.1f));
            Shader.SetGlobalTexture("_EnvironmentCubemap", later);
            it.EveryFrame(ref drawn, null);
            r += Result(Apart(See(drawn, Picture), new Color(0.5f, 0.5f, 0.1f)) < 0.001f, "also when that changes");
            s.Waves = 2f;
            it.Set(s, 1024);
            it.EveryFrame(ref drawn, null);
            Painted().Release();
            it.EveryFrame(ref drawn, null);
            after = Show(drawn, Waves, 0f);
            most = 0f;
            for (int i = 0; i < after.Length; i++) most = Mathf.Max(most, Mathf.Abs(after[i].a * 2f - 1f));
            r += Result(most > 0.65f && most < 0.75f, "paints the waves again when the graphics card lost them");

            // Back to the game, also while the player holds "compare", and when another mod brings its own material.
            it.Set(plain, 1024);
            it.EveryFrame(ref drawn, null);
            r += Result(drawn == game, "the game's own material is back when nothing is changed any more");
            it.EveryFrame(ref drawn, own);
            r += Result(drawn == copy, "and ours after that");
            Material theirs = new Material(standIn);
            drawn = theirs;
            it.EveryFrame(ref drawn, own);
            r += Result(drawn != theirs && drawn != game && copy == null, "another mod's material is copied instead");
            it.EveryFrame(ref drawn, null);
            r += Result(drawn == theirs, "and comes back");
            it.EveryFrame(ref drawn, own);
            it.Remove(ref drawn);
            r += Result(drawn == theirs && Painted() == null, "removed without a trace");
            drawn = null;
            new Water(null).EveryFrame(ref drawn, own);
            r += Result(drawn == null && !new Water(null).CanPaint, "a missing material or shader is no problem");
        }
    }
}
