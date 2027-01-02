using System;
using ColossalFramework;
using UnityEngine;

namespace CS1Visuals
{
    /// <summary>
    /// The only class that writes to the game's picture. It remembers every original value and can put all of them back.
    /// It sets the inputs the game reads each frame, so the game's own code does the rest.
    /// </summary>
    public class GameState
    {
        private readonly DayNightProperties _day;
        private readonly FogProperties _fog;
        private readonly ColossalFramework.ColorCorrectionLut _lut;
        private readonly Light _sun, _moon;
        private readonly CameraController _camera;
        private readonly Camera _view;
        private readonly ColossalFramework.FilmGrainEffect _film;
        /// <summary>
        /// The camera that draws the city. Not Camera.main: dynamic resolution (Lumina and the older mod) turns this camera off, draws with it by
        /// hand, and has an empty camera of its own that Unity then calls the main one.
        /// </summary>
        public Camera View { get { return _view; } }
        private readonly DayNightDynamicCloudsProperties _clouds;
        private readonly RainProperties _rain;
        private readonly RainParticleProperties _rainParticles;
        private readonly TerrainProperties _terrain;
        private readonly bool _grassSprites, _haySprites, _rockSprites;

        // Wavelengths of red, green and blue light. They decide the color of the sky, the haze and the light in the shade.
        private static readonly Vector3 BlueSky = new Vector3(680f, 550f, 440f), GreySky = new Vector3(565f, 550f, 540f);
        /// <summary>The haze that hides the map's border begins 4,800 m out plus this, and is complete at 8,640 m.</summary>
        private const float FarthestEdge = 3600f;

        private readonly AnimationCurve _bloom, _bloomReach, _bloomFrom, _grain;
        private readonly float _sunIntensity, _moonIntensity, _exposure, _rayleigh, _mie, _latitude, _longitude, _smog;
        private readonly float _sunAnisotropy, _sunSize, _moonSize, _stars, _space;
        private readonly Color _nightHorizon;
        private readonly Gradient _nightZenith;
        private readonly float _fogDensity, _fogStart, _foggyDensity, _foggyStart, _noise, _foggyNoise, _edge, _horizon, _sunShadow, _moonShadow;
        private readonly Vector3 _waves, _waveShift;
        private readonly ShadowDistance _shadowDistance = new ShadowDistance();
        private readonly ColossalFramework.SavedInt _shadowOption = new ColossalFramework.SavedInt(global::Settings.shadowsDistance, global::Settings.gameSettingsFile, DefaultSettings.shadowsDistance, true);
        private float _shadowShare = 1f;
        private readonly float _maxCoverage, _maxRain, _maxRainParticles;
        private readonly bool _winter;
        private readonly int _weatherParams = Shader.PropertyToID("_WeatherParams"), _skyGain = Shader.PropertyToID("_ColorCorrection"), _smokeColor = Shader.PropertyToID("_FogPollutionColor");
        private readonly Rain _ownRain;
        private readonly Clouds _ownClouds;
        private readonly Mist _mist;
        private readonly Blur _blur;
        private readonly HiddenEffect _grainEffect;
        /// <summary>Game, Clear, Fog or Rain: what the player chose, and what shows right now.</summary>
        private string _choice = "Game", _weather = "Game";
        private float _haze, _hazeStart = 1f, _fogShare, _rainShare;
        private bool _infoView;
        /// <summary>How hard our own rain falls, and how much of the sky our own fog hides. Both from 0 to 1.</summary>
        private float _raining, _foggy;
        /// <summary>How much clouds hide the sun right now, and how much fog lights up the sky. Both from 0 to 1.</summary>
        private float _overcast, _fogGlow;
        /// <summary>What a picture of a sky does to the game's own: how much of it and of its stars it covers, and how far its clouds hide the sun. All from 0 to 1.</summary>
        private float _covered, _starsHidden, _greyPicture;
        private bool _movingClouds;
        /// <summary>How bright the stars are without a picture in front of them.</summary>
        private float _starlight;
        /// <summary>How thick the haze of our choice is, how thick all of it is, and how far its color takes over the color of the smoke over factories.</summary>
        private float _amount, _thick, _overSmoke, _hazeTop;
        /// <summary>Haze in front of smoke from chimneys, and light on it from grey skies.</summary>
        public float PlumeHaze { get; private set; }
        public Color PlumeLight { get; private set; }
        private Color _sunTone = Color.white, _duskTone = Color.white, _shadeTone = Color.white, _moonTone = Color.white;
        private int _coloredFrame = -1;
        private float _cloudFactor = 1f, _whiteClouds, _blueSky, _greySkies, _paleHaze, _shadeLight = 1f, _groundLight;
        private const int SmallShadows = 2048;
        private readonly int _sunResolution, _moonResolution;
        private readonly Vector3 _splits = QualitySettings.shadowCascade4Split;
        private bool _fitShadows, _splitsSet;
        private int _firstStep = 99;

        private readonly float[] _table = new float[Grading.Size * Grading.Size * Grading.Size * 3];
        private readonly Color32[] _pixels = new Color32[Grading.Size * Grading.Size * Grading.Size];
        private Texture3D _texture;
        private Texture3DWrapper _own, _map, _shown;
        private Texture3D _mapTexture;
        /// <summary>The game's table, and the one the player or the preset has chosen, or null.</summary>
        private float[] _mapTable, _ownTable;
        private int _mapSize, _ownSize;
        private string _lutKey = "";
        /// <summary>Why the chosen color table is not used, or null.</summary>
        public string LutProblem { get; private set; }
        private Grading.Settings _built;
        private bool _hasBuilt, _mapRead;

