using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace ReCam
{
    // Use one image packet at each capture time. FFmpeg's image demuxer would otherwise
    // round timestamps to 1/25 s before the interpolation filter can see them.
    internal sealed class MovieTimeline
    {
        private const long Clock = 1000000;
        internal int FrameCount, Missing, SourceCount;
        internal bool Uniform;
        internal string Extension;
        internal string Sequence;
        private struct Frame
        {
            internal string File;
            internal long Time;
        }

        internal static MovieTimeline Write(string manifest, string[] paths, double[] times, int fps, int captureFps,
            Func<bool> canceled)
            => Write(manifest, paths, times, fps, captureFps, canceled, 1);

        internal static MovieTimeline Write(string manifest, string[] paths, double[] times, int fps, int captureFps,
            Func<bool> canceled, double speed)
        {
            if (paths == null || times == null || paths.Length == 0 || paths.Length != times.Length)
                throw new ArgumentException("缺少录制帧，或帧与时间戳数量不同。");
            if (fps < 1 || fps > 240)
                throw new ArgumentException("帧率需为 1–240 fps。");
            if (captureFps < 0 || captureFps > 240)
                throw new ArgumentException("录制帧率无效。");

            var frames = new List<Frame>(paths.Length);
            bool uniform = captureFps > 0, numbered = true;
            string extension = null, directory = null;
            var intervals = captureFps > 0 ? Array.Empty<double>() : new double[times.Length - 1];
            for (int i = 0; i < times.Length; ++i)
            {
                if (canceled()) throw new OperationCanceledException();
                if (double.IsNaN(times[i]) || double.IsInfinity(times[i]) || (i > 0 && times[i] <= times[i - 1]))
                    throw new ArgumentException("每一帧的时间戳都必须比上一帧大。");
                if (i > 0 && captureFps == 0) intervals[i - 1] = times[i] - times[i - 1];
                if (string.IsNullOrWhiteSpace(paths[i])) continue;
                string path = Path.GetFullPath(paths[i]);
                if (path.IndexOf('\r') >= 0 || path.IndexOf('\n') >= 0)
                    throw new ArgumentException("帧路径不能包含换行符。");
                var file = new FileInfo(path);
                if (!file.Exists || file.Length == 0) continue;
                if (extension == null)
                {
                    extension = file.Extension.ToLowerInvariant();
                    directory = file.DirectoryName;
                }
                if (!string.Equals(extension, file.Extension, StringComparison.OrdinalIgnoreCase))
                    throw new ArgumentException("请勿混用不同格式的图像。");
                if (directory != file.DirectoryName || file.Name != i.ToString("D7", CultureInfo.InvariantCulture) + extension)
                    numbered = false;
                if (uniform && Math.Abs(times[i] - times[0] - (double)i / captureFps) > 0.000001) uniform = false;
                long tick = checked((long)Math.Round((times[i] - times[0]) * Clock / speed));
                var item = new Frame { File = path, Time = tick };
                // Two captures within the same microsecond share one presentation time.
                if (frames.Count > 0 && frames[frames.Count - 1].Time == tick) frames[frames.Count - 1] = item;
                else frames.Add(item);
            }
            if (frames.Count == 0) throw new FileNotFoundException("录制图片均已丢失或为空。");
            Array.Sort(intervals);
            int middle = intervals.Length / 2;
            double tail = captureFps > 0 ? 1.0 / captureFps : intervals.Length == 0 ? 1.0 / fps :
                (intervals[middle] + intervals[(intervals.Length - 1) / 2]) * .5;
            // Scale the last sample and missing-frame holds as well as the timestamp differences.
            double seconds = (times[times.Length - 1] - times[0] + tail) / speed;
            if (speed != 1 && uniform && paths.Length == frames.Count)
                seconds = paths.Length / (captureFps * speed);
            var result = new MovieTimeline
            {
                FrameCount = checked((int)Math.Max(1, Math.Round(seconds * fps, MidpointRounding.AwayFromZero))),
                Missing = paths.Length - frames.Count, SourceCount = frames.Count, Extension = extension,
                Uniform = uniform && paths.Length == frames.Count
            };
            // The offline renderer writes every frame in order. Avoid the concat
            // demuxer reopening a decoder for each picture on this common path.
            if (result.Uniform && numbered && fps == captureFps * speed && directory.IndexOf('%') < 0)
            {
                result.Sequence = Path.Combine(directory, "%07d" + extension);
                return result;
            }
            long typical = Math.Max(1, checked((long)Math.Round(tail * Clock / speed)));
            long end = Math.Max(frames[frames.Count - 1].Time + 1, (long)Math.Ceiling(result.FrameCount * (double)Clock / fps));
            using (var writer = new StreamWriter(manifest, false, new UTF8Encoding(false)))
            {
                writer.NewLine = "\n";
                writer.WriteLine("ffconcat version 1.0");
                if (frames[0].Time > 0) Packet(writer, frames[0].File, frames[0].Time);
                for (int i = 0; i < frames.Count; ++i)
                {
                    if (canceled()) throw new OperationCanceledException();
                    long next = i + 1 < frames.Count ? frames[i + 1].Time : end;
                    long span = next - frames[i].Time;
                    // Keep the previous image through a long capture stall instead of
                    // inventing a slow pan over the whole gap.
                    if (i + 1 < frames.Count && span > Math.Max(Clock / (4 * speed), 3 * typical))
                    {
                        Packet(writer, frames[i].File, span - typical);
                        span = typical;
                    }
                    Packet(writer, frames[i].File, span);
                }
                // Motion compensation needs future samples. The encoder caps its output at
                // FrameCount, so these lookahead images do not lengthen the movie.
                for (int i = 0; i < 3; ++i)
                    Packet(writer, frames[frames.Count - 1].File, Math.Max(Clock / fps + 1, typical));
            }
            return result;
        }

        private static void Packet(StreamWriter writer, string path, long microseconds)
        {
            // A backslash is a legal filename character on POSIX, including inside a quoted concat entry.
            string escaped = (Path.DirectorySeparatorChar == '\\' ? path.Replace('\\', '/') : path).Replace("'", "'\\''");
            writer.WriteLine("file 'file:" + escaped + "'");
            writer.WriteLine("option framerate 1000000");
            writer.WriteLine("duration " + (microseconds / (double)Clock).ToString("F6", CultureInfo.InvariantCulture));
        }
    }
}
