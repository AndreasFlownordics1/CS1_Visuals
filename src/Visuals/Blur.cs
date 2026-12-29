using System.Reflection;
using UnityEngine;

namespace CS1Visuals
{
    /// <summary>
    /// The game blurs what is far away, or the edges of the picture, as chosen in its options. CameraController turns that effect on
    /// and sets its size every frame. This scales the size, and at 0 it hides the effect.
    /// </summary>
    public class Blur
    {
        private readonly CameraController _camera;
        private readonly AnimationCurve _depthSize;
        private readonly FieldInfo _tiltSize;
        private readonly HiddenEffect _depth, _tilt;
        private readonly float _tiltAmount;

        public Blur(CameraController camera)
        {
            _camera = camera;
            _depthSize = camera.m_MaxBlurSize;
            _depth = new HiddenEffect(camera, "m_DepthOfField");
            _tilt = new HiddenEffect(camera, "m_TiltShift");
            _tiltSize = Rain.Field(camera, "m_DefaultMaxBlurSize");
            if (_tiltSize != null) _tiltAmount = (float)_tiltSize.GetValue(camera);
        }

        /// <param name="share">0 for none, 1 for as much as the game's options say.</param>
        public void Set(float share)
        {
            _camera.m_MaxBlurSize = GameState.Scaled(_depthSize, share);
            if (_tiltSize != null) _tiltSize.SetValue(_camera, _tiltAmount * share);
            _depth.Hide(share == 0f);
            _tilt.Hide(share == 0f);
        }

        /// <summary>Call right before the camera draws.</summary>
        public void StayOff()
        {
            _depth.StayOff();
            _tilt.StayOff();
        }
    }
}
