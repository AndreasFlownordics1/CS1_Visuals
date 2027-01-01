using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using ColossalFramework.Plugins;
using UnityEngine;
using UnityEngine.Rendering;

namespace CS1Visuals.Diagnostics
{
    /// <summary>Collects facts about the renderer. Only reads; never assigns to a game object.</summary>
    public class Report
    {
        private readonly StringBuilder _text = new StringBuilder(64 * 1024);

        public override string ToString() { return _text.ToString(); }

        public void Line(string name, object value)
        {
            _text.Append(name).Append(" = ").Append(Format(value)).Append("\r\n");
        }

        /// <summary>Runs one section. A failure is written to the report and does not stop the others.</summary>
        public void Section(string title, Action body)
        {
            _text.Append("\r\n== ").Append(title).Append(" ==\r\n");
            try { body(); }
            catch (Exception e)
            {
                Line("SECTION FAILED", e.ToString());
                Debug.LogWarning(Mod.LogPrefix + title + ": " + e);
            }
        }

        public void WriteAll(Camera main, string loadedAs)
        {
            Section("Session", delegate
            {
                Line("time", DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
                Line("game", BuildConfig.applicationVersionFull);
                Line("unity", Application.unityVersion);
                Line("loadedAs", loadedAs);
            });
            Section("System", WriteSystem);
            Section("Quality settings", WriteQuality);
            Section("Scene state", WriteScene);
            Section("Main camera", delegate { WriteCamera(main); });
            Section("Main camera components, in order", delegate { WriteComponents(main); });
            Section("All cameras", WriteAllCameras);
            Section("Lights", WriteLights);
            Section("Environment properties", WriteEnvironment);
            Section("Shaders", WriteShaders);
            Section("Mods", WriteMods);
        }

        private void WriteSystem()
        {
            Line("graphicsDeviceName", SystemInfo.graphicsDeviceName);
            Line("graphicsDeviceType", SystemInfo.graphicsDeviceType);
            Line("graphicsDeviceVersion", SystemInfo.graphicsDeviceVersion);
            Line("graphicsShaderLevel", SystemInfo.graphicsShaderLevel);
            Line("graphicsMultiThreaded", SystemInfo.graphicsMultiThreaded);
            Line("graphicsMemorySizeMB", SystemInfo.graphicsMemorySize);
            Line("processorType", SystemInfo.processorType);
            Line("systemMemorySizeMB", SystemInfo.systemMemorySize);
            Line("supportsComputeShaders", SystemInfo.supportsComputeShaders);
            Line("supportsMotionVectors", SystemInfo.supportsMotionVectors);
            Line("supportsInstancing", SystemInfo.supportsInstancing);
            Line("supportsRawShadowDepthSampling", SystemInfo.supportsRawShadowDepthSampling);
            Line("supports2DArrayTextures", SystemInfo.supports2DArrayTextures);
            Line("supports3DRenderTextures", SystemInfo.supports3DRenderTextures);
            Line("supportedRenderTargetCount", SystemInfo.supportedRenderTargetCount);
            RenderTextureFormat[] formats =
            {
                RenderTextureFormat.ARGBHalf, RenderTextureFormat.ARGBFloat, RenderTextureFormat.RGB111110Float,
                RenderTextureFormat.RGHalf, RenderTextureFormat.R8, RenderTextureFormat.RHalf,
                RenderTextureFormat.RFloat, RenderTextureFormat.ARGB2101010, RenderTextureFormat.Shadowmap
            };
            foreach (RenderTextureFormat f in formats)
                Line("supports " + f, SystemInfo.SupportsRenderTextureFormat(f));
            foreach (BuiltinShaderType t in Enum.GetValues(typeof(BuiltinShaderType)))
                Line("builtinShader " + t, GraphicsSettings.GetShaderMode(t));
        }

        private void WriteQuality()
        {
            Line("screen", Screen.width + "x" + Screen.height + " fullscreen=" + Screen.fullScreen);
            Line("displayRefreshRate", Screen.currentResolution.refreshRate);
            Line("targetFrameRate", Application.targetFrameRate);
            foreach (PropertyInfo p in typeof(QualitySettings).GetProperties(BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly))
            {
                if (!p.CanRead || p.IsDefined(typeof(ObsoleteAttribute), true)) continue;
                Line(p.Name, p.GetValue(null, null));
            }
        }

        private void WriteScene()
        {
            SimulationManager sim = SimulationManager.instance;
            Line("simulationPaused", sim.SimulationPaused);
            Line("simulationSpeed", sim.SelectedSimulationSpeed);
            Line("dayTimeHour", sim.m_currentDayTimeHour);
            Line("isNightTime", sim.m_isNightTime);
            Line("infoMode", InfoManager.instance.CurrentMode);
            Line("levelOfDetail", RenderManager.LevelOfDetail);
            Line("levelOfDetailFactor", RenderManager.LevelOfDetailFactor);
            Line("buildingCount", BuildingManager.instance.m_buildingCount);
            Line("netSegmentCount", NetManager.instance.m_segmentCount);
            Line("treeCount", TreeManager.instance.m_treeCount);
            Line("propCount", PropManager.instance.m_propCount);
            Line("vehicleCount", VehicleManager.instance.m_vehicleCount);
            Line("ambientMode", RenderSettings.ambientMode);
            Line("ambientIntensity", RenderSettings.ambientIntensity);
            Line("reflectionMode", RenderSettings.defaultReflectionMode);
            Line("unityFog", RenderSettings.fog);
        }

        private void WriteCamera(Camera c)
        {
            if (c == null) { Line("camera", "NOT FOUND"); return; }
            Line("name", c.name);
            Line("renderingPath", c.renderingPath);
            Line("actualRenderingPath", c.actualRenderingPath);
            Line("allowHDR", c.allowHDR);
            Line("allowMSAA", c.allowMSAA);
            Line("depthTextureMode", c.depthTextureMode);
            Line("pixelSize", c.pixelWidth + "x" + c.pixelHeight);
            Line("clipPlanes", c.nearClipPlane.ToString(CultureInfo.InvariantCulture) + " .. " + c.farClipPlane.ToString(CultureInfo.InvariantCulture));
            Line("fieldOfView", c.fieldOfView);
            Line("cullingMask", "0x" + c.cullingMask.ToString("X8"));
            Line("clearFlags", c.clearFlags);
            Line("targetTexture", c.targetTexture);
            Line("position", c.transform.position);
            Line("rotation", c.transform.eulerAngles);
            foreach (CameraEvent e in Enum.GetValues(typeof(CameraEvent)))
                foreach (CommandBuffer b in c.GetCommandBuffers(e))
                    Line("commandBuffer " + e, b.name + " (" + b.sizeInBytes + " bytes)");
        }

        private void WriteComponents(Camera c)
        {
            if (c == null) return;
            Component[] all = c.GetComponents<Component>();
            for (int i = 0; i < all.Length; i++)
            {
                if (all[i] == null) { Line("#" + i, "missing script"); continue; }
                Behaviour b = all[i] as Behaviour;
                Type t = all[i].GetType();
                bool image = t.GetMethod("OnRenderImage", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic) != null;
                Line("#" + i, t.FullName + " [" + t.Assembly.GetName().Name + "] enabled=" + (b == null ? "n/a" : b.enabled.ToString()) + " imageEffect=" + image);
            }
            foreach (Component item in all)
                if (item is MonoBehaviour) Dump(item);
        }

        private void WriteAllCameras()
        {
            foreach (Camera c in Resources.FindObjectsOfTypeAll<Camera>())
                Line(c.name, "active=" + c.isActiveAndEnabled + " depth=" + c.depth + " path=" + c.actualRenderingPath
                    + " hdr=" + c.allowHDR + " mask=0x" + c.cullingMask.ToString("X8")
                    + " target=" + (c.targetTexture == null ? "screen" : c.targetTexture.name));
        }

        private void WriteLights()
        {
            int other = 0;
            foreach (Light l in UnityEngine.Object.FindObjectsOfType<Light>())
            {
                if (l.type != LightType.Directional) { other++; continue; }
                Line(l.name, "intensity=" + l.intensity + " color=" + l.color + " shadows=" + l.shadows
                    + " strength=" + l.shadowStrength + " bias=" + l.shadowBias + " normalBias=" + l.shadowNormalBias
                    + " resolution=" + l.shadowResolution + " customResolution=" + l.shadowCustomResolution
                    + " commandBuffers=" + l.commandBufferCount);
            }
            Line("other Light components", other);
        }

        private void WriteEnvironment()
        {
            Type[] types =
            {
                typeof(RenderProperties), typeof(FogProperties), typeof(DayNightProperties),
                typeof(DayNightCloudsProperties), typeof(WeatherProperties), typeof(WaterProperties)
            };
            foreach (Type t in types)
            {
                UnityEngine.Object o = UnityEngine.Object.FindObjectOfType(t);
                if (o == null) Line(t.Name, "not in scene"); else Dump(o);
            }
        }

        private void WriteShaders()
        {
            string[] wanted = { "Hidden/Temporal Anti-aliasing", "Hidden/Internal-MotionVectors", "Hidden/Internal-DeferredShading", "Hidden/Internal-DeferredReflections", "Hidden/Internal-ScreenSpaceShadows" };
            foreach (string name in wanted)
            {
                Shader s = Shader.Find(name);
                Line("find " + name, s == null ? "NOT FOUND" : "supported=" + s.isSupported);
            }
            List<string> names = new List<string>();
            foreach (Shader s in Resources.FindObjectsOfTypeAll<Shader>())
                names.Add(s.name + (s.isSupported ? "" : " (UNSUPPORTED)"));
            names.Sort(StringComparer.Ordinal);
            Line("loaded shaders", names.Count);
            foreach (string n in names) _text.Append("  ").Append(n).Append("\r\n");
        }

        private void WriteMods()
        {
            foreach (PluginManager.PluginInfo p in PluginManager.instance.GetPluginsInfo())
            {
                if (!p.isEnabled) continue;
                string title = p.name;
                try
                {
                    ICities.IUserMod[] m = p.GetInstances<ICities.IUserMod>();
                    if (m.Length > 0) title = m[0].Name + " (" + p.name + ")";
                }
                catch (Exception e) { title += " (name failed: " + e.GetType().Name + ")"; }
                Line("enabled", title);
            }
        }

        /// <summary>Writes public fields only. Property getters can have side effects in Unity.</summary>
        private void Dump(UnityEngine.Object o)
        {
            Type t = o.GetType();
            _text.Append("-- ").Append(t.FullName).Append("\r\n");
            foreach (FieldInfo f in t.GetFields(BindingFlags.Public | BindingFlags.Instance))
            {
                Type ft = f.FieldType;
                object v = f.GetValue(o);
                if (ft.IsPrimitive || ft.IsEnum || ft == typeof(string) || ft == typeof(Color) || ft == typeof(Vector2)
                    || ft == typeof(Vector3) || ft == typeof(Vector4) || typeof(UnityEngine.Object).IsAssignableFrom(ft))
                    Line("  " + f.Name, v);
                else if (v is Gradient)
                    foreach (GradientColorKey k in ((Gradient)v).colorKeys) Line("  " + f.Name + " @" + Format(k.time), k.color);
                else if (v is AnimationCurve)
                    foreach (Keyframe k in ((AnimationCurve)v).keys) Line("  " + f.Name + " @" + Format(k.time), k.value);
            }
        }

        private static string Format(object v)
        {
            if (v == null) return "null";
            UnityEngine.Object u = v as UnityEngine.Object;
            if (!ReferenceEquals(u, null)) return u == null ? "null" : u.name + " (" + u.GetType().Name + ")";
            if (v is Vector3) return ((Vector3)v).ToString("F4");
            if (v is Vector4) return ((Vector4)v).ToString("F4");
            if (v is Color) return ((Color)v).ToString("F4");
            IFormattable f = v as IFormattable;
            return f != null && !(v is Enum) ? f.ToString(null, CultureInfo.InvariantCulture) : v.ToString();
        }
    }
}
