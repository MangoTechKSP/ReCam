using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Threading;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;

namespace ReCam
{
    // A table per color space, created only by the HDR writer. No per-pixel powers
    // or Unity object access on the worker. Negative/NaN radiances map to black.
    internal static class ReplayHalf
    {
        private static readonly Lazy<ushort[]> Gamma = new Lazy<ushort[]>(() => MakeTable(false));
        private static readonly Lazy<ushort[]> Linear = new Lazy<ushort[]>(() => MakeTable(true));
        internal static ushort[] Table(bool linearInput) => (linearInput ? Linear : Gamma).Value;

        private static ushort[] MakeTable(bool linearInput)
        {
            var result = new ushort[65536];
            for (int bits = 1; bits < 0x7c00; ++bits)
            {
                if (linearInput) { result[bits] = (ushort)bits; continue; }
                int exp = bits >> 10;
                double value = ((bits & 1023) + (exp > 0 ? 1024 : 0)) * Math.Pow(2, Math.Max(1, exp) - 25);
                // Unity's exact gamma transfer uses sRGB below white and power 2.2 above it.
                double linear = value <= .04045 ? value / 12.92 :
                    value < 1 ? Math.Pow((value + .055) / 1.055, 2.4) : Math.Pow(value, 2.2);
                if (linear >= 65504) { result[bits] = 0x7bff; continue; }
                if (linear < 1.0 / 16384) { result[bits] = (ushort)Math.Round(linear * 16777216); continue; }
                int exponent = (int)(BitConverter.DoubleToInt64Bits(linear) >> 52) - 1023;
                result[bits] = (ushort)(((exponent + 14) << 10) + Math.Round(linear * Math.Pow(2, 10 - exponent)));
            }
            result[0x7c00] = 0x7bff;
            return result;
        }
    }

    internal sealed class ReplayRecorder
    {
        private sealed class Slot
        {
            internal int Busy;
            internal bool Reading;
            internal byte[] Pixels;
            internal ushort[] Half;
            internal RenderTexture Buffer;
            internal Action<AsyncGPUReadbackRequest> Callback;
            #if UNITY_EDITOR
            internal AsyncGPUReadbackRequest Request;
            #endif
            internal double Seconds;
            internal int Sequence;
            internal byte[] Compressed;
            internal Exception Error;
        }

        private readonly Slot[] slots;
        private readonly BlockingCollection<Slot> ready;
        private readonly BlockingCollection<Slot> encoded;
        private int activeWorkers;
        private readonly CaptureClock clock;
        private readonly int fps, quality;
        private readonly bool flip, offline, hdr, png, linearInput;
        private readonly string folder, extension;
        private RenderTexture readbackTarget;
        private Texture2D staging;
        private int pending, sequence;
        private long bytes;
        private bool closed;
        internal int Width { get; }
        internal int Height { get; }
        internal string Folder => folder;
        internal bool Synchronous { get; }
        internal int Workers { get; }
        internal bool Closing { get; private set; }
        internal volatile int Written;
        internal volatile string Issue;
        internal volatile bool Finished;
        internal ReplayClip Clip;
        internal int Skipped { get; private set; }
        internal double Duration { get; private set; }
        internal long Bytes => Interlocked.Read(ref bytes);
        internal bool CanAccept
        {
            get
            {
                if (Closing || Issue != null) return false;
                foreach (var slot in slots)
                    if (Volatile.Read(ref slot.Busy) == 0) return true;
                return false;
            }
        }

