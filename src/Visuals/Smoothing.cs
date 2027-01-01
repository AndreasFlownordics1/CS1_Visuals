using UnityEngine;

namespace CS1Visuals
{
    /// <summary>
    /// Smooths edges over time. The camera is moved by a part of a pixel for every picture, and shaders/Smooth.shader adds the pictures up.
    /// The move only lasts while the camera draws, so the game never sees it when it looks for what is under the mouse.
    /// </summary>
    public class Smoothing
    {
        private const int Steps = 16;
        /// <summary>After this many pictures without it, the memory is given back.</summary>
        private const int Patience = 600;
        private static readonly int Before = Shader.PropertyToID("_CS1VBefore"), Move = Shader.PropertyToID("_CS1VMove"), Lens = Shader.PropertyToID("_CS1VLens");
        private static readonly int Shift = Shader.PropertyToID("_CS1VShift"), Tools = Shader.PropertyToID("_CS1VTools"), ToolsBefore = Shader.PropertyToID("_CS1VToolsBefore"), Changed = Shader.PropertyToID("_CS1VChanged"), Full = Shader.PropertyToID("_Full");

        private readonly Camera _camera;
        private readonly Material _material;
        private RenderTexture _before, _now, _tools, _toolsBefore;
        private int _step, _hurry, _idle;
        private bool _seen, _seenBefore;
        private bool _moved, _restart = true;
        private Vector3 _place, _placeBefore;
        private Quaternion _turn, _turnBefore;
        private Vector2 _lens, _lensBefore, _shift;

        public Smoothing(Camera camera, Shader shader)
        {
            _camera = camera;
            _material = new Material(shader);
        }

        /// <summary>A number that changes with every picture, for patterns that this adds up.</summary>
        public int Step { get { return _step; } }

        /// <summary>Forgets the older pictures.</summary>
        public void Restart() { _restart = true; }

        /// <summary>Call when the whole picture changes, for example with a slider. The next pictures count for more, so the change shows at once.</summary>
        public void Hurry() { _hurry = 6; }

        /// <summary>Call instead of Begin for a picture that is not smoothed.</summary>
        public void Rest()
        {
            _restart = true;
            if (_now != null && ++_idle > Patience) Release();
        }

        /// <summary>Call before the camera draws.</summary>
        /// <param name="width">How far the camera is moved at most, in pixels. An edge gets as wide as this.</param>
        public bool Begin(float width)
        {
            End();
            Matrix4x4 m = _camera.projectionMatrix;
            // The history shader assumes a centred perspective. Leave tiled screenshots and other lenses alone.
            if (_camera.orthographic || _camera.pixelWidth <= 0 || _camera.pixelHeight <= 0 ||
                m[0, 2] != 0f || m[1, 2] != 0f || m[0, 0] == 0f || m[1, 1] == 0f) return false;
            _original = m;
            _idle = 0;
            _step = (_step + 1) % Steps;
            _lens = new Vector2(1f / m[0, 0], 1f / m[1, 1]);
            _shift = new Vector2((Spread(_step + 1, 2) - 0.5f) * 2f * width / _camera.pixelWidth, (Spread(_step + 1, 3) - 0.5f) * 2f * width / _camera.pixelHeight);
            m[0, 2] += _shift.x;
            m[1, 2] += _shift.y;
            _camera.projectionMatrix = m;
            _place = _camera.transform.position;
            _turn = _camera.transform.rotation;
            _moved = true;
            return true;
        }

        private Matrix4x4 _original;

        /// <summary>Call after the camera has drawn. Puts it back where the game expects it.</summary>
        public void End()
        {
            if (!_moved) return;
            _moved = false;
            if (_camera == null) return;
            _camera.ResetProjectionMatrix();
            if (_camera.projectionMatrix != _original) _camera.projectionMatrix = _original;
        }

        /// <summary>
        /// Call after the game has drawn the lines and colors of its tools, and before Add. Without this they leave a trail when they move.
        /// </summary>
        /// <param name="tools">What the tools have drawn, or null.</param>
        public void See(RenderTexture tools)
        {
            _seen = false;
            if (tools == null) return;
            if (_tools == null || _tools.width != tools.width || _tools.height != tools.height || !_tools.IsCreated() || !_toolsBefore.IsCreated())
            {
                ReleaseTools();
                try
                {
                    _tools = Make(tools.width, tools.height, RenderTextureFormat.ARGB32);
                    _toolsBefore = Make(tools.width, tools.height, RenderTextureFormat.ARGB32);
                }
                catch { ReleaseTools(); throw; }
            }
            RenderTexture active = RenderTexture.active;
            Graphics.Blit(tools, _tools);
            RenderTexture.active = active;
            _seen = true;
        }

