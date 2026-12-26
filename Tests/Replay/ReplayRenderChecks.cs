using System;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Threading;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ReCam.EditorTools
{
    public static class ReplayRenderChecks
    {
        public static void Run(string root)
        {
            var old = RenderTexture.active;
            var chart = new Texture2D(320, 180, TextureFormat.RGB24, false);
            var frame = new RenderTexture(320, 180, 0, RenderTextureFormat.ARGBHalf);
            var decoded = new Texture2D(2, 2, TextureFormat.RGB24, false);
            var recorder = new ReplayRecorder(Path.Combine(root, "ReplayChecks"), 320, 180, 0, 30, 98, false);
            try
            {
                for (int y = 0; y < 180; ++y)
                for (int x = 0; x < 320; ++x)
                    chart.SetPixel(x, y, y < 90 ? Color.red : Color.blue);
                chart.Apply();
                Graphics.Blit(chart, frame);
                recorder.Capture(frame, 123.4);
                recorder.Capture(frame, 123.45);
                recorder.Capture(frame, 123.48);
                recorder.Stop();
                recorder.DrainForEditor();
                int waits = 0;
                while (!recorder.Finished && waits++ < 500) Thread.Sleep(10);
                if (!recorder.Finished || recorder.Issue != null || recorder.Written != 3)
                    throw new Exception("Replay capture " + recorder.Written + " frames, " + recorder.Issue);
                var clip = recorder.Clip;
                if (Math.Abs(clip.Seconds[2] - .08) > .00001) throw new Exception("Replay timing");
                if (!ImageConversion.LoadImage(decoded, clip.Read(0), false)) throw new Exception("Replay decode");
                Color low = decoded.GetPixel(20, 20), high = decoded.GetPixel(200, 150);
                if (low.r < .9f || high.b < .9f) throw new Exception("Replay orientation low=" + low + " high=" + high);
                Debug.Log("[ReCamTest] Replay JPG readback, worker, timestamps, direction and decoding passed");
                RecordUhd(root, chart, decoded);
                RecordOffline(root, frame, decoded, false, false);
                RecordOffline(root, frame, decoded, true, true);
                RecordOffline(root, frame, decoded, true, false);
                RecordOffline(root, frame, decoded, false, false, true);
                RecordOffline(root, frame, decoded, true, true, true);
            }
            finally
            {
                recorder.Stop();
                RenderTexture.active = old;
                Object.DestroyImmediate(chart);
                Object.DestroyImmediate(frame);
                Object.DestroyImmediate(decoded);
            }
        }

        private static void RecordOffline(string root, RenderTexture frame, Texture2D decoded, bool hdr, bool linear,
            bool synchronous=false)
        {
            string target = Path.Combine(root, "ReplayChecks");
            var recorder = new ReplayRecorder(target, frame.width, frame.height, 0, 120, 98, false, hdr, true, linear, !hdr, synchronous, synchronous?1:4);
            RenderTexture old = RenderTexture.active;
            try
            {
                int retries = 0, count = hdr && !linear ? 16 : 5;
                for (int i = 0; i < count; ++i)
                {
                    RenderTexture.active = frame;
                    GL.Clear(false, true, new Color(2 - i / 16f, .5f, 1, 0));
                    while (!recorder.TryFrame(frame, i))
                    {
                        if (recorder.Issue != null || ++retries > 1000)
                            throw new Exception("Replay retry failed " + recorder.Issue);
                        recorder.DrainPendingForEditor();
                        Thread.Sleep(5);
                    }
                    if (RenderTexture.active != frame) throw new Exception("Offline readback changed active target");
                }
                recorder.Stop();
                recorder.DrainForEditor();
                int waits = 0;
                while (!recorder.Finished && waits++ < 1000) Thread.Sleep(10);
                if (!recorder.Finished || recorder.Issue != null || recorder.Written != count ||
                    recorder.Skipped != 0 || (!recorder.Synchronous && retries == 0) || recorder.CanAccept)
                    throw new Exception("Offline capture " + recorder.Issue + " count=" + recorder.Written + " retries=" + retries);
                var clip = recorder.Clip;
                if (clip.IsHdr != hdr || clip.IsPng == hdr || clip.Fps != 120 || clip.Paths.Length != count)
                    throw new Exception("Offline capture format");
                var index=File.ReadAllLines(Path.Combine(clip.Folder,ReplayClip.IndexName));
                for(int i=0;i<count;i++)
                    if(!index[i+1].StartsWith(i+"\t",StringComparison.Ordinal)) throw new Exception("Unordered frame index");
                Debug.Log("[ReCamTest] Ordered CPU frames: "+recorder.Workers+" workers, "+count+" frames");
                for (int i = 0; i < count; ++i)
                    if (Math.Abs(clip.Seconds[i] - i / 120d) > 1e-10 ||
                        Path.GetFileName(clip.Paths[i]) != ReplayClip.FrameName(i, hdr ? ".exr" : ".png"))
                        throw new Exception("Offline presentation time " + i);
                if (hdr)
                {
                    CheckHalfExr(clip.Read(0), frame.width, linear);
                    if (!linear) File.WriteAllText(Path.Combine(target, "hdr-path.txt"), clip.Folder);
                }
                else if (!ImageConversion.LoadImage(decoded, clip.Read(0), false) || decoded.GetPixel(0, 0).a < .99f)
                    throw new Exception("PNG decode");
                if (synchronous && (!recorder.Synchronous || RenderTexture.active != frame))
                    throw new Exception("Synchronous fallback state");
                Debug.Log("[ReCamTest] " + (synchronous ? "Sync fallback " : "Offline ") +
                    (hdr ? linear ? "linear EXR" : "gamma to linear EXR" : "PNG") +
                    " count=" + count + " retries=" + retries + " zero drops, timestamps and pixels OK");
            }
            finally
            {
                recorder.Stop();
                recorder.DrainForEditor();
                RenderTexture.active = old;
            }
        }

        private static string ReadName(BinaryReader file)
        {
            var chars = new StringBuilder();
            for (byte value; (value = file.ReadByte()) != 0;) chars.Append((char)value);
            return chars.ToString();
        }

        // Decode the first OpenEXR ZIP scanline independently. This catches clamping
        // by the graphics driver, wrong channel order, and a second gamma transform.
        private static void CheckHalfExr(byte[] bytes, int width, bool linear)
        {
            using (var source = new MemoryStream(bytes))
            using (var file = new BinaryReader(source))
            {
                if (file.ReadInt32() != 20000630) throw new Exception("EXR header");
                file.ReadInt32();
                string channels = "";
                for (string key; (key = ReadName(file)) != "";)
                {
                    ReadName(file);
                    int size = file.ReadInt32();
                    long end = source.Position + size;
                    if (key == "channels")
                    {
                        for (string name; (name = ReadName(file)) != "";)
                        {
                            channels += name;
                            if (file.ReadInt32() != 1) throw new Exception("Expected half float EXR");
                            source.Position += 12;
                        }
                    }
                    if (key == "compression")
                    {
                        byte codec = file.ReadByte();
                        if (codec != 2 && codec != 3) throw new Exception("Expected EXR ZIP");
                    }
                    source.Position = end;
                }
                source.Position = file.ReadInt64();
                file.ReadInt32();
                int compressed = file.ReadInt32();
                byte[] packed;
                using (var block = new MemoryStream(file.ReadBytes(compressed)))
                using (var output = new MemoryStream())
                {
                    block.Position = 2; // zlib header
                    using (var stream = new DeflateStream(block, CompressionMode.Decompress)) stream.CopyTo(output);
                    packed = output.ToArray();
                }
                for (int i = 1; i < packed.Length; ++i)
                    packed[i] = unchecked((byte)(packed[i - 1] + packed[i] - 128));
                var table = ReplayHalf.Table(linear);
                int[] expected = { table[0x4000], table[0x3800], table[0x3c00], 0x3c00 };
                for (int i = 0; i < expected.Length; ++i)
                {
                    int offset = channels.IndexOf("RGBA"[i]) * width;
                    int value = packed[offset] | (packed[offset + packed.Length / 2] << 8);
                    if (value != expected[i]) throw new Exception("EXR " + "RGBA"[i] + " expected " + expected[i] + " got " + value);
                }
            }
        }

        private static void RecordUhd(string root, Texture2D chart, Texture2D decoded)
        {
            var frame = new RenderTexture(3840, 2160, 0, RenderTextureFormat.ARGB32);
            var recorder = new ReplayRecorder(Path.Combine(root, "ReplayChecks"), 3840, 2160, 0, 120, 98, false);
            var old = RenderTexture.active;
            try
            {
                Graphics.Blit(chart, frame);
                recorder.Capture(frame, 1);
                recorder.Stop();
                recorder.DrainForEditor();
                int waits = 0;
                while (!recorder.Finished && waits++ < 1000) Thread.Sleep(10);
                if (!recorder.Finished || recorder.Issue != null || recorder.Written != 1)
                    throw new Exception("Replay UHD capture " + recorder.Issue);
                if (!ImageConversion.LoadImage(decoded, recorder.Clip.Read(0), false) ||
                    decoded.width != 3840 || decoded.height != 2160 || recorder.Clip.Fps != 120)
                    throw new Exception("Replay UHD output dimensions or target rate");
                Debug.Log("[ReCamTest] Replay one 3840x2160 JPG 98 frame captured and decoded");
            }
            finally
            {
                recorder.Stop();
                RenderTexture.active = old;
                Object.DestroyImmediate(frame);
            }
        }
    }
}
