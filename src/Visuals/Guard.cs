using System;
using System.Collections.Generic;

namespace CS1Visuals
{
    /// <summary>
    /// Decides when to lower or raise quality. No Unity types, so it can be tested outside the game.
    /// Graphics time cannot be read in this Unity version. Each step is therefore a trial: if it does not help, it is taken back.
    /// Every view of the city has its own speed, so a trial compares the moments right before and after the step while the camera stands still.
    /// </summary>
    public class Guard
    {
        public const int ShadowSize = 0, ShadowRange = 1, Trees = 2, Details = 3, Corners = 4, Softness = 5, Levers = 6;
        /// <summary>Above this share of the time spent waiting, the graphics card sets the pace.</summary>
        public const float MuchWaiting = 0.15f;
        /// <summary>Below this share the processor does it alone. Then easier work for the graphics card cannot help.</summary>
        private const float LittleWaiting = 0.05f;

        private static readonly string[] Names = { "shadow size", "shadow range", "trees", "details", "corners", "soft edges" };
        // What to lower first: things that help the slow part of the PC and are hard to see. Fewer things to draw help the processor.
        private static readonly int[] ForProcessor = { Trees, Details, ShadowRange, ShadowSize, Softness, Corners }, ForCard = { ShadowSize, Softness, ShadowRange, Corners, Trees, Details };

        /// <summary>Seconds of play to look at before deciding whether the game is slow, right before a trial and during it, and to skip after a change.</summary>
        private const float Window = 8f, Sample = 2f, Trial = 10f, Settle = 0.5f;
        private const int Capacity = 2048, FewestFrames = 40;
        /// <summary>What is slow and what leaves room, against the goal. Then the share of the time and of the things to draw a step has to save.</summary>
        private const float SlowBy = 1.08f, Room = 0.97f, MustGain = 0.03f, MustSpare = 0.05f;
        /// <summary>How long one frame in a hundred may take when quality comes back, against the goal. A large city has small hiccups at any quality.</summary>
        private const float Hiccup = 2f;
        // Seconds with room before a step comes back, and before what did not help is tried again. Both grow, or the player would see the picture change all the time.
        private const float FirstWait = 60f, LongestWait = 960f, FirstRest = 600f, LongestRest = 2400f;

        private struct Step { public int Lever; public float Saved; }

        private readonly int[] _level = new int[Levers], _max = new int[Levers];
        private readonly bool[] _useless = new bool[Levers];
        /// <summary>The steps that have proved to help, the newest last.</summary>
        private readonly List<Step> _kept = new List<Step>();
        private float _sinceUseless, _sinceRaised = LongestWait, _roomy, _wait = FirstWait, _rest = FirstRest;

        private readonly float[] _frames = new float[Capacity], _sample = new float[Capacity];
        private int _count, _sampleCount, _slowWindows;
        private float _elapsed, _waited, _sampled;

        /// <summary>The lever that is wanted for a trial, or -1. While it is on trial also its level before that, and how the game ran then.</summary>
        private int _trial = -1, _from, _drawnBefore;
        private float _before;
        private bool _trying, _moved;

        /// <summary>True when the game stays too slow although every step has been tried.</summary>
        public bool OutOfSteps { get; private set; }
        /// <summary>The share of the time spent waiting for the graphics card lately. Negative when nobody can tell.</summary>
        public float Waiting { get; private set; }
        /// <summary>With vertical sync the game also waits when nothing is slow. Only a game that does not wait says something then.</summary>
        public bool Synced;
        /// <summary>True while a step is on trial. It may be gone again in a moment.</summary>
        public bool Trying { get { return _trying; } }
        /// <summary>What the last trial showed, for the log.</summary>
        public string Finding { get; private set; }

        public int Level(int lever) { return _level[lever]; }

        public bool Reduced { get { foreach (int l in _level) if (l > 0) return true; return false; } }

        /// <summary>Sets how many steps a lever may take. Returns true when a level had to change.</summary>
        public bool SetMax(int lever, int max)
        {
            if (_max[lever] == max) return false;
            _max[lever] = max;
            _useless[lever] = false;
            if (_level[lever] <= max)
            {
                if (_trial == lever && !_trying && _level[lever] == max) EndTrial();
                return false;
            }
            if (_trying) _level[_trial] = _from;
            for (int i = _kept.Count - 1; i >= 0 && _level[lever] > max; i--) if (_kept[i].Lever == lever) { _kept.RemoveAt(i); _level[lever]--; }
            _level[lever] = Math.Min(_level[lever], max);
            EndTrial();
            Restart();
            return true;
        }

        /// <summary>Goes back to full quality. Returns true when something was lowered.</summary>
        public bool Reset()
        {
            bool changed = Reduced;
            Array.Clear(_level, 0, Levers);
            Array.Clear(_useless, 0, Levers);
            _kept.Clear();
            _slowWindows = 0;
            _roomy = 0f;
            _wait = FirstWait;
            _rest = FirstRest;
            _sinceRaised = LongestWait;
            OutOfSteps = false;
            EndTrial();
            Restart();
            return changed;
        }

        /// <summary>Full quality except for one lever, for the picture test. Returns false when the lever cannot go that low.</summary>
        public bool Force(int lever, int level)
        {
            Reset();
            if (level > _max[lever]) return false;
            _level[lever] = level;
            return true;
        }

        /// <summary>Forgets the last moments, for example after a menu. Returns true when an unfinished trial was taken back.</summary>
        public bool Interrupt()
        {
            // A paused or changed scene is no longer comparable with the sample before the trial.
            bool undo = _trying;
            if (undo) _level[_trial] = _from;
            EndTrial();
            _slowWindows = 0;
            _roomy = 0f;
            Restart();
            return undo;
        }

