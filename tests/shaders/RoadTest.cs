using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
#if UNITY_EDITOR
using UnityEditor;
#endif
using UnityEngine;

namespace CS1Visuals
{
    /// <summary>
    /// Runs src/Visuals/RoadMaps.cs on a land that changes the way the game's does. Counts how often copies are made, because one for each patch in every frame
    /// froze the game every other second, and compares each copy with the game's map, byte by byte.
    /// </summary>
    public static class RoadTest
    {
        private const string Name = "CS1_Visuals road map";
        private static string _report = "";
        private static bool _failed;
        private static TerrainManager _land;

        public static void Run()
        {
            ColorSpace before = PlayerSettings.colorSpace;
            PlayerSettings.colorSpace = ColorSpace.Linear;
            try { Test(); }
            catch (Exception e) { _report += "EXCEPTION " + e; _failed = true; }
            PlayerSettings.colorSpace = before;
            File.WriteAllText("test.txt", _report);
            EditorApplication.Exit(_failed ? 4 : 0);
        }

        private static void Result(bool ok, string what) { if (!ok) _failed = true; _report += (ok ? "ok      " : "FAILED  ") + what + "\n"; }

        private static void Test()
        {
            Shader ours = null;
            AssetBundle bundle = AssetBundle.LoadFromFile("Bundle/cs1_visuals");
            foreach (Shader s in bundle.LoadAllAssets<Shader>()) if (s.name.EndsWith("/Roads")) ours = s;
            bundle.Unload(false);
            Result(ours != null && ours.isSupported, "the shader is in the file and runs on this graphics card");
            _report += SystemInfo.graphicsDeviceName + "\n";
            With(ours, "graphics card");
            With(null, "processor");
        }

