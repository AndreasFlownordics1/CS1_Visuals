using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading;
#if UNITY_EDITOR
using UnityEditor;
#endif
using UnityEngine;

namespace CS1Visuals
{
    /// <summary>
    /// Paints the ground with the real GroundPaint.cs and checks that edges fit together, that colors are the ones wanted and that the
    /// smaller copies keep them. With a folder "ground" in the project, pictures land there. Then the real Ground.cs gives a pretend city
    /// natural ground, a map theme and its own ground back.
    /// </summary>
    public static class GroundTest
    {
        private static readonly string[] Names = { "given", "grass", "earth", "gravel", "paving", "road" };
        private static readonly Vector3 Eye = new Vector3(0.2126f, 0.7152f, 0.0722f);

        public static void Run()
        {
            string report = "";
            int code = 0;
            ColorSpace before = PlayerSettings.colorSpace;
            PlayerSettings.colorSpace = ColorSpace.Linear;
            try { report = Test(); } catch (Exception e) { report = "EXCEPTION " + e; code = 4; }
            PlayerSettings.colorSpace = before;
            File.WriteAllText("test.txt", report);
            EditorApplication.Exit(code);
        }

        private static string Test()
        {
            Shader shader = null;
            AssetBundle bundle = AssetBundle.LoadFromFile(Path.GetFullPath("Bundle/cs1_visuals"));
            foreach (Shader s in bundle.LoadAllAssets<Shader>()) if (s.name.EndsWith("/Ground")) shader = s;
            bundle.Unload(false);
            GroundPaint paint = GroundPaint.Create(shader);
            if (paint == null) throw new Exception("The shader is missing or does not run.");
            string r = Result(QualitySettings.activeColorSpace == ColorSpace.Linear, "calculates with plain light like the game");
            bool pictures = Directory.Exists("ground");
            // About the grass of a tropical map.
            Texture2D green = Flat(256, new Color32(29, 33, 14, 255));
            // The very first drawing in a new editor comes before its shaders are ready.
            GroundPaint.Remove(paint.Paint(null, GroundPaint.Grass, 256, green, 1, GroundPaint.Look.Plain));
            for (int kind = GroundPaint.Grass; kind <= GroundPaint.Road; kind++)
            {
                GroundPaint.Look look = GroundPaint.Look.Plain;
                look.Variety = 1f;
                int size = kind == GroundPaint.Grass ? 4096 : 2048;
                RenderTexture t = paint.Paint(null, kind, size, green, 1, look);
                Read(t, 1);
                Stopwatch clock = Stopwatch.StartNew();
                for (int i = 0; i < 10; i++) paint.Paint(t, kind, size, green, 1, look);
                Read(t, 1);
                double each = clock.Elapsed.TotalMilliseconds / 10;
                Color[] p = Read(t, 0);
                Vector3 mean = Mean(p), small = Mean(Read(t, 6)), near = Mean(Read(t, 3));
                float light = Vector3.Dot(mean, Eye), inside = Step(p, size, size / 2), edge = Step(p, size, size - 1);
                r += string.Format("{0}: {1} pixels in {2:0.0} ms, color {3:0.0000} {4:0.0000} {5:0.0000}, contrast {6:0} %, height {7:0.00}\r\n", Names[kind], size, each, mean.x, mean.y, mean.z, Contrast(p, light) * 100f, Height(p));
                r += Result(Mathf.Abs(edge / inside - 1f) < 0.12f, Names[kind] + ": the edges fit together (step " + inside.ToString("0.000") + " inside, " + edge.ToString("0.000") + " across the edge)");
                r += Result((mean - small).magnitude < 0.02f * mean.magnitude, Names[kind] + ": the smaller copies keep the color (" + (small.x / mean.x).ToString("0.000") + " " + (small.y / mean.y).ToString("0.000") + " " + (small.z / mean.z).ToString("0.000") + ")");
                light = Vector3.Dot(near, Eye);
                r += Result(Contrast(Read(t, size == 4096 ? 6 : 5), light) < 0.5f * Contrast(Read(t, 3), light), Names[kind] + ": patches fade where they would look like tiles");
                look.Variety = 0f;
                float still = Vector3.Dot(Mean(Read(paint.Paint(t, kind, size, green, 1, look), 3)), Eye);
                r += Result(Mathf.Abs(still / light - 1f) < 0.05f, Names[kind] + ": patches change no brightness on average (" + (still / light).ToString("0.000") + ")");
                look.Variety = 1f;
                look.Light = 1.5f;
                float bright = Vector3.Dot(Mean(Read(paint.Paint(t, kind, size, green, 1, look), 3)), Eye);
                r += Result(Mathf.Abs(bright / light - 1.5f) < 0.03f, Names[kind] + ": brightness does what it says (" + (bright / light).ToString("0.000") + ")");
                if (pictures) { look.Light = 1f; Save(paint.Paint(t, kind, size, green, 1, look), "ground/our " + Names[kind] + ".png"); }
                GroundPaint.Remove(t);
            }

            // A given texture: stripes in both directions, so a pattern that repeats is easy to find.
            Texture2D pattern = new Texture2D(512, 512, TextureFormat.ARGB32, true, false);
            Color[] marks = new Color[512 * 512];
            System.Random dice = new System.Random(5);
            for (int i = 0; i < marks.Length; i++)
            {
                float v = 0.25f + 0.1f * (float)dice.NextDouble() + (i % 512 < 24 ? 0.1f : 0f) + (i / 512 < 24 ? 0.1f : 0f);
                marks[i] = new Color(v, v * 0.95f, v * 0.7f, 0.5f);
            }
            pattern.SetPixels(marks);
            pattern.Apply(true);
            pattern.wrapMode = TextureWrapMode.Repeat;
            pattern.filterMode = FilterMode.Trilinear;
            RenderTexture same = paint.Paint(null, GroundPaint.Given, 512, pattern, 1, GroundPaint.Look.Plain);
            float off = 0f;
            Color[] copy = Read(same, 0);
            for (int i = 0; i < copy.Length; i++) off += Mathf.Abs(copy[i].g - marks[i].linear.g) + Mathf.Abs(copy[i].a - marks[i].a);
            r += Result(off / copy.Length < 0.003f, "given: a plain copy is the texture itself (" + (off / copy.Length).ToString("0.0000") + " away)");
            int copies = GroundPaint.Copies(512, 2048, 0.03f);
            r += Result(copies == 4 && GroundPaint.Copies(512, 512, 0.03f) == 1 && GroundPaint.Copies(4096, 4096, 0.01f) == 1, "given: as many copies as fit without losing detail");
            r += Result(GroundPaint.Copies(4096, 4096, 0.03f) == 2 && GroundPaint.Copies(1024, 2048, 0.06f) == 2 && GroundPaint.Copies(1024, 2048, 0.5f) == 4, "given: and more where the pattern would repeat within a short distance");
            RenderTexture mixed = paint.Paint(null, GroundPaint.Given, 2048, pattern, copies, GroundPaint.Look.Plain);
            Color[] m = Read(mixed, 0);
            Vector3 want = Mean(copy), got = Mean(m);
            r += Result((want - got).magnitude < 0.03f * want.magnitude, "given: mixed pieces keep the color (" + got.x.ToString("0.0000") + " for " + want.x.ToString("0.0000") + ")");
            r += Result(Mathf.Abs(Contrast(m, Vector3.Dot(got, Eye)) / Contrast(copy, Vector3.Dot(want, Eye)) - 1f) < 0.1f, "given: mixed pieces keep the contrast");
            float before = 0.999f, after = Repeats(m, 2048, 512);
            r += Result(after < 0.4f, "given: the pattern no longer repeats (" + after.ToString("0.00") + " alike, " + before.ToString("0.00") + " before)");
            r += Result(Mathf.Abs(Step(m, 2048, 2047) / Step(m, 2048, 1024) - 1f) < 0.15f, "given: the edges fit together");
            GroundPaint.Look calm = GroundPaint.Look.Plain;
            calm.Calm = true;
            Texture2D sand = Flat(64, new Color32(138, 122, 81, 255));
            Vector3 loud = Mean(new Color[] { ((Color)new Color32(138, 122, 81, 255)).linear }), quiet = Mean(Read(paint.Paint(same, GroundPaint.Given, 512, sand, 1, calm), 0));
            r += Result(quiet.z / quiet.x > loud.z / loud.x * 1.3f && Vector3.Dot(quiet, Eye) < 0.14f, "given: strong colors become calm (" + quiet.x.ToString("0.000") + " " + quiet.y.ToString("0.000") + " " + quiet.z.ToString("0.000") + ")");
            // Read() changes the active target too. Check Paint itself, before any readback, in both modes.
            bool originalWrite = GL.sRGBWrite;
            RenderTexture originalTarget = RenderTexture.active;
            foreach (bool write in new bool[] { false, true })
            {
                GL.sRGBWrite = write;
                paint.Paint(same, GroundPaint.Given, 512, sand, 1, calm);
                r += Result(GL.sRGBWrite == write && RenderTexture.active == originalTarget, "paint restores target and sRGB write " + write);
            }
            GL.sRGBWrite = originalWrite;
            GroundPaint.Look dry = GroundPaint.Look.Plain;
            Vector3 grass = Mean(Read(paint.Paint(same, GroundPaint.Given, 512, green, 1, dry), 0));
            dry.Dry = 1f;
            Vector3 yellow = Mean(Read(paint.Paint(same, GroundPaint.Given, 512, green, 1, dry), 0));
            dry.Dry = -1f;
            Vector3 fresh = Mean(Read(paint.Paint(same, GroundPaint.Given, 512, green, 1, dry), 0));
            r += Result(yellow.x / yellow.y > 1.2f * grass.x / grass.y && fresh.x / fresh.y < 0.8f * grass.x / grass.y, "given: grass can be drier or fresher");
            r += Result(Mathf.Abs(Vector3.Dot(yellow, Eye) / Vector3.Dot(grass, Eye) - 1f) < 0.06f && Mathf.Abs(Vector3.Dot(fresh, Eye) / Vector3.Dot(grass, Eye) - 1f) < 0.06f, "given: and stays about as bright");
            GroundPaint.Remove(same);
            GroundPaint.Remove(mixed);
            paint.Destroy();
            return r + City(shader);
        }