        private GameState(DayNightProperties day, FogProperties fog, ColossalFramework.ColorCorrectionLut lut, CameraController camera, bool manageSprites)
        {
            _camera = camera;
            _day = day; _fog = fog; _lut = lut;
            _sun = day.sunLightSource; _moon = day.moonLightSource;
            _bloom = day.m_bloomIntensity; _bloomReach = day.m_bloomSampleDistance; _bloomFrom = day.m_bloomThreshold; _grain = day.m_filmGrainAmountScalar;
            _sunIntensity = day.m_SunIntensity; _moonIntensity = day.m_MoonIntensity; _exposure = day.m_Exposure;
            _rayleigh = day.m_RayleighScattering; _mie = day.m_MieScattering;
            _sunAnisotropy = day.m_SunAnisotropyFactor; _sunSize = day.m_SunSize; _moonSize = day.m_MoonSize; _stars = day.m_StarsIntensity; _space = day.m_OuterSpaceIntensity;
            _nightHorizon = day.m_NightHorizonColor; _nightZenith = day.m_NightZenithColor;
            _latitude = day.m_Latitude; _longitude = day.m_Longitude; _smog = fog.m_PollutionAmount;
            _fogDensity = fog.m_FogDensity; _fogStart = fog.m_FogStart;
            _foggyDensity = fog.m_FoggyFogDensity; _foggyStart = fog.m_FoggyFogStart;
            _noise = fog.m_NoiseContribution; _foggyNoise = fog.m_FoggyNoiseContribution;
            _edge = fog.m_EdgeFogDistance; _horizon = fog.m_HorizonHeight;
            _mist = new Mist(fog.m_3DNoiseTexture);
            _waves = day.m_WaveLengths;
            // The game shifts the wavelengths by the map's sky tint, where 0.5 means no change.
            _waveShift = new Vector3(150f - 300f * day.m_SkyTint.r, 150f - 300f * day.m_SkyTint.g, 150f - 300f * day.m_SkyTint.b);
            _blur = new Blur(camera);
            _grainEffect = new HiddenEffect(camera, "m_FilmGrain");
            // These three are optional: a map theme can lack them.
            _clouds = UnityEngine.Object.FindObjectOfType<DayNightDynamicCloudsProperties>();
            _rain = UnityEngine.Object.FindObjectOfType<RainProperties>();
            _rainParticles = UnityEngine.Object.FindObjectOfType<RainParticleProperties>();
            if (_clouds != null) _maxCoverage = _clouds.m_MaxCoverage;
            if (manageSprites) _terrain = TerrainManager.instance.m_properties;
            if (_terrain != null) { _grassSprites = _terrain.m_useGrassDecorations; _haySprites = _terrain.m_useFertileDecorations; _rockSprites = _terrain.m_useCliffDecorations; }
            _winter = SimulationManager.instance.m_metaData != null && SimulationManager.instance.m_metaData.m_environment == "Winter";
            if (_rain != null) { _maxRain = _rain.m_MaxRainIntensity; }
            if (_rainParticles != null) { _maxRainParticles = _rainParticles.m_MaxRainIntensity; }
            _sunShadow = _sun.shadowStrength; _moonShadow = _moon.shadowStrength;
            _sunResolution = _sun.shadowCustomResolution; _moonResolution = _moon.shadowCustomResolution;
            _view = _camera.GetComponent<Camera>();
            _film = _camera.GetComponent<ColossalFramework.FilmGrainEffect>();
            _ownRain = new Rain(_rainParticles, _rain, _view, day);
            _ownClouds = new Clouds(_clouds, day);
            _map = _shown = lut.m_LUT;
            _mapTexture = _map == null ? null : _map.texture;
        }

        /// <summary>Returns null and a reason when the scene lacks something this mod needs.</summary>
        public static GameState Capture(bool manageSprites, out string problem)
        {
            problem = null;
            DayNightProperties day = DayNightProperties.instance;
            FogProperties fog = UnityEngine.Object.FindObjectOfType<FogProperties>();
            CameraController controller = UnityEngine.Object.FindObjectOfType<CameraController>();
            if (day == null) problem = "DayNightProperties is missing";
            else if (day.sunLightSource == null || day.moonLightSource == null) problem = "Sun or moon light is missing";
            else if (fog == null) problem = "FogProperties is missing";
            else if (controller == null || controller.m_MainLUT == null) problem = "Main color table is missing";
            return problem != null ? null : new GameState(day, fog, controller.m_MainLUT, controller, manageSprites);
        }

