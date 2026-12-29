using System;
using System.Runtime.CompilerServices;
using UnityEngine;
using Object = UnityEngine.Object;

namespace CS1Visuals
{
    /// <summary>
    /// Copies of the terrain maps that roads read. The land itself keeps the game's own maps, so cliffs stay.
    /// The graphics card makes a copy, and only when the game has changed its own map, so this costs nothing while nobody builds.
    /// Only this class and Patches touch the copies.
    /// </summary>
    public static class RoadMaps
    {
        /// <summary>The land is 9 by 9 patches, each this many metres wide and with maps of its own.</summary>
        private const int Row = 9;
        private const float Wide = 1920f;
        private static readonly int Slope = Shader.PropertyToID("_CS1VSlope");

        private static Texture[] _copies;
        /// <summary>Which copies have the larger size that the game uses where the city may build.</summary>
        private static bool[] _detailed;
        private static Material _pull;
        private static int _strength;
        private static bool _showing;

        public static bool Ready { get; private set; }
        /// <summary>True while roads read the copies.</summary>
        public static bool Showing { get { return Ready && _showing; } }
        /// <summary>How many copies have been made, for the tests. It stands still while nobody changes the land.</summary>
        public static int Made { get; private set; }
        /// <summary>What went wrong, or null. No more copies are made then, and the controller ends this part.</summary>
        public static Exception Problem { get; private set; }

        /// <param name="shader">Makes the copies. Without it the processor does, which takes longer.</param>
        public static void Begin(Shader shader)
        {
            if (Ready) return;
            Patches.Apply();
            _copies = new Texture[Row * Row];
            _detailed = new bool[Row * Row];
            _pull = shader != null && shader.isSupported ? new Material(shader) : null;
            _strength = 0;
            _showing = false;
            Ready = true;
        }

        public static void End()
        {
            bool ready = Ready, was = Showing;
            Ready = _showing = false;
            Problem = null;
            // Harmony is loaded only when the patches went on. Without it this method must not mention them.
            if (!ready) return;
            try { Unpatch(); }
            catch (Exception e) { Mod.Log("Road edges could not take their patches off. " + e); }
            foreach (Texture copy in _copies) if (copy != null) Object.Destroy(copy);
            if (_pull != null) Object.Destroy(_pull);
            _copies = null;
            _pull = null;
            if (was) RefreshNetworks();
        }

        /// <param name="strength">
        /// 0 for the game's own slopes. Roads keep reading the copies then, which are the same as the game's maps, because it takes long in a large city
        /// before all roads have been given other maps. So a comparison with the game shows at once.
        /// </param>
        public static void Show(int strength)
        {
            strength = RoadEdges.Hold(strength);
            if (!Ready || strength == _strength) return;
            _strength = strength;
            if (_pull != null) _pull.SetVector(Slope, new Vector4(RoadEdges.Least(strength) / 255f, RoadEdges.Greatest(strength) / 255f, 0f, 0f));
            if (TerrainManager.exists) foreach (TerrainPatch patch in TerrainManager.instance.m_patches) Make(patch);
            if (_showing) return;
            _showing = true;
            RefreshNetworks();
        }

        /// <summary>
        /// Call when the game has looked at a patch. It looks at all 81 in every frame, and writes to a map only when the land in it has changed.
        /// A copy each time left so much behind in the game's memory that everything stood still for a fifth of a second every other second.
        /// </summary>
        public static void AfterRefresh(TerrainPatch patch)
        {
            if (!Showing || Problem != null) return;
            try
            {
                // The game keeps the area it has just used until it looks at the next patch.
                TerrainArea changed = TerrainManager.instance.m_tmpSurfaceModified;
                if (RoadEdges.Reaches(changed.m_minX, changed.m_minZ, changed.m_maxX, changed.m_maxZ, patch.m_x, patch.m_z) || !Usable(patch)) Make(patch);
            }
            catch (Exception e) { Problem = e; }
        }

        /// <summary>The copy for the land under this point, or null when the game's own map should stay.</summary>
        public static Texture ForWorld(Vector3 at)
        {
            if (!Showing) return null;
            // The game finds the patch the same way.
            int x = Mathf.Clamp((int)((at.x + Row * Wide / 2f) / Wide), 0, Row - 1), z = Mathf.Clamp((int)((at.z + Row * Wide / 2f) / Wide), 0, Row - 1);
            return _copies[z * Row + x];
        }

