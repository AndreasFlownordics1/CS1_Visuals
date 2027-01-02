using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using CS1Visuals;

/// <summary>Checks the logic that needs no game: color table, looks and the settings file.</summary>
internal static class Tests
{
    private const int N = Grading.Size;
    private static readonly P[] Sprites = { P.GrassSprites, P.HaySprites, P.RockSprites }, Lights = { P.GrassLight, P.EarthLight, P.PavingLight, P.RoadLight, P.RockLight };
    private static int _failed, _passed;

    private static void Check(bool ok, string name)
    {
        if (ok) _passed++; else { _failed++; Console.WriteLine("FAILED: " + name); }
    }

    private static float[] Build(Grading.Settings s, float[] own, int size) { return Build(s, null, 0, own, size); }

    private static float[] Build(Grading.Settings s, float[] game, int gameSize, float[] own, int ownSize)
    {
        float[] t = new float[N * N * N * 3];
        Grading.Build(s, game, gameSize, own, ownSize, t);
        return t;
    }

    /// <summary>The color sliders of a preset.</summary>
    private static Grading.Settings Grade(Look l)
    {
        Grading.Settings s = new Grading.Settings();
        s.Brightness = l[P.Brightness] / 100; s.Contrast = l[P.Contrast] / 100; s.Saturation = l[P.Saturation] / 100; s.Warmth = l[P.Warmth] / 100;
        s.Tint = l[P.Tint] / 100; s.Darks = l[P.Darks] / 100; s.Brights = l[P.Brights] / 100;
        return s;
    }

    /// <summary>The largest difference between neighbours, and whether greys go down anywhere.</summary>
    private static float LargestStep(float[] t, out bool rising)
    {
        float jump = 0;
        rising = true;
        for (int i = 1; i < N; i++) for (int c = 0; c < 3; c++) rising &= t[At(i, i, i) + c] >= t[At(i - 1, i - 1, i - 1) + c] - 1e-4f;
        for (int i = 0; i < N; i++) for (int j = 0; j < N; j++) for (int k = 1; k < N; k++) for (int c = 0; c < 3; c++)
        {
            jump = Math.Max(jump, Math.Abs(t[At(k, i, j) + c] - t[At(k - 1, i, j) + c]));
            jump = Math.Max(jump, Math.Abs(t[At(i, k, j) + c] - t[At(i, k - 1, j) + c]));
            jump = Math.Max(jump, Math.Abs(t[At(i, j, k) + c] - t[At(i, j, k - 1) + c]));
        }
        return jump;
    }

    private static float[] Table(int n, bool inverted)
    {
        float[] t = new float[n * n * n * 3];
        int i = 0;
        for (int b = 0; b < n; b++) for (int g = 0; g < n; g++) for (int r = 0; r < n; r++)
            foreach (int c in new int[] { r, g, b }) { float v = c / (n - 1f); t[i++] = inverted ? 1 - v : v; }
        return t;
    }

    private static float Difference(float[] a, float[] b)
    {
        float d = 0;
        for (int i = 0; i < a.Length; i++) d = Math.Max(d, Math.Abs(a[i] - b[i]));
        return d;
    }

    private static int At(int r, int g, int b) { return (r + g * N + b * N * N) * 3; }

    /// <summary>Runs the guard against a pretend game. cost gives the frame time in seconds for the current levels.</summary>
    private static int Run(Guard g, float seconds, float target, Func<Guard, float> cost) { return Run(g, seconds, target, 0, cost); }

    /// <param name="waiting">The share of every frame spent waiting for the graphics card.</param>
    private static int Run(Guard g, float seconds, float target, float waiting, Func<Guard, float> cost)
    {
        return Run(g, seconds, target, waiting, cost, delegate { return true; }, delegate(Guard x) { return 1000 - 100 * (x.Level(Guard.Trees) + x.Level(Guard.Details)); });
    }

    /// <param name="still">Whether the camera stands still after this many seconds.</param>
    /// <param name="drawn">How many things the pretend game draws.</param>
    private static int Run(Guard g, float seconds, float target, float waiting, Func<Guard, float> cost, Func<float, bool> still, Func<Guard, int> drawn)
    {
        int changes = 0;
        for (float t = 0; t < seconds;) { float f = cost(g); t += f; if (g.Feed(f, f * waiting, target, still(t), drawn(g))) changes++; }
        return changes;
    }

    private static Guard NewGuard()
    {
        Guard g = new Guard();
        g.SetMax(Guard.ShadowSize, 1); g.SetMax(Guard.ShadowRange, 2); g.SetMax(Guard.Trees, 2); g.SetMax(Guard.Details, 2);
        return g;
    }

    /// <summary>The clamp that hides black edges under roads, and that Recommended starts with it on.</summary>
    /// <summary>How much of what is 600 m away fog hides with Recommended. That is about how far a city reaches in a picture.</summary>
    private static float HiddenByFog(float fog) { return 1 - (float)Math.Exp(-Air.Amount(-0.55f, fog, 0) / 3); }

    private static void RoadEdgeChecks()
    {
        Check(RoadEdges.Clamp(0, 0) == 0 && RoadEdges.Clamp(255, 0) == 255 && RoadEdges.Clamp(127, 0) == 127, "strength 0 leaves the slope as the game wrote it");
        Check(RoadEdges.Clamp(0, 100) == 100 && RoadEdges.Clamp(255, 100) == 155 && RoadEdges.Clamp(127, 100) == 127, "strength 100 keeps only a mild slope");
        Check(RoadEdges.Clamp(50, 100) == 100 && RoadEdges.Clamp(200, 100) == 155 && RoadEdges.Clamp(120, 100) == 120, "strength 100 pulls only the steep bytes toward flat");
        Check(RoadEdges.Clamp(0, 128) == 127 && RoadEdges.Clamp(255, 128) == 127 && RoadEdges.Clamp(40, 128) == 127, "strength 128 makes every road see flat land");
        Check(RoadEdges.Hold(-4) == 0 && RoadEdges.Hold(200) == 128 && RoadEdges.Hold(100) == 100, "strength stays in range");
        for (int pull = 0; pull <= 128; pull++)
        {
            bool same = RoadEdges.Least(pull) <= RoadEdges.Greatest(pull);
            for (int v = 0; v < 256; v++) same &= RoadEdges.Clamp((byte)v, pull) == Math.Min(RoadEdges.Greatest(pull), Math.Max(RoadEdges.Least(pull), v));
            Check(same, "the shader and the processor leave the same slopes at strength " + pull);
        }
        // The game's own area while nobody builds. It is tried for all 81 patches in every frame, and one copy each time froze the game every other second.
        int reached = 0;
        for (int x = 0; x < 9; x++) for (int z = 0; z < 9; z++) if (RoadEdges.Reaches(10000, 10000, -10000, -10000, x, z)) reached++;
        Check(reached == 0, "nothing is copied while the land is left alone");
        Check(Reached(0, 0, 1080, 1080) == 81, "all is copied when all of the land has changed");
        Check(Reached(530, 530, 550, 550) == 1 && Reached(598, 530, 606, 534) == 2 && Reached(592, 592, 612, 612) == 4, "a road changes one map, two at a border and four at a corner");
        Check(Reached(604, 530, 610, 534) == 2 && Reached(605, 530, 610, 534) == 1 && Reached(590, 530, 596, 534) == 2 && Reached(590, 530, 595, 534) == 1, "a map reaches four cells into the next patch, as the game's do");
        Check(Reached(476, 476, 604, 604) == 9, "buying an area changes its own map and those around it");
        Param on = Params.Get(P.RoadEdges), strength = Params.Get(P.RoadEdgeStrength);
        Check(on.PartOfLook && on.Game == 0 && on.Group == "Detail" && on.Unit == Unit.Switch, "road edges belong to a look, and the game leaves them off");
        Check(strength.PartOfLook && strength.Game == 100 && strength.Group == "Detail" && strength.Max == 128, "the usual strength is 100, and it belongs to a look");
        Settings s = Settings.Defaults();
        Check(s[P.RoadEdges] == 1 && s[P.RoadEdgeStrength] == 100 && !s.LookAdjusted, "Recommended starts with road edges on");
        foreach (Look l in Looks.All) Check(l[P.RoadEdges] == 1 && l[P.RoadEdgeStrength] == 100, l.Name + " hides the black edges under roads");
        s[P.RoadEdges] = 0;
        Check(s.LookAdjusted, "turning road edges off is a change to the preset");
        Looks.Get("Golden").CopyTo(s);
        Check(s[P.RoadEdges] == 1 && s[P.RoadEdgeStrength] == 100 && !s.LookAdjusted, "another preset turns road edges on again");
        s[P.RoadEdges] = 0; s[P.RoadEdgeStrength] = 40;
        s.ResetChoices();
        Check(s[P.RoadEdges] == 1 && s[P.RoadEdgeStrength] == 100, "starting over puts road edges back");
    }

    /// <summary>How many of the 81 patches a change of the land reaches.</summary>
    private static int Reached(int minX, int minZ, int maxX, int maxZ)
    {
        int n = 0;
        for (int x = 0; x < 9; x++) for (int z = 0; z < 9; z++) if (RoadEdges.Reaches(minX, minZ, maxX, maxZ, x, z)) n++;
        return n;
    }

