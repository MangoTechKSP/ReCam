using System;
using System.Globalization;
using System.IO;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using Object = UnityEngine.Object;

namespace ReCam
{
    // The camera owns the source only for this OnRenderImage call. Take one
    // CPU snapshot on release of the shutter, never a continuous screen feed.
    internal sealed class PhotoCapture : IDisposable
    {
        readonly string directory;
        Task<Shot> pending;
        Texture2D preview;
        bool disposed;

        internal PhotoCapture(string directory) { this.directory = Path.GetFullPath(directory); }
        internal bool Busy => pending != null;
        internal Texture Preview => preview;
        internal string LastPath { get; private set; }
        internal string Error { get; private set; }

        internal void Capture(RenderTexture frame)
        {
            if (disposed || Busy) return;
            Error = null;
            try
            {
                if (!frame || !frame.IsCreated()) throw new InvalidOperationException("Missing photo frame.");
                string name = "ReCam-" + DateTime.Now.ToString("yyyyMMdd-HHmmss-fff", CultureInfo.InvariantCulture)
                    + "-" + Guid.NewGuid().ToString("N").Substring(0, 8) + ".png";
                var shot = new Shot { FileName = Path.Combine(directory, name) };
                var pixels = Read(frame);
                int width = frame.width, height = frame.height;
                pending = Task.Run(() => shot.Write(pixels, width, height));
            }
            catch (Exception ex) { Error = ex.Message; }
        }

        static byte[] Read(RenderTexture source)
        {
            var previous = RenderTexture.active;
            bool write = GL.sRGBWrite;
            RenderTexture target = null;
            Texture2D cpu = null;
            try
            {
                // The final post-processing pass has already applied the grade.
                // Only a linear project needs the display transfer on this blit.
                int w = source.width, h = source.height;
                bool linear = QualitySettings.activeColorSpace == ColorSpace.Linear;
                target = RenderTexture.GetTemporary(w, h, 0, RenderTextureFormat.ARGB32,
                    linear ? RenderTextureReadWrite.sRGB : RenderTextureReadWrite.Linear);
                GL.sRGBWrite = linear;
                Graphics.Blit(source, target);
                RenderTexture.active = target;
                cpu = new Texture2D(w, h, TextureFormat.RGBA32, false, false) { hideFlags = HideFlags.HideAndDontSave };
                cpu.ReadPixels(new Rect(0, 0, w, h), 0, 0, false);
                return cpu.GetRawTextureData();
            }
            finally
            {
                RenderTexture.active = previous;
                GL.sRGBWrite = write;
                if (target) RenderTexture.ReleaseTemporary(target);
                Release(cpu);
            }
        }

        // Like ReplayRecorder, only the thread-safe array encoder runs off the
        // main thread. The job can finish after the camera and scene are gone.
        sealed class Shot
        {
            internal string FileName, Failure;
            internal byte[] Thumbnail;
            internal int Width, Height;

            internal Shot Write(byte[] rgba, int w, int h)
            {
                string temporary = FileName + ".partial";
                bool created = false;
                try
                {
                    // Sky/background shaders can leave alpha zero in a finished view.
                    for (int i = 3; i < rgba.Length; i += 4) rgba[i] = 255;
                    byte[] png = ImageConversion.EncodeArrayToPNG(rgba, GraphicsFormat.R8G8B8A8_UNorm,
                        (uint)w, (uint)h, 0);
                    if (png == null || png.Length == 0) throw new IOException("Empty PNG.");
                    MakeThumbnail(rgba, w, h);
                    Directory.CreateDirectory(Path.GetDirectoryName(FileName));
                    using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                    {
                        created = true;
                        stream.Write(png, 0, png.Length);
                    }
                    File.Move(temporary, FileName);
                }
                catch (Exception ex)
                {
                    Failure = ex.Message;
                    if (created) try { File.Delete(temporary); } catch (IOException) { } catch (UnauthorizedAccessException) { }
                }
                return this;
            }

            void MakeThumbnail(byte[] rgba, int w, int h)
            {
                double scale = Math.Min(1, 480.0 / Math.Max(w, h));
                Width = Math.Max(1, (int)Math.Round(w * scale));
                Height = Math.Max(1, (int)Math.Round(h * scale));
                if (scale == 1) { Thumbnail = rgba; return; }
                Thumbnail = new byte[Width * Height * 4];
                // Average each footprint without another GPU readback or a
                // full-size texture upload. The preview uses the saved pixels.
                int dst = 0;
                for (int y = 0; y < Height; ++y)
                for (int x = 0; x < Width; ++x)
                {
                    int x0 = x * w / Width, x1 = (x + 1) * w / Width;
                    int y0 = y * h / Height, y1 = (y + 1) * h / Height;
                    int n = (x1 - x0) * (y1 - y0), r = n / 2, g = r, b = r;
                    for (int row = y0; row < y1; ++row)
                    for (int i = (row * w + x0) * 4, end = (row * w + x1) * 4; i < end; i += 4)
                    {
                        r += rgba[i]; g += rgba[i + 1]; b += rgba[i + 2];
                    }
                    Thumbnail[dst++] = (byte)(r / n);
                    Thumbnail[dst++] = (byte)(g / n);
                    Thumbnail[dst++] = (byte)(b / n);
                    Thumbnail[dst++] = 255;
                }
            }
        }

        internal void Tick()
        {
            if (pending == null || !pending.IsCompleted) return;
            var job = pending;
            pending = null;
            try
            {
                var shot = job.GetAwaiter().GetResult();
                if (shot.Failure != null) { Error = shot.Failure; return; }
                LastPath = shot.FileName;
                if (!preview || preview.width != shot.Width || preview.height != shot.Height)
                {
                    Release(preview);
                    preview = new Texture2D(shot.Width, shot.Height, TextureFormat.RGBA32, false, false)
                        { hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Clamp };
                }
                preview.LoadRawTextureData(shot.Thumbnail);
                preview.Apply(false, false);
            }
            catch (Exception ex) { Error = ex.Message; }
        }

        static void Release(Object value)
        {
            if (!value) return;
            if (Application.isPlaying) Object.Destroy(value);
            else Object.DestroyImmediate(value);
        }

        public void Dispose()
        {
            disposed = true;
            pending = null;
            Release(preview);
            preview = null;
        }
    }
}
