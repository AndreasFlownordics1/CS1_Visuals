using System;
using System.IO;
#if UNITY_EDITOR
using UnityEditor;
#endif
using UnityEngine;

namespace CS1Visuals
{
    /// <summary>Checks on the graphics card that src/Visuals/Mist.cs keeps the patches of the texture it copies and gives the strength asked for.</summary>
    public static class MistTest
    {
        private const string Reader = @"Shader ""Hidden/MistReader""
{
    Properties { _MainTex (""Picture"", 2D) = ""white"" {} }
    SubShader
    {
        Pass
        {
            ZTest Always Cull Off ZWrite Off
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            #include ""UnityCG.cginc""
            sampler3D _Mist;
            float _Depth;
            float4 frag(v2f_img i) : SV_Target { return tex3Dlod(_Mist, float4(i.uv * 2, _Depth, 0)).xxxx; }
            ENDCG
        }
    }
}";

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
            File.WriteAllText("Assets/MistReader.shader", Reader);
            AssetDatabase.Refresh();
            Shader reader = Shader.Find("Hidden/MistReader");
            if (reader == null) throw new Exception("The test's own shader is missing. See test.log.");
            _reader = new Material(reader);
            string r = SystemInfo.graphicsDeviceName + "\n";

            // Stands in for the game's texture: the same size and format, with other patches along each side.
            const int n = 128;
            Texture3D game = new Texture3D(n, n, n, TextureFormat.ARGB32, false);
            Color32[] p = new Color32[n * n * n];
            double turn = 2 * Math.PI / n, sum = 0;
            for (int i = 0; i < p.Length; i++)
            {
                int x = i % n, y = i / n % n, z = i / n / n;
                byte v = (byte)(80 + 30 * Math.Sin(x * turn) + 25 * Math.Sin(2 * y * turn + 1) + 20 * Math.Cos(3 * z * turn));
                p[i] = new Color32(v, v, v, v);
                sum += v / 255.0;
            }
            game.SetPixels32(p);
            game.Apply(false);
            float mean = (float)(sum / p.Length);

            Mist mist = new Mist(game);
            r += Result(ReferenceEquals(mist.Get(Air.Game), game), "the game's own amount uses the game's own texture");
            float[] all = Read(game);
            System.Diagnostics.Stopwatch clock = System.Diagnostics.Stopwatch.StartNew();
            mist.Get(0.4f);
            r += "first texture " + clock.ElapsedMilliseconds + " ms, ";
            clock = System.Diagnostics.Stopwatch.StartNew();
            for (int i = 0; i < 10; i++) mist.Get(1 + i);
            r += "each later one " + clock.ElapsedMilliseconds / 10f + " ms\n";
            // No haze, a little, a lot, then the lightest and the thickest fog that the sliders can make.
            foreach (float amount in new float[] { 0f, 0.31f, 2.3f, Air.Amount(-1f, 0.05f, 0f), Air.Amount(1f, 1f, 0f) })
            {
                float[] own = Read(mist.Get(amount));
                float average = 0, low = 1e9f, high = 0, apart = 0;
                for (int i = 0; i < own.Length; i++)
                {
                    average += own[i] / own.Length; low = Mathf.Min(low, own[i]); high = Mathf.Max(high, own[i]);
                    apart += Mathf.Abs(own[i] - all[i] * amount / mean) / own.Length;
                }
                // A shader that did not compile gives 1 everywhere, so the numbers have to match what was asked for.
                bool right = Mathf.Abs(average - amount) <= 0.02f * amount + 0.001f && (amount == 0f || high > low * 1.05f) && (amount != 0.31f || apart < 0.03f * amount);
                r += Result(right, "amount " + amount + ": average " + average.ToString("0.000") + ", from " + low.ToString("0.000") + " to " + high.ToString("0.000") + ", " + apart.ToString("0.000") + " away from the game's patches");
            }
            r += HazeColors();
            mist.Destroy();
            Mist none = new Mist(null);
            return r + Result(none.Get(3) == null, "a missing texture is left alone");
        }