        internal ReplayRecorder(string root, int width, int height, int limit, int fps, int quality, bool flip,
            bool hdr = false, bool offline = false, bool linearInput = false, bool png = false,
            bool synchronous = false, int workers = 0)
        {
            if (width < 2 || height < 2 || fps < 1 || fps > 240) throw new ArgumentOutOfRangeException();
            this.fps = fps;
            this.quality = quality;
            this.flip = flip;
            this.offline = offline;
            this.hdr = hdr;
            this.png = png && !hdr;
            this.linearInput = linearInput;
            Synchronous = synchronous || !SystemInfo.supportsAsyncGPUReadback;
            if (Synchronous && hdr && !SystemInfo.SupportsTextureFormat(TextureFormat.RGBAHalf))
                throw new NotSupportedException("HDR 需要浮点渲染目标");
            extension = hdr ? ".exr" : png ? ".png" : ".jpg";
            folder = Path.Combine(root, "take-" + DateTime.Now.ToString("yyyyMMdd-HHmmss-fff", CultureInfo.InvariantCulture)
                + "-" + Guid.NewGuid().ToString("N").Substring(0, 6));
            ReplayClip.Layout(width, height, limit, out int w, out int h, out int count);
            Width = w;
            Height = h;
            clock = new CaptureClock(fps);
            if (hdr) count = Math.Min(count, Math.Max(2, (128 << 20) / (w * h * 16)));
            slots = new Slot[count];
            ready = new BlockingCollection<Slot>(count);
            Workers=WorkerCount(workers,count,Environment.ProcessorCount);
            encoded=new BlockingCollection<Slot>(count);
            for (int i = 0; i < count; ++i)
            {
                var slot = slots[i] = new Slot();
                if (!Synchronous) slot.Callback = request => OnRead(slot, request);
            }
            activeWorkers=Workers;
            int started=0;
            try
            {
                for(;started<Workers;started++)
                    new Thread(CompressFrames) { IsBackground=true, Name="ReCam compressor "+(started+1) }.Start();
                new Thread(WriteFrames) { IsBackground = true, Name = "ReCam frame writer" }.Start();
            }
            catch
            {
                Interlocked.Add(ref activeWorkers,started-Workers);
                ready.CompleteAdding();
                throw;
            }
        }

        internal static int WorkerCount(int requested,int slots,int processors)
        {
            int desired=requested<=0?Math.Max(1,processors/2):requested;
            return Math.Max(1,Math.Min(Math.Min(processors,slots),Math.Min(desired,4)));
        }

        // Rate limit before readback. Never wait for a writer or grow the queue.
        internal void Capture(RenderTexture frame, double now)
        {
            if (offline || Closing || Issue != null || !clock.Due(now, out double seconds)) return;
            Duration = seconds;
            if (sequence >= ReplayClip.MaxFrames || seconds >= 86400)
            {
                Issue = "单段达到录制上限，已停止";
                Stop();
                return;
            }
            if (!QueueFrame(frame, seconds) && Issue == null) Skipped++;
        }

        // Advance the offline timeline only after submission. A full queue returns
        // false without consuming the index, including when the encoder is slow.
        internal bool TryFrame(RenderTexture frame, int index)
        {
            if (!offline) throw new InvalidOperationException("需要离线录制器");
            if (Closing || Issue != null) return false;
            if (index != sequence) throw new ArgumentOutOfRangeException(nameof(index));
            double seconds = (double)index / fps;
            if (index >= ReplayClip.MaxOfflineFrames || seconds >= 86400)
            {
                Issue = "单段达到录制上限，已停止";
                Stop();
                return false;
            }
            if (!QueueFrame(frame, seconds)) return false;
            Duration = seconds + 1.0 / fps;
            return true;
        }

        private bool QueueFrame(RenderTexture frame, double seconds)
        {
            if (hdr && (frame == null || (frame.format != RenderTextureFormat.ARGBHalf && frame.format != RenderTextureFormat.ARGBFloat)))
            {
                Issue = "HDR 需要浮点渲染目标";
                Stop();
                return false;
            }
            Slot slot = null;
            for (int i = 0; i < slots.Length; ++i)
                if (Interlocked.CompareExchange(ref slots[i].Busy, 1, 0) == 0) { slot = slots[i]; break; }
            if (slot == null) return false;
            var active = RenderTexture.active;
            try
            {
                if (hdr && slot.Half == null) slot.Half = new ushort[Width * Height * 4];
                if (!hdr && slot.Pixels == null) slot.Pixels = new byte[Width * Height * 4];
                var target = Synchronous ? readbackTarget : slot.Buffer;
                if (target == null)
                {
                    target = RenderTexture.GetTemporary(Width, Height, 0,
                        hdr ? RenderTextureFormat.ARGBHalf : RenderTextureFormat.ARGB32,
                        hdr ? RenderTextureReadWrite.Linear : RenderTextureReadWrite.sRGB);
                    if (Synchronous) readbackTarget = target;
                    else slot.Buffer = target;
                    target.wrapMode = TextureWrapMode.Clamp;
                    target.filterMode = FilterMode.Bilinear;
                }
                if (hdr && !flip && frame.width == Width && frame.height == Height && frame.antiAliasing == 1 &&
                    frame.graphicsFormat == target.graphicsFormat && (SystemInfo.copyTextureSupport & CopyTextureSupport.Basic) != 0)
                    Graphics.CopyTexture(frame, 0, 0, target, 0, 0);
                else if (flip) Graphics.Blit(frame, target, new Vector2(1, -1), new Vector2(0, 1));
                else Graphics.Blit(frame, target);
                slot.Seconds = seconds;
                slot.Sequence = sequence++;
                if (Synchronous)
                {
                    // Only devices without asynchronous readback need this stall. Reuse one
                    // staging texture and copy CPU memory directly, without uploading it again.
                    if (staging == null)
                        staging = new Texture2D(Width, Height, hdr ? TextureFormat.RGBAHalf : TextureFormat.RGBA32, false, hdr)
                            { hideFlags = HideFlags.HideAndDontSave };
                    RenderTexture.active = target;
                    staging.ReadPixels(new Rect(0, 0, Width, Height), 0, 0, false);
                    if (hdr) staging.GetRawTextureData<ushort>().CopyTo(slot.Half);
                    else staging.GetRawTextureData<byte>().CopyTo(slot.Pixels);
                    if (!ready.TryAdd(slot)) throw new InvalidOperationException("写入队列异常，已停止录制");
                    return Issue == null;
                }
                slot.Reading = true;
                pending++;
                var request = AsyncGPUReadback.Request(slot.Buffer, 0, hdr ? TextureFormat.RGBAHalf : TextureFormat.RGBA32, slot.Callback);
                #if UNITY_EDITOR
                slot.Request = request;
                #endif
                if (request.hasError && slot.Reading) OnRead(slot, request);
                return Issue == null;
            }
            catch (Exception e)
            {
                RenderTexture.active = active;
                if (slot.Reading) { slot.Reading = false; pending--; }
                Issue = "读取显卡失败，已停止录制。" + e.Message;
                Stop();
                return false;
            }
            finally { RenderTexture.active = active; }
        }

