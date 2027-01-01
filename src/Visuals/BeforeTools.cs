using System;
using UnityEngine;

namespace CS1Visuals
{
    /// <summary>
    /// Calls back when the city is drawn and the game is about to draw its tools. The game can be told about something that draws, but not that
    /// it is gone again, so there is only ever one of these, and it does nothing while the mod is off.
    /// </summary>
    public class BeforeTools : IRenderableManager
    {
        private static bool _made;
        private static Action _call;

        /// <param name="call">Null to stop.</param>
        public static void Call(Action call)
        {
            _call = call;
            if (_made || call == null) return;
            _made = true;
            RenderManager.RegisterRenderableManager(new BeforeTools());
        }

        /// <summary>The game does this for everything that draws before the first tool has its turn.</summary>
        public void BeginOverlay(RenderManager.CameraInfo camera) { if (_call != null) _call(); }

        public string GetName() { return "CS1_Visuals"; }
        public DrawCallData GetDrawCallData() { return new DrawCallData(); }
        public void BeginRendering(RenderManager.CameraInfo camera) { }
        public void EndRendering(RenderManager.CameraInfo camera) { }
        public void EndOverlay(RenderManager.CameraInfo camera) { }
        public void UndergroundOverlay(RenderManager.CameraInfo camera) { }
        public void CheckReferences() { }
        public void InitRenderData() { }
        public bool CalculateGroupData(int groupX, int groupZ, int layer, ref int vertexCount, ref int triangleCount, ref int objectCount, ref RenderGroup.VertexArrays vertexArrays) { return false; }
        public void PopulateGroupData(int groupX, int groupZ, int layer, ref int vertexIndex, ref int triangleIndex, Vector3 groupPosition, RenderGroup.MeshData data, ref Vector3 min, ref Vector3 max, ref float maxRenderDistance, ref float maxInstanceDistance, ref bool requireSurfaceMaps) { }
    }
}
