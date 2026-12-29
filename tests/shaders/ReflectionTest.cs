using System;
using System.IO;
#if UNITY_EDITOR
using UnityEditor;
#endif
using UnityEngine;

namespace CS1Visuals
{
    /// <summary>
    /// Checks on the graphics card that src/Visuals/Reflections.cs draws each side the right way round, with the color the sky has on the
    /// screen, only when something changes, and that it puts the game's picture back. The same for the picture that water has for itself. Saves a
    /// view all around for some times of the day.
    /// </summary>
    public static class ReflectionTest
    {
        private const string Reader = @"Shader ""Hidden/CubeReader""
{
    Properties { _Cube (""Picture"", CUBE) = ""black"" {} }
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
            samplerCUBE _Cube;
            float _Lod;
            float4 frag(v2f_img i) : SV_Target
            {
                float2 a = float2((i.uv.x * 2 - 1) * 3.14159265, (i.uv.y - 0.5) * 3.14159265);
                return texCUBElod(_Cube, float4(cos(a.y) * sin(a.x), sin(a.y), cos(a.y) * cos(a.x), _Lod));
            }
            ENDCG
        }
    }
}";

        // Holds the numbers of the game's clouds and draws nothing.
        private const string CloudNumbers = @"Shader ""Hidden/CloudNumbers""
{
    Properties
    {
        _Noise0 ("""", 2D) = ""black"" {} _Noise1 ("""", 2D) = ""black"" {} _Noise2 ("""", 2D) = ""black"" {} _Noise3 ("""", 2D) = ""black"" {}
        _Coverage ("""", Float) = 0 _NoiseTiling ("""", Float) = 1 _NoiseOctavesCount ("""", Float) = 4 _NormalAmplitude ("""", Float) = 1 _Smoothness ("""", Float) = 0
        _CloudPosition ("""", Vector) = (0,0,0,0) _AmplitudeFactor ("""", Vector) = (0,0,0,0) _FrequencyFactor ("""", Vector) = (0,0,0,0)
        _PlanetTangent ("""", Vector) = (0,0,0,0) _PlanetBiTangent ("""", Vector) = (0,0,0,0) _SunDirection ("""", Vector) = (0,0,0,0)
        _ColorFromLight ("""", Vector) = (0,0,0,0) _ColorFromSky ("""", Vector) = (0,0,0,0)
    }
    SubShader { Pass { Color (0,0,0,0) } }
}";

        private const int Wide = 1024, High = 512;
        private static Material _reader;

        public static void Run()
        {
            string report = "";
            int code = 0;
            try { report = Test(); } catch (Exception e) { report = "EXCEPTION " + e; code = 4; }
            File.WriteAllText("test.txt", report);
            EditorApplication.Exit(code);
        }

        private static string Result(bool ok, string what) { return (ok ? "ok      " : "FAILED  ") + what + "\n"; }

        /// <summary>A time of the day, as the game tells its shaders about it.</summary>
        internal struct Hour
        {
            public string Name;
            public Vector3 Waves, ToSun, ToMoon;
            public Vector4 Zenith, Horizon, Sky;
            public Color Sun, Moon, Above, Side, Below;
            public float Night, Haze, Dust, Cover, Top;
            public bool Snow;
        }

        internal static Hour[] Hours()
        {
            Vector3 blue = new Vector3(680f, 540f, 455f), grey = new Vector3(600f, 550f, 520f);
            Vector4 dayZenith = new Vector4(0.0029f, 0.0042f, 0.0058f), nightZenith = new Vector4(0.00196f, 0.00278f, 0.00388f);
            Hour noon = new Hour { Name = "noon", Waves = blue, ToSun = new Vector3(0.45f, 0.8f, 0.4f), ToMoon = new Vector3(-0.45f, -0.8f, -0.4f), Zenith = dayZenith, Sky = new Vector4(1f, 2.4f, 0f),
                Sun = new Color(15f, 13.2f, 10.6f), Above = new Color(3f, 3.5f, 4.6f), Side = new Color(1.6f, 1.8f, 2.2f), Below = new Color(0.6f, 0.5f, 0.4f), Haze = 0.3f, Dust = 1f, Cover = 0.35f, Top = 900f };
            Hour evening = noon;
            evening.Name = "evening"; evening.ToSun = new Vector3(0.9f, 0.14f, 0.35f); evening.Sky = new Vector4(0.5f, 2.4f, 0f); evening.Sun = new Color(9f, 5f, 2.2f);
            evening.Above = new Color(2f, 2.2f, 2.9f); evening.Side = new Color(1.2f, 1.2f, 1.5f); evening.Below = new Color(0.4f, 0.3f, 0.25f);
            Hour night = noon;
            night.Name = "night"; night.ToSun = new Vector3(0.3f, -0.85f, 0.3f); night.ToMoon = new Vector3(-0.3f, 0.85f, -0.3f); night.Zenith = nightZenith; night.Horizon = new Vector4(0.43f, 0.47f, 0.5f); night.Sky = new Vector4(0f, 0f, 1f);
            night.Sun = Color.black; night.Moon = new Color(0.12f, 0.17f, 0.24f); night.Above = new Color(0.02f, 0.025f, 0.035f); night.Side = new Color(0.012f, 0.018f, 0.026f); night.Below = new Color(0.01f, 0.01f, 0.01f); night.Night = 1f;
            Hour rain = noon;
            rain.Name = "rain"; rain.Waves = grey; rain.Sun = new Color(1.5f, 1.4f, 1.3f); rain.Haze = 1.6f; rain.Cover = 1f; rain.Top = 2500f;
            Hour clear = noon;
            clear.Name = "no clouds"; clear.Cover = 0f; clear.Haze = 0f;
            Hour snow = noon;
            snow.Name = "snow"; snow.Snow = true;
            return new Hour[] { noon, evening, night, rain, clear, snow };
        }

        private static Vector3 Rayleigh(Hour h)
        {
            Vector3 w = h.Waves;
            return 0.00667f * Mathf.Pow(680f, 4f) * new Vector3(Mathf.Pow(w.x, -4f), Mathf.Pow(w.y, -4f), Mathf.Pow(w.z, -4f));
        }

        private static readonly Vector4 Phase = new Vector4(0.2377254f, 1.423801f, 1.302f), FogColor = new Vector4(0.001f, 0.2f, 1f, 0f);

        internal static Reflections.Scene Tell(Hour h, Material clouds)
        {
            Vector3 air = Rayleigh(h), sun = h.ToSun.normalized;
            Shader.SetGlobalVector("_BetaR", air);
            Shader.SetGlobalVector("_BetaM", new Vector4(0.0036f, 0.0036f, 0.0036f));
            Shader.SetGlobalVector("_MieConst", h.Dust * 0.007776f * new Vector4(1f, air.x / air.y, air.x / air.z));
            Shader.SetGlobalVector("_MiePhase_g", Phase);
            Shader.SetGlobalVector("_NightZenithColor", h.Zenith);
            Shader.SetGlobalVector("_NightHorizonColor", h.Horizon);
            Shader.SetGlobalVector("_SkyMultiplier", h.Sky);
            Shader.SetGlobalVector("_ColorCorrection", new Vector4(1f, 2f, 0f));
            Shader.SetGlobalVector("_FogParams1", FogColor);
            Shader.SetGlobalVector("_FogPollutionParams", new Vector4(0f, 0f, 1f / h.Top, 0f));
            Shader.SetGlobalVector("_SunDir", sun);
            clouds.SetFloat("_Coverage", h.Cover);
            clouds.SetVector("_SunDirection", h.Night > 0.5f ? h.ToMoon.normalized : sun);
            Vector4 light = h.Night > 0.5f ? new Vector4(0.01f, 0.012f, 0.016f) : new Vector4(0.9f, 0.85f, 0.75f), sky = h.Night > 0.5f ? new Vector4(0.003f, 0.004f, 0.006f) : new Vector4(0.25f, 0.3f, 0.38f);
            clouds.SetVector("_ColorFromLight", h.Name == "rain" ? 0.35f * light : light);
            clouds.SetVector("_ColorFromSky", sky);
            return new Reflections.Scene { Sun = h.Sun, Moon = h.Moon, Above = h.Above, Side = h.Side, Below = h.Below, ToSun = sun, ToMoon = h.ToMoon.normalized, Night = h.Night, Haze = h.Haze, Far = 16000f, Snow = h.Snow, Clouds = h.Cover > 0f ? clouds : null };
        }

        /// <summary>The test's own shaders. Returns the one with the numbers of the clouds.</summary>
        internal static Shader Prepare()
        {
            File.WriteAllText("Assets/CubeReader.shader", Reader);
            File.WriteAllText("Assets/CloudNumbers.shader", CloudNumbers);
            AssetDatabase.Refresh();
            Shader reader = Shader.Find("Hidden/CubeReader"), numbers = Shader.Find("Hidden/CloudNumbers");
            if (reader == null || numbers == null) throw new Exception("The test's own shaders are missing. See test.log.");
            _reader = new Material(reader);
            return numbers;
        }

        private static string Test()
        {
            Shader numbers = Prepare();
            AssetBundle bundle = AssetBundle.LoadFromFile("Bundle/cs1_visuals");
            Shader mirror = null;
            foreach (Shader s in bundle.LoadAllAssets<Shader>()) if (s.name.EndsWith("/Mirror")) mirror = s;
            bundle.Unload(false);
            if (mirror == null) return "NO SHADER";
            Directory.CreateDirectory("Pictures");
            string r = SystemInfo.graphicsDeviceName + ", " + QualitySettings.activeColorSpace + " color space\n";
            Material clouds = MakeClouds(numbers);

            // The color of this one tells the direction, so it shows whether each side lies the right way round.
            Cubemap game = new Cubemap(256, TextureFormat.RGBAFloat, true);
            for (int side = 0; side < 6; side++)
            {
                Color[] p = new Color[256 * 256];
                for (int i = 0; i < p.Length; i++) p[i] = Told(Place((CubemapFace)side, (i % 256 + 0.5f) / 128f - 1f, (i / 256 + 0.5f) / 128f - 1f));
                game.SetPixels(p, (CubemapFace)side);
            }
            game.Apply(true);
            Shader.SetGlobalTexture("_EnvironmentCubemap", game);
            Hour[] hours = Hours();

            Reflections it = Reflections.Create(mirror);
            r += Result(it != null, "runs on this graphics card");
            r += Result(Read(game, 0f) != null && Off(Read(game, 0f), delegate(Vector3 d) { return Told(d); }) < 0.01f, "the test reads directions right");
            it.BeforeDrawing(Tell(hours[0], clouds));
            r += Result(it.Drawn == 0 && Shader.GetGlobalTexture("_EnvironmentCubemap") == game, "nothing is drawn before it is asked for");
            it.Show(0.0001f, 1f, 0f, 1f);
            it.BeforeDrawing(Tell(hours[0], clouds));
            float off = Off(Read(Shader.GetGlobalTexture("_EnvironmentCubemap"), 0f), delegate(Vector3 d) { return Told(d); });
            r += Result(it.Drawn == 6 && Shader.GetGlobalTexture("_EnvironmentCubemap") != game, "all six sides are drawn at once at first");
            r += Result(off < 0.02f, "each side lies the way the game's picture does, at most " + off.ToString("0.000") + " away");
            off = Off(Read(it.Picture, 4f), delegate(Vector3 d) { return Told(d); });
            r += Result(off < 0.15f, "smaller copies show the same, at most " + off.ToString("0.000") + " away");

            it.Show(0f, 2f, 0f, 1f);
            it.BeforeDrawing(Tell(hours[0], clouds));
            off = Off(Read(it.Picture, 0f), delegate(Vector3 d) { return 2f * Told(d); });
            r += Result(off < 0.03f, "the game's own picture, twice as strong, at most " + off.ToString("0.000") + " away");
            it.Show(1f, 1f, 0f, 1f);
            foreach (Hour h in hours)
            {
                int before = it.Drawn;
                Reflections.Scene scene = Tell(h, clouds);
                it.BeforeDrawing(scene);
                Color[] p = Read(it.Picture, 0f);
                bool fine = true;
                Color up = Color.clear, around = Color.clear, down = Color.clear;
                float brightest = 0f;
                for (int i = 0; i < p.Length; i++)
                {
                    Color c = p[i];
                    // Not a number is never larger than anything.
                    if (!(c.r >= 0f && c.g >= 0f && c.b >= 0f && c.r <= 2f && c.g <= 2f && c.b <= 2f)) fine = false;
                    brightest = Mathf.Max(brightest, c.maxColorComponent);
                    float height = ((i / Wide + 0.5f) / High - 0.5f) * Mathf.PI, part = Mathf.Cos(height);
                    c *= part; c.a = part;
                    if (height > 0.5f) up += c; else if (height > 0f) around += c; else down += c;
                }
                r += Result(fine && it.Drawn == before + 6, h.Name + ": above " + Tell(up) + ", low in the sky " + Tell(around) + ", below " + Tell(down) + ", at most " + brightest.ToString("0.00"));
                if (h.Cover == 0f)
                {
                    float apart = Off(p, delegate(Vector3 d) { return d.y < 0.08f ? Color.clear : Sky(h, d); }, 0.08f);
                    r += Result(apart < 0.01f, "the sky without clouds has the color of the game's formula, at most " + apart.ToString("0.0000") + " away");
                }
                Save(p, h.Name);
                File.WriteAllBytes("Pictures/mirror sheet " + h.Name + ".png", Reflections.Sheet(it.Picture).EncodeToPNG());
                Save(Read(it.Picture, 4f), h.Name + " in rough glass");
            }

            // How often it draws.
            Reflections.Scene still = Tell(hours[0], clouds);
            it.BeforeDrawing(still);
            int drawn = it.Drawn;
            for (int i = 0; i < 20; i++) it.BeforeDrawing(Tell(hours[0], clouds));
            r += Result(it.Drawn == drawn, "draws nothing while nothing changes");
            Hour later = hours[0];
            later.Sun = later.Sun * 1.03f;
            for (int i = 0; i < 3; i++) it.BeforeDrawing(Tell(later, clouds));
            r += Result(it.Drawn == drawn + 3, "draws one side at a time after a small change");
            for (int i = 0; i < 20; i++) it.BeforeDrawing(Tell(later, clouds));
            r += Result(it.Drawn == drawn + 6, "stops when all six are done");
            Vector4 place = clouds.GetVector("_CloudPosition");
            clouds.SetVector("_CloudPosition", place + new Vector4(0.0001f, 0f));
            it.BeforeDrawing(Tell(later, clouds));
            r += Result(it.Drawn == drawn + 6, "waits until the clouds have moved far enough to see");
            clouds.SetVector("_CloudPosition", place + new Vector4(0.02f, 0f));
            it.BeforeDrawing(Tell(later, clouds));
            r += Result(it.Drawn == drawn + 7, "follows the clouds");
            for (int i = 0; i < 20; i++) it.BeforeDrawing(Tell(later, clouds));
            drawn = it.Drawn;
            it.BeforeDrawing(Tell(hours[2], clouds));
            r += Result(it.Drawn == drawn + 6, "draws everything at once when it becomes night in a moment");

            // Lost with the graphics card, as after a switch between window and full screen.
            it.Picture.Release();
            it.BeforeDrawing(Tell(hours[2], clouds));
            r += Result(it.Drawn == drawn + 12, "draws again when the graphics card lost the picture");

            // Another mod brings its own picture. Nobody filled it, so it holds huge numbers.
            Cubemap other = new Cubemap(16, TextureFormat.RGBAFloat, true);
            Shader.SetGlobalTexture("_EnvironmentCubemap", other);
            it.BeforeDrawing(Tell(hours[2], clouds));
            r += Result(Shader.GetGlobalTexture("_EnvironmentCubemap") == it.Picture, "shows its own picture again when another mod brings one");
            RenderTexture ours = it.Picture;
            it.Show(0f, 1f, 0f, 1f);
            r += Result(Shader.GetGlobalTexture("_EnvironmentCubemap") == other && it.Picture == null, "at 0 the other mod's picture is back");
            it.Show(1f, 1f, 0f, 1f);
            it.BeforeDrawing(Tell(hours[0], clouds));
            Color[] back = Read(it.Picture, 0f);
            r += Result(Mean(back) > 0.05f, "and at 100 % nothing of it is left in ours, " + Mean(back).ToString("0.000") + " on average");

            // Water with a picture of its own.
            r += Result(it.Water == null, "water mirrors what everything does until it is asked for");
            foreach (Hour h in hours)
            {
                Reflections.Scene scene = Tell(h, clouds);
                it.Show(1f, 1f, 1f, 1f);
                it.BeforeDrawing(scene);
                Color[] all = Read(it.Picture, 0f), water = Read(it.Water, 0f);
                float away = OnWater(all, water, h, 1f, 1f);
                // Two black pictures would agree as well.
                r += Result(away < 0.01f && Mean(water) > (h.Night > 0.5f ? 0.0001f : 0.01f), h.Name + ": water mirrors " + (100f * Mirrored(1f)).ToString("0") + " % straight above and " + (100f * Mirrored(0f)).ToString("0") + " % at the horizon, " + Mean(water).ToString("0.0000") + " on average, at most " + away.ToString("0.0000") + " away");
                File.WriteAllBytes("Pictures/mirror sheet " + h.Name + " on water.png", Reflections.Sheet(it.Water).EncodeToPNG());
            }
            Hour bright = hours[0];
            it.Show(1f, 2f, 1f, 1f);
            it.BeforeDrawing(Tell(bright, clouds));
            Color[] twice = Read(it.Picture, 0f), calm = Read(it.Water, 0f);
            for (int i = 0; i < twice.Length; i++) twice[i] *= 0.5f;
            float apart2 = OnWater(twice, calm, bright, 1f, 1f);
            r += Result(apart2 < 0.01f, "stronger reflections in windows leave the water alone, at most " + apart2.ToString("0.0000") + " away");
            it.Show(1f, 1f, 0.5f, 1.5f);
            it.BeforeDrawing(Tell(bright, clouds));
            apart2 = OnWater(Read(it.Picture, 0f), Read(it.Water, 0f), bright, 0.5f, 1.5f);
            r += Result(apart2 < 0.01f, "half real and half again as strong, at most " + apart2.ToString("0.0000") + " away");
            it.Show(0f, 1f, 1f, 1f);
            it.BeforeDrawing(Tell(bright, clouds));
            r += Result(it.Picture == null && Shader.GetGlobalTexture("_EnvironmentCubemap") == other && it.Water != null, "real water also works with the game's own picture everywhere else");
            int sides = it.Drawn;
            for (int i = 0; i < 20; i++) it.BeforeDrawing(Tell(bright, clouds));
            r += Result(it.Drawn == sides, "and is not drawn again while nothing changes");
            it.Water.Release();
            it.BeforeDrawing(Tell(bright, clouds));
            r += Result(it.Drawn == sides + 6, "but is when the graphics card lost it");
            it.Show(1f, 1f, 0f, 1f);
            it.BeforeDrawing(Tell(bright, clouds));
            r += Result(it.Water == null && it.Picture != null, "without real water it mirrors what everything does again");
            for (int i = 0; i < 12; i++) it.BeforeDrawing(Tell(bright, clouds));

            // Drawing all sides many times over, and then waiting until the graphics card is done.
            it.Always = true;
            r += "one side takes " + Cost(it, hours[0], clouds, 1) + " ms at noon, " + Cost(it, hours[2], clouds, 1) + " ms at night, " + Cost(it, hours[3], clouds, 1) + " ms in rain\n";
            it.Show(1f, 1f, 1f, 1f);
            r += "with one for water " + Cost(it, hours[0], clouds, 1) + " ms at noon, " + Cost(it, hours[2], clouds, 1) + " ms at night, " + Cost(it, hours[3], clouds, 1) + " ms in rain\n";
            long memory = 2 * 512L * 512 * 8 * 6 * 4 / 3;
            r += "video memory " + memory / 1048576 + " MB\n";
            System.Diagnostics.Stopwatch clock = System.Diagnostics.Stopwatch.StartNew();
            it.Always = false;
            Reflections.Scene same = Tell(hours[3], clouds);
            for (int i = 0; i < 12; i++) it.BeforeDrawing(same);
            clock.Reset(); clock.Start();
            for (int i = 0; i < 10000; i++) it.BeforeDrawing(same);
            r += "one look at what changed takes " + (clock.Elapsed.TotalMilliseconds / 10000).ToString("0.0000") + " ms\n";
            it.Remove();
            r += Result(Shader.GetGlobalTexture("_EnvironmentCubemap") == other && ours == null, "removed without a trace");
            r += Result(Reflections.Create(null) == null, "a missing shader is no problem");
            return r;
        }

        /// <summary>The share of light that slightly rough water mirrors, by the height of where it comes from.</summary>
        private static float Mirrored(float high) { return 0.02f + 0.98f * Mathf.Pow(1f - high, 3.82f) / 1.718f; }

        /// <summary>How far the picture for water is from what it should be.</summary>
        /// <param name="all">What everything else mirrors.</param>
        private static float OnWater(Color[] all, Color[] water, Hour h, float real, float strength)
        {
            float most = 0f;
            Color light = h.Above + h.Sun * Mathf.Max(0f, h.ToSun.normalized.y) + h.Moon * Mathf.Max(0f, h.ToMoon.normalized.y), game = new Color(0.09f, 0.1f, 0.11f) + 0.05f * light;
            // The lowest rows lie on both sides of the horizon.
            for (int y = High / 2 + 6; y < High; y += 3) for (int x = 0; x < Wide; x += 5)
            {
                float high = Mathf.Sin(((y + 0.5f) / High - 0.5f) * Mathf.PI);
                Color sky = all[y * Wide + x], up = water[y * Wide + x], down = water[(High - 1 - y) * Wide + x];
                for (int k = 0; k < 3; k++)
                {
                    // Seen in the water it is this times what the game's water takes of it.
                    float wanted = sky[k] * strength * Mathf.Lerp(game[k], Mirrored(high), real);
                    float apart = Mathf.Max(Mathf.Abs(up[k] * game[k] - wanted), Mathf.Abs(down[k] * game[k] - wanted));
                    if (!(apart <= most)) most = apart;
                }
            }
            return most;
        }

        private static float Mean(Color[] p)
        {
            float sum = 0f;
            foreach (Color c in p) sum += c.g;
            return sum / p.Length;
        }

        private static string Tell(Color sum) { return (sum.r / sum.a).ToString("0.000") + " " + (sum.g / sum.a).ToString("0.000") + " " + (sum.b / sum.a).ToString("0.000"); }

        private static string Cost(Reflections it, Hour h, Material clouds, int round)
        {
            Reflections.Scene scene = Tell(h, clouds);
            for (int i = 0; i < 12; i++) it.BeforeDrawing(scene);
            Read(it.Picture, 8f);
            System.Diagnostics.Stopwatch clock = System.Diagnostics.Stopwatch.StartNew();
            const int sides = 600;
            for (int i = 0; i < sides; i++) it.BeforeDrawing(scene);
            RenderTexture.active = it.Picture;
            Texture2D one = new Texture2D(1, 1, TextureFormat.RGBAHalf, false, true);
            one.ReadPixels(new Rect(0, 0, 1, 1), 0, 0);
            RenderTexture.active = null;
            return (clock.Elapsed.TotalMilliseconds / sides).ToString("0.000");
        }

        /// <summary>The game's formula for the sky, apart from the haze in front of it.</summary>
        private static Color Sky(Hour h, Vector3 d)
        {
            Vector3 air = Rayleigh(h);
            float way = Mathf.Max(d.y + 0.06f, 0.06f), sun = Vector3.Dot(d, h.ToSun.normalized), glow = Mathf.Pow(Phase.y - Phase.z * sun, -1.5f);
            Color c = Color.black;
            float[] light = new float[3], night = new float[3];
            for (int k = 0; k < 3; k++)
            {
                float dark = h.Zenith[k] * 8f / way;
                night[k] = dark * (2f - dark);
                float through = Mathf.Exp(-(air[k] * 8f / way + 0.0036f * 1.2f / way));
                light[k] = h.Sky.x * (1f - through - through * night[k]) + through * night[k];
            }
            for (int k = 0; k < 3; k++)
            {
                float dust = h.Dust * 0.007776f * air.x / air[k], sum = (0.75f * light[k] + 1.2f / way * light[k] / light[0] * dust * Phase.x * glow) * (1f + sun * sun) * h.Sky.y + night[k] * h.Horizon[k];
                float seen = 1f - Mathf.Exp(-sum);
                c[k] = seen * seen;
            }
            return c;
        }

        private static Color Told(Vector3 d) { return new Color(d.x * 0.5f + 0.5f, d.y * 0.5f + 0.5f, d.z * 0.5f + 0.5f); }

        /// <summary>The direction of a place on a side of a cube texture, by the rules of Direct3D. Across goes to the right, and down is down.</summary>
        private static Vector3 Place(CubemapFace side, float across, float down)
        {
            switch (side)
            {
                case CubemapFace.PositiveX: return new Vector3(1f, -down, -across).normalized;
                case CubemapFace.NegativeX: return new Vector3(-1f, -down, across).normalized;
                case CubemapFace.PositiveY: return new Vector3(across, 1f, down).normalized;
                case CubemapFace.NegativeY: return new Vector3(across, -1f, -down).normalized;
                case CubemapFace.PositiveZ: return new Vector3(across, -down, 1f).normalized;
                default: return new Vector3(-across, -down, -1f).normalized;
            }
        }

        private delegate Color Wanted(Vector3 d);

        private static float Off(Color[] seen, Wanted wanted) { return Off(seen, wanted, -2f); }

        /// <summary>The largest difference from what should be seen in any direction above a height.</summary>
        private static float Off(Color[] seen, Wanted wanted, float above)
        {
            float most = 0f;
            for (int y = 3; y < High; y += 7) for (int x = 3; x < Wide; x += 7)
            {
                float turn = ((x + 0.5f) / Wide * 2f - 1f) * Mathf.PI, height = ((y + 0.5f) / High - 0.5f) * Mathf.PI;
                Vector3 d = new Vector3(Mathf.Cos(height) * Mathf.Sin(turn), Mathf.Sin(height), Mathf.Cos(height) * Mathf.Cos(turn));
                if (d.y < above) continue;
                Color a = seen[y * Wide + x], b = wanted(d);
                for (int k = 0; k < 3; k++) { float apart = Mathf.Abs(a[k] - b[k]); if (!(apart <= most)) most = apart; }
            }
            return most;
        }

        /// <summary>The view all around, from the back over the front to the back, and from straight down to straight up.</summary>
        internal static Color[] Read(Texture cube, float copy)
        {
            RenderTexture target = new RenderTexture(Wide, High, 0, RenderTextureFormat.ARGBFloat, RenderTextureReadWrite.Linear);
            _reader.SetTexture("_Cube", cube);
            _reader.SetFloat("_Lod", copy);
            Graphics.Blit(null, target, _reader);
            RenderTexture.active = target;
            Texture2D t = new Texture2D(Wide, High, TextureFormat.RGBAFloat, false, true);
            t.ReadPixels(new Rect(0, 0, Wide, High), 0, 0);
            RenderTexture.active = null;
            target.Release();
            Color[] p = t.GetPixels();
            UnityEngine.Object.DestroyImmediate(t);
            UnityEngine.Object.DestroyImmediate(target);
            return p;
        }

        private static void Save(Color[] p, string name)
        {
            Texture2D t = new Texture2D(Wide, High, TextureFormat.RGB24, false);
            Color[] shown = new Color[p.Length];
            for (int i = 0; i < p.Length; i++) shown[i] = p[i].gamma;
            t.SetPixels(shown);
            File.WriteAllBytes("Pictures/mirror " + name + ".png", t.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(t);
        }

        /// <summary>Clouds of our own: four textures of even noise, with the height in the last channel and the slope in the others.</summary>
        internal static Material MakeClouds(Shader numbers)
        {
            Material m = new Material(numbers);
            for (int k = 0; k < 4; k++)
            {
                const int n = 256;
                float[] h = new float[n * n];
                System.Random random = new System.Random(k + 5);
                for (int wave = 0; wave < 60; wave++)
                {
                    int a = random.Next(-9, 10), b = random.Next(-9, 10);
                    float start = (float)random.NextDouble() * 6.28f, tall = 1f / (1f + Mathf.Sqrt(a * a + b * b));
                    for (int i = 0; i < h.Length; i++) h[i] += tall * Mathf.Sin(6.2831853f * (a * (i % n) + b * (i / n)) / n + start);
                }
                float most = 0f;
                foreach (float v in h) most = Mathf.Max(most, Mathf.Abs(v));
                Color[] p = new Color[n * n];
                for (int i = 0; i < p.Length; i++)
                {
                    int x = i % n, y = i / n;
                    float here = h[i] / most, right = h[y * n + (x + 1) % n] / most, up = h[(y + 1) % n * n + x] / most;
                    Vector3 slope = new Vector3((here - right) * 12f, (here - up) * 12f, 1f).normalized;
                    p[i] = new Color(slope.x * 0.5f + 0.5f, slope.y * 0.5f + 0.5f, slope.z * 0.5f + 0.5f, here * 0.5f + 0.5f);
                }
                Texture2D t = new Texture2D(n, n, TextureFormat.ARGB32, true, true);
                t.SetPixels(p);
                t.Apply();
                m.SetTexture("_Noise" + k, t);
            }
            m.SetFloat("_NoiseTiling", 2f); m.SetFloat("_NoiseOctavesCount", 4f); m.SetFloat("_NormalAmplitude", 0.6f); m.SetFloat("_Smoothness", 0f);
            m.SetVector("_AmplitudeFactor", new Vector4(0.5f, 1f / 1.5f, 1f / 1.75f, 1f / 1.875f)); m.SetVector("_FrequencyFactor", new Vector4(2.3f, 2.3f));
            m.SetVector("_PlanetTangent", new Vector4(1f, 0f, 0f)); m.SetVector("_PlanetBiTangent", new Vector4(0f, 0f, 1f));
            return m;
        }
    }
}
