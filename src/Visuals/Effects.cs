using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using ColossalFramework.Plugins;
using UnityEngine;
using UnityEngine.Rendering;

namespace CS1Visuals
{
    /// <summary>
    /// Corner shading, soft shadows, smooth edges, sharpening and smoke, drawn with our own shaders. They come from the file "cs1_visuals" next
    /// to the mod. Without that file, or if a shader does not run on this PC, the rest of the mod works and the sliders are not shown.
    /// </summary>
    public class Effects
    {
        private const string BundleName = "cs1_visuals";
        // The game's fog is an image effect, so shading drawn here lies behind the fog as it should.
        private const CameraEvent When = CameraEvent.BeforeImageEffectsOpaque;
        /// <summary>See TextureDetail. More than this shows patterns on roofs while the camera moves.</summary>
        private const float SharperTextures = -0.6f;

        private static readonly int Lens = Shader.PropertyToID("_Lens"), AoSize = Shader.PropertyToID("_AoSize"), Ao = Shader.PropertyToID("_Ao");
        private static readonly int Full = Shader.PropertyToID("_Full"), Sharp = Shader.PropertyToID("_Sharp"), CornerTex = Shader.PropertyToID("_CornerTex");
        // Not in FinishOnCamera, because Unity does not allow this in a component.
        internal static readonly int Raw = Shader.PropertyToID("_CS1VRaw");
        private static readonly int GrainTex = Shader.PropertyToID("_CS1VGrain"), Grain = Shader.PropertyToID("_Grain"), GrainPlace = Shader.PropertyToID("_GrainPlace");
        private static readonly int First = Shader.PropertyToID("_CS1VCornersA"), Second = Shader.PropertyToID("_CS1VCornersB"), Copy = Shader.PropertyToID("_CS1VPicture");

        private readonly Camera _camera;
        private readonly Material _corners, _sharpen;
        private readonly Plumes _plumes;
        private readonly HiddenEffect _gameEdges;
        private readonly ColossalFramework.FilmGrainEffect _film;
        private readonly TextureDetail _textures = new TextureDetail();
        // These two are null when their shader does not run on this PC.
        private Smoothing _smoothing;
        private SoftShadows _shadows;
        private FinishOnCamera _finish;
        private CommandBuffer _buffer;
        private bool _attached, _smooth, _finishFailed;
        private int _width, _height;
        private float _strength, _size, _sharpness, _softness, _edges;
        /// <summary>Makes the smaller copies of the picture with distant trees, or null when it does not run on this PC.</summary>
        public Shader Shrink { get; private set; }
        /// <summary>Paints the ground, or null when it is missing.</summary>
        public Shader Ground { get; private set; }
        /// <summary>Draws what water and windows mirror, or null when it is missing.</summary>
        public Shader Mirror { get; private set; }
        /// <summary>Makes waves and foam stronger or weaker, or null when it is missing.</summary>
        public Shader Water { get; private set; }
        /// <summary>Draws pictures of a sky, or null when it is missing.</summary>
        public Shader Sky { get; private set; }
        /// <summary>For the lines around districts, or null.</summary>
        public Shader Depth { get; private set; }
        /// <summary>For the maps of the land that roads read, or null.</summary>
        public Shader Roads { get; private set; }
        /// <summary>For the picture test, which needs something for the graphics card to do.</summary>
        public Material Work { get { return _sharpen; } }

        private Effects(Camera camera, Shader corners, Shader sharpen, Shader plumes)
        {
            _camera = camera;
            _corners = new Material(corners);
            _sharpen = new Material(sharpen);
            _plumes = new Plumes(plumes);
            _gameEdges = new HiddenEffect(camera.GetComponent<CameraController>(), "m_SMAA");
            _film = camera.GetComponent<ColossalFramework.FilmGrainEffect>();
        }

        /// <summary>Whether a slider that needs our shaders does something on this PC.</summary>
        public bool Has(P id) { return id == P.Sharpness ? !_finishFailed : id == P.Softness ? _shadows != null : id != P.Edges || _smoothing != null; }

        /// <summary>How many of the game's materials for smoke and steam can use our shader, for the test report.</summary>
        public int PlumesFound { get { return _plumes.Count; } }
        public int PlumesInAir(List<string> kinds) { return _plumes.InAir(kinds); }

