using System;
using System.IO;
#if UNITY_EDITOR
using UnityEditor;
#endif
using UnityEngine;
using UnityEngine.Rendering;

namespace CS1Visuals
{
    /// <summary>Measures in the game's Unity version how much of each ambient color lands on a roof, a wall and an underside, and what light from the ground does to a white wall.</summary>
    public static class LightTest
    {
        // Gives back the ambient light alone and in linear light. The test project itself works in gamma.
        private const string Reader = @"Shader ""Hidden/AmbientReader""
{
    SubShader
    {
        Pass
        {
            Tags { ""LightMode"" = ""ForwardBase"" }
            Cull Off
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fwdbase
            #include ""UnityCG.cginc""
            struct v2f { float4 pos : SV_POSITION; float3 normal : TEXCOORD0; };
            v2f vert(appdata_base v) { v2f o; o.pos = UnityObjectToClipPos(v.vertex); o.normal = v.normal; return o; }
            float4 frag(v2f i) : SV_Target { half4 n = half4(normalize(i.normal), 1); return float4(SHEvalLinearL0L1(n) + SHEvalLinearL2(n), 1); }
            ENDCG
        }
    }
}";

        private const int Roof = 0, Wall = 1, Underside = 2;
        private static readonly Vector3[] Ways = { Vector3.up, Vector3.right, Vector3.down };
        private static Camera _camera;
        private static RenderTexture _target;

        public static void Run()
        {
            string report = "";
            int code = 0;
            try { report = Test(); } catch (Exception e) { report = "EXCEPTION " + e; code = 4; }
            File.WriteAllText("test.txt", report);
            EditorApplication.Exit(code);
        }

        private static string Test()
        {
            File.WriteAllText("Assets/AmbientReader.shader", Reader);
            AssetDatabase.Refresh();
            Shader reader = Shader.Find("Hidden/AmbientReader");
            if (reader == null) throw new Exception("The test's own shader is missing. See test.log.");
            Material material = new Material(reader);
            for (int i = 0; i < Ways.Length; i++)
            {
                GameObject quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
                quad.transform.position = new Vector3(i, 0, 5);
                Mesh mesh = UnityEngine.Object.Instantiate(quad.GetComponent<MeshFilter>().sharedMesh);
                mesh.normals = new Vector3[] { Ways[i], Ways[i], Ways[i], Ways[i] };
                quad.GetComponent<MeshFilter>().sharedMesh = mesh;
                quad.GetComponent<Renderer>().sharedMaterial = material;
            }
            _camera = new GameObject("camera").AddComponent<Camera>();
            _camera.orthographic = true;
            _camera.orthographicSize = 0.5f;
            _camera.transform.position = new Vector3((Ways.Length - 1) / 2f, 0, 0);
            _camera.clearFlags = CameraClearFlags.Color;
            _camera.renderingPath = RenderingPath.Forward;
            _target = new RenderTexture(16 * Ways.Length, 16, 24, RenderTextureFormat.ARGBFloat, RenderTextureReadWrite.Linear);
            _camera.targetTexture = _target;
            RenderSettings.ambientMode = AmbientMode.Trilight;

            // On top of an even light, because Unity cuts off what is below zero.
            Color one = Color.white, two = new Color(2, 2, 2);
            Color[] even = Light(one, one, one), sky = Light(two, one, one), equator = Light(one, two, one), ground = Light(one, one, two);
            string r = "";
            for (int i = 0; i < Ways.Length; i++)
                r += (i == Roof ? "roof      " : i == Wall ? "wall      " : "underside ") + "sky " + (sky[i].r - even[i].r).ToString("0.000") + ", equator " + (equator[i].r - even[i].r).ToString("0.000") + ", ground " + (ground[i].r - even[i].r).ToString("0.000") + "\n";
            r += Line(equator[Wall].r - even[Wall].r > 0.75f && sky[Roof].r - even[Roof].r > 0.95f && ground[Underside].r - even[Underside].r > 0.95f && Mathf.Abs(ground[Roof].r - even[Roof].r) < 0.1f,
                "walls take their light from the equator color, roofs from the sky and undersides from the ground");

            Color strong = new Color(3.2f, 2f, 0.5f), back = strong.linear.gamma;
            r += Line(Mathf.Abs(strong.linear.r - Mathf.Pow(3.2f, 2.2f)) < 1.5f && Mathf.Abs(back.r - strong.r) + Mathf.Abs(back.g - strong.g) + Mathf.Abs(back.b - strong.b) < 0.02f, "light stronger than 1 converts to linear and back, " + strong.linear);

            // The game's light at 15:00 on the tropical map, with Blue sky at 80, and the shade of Recommended.
            Color skyColor = new Color(0.0733f, 0.1101f, 0.1587f).gamma, wallColor = new Color(0.0356f, 0.0653f, 0.0904f).gamma, below = new Color(0.0112f, 0.0122f, 0.0093f).gamma;
            float[] shade = Grading.Tone(0.26f, 0.08f), sunTone = Grading.Tone(-0.18f, 0f);
            Color tone = new Color(shade[0], shade[1], shade[2]) * 2f, sun = new Color(0.980f * sunTone[0], 0.833f * sunTone[1], 0.615f * sunTone[2]) * 3.3f;
            float last = 0;
            bool brighter = true;
            foreach (float share in new float[] { 0f, 0.2f, 0.4f, 1f })
            {
                Color above = (skyColor * tone).linear, side = (wallColor * tone).linear, lit = sun.linear * Shade.FromGround(share, 0.65f);
                side.r = Shade.Red(share, side.r, side.g, above.r, above.g);
                Color[] seen = Light(above, side + lit, (below * tone).linear + lit);
                r += "light from the ground " + (share * 100).ToString("0").PadLeft(3) + " %: wall " + Hue(seen[Wall]) + ", roof " + Hue(seen[Roof]) + ", underside " + Hue(seen[Underside]) + "\n";
                brighter &= seen[Wall].g > last;
                last = seen[Wall].g;
                if (share == 0.4f) r += Line(seen[Wall].r / seen[Wall].g > 0.9f && seen[Wall].b / seen[Wall].g > 0.85f, "a white wall in the shade of Recommended is close to grey");
            }
            return r + Line(brighter, "more light from the ground gives brighter walls");
        }

        private static string Line(bool ok, string text) { return (ok ? "ok      " : "FAILED  ") + text + "\n"; }

        private static string Hue(Color c) { return "red " + (c.r / c.g).ToString("0.00") + ", blue " + (c.b / c.g).ToString("0.00") + " of green, brightness " + (0.2126f * c.r + 0.7152f * c.g + 0.0722f * c.b).ToString("0.000"); }

        /// <summary>The light on each surface, for ambient colors in linear light.</summary>
        private static Color[] Light(Color sky, Color equator, Color ground)
        {
            RenderSettings.ambientSkyColor = sky.gamma;
            RenderSettings.ambientEquatorColor = equator.gamma;
            RenderSettings.ambientGroundColor = ground.gamma;
            _camera.Render();
            RenderTexture.active = _target;
            Texture2D copy = new Texture2D(_target.width, _target.height, TextureFormat.RGBAFloat, false, true);
            copy.ReadPixels(new Rect(0, 0, _target.width, _target.height), 0, 0);
            Color[] light = new Color[Ways.Length];
            for (int i = 0; i < light.Length; i++) light[i] = copy.GetPixel(16 * i + 8, 8);
            return light;
        }
    }
}
