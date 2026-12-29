using System;
using ColossalFramework;
using UnityEngine;

namespace CS1Visuals
{
    /// <summary>
    /// How far away things are drawn. The game has one option for all of it, Level of Detail, and works out a distance for each thing from that.
    /// Here every kind of thing gets a share of those distances, and "Keep it smooth" lowers the same ones.
    /// </summary>
    public class Distances
    {
        // Roads and buildings have to know how far away the things on them are drawn, so those come first.
        private static readonly P[] Kinds = { P.FarProps, P.FarRoads, P.FarBuildings, P.FarTrees, P.FarVehicles, P.FarPeople };
        private const int Props = 0, Roads = 1, Buildings = 2, Trees = 3, Vehicles = 4, People = 5;
        /// <summary>At each step of "Keep it smooth", how much of the usual distance there is before trees become pictures.</summary>
        private static readonly float[] TreeReach = { 1f, 0.65f, 0.4f };
        public const int TreeSteps = 2;
        /// <summary>The game draws the city in squares. Within these distances, in metres, everything in a square is drawn by itself, and beyond them it is one simple model.</summary>
        private const float Single = 1000f, SingleTrees = 425f;
        /// <summary>The game looks for vehicles this far away at most.</summary>
        private const float Roaming = 5000f;
        /// <summary>A change goes through everything that is loaded, so a slider has to rest first. In seconds.</summary>
        private const float Rest = 0.25f;
        /// <summary>All squares have been looked at after 45 frames.</summary>
        private const int SquaresAtOnce = 45;

        private readonly SavedInt _option = new SavedInt(global::Settings.levelOfDetail, global::Settings.gameSettingsFile, DefaultSettings.levelOfDetail, true);
        /// <summary>For each kind: the share to use, the one in use, and one thing that shows whether the game has set its own distances again.</summary>
        private readonly float[] _wanted = { 1f, 1f, 1f, 1f, 1f, 1f }, _used = { 1f, 1f, 1f, 1f, 1f, 1f }, _sampled = new float[6];
        private readonly PrefabInfo[] _samples = new PrefabInfo[6];
        private int _lower, _treeStep, _player, _level, _square;
        private bool _original, _ours, _waiting, _screenshot;
        private float _since;
        /// <summary>A copy of the distances from the game's options page, whether any of them is not the game's own, and whether everything has to be looked through because they have changed.</summary>
        private Settings _lod = Settings.Defaults();
        private bool _own, _renew;
        /// <summary>How far from a building the game looks for the things around it. It finds that out only once.</summary>
        private float[] _aroundBuildings;
        private readonly int _treeLayer = TreeManager.instance.m_treeLayer, _propLayer = LayerMask.NameToLayer("Props");
        /// <summary>How near squares are drawn one by one. 0 for things means that the game decides.</summary>
        private float _singleTrees = SingleTrees, _farProps;

        /// <summary>How far the level of detail can be lowered from the player's own choice.</summary>
        public int Steps { get { return Mathf.Clamp(_option.value, 0, 2); } }

        /// <param name="lower">How many steps "Keep it smooth" lowers the level of detail.</param>
        /// <param name="trees">How many steps it brings the pictures of trees nearer.</param>
        /// <param name="atOnce">True when nobody is moving a slider.</param>
        public void Set(GameState.Values v, Settings s, bool original, int lower, int trees, bool atOnce, bool screenshot)
        {
            if (original) { lower = trees = 0; screenshot = false; }
            bool changed = lower != _lower || trees != _treeStep || original != _original || screenshot != _screenshot;
            atOnce |= changed;
            _renew |= screenshot != _screenshot;
            _lower = lower;
            _treeStep = trees;
            _original = original;
            _screenshot = screenshot;
            if (original ? _own : !_lod.SameLod(s))
            {
                Settings game = Settings.Defaults();
                _lod = original ? game : s.Clone();
                _own = !_lod.SameLod(game);
                _renew = changed = true;
            }
            for (int i = 0; i < Kinds.Length; i++)
            {
                float share = v.Share(Kinds[i]);
                if (share == _wanted[i]) continue;
                _wanted[i] = share;
                changed = true;
            }
            if (changed) { _waiting = true; _since = Time.realtimeSinceStartup; }
            if (_waiting && atOnce) Apply();
        }