        /// <summary>Returns null when the shaders are missing or not supported.</summary>
        public static Effects Load(Camera camera)
        {
            AssetBundle bundle = null;
            try
            {
                PluginManager.PluginInfo plugin = PluginManager.instance.FindPluginInfo(Assembly.GetExecutingAssembly());
                string path = plugin == null ? null : Path.Combine(plugin.modPath, BundleName);
                if (camera == null || path == null || !File.Exists(path)) { Mod.Log("No shader file, so soft shadows, smooth edges, corner shading and sharpness are not available."); return null; }
                bundle = AssetBundle.LoadFromFile(path);
                if (bundle == null) { Mod.Log("The shader file could not be opened."); return null; }
                Shader corners = null, sharpen = null, plumes = null, shrink = null, shadows = null, smooth = null, ground = null, mirror = null, water = null, sky = null, depth = null, roads = null;
                foreach (Shader s in bundle.LoadAllAssets<Shader>())
                {
                    if (s.name.EndsWith("/Corners")) corners = s;
                    if (s.name.EndsWith("/Sharpen")) sharpen = s;
                    if (s.name.EndsWith("/Plumes")) plumes = s;
                    if (s.name.EndsWith("/Shrink")) shrink = s;
                    if (s.name.EndsWith("/Shadows")) shadows = s;
                    if (s.name.EndsWith("/Smooth")) smooth = s;
                    if (s.name.EndsWith("/Ground")) ground = s;
                    if (s.name.EndsWith("/Mirror")) mirror = s;
                    if (s.name.EndsWith("/Water")) water = s;
                    if (s.name.EndsWith("/Sky")) sky = s;
                    if (s.name.EndsWith("/Depth")) depth = s;
                    if (s.name.EndsWith("/Roads")) roads = s;
                }
                bool works = corners != null && sharpen != null && plumes != null && corners.isSupported && sharpen.isSupported && plumes.isSupported
                    && SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.RGHalf);
                if (!works) { Mod.Log("The shaders do not run on this PC."); return null; }
                Effects loaded = new Effects(camera, corners, sharpen, plumes);
                if (shrink != null && shrink.isSupported && (SystemInfo.copyTextureSupport & CopyTextureSupport.Basic) != 0) loaded.Shrink = shrink;
                loaded.Ground = ground;
                loaded.Mirror = mirror;
                loaded.Water = water;
                loaded.Sky = sky;
                loaded.Depth = depth;
                loaded.Roads = roads;
                loaded._shadows = SoftShadows.Create(shadows);
                if (loaded._shadows == null) Mod.Log("Soft shadows are not available on this PC, or another mod replaces the same pass.");
                if (smooth != null && smooth.isSupported && SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.ARGBHalf)) loaded._smoothing = new Smoothing(camera, smooth);
                else Mod.Log("Smooth edges are not available on this PC.");
                return loaded;
            }
            catch (Exception e)
            {
                Mod.Log("The shaders could not be loaded. " + e);
                return null;
            }
            finally { if (bundle != null) bundle.Unload(false); }
        }

        public void Apply(GameState.Values v, bool pauseCorners, bool pauseSoftness)
        {
            _strength = pauseCorners ? 0f : v.Share(P.Corners);
            _size = v[P.CornerSize];
            _sharpness = _finishFailed ? 0f : v.Share(P.Sharpness);
            // The real sun is a disc that gives 0.0046 here. Pictures of cities are mostly taken through thin haze, which makes it larger.
            _softness = pauseSoftness ? 0f : v.Share(P.Softness) * 0.06f;
            _edges = _smoothing == null ? 0f : v.Share(P.Edges);
            if (_smoothing != null) _smoothing.Hurry();
            _textures.Set(_edges > 0f ? SharperTextures : 0f);
        }

        public string TextureState { get { return _textures.State; } }

        /// <summary>Call before the main camera draws. Turns effects on and off and follows the camera's lens and size.</summary>
        /// <param name="plumeHaze">See Plumes.Show, also for the light.</param>
        /// <param name="paused">True while nothing in the city moves, so that more pictures can be added up.</param>
        /// <param name="rain">True while rain or snow falls.</param>
        /// <param name="building">True while the player has a tool in hand. What the tool is about to build then moves with the mouse.</param>
        public void BeforeDrawing(float plumeHaze, Color plumeLight, bool paused, bool rain, bool building)
        {
            bool plain = InfoManager.instance.CurrentMode == InfoManager.InfoMode.None;
            if (plain) _plumes.Show(plumeHaze, plumeLight); else _plumes.Remove();
            if (_camera.pixelWidth < 1 || _camera.pixelHeight < 1) plain = false;
            _smooth = plain && _edges > 0f && _smoothing.Begin(0.5f + 0.5f * _edges);
            _gameEdges.Hide(_smooth);
            if (!_smooth && _smoothing != null) _smoothing.Rest();
            if (_shadows != null) _shadows.Show(_softness, _smooth ? _smoothing.Step : 0);
            Corners(plain && _strength > 0f);
            Finish(_smooth || plain && _sharpness > 0f, paused, rain, building);
        }

        /// <summary>Call after the main camera has drawn, before the game draws its tools or looks for what is under the mouse.</summary>
        public void AfterDrawing() { if (_smooth) _smoothing.End(); }

        public void Remove()
        {
            if (_finish != null) { _finish.enabled = false; _finish.OnFailure = null; }
            Detach();
            _plumes.Remove();
            _gameEdges.Hide(false);
            _textures.Set(0f);
            if (_smoothing != null) _smoothing.Remove();
            if (_shadows != null) _shadows.Remove();
            if (_buffer != null) _buffer.Release();
            _buffer = null;
            if (_finish != null) UnityEngine.Object.Destroy(_finish);
            UnityEngine.Object.Destroy(_corners);
            UnityEngine.Object.Destroy(_sharpen);
        }

        private void Corners(bool on)
        {
            if (!on) { Detach(); return; }
            int width = _camera.pixelWidth, height = _camera.pixelHeight;
            if (_buffer == null || width != _width || height != _height)
            {
                Detach();
                _width = width;
                _height = height;
                Record();
            }
            if (!_attached) { _camera.AddCommandBuffer(When, _buffer); _attached = true; }

            int w = Mathf.Max(1, width / 2), h = Mathf.Max(1, height / 2);
            float tall = Mathf.Tan(_camera.fieldOfView * 0.5f * Mathf.Deg2Rad);
            _corners.SetVector(Lens, new Vector4(tall * width / height, tall, _smooth ? _smoothing.Step : 0f, 0f));
            _corners.SetVector(AoSize, new Vector4(w, h, 1f / w, 1f / h));
            _corners.SetVector(Full, new Vector4(width, height, 1f / width, 1f / height));
            _corners.SetVector(Ao, new Vector4(_size, _strength, h * 0.5f / tall, _camera.farClipPlane));
        }

        private void Detach()
        {
            if (_attached && _camera != null) _camera.RemoveCommandBuffer(When, _buffer);
            _attached = false;
        }

        private void Record()
        {
            if (_buffer == null) _buffer = new CommandBuffer { name = "CS1_Visuals corners" };
            _buffer.Clear();
            int w = Mathf.Max(1, _width / 2), h = Mathf.Max(1, _height / 2);
            _buffer.GetTemporaryRT(First, w, h, 0, FilterMode.Point, RenderTextureFormat.RGHalf, RenderTextureReadWrite.Linear);
            _buffer.GetTemporaryRT(Second, w, h, 0, FilterMode.Point, RenderTextureFormat.RGHalf, RenderTextureReadWrite.Linear);
            _buffer.GetTemporaryRT(Copy, _width, _height, 0, FilterMode.Point, RenderTextureFormat.DefaultHDR);
            _buffer.Blit(BuiltinRenderTextureType.CameraTarget, Copy);
            _buffer.Blit(Copy, First, _corners, 0);
            _buffer.SetGlobalTexture(CornerTex, First);
            _buffer.Blit(First, Second, _corners, 1);
            _buffer.SetGlobalTexture(CornerTex, Second);
            _buffer.Blit(Second, First, _corners, 2);
            _buffer.SetGlobalTexture(CornerTex, First);
            _buffer.Blit(Copy, BuiltinRenderTextureType.CameraTarget, _corners, 3);
            _buffer.ReleaseTemporaryRT(First);
            _buffer.ReleaseTemporaryRT(Second);
            _buffer.ReleaseTemporaryRT(Copy);
        }

        // OnRenderImage runs outside the controller's camera callbacks. Do not retry a broken pass every frame.
        private void FinishFailed(Exception error)
        {
            Mod.Log("Final image effect disabled for this city. " + error);
            if (!_smooth) { _sharpness = 0f; _finishFailed = true; }
            _edges = 0f;
            _smooth = false;
            _finish.Smoothing = null;
            _gameEdges.Hide(false);
            if (_smoothing != null) { _smoothing.Remove(); _smoothing = null; }
            _textures.Set(0f);
        }

        private void Finish(bool on, bool paused, bool rain, bool building)
        {
            if (_finish == null)
            {
                if (!on) return;
                // Added last, so it runs after the game's own effects.
                _finish = _camera.gameObject.AddComponent<FinishOnCamera>();
                _finish.Material = _sharpen;
                _finish.Tools = _camera.GetComponent<OverlayEffect>();
                _finish.OnFailure = FinishFailed;
            }
            _finish.enabled = on;
            if (!on) return;
            int width = _camera.pixelWidth, height = _camera.pixelHeight;
            _sharpen.SetVector(Full, new Vector4(width, height, 1f / width, 1f / height));
            _sharpen.SetVector(Sharp, new Vector4(_sharpness, _smooth && rain ? 1f : 0f, 0f, 0f));
            _finish.Smoothing = _smooth ? _smoothing : null;
            _finish.Still = rain || building ? 12f : paused ? 64f : 24f;
            FilmGrain(width, height);
        }

        /// <summary>Film grain is new in every picture, so adding pictures up would remove it. The game's own grain is then drawn at the very end.</summary>
        private void FilmGrain(int width, int height)
        {
            float strength = 0f;
            Texture grain = _film == null ? null : _film.m_FilmGrainTexture;
            if (_smooth && grain != null && _film.enabled)
            {
                strength = _film.m_Amount * _film.m_AmountScalar;
                // GameState sets this again before the next picture.
                _film.m_AmountScalar = 0f;
                float across = _film.m_MapToScreen ? (float)width / grain.width : 1f, up = _film.m_MapToScreen ? (float)height / grain.height : 1f;
                _sharpen.SetTexture(GrainTex, grain);
                _sharpen.SetVector(GrainPlace, new Vector4(across * _film.m_Scale, up * _film.m_Scale, UnityEngine.Random.value, UnityEngine.Random.value));
            }
            _sharpen.SetVector(Grain, new Vector4(strength, strength > 0f ? _film.m_MiddleRange : 0f, 0f, 0f));
        }
    }

    /// <summary>The last step on the picture.</summary>
    public class FinishOnCamera : MonoBehaviour
    {
        /// <summary>How many pictures to add up while the camera moves. More would blur fine detail.</summary>
        private const float Moving = 5f;

        public Material Material;
        /// <summary>Null when the game smooths the edges itself.</summary>
        public Smoothing Smoothing;
        public float Still;
        internal Action<Exception> OnFailure;
        /// <summary>The game's effect that draws what its tools show on the ground: lengths, zones, brushes and borders.</summary>
        internal OverlayEffect Tools;
        // The game gives this texture back before our step, so it has to be read in between.
        private static readonly FieldInfo Drawn = typeof(OverlayEffect).GetField("m_overlayRGBA", BindingFlags.Instance | BindingFlags.NonPublic);

        // This component was added after the game's, so the tools have drawn by now.
        private void OnPostRender()
        {
            if (Smoothing == null || Tools == null || Drawn == null) return;
            try { Smoothing.See(Tools.enabled ? Drawn.GetValue(Tools) as RenderTexture : null); }
            catch (Exception e) { Tools = null; Mod.Log("Lines of tools are smoothed with everything else. " + e); }
        }

        private void OnRenderImage(RenderTexture source, RenderTexture destination)
        {
            if (Material == null) { Graphics.Blit(source, destination); return; }
            try
            {
                if (Smoothing == null) { Graphics.Blit(source, destination, Material); return; }
                Material.SetTexture(Effects.Raw, source);
                try { Graphics.Blit(Smoothing.Add(source, Still, Moving), destination, Material); }
                finally { Material.SetTexture(Effects.Raw, null); }
            }
            catch (Exception e)
            {
                Graphics.Blit(source, destination);
                if (OnFailure != null) OnFailure(e);
            }
        }
    }
}