        // Everything the game's shaders read about the ground, and what a theme calls it.
        private static readonly string[] Places = { "_TerrainGrassDiffuse", "_TerrainRuinedDiffuse", "_TerrainPavementDiffuse", "_TerrainGravelDiffuse", "_TerrainCliffDiffuse", "_TerrainOreDiffuse",
            "_TerrainOilDiffuse", "_TerrainSandDiffuse", "_TerrainCliffSandNormal", "_WaterNormal", "_WaterFoam", "_RoadUpwardDiffuse", "_RoadDownwardDiffuse", "_BuildingBaseDiffuse", "_BuildingBaseNormal", "_BuildingFloorDiffuse" };
        private static readonly string[] Theirs = { "grassDiffuseAsset", "ruinedDiffuseAsset", "pavementDiffuseAsset", "gravelDiffuseAsset", "cliffDiffuseAsset", "oreDiffuseAsset",
            "oilDiffuseAsset", "sandDiffuseAsset", "cliffSandNormalAsset", "waterNormalAsset", "waterFoamAsset", "upwardRoadDiffuse", "downwardRoadDiffuse", "buildingBaseDiffuse", "buildingBaseNormal", "buildingFloorDiffuse" };
        private static readonly string[] Numbers = { "_TerrainTextureTiling1", "_TerrainTextureTiling2", "_GrassPollutionColorOffset", "_GrassFieldColorOffset", "_GrassFertilityColorOffset", "_GrassForestColorOffset",
            "_WaterColorClean", "_WaterColorDirty", "_WaterColorUnder" };
        private const string Meadow = "111/Meadow.crp", Town = "222/Town.crp";