        /// <summary>Returns true when distances have been set.</summary>
        public bool EveryFrame()
        {
            bool now = _waiting ? Time.realtimeSinceStartup - _since > Rest : _ours && GameHasSetThem;
            if (now) Apply();
            if (_singleTrees != SingleTrees || _farProps > 0f) LookAtSquares(SquaresAtOnce);
            return now;
        }

        /// <summary>Gives everything the game's own distances back.</summary>
        public void Restore()
        {
            for (int i = 0; i < _wanted.Length; i++) _wanted[i] = 1f;
            _lower = _treeStep = 0;
            _renew |= _screenshot || _own;
            _screenshot = _own = false;
            _lod = Settings.Defaults();
            if (_ours && RenderManager.exists) Apply();
        }

        /// <summary>True when the player has changed the option, or something else has made the game work out all distances again.</summary>
        private bool GameHasSetThem
        {
            get
            {
                // The player's own choice is read from the game's options, so a change made there is never lost.
                if (_option.value != _player || RenderManager.LevelOfDetail != _level) return true;
                for (int i = 0; i < _samples.Length; i++) if (!ReferenceEquals(_samples[i], null)) return Full(_samples[i]) != _sampled[i];
                return false;
            }
        }

        private void Apply()
        {
            bool all = _ours && GameHasSetThem, renew = _renew;
            _waiting = _renew = false;
            _player = _option.value;
            _level = Mathf.Max(0, _player - _lower);
            if (RenderManager.LevelOfDetail != _level) { RenderManager.LevelOfDetail = _level; all = true; }
            _ours = _level != _player;
            bool around = false;
            for (int i = 0; i < Kinds.Length; i++)
            {
                float share = _wanted[i];
                // Trees have steps of their own, so the lower level of detail does not count for them.
                if (i == Trees) share *= TreeReach[_treeStep] * Mathf.Pow(2f, (_player - _level) * 0.5f);
                bool ours = share != 1f || _screenshot || _own, changed = share != _used[i] || all && ours || renew;
                if (i == Props) around = changed;
                if (changed || around && (i == Roads || i == Buildings))
                {
                    _used[i] = share;
                    _samples[i] = null;
                    switch (i)
                    {
                        case Props: Each<PropInfo>(i, Stretch); break;
                        case Roads: Each<NetInfo>(i, Stretch); break;
                        case Buildings: Each<BuildingInfo>(i, Stretch); break;
                        case Trees: Each<TreeInfo>(i, StretchTree); break;
                        case Vehicles: Each<VehicleInfo>(i, Stretch); break;
                        case People: Each<CitizenInfo>(i, StretchPerson); break;
                    }
                }
                _ours |= ours;
            }
            if (around) LookAroundBuildings(_used[Props] != 1f || _screenshot || _own);
            float trees = _lod.LodTrees > 0f ? _lod.LodTrees : 300f * RenderManager.LevelOfDetailFactor, props = Mathf.Max(_lod.MinProps, _lod.DecalFade * 1.1f);
            _singleTrees = _screenshot ? 100000f : Mathf.Max(SingleTrees, trees * _used[Trees]);
            props = _used[Props] > 1f || _screenshot || props > 0f ? Mathf.Max(props, Single) : 0f;
            // Each square finds out by itself again how far away the things in it are drawn.
            if (props < _farProps) RenderManager.instance.UpdateGroups(_propLayer);
            _farProps = props;
            LookAtSquares(RenderManager.instance.m_groups.Length);
        }

        private void Each<T>(int kind, Action<T, float> stretch) where T : PrefabInfo
        {
            float share = _used[kind];
            for (uint i = 0; i < PrefabCollection<T>.LoadedCount(); i++)
            {
                T info = PrefabCollection<T>.GetLoaded(i);
                if (info == null) continue;
                // The game's own distances first.
                info.RefreshLevelOfDetail();
                if (share == 1f && !_screenshot && !_own) continue;
                float own = Full(info);
                stretch(info, share);
                // Glass and lights get distances of their own afterwards, so they cannot show whether the game has set its own again.
                if (!ReferenceEquals(_samples[kind], null) || Full(info) == own || GlassLod.Holds(info) || Additive.Holds(info)) continue;
                _samples[kind] = info;
                _sampled[kind] = Full(info);
            }
        }

