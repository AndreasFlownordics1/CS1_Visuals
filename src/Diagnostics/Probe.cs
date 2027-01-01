using System;
using System.Collections;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using ColossalFramework.IO;
using UnityEngine;
using UnityEngine.Rendering;
using Debug = UnityEngine.Debug;

namespace CS1Visuals.Diagnostics
{
    /// <summary>
    /// Ctrl+Shift+D: writes a report, copies the normals, light and motion vector buffers once, then times 60 seconds of frames.
    /// The copies need a temporary command buffer and depth texture flag on the main camera. Both are removed
    /// before timing starts, and in OnDestroy if the city is closed midway.
    /// </summary>
    public class Probe : MonoBehaviour
    {
        private const float MeasureSeconds = 60f;
        private const int MaxFrames = 60 * 400;

        public string LoadedAs = "";

        private readonly Stopwatch _clock = Stopwatch.StartNew();
        private readonly float[] _frame = new float[MaxFrames];
        private readonly float[] _span = new float[MaxFrames];
        private readonly float[] _render = new float[MaxFrames];
        private int _count;
        private bool _measuring;
        private bool _running;
        private double _updateAt, _cullAt, _renderMs;

        private Camera _camera;
        private DepthTextureMode _addedFlags;
        private readonly CommandBuffer[] _buffers = new CommandBuffer[3];
        private readonly CameraEvent[] _events = { CameraEvent.BeforeLighting, CameraEvent.AfterLighting, CameraEvent.BeforeImageEffects };
        private bool _nudged;
        private Vector3 _nudgedFrom;
        private RenderTexture[] _targets = new RenderTexture[0];

        private Banner _banner;
        private string _folder;

        private void Start()
        {
            _banner = gameObject.AddComponent<Banner>();
            _banner.Show("CS1_Visuals Diagnostics is ready.\nUnpause, zoom in on a road with moving cars, then press Ctrl+Shift+D.", 20f);
        }

        private void Update()
        {
            _updateAt = _clock.Elapsed.TotalMilliseconds;
            if (_running || !Input.GetKeyDown(KeyCode.D)) return;
            bool ctrl = Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl);
            bool shift = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
            if (ctrl && shift) StartCoroutine(Run());
        }

        private void OnDestroy()
        {
            Camera.onPreCull -= OnCameraPreCull;
            Camera.onPostRender -= OnCameraPostRender;
            StopNudge();
            RemoveCapture();
        }

        private IEnumerator Run()
        {
            if (SimulationManager.instance.SimulationPaused)
            {
                _banner.Show("The game is paused.\nUnpause, make sure cars are driving in view, then press Ctrl+Shift+D again.", 12f);
                yield break;
            }
            _running = true;
            Report report = new Report();
            if (!Prepare(report)) { _running = false; yield break; }

            // Technical capture. Three frames let Unity build valid motion vectors after the flag is set.
            _banner.Hide();
            Vector3 position = _camera.transform.position;
            Quaternion rotation = _camera.transform.rotation;
            bool captured = TryStep(report, "Install capture", InstallCapture);
            for (int i = 0; i < 4; i++) yield return new WaitForEndOfFrame();
            bool moved = position != _camera.transform.position || rotation != _camera.transform.rotation;
            TryStep(report, "Screenshot", SaveScreenshot);
            if (captured) report.Section("Normals, light and motion vectors", delegate { ReadCapture(report, moved); });
            if (captured)
            {
                // Control: shift the camera 1 m for one rendered frame. If this shows no motion either, the copy itself fails.
                Camera.onPreCull += NudgePreCull;
                Camera.onPostRender += NudgePostRender;
                yield return new WaitForEndOfFrame();
                yield return new WaitForEndOfFrame();
                StopNudge();
                report.Section("Motion control, camera shifted 1 m", delegate { ReadMotion(report, "motion_control.png"); });
            }
            RemoveCapture();
            TryStep(report, "Save", delegate { Save(report); });

            // Timing. The banner is hidden while frames are counted.
            _banner.Show("Measuring for 60 seconds. Leave the mouse and keyboard alone.\nThis message goes away and returns when it is done.", 4f);
            yield return new WaitForSecondsRealtime(6f);
            _banner.Hide();
            _count = 0;
            int gc = GC.CollectionCount(0);
            long heap = GC.GetTotalMemory(false);
            bool lostFocus = false;
            Camera.onPreCull += OnCameraPreCull;
            Camera.onPostRender += OnCameraPostRender;
            WaitForEndOfFrame endOfFrame = new WaitForEndOfFrame();
            float end = Time.realtimeSinceStartup + MeasureSeconds;
            yield return endOfFrame;
            _measuring = true;
            while (Time.realtimeSinceStartup < end && _count < MaxFrames)
            {
                _renderMs = 0;
                yield return endOfFrame;
                _frame[_count] = Time.unscaledDeltaTime * 1000f;
                _span[_count] = (float)(_clock.Elapsed.TotalMilliseconds - _updateAt);
                _render[_count] = (float)_renderMs;
                _count++;
                if (!Application.isFocused) lostFocus = true;
            }
            _measuring = false;
            Camera.onPreCull -= OnCameraPreCull;
            Camera.onPostRender -= OnCameraPostRender;
            gc = GC.CollectionCount(0) - gc;
            heap = GC.GetTotalMemory(false) - heap;

            report.Section("Timing", delegate { WriteTiming(report, gc, heap, lostFocus); });
            bool saved = TryStep(report, "Save", delegate { Save(report); SaveFrames(); });
            _banner.Show(saved
                ? "Done. The report is saved in the folder CS1_Visuals_Diagnostics.\nPress Ctrl+Shift+D to measure another view."
                : "The report could not be saved. See output_log.txt for the reason.", 20f);
            _running = false;
        }

