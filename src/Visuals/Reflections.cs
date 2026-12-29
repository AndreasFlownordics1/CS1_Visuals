using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace CS1Visuals
{
    /// <summary>
    /// Water, windows and wet streets mirror one picture that the game loads with the map: a sunset over a city, also at noon, at night and in
    /// rain. This gives them the sky, the clouds and the light of the moment instead. Water can have a second picture that is dark straight above
    /// and bright at the horizon, as real water mirrors. It draws one side of them in a frame, and none while nothing changes. Knows nothing about
    /// the game, so tests/shaders can run it.
    /// </summary>
    public class Reflections
    {
        /// <summary>What there is to mirror right now. All light is that on a white surface, in linear light.</summary>
        public struct Scene
        {
            public Color Sun, Moon, Above, Side, Below;
            public Vector3 ToSun, ToMoon;
            /// <summary>From 0 by day to 1 at night, and see Air.Amount for the haze.</summary>
            public float Night, Haze;
            /// <summary>How far the camera sees, in meters.</summary>
            public float Far;
            public bool Snow;
            /// <summary>The material of the clouds, or null when there are none.</summary>
            public Material Clouds;
            /// <summary>The player's pictures of a sky, or null when they do not run on this PC.</summary>
            public Skies Pictures;
        }

        internal const int Size = 512;
        private const int Sides = 6;
        /// <summary>A change this many times the smallest one that counts is no longer drawn side by side, because it would show.</summary>
        private const float Jump = 8f;
        // Each side as the graphics card lays it out: straight ahead, and to the right and down in the picture.
        internal static readonly Vector3[] Ahead = { Vector3.right, Vector3.left, Vector3.up, Vector3.down, Vector3.forward, Vector3.back };
        internal static readonly Vector3[] Right = { Vector3.back, Vector3.forward, Vector3.right, Vector3.right, Vector3.right, Vector3.left };
        internal static readonly Vector3[] Down = { Vector3.down, Vector3.down, Vector3.forward, Vector3.back, Vector3.down, Vector3.down };

        // What the game tells its shaders about the sky and the haze.
        private static readonly int[] Sky = Ids("_BetaR", "_BetaM", "_MieConst", "_MiePhase_g", "_SunDir", "_SkyMultiplier", "_NightZenithColor", "_NightHorizonColor", "_ColorCorrection", "_FogParams1");
        /// <summary>The third number is one divided by how high the haze reaches into the sky.</summary>
        private static readonly int HazeTop = Shader.PropertyToID("_FogPollutionParams");
        // What its clouds are made of. The first ones change all the time.
        private static readonly int Cover = Shader.PropertyToID("_Coverage"), Place = Shader.PropertyToID("_CloudPosition"), Tiling = Shader.PropertyToID("_NoiseTiling");
        private static readonly int[] CloudColors = Ids("_ColorFromLight", "_ColorFromSky", "_SunDirection");
        private static readonly int[] CloudVectors = Ids("_AmplitudeFactor", "_FrequencyFactor", "_PlanetTangent", "_PlanetBiTangent");
        private static readonly int[] CloudNumbers = Ids("_NoiseOctavesCount", "_NormalAmplitude", "_Smoothness");
        private static readonly int[] CloudTextures = Ids("_Noise0", "_Noise1", "_Noise2", "_Noise3");
        private static readonly int Everywhere = Shader.PropertyToID("_EnvironmentCubemap"), Before = Shader.PropertyToID("_Before");
        private static readonly int AheadId = Shader.PropertyToID("_Ahead"), RightId = Shader.PropertyToID("_Right"), DownId = Shader.PropertyToID("_Down");
        private static readonly int Sunlight = Shader.PropertyToID("_Sunlight"), ToSun = Shader.PropertyToID("_ToSun"), Moonlight = Shader.PropertyToID("_Moonlight"), ToMoon = Shader.PropertyToID("_ToMoon");
        private static readonly int Above = Shader.PropertyToID("_Above"), Side = Shader.PropertyToID("_Side"), Below = Shader.PropertyToID("_Below");
        private static readonly int Night = Shader.PropertyToID("_Night"), Haze = Shader.PropertyToID("_Haze"), Snow = Shader.PropertyToID("_Snow"), Far = Shader.PropertyToID("_Far");
        private static readonly int SizeId = Shader.PropertyToID("_Size"), CloudsId = Shader.PropertyToID("_Clouds"), Share = Shader.PropertyToID("_Share"), Strength = Shader.PropertyToID("_Strength"), OnWaterId = Shader.PropertyToID("_OnWater");

        private readonly Material _draw;
        /// <summary>The game's picture, ours, and ours for water.</summary>
        private Texture _game;
        private RenderTexture _own, _water;
        private float _share, _strength = 1f, _real, _onWater = 1f;
        /// <summary>The side that comes next, or 0 between two rounds.</summary>
        private int _side;
        private bool _all, _known;
        // Every number that decides what the picture looks like: now, in the picture we have, and how large a change has to be to count.
        private readonly float[] _now = new float[128], _drawn = new float[128], _step = new float[128];
        private int _count;

        /// <summary>For the picture test: draws a side in every frame, also when nothing changes.</summary>
        public bool Always;
        /// <summary>How many sides were drawn so far. The same side for water does not count again.</summary>
        public int Drawn { get; private set; }
        /// <summary>What everything mirrors now, or null while that is the game's own picture.</summary>
        public RenderTexture Picture { get { return On ? _own : null; } }
        /// <summary>What water alone mirrors, or null while that is the same as for everything else.</summary>
        public RenderTexture Water { get { return OnWater ? _water : null; } }
        private bool On { get { return _share > 0f || _strength != 1f; } }
        /// <summary>The strength is that of windows and streets, so with another one than the game's own water needs its own picture too.</summary>
        private bool OnWater { get { return _real > 0f || _onWater != 1f || _strength != 1f; } }

        private Reflections(Shader shader)
        {
            _draw = new Material(shader);
            _draw.SetFloat(SizeId, Size);
        }

        /// <summary>Returns null when this does not run on this PC.</summary>
        public static Reflections Create(Shader shader)
        {
            bool works = shader != null && shader.isSupported && SystemInfo.supportsRenderToCubemap && SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.ARGBHalf);
            return works ? new Reflections(shader) : null;
        }

        private static int[] Ids(params string[] names) { return Array.ConvertAll<string, int>(names, Shader.PropertyToID); }

        /// <param name="share">From 0 for the game's own picture to 1 for ours.</param>
        /// <param name="strength">How bright it is, 1 for the game's own.</param>
        /// <param name="real">From 0 for water that mirrors as much from all sides, which is how the game makes it, to 1 for real water.</param>
        /// <param name="onWater">How bright the picture is on water.</param>
        public void Show(float share, float strength, float real, float onWater)
        {
            if (share == _share && strength == _strength && real == _real && onWater == _onWater) return;
            _share = share;
            _strength = strength;
            _real = real;
            _onWater = onWater;
            _all = true;
            if (!On) GiveBack();
        }

        /// <summary>Call right before the main camera draws, when the game has told its shaders everything about this frame.</summary>
        public void BeforeDrawing(Scene s)
        {
            if (!On && !OnWater) return;
            Texture shown = Shader.GetGlobalTexture(Everywhere);
            bool ours = _own != null && shown == _own;
            if (!ours && (!_known || shown != _game))
            {
                // The game sets its picture once, when a map loads. Another mod can bring its own later.
                _known = true;
                _game = shown;
                _draw.SetTexture(Before, shown);
                _all = true;
            }
            if (On) Ready(ref _own, "CS1_Visuals reflections");
            if (OnWater) Ready(ref _water, "CS1_Visuals reflections on water");
            if (On && !ours) Shader.SetGlobalTexture(Everywhere, _own);

            Collect(s);
            bool jump = _all || Changed(Jump);
            if (!jump && _side == 0 && !Always && !Changed(1f)) return;
            if (jump) _side = 0;
            if (_side == 0) Array.Copy(_now, _drawn, _count);
            Prepare(s);
            RenderTexture before = RenderTexture.active;
            int last = jump ? Sides : _side + 1;
            for (; _side < last; _side++)
            {
                _draw.SetVector(AheadId, Ahead[_side]);
                _draw.SetVector(RightId, Right[_side]);
                _draw.SetVector(DownId, Down[_side]);
                if (On) DrawSide(_own, 0);
                if (OnWater) DrawSide(_water, 1);
                Drawn++;
            }
            RenderTexture.active = before;
            if (_side == Sides)
            {
                if (On) _own.GenerateMips();
                if (OnWater) _water.GenerateMips();
                _side = 0;
            }
            _all = false;
        }

        private void Ready(ref RenderTexture t, string name)
        {
            if (t == null)
            {
                t = new RenderTexture(Size, Size, 0, RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Linear);
                t.name = name;
                t.dimension = TextureDimension.Cube;
                t.useMipMap = true;
                t.autoGenerateMips = false;
                t.filterMode = FilterMode.Trilinear;
            }
            // Its content is lost when the graphics card starts over.
            if (t.IsCreated()) return;
            t.Create();
            _all = true;
        }

        private void DrawSide(RenderTexture t, int pass)
        {
            Graphics.SetRenderTarget(t, 0, (CubemapFace)_side);
            Graphics.Blit(null, _draw, pass);
        }

        public void Remove()
        {
            _share = _real = 0f;
            _strength = _onWater = 1f;
            GiveBack();
            Drop(ref _own);
            Drop(ref _water);
            UnityEngine.Object.Destroy(_draw);
        }

        private static void Drop(ref RenderTexture t)
        {
            if (t != null) { t.Release(); UnityEngine.Object.Destroy(t); }
            t = null;
        }

        private void GiveBack() { if (_own != null && Shader.GetGlobalTexture(Everywhere) == _own) Shader.SetGlobalTexture(Everywhere, _game); }

        /// <summary>For the picture test: what is to the right, to the left and above, and under these what is below, ahead and behind.</summary>
        /// <param name="cube">Picture or Water.</param>
        public static Texture2D Sheet(RenderTexture cube)
        {
            Texture2D all = new Texture2D(3 * Size, 2 * Size, TextureFormat.RGB24, false), one = new Texture2D(Size, Size, TextureFormat.RGBAHalf, false, true);
            RenderTexture before = RenderTexture.active;
            for (int side = 0; side < Sides; side++)
            {
                Graphics.SetRenderTarget(cube, 0, (CubemapFace)side);
                one.ReadPixels(new Rect(0, 0, Size, Size), 0, 0, false);
                Color[] p = one.GetPixels(), shown = new Color[p.Length];
                // They are stored upside down.
                for (int i = 0; i < p.Length; i++) shown[(Size - 1 - i / Size) * Size + i % Size] = p[i].gamma;
                all.SetPixels(side % 3 * Size, (1 - side / 3) * Size, Size, Size, shown);
            }
            RenderTexture.active = before;
            all.Apply(false);
            UnityEngine.Object.Destroy(one);
            return all;
        }

        /// <summary>Collects every number that decides what the picture looks like.</summary>
        private void Collect(Scene s)
        {
            _count = 0;
            for (int i = 0; i < Sky.Length; i++) Add(Shader.GetGlobalVector(Sky[i]));
            float top = Shader.GetGlobalVector(HazeTop).z;
            Add(top, 0.02f * top + 1e-7f);
            Add(s.Sun); Add(s.Moon); Add(s.Above); Add(s.Side); Add(s.Below);
            Add(s.ToSun); Add(s.ToMoon);
            Add(s.Night, 0.02f); Add(s.Haze, 0.02f);
            if (s.Pictures != null)
            {
                foreach (Vector4 v in s.Pictures.Told) { Add(v); Add(v.w, 0.02f); }
                Add(s.Pictures.Version, 0.1f);
            }
            if (s.Clouds == null) { Add(0f, 0.01f); return; }
            Add(1f, 0.01f);
            Add(s.Clouds.GetFloat(Cover), 0.01f);
            for (int i = 0; i < CloudColors.Length; i++) Add(s.Clouds.GetVector(CloudColors[i]));
            // The first two move all clouds, and the last two only change their finer shapes.
            Vector4 p = s.Clouds.GetVector(Place);
            float move = 0.006f * s.Clouds.GetFloat(Tiling);
            Add(p.x, move); Add(p.y, move); Add(p.z, 4f * move); Add(p.w, 4f * move);
        }

        /// <summary>A color or a direction. A change of one part in a hundred of its largest number counts.</summary>
        private void Add(Vector4 v)
        {
            float step = 0.01f * Mathf.Max(Mathf.Max(Mathf.Abs(v.x), Mathf.Abs(v.y)), Mathf.Max(Mathf.Abs(v.z), 1e-3f));
            Add(v.x, step); Add(v.y, step); Add(v.z, step);
        }

        private void Add(float value, float step)
        {
            _step[_count] = step;
            _now[_count++] = value;
        }

        /// <param name="times">How many times the smallest change that counts.</param>
        private bool Changed(float times)
        {
            for (int i = 0; i < _count; i++) if (Mathf.Abs(_now[i] - _drawn[i]) > times * _step[i]) return true;
            return false;
        }

        private void Prepare(Scene s)
        {
            _draw.SetVector(Sunlight, s.Sun); _draw.SetVector(ToSun, s.ToSun);
            _draw.SetVector(Moonlight, s.Moon); _draw.SetVector(ToMoon, s.ToMoon);
            _draw.SetVector(Above, s.Above); _draw.SetVector(Side, s.Side); _draw.SetVector(Below, s.Below);
            _draw.SetFloat(Night, s.Night); _draw.SetFloat(Haze, s.Haze); _draw.SetFloat(Snow, s.Snow ? 1f : 0f); _draw.SetFloat(Far, s.Far);
            _draw.SetFloat(Share, _share); _draw.SetFloat(Strength, _strength);
            _draw.SetVector(OnWaterId, new Vector4(_real, _onWater, 0f, 0f));
            _draw.SetFloat(CloudsId, s.Clouds == null ? 0f : 1f);
            if (s.Clouds == null) return;
            _draw.SetFloat(Cover, s.Clouds.GetFloat(Cover));
            _draw.SetFloat(Tiling, s.Clouds.GetFloat(Tiling));
            _draw.SetVector(Place, s.Clouds.GetVector(Place));
            foreach (int id in CloudColors) _draw.SetVector(id, s.Clouds.GetVector(id));
            foreach (int id in CloudVectors) _draw.SetVector(id, s.Clouds.GetVector(id));
            foreach (int id in CloudNumbers) _draw.SetFloat(id, s.Clouds.GetFloat(id));
            foreach (int id in CloudTextures) _draw.SetTexture(id, s.Clouds.GetTexture(id));
        }
    }
}
