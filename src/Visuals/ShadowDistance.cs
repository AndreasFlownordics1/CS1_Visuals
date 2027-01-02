namespace CS1Visuals
{
    /// <summary>
    /// How far away shadows are drawn, as a share of what the game or another mod asks for. The camera writes its distance in every frame, and
    /// only that number is changed. The settings it comes from belong to the game and to camera mods such as ACME. No Unity types.
    /// </summary>
    public class ShadowDistance
    {
        private float _asked, _given = -1f;

        /// <param name="now">The distance in use. Anything but the one given last time is a new wish from the camera.</param>
        /// <returns>The distance to use for this picture.</returns>
        public float Next(float now, float share)
        {
            // A camera that stands still for another mod writes nothing, and then the same number comes back.
            if (now != _given) _asked = now;
            _given = _asked * share;
            return _given;
        }

        /// <summary>The distance without this mod.</summary>
        public float Back(float now) { return now == _given ? _asked : now; }
    }
}
