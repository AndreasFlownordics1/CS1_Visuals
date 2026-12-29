using System;
using System.IO;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.Rendering;

namespace CS1Visuals
{
    /// <summary>
    /// Pictures of a sky from the player's own files, one for the day and one for the night, in front of the game's sky and behind everything
    /// else. Works out from the game's own sky how bright they have to be at this hour and in what color. Water and windows mirror them with the
    /// same numbers, see shaders/Air.cginc. Knows nothing about the game, so tests/shaders can run it.
    /// </summary>
    public class Skies
    {
        /// <summary>The light of the moment.</summary>
        public struct Moment
        {
            /// <summary>The color of sunlight now and at noon, in linear light.</summary>
            public Color Sun, Noon;
            /// <summary>From 0 at night to 1 by day, and from 0 by day to 1 from sunset to sunrise.</summary>
            public float Day, Low;
            /// <summary>The compass direction of the sun, in radians from ahead to the right.</summary>
            public float Turn;
        }

        /// <summary>What the player chose.</summary>
        public struct Look
        {
            /// <summary>How much of the sky they cover from 0 to 1, how much brighter they are from -1 to 1, and how far they are turned in radians.</summary>
            public float Share, Light, Turn;
            /// <summary>How far grey clouds in them dim the sun, from 0 to 1.</summary>
            public float Dims;
            public bool FollowSun;
            /// <summary>Whether a photo has the colors of the middle of the day while the sun is high.</summary>
            public bool Daylight;
            /// <summary>True while the player looks at the game's own picture.</summary>
            public bool Hidden;
        }

        private class Picture
        {
            public string Key;
            public SkyFile File;
            /// <summary>Null until it is ready.</summary>
            public SkyMeasure Like;
            public RenderTexture Cube;
            public Job Search;
            public UnityWebRequest Request;
            /// <summary>Which of its files comes next.</summary>
            public int Part;
            public string Problem;
        }

        /// <summary>
        /// The picture for the day or for the night: the one that shows, and the one that is being read. Shown only changes in EveryFrame, right
        /// before Weight is worked out from it. The player can choose at any time, also between that and the drawing.
        /// </summary>
        private class Slot
        {
            public string Key = "", Problem;
            public Picture Shown, Coming;
            /// <summary>How much of it shows at this hour.</summary>
            public float Weight;
            public readonly int Cube, First;
            public readonly int[] Ids;

            public Slot(string name, int first)
            {
                First = first;
                Cube = Shader.PropertyToID(name);
                Ids = Array.ConvertAll<string, int>(new string[] { name + "Place", name + "Kind", name + "Clear", name + "Clouds", name + "High" }, Shader.PropertyToID);
            }
        }

        /// <summary>For the night: the game's own sky, whatever shows by day.</summary>
        public const string Living = "Living";

        private const CameraEvent When = CameraEvent.AfterSkybox;
        private const int Sides = 6, Below = 3;
        /// <summary>What the shaders are told about one picture, four numbers in each.</summary>
        public const int Numbers = 5;
        /// <summary>The average of the game's sky at noon with the recommended preset. When it is this bright, a picture looks as bright as in its file.</summary>
        private static readonly Color Noon = new Color(0.0685f, 0.1893f, 0.3636f);
        /// <summary>The light on clouds at night. The same as in the shader.</summary>
        private static readonly Color Moonlit = new Color(0.62f, 0.95f, 1.55f);
        private static readonly int FileId = Shader.PropertyToID("_File"), CubeId = Shader.PropertyToID("_Cube"), LayoutId = Shader.PropertyToID("_Layout"), SizeId = Shader.PropertyToID("_Size");
        private static readonly int AheadId = Shader.PropertyToID("_Ahead"), RightId = Shader.PropertyToID("_Right"), DownId = Shader.PropertyToID("_Down");
        private static readonly int ToMiddle = Shader.PropertyToID("_ToMiddle"), ToRight = Shader.PropertyToID("_ToRight"), ToTop = Shader.PropertyToID("_ToTop"), Seen = Shader.PropertyToID("_Seen");