        /// <summary>
        /// The color of the haze for what the game tells its shaders at different times. The expected colors come from a separate version of
        /// the formula in Python, which was held against pictures of the game.
        /// </summary>
        private static string HazeColors()
        {
            // The mod reads the color of the smoke as a vector, and the game sets it as a color.
            Color smoke = new Color(0.4275f, 0.3608f, 0.2627f);
            Shader.SetGlobalColor("_FogPollutionColor", smoke);
            Color read = Shader.GetGlobalVector("_FogPollutionColor");
            string r = Result(read == smoke || read == smoke.linear, "smoke color reads back as " + read + " in " + QualitySettings.activeColorSpace + " color space");
            float[] map = { 0.006671015f, 0.0195612f, 0.02318415f }, mapDust = { 0.007776f, 0.002651873f, 0.002237469f };
            float[] grey = { 0.01045282f, 0.01262688f, 0.01371017f }, greyDust = { 0.007776f, 0.006437154f, 0.005928528f };
            float[] day = { 0.002902f, 0.004196f, 0.005804f }, dark = { 0.001961f, 0.002784f, 0.003882f }, none = { 0f, 0f, 0f };
            r += HazeColor("a clear afternoon", map, mapDust, day, none, 1f, 2.121603f, 1f, 0f, 0.1142738f, 0.3471004f, 0.3925458f);
            r += HazeColor("looking toward the sun", map, mapDust, day, none, 1f, 2.121603f, 1f, 0.8f, 0.3117373f, 0.6253981f, 0.6722362f);
            r += HazeColor("fog by day", grey, greyDust, day, none, 1f, 2.121603f, 1.6f, 0f, 0.4958028f, 0.6035831f, 0.654197f);
            r += HazeColor("sunset", map, mapDust, day, new float[] { 0.01005409f, 0.01098935f, 0.0116908f }, 0f, 2.071997f, 1f, 0.5f, 0.09259918f, 0.06067979f, 0.07708712f);
            r += HazeColor("night", map, mapDust, dark, new float[] { 0.43f, 0.47f, 0.5f }, 0f, 0f, 1f, -0.3f, 0.00393844f, 0.008858826f, 0.01780626f);
            return r;
        }

        private static string HazeColor(string name, float[] air, float[] dust, float[] zenith, float[] horizon, float sunset, float light, float gain, float sun, float red, float green, float blue)
        {
            Shader.SetGlobalVector("_BetaR", new Vector4(air[0], air[1], air[2]));
            Shader.SetGlobalVector("_BetaM", new Vector4(0.0036f, 0.0036f, 0.0036f));
            Shader.SetGlobalVector("_MieConst", new Vector4(dust[0], dust[1], dust[2]));
            Shader.SetGlobalVector("_MiePhase_g", new Vector4(0.2377254f, 1.423801f, 1.302f));
            Shader.SetGlobalVector("_NightZenithColor", new Vector4(zenith[0], zenith[1], zenith[2]));
            Shader.SetGlobalVector("_NightHorizonColor", new Vector4(horizon[0], horizon[1], horizon[2]));
            Shader.SetGlobalVector("_SkyMultiplier", new Vector4(sunset, light, 0f));
            Shader.SetGlobalVector("_ColorCorrection", new Vector4(gain, 2f, 0f));
            Shader.SetGlobalVector("_FogParams1", new Vector4(0.001f, 0.2f, 1f, 0f));
            Shader.SetGlobalVector("_SunDir", new Vector4(0f, 0f, 1f));
            Color c = SkyNow.Read().Haze(new Vector3(3f * Mathf.Sqrt(1f - sun * sun), 0f, 3f * sun));
            float off = Mathf.Max(Mathf.Abs(c.r - red), Mathf.Max(Mathf.Abs(c.g - green), Mathf.Abs(c.b - blue)));
            return Result(off < 0.0005f, "haze color, " + name + ": " + c.r.ToString("0.000") + ", " + c.g.ToString("0.000") + ", " + c.b.ToString("0.000") + ", " + off.ToString("0.00000") + " away");
        }

        private static Material _reader;

        private static string Result(bool ok, string what) { return (ok ? "ok      " : "FAILED  ") + what + "\n"; }

        /// <summary>What a shader sees in the whole texture and half way into its first copy on each side.</summary>
        private static float[] Read(Texture3D t)
        {
            const int wide = 96, deep = 24;
            RenderTexture target = new RenderTexture(wide, wide, 0, RenderTextureFormat.ARGBFloat, RenderTextureReadWrite.Linear);
            Texture2D copy = new Texture2D(wide, wide, TextureFormat.RGBAFloat, false, true);
            float[] all = new float[wide * wide * deep];
            _reader.SetTexture("_Mist", t);
            for (int z = 0; z < deep; z++)
            {
                _reader.SetFloat("_Depth", (z + 0.5f) / deep);
                Graphics.Blit(null, target, _reader);
                RenderTexture.active = target;
                copy.ReadPixels(new Rect(0, 0, wide, wide), 0, 0);
                Color[] p = copy.GetPixels();
                for (int i = 0; i < p.Length; i++) all[z * wide * wide + i] = p[i].r;
            }
            return all;
        }
    }
}