        private bool Prepare(Report report)
        {
            try
            {
                _camera = Camera.main;
                if (_camera == null) throw new InvalidOperationException("Main camera not found");
                string root = Path.Combine(DataLocation.localApplicationData, "CS1_Visuals_Diagnostics");
                _folder = Path.Combine(root, DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss"));
                Directory.CreateDirectory(_folder);
                report.WriteAll(_camera, LoadedAs);
                return true;
            }
            catch (Exception e)
            {
                Debug.LogError(Mod.LogPrefix + e);
                _banner.Show("Diagnostics could not start: " + e.Message, 20f);
                return false;
            }
        }

        private static bool TryStep(Report report, string name, Action step)
        {
            try { step(); return true; }
            catch (Exception e)
            {
                report.Line("STEP FAILED " + name, e.ToString());
                Debug.LogError(Mod.LogPrefix + name + ": " + e);
                return false;
            }
        }

        private void InstallCapture()
        {
            int width = Mathf.Min(1920, _camera.pixelWidth);
            int height = Mathf.Max(1, Mathf.RoundToInt(width * (float)_camera.pixelHeight / _camera.pixelWidth));
            _targets = new RenderTexture[3];
            for (int i = 0; i < _targets.Length; i++)
            {
                _targets[i] = new RenderTexture(width, height, 0, RenderTextureFormat.ARGBFloat, RenderTextureReadWrite.Linear);
                _targets[i].Create();
            }
            RenderingPath path = _camera.actualRenderingPath;
            if (path == RenderingPath.DeferredLighting)
            {
                AddCopy(0, "normals", BuiltinRenderTextureType.PrepassNormalsSpec, 0);
                AddCopy(1, "light", BuiltinRenderTextureType.PrepassLight, 1);
            }
            else if (path == RenderingPath.DeferredShading)
            {
                AddCopy(0, "normals", BuiltinRenderTextureType.GBuffer2, 0);
                AddCopy(1, "light", BuiltinRenderTextureType.CameraTarget, 1);
            }
            if (SystemInfo.supportsMotionVectors)
            {
                DepthTextureMode needed = DepthTextureMode.MotionVectors | DepthTextureMode.Depth;
                _addedFlags = needed & ~_camera.depthTextureMode;
                _camera.depthTextureMode |= _addedFlags;
                AddCopy(2, "motion", BuiltinRenderTextureType.MotionVectors, 2);
            }
        }

        private void AddCopy(int slot, string name, BuiltinRenderTextureType source, int target)
        {
            CommandBuffer b = new CommandBuffer();
            b.name = "CS1_Visuals copy " + name;
            b.Blit(source, _targets[target]);
            _buffers[slot] = b;
            _camera.AddCommandBuffer(_events[slot], b);
        }

        private void NudgePreCull(Camera c)
        {
            if (c != _camera) return;
            _nudgedFrom = c.transform.position;
            // Alternate between shifted and unshifted, so every control frame differs from the one before.
            if ((Time.frameCount & 1) == 0) c.transform.position = _nudgedFrom + c.transform.right;
            _nudged = true;
        }

        private void NudgePostRender(Camera c)
        {
            if (c != _camera || !_nudged) return;
            c.transform.position = _nudgedFrom;
            _nudged = false;
        }

        private void StopNudge()
        {
            Camera.onPreCull -= NudgePreCull;
            Camera.onPostRender -= NudgePostRender;
            if (_nudged && _camera != null) _camera.transform.position = _nudgedFrom;
            _nudged = false;
        }

        private void RemoveCapture()
        {
            for (int i = 0; i < _buffers.Length; i++)
            {
                if (_buffers[i] == null) continue;
                if (_camera != null) _camera.RemoveCommandBuffer(_events[i], _buffers[i]);
                _buffers[i].Release();
                _buffers[i] = null;
            }
            if (_camera != null) _camera.depthTextureMode &= ~_addedFlags;
            _addedFlags = DepthTextureMode.None;
            foreach (RenderTexture t in _targets)
                if (t != null) { t.Release(); Destroy(t); }
            _targets = new RenderTexture[0];
        }

        private void ReadCapture(Report report, bool cameraMoved)
        {
            if (_buffers[0] == null) report.Line("normals and light", "skipped, path is " + _camera.actualRenderingPath);
            else
            {
                Analyse(report, 0, "normals", new[] { "x*0.5+0.5", "y*0.5+0.5", "z*0.5+0.5", "specular power or alpha" });
                Analyse(report, 1, "light", new[] { "r", "g", "b", "specular" });
            }
            report.Line("camera moved during capture", cameraMoved);
            report.Line("simulation paused", SimulationManager.instance.SimulationPaused);
            ReadMotion(report, "motion.png");
        }

        private void ReadMotion(Report report, string file)
        {
            if (_buffers[2] == null) { report.Line("motion vectors", "not supported"); return; }
            Texture motion = Shader.GetGlobalTexture("_CameraMotionVectorsTexture");
            report.Line("motion texture", motion == null ? "null" : motion.width + "x" + motion.height + " " + motion.GetType().Name
                + (motion is RenderTexture ? " " + ((RenderTexture)motion).format : ""));
            Color[] p = Read(_targets[2]);
            int moving = 0;
            float max = 0f;
            for (int i = 0; i < p.Length; i++)
            {
                float pixels = new Vector2(p[i].r * _camera.pixelWidth, p[i].g * _camera.pixelHeight).magnitude;
                if (pixels > 0.05f) moving++;
                if (pixels > max) max = pixels;
                float v = Mathf.Clamp01(pixels / 4f);
                p[i] = new Color(v, v, v, 1f);
            }
            report.Line("pixels with motion %", 100f * moving / p.Length);
            report.Line("largest motion in pixels", max);
            SavePng(file, p, _targets[2].width, _targets[2].height);
        }

        private void Analyse(Report report, int index, string name, string[] channels)
        {
            RenderTexture rt = _targets[index];
            Color[] p = Read(rt);
            for (int c = 0; c < 4; c++)
            {
                double sum = 0, squares = 0;
                float min = float.MaxValue, max = float.MinValue;
                int[] bins = new int[10];
                for (int i = 0; i < p.Length; i++)
                {
                    float v = p[i][c];
                    sum += v;
                    squares += (double)v * v;
                    if (v < min) min = v;
                    if (v > max) max = v;
                    bins[Mathf.Clamp((int)(v * 10f), 0, 9)]++;
                }
                double mean = sum / p.Length;
                StringBuilder s = new StringBuilder();
                s.AppendFormat(CultureInfo.InvariantCulture, "min={0:F4} max={1:F4} mean={2:F4} dev={3:F4} tenths%=", min, max, mean, Math.Sqrt(Math.Max(0, squares / p.Length - mean * mean)));
                for (int b = 0; b < bins.Length; b++) s.Append(b == 0 ? "" : "/").Append(Mathf.RoundToInt(100f * bins[b] / p.Length));
                report.Line(name + " " + channels[c], s.ToString());
            }
            Color[] alpha = new Color[p.Length];
            for (int i = 0; i < p.Length; i++)
            {
                alpha[i] = new Color(p[i].a, p[i].a, p[i].a, 1f);
                p[i].a = 1f;
            }
            SavePng(name + "_rgb.png", p, rt.width, rt.height);
            SavePng(name + "_alpha.png", alpha, rt.width, rt.height);
        }

        private static Color[] Read(RenderTexture rt)
        {
            RenderTexture before = RenderTexture.active;
            Texture2D t = new Texture2D(rt.width, rt.height, TextureFormat.RGBAFloat, false, true);
            try
            {
                RenderTexture.active = rt;
                t.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0, false);
                return t.GetPixels();
            }
            finally
            {
                RenderTexture.active = before;
                Destroy(t);
            }
        }