        private readonly Material _draw;
        private readonly string[] _packs;
        private readonly string _own;
        private readonly Action<string> _log;
        private readonly Slot _day = new Slot("_CS1VDay", 0), _night = new Slot("_CS1VNight", Numbers);
        private Look _look;
        private bool _living, _told;
        private int _limit = 1024;
        private Mesh _screen;
        private CommandBuffer _buffer;
        private Camera _camera;

        /// <summary>What the shaders are told about both pictures, first the one for the day. All 0 while none shows.</summary>
        public readonly Vector4[] Told = new Vector4[2 * Numbers];
        /// <summary>Goes up when a picture is replaced.</summary>
        public int Version { get; private set; }
        /// <summary>How much of the game's own sky they cover now, how much of its stars they hide, and how much they dim the sun. All from 0 to 1.</summary>
        public float Covered { get; private set; }
        public float HidesStars { get; private set; }
        public float Dims { get; private set; }
        /// <summary>True while a picture is being read.</summary>
        public bool Busy { get { return _day.Coming != null || _night.Coming != null; } }
        /// <summary>Why the picture for the day or the night does not show, or null.</summary>
        public string Problem(bool night) { return (night ? _night : _day).Problem; }
        /// <summary>For tests: what the picture for the day or the night is like, or null while there is none.</summary>
        public SkyMeasure Measured(bool night) { Picture p = (night ? _night : _day).Shown; return p == null ? null : p.Like; }

        private Skies(Shader shader, string[] packs, string own, Action<string> log)
        {
            _draw = new Material(shader);
            _packs = packs;
            _own = own;
            _log = log;
        }

        /// <summary>Returns null when this does not run on this PC.</summary>
        /// <param name="packs">Folders that hold one folder for each mod.</param>
        /// <param name="own">The folder with the player's own pictures.</param>
        public static Skies Create(Shader shader, string[] packs, string own, Action<string> log)
        {
            bool works = shader != null && shader.isSupported && SystemInfo.supportsRenderToCubemap && SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.ARGBHalf);
            return works ? new Skies(shader, packs, own, log) : null;
        }

        /// <param name="day">The key of a picture, or empty for the game's own sky.</param>
        /// <param name="night">The key of a picture, Living, or empty for the same as by day.</param>
        /// <param name="limit">The most pixels that one side of the sky may have.</param>
        public void Show(string day, string night, Look look, int limit)
        {
            _look = look;
            _living = night == Living;
            bool other = limit != _limit;
            _limit = limit;
            Choose(_day, day, other);
            Choose(_night, _living || night == day ? "" : night, other);
        }

        /// <summary>Call when the player has new pictures. One that was missing can be there now.</summary>
        public void LookAgain()
        {
            foreach (Slot s in new Slot[] { _day, _night })
            {
                if (s.Problem == null || s.Coming != null) continue;
                s.Problem = null;
                s.Coming = new Picture { Key = s.Key };
            }
        }

        private void Choose(Slot s, string key, bool again)
        {
            if (key == s.Key && !(again && key.Length > 0)) return;
            s.Key = key;
            s.Problem = null;
            Drop(ref s.Coming);
            if (key.Length > 0 && (again || s.Shown == null || s.Shown.Key != key)) s.Coming = new Picture { Key = key };
        }

        /// <summary>Call every frame. Reads the pictures one after the other, each while the last one still shows.</summary>
        /// <param name="day">From 0 at night to 1 by day.</param>
        public void EveryFrame(float day)
        {
            PutAway(_day);
            PutAway(_night);
            if (!Read(_day)) Read(_night);
            bool hasDay = _day.Shown != null && !_look.Hidden, hasNight = _night.Shown != null && !_look.Hidden;
            _night.Weight = hasNight ? 1f - day : 0f;
            // It stays behind the picture for the night until that covers it.
            _day.Weight = !hasDay || _night.Weight == 1f ? 0f : hasNight || !_living ? 1f : day;
            Covered = HidesStars = Dims = 0f;
            Add(_day);
            Add(_night);
        }

        private void Add(Slot s)
        {
            if (s.Weight == 0f) return;
            float share = _look.Share * s.Weight;
            Covered = Mathf.Max(Covered, share);
            HidesStars = Mathf.Max(HidesStars, share * (OfNight(s.Shown) ? 1f : s.Shown.Like.Cover));
            Dims = Mathf.Max(Dims, share * s.Shown.Like.Even * _look.Dims);
        }