    /// <summary>What the page View and the time lapse keep, and what leaves them alone.</summary>
    private static void ViewChecks()
    {
        Settings s = Settings.Defaults();
        foreach (Param p in Params.All)
        {
            if (p.Group != Params.View && p.Group != Params.Distance) continue;
            Check(!p.PartOfLook && p.Game == (p.Id == P.DarkInfoViews || p.Unit == Unit.Choice ? 0 : p.Unit == Unit.Switch ? 1 : 100) && s[p.Id] == p.Game, p.Id + " starts as in the game");
            s[p.Id] = p.Min == p.Game ? p.Max : p.Min;
        }
        Check(!s.LookAdjusted && !s.SameChoices(Settings.Defaults()), "signs and distances are choices, but not part of a preset");
        Looks.Get("Golden").CopyTo(s);
        Check(s[P.ProblemIcons] == 0 && s[P.Contours] == Params.Never && s[P.FarTrees] == 25, "a preset leaves them alone");
        Check(Params.Get(P.CitySpeed).Show(20) == "0.2x" && Params.Get(P.CitySpeed).Show(15) == "0.15x" && Params.Get(P.CitySpeed).Show(100) == "1.0x" && s[P.CitySpeed] == 10, "the speed of the city reads as a number of times");
        s.ResetChoices();
        Check(s[P.CitySpeed] == 100, "starting over gives the city its own speed");
        Check(s[P.ProblemIcons] == 1 && s[P.Contours] == Params.AsGame && s[P.FarTrees] == 100, "starting over puts them back");
        Check(s.LodTrees == 0 && s.LodBuildings == 100 && s.GlassBuildings == 1000 && s.GlassBuildingLod == 25, "level of detail starts as the game, and glass keeps the full model");
        s.LodTrees = 1200; s.LodBuildings = 40; s.GlassProps = 2500;
        Check(!s.SameChoices(Settings.Defaults()), "a changed LOD distance can be undone");
        s.ResetLod();
        Check(s.LodTrees == 0 && s.LodBuildings == 100 && s.GlassProps == 1000, "those distances go back on their own");
        string[] lodLabels = {
            Text.OptionsLod, Text.OptionsLodTrees, Text.OptionsLodBuildings, Text.OptionsLodRoads, Text.OptionsLodVehicles, Text.OptionsLodProps,
            Text.OptionsLodPeople, Text.OptionsPeopleMax, Text.OptionsMinBuildings, Text.OptionsMinProps, Text.OptionsMinRoads, Text.OptionsMinVehicles,
            Text.OptionsDecalFade, Text.OptionsGlassBuildings, Text.OptionsGlassProps
        };
        foreach (string label in lodLabels) Check((label + ": 100000 m").Length <= 28, "options label fits on one line: " + label);
        Check(Text.OptionsLod.Length <= 24 && Text.OptionsLodReset.Length <= 28, "the level of detail heading and reset button fit");
        Check(Text.LodValue(0, false, true) == "Game" && Text.LodValue(1200, false, true) == "1200 m" && Text.LodValue(100, true, false) == "100 %" && Text.LodValue(1000, false, false) == "1000 m", "options show metres, percent, and Game when the distance is left alone");
        AdditiveProfile profile;
        Check(AdditiveProfile.TryParse("AdditiveShader 7 19 0.5 1.2", out profile) && profile.Type == AdditiveProfile.Kind.Times && profile.OnTime == 7 && profile.OffTime == 19 && profile.Lit(12, false) && !profile.Lit(20, true), "an old additive name keeps its hours");
        Check(AdditiveProfile.TryParse("AdditiveShader NightTime 0.4 1", out profile) && profile.Lit(22, true) && !profile.Lit(12, false), "a night light follows twilight");
        Check(AdditiveProfile.TryParse("AdditiveShader AlwaysOn 0.2 0.8", out profile) && profile.AlwaysLit && profile.Intensity == 0.8f, "an always-on light stays on");
        Check(!AdditiveProfile.TryParse("Something else", out profile) && !AdditiveProfile.Named("r69"), "a name without the shader is left alone");

        Param lapse = Params.Get(P.TimeLapse);
        Check(Params.DayLength(0) == 0 && lapse.Show(0) == "off" && lapse.Show(1) == "2 h" && lapse.Show(3) == "30 min" && lapse.Show(lapse.Max) == "1 min", "a day has a length");
        for (float i = lapse.Min + 1; i < lapse.Max; i++) Check(Params.DayLength(i) > Params.DayLength(i + 1), "each step makes the day shorter, " + i);
        s.OwnTime = true; s[P.Time] = 9; s[P.TimeLapse] = 4;
        Settings clone = s.Clone();
        s.Reset(P.TimeLapse);
        Check(s.OwnTime && s[P.Time] == 9 && s[P.TimeLapse] == 0, "without a time lapse the hour stays");
        clone.Reset(P.Time);
        Check(!clone.OwnTime && clone[P.TimeLapse] == 0, "the city's own time has no time lapse");
        string file = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "CS1_Visuals_view.xml");
        try
        {
            s[P.TimeLapse] = 4; s[P.Zones] = Params.Always; s[P.Borders] = 0; s[P.FarProps] = 250;
            s.Save(file);
            Settings back = Settings.Load(file, delegate(string text) { Check(false, text); });
            Check(back.OwnTime && back[P.Time] == 9 && back[P.TimeLapse] == 4 && back[P.Zones] == Params.Always && back[P.Borders] == 0 && back[P.FarProps] == 250, "all of it is saved");
            s.OwnTime = false;
            s.Save(file);
            Check(Settings.Load(file, delegate(string text) { Check(false, text); })[P.TimeLapse] == 0, "a time lapse needs a time of its own");
        }
        finally { System.IO.File.Delete(file); }
    }

    private static void GuardChecks()
    {
        const float goal = 1f / 30;
        Guard g = NewGuard();
        Check(Run(g, 600, goal, delegate { return 0.02f; }) == 0, "guard leaves a fast game alone");

        g = NewGuard();
        Run(g, 300, goal, delegate { return 0.05f; });
        Check(!g.Reduced && g.OutOfSteps, "guard gives quality back when nothing helps");
        int tries = Run(g, 3600, goal, delegate { return 0.05f; });
        Check(tries <= 20 && !g.Reduced, "a city that is always slow is left in peace, changes in an hour: " + tries);

        g = NewGuard();
        Run(g, 80, goal, delegate(Guard x) { return 0.05f - 0.012f * x.Level(Guard.Details); });
        Check(Levels(g) == "0 0 0 2 0 0", "guard keeps only the step that helps");

        g = NewGuard();
        Func<Guard, float> edge = delegate(Guard x) { return x.Level(Guard.Trees) > 0 ? 0.030f : 0.040f; };
        Run(g, 60, goal, edge);
        Check(Levels(g) == "0 0 1 0 0 0", "guard lowers when slow");
        int swings = Run(g, 3600, goal, edge);
        Check(swings == 0, "guard keeps what it needs, changes in an hour: " + swings);

        g = NewGuard();
        Run(g, 60, goal, edge);
        Run(g, 50, goal, delegate { return 0.015f; });
        Check(g.Reduced, "guard waits a while before it raises");
        Run(g, 50, goal, delegate { return 0.015f; });
        Check(!g.Reduced, "guard raises again when there is room");

        g = NewGuard();
        Run(g, 60, goal, edge);
        Check(g.SetMax(Guard.Trees, 0) && !g.Reduced, "guard follows a lower quality choice");
        Run(g, 60, goal, edge);
        g.Reset();
        Check(!g.Reduced, "turning the guard off gives full quality");

        Run(g, 60, goal, edge);
        Check(g.Force(Guard.ShadowRange, 2) && Levels(g) == "0 2 0 0 0 0", "the picture test lowers one thing at a time");
        Check(!g.Force(Guard.ShadowRange, 3) && !g.Reduced, "the picture test stops after the last step");
        Check(!g.Force(Guard.Corners, 1) && !g.Reduced, "the picture test skips what is already off");

        // Everything helps a little, so the first step shows what the guard believes is slow.
        Func<Guard, float> all = delegate(Guard x) { return x.Reduced ? 0.030f : 0.040f; };
        g = NewGuard();
        Run(g, 30, goal, 0.05f, all);
        Check(Levels(g) == "0 0 1 0 0 0" && g.Waiting > 0.04f && g.Waiting < 0.06f, "a slow processor first gets fewer single trees");
        g = NewGuard();
        Run(g, 30, goal, 0.4f, all);
        Check(Levels(g) == "1 0 0 0 0 0" && g.Waiting > 0.39f && g.Waiting < 0.41f, "a slow graphics card first gets smaller shadow maps");
        g = NewGuard();
        g.Synced = true;
        Run(g, 30, goal, 0.4f, all);
        Check(Levels(g) == "0 0 1 0 0 0" && g.Waiting < 0, "without knowing, the guard starts with the trees");
        g = NewGuard();
        g.Synced = true;
        Run(g, 30, goal, 0.02f, all);
        Check(g.Waiting > 0 && g.Waiting < 0.03f, "with vertical sync a game that never waits is still told apart");

        g = NewGuard();
        Run(g, 19, goal, delegate { return 0.05f; });
        Check(g.Trying && g.Interrupt() && !g.Reduced && !g.Trying, "pause undoes an unfinished trial");
        Check(Run(g, 15, goal, delegate { return 0.05f; }) == 0, "pause requires fresh slow frames");
        g = NewGuard();
        int last = 0, gap = int.MaxValue;
        for (int i = 1; i <= 3500; i++)
            if (g.Feed(0.05f, 0f, goal, true, 1000)) { gap = Math.Min(gap, i - last); last = i; }
        Check(last > 0 && gap >= 200, "stationary trials are at least ten seconds apart");
        g = NewGuard();
        Run(g, 60, goal, edge);
        int frame = 0;
        Run(g, 160, goal, delegate { return ++frame % 50 == 0 ? 0.08f : 0.015f; });
        Check(g.Reduced, "frequent slow frames prevent raising quality despite a fast median");
        Run(g, 100, goal, delegate { return ++frame % 50 == 0 ? 0.055f : 0.022f; });
        Check(!g.Reduced, "the small hiccups of a large city do not keep quality low");

        // Only the processor is slow.
        g = NewGuard(); g.SetMax(Guard.Corners, 1); g.SetMax(Guard.Softness, 1);
        bool vain = false;
        Run(g, 3600, goal, 0.02f, delegate(Guard x) { vain |= x.Level(Guard.ShadowSize) + x.Level(Guard.ShadowRange) + x.Level(Guard.Corners) + x.Level(Guard.Softness) > 0; return 0.05f; });
        Check(!vain, "what only helps the graphics card stays when that is not slow");
        g = NewGuard();
        Run(g, 300, goal, 0.02f, all, delegate { return true; }, delegate { return 1000; });
        Check(!g.Reduced, "a step that leaves as much to draw is taken back, also when the game got faster by itself");

        // The camera moves.
        g = NewGuard();
        Check(Run(g, 300, goal, 0.02f, all, delegate { return false; }, delegate { return 1000; }) == 0, "no trial while the camera moves");
        Func<float, bool> stops = delegate(float t) { return t < 20 || t > 21; };
        Func<Guard, int> fewer = delegate(Guard x) { return 1000 - 100 * x.Level(Guard.Trees); };
        g = NewGuard();
        Run(g, 24, goal, 0.02f, delegate { return 0.05f; }, stops, fewer);
        Check(Levels(g) == "0 0 1 0 0 0", "what surely helps stays when the camera moves during its trial, " + Levels(g));
        g = NewGuard();
        Run(g, 24, goal, 0.02f, delegate { return 0.05f; }, stops, delegate { return 1000; });
        Check(!g.Reduced, "and what does not is taken back");

        g = NewGuard(); g.SetMax(Guard.Softness, 1);
        Run(g, 60, goal, 0.4f, delegate(Guard x) { return x.Level(Guard.Softness) > 0 ? 0.030f : 0.040f; });
        Check(Levels(g) == "0 0 0 0 0 1", "a slow graphics card gives up soft shadow edges when smaller shadow maps do not help, " + Levels(g));

        g = NewGuard();
        Run(g, 90, goal, delegate(Guard x) { return 0.050f - 0.005f * (x.Level(Guard.Trees) + x.Level(Guard.Details)); });
        Check(Levels(g) == "0 0 2 1 0 0", "guard goes on while each step helps, " + Levels(g));
        Run(g, 75, goal, delegate { return 0.015f; });
        Check(Levels(g) == "0 0 2 0 0 0", "what was lowered last comes back first, " + Levels(g));
    }

    private static string Levels(Guard g)
    {
        string s = "";
        for (int i = 0; i < Guard.Levers; i++) s += (i == 0 ? "" : " ") + g.Level(i);
        return s;
    }

    /// <summary>The colors of water. A map theme has clean water that is nearly black, brown sewage and a bottom that hardly shows.</summary>
    private static void WaterChecks()
    {
        float[] clean = { 0.004f, 0.01f, 0.012f }, dirty = { 0.12f, 0.1f, 0.05f };
        for (int k = 0; k < 3; k++)
        {
            string part = " (" + "red green blue".Split(' ')[k] + ")";
            float own = clean[k], river = WaterTone.Clean(k, own, 1, 0, 0);
            Check(WaterTone.Clean(k, own, 0, 0, 0) == own && Math.Abs(WaterTone.Dirty(k, dirty[k], own, 0, 0, 1) - dirty[k]) < 1e-6f && WaterTone.Below(own, 0) == own, "water that nobody changed is the map's own" + part);
            Check(river > own && Math.Abs(river - own - WaterTone.River[k]) < 1e-6f && river < 0.1f, "a real river has a color of its own, and it is dark" + part);
            Check(WaterTone.Clean(k, own, 0.5f, 0, 0) > own && WaterTone.Clean(k, own, 0.5f, 0, 0) < river, "half real lies in between" + part);
            bool rising = true;
            for (float light = -1; light < 1; light += 0.05f)
                foreach (float real in new float[] { 0, 0.5f, 1 })
                {
                    rising &= WaterTone.Clean(k, own, real, 0, light + 0.05f) > WaterTone.Clean(k, own, real, 0, light);
                    rising &= WaterTone.Clean(k, 0, 1, 0, light + 0.05f) > WaterTone.Clean(k, 0, 1, 0, light);
                    rising &= WaterTone.Below(dirty[k], light + 0.05f) > WaterTone.Below(dirty[k], light) && WaterTone.Below(dirty[k], light) <= 0.5f;
                }
            Check(rising, "brighter and clearer water grow along the whole slider" + part);
            Check(WaterTone.Below(0.8f, 1) == 0.8f, "water that was clear already stays so" + part);
            Check(Math.Abs(WaterTone.Dirty(k, dirty[k], river, 1, 0, 0) - river) < 1e-6f, "sewage can be hidden" + part);
            Check(WaterTone.Dirty(k, 0, 0.5f, 0, 0, 2) == 0, "no color is less than nothing" + part);
        }
        float[] blue = new float[3], green = new float[3], plain = new float[3], sewage = new float[3];
        for (int k = 0; k < 3; k++)
        {
            blue[k] = WaterTone.Clean(k, clean[k], 1, 1, 0);
            green[k] = WaterTone.Clean(k, clean[k], 1, -1, 0);
            plain[k] = WaterTone.Clean(k, clean[k], 1, 0, 0);
            sewage[k] = WaterTone.Dirty(k, dirty[k], plain[k], 1, 0, 1);
        }
        Check(blue[2] > plain[2] && blue[2] > blue[1] && blue[1] > blue[0] && green[1] > plain[1] && green[1] > green[2] && green[1] > green[0], "the color goes from green to blue");
        Check(WaterTone.Clean(2, 0, 0, 1, 0) > WaterTone.Clean(0, 0, 0, 1, 0) && WaterTone.Clean(1, 0, 0, -1, 0) > 0, "water that is black in the map can still be colored");
        Check(sewage[0] > sewage[1] && sewage[1] > sewage[2] && sewage[0] > 2 * plain[0], "sewage is brown and lighter than the river");
    }

    private static void TileChecks()
    {
        Check(Tiles.PerRow(0) == 1 && Tiles.PerRow(1) == 1 && Tiles.PerRow(64) == 8 && Tiles.PerRow(65) == 9, "counts the trees in a row like the game");
        Check(Tiles.Size(30, "High", 12000) == 1024 && Tiles.Size(64, "High", 12000) == 2048 && Tiles.Size(200, "High", 12000) == 4096, "more kinds of trees get a larger picture");
        Check(Tiles.Size(655, "Balanced", 12000) == 2048 && Tiles.Size(655, "High", 12000) == 4096 && Tiles.Size(655, "Balanced", 2000) == 1024, "Balanced caps large collections and respects low memory");
        Check(Tiles.Size(5000, "High", 12000) == 4096, "but never larger than 4096");
        Check(Tiles.Size(200, "High", 4000) == 2048 && Tiles.Size(200, "High", 2000) == 1024 && Tiles.Size(64, "Light", 12000) == 1024, "a small graphics card and light quality get a smaller one");
    }

    private static ThemeFolders Folders(string workshop, string own) { return new ThemeFolders { Workshop = workshop, Own = own }; }

    /// <summary>A theme that was laid out for this mod has some textures twice: one that the game can read, and a finer one.</summary>
    private static void FinishedThemeChecks(string file, byte[] space)
    {
        TestPackage t = new TestPackage().Word("name", "Town").Texture("grassDiffuseAsset", 1024, 1024, true, false, 0, 80, 100, 40, 180).Texture("oreDiffuseAsset", 512, 512, true, false, 0, 90, 60, 30, 255);
        t.Finer("grassDiffuseAsset", 1024, 1024, false, 82, 102, 42, 182).Number("grassTiling", 0.02f).Save(file, "Town", true);
        GroundSample s = new GroundSample();
        using (PackageReader r = new PackageReader())
        {
            Theme town = Theme.Read(r, file, "MapThemes/Town.crp");
            ThemeTexture grass = town.Texture("grassDiffuseAsset"), ore = town.Texture("oreDiffuseAsset");
            r.Open(file);
            s.Read(r, grass, space, 50f, 50f);
            Check(grass.Packing == Packing.BC7 && grass.Width == 1024 && grass.Complete && grass.Finished && Near(s, 0, 82, 102, 42, 182) && Near(s, 255 * 256 + 255, 82, 102, 42, 182), "takes the finer copy of a finished texture");
            Check(ore.Packing == Packing.DXT5 && !ore.Finished && town.Number("grassTiling", 0f) == 0.02f, "and leaves the others as they are");
            Theme.ReadsFiner = false;
            grass = Theme.Read(r, file, "MapThemes/Town.crp").Texture("grassDiffuseAsset");
            Theme.ReadsFiner = true;
            r.Open(file);
            s.Read(r, grass, space, 50f, 50f);
            Check(grass.Packing == Packing.DXT5 && grass.Finished && Near(s, 0, 80, 100, 40, 180), "and the one for the game when the graphics card cannot read the finer one");
        }
    }

    /// <summary>Reads themes from a folder with the kinds of files a player can have.</summary>
    private static void ThemeChecks(string dir)
    {
        string workshop = Path.Combine(dir, "workshop"), own = Path.Combine(dir, "own");
        TestPackage t = new TestPackage().Word("name", "MeadMeadow_2").Clutter();
        t.Texture("grassDiffuseAsset", 1024, 1024, true, false, 0, 80, 100, 40, 180).Texture("ruinedDiffuseAsset", 2048, 1024, false, false, 0, 120, 90, 60, 0);
        t.Texture("cliffSandNormalAsset", 512, 512, true, true, 0, 128, 128, 255, 128).Texture("sandDiffuseAsset", 512, 512, true, false, 1, 200, 190, 150, 90);
        t.Number("grassTiling", 0.02f).Numbers("grassFieldColorOffset", 0.01f, 0.02f, -0.03f).Numbers("waterClean", 0.1f, 0.2f, 0.3f, 1f).Unknown().Number("ruinedTiling", 0.5f);
        t.Save(Path.Combine(workshop, "111/Meadow_2.crp"), "Meadow_2", true);
        new TestPackage().Texture("houseDiffuse", 2048, 2048, true, false, 0, 9, 9, 9, 9).Save(Path.Combine(workshop, "222/House.crp"), "House", false);
        new TestPackage().Word("name", "Alps").Texture("grassDiffuseAsset", 2048, 2048, false, false, 0, 10, 200, 10, 0).Save(Path.Combine(own, "Alps.crp"), "Alps", true);
        Directory.CreateDirectory(Path.Combine(workshop, "333"));
        File.WriteAllBytes(Path.Combine(workshop, "333/Broken.crp"), new byte[3000000]);
        byte[] cut = File.ReadAllBytes(Path.Combine(own, "Alps.crp"));
        Array.Resize(ref cut, 2100000);
        File.WriteAllBytes(Path.Combine(workshop, "333/Cut.crp"), cut);

        ThemeFolders all = Folders(workshop, own);
        List<string> problems = new List<string>();
        List<Theme> found = Themes.Find(null, all, delegate { return false; }, problems.Add);
        Check(found.Count == 2 && found[0].Name == "Alps" && found[1].Name == "Meadow 2", "finds the themes among other files, sorted by a clean name");
        Check(problems.Count == 1 && problems[0].Contains("Cut.crp"), "names a file that is not whole and goes on");
        Check(found[0].Key == "MapThemes/Alps.crp" && found[1].Key == "111/Meadow_2.crp", "knows where each theme is from");
        Check(Themes.PathOf(found[1].Key, all) == Path.Combine(workshop, Path.Combine("111", "Meadow_2.crp")) && Themes.PathOf(found[0].Key, all) == Path.Combine(own, "Alps.crp"), "finds the file of a theme again");
        Check(Themes.PathOf("111/../../secret.crp", all) == null && Themes.PathOf("444/Gone.crp", all) == null, "stays inside the folders for themes");
        Check(Themes.Find(null, Folders(Path.Combine(dir, "none"), Path.Combine(dir, "none")), delegate { return false; }, problems.Add).Count == 0, "no folders give no themes");
        Check(Themes.Find(null, Folders(workshop, Path.Combine(dir, "none")), delegate { return true; }, problems.Add).Count == 0, "the search can be stopped");
        problems.Clear();
        string meadow = Path.Combine(workshop, "111/Meadow_2.crp");
        List<Theme> quick = Themes.Find(new List<string> { meadow.ToUpperInvariant().Replace('\\', '/'), Path.Combine(own, "Alps.crp"), Path.Combine(workshop, "444/Gone.crp") }, Folders(workshop + "/", own), delegate { return false; }, problems.Add);
        Check(quick.Count == 2 && quick[0].Key == found[0].Key && string.Equals(quick[1].Key, found[1].Key, StringComparison.OrdinalIgnoreCase) && problems.Count == 0, "the game's own list gives the same themes without opening anything else");
        Check(Themes.Find(new List<string> { Path.Combine(own, "Alps.crp") }, all, delegate { return false; }, problems.Add).Count == 2, "a list without the Workshop does not hide the themes from there");
        Check(Themes.Find(new List<string> { meadow }, Folders("", own), delegate { return false; }, problems.Add).Count == 1, "a game that is not from Steam has only the player's own themes");

        Theme m = found[1];
        Check(m.Number("grassTiling", 9f) == 0.02f && m.Number("gravelTiling", 9f) == 9f && m.Number("ruinedTiling", 9f) == 9f, "reads numbers, and nothing after a part it does not know");
        Check(m.Numbers("grassFieldColorOffset")[2] == -0.03f && m.Numbers("waterClean").Length == 4 && m.Numbers("waterDirty") == null, "reads directions and colors");
        ThemeTexture grass = m.Texture("grassDiffuseAsset"), earth = m.Texture("ruinedDiffuseAsset"), sand = m.Texture("sandDiffuseAsset");
        Check(grass.Width == 1024 && grass.Packing == Packing.DXT5 && !grass.Linear && grass.Complete && grass.Levels == 11 && m.Texture("cliffSandNormalAsset").Linear, "knows size and kind of a texture");
        Check(earth.Width == 2048 && earth.Height == 1024 && earth.Packing == Packing.DXT1 && earth.Complete && earth.High(11) == 1 && !sand.Complete && m.Texture("gravelDiffuseAsset") == null, "also when it is not square, lacks smaller copies or is not there");
        Check(grass.LevelFor(4096) == 0 && grass.LevelFor(256) == 2 && sand.LevelFor(256) == 0, "picks the copy that is small enough");
        Check(grass.Bytes(0) == 1 << 20 && grass.Bytes(10) == 16 && grass.BytesFrom(0) == grass.Offset(10) - grass.Offset(0) + 16 && earth.Bytes(0) == 1 << 20, "knows how much room each copy takes");

        GroundSample s = new GroundSample(), e = new GroundSample();
        byte[] space = GroundSample.Space();
        using (PackageReader r = new PackageReader())
        {
            r.Open(Themes.PathOf(m.Key, all));
            s.Read(r, grass, space, 50f, 50f);
            Check(s.Width == 256 && s.Meters == 50f && !s.Cut && Near(s, 0, 80, 100, 40, 180) && Near(s, 255 * 256 + 255, 80, 100, 40, 180), "unpacks a texture with height");
            e.Read(r, earth, space, 2f, 0.5f);
            Check(e.Width == 256 && e.Height == 128 && Near(e, 127 * 256 + 255, 120, 90, 60, 255), "unpacks a texture without height");
            s.Meters = 7f;
            s.Read(r, sand, space, 1f, 1f);
            Check(s.Meters == 0f, "leaves out a texture without a copy small enough");
            s.Read(r, grass, space, 50f, 20f);
            Check(s.Cut && s.Width == 256 && s.Meters == 25f && Near(s, 255 * 256 + 255, 80, 100, 40, 180), "takes a sharper piece of a texture that covers more ground than the picture shows");
        }
        FinishedThemeChecks(Path.Combine(dir, "finished/Town.crp"), space);
        // One block with all four colors and all steps between two opacities.
        byte[] pixels = new byte[64];
        GroundSample.Unpack(new byte[] { 255, 0, 0x88, 0xc6, 0xfa, 0x88, 0xc6, 0xfa, 0x00, 0xf8, 0x1f, 0x00, 0xe4, 0xe4, 0xe4, 0xe4 }, 4, 4, true, pixels);
        Check(pixels[0] == 255 && pixels[2] == 0 && pixels[4] == 0 && pixels[6] == 255 && pixels[8] == 170 && pixels[10] == 85 && pixels[12] == 85 && pixels[14] == 170, "mixes the colors of a block as the graphics card does");
        Check(pixels[3] == 255 && pixels[7] == 0 && pixels[11] == 218 && pixels[15] == 182, "and its opacity");
        GroundSample.UnpackBC7(new byte[] { 64, 5, 153, 242, 45, 104, 31, 125, 16, 50, 84, 118, 152, 186, 220, 254 }, 4, 4, pixels);
        Check(pixels[0] == 20 && pixels[1] == 40 && pixels[2] == 10 && pixels[3] == 30 && pixels[20] == 79 && pixels[23] == 102 && pixels[60] == 200 && pixels[63] == 250, "and unpacks a block with many steps");

        GroundPicture g = new GroundPicture();
        byte[] picture = new byte[60 * 40 * 4];
        g.Field(s, 24f, 1f, picture, 60, 40);
        Check(picture[20 * 60 * 4 + 1] > picture[20 * 60 * 4] && picture[(20 * 60 + 59) * 4 + 1] > picture[(20 * 60 + 59) * 4] && picture[3] == 255, "draws one kind of ground");
        g.Street(s, e, e, null, picture, 60, 40);
        Check(picture[(39 * 60) * 4 + 1] > picture[(39 * 60) * 4] && picture[(20 * 60 + 30) * 4 + 1] != picture[(39 * 60) * 4 + 1], "draws a street with grass beside it, also without a texture for the road");
        g.Water(null, new float[] { 0.1f, 0.2f, 0.3f, 1f }, picture, 60, 40);
        Check(picture[2] > picture[0], "draws water");

        float[] average = GroundPicture.Average(s.Pixels, s.Width * s.Height);
        Check(Math.Abs(average[0] - Math.Pow((s.Pixels[0] / 255.0 + 0.055) / 1.055, 2.4)) < 0.0001 && average[1] > average[0] && average[2] < average[0] && Math.Abs(average[3] - 180 / 255f) < 0.001f, "finds the average of a grass in plain light");
        const int grassHere = 20 * 60 * 4, soilHere = (20 * 60 + 59) * 4;
        g.InGrass(s, e, null, 40f, picture, 60, 40);
        byte red = picture[soilHere], green = picture[soilHere + 1];
        g.Field(e, 40f, 1f, picture, 60, 40);
        byte earthRed = picture[soilHere], earthGreen = picture[soilHere + 1];
        g.InGrass(s, null, new float[] { 0f, 0f, 0f }, 40f, picture, 60, 40);
        Check(red > picture[soilHere] && red < earthRed && green < picture[soilHere + 1] && green > earthGreen, "ore and oil never hide the grass");
        green = picture[grassHere + 1];
        g.InGrass(s, null, new float[] { 0.05f, -0.05f, 0f }, 40f, picture, 60, 40);
        Check(picture[grassHere + 1] == green && picture[soilHere] > picture[soilHere + 1], "a color is only where the soil is");
    }

    /// <summary>The colors that map themes give the grass, on another grass than their own and with the sliders.</summary>
    private static void SoilChecks()
    {
        float[] ours = { 0.0103f, 0.0123f, 0.0057f, 1f }, theirs = { 0.0455f, 0.0406f, 0.0217f, 0.39f }, forest = { -0.049f, -0.028f, -0.025f }, fertile = { 0.012f, 0.01f, 0.002f };
        float[] c = (float[])forest.Clone();
        Soil plain = Soil.Plain;
        plain.Change(c, null, null, true);
        Check(c[0] == forest[0] && c[1] == forest[1] && c[2] == forest[2], "a theme's color stays exactly as it is on its own grass");
        plain.Change(c, theirs, ours, true);
        bool same = true;
        for (int i = 0; i < 3; i++) same &= Math.Abs((ours[i] + c[i]) / ours[i] - (theirs[i] + forest[i] * theirs[3]) / theirs[i]) < 0.001f;
        Check(same, "on a darker grass it takes away the same share, so nothing turns black");
        c = (float[])fertile.Clone();
        plain.Change(c, theirs, ours, false);
        Check(c[0] > 0f && c[0] < fertile[0] && Math.Abs(c[0] / c[1] - 1.2f) < 0.001f && Math.Abs(c[0] / c[2] - 6f) < 0.001f, "and what it adds keeps its color");

        Check(On(ours, forest, new Soil { Strength = 0f, Color = 1f })[1] == ours[1], "at 0 it looks like the grass around it");
        float[] dim = { -0.003f, -0.002f, -0.001f };
        float[] usual = On(ours, dim, plain), strong = On(ours, dim, new Soil { Strength = 2f });
        Check(Math.Abs(ours[0] - strong[0] - 2f * (ours[0] - usual[0])) < 1e-6f, "at 200 it is twice as clear");
        float[] light = On(ours, dim, new Soil { Strength = 1f, Light = 1f }), dark = On(ours, dim, new Soil { Strength = 1f, Light = -1f });
        Check(Math.Abs(light[1] / usual[1] - 3f) < 0.001f && Math.Abs(dark[1] / usual[1] - 1f / 3f) < 0.001f && Math.Abs(light[0] / light[2] - usual[0] / usual[2]) < 0.001f, "brightness keeps the color");
        float[] brown = On(ours, dim, new Soil { Strength = 1f, Color = 1f }), green = On(ours, dim, new Soil { Strength = 1f, Color = -1f }), warm = On(ours, dim, new Soil { Strength = 1f, Warmth = 1f }), cool = On(ours, dim, new Soil { Strength = 1f, Warmth = -1f });
        Check(brown[0] > 1.5f * brown[1] && green[1] > 1.5f * green[0] && warm[2] < 0.6f * usual[2] && cool[2] > 1.6f * usual[2], "from green to brown and from cool to warm");
        Check(Array.TrueForAll(new float[][] { brown, green, warm, cool }, delegate(float[] x) { return Math.Abs(Bright(x) / Bright(usual) - 1f) < 0.001f; }), "another color is just as bright");
        float[] small = On(ours, dim, new Soil { Strength = 1f, Color = 0.01f });
        Check(small[0] != usual[0] && Math.Abs(small[0] - usual[0]) < 0.02f * usual[0], "one step of a slider is a small one");
        // The game adds the color by the height of the grass, so on low grass it needs more of it.
        float[] low = { 0.0178f, 0.0177f, 0.0045f, 0.22f };
        c = new float[] { 0f, 0f, 0f };
        new Soil { Strength = 1f, Light = 1f }.Change(c, null, low, true);
        Check(Math.Abs((low[0] + c[0] * low[3]) / low[0] - 3f) < 0.001f, "low grass gets the same color as high grass");
        c = new float[] { -1f, -1f, -1f };
        new Soil { Strength = 1f, Light = 1f, Color = 1f }.Change(c, null, null, true);
        Check(!float.IsNaN(c[0]) && c[0] > -1f && !float.IsInfinity(c[0]), "a grass that cannot be read does no harm");
    }

    /// <summary>What the city shows: the grass with what is added to it.</summary>
    private static float[] On(float[] grass, float[] added, Soil soil)
    {
        float[] c = (float[])added.Clone();
        soil.Change(c, null, grass, true);
        return new float[] { grass[0] + c[0] * grass[3], grass[1] + c[1] * grass[3], grass[2] + c[2] * grass[3] };
    }

    private static float Bright(float[] c) { return 0.2126f * c[0] + 0.7152f * c[1] + 0.0722f * c[2]; }

    /// <summary>Reads finished mixes of themes, in every place where a player can have them.</summary>
    private static void MixChecks(string dir)
    {
        ThemeFolders all = new ThemeFolders { Workshop = Path.Combine(dir, "workshop"), Own = Path.Combine(dir, "own"), Mods = Path.Combine(dir, "mods"), Settings = dir };
        TestPackage some = new TestPackage { Package = "1234567890" };
        some.Word("name", "Some Theme 2.0").Texture("upwardRoadDiffuse", 2048, 1024, true, false, 0, 90, 90, 90, 90).Texture("grassDiffuseAsset", 512, 512, true, false, 0, 1, 2, 3, 4).Number("grassTiling", 0.5f);
        some.Save(Path.Combine(all.Workshop, "1234567890/Some Theme 2%002E0.crp"), "Some Theme 2.0", true);
        TestPackage other = new TestPackage { Package = "2345678901" };
        other.Word("name", "Other").Texture("grassDiffuseAsset", 2048, 2048, true, false, 0, 80, 100, 40, 180).Number("grassTiling", 0.02f).Numbers("grassForestColorOffset", 0.1f, 0.2f, 0.3f).Numbers("waterClean", 0.1f, 0.2f, 0.3f, 1f).Numbers("waterUnder", 0.4f, 0.5f, 0.6f, 1f);
        other.Save(Path.Combine(all.Workshop, "2345678901/Other Theme .crp"), "Other Theme ", true);
        new TestPackage { Package = "Alps" }.Word("name", "Alps").Texture("cliffDiffuseAsset", 2048, 2048, true, false, 0, 100, 100, 100, 0).Number("cliffDiffuseTiling", 0.04f).Save(Path.Combine(all.Own, "Alps.crp"), "Alps", true);

        // Theme Mixer writes them like this.
        const string head = "<?xml version=\"1.0\" encoding=\"utf-8\"?>\r\n<ThemeMix xmlns:xsi=\"http://www.w3.org/2001/XMLSchema-instance\" xmlns:xsd=\"http://www.w3.org/2001/XMLSchema\">";
        const string valley = "<Atmosphere><Exposure><ThemeID>1234567890.Some Theme 2.0</ThemeID><Float>0.65</Float><Name>Exposure</Name></Exposure></Atmosphere>"
            + "<Structures><UpwardRoadDiffuse><ThemeID>1234567890.Some Theme 2.0</ThemeID><Name>UpwardRoadDiffuse</Name></UpwardRoadDiffuse></Structures>"
            + "<Terrain><GrassDiffuseTexture><ThemeID>2345678901.Other Theme </ThemeID><Float>0.0125</Float><Name>GrassDiffuseTexture</Name></GrassDiffuseTexture>"
            + "<CliffDiffuseTexture><ThemeID>Alps.Alps</ThemeID><Name>CliffDiffuseTexture</Name></CliffDiffuseTexture>"
            + "<RuinedDiffuseTexture><Name>RuinedDiffuseTexture</Name></RuinedDiffuseTexture>"
            + "<GrassForestColorOffset><ThemeID>2345678901.Other Theme </ThemeID><Vector3><x>-0.01</x><y>0</y><z>1E-05</z></Vector3><Name>GrassForestColorOffset</Name></GrassForestColorOffset>"
            + "<GrassDetailEnabled><ThemeID>2345678901.Other Theme </ThemeID><Bool>false</Bool><DetailName>GrassDetailEnabled</DetailName></GrassDetailEnabled></Terrain>"
            + "<Water><WaterClean><ThemeID>2345678901.Other Theme </ThemeID><Color><r>0.25</r><g>0.5</g><b>0.75</b><a>1</a></Color><Name>WaterClean</Name></WaterClean><WaterUnder><ThemeID>2345678901.Other Theme </ThemeID></WaterUnder></Water>";
        const string lost = "<Terrain><GrassDiffuseTexture><ThemeID>2345678901.Other Theme </ThemeID></GrassDiffuseTexture><SandDiffuseTexture><ThemeID>3456789012.Gone_Coast</ThemeID></SandDiffuseTexture>"
            + "<OreDiffuseTexture><ThemeID>3456789012.Gone_Coast</ThemeID></OreDiffuseTexture><CliffDiffuseTexture><ThemeID>2954236385.CO-Tropical-Theme</ThemeID></CliffDiffuseTexture></Terrain>";
        string first = Path.Combine(all.Workshop, "4567890123"), copy = Path.Combine(all.Mods, "Valley"), second = Path.Combine(all.Workshop, "5678901234"), broken = Path.Combine(all.Workshop, "6789012345"), bomb = Path.Combine(all.Workshop, "7890123456"), empty = Path.Combine(all.Workshop, "8901234567");
        foreach (string f in new string[] { first, copy, second, broken, bomb, empty }) Directory.CreateDirectory(f);
        File.WriteAllText(Path.Combine(first, "ThemeMix.xml"), head + "<ID>Valley_0123</ID><Name>Valley</Name><Lut>Clear day</Lut>" + valley + "</ThemeMix>");
        File.Copy(Path.Combine(first, "ThemeMix.xml"), Path.Combine(copy, "ThemeMix.xml"));
        File.WriteAllText(Path.Combine(second, "ThemeMix.xml"), head + "<ID>Bay_0456</ID><Name>Bay</Name>" + lost + "</ThemeMix>");
        File.WriteAllText(Path.Combine(broken, "ThemeMix.xml"), head + "<ID>Cut");
        File.WriteAllText(Path.Combine(bomb, "ThemeMix.xml"), "<!DOCTYPE ThemeMix [<!ENTITY a \"aaaaaaaaaa\"><!ENTITY b \"&a;&a;&a;&a;\">]><ThemeMix><Name>&b;</Name>" + lost + "</ThemeMix>");
        File.WriteAllText(Path.Combine(empty, "ThemeMix.xml"), head + "<ID>None_1</ID><Name>None</Name><Weather><MinTemperatureDay><Float>3</Float></MinTemperatureDay></Weather></ThemeMix>");
        File.WriteAllText(Path.Combine(dir, "ThemeMixerSettings.xml"), "<?xml version=\"1.0\"?><ThemeMixerSettings.xml><ButtonX>10</ButtonX><LocalMix>" + valley + "</LocalMix></ThemeMixerSettings.xml>");

        // Numbers must be read the same way on every PC. A Danish one writes them with a comma.
        System.Globalization.CultureInfo culture = System.Threading.Thread.CurrentThread.CurrentCulture;
        System.Threading.Thread.CurrentThread.CurrentCulture = new System.Globalization.CultureInfo("da-DK");
        try
        {
            List<string> problems = new List<string>();
            List<Theme> found = Themes.Find(null, all, delegate { return false; }, problems.Add);
            Check(string.Join(", ", found.ConvertAll(delegate(Theme t) { return t.Name; }).ToArray()) == ", Bay, Valley, Alps, Other, Some Theme 2.0", "finds mixes before themes, and one that is in two places only once");
            Check(found[0].Mixed && found[2].Mixed && !found[3].Mixed && Mixes.IsMix(found[2].Key) && !Mixes.IsMix(found[3].Key), "and tells them apart");
            Check(problems.Count == 2 && problems[0].Contains("6789012345") && problems[1].Contains("7890123456"), "a broken mix and a harmful one are left out: " + problems.Count);
            Check(found[2].Key == "4567890123/ThemeMix.xml" && found[0].Key == "Settings/ThemeMixerSettings.xml" && Themes.PathOf(found[0].Key, all) == Path.Combine(dir, "ThemeMixerSettings.xml"), "knows where each mix is from");
            Check(Themes.PathOf("Mods/Valley/ThemeMix.xml", all) == Path.Combine(copy, "ThemeMix.xml") && Themes.PathOf("Mods/../ThemeMixerSettings.xml", all) == null && Themes.PathOf("Mods/Gone/ThemeMix.xml", all) == null, "also the player's own, inside its folder");
            Check(Themes.NameOf("Mods/My_Valley/ThemeMix.xml") == "My Valley" && Themes.NameOf("4567890123/ThemeMix.xml") == "4567890123" && Themes.NameOf("123/Some_theme.crp") == "Some theme", "a mix that is gone keeps the name of its folder");
            using (PackageReader r = new PackageReader())
                foreach (Theme v in new Theme[] { found[2], found[0], Themes.Read(r, "4567890123/ThemeMix.xml", all), Themes.Read(r, "Mods/Valley/ThemeMix.xml", all), Themes.Read(r, "Settings/ThemeMixerSettings.xml", all) })
                {
                    Check(v.Texture("grassDiffuseAsset").Width == 2048 && v.Texture("grassDiffuseAsset").File.EndsWith("Other Theme .crp") && v.Texture("upwardRoadDiffuse").Width == 2048 && v.Texture("upwardRoadDiffuse").Height == 1024 && v.Texture("cliffDiffuseAsset").File.EndsWith("Alps.crp"), "a mix takes each texture from its own theme: " + v.Key);
                    Check(v.Number("grassTiling", 9f) == 0.0125f && v.Number("cliffDiffuseTiling", 9f) == 0.04f && v.Number("ruinedTiling", 9f) == 9f && v.Texture("ruinedDiffuseAsset") == null, "with the size its maker chose, or else that of the theme");
                    Check(v.Numbers("grassForestColorOffset")[0] == -0.01f && v.Numbers("grassForestColorOffset")[2] == 1e-5f && v.Numbers("waterClean")[2] == 0.75f && v.Numbers("waterUnder")[1] == 0.5f && v.Numbers("waterDirty") == null, "and the colors in the same way");
                    Check(v.Missing.Count == 0, "with nothing missing");
                }
            Check(found[2].Lut == "Clear day" && found[0].Lut == null && found[0].Name == "", "says which LUT it was made for, and the last mix has no name");
            Theme bay = found[1];
            Check(bay.Missing.Count == 1 && Mixes.NameOf(bay.Missing[0]) == "Gone Coast" && bay.Texture("grassDiffuseAsset") != null && bay.Texture("sandDiffuseAsset") == null, "a mix names each theme it lacks once, and the rest of it works");
            // Theme Mixer brings copies of the game's own themes. Which number it had when the mix was made does not matter.
            new TestPackage { Package = "1899640536" }.Texture("cliffDiffuseAsset", 2048, 2048, true, false, 0, 120, 100, 80, 0).Save(Path.Combine(all.Workshop, "1899640536/Tropical.crp"), "CO-Tropical-Theme", true);
            found = Themes.Find(null, all, delegate { return false; }, delegate { });
            using (PackageReader r = new PackageReader())
                Check(found[1].Texture("cliffDiffuseAsset") != null && Themes.Read(r, "5678901234/ThemeMix.xml", all).Texture("cliffDiffuseAsset") != null, "uses the game's own themes where Theme Mixer has them");
            // The player subscribes to the missing theme while the panel is open.
            Func<bool> stop = delegate { return false; };
            Dictionary<string, bool> items = Themes.Items(all);
            Check(Themes.Same(found, Themes.FindAgain(null, found, items, all, stop, delegate { })), "a second search finds the same");
            string late = Path.Combine(all.Workshop, "3456789012");
            Directory.CreateDirectory(late);
            Check(Themes.Same(found, Themes.FindAgain(null, found, items, all, stop, delegate { })), "a folder that Steam has not filled yet changes nothing");
            new TestPackage { Package = "3456789012" }.Word("name", "Gone Coast").Texture("sandDiffuseAsset", 2048, 2048, true, false, 0, 180, 170, 120, 0).Save(Path.Combine(late, "Coast.crp"), "Gone_Coast", true);
            List<Theme> more = Themes.FindAgain(new List<string> { Path.Combine(late, "Coast.crp") }, found, items, all, stop, delegate { });
            Check(more.Count == found.Count + 1 && !Themes.Same(found, more) && more[1].Name == "Bay" && more[1].Missing.Count == 0 && more[1].Texture("sandDiffuseAsset") != null, "a theme that has just arrived is found once, and completes the mix that lacked it");
            Directory.Delete(late, true);
            Check(Themes.Same(found, Themes.FindAgain(null, more, items, all, stop, delegate { })), "one that is gone is left out again");
        }
        finally { System.Threading.Thread.CurrentThread.CurrentCulture = culture; }
    }

    /// <summary>Notices what the player has just subscribed to.</summary>
    private static void WatchChecks(string dir)
    {
        string a = Path.Combine(dir, "a"), b = Path.Combine(dir, "b");
        Directory.CreateDirectory(a);
        FolderWatch w = new FolderWatch(a, b, null, "");
        Check(!w.Changed(0f) && !w.Changed(10f), "nothing new in the folders gives no new search");
        Directory.CreateDirectory(Path.Combine(a, "new"));
        Directory.SetLastWriteTimeUtc(a, DateTime.UtcNow.AddMinutes(1));
        Check(!w.Changed(11f) && w.Changed(12f), "something new is noticed within two seconds");
        int times = 0;
        for (float t = 12f; t < 60f; t += 0.5f) if (w.Changed(t)) times++;
        Check(times == FolderWatch.Again, "it looks a few more times while Steam fills the folder, and then rests: " + times);
        Directory.CreateDirectory(b);
        Check(w.Changed(100f), "also a folder that was not there before");
    }

    /// <summary>The player's own mixes in the settings.</summary>
    private static void OwnMixChecks(string path, Action<string> quiet)
    {
        Settings s = Settings.Defaults();
        s.City = "Aalborg";
        s.Take(Part.Grass, "111/Meadow.crp"); s.Take(Part.Water, Parts.Map);
        Settings before = s.Clone();
        s.SaveMix("Valley", s.From);
        Check(!s.SameChoices(before) && before.Mixes.Length == 0 && s.FindMix("valley").From(Part.Grass) == "111/Meadow.crp" && s.FindMix("Valley").From(Part.Rock) == Parts.Automatic, "keeps the ground of the moment under a name, and undo can take it back");
        s.Take(Part.Grass, Parts.Natural);
        s.SaveMix("Alps", s.From);
        Settings.Mix old = s.FindMix("Valley");
        s.SaveMix("VALLEY", s.From);
        Check(s.Mixes.Length == 2 && s.Mixes[0].Name == "Alps" && s.Mixes[1].Name == "VALLEY" && s.Mixes[1].From(Part.Grass) == Parts.Natural && old.From(Part.Grass) == "111/Meadow.crp", "the same name replaces a mix, and they are sorted");
        s.Save(path);
        Settings r = Settings.Load(path, quiet);
        Check(r.Mixes.Length == 2 && r.Mixes[1].From(Part.Water) == Parts.Map && r.Mixes[1].Ground.Length == Parts.All.Length, "remembers mixes");
        r.City = "Odense";
        r.UseMix(r.Mixes[1]);
        Check(r.From(Part.Grass) == Parts.Natural && r.From(Part.Water) == Parts.Map && r.From(Part.Rock) == Parts.Automatic, "another city can use them");
        r.City = "Aalborg";
        r.Take(Part.Grass, "222/Coast.crp");
        r.City = "Odense";
        r.DropMix("VALLEY");
        Check(r.Mixes.Length == 1 && r.FindMix("Valley") == null && r.From(Part.Grass) == Parts.Natural, "a city keeps the ground of a mix that is deleted");
        r.ResetChoices();
        Check(r.Mixes.Length == 1, "starting over keeps saved mixes");
        s[P.Forest] = 150; s[P.ForestColor] = 40; s[P.FertileWarmth] = -20; s[P.Haze] = 33;
        s.SaveMix("Woods", s.From);
        s.Save(path);
        r = Settings.Load(path, quiet);
        Settings.Mix woods = r.FindMix("Woods");
        Check(woods.Sliders.Length == 16 && r.HasSliders(woods), "a mix remembers the colors of fertile land and forest");
        r[P.ForestColor] = 0; r[P.Haze] = 5;
        Check(!r.HasSliders(woods), "and is not in use with others");
        r.UseMix(woods);
        Check(r[P.Forest] == 150 && r[P.ForestColor] == 40 && r[P.FertileWarmth] == -20 && r[P.Haze] == 5 && r.HasSliders(woods), "using it brings them back, and no other slider");
        Check(r.Sizes.Equals(Sizes.Plain), "textures have their own size until a slider is moved");
        r[P.GravelSize] = 200; r[P.OilSize] = 10;
        Check(r.Sizes.Of(Part.Gravel) == 2f && r.Sizes.Of(Part.Oil) == 0.25f && r.Sizes.Of(Part.Earth) == 1f && r.Sizes.Of(Part.Roads) == 1f && !Array.Exists(Params.All, delegate(Param p) { return Params.IsSize(p.Id) && p.PartOfLook; }) && !r.HasSliders(woods), "each size belongs to one part and to no preset");
        r.SaveMix("Coarse", r.From);
        r.Save(path);
        r = Settings.Load(path, quiet);
        r.UseMix(r.FindMix("Woods"));
        Check(r.Sizes.Equals(Sizes.Plain), "a mix brings its own sizes back");
        r.UseMix(r.FindMix("Coarse"));
        Check(r[P.GravelSize] == 200 && r[P.OilSize] == 25 && Settings.SizesOf(r.FindMix("Coarse")).Gravel == 2f && r.HasSliders(r.FindMix("Coarse")), "and one with others keeps them in the file");
        Settings.Mix early = new Settings.Mix { Name = "Early", Ground = new Settings.GroundChoice[0] };
        Check(!r.HasSliders(early), "a mix from before there were sizes is not in use with others");
        r.UseMix(early);
        Check(r.Sizes.Equals(Sizes.Plain) && r.HasSliders(early), "and it has the themes' own");
        for (int i = 0; i < Parts.All.Length; i++)
        {
            P[] own = Params.OfPart(Parts.All[i]);
            Check((own == null) == (Parts.All[i] == Part.Roads || Parts.All[i] == Part.Water), Parts.All[i] + " has sliders if the game can show them");
            if (own == null || own.Length != 1) continue;
            Settings one = Settings.Defaults();
            one[own[0]] = 300;
            Check(Array.TrueForAll(Parts.All, delegate(Part p) { return one.Sizes.Of(p) == (p == Parts.All[i] ? 3f : 1f); }), Parts.All[i] + " has a size of its own");
        }
        File.WriteAllText(path, "<Settings><Mixes><Mix Name='A'/><Mix><Ground/></Mix><Mix Name='B'><Ground><GroundChoice Part='Grass' From='map'/><GroundChoice Part='Rock'/><GroundChoice From='map'/></Ground></Mix></Mixes></Settings>");
        r = Settings.Load(path, quiet);
        Check(r.Mixes.Length == 1 && r.Mixes[0].From(Part.Grass) == Parts.Map && r.Mixes[0].From(Part.Rock) == Parts.Automatic, "damaged mixes in the file do no harm");

        // Until version 6 there were fewer parts, and one slider for all colors in the grass.
        File.WriteAllText(path, "<Settings><Version>5</Version><Own/><Ground><GroundChoice City='X' Part='Earth' From='1/a.crp'/><GroundChoice City='Y' Part='Grass' From='natural'/></Ground><Sliders><Entry Name='Fertile' Value='60'/></Sliders>"
            + "<Mixes><Mix Name='Old'><Ground><GroundChoice Part='Grass' From='2/b.crp'/><GroundChoice Part='Earth' From='recommended'/></Ground></Mix></Mixes></Settings>");
        r = Settings.Load(path, quiet);
        r.City = "X";
        Check(r.From(Part.Ore) == "1/a.crp" && r.From(Part.Oil) == "1/a.crp" && r.From(Part.Gravel) == "1/a.crp" && r.From(Part.Earth) == "1/a.crp" && r.From(Part.Fertile) == Parts.Automatic, "an older file keeps gravel, ore and oil as they were");
        r.City = "Y";
        Check(r.From(Part.Fertile) == Parts.Natural && r.From(Part.Forest) == Parts.Natural && r.From(Part.Ore) == Parts.Automatic && r[P.Fertile] == 60 && r[P.Forest] == 60, "and the colors in the grass");
        Settings.Mix old6 = r.FindMix("Old");
        Check(old6.From(Part.Forest) == "2/b.crp" && old6.From(Part.Oil) == Parts.Recommended && old6.From(Part.Gravel) == Parts.Recommended && old6.Sliders == null && r.HasSliders(old6), "in mixes too");
        r.UseMix(old6);
        Check(r[P.Forest] == 60, "and those leave the sliders alone");
        r[P.Forest] = 10;
        r.Take(Part.Oil, Parts.Map);
        r.Save(path);
        r = Settings.Load(path, quiet);
        r.City = "Y";
        Check(r.From(Part.Oil) == Parts.Map && r.From(Part.Earth) == Parts.Recommended && r[P.Forest] == 10 && r[P.Fertile] == 60, "but only once");

        // Until version 7 gravel came with the earth, but ore and oil had their own.
        File.WriteAllText(path, "<Settings><Version>6</Version><Ground><GroundChoice City='X' Part='Earth' From='1/a.crp'/><GroundChoice City='X' Part='Ore' From='map'/></Ground>"
            + "<Mixes><Mix Name='Six'><Ground><GroundChoice Part='Earth' From='natural'/><GroundChoice Part='Oil' From='map'/></Ground></Mix></Mixes></Settings>");
        r = Settings.Load(path, quiet);
        r.City = "X";
        Settings.Mix six = r.FindMix("Six");
        Check(r.From(Part.Gravel) == "1/a.crp" && r.From(Part.Ore) == Parts.Map && r.From(Part.Oil) == Parts.Automatic && r.Ground.Length == 3 && six.From(Part.Gravel) == Parts.Natural && six.From(Part.Oil) == Parts.Map && six.Ground.Length == 3, "a file from version 6 gets only gravel from the earth");
        r.Take(Part.Gravel, "2/b.crp");
        r.Save(path);
        r = Settings.Load(path, quiet);
        r.City = "X";
        Check(r.From(Part.Gravel) == "2/b.crp" && r.From(Part.Earth) == "1/a.crp" && r.Ground.Length == 3, "and then earth and gravel can differ");
    }

    private static bool Near(GroundSample s, int at, int r, int g, int b, int a)
    {
        return Math.Abs(s.Pixels[at * 4] - r) < 9 && Math.Abs(s.Pixels[at * 4 + 1] - g) < 5 && Math.Abs(s.Pixels[at * 4 + 2] - b) < 9 && s.Pixels[at * 4 + 3] == a;
    }

    /// <summary>A picture of a sky as rows of color from the bottom up, drawn by its layout. The color tells the direction.</summary>
    private static SkySample Sky(SkyLayout layout, int wide, int high)
    {
        int files = layout == SkyLayout.Sides ? 6 : 1;
        byte[] p = new byte[wide * high * 3 * files];
        for (int file = 0; file < files; file++) for (int y = 0; y < high; y++) for (int x = 0; x < wide; x++)
        {
            double a, b, c;
            if (layout == SkyLayout.Around || layout == SkyLayout.Above)
            {
                double turn = ((x + 0.5) / wide - 0.5) * 2 * Math.PI, up = layout == SkyLayout.Above ? (y + 0.5) / high * Math.PI / 2 : ((y + 0.5) / high - 0.5) * Math.PI;
                a = Math.Cos(up) * Math.Sin(turn); b = Math.Sin(up); c = Math.Cos(up) * Math.Cos(turn);
            }
            else
            {
                int q = layout == SkyLayout.Sides ? wide : wide / 4, column = x / q, row = y / q, side = file;
                if (layout == SkyLayout.Cross) side = row == 1 ? new int[] { 1, 4, 0, 5 }[column] : column == 1 ? row == 2 ? 2 : 3 : -1;
                double u = (x % q + 0.5) / q * 2 - 1, v = (y % q + 0.5) / q * 2 - 1;
                if (side < 0) { a = b = c = 0; }
                else if (side == 0) { a = 1; b = v; c = -u; }
                else if (side == 1) { a = -1; b = v; c = u; }
                else if (side == 2) { a = u; b = 1; c = -v; }
                else if (side == 3) { a = u; b = -1; c = v; }
                else if (side == 4) { a = u; b = v; c = 1; }
                else { a = -u; b = v; c = -1; }
                double length = Math.Max(Math.Sqrt(a * a + b * b + c * c), 1e-9);
                a /= length; b /= length; c /= length;
            }
            int at = ((file * high + y) * wide + x) * 3;
            p[at] = (byte)(127.5 + 127 * a); p[at + 1] = (byte)(127.5 + 127 * b); p[at + 2] = (byte)(127.5 + 127 * c);
        }
        return new SkySample(layout, p, wide, high);
    }

    /// <summary>Pictures of skies: finding them, reading every layout the right way round, and measuring them.</summary>
    private static void SkyChecks(string dir)
    {
        List<string> said = new List<string>();
        Action<string> log = delegate(string s) { said.Add(s); };
        string mods = Path.Combine(dir, "mods"), own = Path.Combine(dir, "own"), pack = Path.Combine(mods, "111"), clouds = Path.Combine(Path.Combine(mods, "222"), "ADClouds"), bad = Path.Combine(mods, "333");
        Check(SkyFiles.Find(new string[] { mods, null, "" }, own, log).Count == 0 && said.Count == 0, "no folders with sky pictures is no problem");
        foreach (string f in new string[] { pack, clouds, bad, Path.Combine(own, "Clouds"), Path.Combine(mods, "444") }) Directory.CreateDirectory(f);
        Action<string> touch = delegate(string f) { File.WriteAllText(f, ""); };
        File.WriteAllText(Path.Combine(pack, "CubemapReplacements.xml"), "<?xml version='1.0'?><CubemapReplacementsConfig><!-- all --><Replacements>" +
            "<CubemapReplacement size='1024' code='b day' description='  Zebra sky ' file_prefix='one_' is_split_format='false' time_period='day'/>" +
            "<CubemapReplacement size='1024' code='c' description='' file_prefix='two_' is_split_format='True' is_night='true'/>" +
            "<CubemapReplacement size='1024' code='space' description='Stars' file_prefix='three_' is_outer_space='true'/>" +
            "<CubemapReplacement size='1024' code='gone' description='Gone' file_prefix='four_'/>" +
            "<CubemapReplacement size='1024' code='period' description='Late' file_prefix='three_' time_period='night'/>" +
            "<CubemapReplacement size='1024' code='night' description='Valley Night' file_prefix='three_' is_night='false'/>" +
            "<CubemapReplacement size='1024' code='castle' description='Knights Hill' file_prefix='three_' is_night='false'/>" +
            "<CubemapReplacement size='1024' code='c' description='Twice' file_prefix='three_'/></Replacements></CubemapReplacementsConfig>");
        foreach (string f in new string[] { "one_cubemap.png", "two_posx.png", "two_negx.png", "two_posy.png", "two_negy.png", "two_posz.png", "two_negz.png", "three_cubemap.png" }) touch(Path.Combine(pack, f));
        foreach (string f in new string[] { "clouds_5.png", "Night clouds.PNG", "readme.txt" }) touch(Path.Combine(clouds, f));
        File.WriteAllText(Path.Combine(bad, "CubemapReplacements.xml"), "<CubemapReplacementsConfig><Repl");
        touch(Path.Combine(own, "my_home.jpg")); touch(Path.Combine(own, "notes.doc")); touch(Path.Combine(Path.Combine(own, "Clouds"), "soft.jpeg"));
        List<SkyFile> all = SkyFiles.Find(new string[] { mods }, own, log);
        Check(string.Join(", ", all.ConvertAll<string>(delegate(SkyFile f) { return f.Name + (f.Night ? "*" : ""); }).ToArray()) == "C*, Knights Hill, Late*, My home, Stars*, Valley Night*, Zebra sky, Clouds 5, Night clouds*, Soft", "finds skies and then clouds, each sorted by name, and knows which are for the night");
        Check(said.Count == 2 && said.Exists(delegate(string s) { return s.Contains("four_cubemap.png"); }) && said.Exists(delegate(string s) { return s.Contains("333"); }), "tells about a missing file and a broken pack, and reads the rest");
        SkyFile split = all.Find(delegate(SkyFile f) { return f.Key == "111/c"; });
        Check(split.Files.Length == 6 && split.Files[0].EndsWith("two_posx.png") && split.Files[2].EndsWith("two_posy.png") && split.Files[5].EndsWith("two_negz.png"), "a sky in six files comes in a fixed order, and the first of two with the same code counts");
        Check(all.TrueForAll(delegate(SkyFile f) { SkyFile g = SkyFiles.Get(f.Key, new string[] { mods }, own, log); return g != null && g.Name == f.Name && g.Files[0] == f.Files[0] && g.Clouds == f.Clouds && g.Night == f.Night; }), "each is found again by its key");
        foreach (string gone in new string[] { "", "/", "111/", "111/x", "999/c", "Mine/none", "..\\mods/111", "../111/c", "a<b/c", "Mine/../111/c", "nothing" })
            Check(SkyFiles.Get(gone, new string[] { mods, null }, own, log) == null, "no sky has the key \"" + gone + "\"");
        string sly = Path.Combine(mods, "555"), other = Path.Combine(mods, "444"), entries = "";
        Directory.CreateDirectory(sly);
        touch(Path.Combine(sly, "cubemap.png")); touch(Path.Combine(other, "cubemap.png"));
        foreach (string start in new string[] { "../444/", "x/../../444/", "..\\444\\", other + "/", "\\\\pc\\share\\", "//pc/share/", "" }) entries += "<CubemapReplacement code='n" + entries.Length + "' file_prefix='" + start + "'/>";
        File.WriteAllText(Path.Combine(sly, "CubemapReplacements.xml"), "<CubemapReplacementsConfig><Replacements>" + entries + "</Replacements></CubemapReplacementsConfig>");
        said.Clear();
        Check(SkyFiles.Find(new string[] { mods }, own, log).FindAll(delegate(SkyFile f) { return f.Key.StartsWith("555/"); }).Count == 1 && said.FindAll(delegate(string s) { return s.Contains("555"); }).Count == 6, "a pack cannot lead to files outside its own folder or on another PC");
        Check(SkyFiles.NameOf("111/Clouds/a b") == "a b" && SkyFiles.NameOf("111/evening_glow") == "evening glow" && SkyFiles.NameOf("Mine/my_home") == "My home" && SkyFiles.NameOf("x") == "x", "names one that is gone");

        // Unity treats # and ? and % in an address as something else than a part of the file name.
        Check(SkyFiles.Address("C:\\Sky files\\\u00c6ble #1 100% (bl\u00e5)?.png") == "file:///C:/Sky%20files/%C3%86ble%20%231%20100%25%20%28bl%C3%A5%29%3F.png", "an address for any file name: " + SkyFiles.Address("C:\\Sky files\\\u00c6ble #1 100% (bl\u00e5)?.png"));
        Check(SkyFiles.Address("/home/a b.png") == "file:///home/a%20b.png" && SkyFiles.Address("\\\\pc\\share\\a.png") == "file://pc/share/a.png", "also on other systems and in the network");
        Check(new Uri(SkyFiles.Address("C:\\x\\a+b&c=d#e.png")).LocalPath == "C:\\x\\a+b&c=d#e.png", "an address leads back to the file");

        Check(SkyFiles.LayoutOf(4096, 3072, 1) == SkyLayout.Cross && SkyFiles.LayoutOf(8192, 2048, 1) == SkyLayout.Above && SkyFiles.LayoutOf(8192, 4096, 1) == SkyLayout.Around && SkyFiles.LayoutOf(512, 512, 6) == SkyLayout.Sides, "knows a layout by its shape");
        Check(SkyFiles.LayoutOf(1920, 1080, 1) == null && SkyFiles.LayoutOf(512, 512, 1) == null && SkyFiles.LayoutOf(4096, 3072, 6) == null && SkyFiles.LayoutOf(0, 0, 1) == null && SkyFiles.LayoutOf(1025, 512, 1) == SkyLayout.Around, "and says no to other pictures");
        Check(SkyFiles.SideOf(SkyLayout.Cross, 8192, 2048) == 2048 && SkyFiles.SideOf(SkyLayout.Cross, 8192, 1024) == 1024 && SkyFiles.SideOf(SkyLayout.Cross, 4096, 2048) == 1024 && SkyFiles.SideOf(SkyLayout.Above, 8192, 2048) == 2048 && SkyFiles.SideOf(SkyLayout.Around, 2048, 2048) == 512 && SkyFiles.SideOf(SkyLayout.Sides, 1000, 2048) == 1024 && SkyFiles.SideOf(SkyLayout.Cross, 64, 2048) == 128, "a side of the sky is as wide as the file needs");

        foreach (SkyLayout layout in new SkyLayout[] { SkyLayout.Cross, SkyLayout.Around, SkyLayout.Above, SkyLayout.Sides })
        {
            SkySample s = layout == SkyLayout.Cross ? Sky(layout, 256, 192) : layout == SkyLayout.Around ? Sky(layout, 512, 256) : layout == SkyLayout.Above ? Sky(layout, 512, 128) : Sky(layout, 64, 64);
            float most = 0f;
            float[] c = new float[3];
            for (int i = 0; i < 4000; i++)
            {
                double up = (i % 40 + 0.5) / 40 * 0.99, turn = i / 40 * 0.0628, side = Math.Sqrt(1 - up * up), a = side * Math.Sin(turn), b = side * Math.Cos(turn);
                foreach (int sign in new int[] { 1, -1 })
                {
                    s.Look((float)a, (float)(sign * up), (float)b, c);
                    most = Math.Max(most, Math.Max(Math.Abs(c[0] * 2 - 1 - (float)a), Math.Max(Math.Abs(c[1] * 2 - 1 - (float)up), Math.Abs(c[2] * 2 - 1 - (float)b))));
                }
            }
            Check(most < 0.035f, layout + ": every direction has its own color, and below the horizon it is upside down, at most " + most + " away");
        }

        // A sky with a sun at 90 degrees to the right, one that is grey everywhere, and clouds.
        const int wide = 512, high = 256;
        byte[] sunny = new byte[wide * high * 3], grey = new byte[wide * high * 3], half = new byte[wide * high / 2 * 3], black = new byte[wide * high * 3];
        for (int i = 0; i < wide * high; i++)
        {
            int x = i % wide - wide * 3 / 4, y = i / wide - high * 3 / 4;
            bool sun = x * x + y * y < 90;
            sunny[3 * i] = (byte)(sun ? 255 : 60); sunny[3 * i + 1] = (byte)(sun ? 250 : 100); sunny[3 * i + 2] = (byte)(sun ? 240 : 170);
            grey[3 * i] = grey[3 * i + 1] = grey[3 * i + 2] = (byte)(150 + i / wide % 9);
        }
        for (int i = 0; i < wide * high / 2; i++) half[3 * i] = half[3 * i + 1] = half[3 * i + 2] = (byte)(i % wide < wide / 2 ? 255 : 0);
        SkyMeasure blue = new SkySample(SkyLayout.Around, sunny, wide, high).Measure(false), dull = new SkySample(SkyLayout.Around, grey, wide, high).Measure(false), white = new SkySample(SkyLayout.Above, half, wide, high / 2).Measure(true), none = new SkySample(SkyLayout.Around, black, wide, high).Measure(false);
        Check(Math.Abs(blue.Brightest - Math.PI / 2) < 0.03 && blue.Cover < 0.05f && blue.Even < 0.05f, "finds the sun: " + blue.Brightest + ", cover " + blue.Cover + ", even " + blue.Even);
        Check(dull.Cover > 0.95f && dull.Even > 0.9f && dull.Mean > blue.Mean, "a grey sky covers everything and hides the sun: " + dull.Cover + ", " + dull.Even);
        Check(Math.Abs(white.Cover - 0.5f) < 0.02f && white.Even == 0f, "clouds alone never hide the sun: " + white.Cover);
        Check(none.Mean > 0f && !float.IsNaN(none.Brightest) && !float.IsNaN(none.Even), "a black picture does no harm");
        for (float l = 0f; l <= 1f; l += 0.05f) Check(Math.Abs(SkyMeasure.Closed(SkyMeasure.Opened(l)) - l) < 0.001f && Math.Abs(SkyMeasure.Linear(SkyMeasure.Gamma(l)) - l) < 0.001f, "light goes there and back at " + l);

        byte[] card = new byte[60 * 26 * 3];
        new SkySample(SkyLayout.Around, sunny, wide, high).Draw(false, card, 60, 26);
        int best = 0;
        for (int i = 0; i < 60 * 26; i++) if (card[3 * i] > card[3 * best]) best = i;
        Check(best % 60 < 30 && best % 60 > 5 && card[3 * best] > 200, "a card shows the sun to the left of the middle");
        new SkySample(SkyLayout.Above, half, wide, high / 2).Draw(true, card, 60, 26);
        Check(card[2] > card[0], "clouds are shown in front of a blue sky");
        new SkySample(SkyLayout.Around, black, wide, high).Draw(false, card, 60, 26);
        Check(Array.TrueForAll(card, delegate(byte b) { return b < 3; }), "the card of a black picture is black");
    }

    private static void GroundChecks(string folder)
    {
        string[] textures = { "grassDiffuseAsset", "ruinedDiffuseAsset", "gravelDiffuseAsset", "pavementDiffuseAsset", "upwardRoadDiffuse", "cliffDiffuseAsset", "sandDiffuseAsset", "cliffSandNormalAsset", "waterNormalAsset", "waterFoamAsset" };
        string[] sizes = { "grassTiling", "ruinedTiling", "gravelTiling", "pavementTiling", null, "cliffDiffuseTiling", "sandDiffuseTiling", "cliffSandNormalTiling", null, null };
        long all = 0;
        using (PackageReader r = new PackageReader())
        {
            Theme t = Theme.ReadList(r, Path.Combine(folder, "Ground.txt"), Parts.Recommended);
            GroundSample s = new GroundSample();
            byte[] space = GroundSample.Space();
            float[] light = new float[textures.Length];
            string wrong = "";
            for (int i = 0; i < textures.Length; i++)
            {
                ThemeTexture x = t.Texture(textures[i]);
                float often = sizes[i] == null ? 0.0625f : t.Number(sizes[i], 0f);
                if (x == null) { wrong += " " + textures[i] + " is missing"; continue; }
                long size = new FileInfo(x.File).Length;
                all += size;
                if (!x.Complete || x.Width != x.Height || (x.Width & x.Width - 1) != 0 || x.Width > 4096 || x.Offset(x.Levels) != size || often <= 0f || often > 0.0626f || x.Linear != textures[i].Contains("Normal")) wrong += " " + textures[i];
                r.Open(x.File);
                s.Read(r, x, space, 1f / often, 1f / often);
                double red = 0, green = 0, blue = 0;
                for (int k = 0; k < 256 * 256; k++) { red += s.Pixels[k * 4]; green += s.Pixels[k * 4 + 1]; blue += s.Pixels[k * 4 + 2]; }
                light[i] = (float)((red + green + blue) / 3 / 65536);
                if (i == 0 && !(green > red && red > blue)) wrong += " the grass is not green";
                if ((i == 3 || i == 4) && Math.Abs(red - blue) > 0.06 * red) wrong += " " + textures[i] + " is not grey";
            }
            Check(wrong == "", "the recommended ground has all its textures" + wrong);
            Check(light[0] < light[1] && light[1] < light[3] && light[3] < light[6], "from dark grass to light sand");
            Check(Directory.GetFiles(folder).Length == textures.Length + 1 && all < 100000000, "with no file left over, and takes less than 100 MB (" + all / 1000000 + ")");
            Check(t.Numbers("grassFertilityColorOffset").Length == 3 && t.Numbers("waterClean").Length == 3 && t.Numbers("waterDirty") == null && t.Texture("oreDiffuseAsset") == null, "ore, oil and dirty water still look like the map wants");
        }
    }

    /// <summary>The LUT files that come with the mod must be there, and must not show bands or turn a shade around.</summary>
    private static void LutChecks(string folder)
    {
        Check(Directory.GetFiles(folder).Length == LutPack.All.Length * 2, "every LUT has two files and no others are left over");
        foreach (PackedLut l in LutPack.All)
        {
            string file = Path.Combine(folder, l.Name);
            Check(File.Exists(file + ".png") && File.Exists(file + ".jpg") && l.Help.Length > 0, l.Name + " has a table, a picture and a text");
            if (!File.Exists(file + ".png")) continue;
            float[] t = new float[N * N * N * 3];
            using (Bitmap b = new Bitmap(file + ".png"))
            {
                Check(b.Width == N * N && b.Height == N, l.Name + " has the size the game reads");
                if (b.Width != N * N || b.Height != N) continue;
                for (int blue = 0; blue < N; blue++) for (int green = 0; green < N; green++) for (int red = 0; red < N; red++)
                {
                    Color c = b.GetPixel(blue * N + red, green);
                    int at = At(red, green, blue);
                    t[at] = c.R / 255f; t[at + 1] = c.G / 255f; t[at + 2] = c.B / 255f;
                }
            }
            int end = N - 1;
            Check(t[At(end, 0, 0)] > 0.4f && t[At(0, end, 0) + 1] > 0.4f && t[At(0, 0, end) + 2] > 0.4f && t[At(end, 0, 0) + 2] < 0.4f && t[At(0, 0, end)] < 0.4f, l.Name + " keeps red, green and blue in their places");
            Check(t[At(0, 0, 0) + 1] < 0.1f && t[At(end, end, end) + 1] > 0.9f, l.Name + " keeps black dark and white bright");

            // One step along red, green or blue: that color never goes down, and no color jumps.
            float jump = 0, back = 0;
            for (int i = 0; i < N; i++) for (int j = 0; j < N; j++) for (int k = 1; k < N; k++)
            {
                int[] from = { At(k - 1, i, j), At(i, k - 1, j), At(i, j, k - 1) }, to = { At(k, i, j), At(i, k, j), At(i, j, k) };
                for (int axis = 0; axis < 3; axis++)
                {
                    for (int c = 0; c < 3; c++) jump = Math.Max(jump, Math.Abs(t[to[axis] + c] - t[from[axis] + c]));
                    back = Math.Max(back, t[from[axis] + axis] - t[to[axis] + axis]);
                }
            }
            Check(jump < 0.25f && back < 0.005f, l.Name + " is smooth, largest step " + jump + ", largest step back " + back);

            foreach (Look look in Looks.All)
            {
                Grading.Settings s = Grade(look);
                s.OwnTable = 1;
                bool rising;
                LargestStep(Build(s, t, N), out rising);
                Check(rising, l.Name + " with " + look.Name + " never turns greys around");
                if (look.Lut != l.Key) continue;
                s.OwnTable = look[P.ColorTable] / 100;
                float[] shown = Build(s, t, N);
                float step = LargestStep(shown, out rising);
                Check(rising && step < 0.25f && shown[1] < 0.1f && shown[shown.Length - 2] > 0.9f, look.Name + " with its own LUT is smooth from black to white, largest step " + step);
            }
        }
    }

    private static int Main(string[] args)
    {
        int far = Cascades.FirstStep(Cascades.Nearest(110, 35, 45), 1168, 99);
        Check(Cascades.End(far, 0) > 0.1f && Cascades.End(far, 0) < Cascades.End(far, 1) && Cascades.End(far, 1) < Cascades.End(far, 2) && Cascades.End(far, 2) < 1, "shadow maps lie in order inside the range");
        Check(Cascades.End(Cascades.FirstStep(Cascades.Nearest(2, 5, 45), 400, 99), 0) < 0.07f, "at street level the first shadow map is close");
        Check(Cascades.FirstStep(Cascades.Nearest(112, 35, 45), 1168, far) == far, "a small camera move leaves the shadow maps alone");
        Check(!float.IsNaN(Cascades.End(Cascades.FirstStep(Cascades.Nearest(-5, -80, 45), 0, 99), 0)), "a camera below ground gives valid shadow maps");
        ShadowDistance reach = new ShadowDistance();
        Check(reach.Next(400, -1, 1.5f) == 600 && reach.Next(600, -1, 1.5f) == 600 && reach.Next(400, -1, 1.5f) == 600, "the shadow distance is not multiplied twice");
        Check(reach.Next(900, 400, 1.5f) == 600 && reach.Next(600, 400, 0.5f) == 200, "the game's own shadow distance wins over a camera mod");
        Check(Math.Abs(ShadowDistance.Own(158.1f, 2) - 1168.9f) < 1f && Math.Abs(ShadowDistance.Own(338.9f, 2) - 1590.8f) < 1f, "the shadow distance is the one measured in the game");
        Check(ShadowDistance.Own(9000, 1) == 6000 && ShadowDistance.Own(0, 0) == 280, "the shadow distance stays within the game's own limits");
        Check(reach.Back(200) == 900 && reach.Back(700) == 700, "the shadow distance goes back to what was asked for");
        float[] identity = Table(N, false);
        Grading.Settings zero = new Grading.Settings();
        Check(Difference(Build(zero, null, 0), identity) < 1e-5f, "neutral settings leave colors alone");
        Grading.Settings keep = zero; keep.OwnTable = 1;
        Check(Difference(Build(keep, Table(16, true), 16), Table(N, true)) < 1e-4f, "a 16 table is kept whole at 32");
        Check(Difference(Build(zero, Table(16, true), 16), identity) < 1e-5f, "a table can be left out");
        Grading.Settings mix = zero; mix.GameTable = 1;
        Check(Difference(Build(mix, Table(16, true), 16, identity, N), Table(N, true)) < 1e-4f, "with no strength only the game's table counts");
        mix.GameTable = 0.5f; mix.OwnTable = 0.5f;
        float[] half = Build(mix, Table(16, true), 16, identity, N);
        Check(Math.Abs(half[At(31, 0, 0)] - 0.5f) < 1e-4f && Math.Abs(half[At(0, 0, 0) + 2] - 0.5f) < 1e-4f, "half the strength is halfway between the game's table and the chosen one");

        foreach (float v in new float[] { -1, -0.5f, 0.5f, 1 })
        {
            Grading.Settings s = zero; s.Contrast = v; s.Brightness = v;
            float[] t = Build(s, null, 0);
            Check(t[At(0, 0, 0)] < 1e-5f && t[At(N - 1, N - 1, N - 1)] > 0.9999f, "black and white stay put at " + v);
            bool rising = true;
            for (int i = 1; i < N; i++) rising &= t[At(i, i, i)] >= t[At(i - 1, i - 1, i - 1)];
            Check(rising, "greys never reverse at " + v);
            Check(Math.Sign(t[At(15, 15, 15)] - identity[At(15, 15, 15)]) == Math.Sign(v), "brightness goes the right way at " + v);
        }
        Grading.Settings warm = zero; warm.Warmth = 1;
        float[] w = Build(warm, null, 0);
        Check(w[At(15, 15, 15)] > w[At(15, 15, 15) + 2], "warmth moves grey toward red");
        float[] tone = Grading.Tone(1, 0), rose = Grading.Tone(0, 1), plain = Grading.Tone(0, 0);
        Check(tone[0] > tone[2] && rose[1] < rose[0], "light tones go the right way");
        Check(Math.Abs(plain[0] - 1) + Math.Abs(plain[1] - 1) + Math.Abs(plain[2] - 1) < 1e-5f, "a neutral light tone changes nothing");
        foreach (float x in new float[] { -1, 1 }) foreach (float y in new float[] { -1, 1 })
        {
            float[] c = Grading.Tone(x, y);
            Check(c[0] > 0 && c[1] > 0 && c[2] > 0 && Math.Abs(0.2126f * c[0] + 0.7152f * c[1] + 0.0722f * c[2] - 1) < 0.01f, "light tones keep brightness at " + x + ", " + y);
        }
        Grading.Settings grey = zero; grey.Saturation = -1;
        float[] m = Build(grey, null, 0);
        Check(Math.Abs(m[At(31, 0, 0)] - m[At(31, 0, 0) + 2]) < 1e-5f, "lowest color strength is grey");

        // Each curve must stay smooth at its limits, alone and together.
        foreach (float d in new float[] { -1, 1 }) foreach (float h in new float[] { -1, 1 }) foreach (float c in new float[] { -1, 0, 1 })
        {
            Grading.Settings s = zero; s.Darks = d; s.Brights = h; s.Contrast = c;
            float[] t = Build(s, null, 0);
            bool rising = t[0] < 1e-5f && t[At(N - 1, N - 1, N - 1)] > 0.9999f;
            for (int i = 1; i < N; i++) rising &= t[At(i, i, i)] >= t[At(i - 1, i - 1, i - 1)] - 1e-6f;
            Check(rising, "dark " + d + ", bright " + h + ", contrast " + c + " never reverse");
        }
        Grading.Settings pink = zero; pink.Tint = 1;
        float[] q = Build(pink, null, 0);
        Check(q[At(15, 15, 15)] > q[At(15, 15, 15) + 1], "tint moves grey toward pink");

        foreach (Param p in Params.All)
        {
            Check(p != null && p.Min < p.Max && p.Snap(p.Game) == p.Game && p.Help.Length > 0, "slider is complete: " + (p == null ? "?" : p.Id.ToString()));
            Check(p.Snap(p.Max) == p.Max && p.Snap(p.Max + 99) == p.Max && p.Snap(p.Min - 99) == p.Min, p.Id + " stays in range");
            bool moves = true;
            float v = p.Min;
            for (int i = Math.Min(10, (int)Math.Round((p.Max - p.Min) / p.Step)); i > 0; i--) { float n = p.Snap(v + p.Step); moves &= n > v && p.Show(n) != p.Show(v); v = n; }
            Check(moves, p.Id + " shows every step");
            Check(Array.IndexOf(new P[] { P.Strength, P.ColorTable, P.SkyShare, P.SkyTurn, P.SkyLight, P.SkyDims, P.Daylight, P.FollowSun, P.MovingClouds }, p.Id) >= 0 || Params.IsOfPart(p.Id) ? p.Group == null : Array.IndexOf(Params.Groups, p.Group) >= 0, p.Id + " is on a page");
        }
        foreach (string g in Params.Groups)
        {
            int switches = Array.FindAll(Params.All, delegate(Param p) { return p.Group == g && p.Unit == Unit.Switch; }).Length, sliders = Array.FindAll(Params.All, delegate(Param p) { return p.Group == g; }).Length - switches;
            // The page View is built from rows of its own, and the panel test looks at them.
            if (g != Params.View) Check(sliders <= 9 && switches <= 3, g + " fits the panel");
        }
        RoadEdgeChecks();
        ViewChecks();

        Settings a = Settings.Defaults();
        Check(a.Look == "Recommended" && Looks.All[0].Name == a.Look && a.Lut == Looks.All[0].Lut && a.Quality == "High" && !a.LookAdjusted, "the mod starts with the recommended preset");
        a[P.Tint] = 7; a[P.ShadowRange] = 150;
        Check(a.LookAdjusted && !a.IsNormal(P.ShadowRange), "moved sliders are noticed");
        Looks.Get("Golden").CopyTo(a);
        Check(!a.LookAdjusted && a[P.Tint] == 0 && a[P.ShadowRange] == 150, "a new look resets its own sliders and keeps the rest");

        a[P.Tint] = 25;
        a.SaveLook(1);
        Settings saved = a.Clone();
        Check(a.HasLook(1) && !a.LookAdjusted && a.Normal(P.Tint) == 25, "own look is saved and becomes current");
        a[P.Tint] = 60;
        Check(a.LookAdjusted, "moving a slider away from an own look is noticed");
        Looks.Get("Golden").CopyTo(a);
        a.UseLook(1);
        Check(a[P.Tint] == 25 && a[P.Warmth] == Looks.Get("Golden")[P.Warmth], "own look comes back");
        Settings lut = Settings.Defaults();
        lut.ChooseLut("My.table");
        Check(lut.LookAdjusted && lut[P.ColorTable] == 100 && !lut.SameChoices(Settings.Defaults()), "a chosen LUT is used in full and counts as a change");
        lut.SaveLook(0);
        Looks.Get("Golden").CopyTo(lut);
        Check(lut.Lut == Looks.Get("Golden").Lut && lut[P.ColorTable] == Looks.Get("Golden")[P.ColorTable] && !lut.LookAdjusted, "a preset brings its own LUT and how much of it to use");
        lut.ChooseLut("My.table");
        lut.ChooseLut(Looks.Get("Golden").Lut);
        Check(!lut.LookAdjusted, "choosing the preset's own LUT again brings its strength back");
        lut.UseLook(0);
        Check(lut.Lut == "My.table" && !lut.LookAdjusted, "an own look brings its LUT back");
        lut.ChooseLut("");
        Check(lut.Lut == "" && lut.LookAdjusted, "the game's LUT can be chosen over an own look");
        a.ClearLook(1);
        Check(!a.HasLook(1) && saved.HasLook(1) && !a.SameChoices(saved), "clearing a slot can be undone");
        Check(a[P.Tint] == 25, "clearing a slot keeps the picture");

        Settings placed = a.Clone(), older = Settings.Defaults();
        placed.ButtonX = 40; placed.HasButtonPosition = true; placed.Shortcut = "F8";
        older.KeepSetup(placed);
        Check(older.ButtonX == 40 && older.HasButtonPosition && older.Shortcut == "F8" && older[P.Tint] == 0, "undo keeps placement and shortcut");
        placed.SaveLook(0);
        placed.ResetChoices();
        Check(placed.HasLook(0) && placed.Look == Looks.Default && !placed.LookAdjusted && placed[P.ShadowRange] == 100 && placed.Shortcut == "F8", "starting over keeps own looks and shortcut");

        foreach (Look l in Looks.All)
        {
            Grading.Settings s = Grade(l);
            s.OwnTable = l[P.ColorTable] / 100;
            float[] t = Build(s, identity, N);
            bool ok = true;
            foreach (float f in t) ok &= !float.IsNaN(f) && f >= 0 && f <= 1;
            Check(ok, l.Name + " stays in range");
            float black = Math.Max(t[0], Math.Max(t[1], t[2]));
            Check(black < 0.01f, l.Name + " keeps black black");
            Check(Array.Exists(LutPack.All, delegate(PackedLut x) { return x.Key == l.Lut; }) && l.Description.Length > 0, l.Name + " has a LUT and a text");
            Check(File.Exists(Path.Combine(Path.Combine(args[0], "Looks"), l.Name + ".jpg")), l.Name + " has a picture");
            Check(l[P.Edges] == 100 && l[P.Softness] > 0, l.Name + " has smooth edges and soft shadows");
            Check(l[P.RoadEdges] == 1 && l[P.RoadEdgeStrength] == 100, l.Name + " hides black edges under roads");
            Check(l[P.Reflections] == 100 && l[P.ReflectionLight] == 100, l.Name + " mirrors the real sky");
            Check(l[P.RealWater] == 100 && l[P.WaterMirror] == 100 && l[P.Waves] == 100 && l[P.Foam] == 100, l.Name + " has real water, and its waves need no painting");
            // Our own ground has the right brightness already. Painting it once more takes 277 MB on the graphics card.
            Check(Array.TrueForAll(Lights, delegate(P p) { return l[p] == 0; }), l.Name + " leaves the brightness of the ground alone");
            Check(Array.TrueForAll(Sprites, delegate(P p) { return l[p] == 0 && Params.Get(p).Game == 1; }), l.Name + " has no sprites on the ground");
            Check(Array.TrueForAll(Params.All, delegate(Param p) { return Math.Abs(p.Snap(l[p.Id]) - l[p.Id]) < 1e-3f; }), l.Name + " has values its sliders can show");
        }

        Check(Shade.FromGround(0, 1) == 0 && Shade.FromGround(1, -0.5f) == 0 && Shade.FromGround(1, 0.2f) < Shade.FromGround(1, 0.9f), "sunny ground lights walls, more under a high sun, and not at night");
        Check(Shade.Bright(2.5f, 0) == 2.5f && Shade.Bright(1.5f, 1) == 1.5f && Shade.Bright(2.5f, 1) < 2.25f && Shade.Bright(3, 1) > Shade.Bright(2.5f, 1) && Shade.Bright(2.5f, 0.5f) > Shade.Bright(2.5f, 1), "light in the shade counts less under clouds, but still does something");
        Check(Shade.Bright(5, 1) < 2.5f && Shade.Bright(4, 0) == 4 && Shade.Bright(0.5f, 1) == 0.5f, "even the brightest shade leaves a rainy day darker than a sunny one");
        Check(Shade.Hours(1, 0) == 1 && Shade.Hours(0, 0) == 0 && Shade.Hours(1, 1) < 1 && Shade.Hours(1, 1) > 0.5f && Shade.Hours(0.5f, 0.5f) < Shade.Hours(1, 0.5f), "shade is brightest by day, less in the evening, and the map's own at night");
        Check(Shade.FromMoon(1) == 0 && Shade.FromMoon(0.25f) == 0 && Shade.FromMoon(4) > 0.15f && Shade.FromMoon(5) < 0.5f, "moonlight reaches the sides away from the moon only when more light in the shade is asked for");
        Check(Shade.Red(0, 0.1f, 0.3f, 0.6f, 0.9f) == 0.1f && Shade.Red(1, 0.3f, 0.3f, 0.6f, 0.9f) == 0.3f && Shade.Red(1, 0.1f, 0.3f, 0, 0) == 0.1f, "without light from the ground, at sunset and in the dark walls keep their red");
        Check(Math.Abs(Shade.Red(0.5f, 0.1f, 0.3f, 0.6f, 0.9f) - 0.2f) < 1e-5f && Math.Abs(Shade.Red(1, 0.1f, 0.3f, 0.6f, 0.9f) - 0.2f) < 1e-5f, "walls get the color of the sky above them");

        Check(Air.Amount(0, 0, 0) == Air.Game && Air.Onset(Air.Game) == 1 && Air.Overcast(1, 0, 0) == 0 && Air.Overcast(0, 1, 1) == 0, "neutral air is the game's own");
        Check(Air.Amount(-1, 0, 0) == 0 && Air.Overcast(1, 1, 0) == 1, "air can be all clear and rain can hide the sun");
        bool thicker = true;
        for (float h = -1; h < 1; h += 0.05f)
            foreach (float wet in new float[] { 0, 0.5f, 1 })
                thicker &= Air.Amount(h + 0.05f, 0, wet) > Air.Amount(h, 0, wet) && Air.Amount(h + 0.05f, 0.5f, 0) > Air.Amount(h, 0.5f, 0) && Air.Amount(h, 0.05f, 0) > Air.Amount(h, 0, 0) && Air.Amount(h, 1, 0) > Air.Amount(h, 0, wet) && Air.Onset(Air.Amount(h, 1, 0)) > 0.25f;
        Check(thicker, "haze grows along the whole slider, in fog too, and full fog is always thicker");
        bool even = true;
        for (int i = 1; i < 20; i++) even &= Math.Abs(HiddenByFog((i + 1) * 0.05f) - HiddenByFog(i * 0.05f) - 0.046f) < 0.003f;
        Check(even && HiddenByFog(0.05f) < 0.1f && HiddenByFog(1) > 0.96f, "the slider for fog goes from a light mist to thick fog in even steps");
        Check(Math.Abs(HiddenByFog(0.7f) - (1 - Math.Exp(-5 * Math.Pow(2, -0.55) / 3))) < 0.02, "with Recommended fog is as thick as before until its slider is moved");
        Check(Air.Veil(0) == 0 && Air.Veil(1) == 1 && Air.Overcast(1, 0, Air.Veil(0.1f)) < 0.2f && Air.Overcast(1, 0, Air.Veil(0.4f)) > 0.5f, "the sun shines through a light mist, and with more fog the sky is grey");
        Check(Air.Overcast(1, 0.3f, 0) < Air.Overcast(1, 0.6f, 0) && Air.Overcast(1, 0, 0.5f) < Air.Overcast(1, 0, 1) && Air.Overcast(0.5f, 1, 1) == 0.5f, "more rain or fog gives greyer skies");

        Check(Air.OverSmoke(Air.Game, 0.5f, 0.5f) == 0 && Air.OverSmoke(0, 0.5f, 0.5f) == 0 && Air.OverSmoke(Air.Game, 1, 0.5f) == 0 && Air.OverSmoke(3, 0, 0) == 0, "smoke keeps its color in the game's own haze and in clear air");
        Check(Air.OverSmoke(Air.Game, 0, 0.5f) > 0.999f && Air.OverSmoke(Air.Amount(0, 1, 0), 0.5f, 0.5f) > 0.8f, "no smoke and thick fog leave the haze in its own color");
        bool hidden = true;
        for (float air = Air.Game; air < 10; air += 0.1f) hidden &= Air.OverSmoke(air + 0.1f, 0.5f, 0.5f) > Air.OverSmoke(air, 0.5f, 0.5f) && Air.OverSmoke(air + 0.1f, 1, 0.5f) < Air.OverSmoke(air + 0.1f, 0.5f, 0.5f) && Air.OverSmoke(air, 0.5f, 0.5f) < 1;
        Check(hidden, "more haze hides more smoke, and more smoke shows through more haze");
        Check(Math.Abs(Air.Top(800, 0) - 800) < 0.1f && Air.Top(800, 0.5f) > 800 && Air.Top(800, 0.5f) < 2000 && Air.Top(800, 1) > 9e5f, "haze keeps its height without fog, and full fog covers the whole sky");
        Check(Air.OnPlumes(Air.Game) == 0 && Air.OnPlumes(0) == 0 && Shade.ThroughClouds(-0.3f) == 0, "smoke from chimneys stays the game's own in its own haze, in clear air and at night");
        Check(Air.OnPlumes(Air.Amount(0, 0.7f, 0)) > Air.OnPlumes(Air.Amount(0, 0, 1)) && Air.OnPlumes(Air.Amount(0, 0, 1)) > 0 && Shade.ThroughClouds(0.3f) < Shade.ThroughClouds(0.9f) && Shade.ThroughClouds(1) < 0.2f, "fog hides smoke from chimneys more than rain does, and clouds never add light");

        GuardChecks();
        TileChecks();
        WaterChecks();
        LutChecks(Path.Combine(args[0], "LUTs"));
        GroundChecks(Path.Combine(args[0], "Ground"));
        SoilChecks();

        string dir = Path.Combine(Path.GetTempPath(), "cs1v-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            string path = Path.Combine(dir, "s.xml");
            Action<string> quiet = delegate { };
            Settings d = Settings.Load(path, quiet);
            Check(d.Look == Looks.Default && d[P.Contrast] == Looks.Get(d.Look)[P.Contrast], "missing file gives defaults");
            d[P.Warmth] = 71; d.OwnTime = true; d[P.Time] = 6 + 5 / 60f; d.Quality = "Light"; d.Weather = "Fog"; d[P.Clouds] = 20; d.SmoothFps = 45; d.Lut = "Some.table";
            d.SaveLook(2); d[P.Tint] = 9;
            d.Save(path); d.Save(path);
            Settings back = Settings.Load(path, quiet);
            Check(back.Look == "My preset 3" && back.Normal(P.Tint) == 0 && back.Normal(P.Warmth) == 71 && !back.HasLook(0), "own looks are saved in the file");
            back.MyLooks = d.MyLooks;
            Check(back.SameChoices(d), "save and load keep every choice");
            File.Move(path, path + ".new");
            back = Settings.Load(path, quiet);
            back.MyLooks = d.MyLooks;
            Check(back.SameChoices(d), "an interrupted save is recovered");
            File.WriteAllText(path, "<Settings><Sliders><Entry Name='Warmth' Value='9999'/><Entry Name='Haze' Value='NaN'/><Entry Name='Gone' Value='1'/></Sliders><Look>Gone</Look><Quality>x</Quality><Weather>x</Weather><SmoothFps>7</SmoothFps></Settings>");
            Settings r = Settings.Load(path, quiet);
            Check(r[P.Warmth] == 100 && r[P.Haze] == 0 && r.Look == Looks.Default && r.Quality == "High" && r.Weather == "Game" && r.SmoothFps == 30 && !r.HasLook(0), "bad values are repaired");
            d.Quality = "Balanced"; d.Save(path);
            Check(Settings.Load(path, quiet).Quality == "Balanced", "Balanced survives a restart");
            d.Weather = "Rain"; d[P.Rain] = 85; d.Save(path);
            r = Settings.Load(path, quiet);
            Check(r.Weather == "Rain" && r[P.Rain] == 85, "rain is remembered");
            d.Weather = "Fog"; d[P.Fog] = 30; d.Save(path);
            r = Settings.Load(path, quiet);
            Check(r.Weather == "Fog" && r[P.Fog] == 30 && Settings.Defaults()[P.Fog] == 70, "fog is remembered");
            File.WriteAllText(path, "<Settings><Look>Golden</Look><Sliders><Entry Name='Haze' Value='-40'/><Entry Name='SkyBlue' Value='81'/></Sliders></Settings>");
            r = Settings.Load(path, quiet);
            Check(r[P.Haze] == -40 && r[P.PaleSky] == 81 && r[P.BlueSky] == Looks.Get("Golden")[P.BlueSky] && r[P.ShadowRange] == 100, "a file without some sliders keeps its values and gets the look's for the others");
            Check(Array.TrueForAll(Sprites, delegate(P p) { return r[p] == 0 && r.IsNormal(p); }), "a file from before the sprites could be hidden hides them");
            File.WriteAllText(path, "<Settings><Version>4</Version><Look>Recommended</Look><Lut>" + Looks.All[0].Lut + "</Lut><Sliders><Entry Name='RoadEdges' Value='0'/><Entry Name='RoadEdgeStrength' Value='100'/></Sliders><Own></Own></Settings>");
            r = Settings.Load(path, quiet);
            Check(r[P.RoadEdges] == 1 && r[P.RoadEdgeStrength] == 100 && !r.LookAdjusted, "an older file gets road edges on with Recommended");

            // Pretends that Haze had another value in the preset when the file was written.
            Settings left = Settings.Defaults();
            left.Save(path);
            string now = "Name=\"Haze\" Value=\"" + left[P.Haze].ToString(System.Globalization.CultureInfo.InvariantCulture) + "\"", file = File.ReadAllText(path);
            File.WriteAllText(path, file.Replace(now, "Name=\"Haze\" Value=\"-7\""));
            r = Settings.Load(path, quiet);
            Check(file.Contains(now) && r[P.Haze] == left[P.Haze] && !r.LookAdjusted, "a preset used as it came follows the mod to its new values");
            left[P.Tint] = 9; left.Save(path);
            File.WriteAllText(path, File.ReadAllText(path).Replace(now, "Name=\"Haze\" Value=\"-7\""));
            r = Settings.Load(path, quiet);
            Check(r[P.Haze] == left[P.Haze] && r[P.Tint] == 9 && r.LookAdjusted, "in an adjusted preset only what the player moved stays");
            r.Save(path);
            r = Settings.Load(path, quiet);
            Check(r[P.Haze] == left[P.Haze] && r[P.Tint] == 9, "and after the next start");
            Settings table = left.Clone();
            table.Look = "Golden"; Looks.Get("Golden").CopyTo(table);
            table.ChooseLut("Some.table"); table.Save(path);
            r = Settings.Load(path, quiet);
            Check(r.Lut == "Some.table" && r[P.ColorTable] == 100 && r.Normal(P.ColorTable) != 100, "a LUT the player has chosen stays in full strength");
            table = Settings.Defaults(); table.Save(path);
            File.WriteAllText(path, File.ReadAllText(path).Replace("<Lut>" + table.Lut, "<Lut>Another.table"));
            r = Settings.Load(path, quiet);
            Check(r.Lut == table.Lut && !r.LookAdjusted, "the preset's own LUT follows the mod too");
            left.SaveLook(0); left.Save(path);
            r = Settings.Load(path, quiet);
            Check(r.Look == "My preset 1" && r[P.Tint] == 9 && !r.LookAdjusted, "an own preset stays as it was saved");
            r[P.HaySprites] = 1;
            Check(r.LookAdjusted, "sprites are part of a preset");
            r.SaveLook(0); r.Save(path);
            r = Settings.Load(path, quiet);
            Check(r[P.HaySprites] == 1 && r[P.GrassSprites] == 0 && !r.LookAdjusted, "an own preset can show them");
            File.WriteAllText(path, System.Text.RegularExpressions.Regex.Replace(File.ReadAllText(path), "<Entry Name=.\\w+Sprites. [^>]*>", ""));
            r = Settings.Load(path, quiet);
            r.UseLook(0);
            Check(r[P.Tint] == 9 && Array.TrueForAll(Sprites, delegate(P p) { return r[p] == 0; }), "an own preset from before hides them");

            // Until version 4 pollution haze was not part of a preset.
            const string third = "<Settings><Version>3</Version><Look>Recommended</Look><Lut>{0}</Lut><Sliders><Entry Name='Haze' Value='-7'/><Entry Name='Smog' Value='{1}'/></Sliders><Adjusted>{2}</Adjusted></Settings>";
            Look first = Looks.All[0];
            File.WriteAllText(path, string.Format(third, first.Lut, 0, "false"));
            r = Settings.Load(path, quiet);
            Check(r[P.Smog] == 0 && r[P.Haze] == first[P.Haze] && r.LookAdjusted, "pollution haze the player has turned off stays off after an update");
            r.Save(path);
            r = Settings.Load(path, quiet);
            Check(r[P.Smog] == 0 && r[P.Haze] == first[P.Haze], "and after the next start");
            File.WriteAllText(path, string.Format(third, first.Lut, 100, "false"));
            Check(!Settings.Load(path, quiet).LookAdjusted, "pollution haze nobody has moved comes from the preset");
            File.WriteAllText(path, string.Format(third, first.Lut, 100, "true"));
            r = Settings.Load(path, quiet);
            Check(r[P.Smog] == first[P.Smog] && r[P.Haze] == -7, "also in a preset that was adjusted");

            // Until version 3 the presets were others and had no LUT.
            const string before = "<Settings><Version>2</Version><Look>{0}</Look><Sliders><Entry Name='Haze' Value='12'/><Entry Name='Clouds' Value='35'/></Sliders><Lut>Some.table</Lut><MyLooks>{1}</MyLooks></Settings>";
            const string full = "<SavedLook><Sliders><Entry Name='Haze' Value='-7'/></Sliders><Lut /></SavedLook>", empty = "<SavedLook><Lut /></SavedLook>";
            File.WriteAllText(path, string.Format(before, "Soft haze", full + empty + empty));
            r = Settings.Load(path, quiet);
            Check(r.Look == Looks.Default && !r.LookAdjusted && r.HasLook(1) && !r.HasLook(2), "an update starts with the recommended preset");
            r.Save(path);
            r = Settings.Load(path, quiet);
            Check(r.Look == Looks.Default && !r.HasLook(2), "an update happens only once");
            r.UseLook(1);
            Check(r[P.Haze] == 12 && r[P.Clouds] == 35 && r.Lut == "Some.table", "and keeps the picture from before as an own preset");
            File.WriteAllText(path, string.Format(before, "Soft haze", full + full + full));
            r = Settings.Load(path, quiet);
            Check(r.Look == "Soft haze" && r[P.Haze] == 12 && r.Lut == "Some.table" && r.Normal(P.Haze) != 12, "with no free place it stays in use");
            File.WriteAllText(path, string.Format(before, "My look 2", empty + full + empty));
            r = Settings.Load(path, quiet);
            Check(r.Look == "My preset 2" && r.Normal(P.Haze) == -7 && r[P.Haze] == 12 && !r.HasLook(0), "an own look stays in use under its new name");
            Check(r[P.Edges] == 0 && r[P.Softness] == 0 && r[P.Smog] == 100, "an own look from before a slider was made keeps the game's own there");
            Settings ground = Settings.Defaults();
            Check(ground.From(Part.Grass) == Parts.Automatic && ground.Ground.Length == 0, "the ground follows the map until the player chooses");
            ground.Take(Part.Grass, "123/Some theme.crp"); ground.Take(Part.Water, Parts.Map); ground.Save(path);
            r = Settings.Load(path, quiet);
            Check(r.From(Part.Grass) == "123/Some theme.crp" && r.From(Part.Water) == Parts.Map && r.From(Part.Rock) == Parts.Automatic, "remembers where each part of the ground comes from");
            Settings other = r.Clone();
            other.Take(Part.Grass, Parts.Natural);
            Check(r.From(Part.Grass) == "123/Some theme.crp" && !other.SameChoices(r) && !other.LookAdjusted, "another ground can be undone and does not change the preset");
            Looks.Get("Golden").CopyTo(other);
            Check(other.From(Part.Grass) == Parts.Natural, "a preset leaves the ground alone");
            other.ResetChoices();
            Check(other.From(Part.Grass) == Parts.Automatic && r.From(Part.Grass) != Parts.Automatic, "starting over does not");
            File.WriteAllText(path, "<Settings><Ground><GroundChoice Part='Lava' From='map'/><GroundChoice Part='Rock'/><GroundChoice From='map'/></Ground></Settings>");
            r = Settings.Load(path, quiet);
            Check(Array.TrueForAll(Parts.All, delegate(Part x) { return r.From(x) == Parts.Automatic; }), "unknown or empty parts in the file do no harm");
            ground.City = "Aalborg";
            Check(ground.From(Part.Grass) == Parts.Automatic, "a new city starts with its own ground");
            ground.Take(Part.Grass, Parts.Natural); ground.Save(path);
            r = Settings.Load(path, quiet);
            Check(r.From(Part.Grass) == "123/Some theme.crp", "and changes nothing in the others");
            r.City = "Aalborg";
            r.Take(Part.Grass, Parts.Automatic);
            Check(r.From(Part.Grass) == Parts.Automatic && r.Ground.Length == 2 && r.Ground[0].From == "123/Some theme.crp", "going back in one city leaves the others alone");
            ThemeChecks(Path.Combine(dir, "themes"));
            MixChecks(Path.Combine(dir, "mixes"));
            OwnMixChecks(path, quiet);
            WatchChecks(Path.Combine(dir, "watch"));
            SkyChecks(Path.Combine(dir, "skies"));
            Settings sky = Settings.Defaults();
            Check(sky.Sky == "" && sky.NightSky == "" && sky[P.SkyShare] == 100 && sky[P.Daylight] == 1 && sky[P.FollowSun] == 1 && sky[P.MovingClouds] == 0, "without a choice the game's own sky shows");
            sky.Sky = "111/b day"; sky.NightSky = "Living"; sky[P.SkyTurn] = -35; sky.Save(path);
            r = Settings.Load(path, quiet);
            Check(r.Sky == "111/b day" && r.NightSky == "Living" && r[P.SkyTurn] == -35, "remembers the sky for day and night");
            Check(!r.LookAdjusted && !r.SameChoices(Settings.Defaults()), "another sky does not change the preset, and can be undone");
            Looks.Get("Golden").CopyTo(r);
            Check(r.Sky == "111/b day" && r[P.SkyTurn] == -35, "a preset leaves the sky alone");
            r.SaveLook(0);
            r.Reset(P.SkyTurn);
            Check(r[P.SkyTurn] == 0, "a slider for the sky goes back to its own start");
            r.ResetChoices();
            Check(r.Sky == "" && r.NightSky == "", "starting over brings the living sky back");
            File.WriteAllText(path, "<Settings><Sky/><NightSky></NightSky></Settings>");
            r = Settings.Load(path, quiet);
            Check(r.Sky == "" && r.NightSky == "", "empty names of skies in the file do no harm");
            File.WriteAllText(path, "<Settings><Warm");
            Check(Settings.Load(path, quiet)[P.Warmth] == Settings.Defaults()[P.Warmth] && File.Exists(path + ".bad"), "damaged file is kept and defaults used");
            File.WriteAllText(path, "<Settings><Version>4</Version><Look>Recommended</Look></Settings>");
            r = Settings.Load(path, quiet);
            Check(r.LodTrees == 0 && r.LodBuildings == 100 && r.GlassBuildings == 1000 && r.GlassBuildingLod == 25 && r.Version == Settings.CurrentVersion, "an older file gets the new distances for level of detail");
            File.WriteAllText(path, "<Settings><Version>5</Version><LodTrees>2500</LodTrees><LodPeople>5075</LodPeople><MinBuildings>4000</MinBuildings><MinRoads>-5</MinRoads><MinVehicles>9000</MinVehicles></Settings>");
            r = Settings.Load(path, quiet);
            Check(r.LodTrees == 2500 && r.LodPeople == Settings.MostPeople && r.MinBuildings == Settings.MostSquares && r.MinRoads == 0 && r.MinVehicles == Settings.MostVehicles, "a distance stops where it stops making a difference");
            Settings copy = r.Clone();
            Check(copy.SameLod(r), "a copy has the same distances");
            r.LodTrees = 100;
            Check(!copy.SameLod(r) && copy.LodTrees == 2500, "and keeps them when the player moves a slider");
        }
        finally { Directory.Delete(dir, true); }

        System.Diagnostics.Stopwatch clock = System.Diagnostics.Stopwatch.StartNew();
        for (int i = 0; i < 20; i++) Build(warm, identity, N);
        Console.WriteLine("Color table: " + clock.ElapsedMilliseconds / 20f + " ms each");
        Console.WriteLine(_passed + " passed, " + _failed + " failed");
        return _failed;
    }
}