        private void SavePng(string name, Color[] pixels, int width, int height)
        {
            Texture2D t = new Texture2D(width, height, TextureFormat.RGB24, false);
            try
            {
                t.SetPixels(pixels);
                File.WriteAllBytes(Path.Combine(_folder, name), t.EncodeToPNG());
            }
            finally { Destroy(t); }
        }

        private void SaveScreenshot()
        {
            Texture2D t = new Texture2D(Screen.width, Screen.height, TextureFormat.RGB24, false);
            try
            {
                t.ReadPixels(new Rect(0, 0, Screen.width, Screen.height), 0, 0, false);
                File.WriteAllBytes(Path.Combine(_folder, "screen.png"), t.EncodeToPNG());
            }
            finally { Destroy(t); }
        }

        private void OnCameraPreCull(Camera c)
        {
            if (_measuring && c == _camera) _cullAt = _clock.Elapsed.TotalMilliseconds;
        }

        private void OnCameraPostRender(Camera c)
        {
            if (_measuring && c == _camera) _renderMs += _clock.Elapsed.TotalMilliseconds - _cullAt;
        }

        private void WriteTiming(Report report, int collections, long heapChange, bool lostFocus)
        {
            report.Line("frames", _count);
            report.Line("window lost focus", lostFocus);
            report.Line("vSyncCount", QualitySettings.vSyncCount);
            report.Line("targetFrameRate", Application.targetFrameRate);
            report.Line("simulation paused at end", SimulationManager.instance.SimulationPaused);
            report.Line("camera position at end", _camera.transform.position);
            Stats(report, "frame ms", _frame);
            Stats(report, "main thread span ms (this mod's Update to end of frame)", _span);
            Stats(report, "main camera cull and submit ms (PreCull to PostRender)", _render);
            report.Line("garbage collections", collections);
            report.Line("managed heap change bytes", heapChange);
            report.Line("reading", "A span far below frame ms means the main thread waits, for the GPU, the render thread or a frame cap.");
        }