        public void Apply(Settings s, bool original, Guard guard)
        {
            Values v = new Values(s, original);
            ApplyColors(v, s, original);

            float glow = 1f + v.Balance(P.Glow);
            _day.m_bloomIntensity = Scaled(_bloom, glow > 1f ? Mathf.Pow(glow, 3.5f) : glow);
            // A wider blur than 10 falls apart into separate copies.
            _day.m_bloomSampleDistance = Scaled(_bloomReach, v.Share(P.GlowReach), 10f);
            _day.m_bloomThreshold = Scaled(_bloomFrom, Mathf.Pow(2f, -2f * v.Balance(P.GlowSense)));
            _day.m_filmGrainAmountScalar = Scaled(_grain, v.Share(P.Grain));
            _grainEffect.Hide(v.Share(P.Grain) == 0f);

            // The game multiplies all light outdoors by its exposure. The slider for the sky leaves sun and moon alone, so there it is divided out again.
            float sky = v.Share(P.Sky);
            _day.m_Exposure = _exposure * v.Share(P.Exposure) * sky;
            _day.m_SunIntensity = _sunIntensity * v.Share(P.Sun) / sky;
            _day.m_MoonIntensity = _moonIntensity * v.Share(P.Moon) / sky;
            _day.m_RayleighScattering = _rayleigh * v.Share(P.PaleSky);
            _day.m_MieScattering = _mie * v.Share(P.SunHaze);
            ApplySky(v);
            _day.m_Longitude = _longitude + v[P.SunDirection];
            // The noon sun stands straight up at latitude 0 and sinks as latitude grows, on both sides.
            float height = v[P.SunHeight];
            _day.m_Latitude = height == 0f ? _latitude : (_latitude < 0f ? -1f : 1f) * Mathf.Clamp(Mathf.Abs(_latitude) - height, 0f, 80f);

            _sunTone = Tone(v.Balance(P.SunWarmth), v.Balance(P.SunTint));
            _duskTone = Tone(v.Balance(P.DuskWarmth), 0f);
            _shadeTone = Tone(v.Balance(P.ShadeWarmth), v.Balance(P.ShadeTint));
            _shadeLight = v.Share(P.ShadeLight);
            _groundLight = v.Share(P.GroundLight);
            _moonTone = Tone(v.Balance(P.MoonWarmth), v.Balance(P.MoonTint));

            _blueSky = v.Share(P.BlueSky);
            _greySkies = v.Share(P.Overcast);
            _whiteClouds = v.Share(P.CloudWhite);
            _cloudFactor = v.Share(P.Clouds);
            _movingClouds = v[P.MovingClouds] > 0f;
            _choice = original ? "Game" : s.Weather;
            _fogShare = v.Share(P.Fog);
            _rainShare = v.Share(P.Rain);
            _haze = v.Balance(P.Haze);
            _hazeStart = v.Share(P.HazeStart);
            ApplyAir();
            _fog.m_PollutionAmount = _smog * v.Share(P.Smog);
            _blur.Set(v.Share(P.Blur));

            float shadow = v.Balance(P.Shadow);
            _sun.shadowStrength = ShadowStrength(_sunShadow, shadow);
            // Nights are dark enough, so only the sun gets darker shadows.
            _moon.shadowStrength = ShadowStrength(_moonShadow, Mathf.Min(0f, shadow));
            _shadowShare = v.Share(P.ShadowRange) * (original ? 1f : 1f - 0.25f * guard.Level(Guard.ShadowRange));
            // The game's own shadow maps are already the largest that Unity 5.6 makes, so the size can only go down.
            bool small = !original && QualitySteps(s.Quality) - guard.Level(Guard.ShadowSize) <= 0;
            _sun.shadowCustomResolution = small ? SmallShadows : _sunResolution;
            _moon.shadowCustomResolution = small ? SmallShadows : _moonResolution;
            _fitShadows = !original && s.Quality != "Light";
            ApplySprites(s, original);
        }

        /// <summary>How sun, moon, stars and the night sky look. A map theme sets these, and otherwise the game does.</summary>
        private void ApplySky(Values v)
        {
            // At 0 the sun lights up the whole sky evenly, and at 1 all of its glow would be in one point.
            float glow = v.Balance(P.SunAnisotropy), wide = v.Share(P.SunSize), stars = v.Share(P.Stars);
            _day.m_SunAnisotropyFactor = glow > 0f ? Mathf.Lerp(_sunAnisotropy, Mathf.Max(_sunAnisotropy, 0.95f), glow) : _sunAnisotropy * (1f + glow);
            // The game's number stands for an area.
            _day.m_SunSize = _sunSize * wide * wide;
            _day.m_MoonSize = _moonSize * v.Share(P.MoonSize);
            _starlight = _stars * stars;
            _day.m_StarsIntensity = _starlight * (1f - _starsHidden);
            _day.m_OuterSpaceIntensity = _space * stars;
            Color night = Tone(v.Balance(P.NightWarmth), 0f) * v.Share(P.NightSky);
            _day.m_NightHorizonColor = _nightHorizon * night;
            _day.m_NightZenithColor = Scaled(_nightZenith, night);
        }

        /// <summary>
        /// The game strews small flat pictures of grass, hay and rock on the ground, and a map theme can leave some of them out. The game looks
        /// at these three in every frame and never saves them with a city.
        /// </summary>
        private void ApplySprites(Settings s, bool own)
        {
            if (_terrain == null) return;
            _terrain.m_useGrassDecorations = own ? _grassSprites : s[P.GrassSprites] > 0f;
            _terrain.m_useFertileDecorations = own ? _haySprites : s[P.HaySprites] > 0f;
            _terrain.m_useCliffDecorations = own ? _rockSprites : s[P.RockSprites] > 0f;
        }

        /// <summary>How far the shadow size can be lowered from this choice.</summary>
        public static int QualitySteps(string quality) { return quality == "Light" ? 0 : 1; }

