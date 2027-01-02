using System;
using System.IO;
#if UNITY_EDITOR
using UnityEditor;
#endif
using UnityEngine;

namespace CS1Visuals
{
    /// <summary>Measures how close each shadow setting comes to a much sharper reference.</summary>
    public static class ShadowTest
    {
        private const int W = 1920, H = 1080;
        private static Camera _camera;
        private static Light _sun;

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
            string r = "";
            System.Random random = new System.Random(3);
            Box(new Vector3(0, -0.5f, 0), new Vector3(3000, 1, 3000));
            for (int x = -14; x <= 14; x++) for (int z = -6; z <= 25; z++)
            {
                float h = 5 + 12 * (float)random.NextDouble();
                Box(new Vector3(x * 24, h / 2, z * 24), new Vector3(12, h, 12));
                Box(new Vector3(x * 24 + 9, 3, z * 24), new Vector3(0.4f, 6, 0.4f));
            }
            GameObject sun = new GameObject("sun"); sun.transform.rotation = Quaternion.Euler(45, 40, 0);
            _sun = sun.AddComponent<Light>(); _sun.type = LightType.Directional; _sun.shadows = LightShadows.Soft; _sun.shadowBias = 0.06f; _sun.shadowNormalBias = 0.4f;
            _camera = new GameObject("camera").AddComponent<Camera>(); _camera.fieldOfView = 45; _camera.farClipPlane = 5000; _camera.nearClipPlane = 1;
            _camera.renderingPath = RenderingPath.DeferredLighting; _camera.targetTexture = new RenderTexture(W, H, 24);
            QualitySettings.shadows = ShadowQuality.All; QualitySettings.shadowProjection = ShadowProjection.StableFit; QualitySettings.shadowCascades = 4;
            QualitySettings.shadowResolution = ShadowResolution.High;
            r += Late();
            Vector3 game = new Vector3(0.0644f, 0.2268f, 0.4980f);
            foreach (float[] view in new float[][] { new float[] { 12, 15, 400 }, new float[] { 110, 35, 1168 }, new float[] { 350, 45, 2200 } })
            {
                _camera.transform.position = new Vector3(5, view[0], -100); _camera.transform.rotation = Quaternion.Euler(view[1], 0, 0);
                float near = Cascades.Nearest(view[0], view[1], 45);
                int step = Cascades.FirstStep(near, view[2], 99);
                Vector3 fit = new Vector3(Cascades.End(step, 0), Cascades.End(step, 1), Cascades.End(step, 2));
                Color32[] reference = Reference(near, view[2]);
                r += "height " + view[0] + " nearest " + near.ToString("0") + " fit " + fit.ToString("0.000") + "\n";
                foreach (int size in new int[] { -1, 1024, 2048, 4096, 8192 })
                    r += "  size " + size + ": game splits " + Error(reference, Shot("h" + view[0] + "-" + size + "-game", size, game, view[2])) + ", fitted " + Error(reference, Shot("h" + view[0] + "-" + size + "-fit", size, fit, view[2])) + "\n";
            }
            return r;
        }

        /// <summary>The mod changes distance and maps right before the camera draws, and that has to count for the same picture.</summary>
        private static string Late()
        {
            _camera.transform.position = new Vector3(5, 110, -100); _camera.transform.rotation = Quaternion.Euler(20, 0, 0);
            Vector3 from = new Vector3(0.1f, 0.3f, 0.6f), to = new Vector3(0.3f, 0.5f, 0.75f);
            Color32[] near = Shot("late-near", 4096, from, 300), far = Shot("late-far", 4096, to, 900);
            ShadowDistance distance = new ShadowDistance();
            Camera.CameraCallback late = delegate(Camera c) { QualitySettings.shadowDistance = distance.Next(QualitySettings.shadowDistance, 300f, 3f); QualitySettings.shadowCascade4Split = to; };
            Camera.onPreCull += late;
            Color32[] moved;
            try { moved = Shot("late-moved", 4096, from, 300); } finally { Camera.onPreCull -= late; }
            string found = "late: near to far " + Error(near, far) + ", moved to far " + Error(moved, far) + "\n";
            if (Error(near, far) == "0.000" || Error(moved, far) != "0.000") throw new Exception("Shadow distance set before drawing does not count. " + found);
            return found;
        }

        /// <summary>The same picture made of strips, each with its own small shadow range, so every part is sharp.</summary>
        private static Color32[] Reference(float near, float range)
        {
            Color32[] all = null;
            // Without changing the scene, the sharpest result is one map per part of the view.
            foreach (float far in new float[] { range, range * 0.6f, range * 0.35f, near * 1.3f })
            {
                Vector3 s = new Vector3(0.25f, 0.5f, 0.75f);
                QualitySettings.shadowProjection = ShadowProjection.CloseFit;
                Color32[] p = Shot("ref", 8192, s, far);
                QualitySettings.shadowProjection = ShadowProjection.StableFit;
                if (all == null) { all = p; continue; }
                // Rows closer than this range come from the sharper picture.
                for (int y = 0; y < H; y++)
                {
                    Ray ray = _camera.ScreenPointToRay(new Vector3(W / 2, y, 0));
                    if (ray.direction.y >= 0 || ray.origin.y / -ray.direction.y > far * 0.8f) continue;
                    Array.Copy(p, y * W, all, y * W, W);
                }
            }
            return all;
        }

        private static string Error(Color32[] a, Color32[] b)
        {
            double sum = 0; for (int i = 0; i < a.Length; i++) sum += Math.Abs(a[i].g - b[i].g);
            return (sum / a.Length).ToString("0.000");
        }

        private static void Box(Vector3 at, Vector3 size)
        {
            GameObject g = GameObject.CreatePrimitive(PrimitiveType.Cube); g.transform.position = at; g.transform.localScale = size;
        }

        private static Color32[] Shot(string name, int size, Vector3 splits, float range)
        {
            _sun.shadowCustomResolution = size; QualitySettings.shadowCascade4Split = splits; QualitySettings.shadowDistance = range;
            _camera.Render();
            RenderTexture.active = _camera.targetTexture;
            Texture2D t = new Texture2D(W, H, TextureFormat.RGB24, false); t.ReadPixels(new Rect(0, 0, W, H), 0, 0); t.Apply();
            File.WriteAllBytes(name + ".png", t.EncodeToPNG());
            Color32[] p = t.GetPixels32(); UnityEngine.Object.DestroyImmediate(t);
            return p;
        }
    }
}