        /// <summary>How far away something is drawn with its full model.</summary>
        private static float Full(PrefabInfo info)
        {
            TreeInfo tree = info as TreeInfo;
            if (!ReferenceEquals(tree, null)) return tree.m_lodRenderDistance;
            PropInfo prop = info as PropInfo;
            if (!ReferenceEquals(prop, null)) return prop.m_lodRenderDistance;
            BuildingInfo building = info as BuildingInfo;
            if (!ReferenceEquals(building, null)) return building.m_maxLodDistance;
            NetInfo net = info as NetInfo;
            if (!ReferenceEquals(net, null)) return net.m_segments == null || net.m_segments.Length == 0 ? 0f : net.m_segments[0].m_lodRenderDistance;
            VehicleInfo vehicle = info as VehicleInfo;
            if (!ReferenceEquals(vehicle, null)) return vehicle.m_lodRenderDistance;
            return ((CitizenInfo)info).m_lodRenderDistance;
        }

        /// <summary>Stretches a distance, but not beyond a limit. One that the game has set beyond it stays.</summary>
        private static float Within(float distance, float share, float limit) { return Mathf.Min(distance * share, Mathf.Max(distance, limit)); }

        private void StretchTree(TreeInfo t, float share)
        {
            if (_screenshot) { t.m_lodRenderDistance = 100000f; return; }
            t.m_lodRenderDistance = _lod.LodTrees > 0f ? _lod.LodTrees * share : t.m_lodRenderDistance * share;
        }

        private void StretchPerson(CitizenInfo c, float share)
        {
            if (_screenshot) { c.m_lodRenderDistance = c.m_maxRenderDistance = 100000f; return; }
            c.m_lodRenderDistance = _lod.LodPeople > 0f ? _lod.LodPeople : c.m_lodRenderDistance * share;
            c.m_maxRenderDistance = _lod.PeopleMax > 0f ? _lod.PeopleMax : c.m_maxRenderDistance * share;
            if (c.m_lodRenderDistance > c.m_maxRenderDistance) c.m_lodRenderDistance = c.m_maxRenderDistance;
        }

        private void Stretch(PropInfo p, float share)
        {
            if (_screenshot) { p.m_lodRenderDistance = p.m_maxRenderDistance = 100000f; return; }
            float far = p.m_maxRenderDistance, full = p.m_lodRenderDistance, light = 0f;
            // Some lamps shine only while they are drawn, so those stay as far away as they can be seen.
            if (share < 1f && p.m_effects != null)
                foreach (PropInfo.Effect e in p.m_effects) if (e.m_effect != null) light = Mathf.Max(light, e.m_effect.RenderDistance());
            p.m_maxRenderDistance = Mathf.Max(Within(far, share, Single), Mathf.Max(Mathf.Min(far, light), _lod.MinProps));
            // Without a simple model the full one is drawn all the way.
            p.m_lodRenderDistance = full == far ? p.m_maxRenderDistance : Mathf.Min(full * share, p.m_maxRenderDistance);
            if (_lod.LodProps != 100f) p.m_lodRenderDistance = Mathf.Min(p.m_maxRenderDistance, p.m_maxRenderDistance * _lod.LodProps / 100f);
            if (_lod.DecalFade > 0f && p.m_isDecal && p.m_material != null && p.m_material.shader != null && p.m_material.shader.name == "Custom/Props/Decal/Blend")
            {
                float fade = _lod.DecalFade * 1.1f;
                p.m_lodRenderDistance = p.m_maxRenderDistance = fade;
                p.m_material.SetFloat("_FadeDistanceFactor", 1f / (fade * fade));
            }
        }

        private void Stretch(NetInfo n, float share)
        {
            if (n.m_segments != null) foreach (NetInfo.Segment s in n.m_segments) if (s.m_lodMesh != null) s.m_lodRenderDistance = LodNet(s.m_lodRenderDistance, share);
            if (n.m_nodes != null) foreach (NetInfo.Node s in n.m_nodes) if (s.m_lodMesh != null) s.m_lodRenderDistance = LodNet(s.m_lodRenderDistance, share);
            if (_screenshot) n.m_maxPropDistance = 100000f;
            else if (_lod.MinRoads > 0f) n.m_maxPropDistance = Mathf.Max(n.m_maxPropDistance * share, _lod.MinRoads);
        }

        private float LodNet(float distance, float share)
        {
            if (_screenshot) return 100000f;
            float far = Mathf.Max(Within(distance, share, Single), _lod.MinRoads);
            return _lod.LodRoads != 100f ? far * _lod.LodRoads / 100f : far;
        }

        private void Stretch(BuildingInfo b, float share)
        {
            Stretch((BuildingInfoBase)b, share);
            Stretch(b.m_subMeshes, share);
        }

