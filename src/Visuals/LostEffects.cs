using System;
using System.Collections.Generic;

namespace CS1Visuals
{
    /// <summary>
    /// Props whose light or smoke is missing, mostly because the asset it came from is gone. The game draws a prop's effects without
    /// looking whether they are there. The error that follows ends its work for that frame, so every prop after that one disappears.
    /// The empty places are taken out. They are not put back at the end, because the error would come back with them.
    /// </summary>
    public static class LostEffects
    {
        private const int Named = 10;

        /// <summary>To be called when every mod has finished loading, since others may still fill the empty places until then.</summary>
        /// <returns>How many props had an effect missing.</returns>
        public static int Clear()
        {
            int props = 0, effects = 0;
            string names = "";
            int count = PrefabCollection<PropInfo>.LoadedCount();
            for (int i = 0; i < count; i++)
            {
                PropInfo prop = PrefabCollection<PropInfo>.GetLoaded((uint)i);
                if (prop == null || prop.m_effects == null) continue;
                int lost = 0;
                foreach (PropInfo.Effect e in prop.m_effects) if (e.m_effect == null) lost++;
                if (lost == 0) continue;
                List<PropInfo.Effect> kept = new List<PropInfo.Effect>();
                foreach (PropInfo.Effect e in prop.m_effects) if (e.m_effect != null) kept.Add(e);
                prop.m_effects = kept.ToArray();
                // Only ever turned off. Where it is off already, another mod may have wanted that.
                if (kept.Count == 0) prop.m_hasEffects = false;
                effects += lost;
                if (props++ < Named) names += (names == "" ? "" : ", ") + prop.name;
            }
            if (props > 0) Mod.Log("Props with a missing effect, which would stop the game from drawing the props after them: " + props + ", with " + effects + " effects taken out (" + names + (props > Named ? ", ..." : "") + ").");
            return props;
        }
    }
}
