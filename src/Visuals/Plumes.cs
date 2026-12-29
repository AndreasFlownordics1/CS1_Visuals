using System.Collections.Generic;
using UnityEngine;

namespace CS1Visuals
{
    /// <summary>
    /// Smoke from chimneys, steam, dust and spray. The game lights them with the sun alone and never lays haze over them, so
    /// they were black under grey skies and stood out in fog. While that would show, their materials use our shader, which looks the same otherwise.
    /// </summary>
    public class Plumes
    {
        private const string GameShader = "Custom/Particles/Alpha Blended";
        private static readonly int Haze = Shader.PropertyToID("_PlumeHaze"), Light = Shader.PropertyToID("_PlumeLight");

        private readonly Shader _own, _game;
        private readonly List<Material> _materials = new List<Material>();
        private bool _on;

        public Plumes(Shader own)
        {
            _own = own;
            _game = Shader.Find(GameShader);
            if (_game == null) return;
            foreach (Material m in Resources.FindObjectsOfTypeAll<Material>()) if (m.shader == _game) _materials.Add(m);
        }

        /// <summary>How many of the game's materials this covers, for the test report.</summary>
        public int Count { get { return _materials.Count; } }

        /// <summary>How many puffs of smoke and steam the game shows now, for the picture test. Slow.</summary>
        /// <param name="kinds">Gets the name and number of each kind.</param>
        public int InAir(List<string> kinds)
        {
            int all = 0;
            foreach (ParticleSystemRenderer r in Object.FindObjectsOfType<ParticleSystemRenderer>())
            {
                int puffs = _materials.Contains(r.sharedMaterial) ? r.GetComponent<ParticleSystem>().particleCount : 0;
                if (puffs > 0) kinds.Add(r.name.Replace("(Clone)", "") + " " + puffs);
                all += puffs;
            }
            return all;
        }

        /// <summary>Call before the main camera draws.</summary>
        /// <param name="haze">How much thicker the air is than the game's own.</param>
        /// <param name="light">Light from grey skies, on top of what the game gives.</param>
        public void Show(float haze, Color light)
        {
            Use(haze > 0f || light.maxColorComponent > 0f);
            if (!_on) return;
            Shader.SetGlobalFloat(Haze, haze);
            Shader.SetGlobalVector(Light, light);
        }

        /// <summary>Gives the game its own shader back.</summary>
        public void Remove() { Use(false); }

        private void Use(bool own)
        {
            if (own == _on) return;
            _on = own;
            foreach (Material m in _materials) if (m != null) m.shader = own ? _own : _game;
        }
    }
}
