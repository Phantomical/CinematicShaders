using UnityEngine;

namespace CinematicShaders.Core
{
    internal static class ShaderManager
    {
        public static ComputeShader StarFieldPass1 { get; private set; }
        public static Shader StarFieldPass2 { get; private set; }

        public static void ModuleManagerPostLoad()
        {
            // todo: load from asset bundle
        }
    }
}