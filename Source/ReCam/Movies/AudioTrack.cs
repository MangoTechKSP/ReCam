using System;
using System.Globalization;
using System.IO;
using System.Text;

namespace ReCam
{
    public sealed partial class ReplayExporter
    {
        private sealed class AudioTrack
        {
            internal const string Intermediate = "render.m4a";
            private const int Rate = 48000;
            private readonly string file;
            private readonly double start, speed;

            internal AudioTrack(string file, double start, double speed)
            {
                this.file = file;
                this.start = start;
                this.speed = speed;
            }

            internal string Input()
            {
                if (!File.Exists(file)) throw new FileNotFoundException("找不到录音文件。");
                string seek = start > 0 ? " -ss " + Number(start) : "";
                return " -protocol_whitelist file" + seek + " -i " + Quote(Path.GetFullPath(file));
            }

            internal static int Timescale(int fps)
            {
                // Least common multiple keeps both frame boundaries and AAC edits sample-accurate.
                int a = Rate, b = fps;
                while (b != 0) { int next = a % b; a = b; b = next; }
                return Rate / a * fps;
            }

            internal static long Samples(int frames, int fps) => ((long)frames * Rate + fps / 2) / fps;
            private static string Number(double n) => n.ToString("0.############", CultureInfo.InvariantCulture);

            internal string Encode(int frames, int fps)
            {
                if (!(start >= 0 && start < double.PositiveInfinity && speed >= .05 && speed <= 5))
                    throw new ArgumentException("音频起点或速度无效。");
                long samples = Samples(frames, fps);
                long sourceSamples = (long)Math.Round((long)frames * Rate * speed / fps, MidpointRounding.AwayFromZero);
                var filter = new StringBuilder("aresample=48000,atrim=end_sample=").Append(sourceSamples)
                    .Append(",asetpts=N/SR/TB");
                if (speed != 1)
                {
                    // Give the tempo filters a short silent tail for their overlap windows.
                    // Each stage stays in the pitch-preserving range, even at 0.05x and 5x.
                    filter.Append(",apad=pad_len=8192");
                    double factor = speed;
                    while (factor < .5) { filter.Append(",atempo=0.5"); factor *= 2; }
                    while (factor > 2) { filter.Append(",atempo=2"); factor /= 2; }
                    if (factor != 1) filter.Append(",atempo=").Append(Number(factor));
                }
                filter.Append(",apad=whole_len=").Append(samples)
                    .Append(",atrim=end_sample=").Append(samples).Append(",asetpts=N/SR/TB");
                return " -map 1:a:0 -af \"" + filter + "\" -c:a aac -ar 48000 -ac 2 -b:a 192k";
            }
        }
    }
}
