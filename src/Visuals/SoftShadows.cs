using UnityEngine;
using UnityEngine.Rendering;

namespace CS1Visuals
{
    /// <summary>
    /// Shadows that are sharp where something meets the ground and get softer with the distance to what casts them. Before Unity lights the
    /// picture, it collects the shadows of sun and moon in one pass over the whole screen. That pass is replaced with shaders/Shadows.shader.
    /// </summary>
    public class SoftShadows
    {
        private const BuiltinShaderType Pass = BuiltinShaderType.ScreenSpaceShadows;
        /// <summary>The widest half edge in meters, and the narrowest one in pixels of the shadow map.</summary>
        private const float Widest = 3f, Narrowest = 1f;
        private static readonly int Soft = Shader.PropertyToID("_CS1VSoft");

        private readonly Shader _own, _unity;
        private bool _on;

        private SoftShadows(Shader own, Shader unity) { _own = own; _unity = unity; }

        /// <summary>Returns null when it does not run on this PC, or when another mod already has a pass of its own.</summary>
        public static SoftShadows Create(Shader own)
        {
            if (own == null || !own.isSupported || GraphicsSettings.GetShaderMode(Pass) != BuiltinShaderMode.UseBuiltin) return null;
            // Unity does not go back to its own shader by itself. Without it there is no way back, so then nothing is replaced.
            Shader unity = GraphicsSettings.GetCustomShader(Pass);
            if (unity == null) unity = Shader.Find("Hidden/Internal-ScreenSpaceShadows");
            return unity == null ? null : new SoftShadows(own, unity);
        }

        /// <param name="width">Half the width of a soft edge for each meter between the ground and what casts the shadow. 0 for Unity's own edges.</param>
        /// <param name="step">Turns the pattern of samples in every picture. Only for pictures that are added up afterwards, or the edges flicker.</param>
        public void Show(float width, int step)
        {
            bool on = width > 0f;
            if (on) Shader.SetGlobalVector(Soft, new Vector4(width, Widest, Narrowest, step));
            if (on == _on) return;
            _on = on;
            GraphicsSettings.SetCustomShader(Pass, on ? _own : _unity);
            GraphicsSettings.SetShaderMode(Pass, on ? BuiltinShaderMode.UseCustom : BuiltinShaderMode.UseBuiltin);
        }

        public void Remove() { Show(0f, 0); }
    }
}
