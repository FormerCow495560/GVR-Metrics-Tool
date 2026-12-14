using System;
using System.IO;
using System.Reflection;
using BepInEx;
using BepInEx.Logging;
using UnityEngine;

namespace GVRMetrics
{
    [BepInPlugin(PluginGuid, PluginName, PluginVersion)]
    public sealed class GVRMetricsPlugin : BaseUnityPlugin
    {
        public const string PluginGuid = "com.gorillavr.gvrmetrics";
        public const string PluginName = "GVR Metrics Tool";
        public const string PluginVersion = "1.2";
        private const string EmbeddedBundleResource = "GVRMetrics.gvr_assets";

        internal static GVRMetricsPlugin Instance;
        internal static ManualLogSource LogSource;
        internal static AssetBundle Bundle;
        internal static Font OverlayFont;
        internal static Shader OverlayShader;
        internal static bool UsingBundledFont;

        private void Awake()
        {
            Instance = this;
            LogSource = Logger;
            Logger.LogInfo("GVR Metrics Tool " + PluginVersion + " loading...");

            LoadAssets();
            UIFactory.Initialize(OverlayFont, OverlayShader);

            var go = new GameObject("GVRMetrics_Runtime");
            go.hideFlags = HideFlags.HideAndDontSave;
            DontDestroyOnLoad(go);
            go.AddComponent<GVRMetricsBehaviour>();

            Logger.LogInfo("GVR Metrics Tool ready. Press M (PC) or double-tap Y (VR) for the menu.");
        }

        private void LoadAssets()
        {
            if (TryLoadEmbeddedBundle())
            {
                Logger.LogInfo("Loaded embedded asset bundle (font + shader).");
            }
            else
            {
                LoadExternalBundle();
            }

            if (OverlayFont == null)
            {
                OverlayFont = LoadFallbackFont();
                UsingBundledFont = false;
            }

            if (OverlayShader == null)
            {
                OverlayShader = Shader.Find("UI/Default");
                if (OverlayShader == null)
                {
                    OverlayShader = Shader.Find("Sprites/Default");
                }
                Logger.LogWarning("Using fallback overlay shader. Always-on-top rendering may be limited.");
            }
        }

        private bool TryLoadEmbeddedBundle()
        {
            try
            {
                Assembly assembly = Assembly.GetExecutingAssembly();
                using (Stream stream = assembly.GetManifestResourceStream(EmbeddedBundleResource))
                {
                    if (stream == null)
                    {
                        return false;
                    }

                    byte[] data = new byte[stream.Length];
                    int offset = 0;
                    while (offset < data.Length)
                    {
                        int read = stream.Read(data, offset, data.Length - offset);
                        if (read <= 0)
                        {
                            break;
                        }
                        offset += read;
                    }

                    if (offset != data.Length)
                    {
                        return false;
                    }

                    Bundle = AssetBundle.LoadFromMemory(data);
                    if (Bundle == null)
                    {
                        return false;
                    }

                    OverlayFont = LoadFontFromBundle();
                    OverlayShader = LoadShaderFromBundle();
                    UsingBundledFont = OverlayFont != null;

                    if (OverlayFont == null)
                    {
                        Logger.LogWarning("Embedded font 'UtopiumOldRemake' was not found.");
                    }
                    if (OverlayShader == null)
                    {
                        Logger.LogWarning("Embedded shader 'GVRMetricsOverlay' was not found.");
                    }

                    return OverlayFont != null || OverlayShader != null;
                }
            }
            catch (Exception ex)
            {
                Logger.LogWarning("Could not load embedded asset bundle: " + ex.Message);
                return false;
            }
        }

        private void LoadExternalBundle()
        {
            string dllDir = null;
            try
            {
                dllDir = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location);
            }
            catch
            {
                // ignored
            }

            string[] candidates =
            {
                dllDir != null ? Path.Combine(dllDir, "gvr_assets") : null,
                Path.Combine(Paths.PluginPath, "GVRMetrics", "gvr_assets")
            };

            for (int i = 0; i < candidates.Length; i++)
            {
                string path = candidates[i];
                if (string.IsNullOrEmpty(path) || !File.Exists(path))
                {
                    continue;
                }

                try
                {
                    Bundle = AssetBundle.LoadFromFile(path);
                    if (Bundle == null)
                    {
                        continue;
                    }

                    OverlayFont = LoadFontFromBundle();
                    OverlayShader = LoadShaderFromBundle();
                    UsingBundledFont = OverlayFont != null;

                    Logger.LogInfo("Loaded asset bundle: " + path);
                    if (OverlayFont == null)
                    {
                        Logger.LogWarning("Font 'UtopiumOldRemake' was not found in the bundle.");
                    }
                    if (OverlayShader == null)
                    {
                        Logger.LogWarning("Shader 'GVRMetricsOverlay' was not found in the bundle.");
                    }
                    break;
                }
                catch (Exception ex)
                {
                    Logger.LogWarning("Could not load asset bundle at " + path + ": " + ex.Message);
                }
            }
        }

        private static Font LoadFontFromBundle()
        {
            if (Bundle == null)
            {
                return null;
            }

            Font font = Bundle.LoadAsset<Font>("UtopiumOldRemake");
            if (font != null)
            {
                return font;
            }

            Font[] fonts = Bundle.LoadAllAssets<Font>();
            return fonts != null && fonts.Length > 0 ? fonts[0] : null;
        }

        private static Shader LoadShaderFromBundle()
        {
            if (Bundle == null)
            {
                return null;
            }

            Shader shader = Bundle.LoadAsset<Shader>("GVRMetricsOverlay");
            if (shader != null)
            {
                return shader;
            }

            shader = Bundle.LoadAsset<Shader>("GVRMetrics/Overlay");
            if (shader != null)
            {
                return shader;
            }

            Shader[] shaders = Bundle.LoadAllAssets<Shader>();
            return shaders != null && shaders.Length > 0 ? shaders[0] : null;
        }

        private static Font LoadFallbackFont()
        {
            string[] names = { "LegacyRuntime.ttf", "Arial.ttf" };
            for (int i = 0; i < names.Length; i++)
            {
                try
                {
                    Font font = Resources.GetBuiltinResource<Font>(names[i]);
                    if (font != null)
                    {
                        return font;
                    }
                }
                catch
                {
                    // ignored
                }
            }

            try
            {
                return Font.CreateDynamicFontFromOSFont("Arial", 24);
            }
            catch
            {
                return null;
            }
        }
    }
}
