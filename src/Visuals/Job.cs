using System;
using System.Threading;

namespace CS1Visuals
{
    /// <summary>Work beside the game, such as reading files. The game's own thread looks at Done now and then and takes the result.</summary>
    public class Job
    {
        private readonly Thread _thread;
        private volatile bool _done;

        public bool Done { get { return _done; } }
        /// <summary>Why it failed, or null.</summary>
        public Exception Problem { get; private set; }

        public Job(Action work)
        {
            _thread = new Thread(delegate()
            {
                try { work(); }
                catch (Exception e) { Problem = e; }
                _done = true;
            });
            _thread.Name = "CS1_Visuals";
            _thread.IsBackground = true;
            _thread.Priority = ThreadPriority.BelowNormal;
            _thread.Start();
        }

        public void Wait() { _thread.Join(); }
    }
}
