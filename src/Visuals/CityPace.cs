using UnityEngine;

namespace CS1Visuals
{
    /// <summary>
    /// Lets the city live more slowly than the game's slowest speed, so the processor has less to work out in every second.
    /// The game takes one step for every beat of Unity's fixed clock, 60 in a second, and nothing else in the game follows that clock.
    /// With fewer beats there are fewer steps, while the camera, the panels and the time between two pictures stay as they are.
    /// </summary>
    public class CityPace
    {
        private const float Near = 1e-5f;
        // The clock as the game has it, and what it was set to here. 0 means that it has not been touched.
        private float _own, _set;

        /// <summary>To be called in every frame, right after the game has worked out how much time has passed in the city.</summary>
        /// <param name="share">1 is the game's own speed, and 0.2 a fifth of it.</param>
        public void EveryFrame(float share)
        {
            SimulationManager city = SimulationManager.instance;
            // A city that stands still costs no steps. The tools use the same beat, so they get all of it while the player builds.
            if (share >= 1f || city.FinalSimulationSpeed == 0) { Restore(); return; }
            float now = Time.fixedDeltaTime;
            // Someone else has set the clock since. That is the one to go by, and to leave behind.
            if (_set == 0f || Mathf.Abs(now - _set) > Near) _own = now;
            float wanted = _own / share;
            if (Mathf.Abs(now - wanted) > Near) Time.fixedDeltaTime = wanted;
            _set = wanted;
            // The game measures this against the real clock. Without it people would move their legs as fast as ever, and slide.
            city.m_simulationTimeDelta *= share;
            city.m_simulationTimeSpeed *= share;
        }

        public void Restore()
        {
            if (_set != 0f && Mathf.Abs(Time.fixedDeltaTime - _set) <= Near) Time.fixedDeltaTime = _own;
            _set = 0f;
        }
    }
}