        /// <param name="still">How many pictures to add up where nothing moves.</param>
        /// <param name="moving">How many to add up while the camera moves.</param>
        /// <returns>The smooth picture. It belongs to this class.</returns>
        public RenderTexture Add(RenderTexture picture, float still, float moving)
        {
            if (_now == null || _now.width != picture.width || _now.height != picture.height || !_now.IsCreated() || !_before.IsCreated())
            {
                Release();
                try
                {
                    _now = Make(picture.width, picture.height, RenderTextureFormat.ARGBHalf);
                    _before = Make(picture.width, picture.height, RenderTextureFormat.ARGBHalf);
                }
                catch { Release(); throw; }
                _restart = true;
            }
            if (_hurry > 0)
            {
                _hurry--;
                still = Mathf.Min(still, 3f);
                moving = Mathf.Min(moving, 3f);
            }
            // The first frame has no previous lens or valid rotation.
            if (_restart) { _placeBefore = _place; _turnBefore = _turn; _lensBefore = _lens; }
            bool same = Same(_turn, _turnBefore) && _place.x == _placeBefore.x && _place.y == _placeBefore.y && _place.z == _placeBefore.z;
            Quaternion back = Quaternion.Inverse(_turnBefore);
            _material.SetMatrix(Move, same ? Matrix4x4.identity : Matrix4x4.TRS(back * (_place - _placeBefore), back * _turn, Vector3.one));
            _material.SetVector(Lens, new Vector4(_lens.x, _lens.y, _lensBefore.x, _lensBefore.y));
            _material.SetVector(Shift, new Vector4(_shift.x, _shift.y, _restart ? 0f : still, _restart ? 0f : moving));
            _material.SetVector(Full, new Vector4(picture.width, picture.height, 1f / picture.width, 1f / picture.height));
            _material.SetTexture(Before, _before);
            bool compare = _seen && _seenBefore;
            RenderTexture changed = null;
            if (compare)
            {
                changed = RenderTexture.GetTemporary(picture.width, picture.height, 0, RenderTextureFormat.R8, RenderTextureReadWrite.Linear);
                _material.SetTexture(Tools, _tools);
                _material.SetTexture(ToolsBefore, _toolsBefore);
                Graphics.Blit(null, changed, _material, 1);
            }
            _material.SetTexture(Changed, compare ? (Texture)changed : Texture2D.blackTexture);
            Graphics.Blit(picture, _now, _material, 0);
            if (changed != null) RenderTexture.ReleaseTemporary(changed);
            RenderTexture seen = _tools;
            _tools = _toolsBefore;
            _toolsBefore = seen;
            _seenBefore = _seen;
            _seen = false;
            RenderTexture result = _now;
            _now = _before;
            _before = result;
            _placeBefore = _place; _turnBefore = _turn; _lensBefore = _lens;
            _restart = false;
            return result;
        }

        /// <summary>Gives the memory back. The next picture starts over.</summary>
        public void Release()
        {
            if (_now != null) Object.Destroy(_now);
            if (_before != null) Object.Destroy(_before);
            _now = _before = null;
            ReleaseTools();
        }

        private void ReleaseTools()
        {
            if (_tools != null) Object.Destroy(_tools);
            if (_toolsBefore != null) Object.Destroy(_toolsBefore);
            _tools = _toolsBefore = null;
            _seen = _seenBefore = false;
        }

        public void Remove()
        {
            End();
            Release();
            Object.Destroy(_material);
        }

#if UNITY_EDITOR
        internal static System.Func<RenderTexture, bool> TryCreate = delegate(RenderTexture t) { return t.Create(); };
#endif
        private static RenderTexture Make(int width, int height, RenderTextureFormat format)
        {
            RenderTexture t = new RenderTexture(width, height, 0, format, RenderTextureReadWrite.Linear);
            t.wrapMode = TextureWrapMode.Clamp;
            t.filterMode = FilterMode.Bilinear;
            t.hideFlags = HideFlags.HideAndDontSave;
            try
            {
#if UNITY_EDITOR
                bool created = TryCreate(t);
#else
                bool created = t.Create();
#endif
                if (!created) throw new System.InvalidOperationException("Could not allocate smoothing history at " + width + " x " + height + ".");
                return t;
            }
            catch { Object.Destroy(t); throw; }
        }

        // Unity also calls two rotations equal when they are only close.
        private static bool Same(Quaternion a, Quaternion b) { return a.x == b.x && a.y == b.y && a.z == b.z && a.w == b.w; }

        /// <summary>The Halton sequence: numbers from 0 to 1 that fill the gaps between the ones before.</summary>
        public static float Spread(int index, int number)
        {
            float result = 0f, part = 1f / number;
            for (; index > 0; index /= number, part /= number) result += part * (index % number);
            return result;
        }
    }
}