        private void Stretch(BuildingInfo.MeshInfo[] parts, float share)
        {
            if (parts == null) return;
            foreach (BuildingInfo.MeshInfo m in parts)
            {
                if (m.m_subInfo == null) continue;
                // One model can be part of several buildings, or be there twice, and it must not be stretched twice.
                m.m_subInfo.RefreshLevelOfDetail();
                Stretch(m.m_subInfo, share);
                BuildingInfoSub sub = m.m_subInfo as BuildingInfoSub;
                if (sub != null) Stretch(sub.m_subMeshes, share);
            }
        }

        private void Stretch(BuildingInfoBase b, float share)
        {
            // Without a model the game never sets these again, so they stay as they are.
            if (b.m_mesh == null || b.m_lodMesh == null) return;
            if (_screenshot) { b.m_minLodDistance = b.m_maxLodDistance = 100000f; return; }
            b.m_minLodDistance = Mathf.Max(Within(b.m_minLodDistance, share, Single), _lod.MinBuildings);
            b.m_maxLodDistance = Mathf.Max(Within(b.m_maxLodDistance, share, Single), _lod.MinBuildings);
            if (_lod.LodBuildings != 100f) b.m_minLodDistance = b.m_maxLodDistance * _lod.LodBuildings / 100f;
        }

        private void Stretch(VehicleInfo v, float share)
        {
            Stretch((VehicleInfoBase)v, share);
            if (v.m_subMeshes == null) return;
            foreach (VehicleInfo.MeshInfo m in v.m_subMeshes)
            {
                if (m.m_subInfo == null) continue;
                m.m_subInfo.RefreshLevelOfDetail();
                Stretch(m.m_subInfo, share);
            }
        }

        private void Stretch(VehicleInfoBase v, float share)
        {
            if (v.m_mesh == null) return;
            if (_screenshot) { v.m_lodRenderDistance = v.m_maxRenderDistance = 100000f; return; }
            float far = v.m_maxRenderDistance, full = v.m_lodRenderDistance;
            v.m_maxRenderDistance = Mathf.Max(Within(far, share, Roaming), _lod.MinVehicles);
            v.m_lodRenderDistance = full == far ? v.m_maxRenderDistance : Mathf.Min(Within(full, share, Single), v.m_maxRenderDistance);
            if (_lod.LodVehicles != 100f) v.m_lodRenderDistance = Mathf.Min(v.m_maxRenderDistance, v.m_maxRenderDistance * _lod.LodVehicles / 100f);
        }

        /// <summary>Things around a building are drawn only while the building is nearer than the farthest of them can be.</summary>
        private void LookAroundBuildings(bool ours)
        {
            int count = PrefabCollection<BuildingInfo>.LoadedCount();
            bool first = _aroundBuildings == null;
            if (first) _aroundBuildings = new float[count];
            for (int i = 0; i < Mathf.Min(count, _aroundBuildings.Length); i++)
            {
                BuildingInfo b = PrefabCollection<BuildingInfo>.GetLoaded((uint)i);
                if (b == null) continue;
                if (first) _aroundBuildings[i] = b.m_maxPropDistance;
                float far = ours ? 0f : _aroundBuildings[i];
                if (ours && b.m_props != null) foreach (BuildingInfo.Prop p in b.m_props) if (p.m_finalProp != null) far = Mathf.Max(far, p.m_finalProp.m_maxRenderDistance);
                b.m_maxPropDistance = far;
            }
        }

        /// <summary>Trees and things farther away than usual have to be drawn by themselves in more squares. One that is built anew forgets that, so a few are looked at in every frame.</summary>
        private void LookAtSquares(int count)
        {
            RenderGroup[] squares = RenderManager.instance.m_groups;
            for (; count > 0; count--)
            {
                _square = (_square + 1) % squares.Length;
                if (squares[_square] == null) continue;
                for (RenderGroup.MeshLayer l = squares[_square].m_layers; l != null; l = l.m_nextLayer)
                {
                    if (l.m_layer == _treeLayer) l.m_maxInstanceDistance = _singleTrees;
                    if (_farProps == 0f || l.m_layer != _propLayer) continue;
                    // Lights can be seen from farther away than that already.
                    l.m_maxRenderDistance = Mathf.Max(l.m_maxRenderDistance, _farProps);
                    l.m_maxInstanceDistance = Mathf.Max(l.m_maxInstanceDistance, _farProps);
                }
            }
        }
    }
}
