using System;
using UnityEngine;

namespace CS1Visuals
{
    /// <summary>
    /// Shows more of the detail the city's textures have. The farther away something is, the smaller a copy of its texture is read, so that it
    /// does not flicker. When many pictures are added up there is no flicker, and slightly larger copies can be read.
    /// </summary>
    public class TextureDetail
    {
        private Texture2D[] _textures;
        private float[] _own;
        private float _change;

        /// <param name="change">0 for the game's own detail. At -1 the copies are twice as large.</param>
        public void Set(float change)
        {
            if (change == _change) return;
            _change = change;
            if (_textures == null)
            {
                _textures = Array.FindAll(Resources.FindObjectsOfTypeAll<Texture2D>(), delegate(Texture2D t) { return t.mipmapCount > 1; });
                _own = Array.ConvertAll(_textures, delegate(Texture2D t) { return t.mipMapBias; });
            }
            // One that is gone belonged to something the game has removed.
            for (int i = 0; i < _textures.Length; i++) if (_textures[i] != null) _textures[i].mipMapBias = _own[i] + change;
        }

        /// <summary>For the test report.</summary>
        public string State { get { return _textures == null ? "as the game reads them" : _textures.Length + " textures, change " + _change; } }
    }
}
