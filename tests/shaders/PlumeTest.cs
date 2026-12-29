using System;
using System.Collections.Generic;
using System.IO;
#if UNITY_EDITOR
using UnityEditor;
#endif
using UnityEngine;

namespace CS1Visuals
{
    /// <summary>
    /// Checks on the graphics card that our shader gives smoke the game's own light until something is added, that haze in front of it has the
    /// color of the haze around it at every distance, and that the materials get the game's shader and their own values back.
    /// </summary>
    public static class PlumeTest
    {
        // Stands in for the game's shader, which the editor does not have. Only its name matters.
        private const string Game = @"Shader ""Custom/Particles/Alpha Blended""
{
    Properties { _TintColor ("""", Color) = (0.5, 0.5, 0.5, 0.5) _MainTex ("""", 2D) = ""white"" {} _InvFade ("""", Range(0.01, 3)) = 1 _Lighting ("""", Range(0, 1)) = 1 }
    SubShader { Tags { ""Queue"" = ""Transparent+1"" } Pass { Color (1, 0, 1, 1) } }
}";
        // The light of the sun as shaders see it.
        private const string Sun = @"Shader ""Hidden/SunReader""
{
    SubShader
    {
        Pass
        {
            Tags { ""LightMode"" = ""ForwardBase"" }
            Cull Off
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            #include ""UnityCG.cginc""
            float4 _LightColor0;
            float4 frag(v2f_img i) : SV_Target { return float4(_LightColor0.rgb * abs(_WorldSpaceLightPos0.y), 1); }
            ENDCG
        }
    }
}";

        private static readonly Color Paint = new Color(0.5f, 0.4f, 0.3f, 0.4f), Tint = new Color(0.8f, 0.9f, 1f, 0.5f), Sky = new Color(0.08f, 0.13f, 0.15f, 1f), Back = new Color(0.2f, 0.3f, 0.4f, 1f);
        private static Camera _camera;
        private static GameObject _smoke;
        private static Mesh _mesh;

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
            // The formulas below use the numbers as they are. Other tests in this project need linear light, and the project keeps what was last chosen.
            PlayerSettings.colorSpace = ColorSpace.Gamma;
            File.WriteAllText("Assets/GameSmoke.shader", Game);
            File.WriteAllText("Assets/SunReader.shader", Sun);
            AssetDatabase.Refresh();
            Shader game = Shader.Find("Custom/Particles/Alpha Blended"), sun = Shader.Find("Hidden/SunReader"), own = null;
            if (game == null || sun == null) throw new Exception("The test's own shaders are missing. See test.log.");
            AssetBundle bundle = AssetBundle.LoadFromFile(Path.GetFullPath("Bundle/cs1_visuals"));
            foreach (Shader s in bundle.LoadAllAssets<Shader>()) if (s.name.EndsWith("/Plumes")) own = s;
            bundle.Unload(false);
            if (own == null || !own.isSupported) throw new Exception("The shader file has no working shader for smoke.");

            Material smoke = new Material(game), steam = new Material(game), other = new Material(sun);
            foreach (Material m in new Material[] { smoke, steam }) { m.SetColor("_TintColor", Tint); m.SetFloat("_Lighting", 1f); }
            steam.SetFloat("_Lighting", 0.5f);
            Plumes plumes = new Plumes(own);
            string r = Result(plumes.Count == 2, "finds the game's " + plumes.Count + " materials");
            plumes.Show(0f, Color.black);
            r += Result(smoke.shader == game, "the game keeps its own shader while there is nothing to add");

            // The picture test waits for smoke, so it has to count the right puffs.
            Emit("chimney", smoke, 7);
            Emit("fire", other, 5);
            List<string> kinds = new List<string>();
            int puffs = plumes.InAir(kinds);
            r += Result(puffs == 7 && kinds.Count == 1 && kinds[0] == "chimney 7", "counts smoke in the air and nothing else, " + string.Join(", ", kinds.ToArray()));
            foreach (ParticleSystem p in UnityEngine.Object.FindObjectsOfType<ParticleSystem>()) UnityEngine.Object.DestroyImmediate(p.gameObject);

            Scene();
            Renderer show = _smoke.GetComponent<Renderer>();
            show.sharedMaterial = other;
            Move(100f, 0f);
            Color day = Shot();
            Air("a clear afternoon", false);
            plumes.Show(1e-6f, Color.black);
            r += Result(smoke.shader == own && smoke.renderQueue == game.renderQueue, "uses our shader, in the same place in the queue, " + smoke.renderQueue);

            show.sharedMaterial = smoke;
            r += Compare("smoke in the game's own light", Shot(), Over(Light(day, Color.black, 1f)));
            show.sharedMaterial = steam;
            r += Compare("steam that takes half the light", Shot(), Over(Light(day, Color.black, 0.5f)));
            show.sharedMaterial = smoke;
            Color clouds = new Color(0.6f, 0.6f, 0.6f, 1f);
            plumes.Show(0f, clouds);
            r += Compare("smoke under grey skies", Shot(), Over(Light(day, clouds, 1f)));

            // Smoke fades out over the last meter before something solid, when the game asks for it.
            QualitySettings.softParticles = true;
            _camera.depthTextureMode = DepthTextureMode.Depth;
            GameObject wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            wall.transform.rotation = _camera.transform.rotation;
            wall.transform.position = _camera.transform.position + _camera.transform.forward * 100.75f;
            wall.transform.localScale = new Vector3(50f, 50f, 1f);
            show.enabled = false;
            Color bare = Shot();
            show.enabled = true;
            r += Compare("smoke 25 cm in front of a wall", Shot(), Color.LerpUnclamped(bare, Light(day, clouds, 1f), 2f * Paint.a * Tint.a * 0.25f));
            QualitySettings.softParticles = false;
            UnityEngine.Object.DestroyImmediate(wall);

            foreach (bool fog in new bool[] { false, true })
            {
                Air(null, fog);
                float haze = fog ? 4.7f : 1.4f;
                plumes.Show(haze, clouds);
                foreach (float way in new float[] { 20f, 100f, 600f, 1500f, 4000f })
                    foreach (float turn in new float[] { 0f, 180f })
                    {
                        Move(way, turn);
                        Vector3 view = _smoke.transform.position - _camera.transform.position;
                        Color c = Color.Lerp(Light(day, clouds, 1f), SkyNow.Read().Haze(view), Share(haze, view.magnitude, _smoke.transform.position.y));
                        r += Compare((fog ? "fog, " : "rain, ") + way + " m " + (turn == 0f ? "toward the sun" : "away from it"), Shot(), Over(c));
                    }
            }
            plumes.Remove();
            r += Result(smoke.shader == game && steam.shader == game && smoke.GetColor("_TintColor") == Tint && steam.GetFloat("_Lighting") == 0.5f, "the game gets its shader back and the materials keep their values");
            return r;
        }

        private static void Emit(string name, Material material, int puffs)
        {
            ParticleSystem p = new GameObject(name).AddComponent<ParticleSystem>();
            p.GetComponent<ParticleSystemRenderer>().sharedMaterial = material;
            p.Emit(puffs);
        }

        private static void Scene()
        {
            GameObject sun = new GameObject("sun");
            sun.transform.rotation = Quaternion.Euler(40, 180, 0);
            Light l = sun.AddComponent<Light>();
            l.type = LightType.Directional; l.color = new Color(1f, 0.85f, 0.6f); l.intensity = 2.5f;
            RenderSettings.fog = false;
            GameObject c = new GameObject("camera");
            _camera = c.AddComponent<Camera>();
            _camera.hdr = true; _camera.farClipPlane = 9000f; _camera.nearClipPlane = 1f; _camera.fieldOfView = 45f;
            _camera.clearFlags = CameraClearFlags.SolidColor; _camera.backgroundColor = Back;
            _camera.renderingPath = RenderingPath.Forward;
            _camera.targetTexture = new RenderTexture(65, 65, 24, RenderTextureFormat.ARGBFloat, RenderTextureReadWrite.Linear);
            _mesh = new Mesh();
            _mesh.vertices = new Vector3[] { new Vector3(-1, -1, 0), new Vector3(1, -1, 0), new Vector3(1, 1, 0), new Vector3(-1, 1, 0) };
            _mesh.uv = new Vector2[] { Vector2.zero, Vector2.right, Vector2.one, Vector2.up };
            _mesh.colors = new Color[] { Paint, Paint, Paint, Paint };
            _mesh.triangles = new int[] { 0, 1, 2, 0, 2, 3 };
            _smoke = new GameObject("smoke");
            _smoke.AddComponent<MeshFilter>().sharedMesh = _mesh;
            _smoke.AddComponent<MeshRenderer>();
            Shader.SetGlobalVector("_AmbientColor", Sky);
        }

        /// <summary>Puts a small patch of smoke this far in front of the camera. Without a turn the camera looks toward the sun.</summary>
        private static void Move(float way, float turn)
        {
            _camera.transform.position = new Vector3(300f, 250f, -200f);
            _camera.transform.rotation = Quaternion.Euler(1f, turn, 0f);
            _smoke.transform.position = _camera.transform.position + _camera.transform.forward * way;
            _smoke.transform.rotation = _camera.transform.rotation;
            _smoke.transform.localScale = Vector3.one * way * 0.01f;
        }

        /// <summary>What the game tells its shaders about the air. The numbers are the same as in MistTest.</summary>
        private static void Air(string name, bool fog)
        {
            Shader.SetGlobalVector("_BetaR", fog ? new Vector4(0.01045282f, 0.01262688f, 0.01371017f) : new Vector4(0.006671015f, 0.0195612f, 0.02318415f));
            Shader.SetGlobalVector("_BetaM", new Vector4(0.0036f, 0.0036f, 0.0036f));
            Shader.SetGlobalVector("_MieConst", fog ? new Vector4(0.007776f, 0.006437154f, 0.005928528f) : new Vector4(0.007776f, 0.002651873f, 0.002237469f));
            Shader.SetGlobalVector("_MiePhase_g", new Vector4(0.2377254f, 1.423801f, 1.302f));
            Shader.SetGlobalVector("_NightZenithColor", new Vector4(0.002902f, 0.004196f, 0.005804f));
            Shader.SetGlobalVector("_NightHorizonColor", Vector4.zero);
            Shader.SetGlobalVector("_SkyMultiplier", new Vector4(1f, 2.121603f, 0f));
            Shader.SetGlobalVector("_ColorCorrection", new Vector4(fog ? 1.6f : 1f, 2f, 0f));
            Shader.SetGlobalVector("_SunDir", new Vector3(0f, 0.64f, 0.77f).normalized);
            Shader.SetGlobalVector("_FogParams0", fog ? new Vector4(1f, 2.9f / 3000f, 1f / 25f, 3000f) : new Vector4(1f, 0.0002f, 1f / 500f, 3000f));
            Shader.SetGlobalVector("_FogParams1", new Vector4(0.001f, 0.2f, 1f, 0f));
        }

        /// <summary>How much the haze hides, worked out from the same numbers as above.</summary>
        private static float Share(float haze, float way, float height)
        {
            Vector4 a = Shader.GetGlobalVector("_FogParams0"), b = Shader.GetGlobalVector("_FogParams1");
            float start = 1f - Mathf.Exp(-a.y * a.w * Mathf.Clamp01(way * a.z - 1f));
            return start * (1f - Mathf.Clamp01(height * b.x)) * (1f - Mathf.Exp(-haze * Mathf.Min(way, 1800f) / 1800f));
        }

        /// <summary>The game's light on smoke, as read from its shader.</summary>
        private static Color Light(Color sun, Color clouds, float lit)
        {
            Color c = Color.black;
            for (int i = 0; i < 3; i++) c[i] = Paint[i] * Tint[i] * Mathf.Lerp(1f, 2f * Sky[i] + 0.2f * sun[i] + clouds[i], lit);
            return c;
        }

        private static Color Over(Color c) { return Color.LerpUnclamped(Back, c, 2f * Paint.a * Tint.a); }

        private static Color Shot()
        {
            _camera.Render();
            RenderTexture.active = _camera.targetTexture;
            Texture2D t = new Texture2D(65, 65, TextureFormat.RGBAFloat, false, true);
            // An odd size has a pixel right in the middle.
            t.ReadPixels(new Rect(0, 0, 65, 65), 0, 0);
            return t.GetPixel(32, 32);
        }

        private static string Compare(string name, Color got, Color want)
        {
            float off = Mathf.Max(Mathf.Abs(got.r - want.r), Mathf.Max(Mathf.Abs(got.g - want.g), Mathf.Abs(got.b - want.b)));
            return Result(off < 0.002f, name + ": " + Show(got) + ", expected " + Show(want));
        }

        private static string Show(Color c) { return c.r.ToString("0.000") + " " + c.g.ToString("0.000") + " " + c.b.ToString("0.000"); }

        private static string Result(bool ok, string what) { return (ok ? "ok      " : "FAILED  ") + what + "\n"; }
    }
}
