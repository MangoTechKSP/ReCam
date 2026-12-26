using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace ReCam.EditorTools
{
    public static class ReCamBuild
    {
        public static void Run()
        {
            var root = Path.GetFullPath(Path.Combine(Application.dataPath, "../../build"));
            var output = Path.Combine(root, "shaders");
            Directory.CreateDirectory(output);
            var paths = AssetDatabase.FindAssets("t:Shader", new[] { "Assets/ReCam" })
                .Select(AssetDatabase.GUIDToAssetPath).Where(p => !p.Contains("/Editor/"))
                .OrderBy(p => p, StringComparer.Ordinal).ToArray();
            if (paths.Length == 0) throw new Exception("No ReCam shaders found");

            var host = Application.platform == RuntimePlatform.OSXEditor ? BuildTarget.StandaloneOSX :
                Application.platform == RuntimePlatform.LinuxEditor ? BuildTarget.StandaloneLinux64 :
                BuildTarget.StandaloneWindows64;
            bool requireAll = Environment.GetCommandLineArgs().Contains("-recamAllTargets");
            var targets = new[] { BuildTarget.StandaloneWindows64, BuildTarget.StandaloneLinux64, BuildTarget.StandaloneOSX };
            // Build the editor's platform last. Only that bundle can be rendered on this host.
            foreach (var target in targets.OrderBy(t => t == host))
            {
                string name = target == BuildTarget.StandaloneWindows64 ? "recam-windows.bundle" :
                    target == BuildTarget.StandaloneLinux64 ? "recam-linux.bundle" : "recam-macos.bundle";
                if (!BuildPipeline.IsBuildTargetSupported(BuildTargetGroup.Standalone, target))
                {
                    string reason = name + " needs Unity build support for " + target;
                    if (target == host || requireAll) throw new InvalidOperationException(reason);
                    Debug.LogWarning("[ReCamTest] Bundle skipped " + reason);
                    continue;
                }
                var apis = target == BuildTarget.StandaloneOSX
                    ? new[] { GraphicsDeviceType.Metal, GraphicsDeviceType.OpenGLCore }
                    : target == BuildTarget.StandaloneLinux64
                    ? new[] { GraphicsDeviceType.OpenGLCore, GraphicsDeviceType.Vulkan }
                    : new[] { GraphicsDeviceType.Direct3D11, GraphicsDeviceType.OpenGLCore, GraphicsDeviceType.Vulkan };
                string built = Build(output, name, target, apis, paths);
                if (target == host) Test(built, root, paths.Length);
            }
        }

        static string Build(string output, string name, BuildTarget target, GraphicsDeviceType[] apis, string[] paths)
        {
            // Each target owns its own Unity manifest and incremental build cache.
            string stage = Path.Combine(output, target.ToString());
            Directory.CreateDirectory(stage);
            bool automatic = PlayerSettings.GetUseDefaultGraphicsAPIs(target);
            var previous = PlayerSettings.GetGraphicsAPIs(target);
            try
            {
                PlayerSettings.SetUseDefaultGraphicsAPIs(target, false);
                PlayerSettings.SetGraphicsAPIs(target, apis);
                var accepted = PlayerSettings.GetGraphicsAPIs(target);
                if (apis.Except(accepted).Any()) throw new InvalidOperationException("Incomplete graphics API set for " + target);
                var bundle = new AssetBundleBuild { assetBundleName = name, assetNames = paths };
                var manifest = BuildPipeline.BuildAssetBundles(stage, new[] { bundle },
                    BuildAssetBundleOptions.ChunkBasedCompression | BuildAssetBundleOptions.StrictMode, target);
                string source = Path.Combine(stage, name);
                uint crc;
                if (!manifest || !manifest.GetAllAssetBundles().Contains(name) || !File.Exists(source) ||
                    !BuildPipeline.GetCRCForAssetBundle(source, out crc))
                    throw new InvalidOperationException("ReCam shader build failed for " + target);
                string final = Path.Combine(output, name);
                File.Copy(source, final, true);
                Debug.Log("[ReCamTest] Built " + name + " " + string.Join("+", apis.Select(a => a.ToString())) +
                          " (" + paths.Length + " shaders, CRC " + crc + ")");
                return final;
            }
            finally
            {
                if (previous != null && previous.Length > 0) PlayerSettings.SetGraphicsAPIs(target, previous);
                PlayerSettings.SetUseDefaultGraphicsAPIs(target, automatic);
            }
        }

        static void Test(string file, string root, int expected)
        {
            var assets = AssetBundle.LoadFromFile(file);
            if (!assets) throw new Exception("Could not re-open built shader bundle");
            try
            {
                var shaders = assets.LoadAllAssets<Shader>();
                if (shaders.Length != expected) throw new Exception("Incomplete shader bundle " + file);
                foreach (var s in shaders)
                {
                    if (!s.isSupported || ShaderUtil.ShaderHasError(s)) throw new Exception("Invalid " + s.name);
                    Debug.Log("[ReCamTest] Shader " + s.name + " supported");
                }
                var suite = typeof(ReCamBuild).Assembly.GetType("ReCam.EditorTools.RenderTests");
                if (suite != null) suite.GetMethod("Run").Invoke(null, new object[] { shaders, root });
                Debug.Log("[ReCamTest] Bundle OK " + shaders.Length + " shaders on " + SystemInfo.graphicsDeviceName);
            }
            finally { assets.Unload(true); }
        }
    }
}
