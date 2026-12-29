using UnityEngine;

namespace CS1Visuals
{
    /// <summary>
    /// The color of the game's sky and haze at this moment, worked out from what the game tells its shaders about air, dust, sun and night sky.
    /// The same as Air in shaders/Air.cginc.
    /// </summary>
    public struct SkyNow
    {
        private static readonly int AirId = Shader.PropertyToID("_BetaR"), DustId = Shader.PropertyToID("_BetaM"), DustGlowId = Shader.PropertyToID("_MieConst");
        private static readonly int AroundSunId = Shader.PropertyToID("_MiePhase_g"), SunId = Shader.PropertyToID("_SunDir"), DaylightId = Shader.PropertyToID("_SkyMultiplier");
        private static readonly int ZenithId = Shader.PropertyToID("_NightZenithColor"), HorizonId = Shader.PropertyToID("_NightHorizonColor");
        private static readonly int ToneId = Shader.PropertyToID("_ColorCorrection"), HazeId = Shader.PropertyToID("_FogParams1");

        private Vector4 _air, _dust, _dustGlow, _aroundSun, _daylight, _zenith, _horizon, _tone;
        private Vector3 _toSun;

        public static SkyNow Read()
        {
            return new SkyNow
            {
                _air = Shader.GetGlobalVector(AirId), _dust = Shader.GetGlobalVector(DustId), _dustGlow = Shader.GetGlobalVector(DustGlowId), _aroundSun = Shader.GetGlobalVector(AroundSunId),
                _daylight = Shader.GetGlobalVector(DaylightId), _zenith = Shader.GetGlobalVector(ZenithId), _horizon = Shader.GetGlobalVector(HorizonId), _tone = Shader.GetGlobalVector(ToneId),
                _toSun = Shader.GetGlobalVector(SunId)
            };
        }

        /// <summary>The color the game gives its haze near the ground in this direction.</summary>
        public Color Haze(Vector3 view)
        {
            Vector4 haze = Shader.GetGlobalVector(HazeId);
            return At(Vector3.Dot(view.normalized, _toSun), haze.y, haze.z);
        }

        /// <summary>The average of the whole sky, from nine places at three heights.</summary>
        public Color Average()
        {
            Color sum = Color.clear;
            for (int height = 0; height < 3; height++)
                for (int side = 0; side < 3; side++) sum += At(side == 0 ? -0.5f : side == 1 ? 0f : 0.6f, height == 0 ? 0.21f : height == 1 ? 0.51f : 0.86f, 1f);
            return sum / 9f;
        }

        /// <param name="sun">The cosine of the angle to the sun.</param>
        /// <param name="way">How much air and dust lie in the way: less, the higher in the sky.</param>
        /// <param name="glare">How much of the dust shines around the sun.</param>
        private Color At(float sun, float way, float glare)
        {
            float airWay = 8f / way, dustWay = 1.2f / way;
            float shine = dustWay * glare * _aroundSun.x * Mathf.Pow(_aroundSun.y - _aroundSun.z * sun, -1.5f), red = 1f;
            Color color = Color.black;
            for (int i = 0; i < 3; i++)
            {
                float night = _zenith[i] * airWay;
                night *= 2f - night;
                float through = Mathf.Exp(-(_air[i] * airWay + _dust[i] * dustWay));
                float light = _daylight.x * (1f - through - through * night) + through * night;
                if (i == 0) red = Mathf.Max(light, 1e-6f);
                float sum = light * (0.75f + shine * _dustGlow[i] / red) * (1f + sun * sun) * _daylight.y + night * _horizon[i];
                color[i] = Mathf.Pow((1f - Mathf.Exp(-sum)) * _tone.x, _tone.y);
            }
            return color;
        }
    }
}
