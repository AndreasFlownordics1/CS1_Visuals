using System.Reflection;
using UnityEngine;

namespace CS1Visuals
{
    /// <summary>
    /// The game colors its clouds from the sunlight table, which makes them brown, and draws none in clear weather.
    /// This draws a copy of them with any cover and color, and otherwise the values DayNightDynamicCloudsProperties would use.
    /// </summary>
    public class Clouds
    {
        private readonly DayNightDynamicCloudsProperties _game;
        private readonly DayNightProperties _day;
        private readonly Material _theirs, _material;
        private readonly Mesh _mesh;
        private readonly FieldInfo _position;

        public Clouds(DayNightDynamicCloudsProperties game, DayNightProperties day)
        {
            _game = game; _day = day;
            if (game == null || !game.isActiveAndEnabled) return;
            _theirs = Rain.Read(game, "m_CloudMaterial") as Material;
            _position = Rain.Field(game, "m_CloudPosition");
            if (_theirs == null || _position == null) return;
            _material = new Material(_theirs);
            _mesh = Rain.Read(game, "m_SkydomeMesh") as Mesh;
        }

        /// <summary>False when the map has no clouds of its own to copy.</summary>
        public bool Works { get { return _mesh != null && _game != null; } }

        /// <summary>The material of the clouds in the sky now, ours or the game's, or null when there are none.</summary>
        public Material Shown { get; private set; }

        /// <summary>Call every frame while the game draws its own clouds.</summary>
        public void LeaveToGame(float coverage) { Shown = coverage > 0f ? _theirs : null; }

        /// <summary>Call every frame while the game itself draws no clouds.</summary>
        /// <param name="coverage">From 0 to 1.</param>
        /// <param name="white">How far the light on the clouds goes from the game's color to white, from 0 to 1.</param>
        /// <param name="brightness">Strength of the light on them, 1 for the game's own.</param>
        /// <param name="grey">How far their shaded parts go from the color of the sky to grey, from 0 to 1.</param>
        public void Draw(float coverage, float white, float brightness, float grey)
        {
            Shown = null;
            if (!Works || coverage <= 0f) return;
            Shown = _material;
            // The game's own position is moved on, so the clouds do not jump when the game takes over.
            float wind = WeatherManager.instance.m_windDirection * Mathf.Deg2Rad;
            Vector2 way = _game.m_WindForce * new Vector2(Mathf.Sin(wind), Mathf.Cos(wind)) * (_game.m_NoiseTiling * SimulationManager.instance.m_simulationTimeDelta);
            Vector4 p = (Vector4)_position.GetValue(_game);
            if (way != Vector2.zero)
            {
                p += new Vector4(way.x, way.y, way.x * _game.m_EvolutionSpeed, way.y * _game.m_EvolutionSpeed);
                _position.SetValue(_game, p);
            }
            bool linear = _day.m_UseLinearSpace;
            float light = Mathf.Max(Mathf.Pow(0.25f, linear ? 1.5f : 1f), _day.DayTime) * Mathf.Sqrt(_day.m_Exposure);
            Color sun = _day.currentLightColor, sky = _day.currentSkyColor;
            _material.SetVector("_ColorFromLight", GameState.Fade(linear ? sun.linear : sun, white) * light * brightness);
            _material.SetVector("_ColorFromSky", GameState.Fade(linear ? sky.linear : sky, grey) * light);
            Vector3 up = (Vector3)Rain.Read(_game, "m_PlanetNormal");
            Vector3 across = Vector3.Cross(Vector3.right, up).normalized;
            _material.SetVector("_CloudPosition", p);
            _material.SetFloat("_Coverage", coverage);
            _material.SetFloat("_NoiseTiling", _game.m_NoiseTiling);
            _material.SetVector("_PlanetCenterKm", (Vector3)Rain.Read(_game, "m_PlanetCenterKm"));
            _material.SetVector("_PlanetNormal", up);
            _material.SetVector("_PlanetTangent", Vector3.Cross(up, across));
            _material.SetVector("_PlanetBiTangent", across);
            _material.SetVector("_SunDirection", _day.sunDir);
            Graphics.DrawMesh(_mesh, new Vector3(0f, _game.m_HorizonOffset, 0f), Quaternion.identity, _material, _game.m_CloudLayer);
        }

        public void Destroy() { if (_material != null) Object.Destroy(_material); }
    }
}
