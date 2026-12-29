using System.Reflection;
using UnityEngine;

namespace CS1Visuals
{
    /// <summary>
    /// One of the camera's own effects. CameraController turns it on in every frame. Without its reference to the effect it leaves it alone,
    /// so the effect stays off and costs nothing. With the reference back it turns the effect on again by itself.
    /// </summary>
    public class HiddenEffect
    {
        private readonly object _camera;
        private readonly FieldInfo _field;
        private readonly Behaviour _effect;
        private bool _hidden, _wasEnabled;

        /// <param name="field">The name of the field in which CameraController keeps the effect.</param>
        public HiddenEffect(object camera, string field)
        {
            _camera = camera;
            _field = camera == null ? null : camera.GetType().GetField(field, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            if (_field != null) _effect = _field.GetValue(camera) as Behaviour;
        }

        public void Hide(bool hidden)
        {
            if (_effect == null) return;
            if (hidden != _hidden)
            {
                if (hidden) _wasEnabled = _effect.enabled;
                _field.SetValue(_camera, hidden ? null : _effect);
                if (!hidden) _effect.enabled = _wasEnabled;
            }
            _hidden = hidden;
            StayOff();
        }

        /// <summary>Call right before the camera draws. The game turns some effects on again when an info view closes.</summary>
        public void StayOff() { if (_hidden && _effect != null && _effect.enabled) _effect.enabled = false; }
    }
}
