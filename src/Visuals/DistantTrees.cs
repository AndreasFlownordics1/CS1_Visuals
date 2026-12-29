using UnityEngine;

namespace CS1Visuals
{
    /// <summary>
    /// The game draws every kind of tree into one small picture and shows pieces of it for all trees that are not close. With about 64
    /// pixels for each kind, thin leaves go missing. This gives the game larger pictures to draw into, also for grass and stones on the ground.
    /// </summary>
    public class DistantTrees
    {
        private const int GameTrees = 512, GameGround = 128;

        private readonly TreeManager _trees;
        private readonly DecorationRenderer _ground;
        private readonly Material _shrink;
        private readonly RenderTexture _color, _directions, _shadows, _groundColor, _groundDirections;
        private readonly AtlasCamera _watch;
        private Atlas _large, _largeGround;
        /// <summary>Width of the picture with trees: the one we should show, the one we show and the one we have made. 0 is the game's own.</summary>
        private int _wanted, _shown, _made;
        private int _wantedGround, _madeGround;

        /// <param name="shrink">Our shader for the smaller copies of each picture, or null to let Unity make plain ones.</param>
        public DistantTrees(Shader shrink)
        {
            _trees = TreeManager.instance;
            _color = _trees.m_renderDiffuseTexture;
            _directions = _trees.m_renderXycaTexture;
            _shadows = _trees.m_renderShadowTexture;
            _ground = Object.FindObjectOfType<DecorationRenderer>();
            // Another mod may have changed the pictures already. Then they stay as they are.
            if (_ground != null && (_ground.m_renderDiffuseTexture == null || _ground.m_renderDiffuseTexture.width != GameGround)) _ground = null;
            if (_ground != null) { _groundColor = _ground.m_renderDiffuseTexture; _groundDirections = _ground.m_renderXycaTexture; }
            if (_color == null || _directions == null || _shadows == null || _color.width != GameTrees || _trees.GetComponent<Camera>() == null)
            {
                Mod.Log("Another mod draws distant trees, so they are left alone.");
                return;
            }
            if (shrink != null) _shrink = new Material(shrink);
            _watch = _trees.gameObject.AddComponent<AtlasCamera>();
        }

        /// <summary>For the log and the test report.</summary>
        public string State
        {
            get
            {
                if (_watch == null) return "left alone";
                return PrefabCollection<TreeInfo>.PrefabCount() + " kinds of trees in " + (_shown == 0 ? "the game's " + GameTrees : _shown + (_shrink == null ? " with plain copies" : ""))
                    + ", grass " + (_ground == null ? "left alone" : _shown == 0 ? GameGround.ToString() : _madeGround.ToString()) + ", " + SystemInfo.graphicsMemorySize + " MB on the graphics card";
            }
        }

        public void Show(string quality, bool original)
        {
            if (_watch == null) return;
            _wanted = original ? 0 : Tiles.Size(PrefabCollection<TreeInfo>.PrefabCount(), quality, SystemInfo.graphicsMemorySize);
            _wantedGround = quality == "Light" ? 256 : 512;
        }

        /// <summary>Call from Update. The game draws the new pictures later in the same frame, so there is never an empty one on the screen.</summary>
        public void EveryFrame()
        {
            if (_watch == null || (_wanted == _shown && (_wanted == 0 || _wantedGround == _madeGround))) return;
            Atlas oldTrees = null, oldGround = null;
            if (_wanted != 0 && _wanted != _made)
            {
                oldTrees = _large;
                _large = new Atlas(_wanted, _wanted / 2, _shrink);
                _made = _wanted;
            }
            if (_wanted != 0 && _ground != null && _wantedGround != _madeGround)
            {
                oldGround = _largeGround;
                // The game fades grass in and out by its opacity, so plain copies are right for it.
                _largeGround = new Atlas(_wantedGround, 0, null);
            }
            if (_wanted != 0) _madeGround = _wantedGround;
            _shown = _wanted;
            Use();
            if (oldTrees != null) oldTrees.Destroy();
            if (oldGround != null) oldGround.Destroy();
        }

        /// <summary>Call before the main camera draws.</summary>
        public void BeforeDrawing()
        {
            if (_shown == 0 || !_watch.Drawn) return;
            _watch.Drawn = false;
            _large.MakeSmaller();
        }

        public void Remove()
        {
            if (_watch == null) return;
            bool changed = _shown != 0;
            _shown = _wanted = 0;
            if (changed && _trees != null) Use();
            Object.Destroy(_watch);
            if (_large != null) _large.Destroy();
            if (_largeGround != null) _largeGround.Destroy();
            if (_shrink != null) Object.Destroy(_shrink);
            _large = _largeGround = null;
        }

        private void Use()
        {
            bool own = _shown != 0;
            _watch.Atlas = own ? _large : null;
            RenderTexture color = own ? _large.Color : _color, directions = own ? _large.Directions : _directions, shadows = own ? _large.Shadows : _shadows;
            Empty(color, directions, shadows);
            _trees.m_renderDiffuseTexture = color;
            _trees.m_renderXycaTexture = directions;
            _trees.m_renderShadowTexture = shadows;
            // The game sets the pictures on these only once. All others get them in every frame.
            for (uint i = 0; i < PrefabCollection<TreeInfo>.PrefabCount(); i++)
            {
                TreeInfo tree = PrefabCollection<TreeInfo>.GetPrefab(i);
                if (tree == null || tree.m_lodMaterial == null) continue;
                tree.m_lodMaterial.mainTexture = color;
                tree.m_lodMaterial.SetTexture(_trees.ID_XYCAMap, directions);
                tree.m_lodMaterial.SetTexture(_trees.ID_ShadowAMap, shadows);
            }
            if (_ground == null) return;
            color = own ? _largeGround.Color : _groundColor;
            directions = own ? _largeGround.Directions : _groundDirections;
            Empty(color, directions);
            _ground.m_renderDiffuseTexture = color;
            _ground.m_renderXycaTexture = directions;
        }

        /// <summary>The game only draws a picture again when the camera turns or when the picture is gone.</summary>
        private static void Empty(params RenderTexture[] pictures) { foreach (RenderTexture t in pictures) if (t != null) t.Release(); }
    }
}