        private static Texture Of(string place) { return Shader.GetGlobalTexture(place); }
        private static Vector4 Say(string number) { return Shader.GetGlobalVector(number); }
        private static bool Close(float a, float b) { return Mathf.Abs(a - b) < 1e-5f; }

        private static string City(Shader shader)
        {
            string r = "", folder = Path.GetFullPath("themes");
            Texture[] own = new Texture[Places.Length];
            for (int i = 0; i < own.Length; i++) Shader.SetGlobalTexture(Places[i], own[i] = Flat(i == 0 ? 1024 : 64, new Color32((byte)(40 + i * 5), (byte)(60 + i * 3), 30, 200), Places[i].Contains("Normal")));
            // The numbers of the game's tropical maps.
            Vector4[] numbers = { new Vector4(0.061f, 0.033f, 0.006f, 0.006f), new Vector4(0.029f, 0.06f, 0.031f, 0.032f), new Vector4(0.03f, 0.015f, 0.04f, 0.006f), new Vector4(0.06f, 0.08f, -0.1f, 0f),
                new Vector4(0.03f, 0.035f, 0.01f, 0f), new Vector4(-0.009f, -0.009f, -0.004f, 0f) };
            for (int i = 0; i < 9; i++) if (i < 6) Shader.SetGlobalVector(Numbers[i], numbers[i]); else Shader.SetGlobalColor(Numbers[i], new Color(0.1f * i - 0.5f, 0.3f, 0.4f, 0.7f));
            numbers = Array.ConvertAll<string, Vector4>(Numbers, Say);

            TestPackage file = new TestPackage();
            for (int i = 0; i < Theirs.Length; i++) file.Texture(Theirs[i], i == 0 ? 2048 : 512, i == 0 ? 2048 : 512, true, Theirs[i].Contains("Normal"), i == 2 ? 1 : 0, 100, 60 + i * 8, 50, 120);
            string[] often = { "grassTiling", "ruinedTiling", "pavementTiling", "gravelTiling", "cliffDiffuseTiling", "oreTiling", "oilTiling", "sandDiffuseTiling", "cliffSandNormalTiling" };
            for (int i = 0; i < often.Length; i++) file.Number(often[i], 0.01f * (i + 1));
            file.Numbers("grassPollutionColorOffset", 0.1f, 0.2f, 0.3f).Numbers("grassFieldColorOffset", 0.01f, 0.02f, 0.03f).Numbers("grassFertilityColorOffset", 0.04f, 0.05f, 0.06f).Numbers("grassForestColorOffset", -0.01f, -0.02f, -0.03f);
            file.Numbers("waterClean", 0.2f, 0.4f, 0.6f, 1f).Numbers("waterDirty", 0.3f, 0.2f, 0.1f, 1f).Numbers("waterUnder", 0.5f, 0.6f, 0.7f, 1f);
            file.Save(folder + "/" + Meadow, "Meadow", true);
            TestPackage laid = new TestPackage().Number("grassTiling", 0.015f);
            foreach (int i in new int[] { 0, 1, 4 }) laid.Texture(Theirs[i], 512, 512, true, false, 0, 100, 60, 50, 120);
            laid.Finer(Theirs[0], 512, 512, false, 100, 60, 50, 120).Finer(Theirs[4], 512, 512, false, 100, 60, 50, 120).Save(folder + "/" + Town, "Town", true);

            List<string> log = new List<string>();
            string[] chosen = new string[Parts.All.Length];
            Func<Part, string> from = delegate(Part p) { return chosen[(int)p] ?? Parts.Automatic; };
            Ground.Sliders plain = Ground.Sliders.Neutral, lively = plain;
            lively.Variety = 1f;
            Ground g = new Ground(shader, Path.GetFullPath("../../assets/Ground/Ground.txt"), new ThemeFolders { Workshop = folder, Own = folder + "/own" }, true, 12000, log.Add);
            r += Result(g.Resolve(Part.Grass, from(Part.Grass)) == Parts.Recommended && g.Resolve(Part.Water, from(Part.Water)) == Parts.Recommended && Same(own, numbers) && !g.Busy, "city: starts with the map's own ground");
            r += Best(g, from, lively, own, numbers) + Damaged(shader, folder, from, lively);

            foreach (Part p in Parts.All) chosen[(int)p] = Parts.Map;
            g.Apply(from, lively, true, false);
            Until(g);
            r += Result(Same(own, numbers), "city: preset variety leaves the map's own textures and tiling intact");

            foreach (Part p in Parts.All) chosen[(int)p] = Parts.Natural;
            r += Result(g.Resolve(Part.Water, from(Part.Water)) == Parts.Map, "city: there is no natural water");
            Texture last = Of(Places[0]);
            g.Apply(from, lively, true, false);
            r += Result(g.Busy && Of(Places[0]) == last, "city: nothing changes until the new ground is ready");
            r += "        natural ground " + Until(g) + "\r\n";
            Vector4 one = Say(Numbers[0]), two = Say(Numbers[1]);
            r += Result(Of(Places[0]) is RenderTexture && Of(Places[0]).width == 4096 && Of(Places[1]).width == 2048 && Of(Places[11]).width == 2048 && Of(Places[4]) is RenderTexture, "city: grass, earth, roads and rock are painted");
            r += Result(Of(Places[5]) == own[5] && Of(Places[8]) == own[8] && Of(Places[9]) == own[9] && Of(Places[13]) == own[13], "city: and the rest is the map's own");
            r += Result(Close(two.x, 1f / 128f) && Close(one.y, 1f / 64f) && Close(two.y, 1f / 32f) && Close(one.x, 1f / 32f) && Close(one.w, 0.006f) && Close(one.z, 0.006f / 4f) && Close(two.z, 0.031f), "city: each is laid out in its own size");
            r += Result(Close(Say(Numbers[4]).y, 0.0043f) && Close(Say(Numbers[2]).x, 0.01f) && Close(Say(Numbers[2]).w, 0.006f) && Say(Numbers[6]) == numbers[6], "city: fertile land is calm and the water is the map's own");
            Ground.Sliders wide = lively;
            wide.Sizes.Grass = 2f;
            g.Apply(from, wide, true, false);
            Until(g);
            r += Result(Close(Say(Numbers[1]).x, 1f / 256f) && Close(Say(Numbers[0]).y, 1f / 64f), "city: natural grass can be larger too");
            g.Apply(from, lively, true, false);
            Until(g);
            Texture painted = Of(Places[0]);

            g.Apply(from, plain, true, true);
            r += Result(Same(own, numbers) && !g.Busy, "city: the map's own ground shows at once while comparing");
            g.Apply(from, lively, true, false);
            r += Result(Of(Places[0]) == painted && Close(Say(Numbers[1]).x, 1f / 128f), "city: and ours is back at once");
            r += "        " + Until(g) + "\r\n";

            Vector3 before = Average(Places[0]);
            Stopwatch clock0 = new Stopwatch();
            Ground.Sliders moved = lively;
            moved.Fertile.Strength = 0f;
            moved.Grass = 2f;
            g.Apply(from, moved, true, false);
            Until(g);
            r += Result(Close(Say(Numbers[4]).y, 0f) && Close(Say(Numbers[2]).x, 0.02f) && Mathf.Abs(Average(Places[0]).y / before.y - 2f) < 0.06f, "city: sliders change the grass and what grows in it");
            for (int i = 0; i < 4; i++) { moved.Grass = 1f + 0.1f * i; g.Apply(from, moved, true, false); g.EveryFrame(); g.EveryFrame(); Thread.Sleep(20); }
            bool coarse = Of(Places[0]).width == 2048;
            Until(g);
            r += Result(coarse && Of(Places[0]).width == 4096 && Mathf.Abs(Average(Places[0]).y / before.y - 1.3f) < 0.05f, "city: a moving slider paints a coarser ground, and the fine one when it rests");
            g.Apply(from, lively, false, false);
            Until(g);
            r += Result(Of(Places[0]).width == 2048 && Of(Places[1]).width == 1024, "city: light quality paints half the size");

            // Ore and the color under trees from a theme, while oil, earth and grass stay as they are.
            chosen[(int)Part.Ore] = chosen[(int)Part.Forest] = Meadow;
            g.Apply(from, lively, true, false);
            r += "        ore and forest " + Until(g) + "\r\n";
            two = Say(Numbers[1]);
            r += Result(Of(Places[5]) != own[5] && Of(Places[5]).width == 512 && Close(two.z, 0.06f) && Of(Places[6]) == own[6] && Close(two.w, 0.032f) && Of(Places[1]) is RenderTexture && Close(Say(Numbers[4]).y, 0.0043f), "city: ore comes from a theme, and the rest stays");
            Vector4 grown = Say(Numbers[5]);
            float high = Height(Small(Places[0]));
            Vector3 here = Average(Places[0]), there = Mean(new Color[] { ((Color)new Color32(99, 57, 49, 255)).linear });
            string shares = "";
            bool fits = true;
            for (int i = 0; i < 3; i++)
            {
                float ours = grown[i] * high / here[i], theirs = -0.01f * (i + 1) * 120 / 255 / there[i];
                fits &= Mathf.Abs(ours / theirs - 1f) < 0.08f;
                shares += " " + (ours * 100f).ToString("0") + " for " + (theirs * 100f).ToString("0") + " %";
            }
            r += Result(fits, "city: trees take the same share from this grass as from the theme's own," + shares);
            Ground.Sliders soil = lively;
            soil.Forest.Light = -1f;
            soil.Fertile.Color = 1f;
            clock0.Reset();
            clock0.Start();
            g.Apply(from, soil, true, false);
            clock0.Stop();
            Vector4 dark = Say(Numbers[5]), brown = Say(Numbers[4]);
            float darker = (here.y + dark.y * high) / (here.y + grown.y * high), browner = (here.x + brown.x * high) / (here.y + brown.y * high);
            r += Result(Mathf.Abs(darker - 1f / 3f) < 0.06f && browner > 1.5f && Say(Numbers[3]).x > Say(Numbers[3]).y, "city: the sliders for forest and fertile land change their colors at once (" + darker.ToString("0.00") + " as bright, " + browner.ToString("0.0") + " times more red than green, in " + clock0.Elapsed.TotalMilliseconds.ToString("0.00") + " ms)");
            // Gravel from a theme while the earth stays, though both follow the same slider.
            Texture earth = Of(Places[1]);
            Vector3 stones = Average(Places[3]), soilThere = Average(Places[1]);
            chosen[(int)Part.Gravel] = Meadow;
            g.Apply(from, lively, true, false);
            Until(g);
            Vector3 others = Average(Places[3]);
            r += Result(g.Resolve(Part.Gravel, Meadow) == Meadow && (others - stones).magnitude > 0.01f && Of(Places[1]) == earth && (Average(Places[1]) - soilThere).magnitude < 0.0001f, "city: gravel comes from a theme, and the earth stays (" + stones + " to " + others + ")");
            chosen[(int)Part.Gravel] = Parts.Natural;
            chosen[(int)Part.Ore] = Parts.Map;
            chosen[(int)Part.Forest] = Parts.Map;
            g.Apply(from, lively, true, false);
            Until(g);
            r += Result(Of(Places[5]) == own[5] && Close(Say(Numbers[1]).z, 0.031f) && Say(Numbers[5]).x < 0f && Say(Numbers[5]).x > -0.009f, "city: and the map's own is back, fitted to this grass too (" + Say(Numbers[5]).x.ToString("0.0000") + ")");

            foreach (Part p in Parts.All) chosen[(int)p] = Meadow;
            g.Apply(from, plain, true, false);
            r += "        the theme " + Until(g) + "\r\n";
            bool all = true;
            for (int i = 0; i < Theirs.Length; i++)
            {
                Texture t = Of(Places[i]);
                bool good = t.width == (i == 0 ? 2048 : 512) && t != own[i] && t.wrapMode == TextureWrapMode.Repeat && (i == 2) == (t is RenderTexture);
                if (!good) { all = false; r += "        " + Places[i] + " is " + t + " with " + t.width + " pixels\r\n"; }
            }
            r += Result(all, "city: a theme brings all its textures, and one without smaller copies gets them");
            one = Say(Numbers[0]);
            two = Say(Numbers[1]);
            r += Result(Close(two.x, 0.01f) && Close(one.y, 0.02f) && Close(one.x, 0.03f) && Close(two.y, 0.04f) && Close(one.w, 0.05f) && Close(two.z, 0.06f) && Close(two.w, 0.07f) && Close(one.z, 0.08f) && Close(Say(Numbers[2]).w, 0.09f), "city: and lays them out as it wants");
            // Larger textures are laid out less often, each by its own slider. The bumps of cliffs follow the cliffs.
            Texture gravelThere = Of(Places[3]), oreThere = Of(Places[5]);
            Ground.Sliders sized = plain;
            sized.Sizes.Gravel = 2f;
            sized.Sizes.Rock = 0.5f;
            sized.Sizes.Ore = 4f;
            g.Apply(from, sized, true, false);
            Until(g);
            Vector4 oneSized = Say(Numbers[0]), twoSized = Say(Numbers[1]);
            r += Result(Close(twoSized.y, 0.02f) && Close(oneSized.w, 0.1f) && Close(Say(Numbers[2]).w, 0.18f) && Close(twoSized.z, 0.015f) && Close(twoSized.x, 0.01f) && Close(oneSized.y, 0.02f) && Close(oneSized.x, 0.03f) && Close(oneSized.z, 0.08f) && Close(twoSized.w, 0.07f)
                && Of(Places[3]) == gravelThere && Of(Places[5]) == oreThere, "city: a slider changes the size of one texture, and nothing is loaded again");
            g.Apply(from, sized, true, true);
            r += Result(Same(own, numbers), "city: comparing shows the map's own sizes");
            g.Apply(from, plain, true, false);
            Until(g);
            r += Result(Say(Numbers[0]) == one && Say(Numbers[1]) == two, "city: and back at 100 % they are as the theme wants");
            Shader.SetGlobalColor("_CS1VTest", new Color(0.2f, 0.4f, 0.6f, 0.7f));
            r += Result(Close(Say(Numbers[2]).z, 0.3f) && Close(Say(Numbers[5]).y, -0.02f) && Say(Numbers[6]) == Say("_CS1VTest"), "city: with its own colors for grass and water");
            Color32 want = new Color32(100, 60, 50, 120);
            Vector3 got = Average(Places[0]);
            r += Result(Mathf.Abs(got.x - ((Color)want).linear.r) < 0.012f && Mathf.Abs(got.y - ((Color)want).linear.g) < 0.006f, "city: the colors are those in the file (" + got.x.ToString("0.000") + " " + got.y.ToString("0.000") + " " + got.z.ToString("0.000") + ")");

            g.Apply(from, lively, true, false);
            Until(g);
            r += Result(Of(Places[0]) is RenderTexture && Of(Places[0]).width == 4096 && Close(Say(Numbers[1]).x, 0.005f) && (Average(Places[0]) - got).magnitude < 0.02f * got.magnitude, "city: a theme's grass is mixed so that it does not repeat, in the same color");

            // One that was laid out for this mod already has its patches.
            foreach (Part p in Parts.All) chosen[(int)p] = Town;
            g.Apply(from, lively, true, false);
            Until(g);
            Texture2D fine = Of(Places[0]) as Texture2D, rock = Of(Places[4]) as Texture2D;
            r += Result(fine != null && fine.format == TextureFormat.BC7 && fine.width == 512 && rock != null && rock.format == TextureFormat.BC7 && Of(Places[1]) is RenderTexture && Close(Say(Numbers[1]).x, 0.015f),
                "city: a finished theme shows its finer textures as they are, and only the others are mixed");
            g.Apply(from, plain, true, false);
            Until(g);
            r += Result(Of(Places[0]) is RenderTexture && Close(Say(Numbers[1]).x, 0.015f) && Of(Places[4]) is Texture2D, "city: and the slider evens out its grass like that of the recommended ground");
            foreach (Part p in Parts.All) chosen[(int)p] = Meadow;
            g.Apply(from, lively, true, false);
            Until(g);
            chosen[(int)Part.Water] = Parts.Map;
            chosen[(int)Part.Roads] = Parts.Natural;
            chosen[(int)Part.Grass] = "999/Gone.crp";
            g.Apply(from, lively, true, false);
            Until(g);
            r += Result(Of(Places[9]) == own[9] && Say(Numbers[6]) == numbers[6] && Of(Places[11]).width == 2048 && Of(Places[1]) != own[1], "city: each part can come from another place");
            r += Result(g.Resolve(Part.Grass, from(Part.Grass)) == Parts.Recommended && Close(Say(Numbers[1]).x, 1f / 64f) && log.Count == 1 && log[0].Contains("Gone") && g.Broken("999/Gone.crp"), "city: a theme that is gone gives way to the recommended ground, and the log says so once");

            // Another mod gives the map a new grass texture and other water.
            Texture2D foreign = Flat(128, new Color32(200, 10, 10, 255));
            Shader.SetGlobalTexture(Places[0], foreign);
            Shader.SetGlobalVector(Numbers[7], new Vector4(9f, 8f, 7f, 6f));
            Stopwatch clock = Stopwatch.StartNew();
            while (clock.ElapsedMilliseconds < 1200) { g.EveryFrame(); Thread.Sleep(5); }
            Until(g);
            own[0] = foreign;
            numbers[7] = new Vector4(9f, 8f, 7f, 6f);
            r += Result(Of(Places[0]) != foreign && Of(Places[0]).width == 4096 && Say(Numbers[7]) == numbers[7], "city: notices when another mod changes the map's own ground");

            GroundSample sample = new GroundSample();
            g.Sample("ruinedDiffuseAsset", false, sample);
            r += Result(sample.Width == 256 && Mathf.Abs(sample.Meters - 1f / 0.033f) < 0.01f && Mathf.Abs(sample.Pixels[0] - 45) < 2 && Mathf.Abs(sample.Pixels[1] - 63) < 2 && sample.Pixels[3] == 200, "city: reads the map's own earth for a picture (" + sample.Pixels[0] + " " + sample.Pixels[1] + " " + sample.Pixels[2] + ")");
            g.Sample("grassDiffuseAsset", true, sample);
            r += Result(sample.Cut && Close(sample.Meters, 32f) && sample.Pixels[1] > sample.Pixels[2] && sample.Pixels[1] != sample.Pixels[401], "city: and natural grass");
            g.Sample("waterNormalAsset", false, sample);
            r += Result(sample.Directions && Mathf.Abs(sample.Pixels[1] - 87) < 3, "city: and waves, as they are stored (" + sample.Pixels[1] + ")");

            const string workshop = "C:/Program Files (x86)/Steam/steamapps/workshop/content/255710";
            Theme large = Themes.Find(null, new ThemeFolders { Workshop = workshop, Own = folder }, delegate { return false; }, delegate { }).Find(delegate(Theme t) { return t.Texture("grassDiffuseAsset") != null && t.Texture("grassDiffuseAsset").Width >= 4096; });
            if (large != null)
            {
                g.Remove();
                g = new Ground(shader, "", new ThemeFolders { Workshop = workshop, Own = folder }, true, 12000, log.Add);
                foreach (Part p in Parts.All) chosen[(int)p] = large.Key;
                g.Apply(from, lively, true, false);
                r += "        a large theme " + Until(g) + "\r\n        " + g.State.Replace(large.Key, "theme") + "\r\n";
            }

            foreach (Part p in Parts.All) chosen[(int)p] = Meadow;
            g.Apply(from, moved, true, false);
            g.EveryFrame();
            g.Remove();
            r += Result(Same(own, numbers), "city: gives everything back, also in the middle of loading");

            g = new Ground(shader, "", new ThemeFolders { Workshop = folder, Own = folder + "/own" }, false, 12000, log.Add);
            g.LeaveToThemeMixer();
            Shader.SetGlobalTexture(Places[0], own[1]);
            Shader.SetGlobalVector(Numbers[1], Vector4.one);
            g.Apply(from, moved, true, false);
            g.EveryFrame();
            g.Remove();
            r += Result(!g.Busy && Of(Places[0]) == own[1] && Say(Numbers[1]) == Vector4.one, "city: Theme Mixer owns textures and tiling even on shutdown");
            Shader.SetGlobalTexture(Places[0], own[0]);
            Shader.SetGlobalVector(Numbers[1], numbers[1]);
            return r;
        }

