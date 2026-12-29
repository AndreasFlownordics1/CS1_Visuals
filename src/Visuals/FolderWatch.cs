using System.IO;

namespace CS1Visuals
{
    /// <summary>
    /// Tells when something has come or gone in a few folders, such as an item the player has just subscribed to. Asking costs next to nothing.
    /// Knows nothing about Unity or the game.
    /// </summary>
    public class FolderWatch
    {
        /// <summary>Seconds between two looks.</summary>
        public const float Every = 2f;
        /// <summary>How many times it tells again after a change, because Steam can still be filling the new folder.</summary>
        public const int Again = 4;

        private readonly string[] _folders;
        private string _stamp;
        private float _next;
        private int _left;

        public FolderWatch(params string[] folders)
        {
            _folders = folders;
            _stamp = Stamp();
        }

        /// <summary>True when it is time to search the folders again.</summary>
        /// <param name="now">Seconds on any clock.</param>
        public bool Changed(float now)
        {
            if (now < _next) return false;
            _next = now + Every;
            string stamp = Stamp();
            bool changed = stamp != _stamp;
            _stamp = stamp;
            if (changed) _left = Again + 1;
            if (_left == 0) return false;
            _left--;
            return true;
        }

        /// <summary>Windows gives a folder a new time whenever something in it is added or removed.</summary>
        private string Stamp()
        {
            string all = "";
            foreach (string f in _folders)
                try { if (!string.IsNullOrEmpty(f) && Directory.Exists(f)) all += Directory.GetLastWriteTimeUtc(f).Ticks + " "; }
                catch (IOException) { }
            return all;
        }
    }
}