        /// <summary>
        /// The game mixes its normal and foggy values by the real fog. Setting both to the same value shows one kind of air
        /// whatever the simulation does, without touching WeatherManager, which is saved with the city.
        /// </summary>
        private void ApplyAir()
        {
            // The game draws its haze in the info views too, where it only hides what they show.
            _weather = _infoView && _choice != "Game" ? "Clear" : _choice;
            float haze = _infoView ? Mathf.Min(0f, _haze) : _haze;
            bool fog = _weather == "Fog", own = _weather != "Game";
            float thick = fog ? _fogShare : 0f, full = thick * thick;
            _foggy = Air.Veil(thick);
            _raining = _weather == "Rain" ? _rainShare : 0f;
            _paleHaze = 0.35f * Mathf.Max(0f, haze);
            _amount = Air.Amount(haze, thick, _raining);
            float onset = Air.Onset(_amount);
            _fog.m_3DNoiseTexture = _mist.Get(_amount);
            // Thick fog begins closer, so it can hide all that is far away without a line across the ground.
            _fog.m_FogStart = (fog ? Mathf.Lerp(25f, 12f, full) : _fogStart) * _hazeStart;
            _fog.m_FoggyFogStart = own ? _fog.m_FogStart : _foggyStart * _hazeStart;
            _fog.m_FogDensity = fog ? Mathf.Lerp(2.9f, 5f, full) / Mathf.Max(1f, _fog.m_FogDistance) : _fogDensity * onset;
            _fog.m_FoggyFogDensity = own ? _fog.m_FogDensity : _foggyDensity * onset;
            _fog.m_NoiseContribution = fog ? 1f : _noise;
            _fog.m_FoggyNoiseContribution = own ? _fog.m_NoiseContribution : _foggyNoise;
            // Less haze also uncovers the mountains, and fog covers them again. The border of the map stays hidden.
            _fog.m_EdgeFogDistance = Mathf.Lerp(_edge, Mathf.Max(_edge, FarthestEdge), -haze * (1f - _foggy));
            // A light mist lies low. Looking up there is less of it, so the sky shows above it.
            _hazeTop = Mathf.Lerp(_horizon + 7000f * Mathf.Max(0f, haze) + 2500f * _raining, 30000f, full);
            if (_rain != null) _rain.m_MaxRainIntensity = own && !fog ? 0f : _maxRain;
            if (_rainParticles != null) _rainParticles.m_MaxRainIntensity = own && !fog ? 0f : _maxRainParticles;
        }

        /// <summary>Moves the shadow detail to the ground in view. It costs nothing, the maps keep their size.</summary>
        private void FitShadows()
        {
            if (!_fitShadows) { RestoreSplits(); return; }
            Transform t = _camera.transform;
            float pitch = t.eulerAngles.x > 180f ? t.eulerAngles.x - 360f : t.eulerAngles.x;
            float height = t.position.y - TerrainManager.instance.SampleRawHeightSmooth(t.position);
            int step = Cascades.FirstStep(Cascades.Nearest(height, pitch, _view.fieldOfView), QualitySettings.shadowDistance, _firstStep);
            if (step == _firstStep && _splitsSet) return;
            _firstStep = step;
            _splitsSet = true;
            QualitySettings.shadowCascade4Split = new Vector3(Cascades.End(step, 0), Cascades.End(step, 1), Cascades.End(step, 2));
        }

        private void RestoreSplits()
        {
            if (_splitsSet) QualitySettings.shadowCascade4Split = _splits;
            _splitsSet = false;
        }

        public string RainFound { get { return _ownRain.Found; } }

        /// <summary>True while rain or snow falls in the picture.</summary>
        public bool Falling { get { return _raining > 0f || (_weather == "Game" || _weather == "Fog") && WeatherManager.instance.m_currentRain > 0f; } }

        /// <summary>Which haze texture is in use, for the test report.</summary>
        public string MistState { get { return _mist.State; } }

        /// <summary>From 0 at night to 1 by day.</summary>
        public float DayTime { get { return _day.DayTime; } }

        /// <summary>From 0 by day and behind clouds to 1 on a clear night. The info views have no night.</summary>
        public float Dark { get { return _infoView ? 0f : Mathf.Clamp01(1f - 2f * _day.DayTime) * (1f - _overcast); } }

        /// <summary>The light for a picture of a sky.</summary>
        public Skies.Moment Moment
        {
            get
            {
                float low = LowSun;
                // The sun's own path crosses the sky in a curve, so near noon it turns fast. For a picture it moves evenly.
                float path = (_day.m_Latitude < 0f ? -1f : 1f) * (_day.m_TimeOfDay * 15f - 90f);
                return new Skies.Moment
                {
                    Sun = (_day.currentLightColor * Color.Lerp(Color.white, _duskTone, low)).linear, Noon = _day.m_LightColor.Evaluate(0.5f).linear,
                    Day = _day.DayTime, Low = low, Turn = (_day.m_Longitude + 180f + path) * Mathf.Deg2Rad
                };
            }
        }

        /// <summary>Call before EveryFrame. All from 0 to 1.</summary>
        /// <param name="covered">How much of the game's sky a picture covers.</param>
        /// <param name="stars">How much of its stars.</param>
        /// <param name="dims">How far grey clouds in it hide the sun.</param>
        public void BehindPicture(float covered, float stars, float dims)
        {
            _covered = covered;
            _greyPicture = dims;
            if (stars == _starsHidden) return;
            _starsHidden = stars;
            // The game draws them last, so they would shine through the picture.
            _day.m_StarsIntensity = _starlight * (1f - stars);
        }