        /// <summary>The ground that comes with the mod.</summary>
        private static string Best(Ground g, Func<Part, string> from, Ground.Sliders lively, Texture[] own, Vector4[] numbers)
        {
            string r = "";
            g.Apply(from, lively, true, false);
            r += Result(g.Busy && Same(own, numbers), "best: nothing changes until it is ready");
            r += "        the recommended ground " + Until(g) + "\r\n        " + g.State + "\r\n";
            int[] sizes = { 4096, 2048, 2048, 2048, 4096, 0, 0, 2048, 2048, 2048, 2048, 2048, 0, 0, 0, 0 };
            bool all = true;
            for (int i = 0; i < Places.Length; i++)
            {
                Texture t = Of(Places[i]);
                Texture2D file = t as Texture2D;
                TextureFormat kind = i == 9 ? TextureFormat.DXT5 : i == 10 ? TextureFormat.DXT1 : TextureFormat.BC7;
                bool good = sizes[i] == 0 ? t == own[i] : file != null && file.width == sizes[i] && file.format == kind && file.mipmapCount == Mathf.RoundToInt(Mathf.Log(sizes[i], 2f)) + 1 && file.wrapMode == TextureWrapMode.Repeat;
                if (!good) { all = false; r += "        " + Places[i] + " is " + t + " with " + t.width + " pixels\r\n"; }
            }
            r += Result(all, "best: ten textures from the mod's folder as they are, and the rest is the map's own");
            Texture earth = Of(Places[1]);
            g.Apply(from, lively, false, false);
            Until(g);
            r += Result(Of(Places[0]).width == 2048 && Of(Places[4]).width == 2048 && Of(Places[1]) == earth, "best: Light reloads only sources above 2048");
            g.Apply(from, lively, true, false);
            Until(g);
            r += Result(Of(Places[0]).width == 4096 && Of(Places[4]).width == 4096 && Of(Places[1]) == earth, "best: High brings the original file detail back");
            g.Apply(from, lively, false, false);
            g.EveryFrame();
            g.Apply(from, lively, true, false);
            Until(g);
            r += Result(Of(Places[0]).width == 4096 && Of(Places[4]).width == 4096, "best: a pending Light read cannot replace High");
            Vector4 one = Say(Numbers[0]), two = Say(Numbers[1]);
            r += Result(Close(two.x, 1f / 64f) && Close(one.y, 1f / 32f) && Close(one.x, 1f / 32f) && Close(two.y, 1f / 32f) && Close(one.w, 1f / 128f) && Close(one.z, 1f / 32f) && Close(Say(Numbers[2]).w, 1f / 128f)
                && Close(two.z, numbers[1].z) && Close(two.w, numbers[1].w), "best: each is laid out in its own size");
            Shader.SetGlobalColor("_CS1VTest", new Color(0f, 0.033f, 0.012f, 0.7f));
            r += Result(Close(Say(Numbers[4]).y, 0.0031f) && Close(Say(Numbers[2]).x, 0.01f) && Say(Numbers[6]) == Say("_CS1VTest") && Say(Numbers[7]) == numbers[7], "best: with its own colors for grass and clean water");
            // As they are stored: grass, earth, paving, road and rock
            int[] places = { 0, 1, 2, 11, 4 };
            Color[] colors = { new Color(25.8f, 29f, 17f), new Color(49.4f, 46.8f, 44.4f), new Color(57.7f, 58.7f, 59.3f), new Color(72.3f, 75f, 75.9f), new Color(47.3f, 47.4f, 47.4f) };
            string off = "";
            for (int i = 0; i < places.Length; i++)
            {
                Vector3 got = Average(Places[places[i]]);
                Color want = (colors[i] / 255f).linear;
                if ((got - new Vector3(want.r, want.g, want.b)).magnitude > 0.05f * got.magnitude) off += " " + Places[places[i]] + " " + got.x.ToString("0.0000") + " " + got.y.ToString("0.0000") + " " + got.z.ToString("0.0000");
            }
            r += Result(off == "", "best: in the colors it was made with" + off);

            Texture grass = Of(Places[0]);
            float[] patches = { Patches(Places[0]), Patches(Places[1]), Patches(Places[2]) };
            Vector3 before = Average(Places[0]);
            g.Apply(from, lively, true, true);
            r += Result(Same(own, numbers), "best: the map's own ground shows at once while comparing");
            Ground.Sliders moved = lively;
            moved.Variety = 0f;
            g.Apply(from, moved, true, false);
            r += Result(Of(Places[0]) == grass, "best: and ours is back at once");
            Until(g);
            bool calm = Of(Places[0]) is RenderTexture && Of(Places[0]).width == 4096 && Of(Places[4]).width == 4096 && !(Of(Places[4]) is RenderTexture);
            string how = "";
            for (int i = 0; i < 3; i++) { float now = Patches(Places[i]); calm &= now < 0.4f * patches[i]; how += " " + (patches[i] * 100f).ToString("0.0") + " to " + (now * 100f).ToString("0.0") + " %"; }
            r += Result(calm, "best: without variety its patches are gone," + how);
            r += Result((Average(Places[0]) - before).magnitude < 0.03f * before.magnitude, "best: and the color stays");
            moved.Variety = 2f;
            g.Apply(from, moved, true, false);
            Until(g);
            float twice = Patches(Places[0]) / patches[0];
            r += Result(twice > 1.5f && twice < 3f && (Average(Places[0]) - before).magnitude < 0.03f * before.magnitude, "best: twice the variety makes them stronger (" + twice.ToString("0.00") + " times)");
            g.Apply(from, lively, true, false);
            Until(g);
            r += Result(Of(Places[0]) == grass, "best: and the texture itself is back");
            return r;
        }