        /// <summary>For the tests: how many copies are not the game's map with the slope pulled. Reading them back takes a moment.</summary>
        public static int CountWrong()
        {
            if (!Showing) return 0;
            int wrong = 0;
            foreach (TerrainPatch patch in TerrainManager.instance.m_patches)
            {
                Color32[] land = patch.m_surfaceMapA.GetPixels32(), copy = Read(_copies[Index(patch)]);
                bool same = land.Length == copy.Length;
                for (int p = 0; same && p < land.Length; p++) same = copy[p].r == land[p].r && copy[p].g == land[p].g && copy[p].b == RoadEdges.Clamp(land[p].b, _strength) && copy[p].a == RoadEdges.Clamp(land[p].a, _strength);
                if (!same) wrong++;
            }
            return wrong;
        }

        private static int Index(TerrainPatch patch) { return patch.m_z * Row + patch.m_x; }

        /// <summary>Whether there is a copy in the size the game uses now. The graphics card can also lose what it has drawn.</summary>
        private static bool Usable(TerrainPatch patch)
        {
            int i = Index(patch);
            if (_copies[i] == null || _detailed[i] != (patch.m_rndDetailIndex != 0)) return false;
            RenderTexture drawn = _copies[i] as RenderTexture;
            return ReferenceEquals(drawn, null) || drawn.IsCreated();
        }

        private static void Make(TerrainPatch patch)
        {
            Texture2D land = patch.m_surfaceMapA;
            if (land == null) return;
            int i = Index(patch);
            if (_pull != null) _copies[i] = Draw(land, _copies[i] as RenderTexture);
            else _copies[i] = Compute(land, _copies[i] as Texture2D);
            _detailed[i] = patch.m_rndDetailIndex != 0;
            Made++;
        }

        private static Texture Draw(Texture2D land, RenderTexture copy)
        {
            if (copy == null) copy = new RenderTexture(land.width, land.height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear) { name = "CS1_Visuals road map", wrapMode = land.wrapMode, filterMode = land.filterMode, anisoLevel = land.anisoLevel };
            if (copy.width != land.width || copy.height != land.height)
            {
                // Roads keep the texture they were given, so it has to be the same one in another size.
                copy.Release();
                copy.width = land.width;
                copy.height = land.height;
            }
            RenderTexture before = RenderTexture.active;
            Graphics.Blit(land, copy, _pull);
            RenderTexture.active = before;
            return copy;
        }

        /// <summary>For a PC where our shaders do not run.</summary>
        private static Texture Compute(Texture2D land, Texture2D copy)
        {
            if (copy == null) copy = new Texture2D(land.width, land.height, TextureFormat.ARGB32, false, true) { name = "CS1_Visuals road map", wrapMode = land.wrapMode, filterMode = land.filterMode, anisoLevel = land.anisoLevel };
            if (copy.width != land.width || copy.height != land.height) copy.Resize(land.width, land.height);
            Color32[] pixels = land.GetPixels32();
            // The same as RoadEdges.Clamp, but a map can have 262,144 pixels, and calling that twice for each takes three times as long.
            byte least = (byte)RoadEdges.Least(_strength), greatest = (byte)RoadEdges.Greatest(_strength);
            for (int p = 0; p < pixels.Length; p++)
            {
                byte x = pixels[p].b, z = pixels[p].a;
                if (x < least) pixels[p].b = least; else if (x > greatest) pixels[p].b = greatest;
                if (z < least) pixels[p].a = least; else if (z > greatest) pixels[p].a = greatest;
            }
            copy.SetPixels32(pixels);
            copy.Apply(false);
            return copy;
        }

        private static Color32[] Read(Texture copy)
        {
            RenderTexture drawn = copy as RenderTexture;
            if (ReferenceEquals(drawn, null)) return ((Texture2D)copy).GetPixels32();
            Texture2D own = new Texture2D(drawn.width, drawn.height, TextureFormat.ARGB32, false, true);
            RenderTexture before = RenderTexture.active;
            RenderTexture.active = drawn;
            own.ReadPixels(new Rect(0, 0, drawn.width, drawn.height), 0, 0, false);
            RenderTexture.active = before;
            Color32[] pixels = own.GetPixels32();
            Object.Destroy(own);
            return pixels;
        }

        /// <summary>For itself, so putting the maps back does not load Harmony when the patches never went on.</summary>
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void Unpatch() { Patches.Remove(); }

        /// <summary>Roads keep the map they were last given. They have to ask again after a swap.</summary>
        private static void RefreshNetworks()
        {
            if (!SimulationManager.exists || !NetManager.exists) return;
            SimulationManager.instance.AddAction(delegate
            {
                if (!NetManager.exists) return;
                NetManager nets = NetManager.instance;
                for (int n = 0; n < nets.m_nodes.m_buffer.Length; n++) nets.UpdateNodeRenderer((ushort)n, true);
                for (int s = 0; s < nets.m_segments.m_buffer.Length; s++) nets.UpdateSegmentRenderer((ushort)s, true);
            });
        }
    }
}