        /// <summary>Call every frame. The city's own weather changes slowly, and sky and clouds follow it.</summary>
        public void EveryFrame()
        {
            bool info = InfoManager.instance.CurrentMode != InfoManager.InfoMode.None;
            if (info != _infoView) { _infoView = info; ApplyAir(); }
            if (_raining > 0f) _ownRain.Draw(_maxRainParticles * _raining, _maxRain * _raining);
            WeatherManager weather = WeatherManager.instance;
            bool real = _weather == "Game";
            float fog = real ? weather.m_currentFog : _foggy;
            float rain = Air.Overcast(_greySkies, real ? weather.m_currentRain : _raining, fog);
            _overcast = Mathf.Max(rain, _greyPicture);
            _fogGlow = _greySkies * fog;
            // The city's own fog is about as thick as an amount of 1 more.
            _thick = _amount + (real ? _fogGlow : 0f);
            _overSmoke = Air.OverSmoke(_thick, _fog.m_PollutionAmount, _smog);
            PlumeHaze = Air.OnPlumes(_thick);
            _fog.m_HorizonHeight = Air.Top(_hazeTop, _fogGlow);
            float grey = Mathf.Max(Mathf.Max(_overcast, _fogGlow), _paleHaze);
            _day.m_WaveLengths = _blueSky == 0f && grey == 0f ? _waves : Vector3.Lerp(Vector3.Lerp(_waves + _waveShift, BlueSky, _blueSky), GreySky, grey) - _waveShift;
            // A picture has clouds of its own. Rain brings the game's in front of it.
            if (_clouds != null) DrawClouds(weather.SampleCloudCoverage(Vector3.zero, false), _movingClouds ? 0f : _covered * (1f - rain));
        }

        /// <param name="cover">How much of the sky the weather covers with clouds.</param>
        /// <param name="gone">How many of them a picture takes the place of, from 0 to 1.</param>
        private void DrawClouds(float cover, float gone)
        {
            bool own = _ownClouds.Works && (_whiteClouds > 0f || _cloudFactor != 1f || _overcast > 0f || gone > 0f || _weather != "Game");
            _clouds.m_MaxCoverage = own ? 0f : _maxCoverage;
            if (!own) { _ownClouds.LeaveToGame(_maxCoverage * cover); return; }
            switch (_weather)
            {
                case "Clear": cover = Mathf.Min(cover, 0.25f); break;
                case "Fog": cover = Mathf.Max(cover, 0.6f * _foggy); break;
                case "Rain": cover = Mathf.Max(cover, 0.6f + 0.4f * _raining); break;
            }
            cover = _cloudFactor > 1f ? Mathf.Lerp(cover, 1f, _cloudFactor - 1f) : cover * _cloudFactor;
            // Fog hides the clouds. The game draws them in front of it, so they were darker than the hills below them.
            cover *= (1f - _fogGlow) * (1f - gone);
            // Low sun keeps its color on the clouds, unless they are so thick that it does not show.
            float white = Mathf.Lerp(_whiteClouds, 1f, _overcast), keep = 0.7f * LowSun * (1f - _overcast);
            _ownClouds.Draw(_maxCoverage * cover, white * (1f - keep), (1f + 2f * white * _day.DayTime) * (1f - 0.6f * _overcast), 0.85f * _overcast);
        }

        /// <summary>How far the game itself would draw shadows, whatever a camera mod has set.</summary>
        private float GameShadows
        {
            get
            {
                // Mods that walk through the city switch the game's camera off, and its numbers then say nothing about the view.
                if (!_camera.enabled) return -1f;
                float away = _camera.m_currentSize * Mathf.Max(0f, 1f - _camera.m_currentHeight / _camera.m_maxDistance) / Mathf.Tan(Mathf.Deg2Rad * _view.fieldOfView);
                return ShadowDistance.Own(away, _shadowOption.value);
            }
        }

        /// <summary>Call right before the main camera draws, after the game has set its shader values for the frame.</summary>
        public void BeforeDrawing()
        {
            ColorLights();
            // The camera has written its distance by now, and the game takes the gap between shadows and walls from it in the next frame.
            QualitySettings.shadowDistance = _shadowDistance.Next(QualitySettings.shadowDistance, GameShadows, _shadowShare);
            FitShadows();
            _blur.StayOff();
            _grainEffect.StayOff();
            // The game does this too, but not when it finds another mod's camera. Smooth edges sets it to 0 for every picture.
            if (_film != null) _film.m_AmountScalar = _day.m_filmGrainAmountScalar.Evaluate(_day.m_TimeOfDay);
            if (_raining > 0f)
            {
                // Temperature, rain, fog, and how wet the ground is or how much snow lies on it.
                Vector4 w = Shader.GetGlobalVector(_weatherParams);
                Shader.SetGlobalVector(_weatherParams, new Vector4(w.x, _raining, w.z, _winter ? w.w : Mathf.Max(w.w, _raining)));
                return;
            }
            // On winter maps the same value also holds snow on the ground, so it is left alone there.
            if (_weather != "Clear" || _winter) return;
            Vector4 v = Shader.GetGlobalVector(_weatherParams);
            Shader.SetGlobalVector(_weatherParams, new Vector4(v.x, 0f, 0f, 0f));
        }

        /// <summary>0 by day, 1 from sunset to sunrise.</summary>
        private float LowSun { get { return Mathf.InverseLerp(0.17f, 0.23f, Mathf.Abs(_day.m_TimeOfDay / 24f - 0.5f)); } }