        /// <summary>A mod that is not whole must still give the city a ground.</summary>
        private static string Damaged(Shader shader, string folder, Func<Part, string> from, Ground.Sliders lively)
        {
            List<string> log = new List<string>();
            Ground g = new Ground(shader, folder + "/none/Ground.txt", new ThemeFolders { Workshop = folder, Own = folder + "/own" }, true, 12000, log.Add);
            string r = Result(g.Recommended == null && log.Count == 1 && g.Resolve(Part.Grass, Parts.Automatic) == Parts.Natural && g.Resolve(Part.Water, Parts.Recommended) == Parts.Map, "damaged: without its files there is natural ground");
            g.Remove();
            Directory.CreateDirectory(folder + "/cut");
            byte[] start = new byte[200000];
            using (FileStream f = File.OpenRead("../../assets/Ground/Grass.dds")) f.Read(start, 0, start.Length);
            File.WriteAllBytes(folder + "/cut/Grass.dds", start);
            File.WriteAllText(folder + "/cut/Ground.txt", "# One texture\ngrassDiffuseAsset = Grass.dds\ngrassTiling = 0.02\n");
            log.Clear();
            g = new Ground(shader, folder + "/cut/Ground.txt", new ThemeFolders { Workshop = folder, Own = folder + "/own" }, true, 12000, log.Add);
            bool there = g.Recommended != null && log.Count == 0;
            g.Apply(from, lively, true, false);
            Until(g);
            r += Result(there && log.Count == 1 && g.Resolve(Part.Grass, Parts.Recommended) == Parts.Natural && Close(Say(Numbers[1]).x, 1f / 128f), "damaged: and also when a file ends too early");
            g.Remove();
            return r;
        }