        /// <summary>When the player went back to the game's own sky.</summary>
        private void PutAway(Slot s)
        {
            if (s.Key.Length > 0 || s.Shown == null) return;
            Drop(ref s.Shown);
            Version++;
        }

        /// <summary>Returns true while there is something to read.</summary>
        private bool Read(Slot s)
        {
            // The graphics card forgets what it holds when it starts over.
            if (s.Coming == null && s.Shown != null && !s.Shown.Cube.IsCreated()) { Drop(ref s.Shown); s.Coming = new Picture { Key = s.Key }; }
            Picture p = s.Coming;
            if (p == null) return false;
            try { if (!Read(p)) return true; }
            catch (Exception e)
            {
                _log("The sky picture " + p.Key + " could not be read. " + e);
                p.Problem = Text.BrokenSky;
            }
            s.Coming = null;
            s.Problem = p.Problem == null ? null : string.Format(p.Problem, p.File == null ? SkyFiles.NameOf(p.Key) : p.File.Name);
            Drop(ref s.Shown);
            if (p.Problem == null) s.Shown = p; else Drop(ref p);
            Version++;
            return true;
        }

        /// <summary>Takes the next step. Returns true when the picture is ready or cannot be used.</summary>
        private bool Read(Picture p)
        {
            if (p.Search == null) p.Search = new Job(delegate { p.File = SkyFiles.Get(p.Key, _packs, _own, _log); });
            if (!p.Search.Done) return false;
            if (p.File == null)
            {
                if (p.Search.Problem != null) _log("The sky picture " + p.Key + " could not be found. " + p.Search.Problem);
                p.Problem = Text.MissingSky;
                return true;
            }
            string[] files = p.File.Files;
            if (p.Request == null)
            {
                // Unity reads the file and unpacks it beside the game.
                p.Request = new UnityWebRequest(SkyFiles.Address(files[p.Part]), "GET", new DownloadHandlerTexture(false), null);
                p.Request.Send();
                return false;
            }
            if (!p.Request.isDone) return false;
            Texture2D t = null;
            try
            {
                if (!string.IsNullOrEmpty(p.Request.error)) throw new IOException(p.Request.error);
                t = ((DownloadHandlerTexture)p.Request.downloadHandler).texture;
                // Unity makes a tiny picture of its own when it cannot read the file.
                if (t == null || t.width <= 8) { p.Problem = Text.BrokenSky; return true; }
                SkyLayout? layout = SkyFiles.LayoutOf(t.width, t.height, files.Length);
                if (layout == null) { p.Problem = Text.WrongSky; return true; }
                Draw(p, t, layout.Value);
            }
            finally
            {
                if (t != null) UnityEngine.Object.Destroy(t);
                p.Request.Dispose();
                p.Request = null;
            }
            // Nobody sees what is below the horizon, so that file is not needed.
            p.Part += p.Part + 1 == Below ? 2 : 1;
            if (p.Part < files.Length) return false;
            p.Cube.GenerateMips();
            p.Like = Measure(p);
            return true;
        }