        /// <summary>
        /// The game writes these colors from its own tables every frame, so they are colored afterwards and nothing has to be
        /// put back. Changing the tables instead would cut off at full brightness.
        /// </summary>
        private void ColorLights()
        {
            // The main camera can draw more than once in a frame, and the info views have their own light.
            if (_coloredFrame == Time.frameCount || InfoManager.instance.CurrentMode != InfoManager.InfoMode.None) return;
            _coloredFrame = Time.frameCount;
            float day = _day.DayTime, low = LowSun;
            // Clouds take most of the direct light and all of its color. The whole sky gives some of it back.
            Color clear = _sun.color * _sunTone * Color.Lerp(Color.white, _duskTone, low);
            _sun.color = Filter(clear, _overcast, 1f - 0.92f * _overcast);
            float height = -_sun.transform.forward.y;
            Color held = (clear * _sun.intensity).linear - (_sun.color * _sun.intensity).linear;
            PlumeLight = _overcast == 0f ? Color.black : Fade(held, 1f) * Shade.ThroughClouds(height);
            _moon.color = Filter(_moon.color * _moonTone, 0.5f * _overcast, 1f - 0.6f * _overcast);
            // The tone makes up for the colors that a blue sky gives the shade. Under grey clouds it would only turn white walls brown.
            Color shade = Color.Lerp(_shadeTone, Color.white, _overcast) * Mathf.Lerp(1f, Shade.Bright(_shadeLight, _overcast), Shade.Hours(day, low));
            float grey = 0.85f * _overcast, fill = 1f + 2.6f * _overcast * day;
            Color sky = Filter(RenderSettings.ambientSkyColor * shade, grey, fill);
            Color wall = Filter(RenderSettings.ambientEquatorColor * shade, grey, fill);
            Color below = Filter(RenderSettings.ambientGroundColor * shade, grey, fill);
            if (_groundLight > 0f && day > 0f)
            {
                // Real light adds up, so all of this is done in linear light. The sun already has its own color and the clouds.
                Color above = sky.linear, side = wall.linear;
                Color ground = (_sun.color * _sun.intensity).linear * Shade.FromGround(_groundLight, height);
                side.r = Shade.Red(_groundLight * day, side.r, side.g, above.r, above.g);
                wall = (side + ground).gamma;
                below = (below.linear + ground).gamma;
            }
            if (_shadeLight > 1f && day < 1f)
            {
                Color moonlight = (_moon.color * _moon.intensity).linear * Shade.FromMoon(_shadeLight);
                sky = (sky.linear + moonlight).gamma;
                wall = (wall.linear + moonlight).gamma;
                below = (below.linear + moonlight).gamma;
            }
            RenderSettings.ambientSkyColor = sky;
            RenderSettings.ambientEquatorColor = wall;
            RenderSettings.ambientGroundColor = below;
            if (_fogGlow != 0f)
            {
                // The game's sky and haze stop at a middle grey, too dark for fog in daylight.
                Vector4 gain = Shader.GetGlobalVector(_skyGain);
                gain.x *= 1f + 0.6f * _fogGlow * day;
                Shader.SetGlobalVector(_skyGain, gain);
            }
            ColorSmoke();
        }

        /// <summary>For the report of the picture test: what the map or its theme brings.</summary>
        public string SkyState
        {
            get
            {
                return "exposure " + _exposure + ", sunlight " + _sunIntensity + ", moonlight " + _moonIntensity + ", sun anisotropy " + _sunAnisotropy + ", sun size " + _sunSize + ", moon size " + _moonSize +
                    ", stars " + _stars + ", night horizon " + _nightHorizon + ", clouds " + (_clouds == null ? "none" : "in " + _clouds.m_NoiseTiling + " tiles with wind " + _clouds.m_WindForce);
            }
        }

        /// <summary>
        /// The light, air and clouds of this moment, for the picture that water and windows mirror. Call after BeforeDrawing. Returns false in
        /// the info views, which have a light of their own.
        /// </summary>
        public bool Describe(out Reflections.Scene scene)
        {
            scene = new Reflections.Scene();
            if (InfoManager.instance.CurrentMode != InfoManager.InfoMode.None) return false;
            scene.Sun = (_sun.color * _sun.intensity).linear;
            scene.Moon = (_moon.color * _moon.intensity).linear;
            scene.ToSun = -_sun.transform.forward;
            scene.ToMoon = -_moon.transform.forward;
            scene.Above = RenderSettings.ambientSkyColor.linear;
            scene.Side = RenderSettings.ambientEquatorColor.linear;
            scene.Below = RenderSettings.ambientGroundColor.linear;
            scene.Night = 1f - _day.DayTime;
            scene.Haze = _thick;
            scene.Snow = _winter;
            scene.Far = _view.farClipPlane;
            scene.Clouds = _clouds == null ? null : _ownClouds.Shown;
            return true;
        }

        /// <summary>
        /// The game paints all haze over polluted ground in the brown of the smoke there, so factories stood out in fog and rain instead of
        /// fading like everything else. Here the smoke turns grey with the light, and thick haze gets its own color back.
        /// </summary>
        private void ColorSmoke()
        {
            if (_overcast == 0f && _overSmoke == 0f) return;
            Color smoke = Fade(Shader.GetGlobalVector(_smokeColor), 0.85f * _overcast) * (1f - 0.3f * _overcast);
            Shader.SetGlobalVector(_smokeColor, Color.Lerp(smoke, SkyNow.Read().Haze(_camera.transform.forward), _overSmoke));
        }