        private static void With(Shader shader, string how)
        {
            bool card = shader != null;
            _report += "\nCopies made by the " + how + "\n";
            _land = TerrainManager.instance = new TerrainManager();
            int written = _land.Frame();
            Result(written == 81, "the land begins with " + written + " maps");
            RoadMaps.Begin(shader);
            int made = RoadMaps.Made, asked = NetManager.instance.Asked;
            _land.Change(500, 500, 510, 510);
            _land.Frame();
            Result(Patches.On && RoadMaps.Ready && !RoadMaps.Showing && RoadMaps.Made == made && Ours() == 0 && RoadMaps.ForWorld(Vector3.zero) == null, "nothing is made before the player turns it on");

            Stopwatch clock = Stopwatch.StartNew();
            RoadMaps.Show(100);
            float once = (float)clock.Elapsed.TotalMilliseconds;
            Result(RoadMaps.Showing && RoadMaps.Made == made + 81 && Ours() == 81 && NetManager.instance.Asked == asked + 1, "then there are 81 copies, and all roads ask for theirs once");
            Same(100, "each is the game's map with the slope pulled");
            clock = Stopwatch.StartNew();
            for (int i = 1; i <= 10; i++) RoadMaps.Show(90 + i);
            float again = (float)clock.Elapsed.TotalMilliseconds / 10f;

            // This is what went wrong: one copy for each patch in every frame.
            made = RoadMaps.Made;
            _land.Frame();
            GC.Collect();
            long memory = GC.GetTotalMemory(false);
            clock = Stopwatch.StartNew();
            int frames = 0;
            while (frames < 2000 && RoadMaps.Made == made) { _land.Frame(); frames++; }
            float idle = (float)clock.Elapsed.TotalMilliseconds / frames;
            long left = GC.GetTotalMemory(false) - memory;
            Result(RoadMaps.Made == made, frames + " frames in which nobody builds make " + (RoadMaps.Made - made));
            Result(left < 10000, "and leave " + left + " bytes in the memory");
            RoadMaps.Show(100);
            Result(RoadMaps.Made == made, "the same strength once more makes none either");
            _report += "        81 copies take " + once.ToString("0.0") + " ms the first time and " + again.ToString("0.0") + " ms again. A frame without changes takes " + idle.ToString("0.000") + " ms, with the land's own part.\n";

            Built(530, 530, 550, 550, 1, "a road in the middle of a patch");
            Built(598, 530, 606, 534, 2, "a road across a border");
            Built(602, 530, 606, 534, 2, "a road beside a border");
            Built(592, 592, 612, 612, 4, "a road where four patches meet");
            Built(470, 470, 482, 474, 2, "one that leaves the land that is ours");
            Built(20, 20, 40, 40, 1, "a change far away");
            Built(0, 0, 0, 0, 1, "one in the corner of the land");
            Built(1080, 1080, 1080, 1080, 1, "and in the other");
            made = RoadMaps.Made;
            _land.Change(530, 530, 550, 550);
            _land.Change(700, 530, 706, 534);
            written = _land.Frame();
            Result(written == 2 && RoadMaps.Made == made + 2, "two changes in one frame make " + (RoadMaps.Made - made));
            Same(100, "and all are right");

            // Many of them, anywhere, and small and large.
            System.Random any = new System.Random(5);
            int wrong = 0, fewer = 0, more = 0;
            for (int i = 0; i < 30; i++)
            {
                int x = any.Next(1080), z = any.Next(1080), wide = any.Next(1, 90), high = any.Next(1, 90);
                made = RoadMaps.Made;
                _land.Change(x, z, Math.Min(1080, x + wide), Math.Min(1080, z + high));
                written = _land.Frame();
                if (RoadMaps.Made - made < written) fewer++;
                more += RoadMaps.Made - made - written;
                wrong += Wrong(100);
            }
            Result(wrong == 0 && fewer == 0, "after 30 changes anywhere all copies are right, and " + more + " too many were made");
            GC.Collect();
            memory = GC.GetTotalMemory(false);
            made = RoadMaps.Made;
            clock = Stopwatch.StartNew();
            for (int i = 0; i < 20; i++) { _land.Change(530, 530, 550, 550); _land.Frame(); }
            left = GC.GetTotalMemory(false) - memory;
            Result(RoadMaps.Made == made + 20 && (!card || left < 10000), "20 frames of building make " + (RoadMaps.Made - made) + " copies and leave " + left + " bytes in the memory");

            // The player buys an area, and its map gets four times as many pixels each way.
            TerrainPatch patch = _land.m_patches[2 * 9 + 4];
            Texture copy = RoadMaps.ForWorld(Middle(patch));
            foreach (bool mine in new bool[] { true, false })
            {
                patch.Mine = mine;
                _land.Change(120 * patch.m_x - 4, 120 * patch.m_z - 4, 120 * patch.m_x + 124, 120 * patch.m_z + 124);
                _land.Frame();
                Result(copy != null && ReferenceEquals(copy, RoadMaps.ForWorld(Middle(patch))) && copy.width == (mine ? 512 : 128) && copy.height == copy.width, "a patch that becomes " + (mine ? "ours" : "wild again") + " keeps its copy, now " + copy.width + " pixels wide");
                Same(100, "with the right land in it");
            }

            made = RoadMaps.Made;
            asked = NetManager.instance.Asked;
            foreach (int strength in new int[] { 1, 40, 127, 128, 0 })
            {
                RoadMaps.Show(strength);
                Same(strength, "strength " + strength + (strength == 0 ? ", the game's own slopes" : ""));
            }
            Built(530, 530, 550, 550, 1, "while the player compares, a new road", 0);
            RoadMaps.Show(100);
            Same(100, "and back");
            Result(RoadMaps.Made == made + 6 * 81 + 1 && NetManager.instance.Asked == asked && RoadMaps.Showing, "roads do not have to ask again for any of it");

            if (card)
            {
                made = RoadMaps.Made;
                foreach (Texture t in Resources.FindObjectsOfTypeAll<Texture>()) if (t.name == Name) ((RenderTexture)t).Release();
                _land.Frame();
                Result(RoadMaps.Made == made + 81, "what the graphics card has lost is made again");
                Same(100, "and is right");
            }

            HashSet<Texture> all = new HashSet<Texture>();
            foreach (TerrainPatch p in _land.m_patches) all.Add(RoadMaps.ForWorld(Middle(p)));
            Result(all.Count == 81 && !all.Contains(null) && Ours() == 81, "each patch has a copy of its own");
            Result(RoadMaps.ForWorld(new Vector3(-9000f, 0f, -9000f)) == RoadMaps.ForWorld(Middle(_land.m_patches[0])) && RoadMaps.ForWorld(new Vector3(9000f, 0f, 9000f)) == RoadMaps.ForWorld(Middle(_land.m_patches[80]))
                && RoadMaps.ForWorld(new Vector3(959f, 0f, -961f)) == RoadMaps.ForWorld(Middle(_land.m_patches[3 * 9 + 4])), "beyond the land the nearest is taken, and at a border the right one");

            // The picture test in the game relies on this one.
            patch = _land.m_patches[40];
            Result(RoadMaps.CountWrong() == 0, "the check for the game finds nothing wrong");
            patch.m_surfaceMapA.SetPixel(300, 200, new Color32(1, 2, 3, 4));
            patch.m_surfaceMapA.Apply(false);
            Result(RoadMaps.CountWrong() == 1, "and finds a map that nobody has told about");

            // Something that never happens in the game.
            patch.m_x = 1000;
            RoadMaps.AfterRefresh(patch);
            made = RoadMaps.Made;
            _land.m_patches[40].m_x = 4;
            _land.Change(530, 530, 550, 550);
            _land.Frame();
            Result(RoadMaps.Problem != null && RoadMaps.Made == made, "after an error no more copies are made, and the controller is told");

            asked = NetManager.instance.Asked;
            RoadMaps.End();
            Result(!RoadMaps.Ready && !RoadMaps.Showing && RoadMaps.Problem == null && !Patches.On && Ours() == 0 && RoadMaps.ForWorld(Vector3.zero) == null && NetManager.instance.Asked == asked + 1, "at the end roads ask for the game's maps again, and nothing is left");
            RoadMaps.End();
            RoadMaps.Show(100);
            _land.Frame();
            Result(RoadMaps.Made == made && Ours() == 0 && NetManager.instance.Asked == asked + 1, "and nothing more happens");
            foreach (TerrainPatch p in _land.m_patches) UnityEngine.Object.DestroyImmediate(p.m_surfaceMapA);
        }

