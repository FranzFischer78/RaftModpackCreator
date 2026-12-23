using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEngine;

/// <summary>Builds everything in Assets/UI into the bundle that the mod loads.</summary>
public static class UIBundleBuilder
{
    const string SourceFolder = "Assets/UI";
    const string BundleName = "modpacks_ui.assets";
    const string ModAssetsFolder = "../RaftModpackCreatorNew/Assets";

    [MenuItem("Modpacks/Build UI Bundle")]
    public static void Build()
    {
        Build(ModAssetsFolder);
    }

    public static string Build(string outputFolder)
    {
        const string tempFolder = "Temp/UIBundle";
        Directory.CreateDirectory(tempFolder);

        var build = new AssetBundleBuild
        {
            assetBundleName = BundleName,
            assetNames = new[] { SourceFolder }
        };

        var manifest = BuildPipeline.BuildAssetBundles(
            tempFolder,
            new[] { build },
            BuildAssetBundleOptions.ChunkBasedCompression | BuildAssetBundleOptions.StrictMode,
            BuildTarget.StandaloneWindows64);

        if (manifest == null)
            throw new BuildFailedException("Building the UI bundle failed. See the console for details.");

        var target = Path.Combine(outputFolder, BundleName);
        File.Copy(Path.Combine(tempFolder, BundleName), target, true);
        Debug.Log("UI bundle built: " + Path.GetFullPath(target));
        return target;
    }
}
