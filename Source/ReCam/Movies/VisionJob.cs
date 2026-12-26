using System;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace ReCam
{
    public sealed partial class ReplayExporter
    {
        // Only constructed for an explicitly requested Dolby Vision render.
        // No tools, metadata scans or additional render targets during flight.
        private sealed class VisionJob : IDisposable
        {
            internal readonly string DirectoryName, Tool, Mux, Probe, Base, Stream, Rpu, Stats, Config;
            internal readonly bool Auto;
            internal VisionJob(string prefix, string ffmpeg, string rpu)
            {
                string bin = Path.GetDirectoryName(Path.GetFullPath(ffmpeg));
                DirectoryName = Path.GetDirectoryName(prefix);
                Tool = Find(bin, "dovi_tool.exe");
                Mux = Find(bin, "MP4Box.exe");
                Probe = Find(bin, "ffprobe.exe");
                Base = prefix + ".hevc";
                Stream = prefix + ".dv.hevc";
                Auto = string.Equals(rpu, "auto", StringComparison.OrdinalIgnoreCase);
                Rpu = Auto ? prefix + ".rpu.bin" : Path.GetFullPath(rpu);
                if (!Auto && !File.Exists(Rpu)) throw new FileNotFoundException("缺少 Profile 8.1 RPU 文件。");
                Stats = prefix + ".stats";
                Config = prefix + ".json";
            }
            private static string Find(string bin, string name)
            {
                string tool = Path.Combine(bin, name);
                if (File.Exists(tool)) return tool;
                foreach (string path in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator))
                {
                    try
                    {
                        string dir = path.Trim().Trim('"');
                        if (!Path.IsPathRooted(dir)) continue;
                        tool = Path.Combine(dir, name);
                        if (File.Exists(tool)) return Path.GetFullPath(tool);
                    }
                    catch (ArgumentException) { }
                }
                throw new FileNotFoundException("Dolby Vision 需要在 FFmpeg 目录或 PATH 中提供 " + name);
            }
            public void Dispose()
            {
                Cleanup(Base);
                Cleanup(Stream);
                if (Auto) Cleanup(Rpu);
                Cleanup(Stats);
                Cleanup(Config);
            }
        }

        private void VerifyRpu(VisionJob job, int frames)
        {
            string args = "info -i \"" + job.Rpu + "\" ";
            string summary = Run(job.Tool, args + "-s", job.DirectoryName);
            if (!Regex.IsMatch(summary, @"Frames:\s*" + frames + @"\b") || !Regex.IsMatch(summary, @"Profile:\s*8\b"))
                throw new InvalidDataException("需要与导出帧数一致的 Profile 8.1 RPU。");
            if (!job.Auto)
            {
                // A raw RPU has no container compatibility ID. Reject HLG reshaping
                // curves. The supplied RPU still has to match this edit and grade.
                string first = Run(job.Tool, args + "-f 0", job.DirectoryName);
                if (!first.Contains("\"dovi_profile\": 8") || first.Contains("\"MMR\"") ||
                    !first.Contains("\"bl_video_full_range_flag\": false"))
                    throw new InvalidDataException("需要 HDR10 兼容的单层 8.1 RPU。");
            }
        }

        private void PublishVision(VisionJob job, string partial, int frames, int fps)
        {
            status = "Dolby Vision · RPU";
            string dir = job.DirectoryName;
            if (job.Auto)
            {
                WriteLevels(job, frames, fps);
                Run(job.Tool, "generate -p 8.1 -j \"" + job.Config + "\" -o \"" + job.Rpu + "\"", dir);
                VerifyRpu(job, frames);
            }
            progress = .93f;
            Run(job.Tool, "inject-rpu -i \"" + job.Base + "\" --rpu-in \"" + job.Rpu + "\" -o \"" + job.Stream + "\"", dir);
            progress = .96f;
            // GPAC derives CTS offsets from picture order and writes the dvvC record.
            Run(job.Mux, "-noprog -add \"" + Path.GetFileName(job.Stream) + ":fps=" + fps +
                ":dvp=8.hdr10\" -new \"" + Path.GetFileName(partial) + "\"", dir);
            string probe = Run(job.Probe, "-v error -select_streams v:0 -read_intervals %+#1 " +
                "-show_frames -show_entries stream=avg_frame_rate,nb_frames,color_transfer,pix_fmt:stream_side_data:" +
                "frame_side_data=side_data_type -of default=nw=1 \"" + partial + "\"", dir);
            foreach (string required in new[] { "dv_profile=8", "rpu_present_flag=1", "el_present_flag=0",
                "bl_present_flag=1", "dv_bl_signal_compatibility_id=1", "side_data_type=Dolby Vision RPU Data",
                "side_data_type=Dolby Vision Metadata", "pix_fmt=yuv420p10le", "color_transfer=smpte2084",
                "avg_frame_rate=" + fps + "/1", "nb_frames=" + frames })
                if (!("\n" + probe.Replace("\r", "")).Contains("\n" + required + "\n"))
                    throw new InvalidDataException("Dolby Vision 封装校验失败：" + required);
        }

        // PQ-code estimates from a 128x72 tap on the existing encode pass. Avoid
        // per-pixel C# work or a separate 4K decode pass. Each group lasts at most
        // half a second, with early boundaries on large luma changes.
        private void WriteLevels(VisionJob job, int frames, int fps)
        {
            using (var writer = new StreamWriter(job.Config, false, new UTF8Encoding(false)))
            {
                writer.Write("{\"level6\":{\"max_display_mastering_luminance\":1000," +
                    "\"min_display_mastering_luminance\":1,\"max_content_light_level\":0," +
                    "\"max_frame_average_light_level\":0},\"shots\":[");
                int start = 0, count = 0, max = 0, sum = 0, avg = -1, previous = 0;
                foreach (string line in File.ReadLines(job.Stats))
                {
                    if (canceled) throw new OperationCanceledException();
                    if (line.StartsWith("lavfi.signalstats.YAVG=", StringComparison.Ordinal))
                        avg = PqCode(line);
                    if (!line.StartsWith("lavfi.signalstats.YMAX=", StringComparison.Ordinal)) continue;
                    if (avg < 0) throw new InvalidDataException("缺少平均亮度数据。");
                    if (count > 0 && (count >= Math.Max(1, fps / 2) || Math.Abs(previous - avg) > 320))
                    {
                        WriteShot(writer, start, count, max, sum);
                        start += count;
                        max = sum = count = 0;
                    }
                    max = Math.Max(max, PqCode(line));
                    sum += avg;
                    ++count;
                    previous = avg;
                    avg = -1;
                }
                if (count == 0 || start + count != frames)
                    throw new InvalidDataException("Dolby Vision 亮度采样帧数不符。");
                WriteShot(writer, start, count, max, sum);
                writer.Write("]}");
            }
        }

        private static int PqCode(string line)
        {
            double value = double.Parse(line.Substring(line.IndexOf('=') + 1), CultureInfo.InvariantCulture);
            return Math.Min(3079, Math.Max(0, (int)Math.Round((value - 64) * 4095 / 876)));
        }

        private static void WriteShot(StreamWriter writer, int start, int count, int peak, int total)
        {
            if (start > 0) writer.Write(',');
            // Level 1 CM v4.0 syntax imposes lower bounds on peak/average codes.
            int max = Math.Max(2081, peak);
            int mean = Math.Max(1229, Math.Min(max - 1, total / count));
            writer.Write("{\"start\":" + start + ",\"duration\":" + count +
                ",\"metadata_blocks\":[{\"Level1\":{\"min_pq\":0,\"max_pq\":" + max +
                ",\"avg_pq\":" + mean + "}}]}");
        }
    }
}