        private void Stats(Report report, string name, float[] source)
        {
            if (_count == 0) { report.Line(name, "no frames"); return; }
            float[] v = new float[_count];
            Array.Copy(source, v, _count);
            Array.Sort(v);
            double sum = 0;
            foreach (float x in v) sum += x;
            int slow = Mathf.Max(1, _count / 100);
            double slowSum = 0;
            for (int i = _count - slow; i < _count; i++) slowSum += v[i];
            report.Line(name, string.Format(CultureInfo.InvariantCulture, "mean={0:F2} median={1:F2} p95={2:F2} p99={3:F2} slowest1%mean={4:F2} max={5:F2}",
                sum / _count, v[_count / 2], v[(int)(_count * 0.95f)], v[(int)(_count * 0.99f)], slowSum / slow, v[_count - 1]));
        }

        private void Save(Report report)
        {
            File.WriteAllText(Path.Combine(_folder, "report.txt"), report.ToString(), Encoding.UTF8);
        }

        private void SaveFrames()
        {
            StringBuilder s = new StringBuilder("frame_ms,main_span_ms,cull_submit_ms\r\n");
            for (int i = 0; i < _count; i++)
                s.AppendFormat(CultureInfo.InvariantCulture, "{0:F3},{1:F3},{2:F3}\r\n", _frame[i], _span[i], _render[i]);
            File.WriteAllText(Path.Combine(_folder, "frames.csv"), s.ToString());
        }
    }

    /// <summary>One message at the top of the screen. Disabled when hidden, so it costs nothing while timing.</summary>
    public class Banner : MonoBehaviour
    {
        private string _message;
        private float _until;
        private GUIStyle _style;

        public void Show(string message, float seconds)
        {
            _message = message;
            _until = Time.realtimeSinceStartup + seconds;
            enabled = true;
        }

        public void Hide() { enabled = false; }

        private void OnGUI()
        {
            if (Time.realtimeSinceStartup > _until) { enabled = false; return; }
            if (_style == null)
            {
                _style = new GUIStyle(GUI.skin.box);
                _style.alignment = TextAnchor.MiddleCenter;
                _style.wordWrap = true;
                _style.normal.textColor = Color.white;
            }
            float scale = Mathf.Max(1f, Screen.height / 1080f);
            _style.fontSize = Mathf.RoundToInt(18 * scale);
            float width = 760 * scale;
            GUI.Box(new Rect((Screen.width - width) / 2f, 70 * scale, width, 84 * scale), _message, _style);
        }
    }
}