        private void Draw(Picture p, Texture2D t, SkyLayout layout)
        {
            if (p.Cube == null)
            {
                int side = SkyFiles.SideOf(layout, t.width, _limit);
                p.Cube = new RenderTexture(side, side, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
                p.Cube.name = "CS1_Visuals sky";
                p.Cube.dimension = TextureDimension.Cube;
                p.Cube.useMipMap = true;
                p.Cube.autoGenerateMips = false;
                p.Cube.filterMode = FilterMode.Trilinear;
                p.Cube.Create();
            }
            t.wrapMode = layout == SkyLayout.Around || layout == SkyLayout.Above ? TextureWrapMode.Repeat : TextureWrapMode.Clamp;
            _draw.SetTexture(FileId, t);
            _draw.SetVector(LayoutId, new Vector4((int)layout, 0f, 1f / t.width, 1f / t.height));
            _draw.SetVector(SizeId, new Vector4(p.Cube.width, 0f, 0f, 0f));
            RenderTexture before = RenderTexture.active;
            bool colors = GL.sRGBWrite;
            GL.sRGBWrite = true;
            for (int side = 0; side < Sides; side++)
            {
                // What is below the horizon is the sky upside down.
                if (layout == SkyLayout.Sides && (side == Below ? Below - 1 : side) != p.Part) continue;
                _draw.SetVector(AheadId, Reflections.Ahead[side]);
                _draw.SetVector(RightId, Reflections.Right[side]);
                _draw.SetVector(DownId, Reflections.Down[side]);
                Graphics.SetRenderTarget(p.Cube, 0, (CubemapFace)side);
                Graphics.Blit(null, _draw, 0);
            }
            GL.sRGBWrite = colors;
            RenderTexture.active = before;
            _draw.SetTexture(FileId, null);
        }

        private SkyMeasure Measure(Picture p)
        {
            const int wide = 128, high = 32;
            _draw.SetTexture(CubeId, p.Cube);
            _draw.SetVector(SizeId, new Vector4(p.Cube.width, Copy(p.Cube, 32), 0f, 0f));
            RenderTexture small = RenderTexture.GetTemporary(wide, high, 0, RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Linear), before = RenderTexture.active;
            Texture2D read = new Texture2D(wide, high, TextureFormat.RGBAHalf, false, true);
            try
            {
                Graphics.SetRenderTarget(small);
                Graphics.Blit(null, _draw, 1);
                read.ReadPixels(new Rect(0, 0, wide, high), 0, 0, false);
                Color[] seen = read.GetPixels();
                float[] light = new float[3 * seen.Length];
                for (int i = 0; i < seen.Length; i++) { light[3 * i] = seen[i].r; light[3 * i + 1] = seen[i].g; light[3 * i + 2] = seen[i].b; }
                return SkyMeasure.Of(light, wide, high, p.File.Clouds);
            }
            finally
            {
                RenderTexture.active = before;
                RenderTexture.ReleaseTemporary(small);
                UnityEngine.Object.Destroy(read);
                _draw.SetTexture(CubeId, null);
            }
        }

        /// <summary>Which of the smaller copies of a picture is this many pixels wide.</summary>
        private static float Copy(RenderTexture cube, int wide) { return Mathf.Max(0f, Mathf.Log((float)cube.width / wide, 2f)); }

        /// <summary>Call right before the camera draws, when the game has told its shaders everything about this frame.</summary>
        /// <param name="plain">False while an information view is open. The sky is hidden then.</param>
        public void BeforeDrawing(Camera camera, Moment m, bool plain)
        {
            bool any = _day.Weight > 0f || _night.Weight > 0f;
            if (any)
            {
                Color sky = SkyNow.Read().Average();
                Work(_day, m, sky, 0f);
                // The moon is opposite the sun.
                Work(_night, m, sky, Mathf.PI);
            }
            else Array.Clear(Told, 0, Told.Length);
            if (any || _told) { Tell(_day); Tell(_night); }
            _told = any;
            if (!any || !plain || _look.Share == 0f || camera.clearFlags != CameraClearFlags.Skybox) { Detach(); return; }

            Transform t = camera.transform;
            float up = Mathf.Tan(camera.fieldOfView * 0.5f * Mathf.Deg2Rad);
            _draw.SetVector(ToMiddle, t.forward);
            _draw.SetVector(ToRight, t.right * (up * camera.aspect));
            _draw.SetVector(ToTop, t.up * up);
            _draw.SetFloat(Seen, _look.Share);
            if (_camera == camera) return;
            Detach();
            if (_buffer == null)
            {
                // One triangle that is larger than the screen.
                _screen = new Mesh { name = "CS1_Visuals sky", vertices = new Vector3[] { new Vector3(-1f, -1f, 0f), new Vector3(-1f, 3f, 0f), new Vector3(3f, -1f, 0f) }, triangles = new int[] { 0, 1, 2 } };
                _buffer = new CommandBuffer { name = "CS1_Visuals sky" };
                _buffer.DrawMesh(_screen, Matrix4x4.identity, _draw, 0, 2);
            }
            camera.AddCommandBuffer(When, _buffer);
            _camera = camera;
        }

        private void Detach()
        {
            if (_camera != null) _camera.RemoveCommandBuffer(When, _buffer);
            _camera = null;
        }

        private static bool OfNight(Picture p) { return !p.File.Clouds && (p.File.Night || p.Like.Mean < 0.01f); }

        /// <summary>Works out how bright a picture is now and in what color, and which way it is turned.</summary>
        /// <param name="opposite">How far the light it has to follow is from the sun.</param>
        private void Work(Slot s, Moment m, Color sky, float opposite)
        {
            if (s.Weight == 0f) { Array.Clear(Told, s.First, Numbers); return; }
            Picture p = s.Shown;
            float light = Bright(sky), share = light / Bright(Noon), slider = Mathf.Pow(2f, _look.Light), dusk = 1f - m.Day, turn = -_look.Turn;
            if (_look.FollowSun) turn += p.Like.Brightest - m.Turn - opposite;
            bool night = OfNight(p);
            // A photo of the night has its own light. All others follow the sun: low sun colors the clear sky a little and the clouds more.
            Color clear = night ? Color.white : Color.Lerp(Color.white, Tint(sky, Noon), 0.35f * m.Low);
            Color clouds = night ? Color.white : Color.Lerp(Color.white, Tint(m.Sun, m.Noon), 0.6f * m.Low * m.Day);
            float bright, more = 0f;
            Vector4 noon = Vector4.zero;
            if (night) bright = Mathf.Pow(light / p.Like.Mean, 0.8f);
            else if (p.File.Clouds)
            {
                bright = 2.6f * share;
                clouds = Color.Lerp(clouds, Moonlit * 0.35f, dusk);
                more = 2.5f * m.Day;
            }
            else
            {
                // Many photos are dark all over, or on the side away from a low sun, and their clouds are golden. That suits an evening, but not a city
                // with the sun high above it.
                float high = 1f - m.Low, lighter = Mathf.Pow(0.45f / p.Like.Mean, 0.6f + 0.2f * high);
                bright = lighter * share;
                noon = new Vector4(_look.Daylight ? high : 0f, slider, 1.4f * Bright(Noon) / lighter * high, 4f * light * slider);
            }
            Told[s.First] = new Vector4(Mathf.Cos(turn), Mathf.Sin(turn), bright * slider, s.Weight);
            Told[s.First + 1] = new Vector4(p.File.Clouds ? 1f : 0f, Copy(p.Cube, 4), Copy(p.Cube, Reflections.Size), 0f);
            Told[s.First + 2] = new Vector4(clear.r, clear.g, clear.b, night ? 0f : dusk);
            Told[s.First + 3] = new Vector4(clouds.r, clouds.g, clouds.b, more);
            Told[s.First + 4] = noon;
        }

        /// <summary>How a color differs from another one when both are as bright.</summary>
        private static Color Tint(Color c, Color from)
        {
            float bright = Bright(from) / Mathf.Max(Bright(c), 1e-6f);
            return new Color(c.r / Mathf.Max(from.r, 1e-6f) * bright, c.g / Mathf.Max(from.g, 1e-6f) * bright, c.b / Mathf.Max(from.b, 1e-6f) * bright);
        }

        private static float Bright(Color c) { return SkyMeasure.Bright(c.r, c.g, c.b); }

        private void Tell(Slot s)
        {
            for (int i = 0; i < Numbers; i++) Shader.SetGlobalVector(s.Ids[i], Told[s.First + i]);
            if (s.Shown != null) Shader.SetGlobalTexture(s.Cube, s.Shown.Cube);
        }

        public void Remove()
        {
            Detach();
            Drop(ref _day.Coming); Drop(ref _day.Shown); Drop(ref _night.Coming); Drop(ref _night.Shown);
            Array.Clear(Told, 0, Told.Length);
            Tell(_day); Tell(_night);
            if (_buffer != null) _buffer.Release();
            if (_screen != null) UnityEngine.Object.Destroy(_screen);
            UnityEngine.Object.Destroy(_draw);
        }

        private static void Drop(ref Picture p)
        {
            if (p == null) return;
            if (p.Request != null) p.Request.Dispose();
            if (p.Cube != null) { p.Cube.Release(); UnityEngine.Object.Destroy(p.Cube); }
            p = null;
        }
    }
}
