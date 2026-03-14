using System.IO;
using UnityEditor;
using UnityEngine;

public class BuildAssetBundles
{
    private const string BundleName = "cinematicshaders.unity3d";

    [MenuItem("Assets/Build AssetBundles")]
    static void BuildAllAssetBundles()
    {
        string outputPath = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "AssetBundles"));
        if (!Directory.Exists(outputPath))
            Directory.CreateDirectory(outputPath);

        BuildPipeline.BuildAssetBundles(outputPath, BuildAssetBundleOptions.None, BuildTarget.StandaloneWindows64);
        Debug.Log($"[CinematicShaders] AssetBundles built to: {outputPath}");

        // Copy to GameData/CinematicShaders/Shaders/
        string srcFile = Path.Combine(outputPath, BundleName);
        if (!File.Exists(srcFile))
        {
            Debug.LogError($"[CinematicShaders] Bundle not found after build: {srcFile}");
            return;
        }

        string destDir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "GameData", "CinematicShaders", "Shaders"));
        if (!Directory.Exists(destDir))
            Directory.CreateDirectory(destDir);

        string destFile = Path.Combine(destDir, BundleName);
        File.Copy(srcFile, destFile, overwrite: true);
        Debug.Log($"[CinematicShaders] Copied bundle to: {destFile}");
    }
}
