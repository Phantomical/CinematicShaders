using System.IO;
using System.Reflection;
using UnityEngine;

namespace CinematicShaders.Core
{
    internal static class ShaderManager
    {
        private static AssetBundle _bundle;

        public static ComputeShader StarFieldPass1 { get; private set; }
        public static Shader StarFieldPass2 { get; private set; }
        public static bool IsLoaded { get; private set; }

        public static void ModuleManagerPostLoad()
        {
            if (IsLoaded) return;

            string assemblyDir = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location);
            string bundlePath = Path.GetFullPath(Path.Combine(assemblyDir, "..", "Shaders", "cinematicshaders.unity3d"));

            var bundle = AssetBundle.LoadFromFile(bundlePath);
            if (bundle == null)
            {
                Debug.LogError($"[CinematicShaders] Failed to load shader asset bundle");
                return;
            }

            StarFieldPass1 = _bundle.LoadAsset<ComputeShader>("StarFieldPass1");
            StarFieldPass2 = _bundle.LoadAsset<Shader>("StarFieldPass2");

            IsLoaded = true;
        }
    }
}
