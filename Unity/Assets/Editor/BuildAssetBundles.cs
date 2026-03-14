using System.IO;
using UnityEditor;
using UnityEngine;

public class BuildAssetBundles
{
    [MenuItem("Assets/Build AssetBundles")]
    static void BuildAllAssetBundles()
    {
        string outputPath = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "AssetBundles"));
        if (!Directory.Exists(outputPath))
            Directory.CreateDirectory(outputPath);

        BuildPipeline.BuildAssetBundles(outputPath, BuildAssetBundleOptions.None, BuildTarget.StandaloneWindows64);
        Debug.Log($"[CinematicShaders] AssetBundles built to: {Path.GetFullPath(outputPath)}");
    }
}
