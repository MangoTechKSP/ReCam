using System;
using System.IO;
using System.Threading;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ReCam.EditorTools
{
    public static class PhotoCaptureRenderChecks
    {
        static void Check(bool ok, string message)
        {
            if (!ok) throw new InvalidOperationException("Photo capture: " + message);
        }

        static void Drain(PhotoCapture camera)
        {
            for (int i = 0; i < 2000 && camera.Busy; ++i)
            {
                Thread.Sleep(5);
                camera.Tick();
            }
            Check(!camera.Busy, "worker timed out");
        }

        public static void Run(string root)
        {
            const int w = 1280, h = 720;
            var previous = RenderTexture.active;
            bool srgb = GL.sRGBWrite;
            var folder = Path.GetFullPath(Path.Combine(root, "PhotoChecks", Guid.NewGuid().ToString("N"), "Photos"));
            var frame = new RenderTexture(w, h, 0, RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Linear);
            var chart = new Texture2D(2, 2, TextureFormat.RGBAFloat, false, true) { filterMode = FilterMode.Point };
            var decoded = new Texture2D(2, 2, TextureFormat.RGBA32, false, true);
            var camera = new PhotoCapture(folder);
            try
            {
                camera.Tick();
                Check(!camera.Busy && !camera.Preview && camera.LastPath == null && !Directory.Exists(folder), "idle work");
                bool linear = QualitySettings.activeColorSpace == ColorSpace.Linear;
                Color middle = new Color(linear ? Mathf.GammaToLinearSpace(.5f) : .5f, 0, 0, 0);
                chart.SetPixels(new[] { middle, middle, new Color(0, 0, 2, 0), new Color(0, 0, 2, 0) });
                chart.Apply();
                GL.sRGBWrite = false;
                Graphics.Blit(chart, frame);
                RenderTexture.active = frame;
                camera.Capture(frame);
                Check(camera.Busy && camera.LastPath == null && RenderTexture.active == frame && !GL.sRGBWrite,
                    "shutter state and active target");
                GL.Clear(false, true, Color.green);
                camera.Capture(frame); // Ignore a duplicate while the first shutter owns the writer.
                Drain(camera);
                var first = camera.LastPath;
                Check(camera.Error == null && first != null && Path.GetDirectoryName(first) == folder &&
                    Path.GetExtension(first) == ".png", "save path " + camera.Error);
                Check(Directory.GetFiles(folder).Length == 1 && File.Exists(first), "one atomic image");
                var bytes = File.ReadAllBytes(first);
                Check(ImageConversion.LoadImage(decoded, bytes, false) && decoded.width == w && decoded.height == h,
                    "native PNG dimensions");
                var low = decoded.GetPixel(10, 10);
                var high = decoded.GetPixel(w / 2, h - 10);
                Check(Math.Abs(low.r - .5f) < .012f && low.b < .01f && high.b > .99f && high.r < .01f &&
                    low.a > .99f && high.a > .99f, "gamma, orientation, HDR clamp, opaque sky " + low + " " + high);
                var preview = camera.Preview as Texture2D;
                Check(preview && preview.width >= 360 && preview.width < w && preview.height * w == preview.width * h &&
                    Math.Abs(preview.GetPixel(10, 10).r - low.r) < .01f, "thumbnail resolution and color");
                camera.Capture(null);
                Check(camera.Error != null && !camera.Busy && camera.LastPath == first, "invalid frame handling");
                camera.Capture(frame);
                Drain(camera);
                Check(camera.Error == null && camera.LastPath != first && File.Exists(first) &&
                    Directory.GetFiles(folder).Length == 2 && ImageConversion.LoadImage(decoded, File.ReadAllBytes(camera.LastPath), false)
                    && decoded.GetPixel(10, 10).g > .99f && camera.Preview == preview && preview.GetPixel(10, 10).g > .99f,
                    "second shutter, preview refresh and unique filename");
                using (var invalid = new PhotoCapture(first))
                {
                    invalid.Capture(frame);
                    Drain(invalid);
                    Check(invalid.Error != null && invalid.LastPath == null && !invalid.Preview, "I/O failure reported");
                }
                camera.Capture(frame);
                camera.Dispose();
                Check(!camera.Busy && !camera.Preview && !preview, "scene cleanup");
                for (int i = 0; i < 2000 && Directory.GetFiles(folder, "*.png").Length < 3; ++i) Thread.Sleep(5);
                Check(Directory.GetFiles(folder, "*.png").Length == 3 && Directory.GetFiles(folder).Length == 3,
                    "in-flight image completed after camera disposal");
                Debug.Log("[ReCamTest] Photo capture PNG, color, orientation, thumbnail, repeated shutter and teardown passed");
            }
            finally
            {
                camera.Dispose();
                RenderTexture.active = previous;
                GL.sRGBWrite = srgb;
                Object.DestroyImmediate(frame);
                Object.DestroyImmediate(chart);
                Object.DestroyImmediate(decoded);
            }
        }
    }
}
