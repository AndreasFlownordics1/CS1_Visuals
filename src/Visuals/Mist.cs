using UnityEngine;

namespace CS1Visuals
{
    /// <summary>
    /// The game's haze grows with distance through a 3D texture of soft patches, and that one is too weak for real fog. This makes
    /// a small copy with any strength for the same place in FogProperties, so haze and fog grow evenly instead of starting at a line.
    /// </summary>
    public class Mist
    {
        private const int Size = 32;
        // Only a float format can hold the values above 1 that fog needs.
        private const TextureFormat Format = TextureFormat.RGBAHalf;

        private readonly Texture3D _game;
        private float[] _patches;
        private Color[] _pixels;
        private Texture3D _own;
        private float _amount;
        private bool _failed;

        public Mist(Texture3D game) { _game = game; }

        /// <summary>For the test report.</summary>
        public string State { get { return _failed ? "the game's own, it could not be read" : _own == null ? "the game's own" : "ours"; } }

        /// <summary>A texture with this much haze, or the game's own when that is enough or nothing else works.</summary>
        public Texture3D Get(float amount)
        {
            if (_failed || Mathf.Abs(amount - Air.Game) < 0.001f) return _game;
            if (_own != null && Mathf.Abs(amount - _amount) < 0.001f) return _own;
            if (_patches == null && !ReadPatches()) { _failed = true; return _game; }
            if (_own == null)
            {
                _own = new Texture3D(Size, Size, Size, Format, false);
                _own.name = "CS1_Visuals mist";
                _own.wrapMode = TextureWrapMode.Repeat;
                _own.filterMode = FilterMode.Bilinear;
            }
            // Thick fog is more even than thin haze.
            float uneven = 1f / (1f + Mathf.Max(0f, amount - Air.Game));
            if (_pixels == null) _pixels = new Color[_patches.Length];
            Color[] pixels = _pixels;
            for (int i = 0; i < pixels.Length; i++)
            {
                float v = amount * (1f + (_patches[i] - 1f) * uneven);
                pixels[i] = new Color(v, v, v, v);
            }
            _own.SetPixels(pixels);
            _own.Apply(false);
            _amount = amount;
            return _own;
        }

        public void Destroy()
        {
            if (_own != null) Object.Destroy(_own);
            _own = null;
        }

        /// <summary>Shrinks the game's patches, which are large enough to survive it, and makes their average 1.</summary>
        private bool ReadPatches()
        {
            int wide = _game == null ? 0 : _game.width, step = wide / Size;
            if (step == 0 || wide % Size != 0 || _game.height != wide || _game.depth != wide || !SystemInfo.SupportsTextureFormat(Format)) return false;
            Color32[] all;
            try { all = _game.GetPixels32(); }
            catch (UnityException e) { Mod.Log("The haze texture could not be read, so thick haze is not possible. " + e.Message); return false; }
            float[] sums = new float[Size * Size * Size];
            float total = 0f;
            int at = 0;
            for (int z = 0; z < wide; z++)
                for (int y = 0; y < wide; y++)
                {
                    int row = (y / step + z / step * Size) * Size;
                    for (int x = 0; x < wide; x++) { float v = all[at++].r; sums[row + x / step] += v; total += v; }
                }
            if (total <= 0f) return false;
            float mean = total / sums.Length;
            for (int i = 0; i < sums.Length; i++) sums[i] /= mean;
            _patches = sums;
            return true;
        }
    }
}