        #if UNITY_EDITOR
        internal void DrainForEditor()
        {
            DrainPendingForEditor();
            Stop();
        }

        internal void DrainPendingForEditor()
        {
            foreach (Slot slot in slots)
            {
                if (!slot.Reading) continue;
                slot.Request.WaitForCompletion();
                if (slot.Reading) OnRead(slot, slot.Request);
            }
        }
        #endif

        private void OnRead(Slot slot, AsyncGPUReadbackRequest request)
        {
            if (!slot.Reading) return;
            slot.Reading = false;
            pending--;
            try
            {
                if (request.hasError) Issue = "异步读回失败，已停止录制";
                else
                {
                    // Unity 2019 restricts NativeArray access on ordinary worker threads.
                    // Copy once into the fixed reusable RGBA buffer before the request expires.
                    if (hdr) request.GetData<ushort>().CopyTo(slot.Half);
                    else request.GetData<byte>().CopyTo(slot.Pixels);
                    if (!ready.TryAdd(slot)) Issue = "写入队列异常，已停止录制";
                }
            }
            catch (Exception e) { Issue = "读取像素失败。" + e.Message; }
            if (Issue != null || Closing) Stop();
        }

        // Closing a scene leaves pending GPU transfers alive. Last callback releases Unity
        // textures on the camera thread. The writer drains the finite CPU queue separately.
        internal void Stop()
        {
            Closing = true;
            if (closed || pending != 0) return;
            closed = true;
            if (readbackTarget != null) RenderTexture.ReleaseTemporary(readbackTarget);
            readbackTarget = null;
            if (staging != null)
            {
                if (Application.isPlaying) UnityEngine.Object.Destroy(staging);
                else UnityEngine.Object.DestroyImmediate(staging);
                staging = null;
            }
            foreach (Slot slot in slots)
            {
                if (slot.Buffer != null) RenderTexture.ReleaseTemporary(slot.Buffer);
                slot.Buffer = null;
            }
            ready.CompleteAdding();
        }

        private byte[] Encode(Slot slot)
        {
            // A movie frame represents the opaque composite. Sky shaders often leave
            // alpha at zero, which would make the PNG or EXR appear blank in editors.
            if (hdr)
            {
                ushort[] table = ReplayHalf.Table(linearInput);
                ushort[] rgba = slot.Half;
                for (int i = 0; i < rgba.Length; i += 4)
                {
                    rgba[i] = table[rgba[i]];
                    rgba[i + 1] = table[rgba[i + 1]];
                    rgba[i + 2] = table[rgba[i + 2]];
                    rgba[i + 3] = 0x3c00;
                }
                return ImageConversion.EncodeArrayToEXR(rgba, GraphicsFormat.R16G16B16A16_SFloat,
                    (uint)Width, (uint)Height, 0, Texture2D.EXRFlags.CompressZIP);
            }
            if (png)
            {
                for (int i = 3; i < slot.Pixels.Length; i += 4) slot.Pixels[i] = 255;
                return ImageConversion.EncodeArrayToPNG(slot.Pixels, GraphicsFormat.R8G8B8A8_UNorm,
                    (uint)Width, (uint)Height, 0);
            }
            return ImageConversion.EncodeArrayToJPG(slot.Pixels, GraphicsFormat.R8G8B8A8_UNorm,
                (uint)Width, (uint)Height, 0, quality);
        }