        /// <summary>Call once per frame. Returns true when a level has changed.</summary>
        /// <param name="waiting">Seconds of this frame spent waiting for the graphics card.</param>
        /// <param name="still">Whether the camera stands still.</param>
        /// <param name="drawn">How many things the game drew in the last frame.</param>
        public bool Feed(float seconds, float waiting, float target, bool still, int drawn)
        {
            _sinceUseless += seconds;
            _sinceRaised += seconds;
            if (_trial >= 0)
            {
                if (!still) { _moved = true; if (!_trying) StartSample(); }
                _sampled += seconds;
                if (_sampled > 0f && _sampleCount < Capacity) _sample[_sampleCount++] = seconds;
                if (_trying && _moved && _sampled > 0f) return Judge(Surely(drawn) ? MustGain : 0f, drawn, false);
                if (_sampled >= (_trying ? Trial - Settle : Sample) && _sampleCount >= FewestFrames)
                {
                    float frame = Middle(_sample, _sampleCount);
                    if (_trying) return Judge(Lighter(drawn) ? 1f - frame / _before : 0f, drawn, true);
                    _trying = true;
                    _before = frame;
                    _drawnBefore = drawn;
                    _from = _level[_trial];
                    return Move(_trial, 1);
                }
                if (_trying) return false;
            }

            if (_count < Capacity) _frames[_count++] = seconds;
            _elapsed += seconds;
            _waited += waiting;
            if (_elapsed < Window || _count < FewestFrames) return false;
            Array.Sort(_frames, 0, _count);
            float median = _frames[_count / 2], p99 = _frames[(_count * 99 - 1) / 100];
            Waiting = _waited / _elapsed;
            if (Synced && Waiting > LittleWaiting) Waiting = -1f;
            _count = 0;
            _elapsed = _waited = 0f;
            return Decide(median, p99, target);
        }

        private bool Decide(float median, float p99, float target)
        {
            if (median > target * SlowBy)
            {
                _roomy = 0f;
                if (++_slowWindows < 2 || _trial >= 0) return false;
                if (_sinceUseless > _rest && Array.IndexOf(_useless, true) >= 0)
                {
                    _rest = Math.Min(_rest * 2f, LongestRest);
                    Array.Clear(_useless, 0, Levers);
                }
                foreach (int i in Waiting > MuchWaiting ? ForCard : ForProcessor)
                    if (!_useless[i] && _level[i] < _max[i] && (DrawsLess(i) || Waiting < 0f || Waiting > LittleWaiting))
                    {
                        _trial = i;
                        StartSample();
                        return false;
                    }
                OutOfSteps = true;
                return false;
            }

            _slowWindows = 0;
            OutOfSteps = false;
            EndTrial();
            if (_kept.Count == 0) return false;
            // The newest step comes back first, and only when there has been room for what it saved all the time.
            Step last = _kept[_kept.Count - 1];
            _roomy = p99 <= target * Hiccup && median <= target * Room * (1f - last.Saved) ? _roomy + Window : 0f;
            if (_roomy < _wait) return false;
            _kept.RemoveAt(_kept.Count - 1);
            _roomy = _sinceRaised = 0f;
            return Move(last.Lever, -1);
        }

        /// <summary>The levers that help the processor do it with fewer things to draw. The others only make the work of the graphics card easier.</summary>
        private static bool DrawsLess(int lever) { return lever == Trees || lever == Details; }

        /// <summary>Whether a lever does its work here. Without fewer things to draw, a faster game was only luck.</summary>
        private bool Lighter(int drawn) { return !DrawsLess(_trial) || _drawnBefore > 0 && drawn <= _drawnBefore * (1f - MustSpare); }

        /// <summary>Whether a step must help, also when there was no time to measure it.</summary>
        private bool Surely(int drawn) { return DrawsLess(_trial) ? Lighter(drawn) : Waiting > MuchWaiting; }

        /// <summary>Keeps the step or takes it back. Returns true when a level has changed.</summary>
        /// <param name="complete">False when the camera moved meanwhile. Then the trial ends here.</param>
        private bool Judge(float saved, int drawn, bool complete)
        {
            int lever = _trial, steps = _level[lever] - _from;
            Finding = string.Format("{0} step {1} saves {2:0.0} %{3}, {4} things to draw against {5}", Names[lever], _level[lever], 100f * saved, complete ? "" : " at least", drawn, _drawnBefore);
            if (saved < MustGain)
            {
                // Two steps together can show what one alone does not.
                if (complete && _level[lever] < _max[lever]) return Move(lever, 1);
                _useless[lever] = true;
                _sinceUseless = 0f;
                EndTrial();
                return Move(lever, -steps);
            }
            for (int i = 0; i < steps; i++) _kept.Add(new Step { Lever = lever, Saved = saved / steps });
            // Needed again soon after it came back, so next time it stays longer.
            if (_sinceRaised < 2f * _wait) _wait = Math.Min(2f * _wait, LongestWait);
            _rest = FirstRest;
            EndTrial();
            return false;
        }

        private void EndTrial()
        {
            _trial = -1;
            _trying = false;
        }

        private bool Move(int lever, int step)
        {
            _level[lever] += step;
            Restart();
            return true;
        }

        private void Restart()
        {
            _count = 0;
            _elapsed = _waited = 0f;
            StartSample();
        }

        private void StartSample()
        {
            _sampleCount = 0;
            _sampled = -Settle;
            _moved = false;
        }

        /// <summary>The average of the middle half. Neither hiccups nor a few quick frames change it.</summary>
        private static float Middle(float[] times, int count)
        {
            Array.Sort(times, 0, count);
            int skip = count / 4;
            float sum = 0f;
            for (int i = skip; i < count - skip; i++) sum += times[i];
            return sum / (count - 2 * skip);
        }
    }
}