        /// <summary>How much lighter and darker the large patches of a texture are.</summary>
        private static float Patches(string place)
        {
            const int wide = 1024, few = 32, each = wide / few;
            RenderTexture middle = RenderTexture.GetTemporary(wide, wide, 0, RenderTextureFormat.ARGBFloat, RenderTextureReadWrite.Linear);
            Graphics.Blit(Of(place), middle);
            Texture2D back = new Texture2D(wide, wide, TextureFormat.RGBAFloat, false, true);
            RenderTexture.active = middle;
            back.ReadPixels(new Rect(0, 0, wide, wide), 0, 0);
            RenderTexture.active = null;
            RenderTexture.ReleaseTemporary(middle);
            Color[] p = back.GetPixels(), spots = new Color[few * few];
            UnityEngine.Object.DestroyImmediate(back);
            for (int i = 0; i < p.Length; i++) spots[i / wide / each * few + i % wide / each] += p[i] / (each * each);
            return Contrast(spots, Vector3.Dot(Mean(spots), Eye));
        }

        private static bool Same(Texture[] own, Vector4[] numbers)
        {
            for (int i = 0; i < own.Length; i++) if (Of(Places[i]) != own[i]) return false;
            for (int i = 0; i < numbers.Length; i++)
            {
                Vector4 now = Say(Numbers[i]);
                if (now.x != numbers[i].x || now.y != numbers[i].y || now.z != numbers[i].z || now.w != numbers[i].w) return false;
            }
            return true;
        }