        /// <summary>Takes color out of a light and scales it, both the way real light adds up.</summary>
        private static Color Filter(Color c, float grey, float factor)
        {
            return grey == 0f && factor == 1f ? c : (Fade(c.linear, grey) * factor).gamma;
        }

        /// <summary>Moves a color toward a grey of the same brightness.</summary>
        public static Color Fade(Color c, float grey)
        {
            float g = c.r * 0.2126f + c.g * 0.7152f + c.b * 0.0722f;
            return Color.Lerp(c, new Color(g, g, g, c.a), grey);
        }

        private static Color Tone(float warmth, float tint)
        {
            if (warmth == 0f && tint == 0f) return Color.white;
            float[] t = Grading.Tone(warmth, tint);
            return new Color(t[0], t[1], t[2], 1f);
        }

        /// <summary>
        /// Call from IThreadingExtension.OnUpdate, right after the game has written its own time. Only the picture changes:
        /// SimulationManager keeps its clock, so traffic, budgets and crime follow the real hour.
        /// </summary>
        public void ShowTime(float hour)
        {
            if (InfoManager.instance.CurrentMode != InfoManager.InfoMode.None) return;
            // Same conversion and shader value as SimulationManager.Update.
            _day.m_TimeOfDay = SimulationManager.Lagrange4(hour, 0f, SimulationManager.SUNRISE_HOUR, SimulationManager.SUNSET_HOUR, 24f, 0f, 6f, 18f, 24f);
            Shader.SetGlobalVector("_DayNightTime", new Vector4(hour, hour / 24f, hour * Mathf.PI * 2f, hour * Mathf.PI / 12f));
            _day.Refresh();
        }

        /// <summary>
        /// True when the game or the player has picked another color table since last time. The game keeps one wrapper and swaps
        /// the texture inside it, so the texture has to be compared too.
        /// </summary>
        public bool MapTableChanged
        {
            get { return !ReferenceEquals(_lut.m_LUT, _shown) || (_map != null && !ReferenceEquals(_map.texture, _mapTexture)); }
        }

        public void ReadNewMapTable()
        {
            if (_own == null || !ReferenceEquals(_lut.m_LUT, _own)) _map = _lut.m_LUT;
            _mapTexture = _map == null ? null : _map.texture;
            _shown = _lut.m_LUT;
            _mapRead = false;
            _hasBuilt = false;
        }

        public void Restore()
        {
            if (_lut != null && ReferenceEquals(_lut.m_LUT, _own)) _lut.m_LUT = _map;
            if (_day != null)
            {
                _day.m_bloomIntensity = _bloom; _day.m_bloomSampleDistance = _bloomReach; _day.m_bloomThreshold = _bloomFrom;
                _day.m_filmGrainAmountScalar = _grain;
                _grainEffect.Hide(false);
                if (_film != null) _film.m_AmountScalar = _grain.Evaluate(_day.m_TimeOfDay);
                _day.m_SunIntensity = _sunIntensity; _day.m_MoonIntensity = _moonIntensity; _day.m_Exposure = _exposure;
                _day.m_RayleighScattering = _rayleigh; _day.m_MieScattering = _mie;
                _day.m_SunAnisotropyFactor = _sunAnisotropy; _day.m_SunSize = _sunSize; _day.m_MoonSize = _moonSize; _day.m_StarsIntensity = _stars; _day.m_OuterSpaceIntensity = _space;
                _day.m_NightHorizonColor = _nightHorizon; _day.m_NightZenithColor = _nightZenith;
                _day.m_Latitude = _latitude; _day.m_Longitude = _longitude;
                _day.m_WaveLengths = _waves;
            }
            if (_fog != null)
            {
                _choice = "Game"; _haze = 0f; _hazeStart = 1f; _infoView = false;
                ApplyAir();
                _fog.m_HorizonHeight = _horizon;
                _fog.m_PollutionAmount = _smog;
            }
            if (_clouds != null) _clouds.m_MaxCoverage = _maxCoverage;
            ApplySprites(null, true);
            QualitySettings.shadowDistance = _shadowDistance.Back(QualitySettings.shadowDistance);
            if (_camera != null) _blur.Set(1f);
            RestoreSplits();
            if (_sun != null) { _sun.shadowStrength = _sunShadow; _sun.shadowCustomResolution = _sunResolution; }
            if (_moon != null) { _moon.shadowStrength = _moonShadow; _moon.shadowCustomResolution = _moonResolution; }
            _ownRain.Destroy();
            _ownClouds.Destroy();
            _mist.Destroy();
            if (_own != null) UnityEngine.Object.Destroy(_own);
            if (_texture != null) UnityEngine.Object.Destroy(_texture);
            _own = null; _texture = null;
        }

        /// <summary>Slider values after Strength. With original set, every value is the game's own.</summary>
        public struct Values
        {
            private readonly Settings _settings;
            private readonly bool _original;

            public Values(Settings s, bool original) { _settings = s; _original = original; }

            public float this[P id]
            {
                get
                {
                    Param p = Params.Get(id);
                    if (_original) return p.Game;
                    return p.PartOfLook ? Mathf.Lerp(p.Game, _settings[id], _settings[P.Strength] / 100f) : _settings[id];
                }
            }

