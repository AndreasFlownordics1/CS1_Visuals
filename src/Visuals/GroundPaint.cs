using UnityEngine;
using UnityEngine.Rendering;

namespace CS1Visuals
{
    /// <summary>
    /// Paints textures for the ground on the graphics card, with shaders/Ground.shader: our own, or one from the game or a map theme that shall
    /// look a little different. Knows nothing about the game, so tests/shaders can run it.
    /// </summary>
    public class GroundPaint
    {
        /// <summary>What to paint. Given is a texture from the game or a theme, the others are made from noise alone.</summary>
        public const int Given = 0, Grass = 1, Earth = 2, Gravel = 3, Paving = 4, Road = 5;
        private const int Half = 6, Store = 7;

        public struct Look
        {
            /// <summary>1 is as it is. 0 has no detail or no patches.</summary>
            public float Detail, Variety, Light;
            /// <summary>From -1 for fresh green to 1 for dry grass.</summary>
            public float Dry;
            /// <summary>For a texture with patches of its own: 1 takes them away, and -1 makes them twice as strong.</summary>
            public float Even;
            /// <summary>Takes strong colors out of a given texture.</summary>
            public bool Calm;

            public static Look Plain { get { return new Look { Detail = 1f, Light = 1f }; } }

            public bool Same(Look o) { return Detail == o.Detail && Variety == o.Variety && Light == o.Light && Dry == o.Dry && Even == o.Even && Calm == o.Calm; }
        }

        private readonly Material _material;
        private readonly int _look = Shader.PropertyToID("_CS1VLook"), _tone = Shader.PropertyToID("_CS1VTone"), _tile = Shader.PropertyToID("_CS1VTile");
        private readonly int _mean = Shader.PropertyToID("_CS1VMean"), _large = Shader.PropertyToID("_CS1VLarge"), _keep = Shader.PropertyToID("_CS1VKeep");

        private GroundPaint(Shader shader) { _material = new Material(shader); }

        /// <summary>Returns null when the shader is missing or does not run on this PC.</summary>
        public static GroundPaint Create(Shader shader)
        {
            bool works = shader != null && shader.isSupported && (SystemInfo.copyTextureSupport & CopyTextureSupport.Basic) != 0
                && SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.ARGBHalf);
            return works ? new GroundPaint(shader) : null;
        }

        /// <summary>How wide our own ground is in the city, in meters. The game lays asphalt out in pieces of 16 meters.</summary>
        public static float Meters(int kind) { return kind == Grass ? 128f : kind == Earth ? 64f : kind == Road ? 16f : 32f; }

        /// <summary>
        /// How many times a given texture lies side by side in the painted one: as often as fits without losing detail, and more if it takes
        /// that to fill a piece of ground large enough for its pattern not to be seen again and again.
        /// </summary>
        /// <param name="often">How often the given texture is laid out per meter.</param>
        public static int Copies(int width, int size, float often) { return Mathf.Clamp(Mathf.Max(size / Mathf.Max(1, width), Mathf.CeilToInt(size / 64f * often)), 1, 4); }

        /// <param name="old">What was painted before, or null. It is used again when it has the right size.</param>
        /// <param name="source">The texture from the game or the theme. Our own ground takes only its average color from it.</param>
        /// <param name="copies">See Copies. 1 leaves the pattern as it is.</param>
        public RenderTexture Paint(RenderTexture old, int kind, int size, Texture source, int copies, Look look)
        {
            RenderTexture t = old;
            if (t == null || t.width != size)
            {
                t = new RenderTexture(size, size, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
                t.name = "CS1_Visuals ground";
                t.useMipMap = true;
                t.autoGenerateMips = false;
                t.wrapMode = TextureWrapMode.Repeat;
                t.filterMode = FilterMode.Trilinear;
                t.anisoLevel = 8;
            }
            _material.SetVector(_look, new Vector4(size, look.Detail, look.Variety, look.Dry));
            _material.SetVector(_tone, new Vector4(look.Light, look.Light, look.Light, look.Calm ? 1f : 0f));
            float smaller = source == null ? 0f : Mathf.Max(0f, Mathf.Log(source.width * (float)copies / size, 2f));
            _material.SetVector(_tile, new Vector4(copies, smaller, copies > 1 ? 1f : 0f, 0f));
            RenderTexture active = RenderTexture.active;
            bool srgb = GL.sRGBWrite;
            // Outside a camera Unity would write plain light into a texture that is read as colors.
            try
            {
                GL.sRGBWrite = true;
                Graphics.Blit(source, t, _material, kind);
                MakeSmaller(t, 1f - look.Even);
            }
            catch
            {
                if (old != t) Remove(t);
                throw;
            }
            finally { RenderTexture.active = active; GL.sRGBWrite = srgb; }
            if (old != t) Remove(old);
            return t;
        }

        /// <summary>
        /// How much of its large patches a copy keeps. The copy the graphics card picks is about as wide as the texture looks on the screen, so
        /// a narrow one means that many of them lie side by side.
        /// </summary>
        public static float Keep(int width, int lines) { return Mathf.Pow(Mathf.Clamp01((Mathf.Log(width * 2160f / Mathf.Max(480, lines), 2f) - 6f) / 5f), 1.3f); }

        /// <param name="patches">How strong the large patches are in the end. 1 leaves the texture itself as it is.</param>
        private void MakeSmaller(RenderTexture t, float patches)
        {
            int levels = 0;
            while (t.width >> levels > 1) levels++;
            RenderTexture[] copies = new RenderTexture[levels + 1];
            copies[0] = t;
            // A texture cannot be read while one of its own copies is drawn, so each is made beside it first.
            try
            {
                for (int i = 1; i <= levels; i++)
                {
                    copies[i] = Beside(t.width >> i, RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Linear);
                    Graphics.Blit(copies[i - 1], copies[i], _material, Half);
                }
                _material.SetTexture(_mean, copies[levels]);
                _material.SetTexture(_large, copies[Mathf.Max(1, levels - 6)]);
                for (int i = patches == 1f ? 1 : 0; i <= levels; i++)
                {
                    RenderTexture stored = Beside(t.width >> i, t.format, RenderTextureReadWrite.sRGB);
                    try
                    {
                        _material.SetFloat(_keep, i == 0 ? patches : patches * Keep(t.width >> i, Screen.height));
                        Graphics.Blit(copies[i], stored, _material, Store);
                        Graphics.CopyTexture(stored, 0, 0, t, 0, i);
                    }
                    finally { RenderTexture.ReleaseTemporary(stored); }
                }
            }
            finally
            {
                _material.SetTexture(_mean, null);
                _material.SetTexture(_large, null);
                for (int i = 1; i <= levels; i++) if (copies[i] != null) RenderTexture.ReleaseTemporary(copies[i]);
            }
        }

        private static RenderTexture Beside(int size, RenderTextureFormat format, RenderTextureReadWrite mode)
        {
            RenderTexture t = RenderTexture.GetTemporary(size, size, 0, format, mode);
            t.filterMode = FilterMode.Bilinear;
            t.wrapMode = TextureWrapMode.Repeat;
            return t;
        }

        public void Destroy() { Object.Destroy(_material); }

        public static void Remove(RenderTexture t)
        {
            if (t == null) return;
            t.Release();
            Object.Destroy(t);
        }
    }
}
