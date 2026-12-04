using System.IO;
using UnityEditor;
using UnityEngine;

public static class GVRMetricsBundleBuilder
{
    public static void Build()
    {
        string projectRoot = Directory.GetParent(Application.dataPath).FullName;
        string outputDir = Path.Combine(projectRoot, "Build");
        Directory.CreateDirectory(outputDir);

        PlayerSettings.virtualRealitySupported = true;
        PlayerSettings.stereoRenderingPath = StereoRenderingPath.Instancing;
        Debug.Log("GVRMETRICS_VR_SETTINGS supported=" + PlayerSettings.virtualRealitySupported +
                  " path=" + PlayerSettings.stereoRenderingPath);

        AssetBundleBuild[] builds =
        {
            new AssetBundleBuild
            {
                assetBundleName = "gvr_assets",
                assetNames = new[]
                {
                    "Assets/GVRMetrics/Font/UtopiumOldRemake.ttf",
                    "Assets/GVRMetrics/Shaders/GVRMetricsOverlay.shader"
                }
            }
        };

        BuildPipeline.BuildAssetBundles(
            outputDir,
            builds,
            BuildAssetBundleOptions.ForceRebuildAssetBundle | BuildAssetBundleOptions.ChunkBasedCompression,
            BuildTarget.StandaloneWindows64);

        Debug.Log("GVRMETRICS_BUNDLE_BUILD_OK " + outputDir);
    }
}