            public float Share(P id) { return this[id] / 100f; }
            public float Balance(P id) { return this[id] / 100f; }
        }

        private void ApplyColors(Values v, Settings s, bool original)
        {
            if (original)
            {
                _lut.m_LUT = _shown = _map;
                return;
            }
            if (_own == null)
            {
                _texture = new Texture3D(Grading.Size, Grading.Size, Grading.Size, TextureFormat.ARGB32, false);
                _texture.name = "CS1_Visuals";
                _own = ScriptableObject.CreateInstance<Texture3DWrapper>();
                _own.name = "CS1_Visuals";
                _own.texture = _texture;
            }
            if (_lutKey != s.Lut) { _lutKey = s.Lut; _hasBuilt = false; ReadOwnTable(); }
            if (!_mapRead) { _mapRead = true; _mapTable = ReadTable(_map == null ? null : _map.texture, out _mapSize); }

            Grading.Settings g = new Grading.Settings();
            g.Brightness = v.Balance(P.Brightness);
            g.Contrast = v.Balance(P.Contrast);
            g.Saturation = v.Balance(P.Saturation);
            g.Warmth = v.Balance(P.Warmth);
            g.Tint = v.Balance(P.Tint);
            g.Darks = v.Balance(P.Darks);
            g.Brights = v.Balance(P.Brights);
            // Strength fades from the game's own table to the chosen one. Without a chosen one, the look says how much of the game's to use.
            bool own = _ownTable != null;
            g.GameTable = own ? 1f - v.Share(P.Strength) : v.Share(P.ColorTable);
            g.OwnTable = own ? v.Share(P.Strength) * s[P.ColorTable] / 100f : 0f;
            if (!_hasBuilt || !g.Equals(_built))
            {
                Grading.Build(g, _mapTable, _mapSize, _ownTable, _ownSize, _table);
                for (int i = 0, t = 0; i < _pixels.Length; i++, t += 3)
                    _pixels[i] = new Color32((byte)(_table[t] * 255f + 0.5f), (byte)(_table[t + 1] * 255f + 0.5f), (byte)(_table[t + 2] * 255f + 0.5f), 255);
                _texture.SetPixels32(_pixels);
                _texture.Apply(false);
                _built = g;
                _hasBuilt = true;
            }
            _lut.m_LUT = _shown = _own;
        }

        private void ReadOwnTable()
        {
            _ownTable = null;
            LutProblem = null;
            if (_lutKey.Length == 0) return;
            bool own;
            string problem;
            Texture3D source = Luts.Load(_lutKey, out own, out problem);
            LutProblem = problem;
            try { _ownTable = ReadTable(source, out _ownSize); }
            finally { if (own) UnityEngine.Object.Destroy(source); }
        }

        /// <summary>Returns null when there is no table, or none that can be read.</summary>
        private static float[] ReadTable(Texture3D source, out int size)
        {
            size = 0;
            if (source == null || source.width < 2) return null;
            Color[] p;
            try { p = source.GetPixels(); }
            catch (UnityException e)
            {
                // Some tables cannot be read back. The rest of the mod works without it.
                Mod.Log("The color correction could not be read and is left out. " + e.Message);
                return null;
            }
            if (p.Length != source.width * source.width * source.width) return null;
            size = source.width;
            float[] table = new float[p.Length * 3];
            for (int i = 0; i < p.Length; i++)
            {
                table[i * 3] = p[i].r;
                table[i * 3 + 1] = p[i].g;
                table[i * 3 + 2] = p[i].b;
            }
            return table;
        }

        private static float ShadowStrength(float original, float change)
        {
            return change >= 0f ? Mathf.Lerp(original, 1f, change) : Mathf.Lerp(original, original * 0.4f, -change);
        }

        private static Gradient Scaled(Gradient source, Color factor)
        {
            if (source == null || factor == Color.white) return source;
            GradientColorKey[] keys = source.colorKeys;
            for (int i = 0; i < keys.Length; i++)
            {
                Color c = keys[i].color;
                // The game's sky turns dark again near the horizon, and then to garbage, when a color here is above this. It also divides by red, so
                // at 0 the whole screen would be black at night. Unity keeps these colors in 256 steps, so it takes more than one of them.
                for (int k = 0; k < 3; k++) c[k] = Mathf.Clamp(c[k] * factor[k], Mathf.Min(c[k], 0.01f), Mathf.Max(c[k], 0.75f));
                keys[i].color = c;
            }
            Gradient g = new Gradient();
            g.SetKeys(keys, source.alphaKeys);
            return g;
        }

        public static AnimationCurve Scaled(AnimationCurve source, float factor) { return Scaled(source, factor, float.MaxValue); }

        private static AnimationCurve Scaled(AnimationCurve source, float factor, float most)
        {
            if (factor == 1f || source == null) return source;
            Keyframe[] keys = source.keys;
            for (int i = 0; i < keys.Length; i++)
            {
                bool cut = keys[i].value * factor > most;
                keys[i].value = cut ? most : keys[i].value * factor;
                keys[i].inTangent = cut ? 0f : keys[i].inTangent * factor;
                keys[i].outTangent = cut ? 0f : keys[i].outTangent * factor;
            }
            AnimationCurve c = new AnimationCurve(keys);
            c.preWrapMode = source.preWrapMode;
            c.postWrapMode = source.postWrapMode;
            return c;
        }
    }
}
