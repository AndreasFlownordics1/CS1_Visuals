using UnityEngine;
using UnityEngine.Rendering;

namespace CS1Visuals
{
    /// <summary>
    /// Keeps the color of districts off the sky. The game draws the lines around them wider the farther away they are, and from about 11 km on
    /// there is nothing but line, so the whole sky turns grey. Here the game's material sees a depth in which nothing is that far away.
    /// </summary>
    public class DistrictLines
    {
        private const float Farthest = 11000f;
        private const CameraEvent When = CameraEvent.BeforeImageEffectsOpaque;
        private static readonly int Depth = Shader.PropertyToID("_CameraDepthTexture"), Limit = Shader.PropertyToID("_CS1VFarthest");

        private readonly Camera _camera;
        private readonly Material _shorten;
        private Material _game, _own;
        private RenderTexture _depth;
        private CommandBuffer _work;

        private DistrictLines(Camera camera, Shader shader)
        {
            _camera = camera;
            _shorten = new Material(shader);
            _shorten.SetFloat(Limit, Farthest);
        }

        /// <summary>Gives null when it cannot run on this PC. Then the sky turns grey as it does in the game.</summary>
        public static DistrictLines Create(Camera camera, Shader shader)
        {
            bool works = camera != null && shader != null && shader.isSupported && SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.RFloat);
            return works ? new DistrictLines(camera, shader) : null;
        }

        /// <summary>Call when the game begins to show districts.</summary>
        /// <param name="areas">What the game draws them with.</param>
        public void Begin(ref Material areas)
        {
            if (areas == null || areas == _own) return;
            Clear();
            _game = areas;
            _own = new Material(areas) { name = "CS1_Visuals districts" };
            areas = _own;
        }

        /// <summary>Call before the city is drawn, as long as the game shows districts.</summary>
        public void BeforeDrawing()
        {
            if (_own == null) return;
            int wide = _camera.pixelWidth, high = _camera.pixelHeight;
            if (_depth != null && _depth.IsCreated() && _depth.width == wide && _depth.height == high) return;
            Release();
            // Plain numbers, not colors.
            _depth = new RenderTexture(wide, high, 0, RenderTextureFormat.RFloat, RenderTextureReadWrite.Linear) { name = "CS1_Visuals districts", filterMode = FilterMode.Point };
            _depth.Create();
            _own.SetTexture(Depth, _depth);
            _work = new CommandBuffer { name = "CS1_Visuals districts" };
            _work.Blit((Texture)null, _depth, _shorten);
            _camera.AddCommandBuffer(When, _work);
        }

        /// <summary>Call when the game shows no districts any more.</summary>
        /// <param name="areas">See Begin.</param>
        public void End(ref Material areas)
        {
            if (areas == _own && _own != null) areas = _game;
            Clear();
        }

        public void Destroy()
        {
            Clear();
            Object.Destroy(_shorten);
        }

        private void Clear()
        {
            Release();
            if (_own != null) Object.Destroy(_own);
            _own = _game = null;
        }

        private void Release()
        {
            if (_work != null)
            {
                if (_camera != null) _camera.RemoveCommandBuffer(When, _work);
                _work.Release();
                _work = null;
            }
            if (_depth == null) return;
            _depth.Release();
            Object.Destroy(_depth);
            _depth = null;
        }
    }
}