        // One slot is owned by exactly one stage: readback, compression or disk.
        // Compression never touches a Unity object or waits for the main thread.
        private void CompressFrames()
        {
            try
            {
                foreach(var slot in ready.GetConsumingEnumerable())
                {
                    try { if(Issue==null) slot.Compressed=Encode(slot); }
                    catch(Exception e) { slot.Error=e; }
                    encoded.Add(slot);
                }
            }
            finally
            {
                if(Interlocked.Decrement(ref activeWorkers)==0) encoded.CompleteAdding();
            }
        }

        private IEnumerable<Slot> InOrder()
        {
            // At most slots.Length frames can be in flight, even if a slow frame
            // finishes last. Keep the index sequential without holding up producers.
            var waiting=new Slot[slots.Length];
            int next=0;
            foreach(var completed in encoded.GetConsumingEnumerable())
            {
                waiting[completed.Sequence%waiting.Length]=completed;
                while(waiting[next%waiting.Length]!=null)
                {
                    int at=next++%waiting.Length;
                    var slot=waiting[at]; waiting[at]=null;
                    yield return slot;
                }
            }
        }

        private void WriteFrames()
        {
            StreamWriter index = null;
            DriveInfo volume = null;
            try
            {
                try
                {
                    volume = ReplayClip.Storage(folder);
                    if (!ReplayClip.HasSpace(volume, hdr)) throw new IOException("磁盘剩余空间不足 1 GB 安全余量");
                    Directory.CreateDirectory(folder);
                    index = new StreamWriter(new FileStream(Path.Combine(folder, ReplayClip.IndexName),
                        FileMode.CreateNew, FileAccess.Write, FileShare.Read)) { AutoFlush = true };
                    index.WriteLine(fps.ToString(CultureInfo.InvariantCulture));
                }
                catch (Exception ex) { Issue = ex.Message; }

                foreach (Slot slot in InOrder())
                {
                    try
                    {
                        if (index == null || Issue!=null || (!offline && bytes >= ReplayClip.MaxBytes)) continue;
                        if(slot.Error!=null) throw slot.Error;
                        if (!ReplayClip.HasSpace(volume, hdr))
                            throw new IOException("可用磁盘空间不足，已停止录制");
                        int size = slot.Compressed.Length;
                        if (size <= 0 || size > (hdr ? ReplayClip.MaxExr : ReplayClip.MaxJpeg)) throw new IOException(extension + " 图像编码失败");
                        if (!offline && bytes + size > ReplayClip.MaxBytes) throw new IOException("单段达到 8 GB，已停止录制");
                        using (var file = new FileStream(Path.Combine(folder, ReplayClip.FrameName(slot.Sequence, extension)),
                            FileMode.CreateNew, FileAccess.Write, FileShare.Read))
                            file.Write(slot.Compressed, 0, size);
                        index.WriteLine(slot.Sequence.ToString(CultureInfo.InvariantCulture) + "\t" +
                            slot.Seconds.ToString("R", CultureInfo.InvariantCulture));
                        Interlocked.Add(ref bytes, size);
                        Written++;
                        if (!offline && bytes >= ReplayClip.MaxBytes) Issue = "单段达到 8 GB，已停止录制";
                    }
                    catch (Exception e)
                    {
                        Issue = "录制已停止。" + e.Message;
                        try { index?.Dispose(); } catch (IOException) { }
                        index = null;
                    }
                    finally
                    {
                        slot.Compressed=null; slot.Error=null;
                        Interlocked.Exchange(ref slot.Busy, 0);
                    }
                }
                index?.Dispose();
                if (Written > 0)
                {
                    Clip = new ReplayClip(folder);
                    if (offline && Issue == null && (Written != sequence || Written != Clip.Paths.Length))
                        Issue = "离线帧数不符";
                }
            }
            catch (Exception e) { Issue = e.Message; }
            finally
            {
                foreach (Slot slot in slots) { slot.Pixels = null; slot.Half = null; slot.Compressed=null; }
                encoded.Dispose();
                ready.Dispose();
                Finished = true;
            }
        }
    }
}