        /// <summary>Lets time pass until the ground is ready.</summary>
        private static string Until(Ground g)
        {
            Stopwatch clock = Stopwatch.StartNew(), one = new Stopwatch();
            double longest = 0;
            int frames = 0;
            while (g.Busy)
            {
                if (clock.ElapsedMilliseconds > 20000) throw new Exception("The ground is never ready. " + g.State);
                one.Reset();
                one.Start();
                g.EveryFrame();
                longest = Math.Max(longest, one.Elapsed.TotalMilliseconds);
                frames++;
                Thread.Sleep(2);
            }
            return "is ready after " + clock.ElapsedMilliseconds + " ms and " + frames + " frames, the longest " + longest.ToString("0.0") + " ms";
        }

        /// <summary>The average color of a texture the shaders have, as plain light.</summary>
        private static Vector3 Average(string place) { return Mean(Small(place)); }

        private static Color[] Small(string place)
        {
            RenderTexture small = RenderTexture.GetTemporary(8, 8, 0, RenderTextureFormat.ARGBFloat, RenderTextureReadWrite.Linear);
            Graphics.Blit(Of(place), small);
            Texture2D back = new Texture2D(8, 8, TextureFormat.RGBAFloat, false, true);
            RenderTexture.active = small;
            back.ReadPixels(new Rect(0, 0, 8, 8), 0, 0);
            RenderTexture.active = null;
            RenderTexture.ReleaseTemporary(small);
            Color[] all = back.GetPixels();
            UnityEngine.Object.DestroyImmediate(back);
            return all;
        }