        private static void Built(int minX, int minZ, int maxX, int maxZ, int maps, string what) { Built(minX, minZ, maxX, maxZ, maps, what, 100); }

        /// <summary>Changes the land, and expects this many new copies in the next frame and none in the one after.</summary>
        private static void Built(int minX, int minZ, int maxX, int maxZ, int maps, string what, int strength)
        {
            int made = RoadMaps.Made;
            _land.Change(minX, minZ, maxX, maxZ);
            int written = _land.Frame(), first = RoadMaps.Made - made;
            _land.Frame();
            Result(written == maps && first == maps && RoadMaps.Made == made + maps, what + " changes " + written + " maps and makes " + first + " copies");
            Same(strength, "and all are right");
        }

        private static void Same(int strength, string what)
        {
            int wrong = Wrong(strength);
            Result(wrong == 0, what + (wrong == 0 ? "" : ", but " + wrong + " are wrong"));
        }

        /// <summary>How many copies differ from the game's map in any byte.</summary>
        private static int Wrong(int strength)
        {
            int wrong = 0, least = strength == 128 ? 127 : strength, greatest = strength == 128 ? 127 : 255 - strength;
            foreach (TerrainPatch patch in _land.m_patches)
            {
                Texture copy = RoadMaps.ForWorld(Middle(patch));
                Color32[] land = patch.m_surfaceMapA.GetPixels32(), ours = Read(copy);
                bool same = copy.width == patch.m_surfaceMapA.width && copy.wrapMode == TextureWrapMode.Clamp && copy.filterMode == FilterMode.Bilinear && copy.anisoLevel == patch.m_surfaceMapA.anisoLevel;
                for (int i = 0; same && i < land.Length; i++)
                    same = ours[i].r == land[i].r && ours[i].g == land[i].g && ours[i].b == Mathf.Clamp(land[i].b, least, greatest) && ours[i].a == Mathf.Clamp(land[i].a, least, greatest);
                if (!same) wrong++;
            }
            return wrong;
        }

        private static Color32[] Read(Texture copy)
        {
            Texture2D plain = copy as Texture2D;
            if (plain != null) return plain.GetPixels32();
            Texture2D own = new Texture2D(copy.width, copy.height, TextureFormat.ARGB32, false, true);
            RenderTexture.active = (RenderTexture)copy;
            own.ReadPixels(new Rect(0, 0, copy.width, copy.height), 0, 0);
            RenderTexture.active = null;
            Color32[] pixels = own.GetPixels32();
            UnityEngine.Object.DestroyImmediate(own);
            return pixels;
        }

        private static Vector3 Middle(TerrainPatch patch) { return new Vector3((patch.m_x - 4) * 1920f, 0f, (patch.m_z - 4) * 1920f); }

        private static int Ours()
        {
            int n = 0;
            foreach (Texture t in Resources.FindObjectsOfTypeAll<Texture>()) if (t.name == Name) n++;
            return n;
        }
    }
}
