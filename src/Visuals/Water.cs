using UnityEngine;

namespace CS1Visuals
{
    /// <summary>
    /// The game draws all open water with one material. This puts a copy in its place that can mirror a picture of its own, glitter more and have
    /// other colors, waves and foam. The game's own is never changed, so putting it back undoes everything. The info views have another material
    /// for water and keep their colors. Knows nothing about the game except the names in its shader, so tests/shaders can run it.
    /// </summary>
    public class Water
    {
        /// <summary>1 means "as it is", except for Real, Blue, Light and Clear where 0 does. See WaterTone for the colors.</summary>
        public struct Sliders
        {
            public float Real, Glitter, Blue, Light, Clear, Dirt, Waves, Foam;

            public static Sliders Neutral { get { return new Sliders { Glitter = 1f, Dirt = 1f, Waves = 1f, Foam = 1f }; } }
        }

        private const int Clean = 0, Dirty = 1, Under = 2, WavePass = 0, FoamPass = 1;
        private static readonly int[] Colors = { Shader.PropertyToID("_WaterColorClean"), Shader.PropertyToID("_WaterColorDirty"), Shader.PropertyToID("_WaterColorUnder") };
        private static readonly int Mirrored = Shader.PropertyToID("_EnvironmentCubemap"), Glitter = Shader.PropertyToID("_SpecColor");
        private static readonly int WaveMap = Shader.PropertyToID("_WaterNormal"), FoamMap = Shader.PropertyToID("_WaterFoam"), Strength = Shader.PropertyToID("_CS1VStrength");

        private readonly Material _paint;
        /// <summary>The game's material, and our copy of it.</summary>
        private Material _game, _own;
        private Sliders _sliders = Sliders.Neutral;
        private bool _neutral = true, _changed;
        private int _largest;
        /// <summary>What the map or its theme has for all shaders, which can change at any time.</summary>
        private readonly Vector4[] _colors = new Vector4[Colors.Length];
        private Texture _waves, _foam;
        /// <summary>What our copy mirrors.</summary>
        private Texture _picture;
        private RenderTexture _ownWaves, _ownFoam;

        /// <param name="shader">Our own, or null. Without it the waves and the foam stay as they are.</param>
        public Water(Shader shader) { if (shader != null && shader.isSupported) _paint = new Material(shader); }

        /// <summary>Whether the sliders for waves and foam work on this PC.</summary>
        public bool CanPaint { get { return _paint != null; } }

        /// <param name="largest">How wide waves and foam may be, in pixels.</param>
        public void Set(Sliders sliders, int largest)
        {
            if (sliders.Equals(_sliders) && largest == _largest) return;
            _sliders = sliders;
            _largest = largest;
            _neutral = sliders.Equals(Sliders.Neutral);
            _changed = true;
        }

        /// <summary>Call in every frame.</summary>
        /// <param name="drawn">The material the game draws its water with.</param>
        /// <param name="picture">What the water mirrors, or null for the same as everything else.</param>
        public void EveryFrame(ref Material drawn, Texture picture)
        {
            if (drawn == null) return;
            if (_neutral && picture == null) { GiveBack(ref drawn); return; }
            if (drawn != _own && drawn != _game)
            {
                // The first time, or another mod has put its own there.
                Drop(ref _own);
                _game = drawn;
            }
            if (_own == null)
            {
                _own = new Material(_game);
                _own.name = "CS1_Visuals water";
                _picture = null;
                _changed = true;
            }
            for (int i = 0; i < Colors.Length; i++)
            {
                Vector4 now = Shader.GetGlobalVector(Colors[i]);
                if (now == _colors[i]) continue;
                _colors[i] = now;
                _changed = true;
            }
            Follow(WaveMap, ref _waves);
            Follow(FoamMap, ref _foam);
            // The graphics card can lose what was painted.
            if (_ownWaves != null && !_ownWaves.IsCreated() || _ownFoam != null && !_ownFoam.IsCreated()) _changed = true;
            if (_changed) Fill();
            // A value that a material once had cannot be taken away again, so without a picture of its own it gets that of everything else.
            if (picture == null) picture = Shader.GetGlobalTexture(Mirrored);
            if (picture != _picture) { _own.SetTexture(Mirrored, picture); _picture = picture; }
            drawn = _own;
        }

        private void Follow(int map, ref Texture known)
        {
            Texture now = Shader.GetGlobalTexture(map);
            if (now == known) return;
            known = now;
            _changed = true;
        }

        private void Fill()
        {
            _changed = false;
            Vector4 clean = _colors[Clean], dirty = _colors[Dirty], under = _colors[Under];
            for (int k = 0; k < 3; k++)
            {
                clean[k] = WaterTone.Clean(k, clean[k], _sliders.Real, _sliders.Blue, _sliders.Light);
                dirty[k] = WaterTone.Dirty(k, dirty[k], clean[k], _sliders.Real, _sliders.Light, _sliders.Dirt);
                under[k] = WaterTone.Below(under[k], _sliders.Clear);
            }
            _own.SetVector(Colors[Clean], clean);
            _own.SetVector(Colors[Dirty], dirty);
            _own.SetVector(Colors[Under], under);
            Color glitter = _game.GetColor(Glitter);
            Color more = (glitter.linear * _sliders.Glitter).gamma;
            more.a = glitter.a;
            _own.SetColor(Glitter, more);
            _own.SetTexture(WaveMap, Paint(ref _ownWaves, _waves, WavePass, _sliders.Waves));
            _own.SetTexture(FoamMap, Paint(ref _ownFoam, _foam, FoamPass, _sliders.Foam));
        }

        /// <summary>Gives the source itself where nothing about it changes.</summary>
        private Texture Paint(ref RenderTexture painted, Texture source, int pass, float strength)
        {
            if (strength == 1f || source == null || _paint == null) { Drop(ref painted); return source; }
            int size = Mathf.Clamp(Mathf.ClosestPowerOfTwo(source.width), 64, _largest);
            if (painted != null && painted.width != size) Drop(ref painted);
            if (painted == null)
            {
                // Plain numbers, not colors.
                painted = new RenderTexture(size, size, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear);
                painted.name = "CS1_Visuals water";
                painted.useMipMap = true;
                painted.autoGenerateMips = false;
                painted.wrapMode = TextureWrapMode.Repeat;
                painted.filterMode = FilterMode.Trilinear;
                painted.anisoLevel = 8;
            }
            _paint.SetFloat(Strength, strength);
            RenderTexture active = RenderTexture.active;
            bool srgb = GL.sRGBWrite;
            GL.sRGBWrite = false;
            Graphics.Blit(source, painted, _paint, pass);
            GL.sRGBWrite = srgb;
            RenderTexture.active = active;
            painted.GenerateMips();
            return painted;
        }

        private void GiveBack(ref Material drawn) { if (_own != null && drawn == _own) drawn = _game; }

        private static void Drop(ref RenderTexture t)
        {
            if (t != null) { t.Release(); Object.Destroy(t); }
            t = null;
        }

        private static void Drop(ref Material m)
        {
            if (m != null) Object.Destroy(m);
            m = null;
        }

        /// <summary>Gives the game its own water back.</summary>
        /// <param name="drawn">See EveryFrame.</param>
        public void Remove(ref Material drawn)
        {
            GiveBack(ref drawn);
            Drop(ref _own);
            Drop(ref _ownWaves);
            Drop(ref _ownFoam);
            if (_paint != null) Object.Destroy(_paint);
        }
    }
}
