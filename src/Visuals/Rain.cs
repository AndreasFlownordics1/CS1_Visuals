using System;
using System.Reflection;
using UnityEngine;

namespace CS1Visuals
{
    /// <summary>
    /// Draws the game's own rain, or snow on winter maps, whatever the real weather is. The game draws it only while
    /// WeatherManager says it rains, and that value is saved with the city and read by the simulation, so it is not changed.
    /// Copies of the game's materials are drawn instead, with the values RainParticleProperties and RainProperties would use.
    /// </summary>
    public class Rain
    {
        private readonly RainParticleProperties _drops;
        private readonly RainProperties _streaks;
        private readonly Camera _camera;
        private readonly DayNightProperties _day;
        private readonly Material[] _dropMaterials = new Material[3];
        private readonly Mesh _dropMesh, _streakMesh;
        private readonly Material _streakMaterial;
        private readonly FieldInfo _streakOffset;
        private readonly float _spacing;

        /// <summary>Which of the game's two kinds of rain this map has, for the test report.</summary>
        public string Found { get { return (_dropMesh != null ? "drops " : "") + (_streakMesh != null ? "streaks" : ""); } }

        public Rain(RainParticleProperties drops, RainProperties streaks, Camera camera, DayNightProperties day)
        {
            _drops = drops; _streaks = streaks; _camera = camera; _day = day;
            if (drops != null && drops.isActiveAndEnabled)
            {
                string[] names = { "m_RainMaterialCopyX", "m_RainMaterialCopyY", "m_RainMaterialCopyZ" };
                for (int i = 0; i < names.Length; i++)
                {
                    Material m = Read(drops, names[i]) as Material;
                    if (m != null) _dropMaterials[i] = new Material(m);
                }
                object spacing = Read(drops, "m_GridSpacing");
                _spacing = spacing is float ? (float)spacing : 0f;
                if (_spacing > 0f) _dropMesh = Read(drops, "m_RainParticleMesh") as Mesh;
            }
            if (streaks != null && streaks.isActiveAndEnabled && streaks.m_RainMaterial != null)
            {
                _streakMaterial = new Material(streaks.m_RainMaterial);
                _streakMesh = Read(streaks, "m_RainSpindleMesh") as Mesh;
                _streakOffset = Field(streaks, "m_CameraMotionOffset");
            }
        }

        /// <summary>Call every frame while it should rain. The amounts are on the scale of the game's m_MaxRainIntensity.</summary>
        public void Draw(float drops, float streaks)
        {
            Transform view = _camera.transform;
            if (_dropMesh != null && _drops != null && drops > 0f)
            {
                Color c = _day.currentLightColor;
                Color light = new Color(Mathf.Sqrt(c.r), Mathf.Sqrt(c.g), Mathf.Sqrt(c.b), 1f);
                Vector3 near = view.position + view.forward * (8f + _camera.nearClipPlane);
                Vector3 place = new Vector3(Mathf.Round(near.x / _spacing) * _spacing, Mathf.Floor(near.y), Mathf.Round(near.z / _spacing) * _spacing);
                foreach (Material m in _dropMaterials)
                {
                    if (m == null) continue;
                    m.SetFloat("_SimSpeed", _drops.ForceRainMotionBlur ? 1f : SimulationManager.instance.m_simulationTimeSpeed);
                    m.SetColor("_RainLightColor", light);
                    m.SetFloat("_RainIntensity", drops);
                    m.SetVector("_CameraForward", view.forward);
                    m.SetVector("_RainGridPosition", place);
                    Graphics.DrawMesh(_dropMesh, place, Quaternion.identity, m, _drops.m_RainLayer);
                }
            }
            if (_streakMesh != null && _streaks != null && streaks > 0f)
            {
                float turned = _streakOffset == null ? 0f : (float)_streakOffset.GetValue(_streaks);
                _streakMaterial.SetVector("_CameraMotionOffset", new Vector4(turned * 0.005f, view.position.y * 0.05f, 0f, 0f));
                _streakMaterial.SetFloat("_RainIntensity", streaks);
                Graphics.DrawMesh(_streakMesh, Vector3.zero, Quaternion.identity, _streakMaterial, _streaks.m_RainLayer);
            }
        }

        public void Destroy()
        {
            foreach (Material m in _dropMaterials) if (m != null) UnityEngine.Object.Destroy(m);
            if (_streakMaterial != null) UnityEngine.Object.Destroy(_streakMaterial);
        }

        internal static FieldInfo Field(object o, string name)
        {
            return o.GetType().GetField(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        }

        internal static object Read(object o, string name)
        {
            FieldInfo f = Field(o, name);
            return f == null ? null : f.GetValue(o);
        }
    }
}
