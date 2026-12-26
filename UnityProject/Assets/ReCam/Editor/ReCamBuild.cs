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
            Directory.CreateDirectory(root);
            var output = Path.Combine(root, "shaders");
            Directory.CreateDirectory(output);
            PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.StandaloneWindows64, false);
            PlayerSettings.SetGraphicsAPIs(BuildTarget.StandaloneWindows64, new[] { GraphicsDeviceType.Direct3D11 });
            var paths = AssetDatabase.FindAssets("t:Shader", new[] { "Assets/ReCam" })
                .Select(AssetDatabase.GUIDToAssetPath).OrderBy(p => p).ToArray();
            var bundle = new AssetBundleBuild { assetBundleName = "recam-windows.bundle", assetNames = paths };
            var manifest = BuildPipeline.BuildAssetBundles(output, new[] { bundle },
                BuildAssetBundleOptions.ChunkBasedCompression | BuildAssetBundleOptions.StrictMode,
                BuildTarget.StandaloneWindows64);
            if (!manifest) throw new Exception("ReCam shader build failed");
            var assets = AssetBundle.LoadFromFile(Path.Combine(output, bundle.assetBundleName));
            if (!assets) throw new Exception("Could not re-open built shader bundle");
            try
            {
                var shaders = assets.LoadAllAssets<Shader>();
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
