using UnityEngine;

namespace CS1Visuals
{
    /// <summary>
    /// The game's own northern lights, also on nights when the weather brings none. The weather itself is saved with the city, so it stays as it is.
    /// </summary>
    public class NorthernLights
    {
        private readonly SaraBorealisProperties _game;
        private readonly int _amount = Shader.PropertyToID("_Amount");
        private ImprovedPerlinNoise _noise;
        private Material _material;
        private Mesh _dome;
        /// <summary>From 0 to 1.</summary>
        public float Share;

        private NorthernLights(SaraBorealisProperties game) { _game = game; }

        /// <summary>Returns null when the map has none.</summary>
        public static NorthernLights Find()
        {
            SaraBorealisProperties game = Object.FindObjectOfType<SaraBorealisProperties>();
            return game == null || game.m_SkyMaterial == null || game.m_SkydomeBaseMesh == null ? null : new NorthernLights(game);
        }

        /// <summary>Call in every frame, when the game has drawn its own.</summary>
        /// <param name="dark">From 0 by day to 1 on a clear night.</param>
        public void Draw(float dark)
        {
            float amount = Share * dark;
            if (amount <= 0f) return;
            float weather = _game.isActiveAndEnabled ? _game.m_Control : 0f;
            if (weather > 0f)
            {
                // The game writes this again in every frame, so nothing has to be put back.
                if (amount > weather) _game.m_SkyMaterial.SetFloat(_amount, amount);
                return;
            }
            if (_material == null) Prepare();
            _material.SetFloat(_amount, amount);
            _material.SetFloat("_Speed", SimulationManager.instance.m_simulationTimer2 * _game.m_Speed);
            Graphics.DrawMesh(_dome, Vector3.zero, Quaternion.identity, _material, _game.m_SkyLayer);
        }

        public void Destroy()
        {
            if (_material == null) return;
            foreach (Texture t in new Texture[] { _noise.GetPermutationTable1D(), _noise.GetPermutationTable2D(), _noise.GetGradient4D() }) Object.Destroy(t);
            Object.Destroy(_dome);
            Object.Destroy(_material);
            _material = null;
        }

        private void Prepare()
        {
            // Making the noise starts Unity's random numbers over, for everything in the game.
            Random.State random = Random.state;
            _noise = new ImprovedPerlinNoise(_game.m_Seed);
            _noise.LoadResourcesFor4DNoise();
            Random.state = random;
            _material = new Material(_game.m_SkyMaterial);
            _material.SetTexture("_PermTable1D", _noise.GetPermutationTable1D());
            _material.SetTexture("_PermTable2D", _noise.GetPermutationTable2D());
            _material.SetTexture("_Gradient4D", _noise.GetGradient4D());
            _material.SetFloat("_Frequency", _game.m_Frequency);
            _material.SetFloat("_Lacunarity", _game.m_Lacunarity);
            _material.SetFloat("_Gain", _game.m_Gain);
            _material.SetFloat("_Power", _game.m_Power);
            // A little flatter than half a ball, as the game's own, and never out of sight.
            _dome = Object.Instantiate(_game.m_SkydomeBaseMesh);
            Vector3[] corners = _dome.vertices;
            for (int i = 0; i < corners.Length; i++) corners[i].y *= 0.85f;
            _dome.vertices = corners;
            _dome.bounds = new Bounds(Vector3.zero, Vector3.one * 2e9f);
        }
    }
}
