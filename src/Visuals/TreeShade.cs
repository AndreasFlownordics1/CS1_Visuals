using System.Collections.Generic;
using UnityEngine;

namespace CS1Visuals
{
    /// <summary>
    /// The game's shader for distant trees does not read Unity's light in the shade. It has a color of its own, which the game sets before we
    /// change that light, so distant trees got black shade next to close ones. The game's smoke reads the same color and gets our light in
    /// another way, so only the materials of the trees get the new one.
    /// </summary>
    public class TreeShade
    {
        private static readonly int Ambient = Shader.PropertyToID("_AmbientColor"), Ours = Shader.PropertyToID("_TreeShade"),
            Directions = Shader.PropertyToID("_XYCAMap"), Shadows = Shader.PropertyToID("_ShadowAMap");
        /// <summary>The materials we have changed, each with a copy from before.</summary>
        private readonly Dictionary<Material, Material> _before = new Dictionary<Material, Material>();

        /// <summary>Call before the main camera draws, when the light of this frame is in place.</summary>
        public void BeforeDrawing()
        {
            // The same way as the game, so Unity does the same to the numbers. The last one is how dark shadows are.
            Shader.SetGlobalColor(Ours, RenderSettings.ambientSkyColor.linear);
            Vector4 shade = Shader.GetGlobalVector(Ours);
            shade.w = Shader.GetGlobalVector(Ambient).w;
            Material[] groups = RenderManager.instance.m_groupLayerMaterials;
            int layer = TreeManager.instance.m_treeLayer;
            if (groups != null && layer < groups.Length) Set(groups[layer], shade);
            for (uint i = 0; i < PrefabCollection<TreeInfo>.PrefabCount(); i++)
            {
                TreeInfo tree = PrefabCollection<TreeInfo>.GetPrefab(i);
                if (tree != null) Set(tree.m_lodMaterial, shade);
            }
        }

        private void Set(Material m, Vector4 shade)
        {
            if (m == null) return;
            if (!_before.ContainsKey(m)) _before.Add(m, new Material(m));
            m.SetVector(Ambient, shade);
        }

        public void Remove()
        {
            foreach (KeyValuePair<Material, Material> pair in _before)
            {
                Material m = pair.Key;
                if (m != null)
                {
                    // Unity cannot take a single value out of a material again. The pictures may have been replaced since the copy was made.
                    Texture color = m.mainTexture, directions = m.GetTexture(Directions), shadows = m.GetTexture(Shadows);
                    m.CopyPropertiesFromMaterial(pair.Value);
                    m.mainTexture = color;
                    m.SetTexture(Directions, directions);
                    m.SetTexture(Shadows, shadows);
                }
                Object.Destroy(pair.Value);
            }
            _before.Clear();
        }
    }
}
