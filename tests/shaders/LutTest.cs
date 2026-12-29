using System;
using System.IO;
using System.Reflection;
#if UNITY_EDITOR
using UnityEditor;
#endif
using UnityEngine;

namespace CS1Visuals
{
    /// <summary>Turns the LUT files that come with the mod into tables, with the built mod and the game's own code, and checks every color.</summary>
    public static class LutTest
    {
        private const string Game = @"C:\Program Files (x86)\Steam\steamapps\common\Cities_Skylines\Cities_Data\Managed\";
        private const string Built = @"..\CS1_Visuals\CS1_Visuals.dll", Folder = @"..\..\assets\LUTs";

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
            AppDomain.CurrentDomain.AssemblyResolve += delegate(object o, ResolveEventArgs e)
            {
                string file = Game + e.Name.Split(',')[0] + ".dll";
                return File.Exists(file) ? Assembly.LoadFrom(file) : null;
            };
            MethodInfo read = Assembly.LoadFrom(Path.GetFullPath(Built)).GetType("CS1Visuals.Luts", true).GetMethod("Read");
            MethodInfo convert = Assembly.LoadFrom(Game + "ColossalManaged.dll").GetType("ColossalFramework.Texture3DWrapper", true).GetMethod("Convert", new Type[] { typeof(Texture2D) });
            string r = "";
            foreach (string file in Directory.GetFiles(Folder, "*.png"))
            {
                Texture2D png = (Texture2D)read.Invoke(null, new object[] { file }), jpg = (Texture2D)read.Invoke(null, new object[] { Path.ChangeExtension(file, ".jpg") });
                Texture3D table = (Texture3D)convert.Invoke(null, new object[] { png });
                Color[] seen = table.GetPixels();
                int n = table.width;
                float worst = 0;
                for (int b = 0; b < n; b++) for (int g = 0; g < n; g++) for (int red = 0; red < n; red++)
                {
                    // Unity counts rows from the bottom, and in the file green grows downwards.
                    Color want = png.GetPixel(b * n + red, n - 1 - g), got = seen[red + g * n + b * n * n];
                    worst = Mathf.Max(worst, Mathf.Abs(want.r - got.r) + Mathf.Abs(want.g - got.g) + Mathf.Abs(want.b - got.b));
                }
                Color pureRed = seen[n - 1], pureGreen = seen[(n - 1) * n], pureBlue = seen[(n - 1) * n * n];
                bool places = pureRed.r > pureRed.b && pureGreen.g > pureGreen.r && pureBlue.b > pureBlue.r;
                bool ok = n == 32 && table.height == 32 && table.depth == 32 && worst < 0.001f && places && jpg.width == 230 && jpg.height == 140;
                r += (ok ? "ok      " : "FAILED  ") + Path.GetFileNameWithoutExtension(file) + ": table " + n + " x " + table.height + " x " + table.depth + ", largest difference from the file " + worst + ", picture " + jpg.width + " x " + jpg.height + "\n";
            }
            Texture2D gone = (Texture2D)read.Invoke(null, new object[] { Folder + @"\none.png" });
            return r + (convert.Invoke(null, new object[] { gone }) == null ? "ok      " : "FAILED  ") + "a missing file gives no table\n";
        }
    }
}
