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
    /// <summary>
    /// Checks that src/Visuals/Skies.cs reads pictures of skies in every layout the right way round, that the sky behind the city and the one in
    /// water and windows are the same, and that nothing is left when it is removed. With real packs on this PC it also measures how long they take
    /// and saves views of each toward the sun and away from it, at noon, in the evening and at night.
    /// </summary>
    public static class SkyTest
    {
        private const string Workshop = @"C:\Program Files (x86)\Steam\steamapps\workshop\content\255710";

        // The game's own sky on the screen, without its haze.
        private const string GameSky = @"Shader ""Hidden/GameSky""
{
    SubShader
    {
        Tags { ""Queue""=""Background"" ""RenderType""=""Background"" ""PreviewType""=""Skybox"" }
        Cull Off ZWrite Off
        Pass
        {
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #include ""UnityCG.cginc""
            #include ""Air.cginc""
            struct Out { float4 pos : SV_POSITION; float3 way : TEXCOORD0; };
            Out vert(float4 at : POSITION) { Out o; o.pos = UnityObjectToClipPos(at); o.way = at.xyz; return o; }
            float4 frag(Out i) : SV_Target { float3 d = normalize(i.way); return float4(d.y >= 0 ? Air(d, d.y + 0.06, 1) : Haze(d), 1); }
            ENDCG
        }
    }
}";

        private static ColorSpace _before;
        private static string _report = "", _said = "";
        private static int _failed;
        private static IEnumerator<bool> _steps;
        private static System.Diagnostics.Stopwatch _gap;
        private static float _longest;

        private static Skies _it;
        private static Camera _camera;
        private static RenderTexture _seen;
        private static Material _clouds;
        private static ReflectionTest.Hour[] _hours;

        public static void Run()
        {
            // As the game does. The other tests expect what was there before.
            _before = PlayerSettings.colorSpace;
            PlayerSettings.colorSpace = ColorSpace.Linear;
            _steps = Test().GetEnumerator();
            EditorApplication.update += Tick;
        }

        /// <summary>Unity reads files only while the editor goes on, so the test goes one step with it each time.</summary>
        private static void Tick()
        {
            if (_gap != null) _longest = Mathf.Max(_longest, (float)_gap.Elapsed.TotalMilliseconds);
            _gap = System.Diagnostics.Stopwatch.StartNew();
            try { if (_steps.MoveNext()) return; }
            catch (Exception e) { _report += "EXCEPTION " + e; _failed++; }
            EditorApplication.update -= Tick;
            PlayerSettings.colorSpace = _before;
            File.WriteAllText("test.txt", _report);
            EditorApplication.Exit(_failed == 0 ? 0 : 4);
        }

        private static void Result(bool ok, string what) { if (!ok) _failed++; _report += (ok ? "ok      " : "FAILED  ") + what + "\n"; }

        private static IEnumerable<bool> Test()
        {
            File.WriteAllText("Assets/GameSky.shader", GameSky);
            Shader numbers = ReflectionTest.Prepare();
            _clouds = ReflectionTest.MakeClouds(numbers);
            _hours = ReflectionTest.Hours();
            AssetBundle bundle = AssetBundle.LoadFromFile("Bundle/cs1_visuals");
            Shader mirror = null, sky = null;
            foreach (Shader s in bundle.LoadAllAssets<Shader>()) { if (s.name.EndsWith("/Mirror")) mirror = s; if (s.name.EndsWith("/Sky")) sky = s; }
            bundle.Unload(false);
            Result(mirror != null && sky != null, "both shaders are in the file");
            if (sky == null) yield break;
            Directory.CreateDirectory("Pictures");
            _report += SystemInfo.graphicsDeviceName + "\n";
            Result(QualitySettings.activeColorSpace == ColorSpace.Linear, "calculates with plain light like the game");

            if (Directory.Exists("Skies")) Directory.Delete("Skies", true);
            string root = Path.GetFullPath("Skies"), mods = Path.Combine(root, "mods"), own = Path.Combine(root, "own"), pack = Path.Combine(mods, "111");
            Directory.CreateDirectory(pack); Directory.CreateDirectory(Path.Combine(own, "Clouds"));
            WriteSkies(pack, own);
            Result(Skies.Create(null, new string[0], own, Say) == null, "a missing shader is no problem");
            _it = Skies.Create(sky, new string[] { mods, Workshop }, own, Say);
            Result(_it != null, "runs on this graphics card");
            _camera = new GameObject("Camera").AddComponent<Camera>();
            _camera.fieldOfView = 60f; _camera.nearClipPlane = 1f; _camera.farClipPlane = 16000f; _camera.allowHDR = true;
            _camera.transform.position = new Vector3(3000f, 200f, -5000f);
            _seen = new RenderTexture(960, 540, 24, RenderTextureFormat.ARGBFloat, RenderTextureReadWrite.Linear);
            _camera.targetTexture = _seen;
            RenderSettings.skybox = new Material(Shader.Find("Hidden/GameSky"));

            // Nothing is chosen.
            Choose("", "", Plain(), 1024);
            _it.EveryFrame(1f);
            Draw(_hours[0]);
            Result(_it.Covered == 0f && _it.HidesStars == 0f && _it.Dims == 0f && Buffers() == 0 && !_it.Busy, "does nothing before a picture is chosen");
            Color[] game = Shot(0f, 20f);

            // Each layout, by the direction that its colors tell.
            foreach (string key in new string[] { "111/cross", "111/sides", "Mine/\u00c6ble #1 100% (bl\u00e5) + & = night", "Mine/above" })
            {
                foreach (int limit in new int[] { 1024, 256 })
                {
                    Choose(key, "", Plain(), limit);
                    foreach (bool wait in Wait(1f)) yield return true;
                    RenderTexture cube = Cube();
                    float off = cube == null ? 9f : Off(ReflectionTest.Read(cube, 0f));
                    Result(_it.Problem(false) == null && off < 0.03f, key + " at " + (cube == null ? 0 : cube.width) + " pixels: every direction has its color, at most " + off.ToString("0.000") + " away " + _it.Problem(false));
                    if (cube == null) continue;
                    off = Off(ReflectionTest.Read(cube, 3f));
                    Result(off < 0.12f && cube.width <= limit, "    and a smaller copy too, at most " + off.ToString("0.000") + " away");
                }
            }

            // What is seen and what is mirrored.
            Choose("111/sun", "", Plain(), 1024);
            foreach (bool wait in Wait(1f)) yield return true;
            SkyMeasure like = _it.Measured(false);
            Result(like != null && Mathf.Abs(like.Brightest - 2f) < 0.05f && like.Cover < 0.1f, "finds the sun at " + (like == null ? 0f : like.Brightest).ToString("0.00") + " and not many clouds");
            Reflections mirrored = Reflections.Create(mirror);
            mirrored.Show(1f, 1f, 0f, 1f);
            foreach (string key in new string[] { "", "111/sun", "Mine/Clouds/half", "111/cross" })
            {
                Choose(key, "", Following(0.4f), 1024);
                foreach (bool wait in Wait(1f)) yield return true;
                foreach (ReflectionTest.Hour h in _hours)
                {
                    if (h.Snow || h.Name == "rain") continue;
                    ReflectionTest.Hour clear = h;
                    // No clouds of the game, and no haze over the sky, because the test draws neither on the screen.
                    clear.Cover = 0f; clear.Top = 1f;
                    float day = h.Night > 0.5f ? 0f : 1f;
                    _it.EveryFrame(day);
                    Reflections.Scene scene = Draw(clear);
                    scene.Pictures = _it;
                    mirrored.BeforeDrawing(scene);
                    float most = 0f;
                    Color[] all = ReflectionTest.Read(mirrored.Picture, 0f);
                    for (float turn = 0f; turn < 360f; turn += 60f) most = Mathf.Max(most, Apart(Shot(turn, 25f), all));
                    Result(most < 0.03f && (_it.Covered > 0.99f || key.Length == 0), (key.Length == 0 ? "the game's own sky" : key) + ", " + h.Name + ": the same sky is seen and mirrored, at most " + most.ToString("0.0000") + " away");
                }
            }

            // The sun of the picture is where the sun is, also after the picture was turned by hand and at another hour.
            Choose("111/sun", "", Following(0f), 1024);
            foreach (bool wait in Wait(1f)) yield return true;
            foreach (float turn in new float[] { 0.3f, 2.5f, -1.7f })
            {
                ReflectionTest.Hour h = _hours[0];
                h.ToSun = new Vector3(Mathf.Sin(turn) * 0.6f, 0.8f, Mathf.Cos(turn) * 0.6f);
                Draw(h);
                float found = Brightest(Shot(turn * Mathf.Rad2Deg, 25f));
                Result(Mathf.Abs(found) < 0.06f, "the sun in the picture follows the sun at " + turn.ToString("0.0") + ", " + found.ToString("0.000") + " away");
            }
            Choose("111/sun", "", Plain(), 1024);
            Draw(_hours[0]);
            float still = Brightest(Shot(2f * Mathf.Rad2Deg, 25f));
            Result(Mathf.Abs(still) < 0.06f, "without that it stays where the file has it, " + still.ToString("0.000") + " away");

            // A photo of a low sun is dark on the other side. The middle of the day has to be bright there too, and the evening may stay as it is.
            float[] games = Own();
            Choose("Mine/low sun", "", Following(0f), 1024);
            foreach (bool wait in Wait(1f)) yield return true;
            float[] toward = new float[2], away = new float[2];
            for (int i = 0; i < 2; i++) { Draw(_hours[i]); toward[i] = Light(_hours[i], 0f); away[i] = Light(_hours[i], 180f); }
            Result(away[0] > games[0] && away[0] < 3f * games[0], "at noon its dark side is " + (away[0] / games[0]).ToString("0.00") + " times as bright as the game's own sky there");
            Result(toward[0] > 1.5f * away[0], "    and the side of the sun still " + (toward[0] / away[0]).ToString("0.0") + " times as bright as that");
            Result(toward[1] / away[1] > 1.2f * toward[0] / away[0], "    in the evening " + (toward[1] / away[1]).ToString("0.0") + " times");
            // Its golden side turns white while the sun is high, unless the player wants to keep it.
            float[] gold = new float[2];
            for (int i = 0; i < 2; i++) { Draw(_hours[i]); gold[i] = Gold(_hours[i]); }
            Skies.Look kept = Following(0f);
            kept.Daylight = false;
            Choose("Mine/low sun", "", kept, 1024);
            float golden = Gold(_hours[0]);
            Result(Mathf.Abs(gold[0]) < 0.2f && gold[1] > 0.35f && golden > 0.35f, "    its color there is " + gold[0].ToString("0.00") + " at noon and " + gold[1].ToString("0.00") + " in the evening, and " + golden.ToString("0.00") + " at noon when it is to stay");
            Result(_it.Told[4].x == 0f && _it.Told[4].z > 0f, "    also then its dark side is lit");
            Choose("Mine/low sun", "", Following(0f), 1024);
            Result(_it.Told[4].x > 0f && _it.Told[4].z > 0f, "    by day it is lit");
            _it.EveryFrame(0f); Draw(_hours[2]);
            Result(_it.Told[4].x == 0f && _it.Told[4].z == 0f, "    at night it is not");

            // How much of it shows.
            Skies.Look half = Plain();
            half.Share = 0.5f;
            Choose("111/sun", "", Plain(), 1024); _it.EveryFrame(1f); Draw(_hours[0]);
            Color[] whole = Shot(0f, 20f);
            Choose("111/sun", "", half, 1024); _it.EveryFrame(1f); Draw(_hours[0]);
            Color[] some = Shot(0f, 20f);
            float middle = 0f;
            for (int i = 0; i < some.Length; i += 97) middle = Mathf.Max(middle, Mathf.Abs(some[i].g - 0.5f * (whole[i].g + game[i].g)));
            Result(middle < 0.01f && _it.Covered == 0.5f, "half of it lies in the middle between both, at most " + middle.ToString("0.0000") + " away");
            half.Share = 0f;
            Choose("111/sun", "", half, 1024); _it.EveryFrame(1f); Draw(_hours[0]);
            Result(Buffers() == 0 && _it.Told[0].w > 0.99f && Same(Shot(0f, 20f), game), "at 0 the game's sky is seen, and the picture is only mirrored");
            Choose("111/sun", "", Plain(), 1024); _it.EveryFrame(1f); Draw(_hours[0]);
            Result(Buffers() == 1, "comes back at once");
            for (int i = 0; i < 5; i++) Draw(_hours[0]);
            Result(Buffers() == 1, "is drawn once in a frame");
            _it.BeforeDrawing(_camera, At(_hours[0]), false);
            Result(Buffers() == 0, "is hidden behind information views");
            Skies.Look hidden = Plain();
            hidden.Hidden = true;
            Choose("111/sun", "", hidden, 1024); _it.EveryFrame(1f); Draw(_hours[0]);
            Result(Buffers() == 0 && _it.Covered == 0f && _it.Told[0].w == 0f && Shader.GetGlobalVector("_CS1VDayPlace").w == 0f && Same(Shot(0f, 20f), game), "is gone while the player compares");

            // Day and night.
            Choose("111/sun", "111/cross", Plain(), 1024);
            foreach (bool wait in Wait(1f)) yield return true;
            Result(_it.Told[0].w == 1f && _it.Told[Skies.Numbers].w == 0f, "by day only the picture for the day shows");
            _it.EveryFrame(0.25f); Draw(_hours[1]);
            Result(_it.Told[0].w == 1f && Mathf.Abs(_it.Told[Skies.Numbers].w - 0.75f) < 0.001f, "in the evening the one for the night fades in over it");
            _it.EveryFrame(0f); Draw(_hours[2]);
            Result(_it.Told[0].w == 0f && _it.Told[Skies.Numbers].w == 1f, "at night only that one is left");
            Choose("111/sun", Skies.Living, Plain(), 1024);
            _it.EveryFrame(1f);
            float byDay = _it.Covered;
            _it.EveryFrame(0.25f);
            float evening = _it.Covered;
            _it.EveryFrame(0f); Draw(_hours[2]);
            Result(byDay == 1f && evening == 0.25f && _it.Covered == 0f && Buffers() == 0 && !_it.Busy, "with the living sky at night the picture fades out in the evening");
            Choose("", "111/cross", Plain(), 1024);
            foreach (bool wait in Wait(0f)) yield return true;
            float atNight = _it.Covered;
            _it.EveryFrame(1f);
            Result(atNight == 1f && _it.Covered == 0f, "one for the night alone leaves the day to the game");
            Choose("111/sun", "111/sun", Plain(), 1024);
            foreach (bool wait in Wait(1f)) yield return true;
            Result(Cubes() == 1, "the same one for both is read once, " + Cubes() + " in memory");

            // Files that do not work. The last good picture must not stay, or it would be the wrong one.
            foreach (string[] bad in new string[][] { new string[] { "Mine/wrong", string.Format(Text.WrongSky, "Wrong") }, new string[] { "Mine/broken", string.Format(Text.BrokenSky, "Broken") }, new string[] { "Mine/gone", string.Format(Text.MissingSky, "Gone") }, new string[] { "999/x", string.Format(Text.MissingSky, "x") } })
            {
                Choose(bad[0], "", Plain(), 1024);
                foreach (bool wait in Wait(1f)) yield return true;
                Draw(_hours[0]);
                Result(_it.Problem(false) == bad[1] && _it.Covered == 0f && Cubes() == 0 && Buffers() == 0, bad[0] + ": \"" + _it.Problem(false) + "\"");
                Choose("111/sun", "", Plain(), 1024);
                foreach (bool wait in Wait(1f)) yield return true;
                Result(_it.Problem(false) == null && _it.Covered == 1f, "    and the next one works again");
            }
            // One after the other before the first is there, as when the player clicks through them.
            foreach (string key in new string[] { "111/cross", "111/sides", "Mine/above", "Mine/Clouds/half" }) { Choose(key, "", Plain(), 1024); _it.EveryFrame(1f); yield return true; }
            foreach (bool wait in Wait(1f)) yield return true;
            Result(Cubes() == 1 && _it.Told[1].x == 1f, "after many quick clicks only the last one is there");
            // Lost with the graphics card.
            Cube().Release();
            _it.EveryFrame(1f);
            foreach (bool wait in Wait(1f)) yield return true;
            Result(_it.Covered == 1f && Cubes() == 1 && Cube().IsCreated(), "reads it again when the graphics card lost it");
            // Back to the game's own sky. Each choice is drawn before the next frame begins, see Choose.
            Choose("", "", Plain(), 1024);
            _it.EveryFrame(1f); Draw(_hours[0]);
            Result(_it.Covered == 0f && Cubes() == 0 && Buffers() == 0 && _it.Told[0] == Vector4.zero && Same(Shot(0f, 20f), game), "back to the game's own sky by day");
            Choose("111/sun", "111/cross", Plain(), 1024);
            foreach (bool wait in Wait(0f)) yield return true;
            Choose("111/sun", Skies.Living, Plain(), 1024);
            _it.EveryFrame(0f); Draw(_hours[2]);
            Result(_it.Covered == 0f && Cubes() == 1 && Buffers() == 0 && _it.Told[Skies.Numbers] == Vector4.zero, "back to the living sky at night");
            Choose("111/sun", "111/cross", Plain(), 1024);
            foreach (bool wait in Wait(0f)) yield return true;
            Choose("", "", Plain(), 1024);
            Choose("111/sun", "", Plain(), 1024);
            _it.EveryFrame(1f); Draw(_hours[0]);
            Result(_it.Covered == 1f && !_it.Busy && Cubes() == 1, "taken back in the same frame, it was never away");

            if (Directory.Exists(Workshop)) foreach (bool wait in Real()) yield return true;

            Choose("111/sun", "111/cross", Plain(), 1024);
            _it.EveryFrame(1f);
            _it.Remove();
            Result(Buffers() == 0 && Cubes() == 0 && Shader.GetGlobalVector("_CS1VDayPlace") == Vector4.zero && Shader.GetGlobalVector("_CS1VNightPlace") == Vector4.zero && Same(Shot2(), game), "removed without a trace, also while it reads");
            mirrored.Remove();
            if (_said.Length > 0) _report += "said:\n" + _said;
        }

        /// <summary>Every picture in the packs on this PC, and how long they take.</summary>
        private static IEnumerable<bool> Real()
        {
            List<SkyFile> all = SkyFiles.Find(new string[] { Workshop }, null, Say);
            _report += all.Count + " pictures in packs on this PC\n";
            float slowest = 0f, frame = 0f;
            Choose("", "", Plain(), 1024);
            _it.EveryFrame(1f);
            float[] games = Own();
            foreach (SkyFile f in all)
            {
                System.Diagnostics.Stopwatch clock = System.Diagnostics.Stopwatch.StartNew();
                Choose(f.Key, "", Following(0f), 2048);
                _longest = 0f;
                foreach (bool wait in Wait(1f)) yield return true;
                float took = (float)clock.Elapsed.TotalMilliseconds;
                slowest = Mathf.Max(slowest, took); frame = Mathf.Max(frame, _longest);
                SkyMeasure m = _it.Measured(false);
                bool fine = _it.Problem(false) == null && m != null;
                Result(fine, f.Name + (f.Clouds ? ", clouds" : "") + (f.Night ? ", night" : "") + ": " + took.ToString("0") + " ms, longest frame " + _longest.ToString("0") + " ms" + (fine ? ", " + Cube().width + " pixels, mean " + m.Mean.ToString("0.000") + ", cover " + m.Cover.ToString("0.00") + ", even " + m.Even.ToString("0.00") + ", brightest at " + m.Brightest.ToString("0.0") : ", " + _it.Problem(false)));
                if (!fine) continue;
                if (!f.Clouds && !f.Night)
                {
                    float light = Light(_hours[0], 180f) / games[0];
                    // The game's own sky is a deep blue there, so one with clouds has to be a good deal brighter than that.
                    Result(light > 1.5f, "    away from the sun " + light.ToString("0.00") + " times as bright as the game's own sky");
                }
                Texture2D sheet = new Texture2D(5 * 480, 270, TextureFormat.RGB24, false);
                for (int i = 0; i < 5; i++)
                {
                    ReflectionTest.Hour h = _hours[i / 2];
                    _it.EveryFrame(h.Night > 0.5f ? 0f : 1f);
                    Draw(h);
                    Color[] p = Shot(Mathf.Atan2(h.Night > 0.5f ? h.ToMoon.x : h.ToSun.x, h.Night > 0.5f ? h.ToMoon.z : h.ToSun.z) * Mathf.Rad2Deg - 25f + i % 2 * 180f, 22f), small = new Color[480 * 270];
                    // The game's tone mapping at the end.
                    for (int k = 0; k < small.Length; k++)
                    {
                        Color c = p[k / 480 * 2 * 960 + k % 480 * 2];
                        float l = SkyMeasure.Bright(c.r, c.g, c.b) * (h.Night > 0.5f ? 4f : 1f), by = SkyMeasure.Closed(l) / Mathf.Max(l, 1e-5f) * (h.Night > 0.5f ? 4f : 1f);
                        small[k] = new Color(Mathf.LinearToGammaSpace(Mathf.Min(1f, c.r * by)), Mathf.LinearToGammaSpace(Mathf.Min(1f, c.g * by)), Mathf.LinearToGammaSpace(Mathf.Min(1f, c.b * by)));
                    }
                    sheet.SetPixels(i * 480, 0, 480, 270, small);
                }
                File.WriteAllBytes("Pictures/sky " + f.Key.Replace('/', ' ') + ".jpg", sheet.EncodeToJPG(88));
                UnityEngine.Object.DestroyImmediate(sheet);
            }
            Result(slowest < 4000f, "the slowest took " + slowest.ToString("0") + " ms, and the longest frame " + frame.ToString("0") + " ms");
        }

        /// <summary>How bright the game's own sky is away from the sun, at noon and in the evening. Call while no picture shows.</summary>
        private static float[] Own()
        {
            Skies.Look none = Plain();
            none.Share = 0f;
            float[] own = new float[2];
            for (int i = 0; i < 2; i++) { _it.Show("", "", none, 1024); Draw(_hours[i]); own[i] = Light(_hours[i], 180f); }
            return own;
        }

        /// <summary>How bright the sky is above the haze, so many degrees from the sun.</summary>
        private static float Light(ReflectionTest.Hour h, float turn)
        {
            Color[] p = Shot(Mathf.Atan2(h.ToSun.x, h.ToSun.z) * Mathf.Rad2Deg + turn, 32f);
            float sum = 0f;
            int count = 0;
            for (int i = 0; i < p.Length; i += 7)
            {
                if (Way(i).y < 0.25f) continue;
                sum += SkyMeasure.Bright(p[i].r, p[i].g, p[i].b);
                count++;
            }
            return sum / count;
        }

        /// <summary>How golden the sky is around the sun: 0 is white, 1 has no blue at all, and blue is less than 0.</summary>
        private static float Gold(ReflectionTest.Hour h)
        {
            Color[] p = Shot(Mathf.Atan2(h.ToSun.x, h.ToSun.z) * Mathf.Rad2Deg, 32f);
            float red = 0f, blue = 0f;
            for (int i = 0; i < p.Length; i += 7) if (Way(i).y > 0.25f) { red += p[i].r; blue += p[i].b; }
            return (red - blue) / Mathf.Max(red, blue);
        }

        private static void Say(string s) { _said += "    " + s.Split('\n')[0].Trim() + "\n"; }
        private static Skies.Look Plain() { return new Skies.Look { Share = 1f, Dims = 1f }; }
        private static Skies.Look Following(float turn) { return new Skies.Look { Share = 1f, Dims = 1f, FollowSun = true, Daylight = true, Turn = turn }; }
        private static Reflections.Scene Tell(ReflectionTest.Hour h) { return ReflectionTest.Tell(h, _clouds); }

        private static Reflections.Scene Draw(ReflectionTest.Hour h)
        {
            Reflections.Scene scene = Tell(h);
            _last = At(h);
            _it.BeforeDrawing(_camera, _last, true);
            return scene;
        }

        private static Skies.Moment At(ReflectionTest.Hour h)
        {
            Color noon = _hours[0].Sun, sun = h.Night > 0.5f ? new Color(3f, 1.2f, 0.4f) : h.Sun;
            return new Skies.Moment { Sun = sun / sun.maxColorComponent, Noon = noon / noon.maxColorComponent, Day = 1f - h.Night, Low = h.Night > 0.5f ? 1f : Mathf.Clamp01(1f - 3f * h.ToSun.normalized.y), Turn = Mathf.Atan2(h.ToSun.x, h.ToSun.z) };
        }

        /// <summary>In the game the player's choice comes after EveryFrame, so what was there a moment ago is drawn once more.</summary>
        private static void Choose(string day, string night, Skies.Look look, int limit)
        {
            _it.Show(day, night, look, limit);
            Draw(_hours[0]);
        }

        private static IEnumerable<bool> Wait(float day)
        {
            int left = 4000;
            do { _it.EveryFrame(day); Draw(_hours[0]); yield return true; } while (_it.Busy && --left > 0);
            _it.EveryFrame(day);
            Draw(_hours[0]);
            if (left == 0) Result(false, "took too long");
        }

        private static int Buffers() { return _camera.GetCommandBuffers(CameraEvent.AfterSkybox).Length; }
        private static List<RenderTexture> OurCubes() { return new List<RenderTexture>(Resources.FindObjectsOfTypeAll<RenderTexture>()).FindAll(delegate(RenderTexture t) { return t.name == "CS1_Visuals sky"; }); }
        private static int Cubes() { return OurCubes().Count; }
        private static RenderTexture Cube() { List<RenderTexture> all = OurCubes(); return all.Count == 0 ? null : all[0]; }

        private static Color[] Shot2() { Tell(_hours[0]); return Shot(0f, 20f); }

        /// <summary>What the camera sees in this direction, both in degrees.</summary>
        private static Color[] Shot(float turn, float up)
        {
            _camera.transform.rotation = Quaternion.Euler(-up, turn, 0f);
            // The rays are worked out for the way the camera looks.
            if (Buffers() > 0) _it.BeforeDrawing(_camera, _last, true);
            _camera.Render();
            RenderTexture.active = _seen;
            Texture2D t = new Texture2D(_seen.width, _seen.height, TextureFormat.RGBAFloat, false, true);
            t.ReadPixels(new Rect(0, 0, _seen.width, _seen.height), 0, 0);
            RenderTexture.active = null;
            Color[] p = t.GetPixels();
            UnityEngine.Object.DestroyImmediate(t);
            return p;
        }

        private static Skies.Moment _last;

        /// <summary>The direction of a pixel in what the camera saw last.</summary>
        private static Vector3 Way(int pixel)
        {
            float up = Mathf.Tan(_camera.fieldOfView * 0.5f * Mathf.Deg2Rad), x = (pixel % _seen.width + 0.5f) / _seen.width * 2f - 1f, y = (pixel / _seen.width + 0.5f) / _seen.height * 2f - 1f;
            Transform t = _camera.transform;
            return (t.forward + t.right * (x * up * _seen.width / _seen.height) + t.up * (y * up)).normalized;
        }

        /// <summary>How far what is seen is from what is mirrored. The few pixels at the edge of the sun do not count, because both are read at slightly different places.</summary>
        private static float Apart(Color[] seen, Color[] all)
        {
            const int wide = 1024, high = 512;
            List<float> apart = new List<float>();
            for (int i = 0; i < seen.Length; i += 61)
            {
                Vector3 d = Way(i);
                if (d.y < 0.02f) continue;
                int x = Mathf.Clamp((int)((Mathf.Atan2(d.x, d.z) / Mathf.PI * 0.5f + 0.5f) * wide), 0, wide - 1), y = Mathf.Clamp((int)((Mathf.Asin(d.y) / Mathf.PI + 0.5f) * high), 0, high - 1);
                Color a = seen[i], b = all[y * wide + x];
                // Next to the sun clouds are several times as bright as white paper, and there the same step to the side is a larger one in light.
                float off = Mathf.Max(Mathf.Abs(a.r - b.r), Mathf.Max(Mathf.Abs(a.g - b.g), Mathf.Abs(a.b - b.b))) / Mathf.Max(1f, 3f * b.maxColorComponent);
                apart.Add(off >= 0f ? off : 99f);
            }
            apart.Sort();
            return apart[apart.Count * 98 / 100];
        }

        /// <summary>How far the brightest place is to the right of where the camera looks, in radians.</summary>
        private static float Brightest(Color[] seen)
        {
            float most = 0f;
            foreach (Color c in seen) most = Mathf.Max(most, c.r);
            Vector3 sum = Vector3.zero;
            for (int i = 0; i < seen.Length; i++) if (seen[i].r > 0.6f * most) sum += Way(i);
            Vector3 f = _camera.transform.forward;
            return Mathf.DeltaAngle(Mathf.Atan2(f.x, f.z) * Mathf.Rad2Deg, Mathf.Atan2(sum.x, sum.z) * Mathf.Rad2Deg) * Mathf.Deg2Rad;
        }

        private static bool Same(Color[] a, Color[] b)
        {
            for (int i = 0; i < a.Length; i += 13) if (!(Mathf.Abs(a[i].r - b[i].r) + Mathf.Abs(a[i].g - b[i].g) + Mathf.Abs(a[i].b - b[i].b) < 0.003f)) return false;
            return true;
        }

        /// <summary>How far a sky whose colors tell their direction is from that. Below the horizon it has to be upside down.</summary>
        private static float Off(Color[] seen)
        {
            const int wide = 1024, high = 512;
            float most = 0f;
            for (int y = 3; y < high; y += 7) for (int x = 3; x < wide; x += 7)
            {
                float turn = ((x + 0.5f) / wide * 2f - 1f) * Mathf.PI, height = ((y + 0.5f) / high - 0.5f) * Mathf.PI;
                Color c = seen[y * wide + x].gamma, d = Told(new Vector3(Mathf.Cos(height) * Mathf.Sin(turn), Mathf.Abs(Mathf.Sin(height)), Mathf.Cos(height) * Mathf.Cos(turn)));
                for (int k = 0; k < 3; k++) { float apart = Mathf.Abs(c[k] - d[k]); if (!(apart <= most)) most = apart; }
            }
            return most;
        }

        private static Color Told(Vector3 d) { return new Color(d.x * 0.5f + 0.5f, d.y * 0.5f + 0.5f, d.z * 0.5f + 0.5f); }

        // Files for the test.

        private delegate Color Painter(Vector3 d);

        /// <summary>The direction of a pixel in a file, or zero where a cross has nothing. The rows go up.</summary>
        private static Vector3 Place(SkyLayout layout, int file, int x, int y, int wide, int high)
        {
            if (layout == SkyLayout.Around || layout == SkyLayout.Above)
            {
                float turn = ((x + 0.5f) / wide - 0.5f) * 2f * Mathf.PI, up = layout == SkyLayout.Above ? (y + 0.5f) / high * Mathf.PI / 2f : ((y + 0.5f) / high - 0.5f) * Mathf.PI;
                return new Vector3(Mathf.Cos(up) * Mathf.Sin(turn), Mathf.Sin(up), Mathf.Cos(up) * Mathf.Cos(turn));
            }
            int q = layout == SkyLayout.Sides ? wide : wide / 4, column = x / q, row = y / q, side = file;
            if (layout == SkyLayout.Cross) side = row == 1 ? new int[] { 1, 4, 0, 5 }[column] : column != 1 ? -1 : row == 2 ? 2 : 3;
            float u = (x % q + 0.5f) / q * 2f - 1f, v = (y % q + 0.5f) / q * 2f - 1f;
            switch (side)
            {
                case 0: return new Vector3(1f, v, -u).normalized;
                case 1: return new Vector3(-1f, v, u).normalized;
                case 2: return new Vector3(u, 1f, -v).normalized;
                case 3: return new Vector3(u, -1f, v).normalized;
                case 4: return new Vector3(u, v, 1f).normalized;
                case 5: return new Vector3(-u, v, -1f).normalized;
                default: return Vector3.zero;
            }
        }

        private static void Write(string path, SkyLayout layout, int file, int wide, int high, Painter paint)
        {
            Color[] p = new Color[wide * high];
            for (int i = 0; i < p.Length; i++)
            {
                Vector3 d = Place(layout, file, i % wide, i / wide, wide, high);
                p[i] = d == Vector3.zero ? Color.black : paint(d);
            }
            Texture2D t = new Texture2D(wide, high, TextureFormat.RGB24, false);
            t.SetPixels(p);
            File.WriteAllBytes(path, t.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(t);
        }

        private static void WriteSkies(string pack, string own)
        {
            File.WriteAllText(Path.Combine(pack, "CubemapReplacements.xml"), "<CubemapReplacementsConfig><Replacements>" +
                "<CubemapReplacement size='256' code='cross' description='Cross' file_prefix='cross_' is_split_format='false' time_period='day'/>" +
                "<CubemapReplacement size='256' code='sides' description='Sides' file_prefix='sides_' is_split_format='true' time_period='day'/>" +
                "<CubemapReplacement size='256' code='sun' description='Sun' file_prefix='sun_' is_split_format='false' time_period='day'/></Replacements></CubemapReplacementsConfig>");
            Write(Path.Combine(pack, "cross_cubemap.png"), SkyLayout.Cross, 0, 1024, 768, Told);
            string[] sides = { "posx", "negx", "posy", "negy", "posz", "negz" };
            for (int i = 0; i < 6; i++) Write(Path.Combine(pack, "sides_" + sides[i] + ".png"), SkyLayout.Sides, i, 256, 256, Told);
            Vector3 sun = new Vector3(Mathf.Cos(0.5f) * Mathf.Sin(2f), Mathf.Sin(0.5f), Mathf.Cos(0.5f) * Mathf.Cos(2f));
            Write(Path.Combine(pack, "sun_cubemap.png"), SkyLayout.Cross, 0, 1024, 768, delegate(Vector3 d) { return Vector3.Dot(d, sun) > 0.996f ? new Color(1f, 0.98f, 0.94f) : new Color(0.25f + 0.1f * d.x, 0.42f, 0.7f - 0.2f * Mathf.Abs(d.y)); });
            Write(Path.Combine(own, "\u00c6ble #1 100% (bl\u00e5) + & = night.png"), SkyLayout.Around, 0, 1024, 512, Told);
            Write(Path.Combine(own, "above.png"), SkyLayout.Above, 0, 1024, 256, Told);
            Write(Path.Combine(Path.Combine(own, "Clouds"), "half.png"), SkyLayout.Above, 0, 1024, 256, delegate(Vector3 d) { float v = Mathf.Clamp01(0.5f + 0.7f * Mathf.Sin(5f * d.x + 1f) * Mathf.Sin(4f * d.z)); return new Color(v, v, v); });
            Write(Path.Combine(own, "low sun.png"), SkyLayout.Around, 0, 1024, 512, delegate(Vector3 d) { float t = 0.5f + 0.5f * Vector3.Dot(d, new Vector3(0.6f, 0.2f, 0.77f)); return Color.Lerp(new Color(0.1f, 0.14f, 0.22f), new Color(1f, 0.85f, 0.6f), t * t); });
            Write(Path.Combine(own, "wrong.png"), SkyLayout.Around, 0, 640, 360, Told);
            File.WriteAllText(Path.Combine(own, "broken.png"), "This is no picture.");
        }
    }
}
