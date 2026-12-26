using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;

namespace ReCam
{
    // Monotonic wall-clock time is independent of KSP time warp and the physics clock.
    internal sealed class CaptureClock
    {
        private readonly double period;
        private double start = -1, next;
        internal CaptureClock(int fps) { period = 1.0 / fps; }
        internal bool Due(double now, out double seconds)
        {
            if (start < 0) start = now;
            seconds = now - start;
            if (seconds + 1e-7 < next) return false;
            // Never burst to catch up. The time stamps describe gaps for the exporter.
            next = (Math.Floor((seconds + 1e-7) / period) + 1) * period;
            return true;
        }
    }

    internal sealed class ReplayClip
    {
        internal const string IndexName = "frames.tsv";
        internal const int MaxFrames = 180000;
        internal const int MaxOfflineFrames = 1000000;
        internal const long MaxBytes = 8L * 1024 * 1024 * 1024;
        internal const long Reserve = 1024L * 1024 * 1024;
        internal const int MaxJpeg = 48 * 1024 * 1024;
        internal const int MaxExr = 80 * 1024 * 1024;
        internal readonly string Folder;
        internal readonly string[] Paths;
        internal readonly double[] Seconds;
        internal readonly int Fps;
        internal bool IsHdr { get; }
        internal bool IsPng { get; }
        internal double FirstSecond { get; }
        internal double Duration => Seconds[Seconds.Length - 1] + 1.0 / Fps;

        internal static void Layout(int sourceWidth, int sourceHeight, int heightLimit, out int width, out int height, out int slots)
        {
            double scale = heightLimit > 0 ? Math.Min(1, (double)heightLimit / sourceHeight) : 1;
            // Preserve 4K including DCI. Bound pathological multi-monitor or supersampled inputs.
            scale = Math.Min(scale, Math.Sqrt((4096.0 * 2304) / sourceWidth / sourceHeight));
            width = Math.Max(2, ((int)(sourceWidth * scale + .0001)) & ~1);
            height = Math.Max(2, ((int)(sourceHeight * scale + .0001)) & ~1);
            slots = Math.Min(4, Math.Max(2, (128 << 20) / (width * height * 8)));
        }

        internal static string FrameName(int sequence, string extension = ".jpg") =>
            sequence.ToString("D7", CultureInfo.InvariantCulture) + extension;

        internal static DriveInfo Storage(string folder)
        {
            var path=Path.GetFullPath(folder);
            var volume=new DriveInfo(Path.GetPathRoot(path));
            if(Path.DirectorySeparatorChar!='/') return volume;
            // Steam libraries on Unix may be on a different mount than the OS.
            foreach(var disk in DriveInfo.GetDrives())
            {
                string prefix=disk.Name.TrimEnd('/')+"/";
                if(prefix.Length>volume.Name.Length && path.StartsWith(prefix,StringComparison.Ordinal))
                    volume=disk;
            }
            return volume;
        }
        internal static bool HasSpace(DriveInfo volume, bool hdr = false) =>
            volume.AvailableFreeSpace > Reserve + (hdr ? MaxExr : MaxJpeg);

        internal ReplayClip(string folder)
        {
            Folder = Path.GetFullPath(folder);
            var entries = new SortedDictionary<double, string>();
            string extension = null;
            using (var reader = new StreamReader(Path.Combine(Folder, IndexName)))
            {
                int fps;
                if (!int.TryParse(reader.ReadLine(), NumberStyles.None, CultureInfo.InvariantCulture, out fps) || fps < 1 || fps > 240)
                    throw new InvalidDataException("录制索引缺少有效帧率");
                Fps = fps;
                // GPU callbacks may arrive out of order, including while draining a stopped session.
                for (int i = 0; i < MaxOfflineFrames; ++i)
                {
                    string line = reader.ReadLine();
                    if (line == null) break;
                    string[] row = line.Split('\t');
                    double seconds;
                    int number;
                    if (row.Length != 2 || !int.TryParse(row[0], NumberStyles.None, CultureInfo.InvariantCulture, out number)
                        || number >= MaxOfflineFrames || !double.TryParse(row[1], NumberStyles.Float, CultureInfo.InvariantCulture, out seconds)
                        || !(seconds >= 0 && seconds <= 86400)) continue;
                    // Construct paths locally, never interpret index contents as filenames.
                    if (extension == null)
                    {
                        IsHdr = File.Exists(Path.Combine(Folder, FrameName(number, ".exr")));
                        IsPng = !IsHdr && File.Exists(Path.Combine(Folder, FrameName(number, ".png")));
                        extension = IsHdr ? ".exr" : IsPng ? ".png" : ".jpg";
                    }
                    entries[seconds] = Path.Combine(Folder, FrameName(number, extension));
                }
            }
            if (entries.Count == 0) throw new InvalidDataException("录像中没有可用的帧");
            Seconds = new double[entries.Count];
            Paths = new string[entries.Count];
            int n = 0;
            double origin = 0;
            foreach (var entry in entries)
            {
                if (n == 0) origin = entry.Key;
                Seconds[n] = entry.Key - origin;
                Paths[n++] = entry.Value;
            }
            FirstSecond = origin;
        }

        internal int At(double seconds)
        {
            int index = Array.BinarySearch(Seconds, seconds);
            return index >= 0 ? index : Math.Max(0, ~index - 1);
        }

        internal byte[] Read(int index)
        {
            using (var stream = new FileStream(Paths[index], FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                if (stream.Length < 2 || stream.Length > (IsHdr ? MaxExr : MaxJpeg)) throw new InvalidDataException("帧大小异常");
                var bytes = new byte[stream.Length];
                for (int offset = 0; offset < bytes.Length;)
                {
                    int count = stream.Read(bytes, offset, bytes.Length - offset);
                    if (count <= 0) throw new EndOfStreamException();
                    offset += count;
                }
                return bytes;
            }
        }

        internal static ReplayClip Latest(string root)
        {
            if (Directory.Exists(root))
            {
                string[] folders = Directory.GetDirectories(root, "take-*");
                Array.Sort(folders, StringComparer.OrdinalIgnoreCase);
                for (int i = folders.Length - 1; i >= 0; --i)
                {
                    if (!File.Exists(Path.Combine(folders[i], IndexName))) continue;
                    try
                    {
                        var clip = new ReplayClip(folders[i]);
                        if (!clip.IsHdr) return clip; // Unity LoadImage only accepts JPEG/PNG.
                    }
                    catch (InvalidDataException) { }
                    catch (IOException) { }
                }
            }
            throw new FileNotFoundException("ReCam/ 中没有录制");
        }
    }
}
