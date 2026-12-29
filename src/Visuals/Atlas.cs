using UnityEngine;
using UnityEngine.Rendering;

namespace CS1Visuals
{
    /// <summary>
    /// A larger picture for the game to draw many small things into, with smaller copies for those far away. Uses only Unity, so it
    /// can be tested in the editor.
    /// </summary>
    public class Atlas
    {
        private static readonly int Leaves = Shader.PropertyToID("_CS1VLeaves");

        /// <summary>Color with shade in the alpha, the direction leaves face with their opacity in the alpha, and the view from the sun.</summary>
        public readonly RenderTexture Color, Directions, Shadows;
        private readonly CommandBuffer _smaller;

        /// <param name="shadows">Width of the view from the sun, or 0 for none.</param>
        /// <param name="shrink">Keeps thin leaves in the smaller copies. Null lets Unity make plain ones.</param>
        public Atlas(int size, int shadows, Material shrink)
        {
            // Stored as sRGB, because dark green in plain light values has only a handful of steps.
            Color = Picture("color", size, RenderTextureReadWrite.sRGB, true, shrink == null);
            Directions = Picture("directions", size, RenderTextureReadWrite.Linear, true, shrink == null);
            if (shadows > 0) Shadows = Picture("shadows", shadows, RenderTextureReadWrite.Linear, false, false);
            if (shrink != null) _smaller = Record(size, shrink);
        }

        /// <summary>Call after the game has drawn into the pictures and before they are used.</summary>
        public void MakeSmaller()
        {
            if (_smaller == null) return;
            RenderTexture before = RenderTexture.active;
            bool stored = GL.sRGBWrite;
            // Without this every copy is darker than the one before it.
            try
            {
                GL.sRGBWrite = true;
                Graphics.ExecuteCommandBuffer(_smaller);
            }
            finally { RenderTexture.active = before; GL.sRGBWrite = stored; }
        }

        public void Destroy()
        {
            if (_smaller != null) _smaller.Release();
            foreach (RenderTexture t in new RenderTexture[] { Color, Directions, Shadows })
            {
                if (t == null) continue;
                t.Release();
                Object.Destroy(t);
            }
        }

        private static RenderTexture Picture(string name, int size, RenderTextureReadWrite mode, bool copies, bool automatic)
        {
            // The game needs the depth to draw the nearest leaf, and 16 bits are too few to tell one leaf from the next.
            RenderTexture t = new RenderTexture(size, size, 24, RenderTextureFormat.ARGB32, mode);
            t.name = "CS1_Visuals " + name;
            t.filterMode = copies ? FilterMode.Trilinear : FilterMode.Point;
            t.useMipMap = copies;
            t.autoGenerateMips = automatic;
            return t;
        }

        private CommandBuffer Record(int size, Material shrink)
        {
            CommandBuffer b = new CommandBuffer { name = "CS1_Visuals smaller trees" };
            RenderTargetIdentifier color = Color, directions = Directions;
            int lastColor = 0, lastDirections = 0;
            for (int level = 1; size >> level > 0; level++)
            {
                int width = size >> level, newColor = Shader.PropertyToID("_CS1VColor" + level), newDirections = Shader.PropertyToID("_CS1VDirections" + level);
                b.GetTemporaryRT(newDirections, width, width, 0, FilterMode.Point, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear);
                b.GetTemporaryRT(newColor, width, width, 0, FilterMode.Point, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
                b.SetGlobalTexture(Leaves, directions);
                b.Blit(directions, newDirections, shrink, 0);
                b.Blit(color, newColor, shrink, 1);
                // A picture cannot be read while one of its own copies is drawn, so each is made beside it first.
                b.CopyTexture(newDirections, 0, 0, Directions, 0, level);
                b.CopyTexture(newColor, 0, 0, Color, 0, level);
                if (level == 1) b.Blit(newColor, color, shrink, 2);
                else
                {
                    b.ReleaseTemporaryRT(lastDirections);
                    b.ReleaseTemporaryRT(lastColor);
                }
                directions = lastDirections = newDirections;
                color = lastColor = newColor;
            }
            b.ReleaseTemporaryRT(lastDirections);
            b.ReleaseTemporaryRT(lastColor);
            return b;
        }
    }

    /// <summary>Sits beside the camera that draws the pictures and tells when they are new.</summary>
    public class AtlasCamera : MonoBehaviour
    {
        /// <summary>Set to the current atlas, or null while the game uses its own pictures.</summary>
        public Atlas Atlas;
        public bool Drawn;

        // Empty space faces the camera. The game leaves it black there, which turns the light around at the edge of every leaf.
        private static readonly Color Facing = new Color(0.5f, 0.5f, 0.5f, 0f).gamma, Nothing = new Color(0f, 0f, 0f, 0f);
        private Camera _camera;

        private void OnPreCull()
        {
            if (_camera == null) _camera = GetComponent<Camera>();
            _camera.backgroundColor = Atlas != null && _camera.targetTexture == Atlas.Directions ? Facing : Nothing;
        }

        private void OnPostRender() { Drawn = true; }
    }
}