        private static string Result(bool good, string what) { return (good ? "ok      " : "FAILED  ") + what + "\r\n"; }

        private static Texture2D Flat(int size, Color32 color) { return Flat(size, color, false); }

        private static Texture2D Flat(int size, Color32 color, bool linear)
        {
            Texture2D t = new Texture2D(size, size, TextureFormat.ARGB32, true, linear);
            Color32[] p = new Color32[size * size];
            for (int i = 0; i < p.Length; i++) p[i] = color;
            t.SetPixels32(p);
            t.Apply(true);
            return t;
        }

        /// <summary>One of the smaller copies of a painted texture, as plain light.</summary>
        private static Color[] Read(RenderTexture t, int level)
        {
            int size = t.width >> level;
            RenderTexture one = RenderTexture.GetTemporary(size, size, 0, RenderTextureFormat.ARGBFloat, RenderTextureReadWrite.Linear);
            Graphics.CopyTexture(t, 0, level, Small(size), 0, 0);
            Graphics.Blit(Small(size), one);
            Texture2D back = new Texture2D(size, size, TextureFormat.RGBAFloat, false, true);
            RenderTexture.active = one;
            back.ReadPixels(new Rect(0, 0, size, size), 0, 0);
            RenderTexture.active = null;
            RenderTexture.ReleaseTemporary(one);
            Color[] p = back.GetPixels();
            UnityEngine.Object.DestroyImmediate(back);
            return p;
        }

        private static readonly Dictionary<int, RenderTexture> _small = new Dictionary<int, RenderTexture>();

        private static RenderTexture Small(int size)
        {
            RenderTexture t;
            if (_small.TryGetValue(size, out t)) return t;
            t = new RenderTexture(size, size, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            t.filterMode = FilterMode.Point;
            t.Create();
            _small[size] = t;
            return t;
        }

        private static Vector3 Mean(Color[] p)
        {
            double r = 0, g = 0, b = 0;
            foreach (Color c in p) { r += c.r; g += c.g; b += c.b; }
            return new Vector3((float)(r / p.Length), (float)(g / p.Length), (float)(b / p.Length));
        }

        private static float Light(Color c) { return c.r * Eye.x + c.g * Eye.y + c.b * Eye.z; }

        private static float Contrast(Color[] p, float mean)
        {
            double sum = 0;
            foreach (Color c in p) { float d = Light(c) / mean - 1f; sum += d * d; }
            return (float)Math.Sqrt(sum / p.Length);
        }

        private static float Height(Color[] p) { double sum = 0; foreach (Color c in p) sum += c.a; return (float)(sum / p.Length); }

        /// <summary>The average difference between two columns next to each other. The last one lies next to the first.</summary>
        private static float Step(Color[] p, int size, int column)
        {
            double sum = 0, mean = 0;
            for (int y = 0; y < size; y++)
                for (int k = 0; k < 4; k++)
                {
                    int at = (column + k * (column == size - 1 ? 0 : 7)) % size, next = (at + 1) % size;
                    sum += Mathf.Abs(Light(p[y * size + at]) - Light(p[y * size + next]));
                    mean += Light(p[y * size + at]);
                }
            return (float)(sum / mean);
        }

        /// <summary>How alike the texture is to itself some pixels further on: 1 is the same.</summary>
        private static float Repeats(Color[] p, int size, int shift)
        {
            float mean = Vector3.Dot(Mean(p), Eye);
            double same = 0, all = 0;
            for (int y = 0; y < size; y += 3)
                for (int x = 0; x < size; x++)
                {
                    float a = Light(p[y * size + x]) - mean, b = Light(p[y * size + (x + shift) % size]) - mean;
                    same += a * b;
                    all += a * a;
                }
            return (float)(same / all);
        }

        private static void Save(RenderTexture t, string file)
        {
            Texture2D back = new Texture2D(t.width, t.width, TextureFormat.ARGB32, false, false);
            RenderTexture.active = t;
            back.ReadPixels(new Rect(0, 0, t.width, t.width), 0, 0);
            RenderTexture.active = null;
            File.WriteAllBytes(file, back.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(back);
        }
    }
}
