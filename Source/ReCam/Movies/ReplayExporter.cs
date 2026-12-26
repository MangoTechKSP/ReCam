using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;

namespace ReCam
{
    // This class deliberately has no game/Unity dependency. All disk and process work
    // happens on a background thread. The UI only polls the volatile fields.
    public sealed partial class ReplayExporter : IDisposable
    {
        private readonly object gate = new object();
        private readonly string executable;
        private Process process;
        private volatile bool busy, succeeded, canceled, disposed;
        private volatile int progress; // Hundredths of a percent. Reserve 100.00 for the published MP4.
        private volatile string status = "待导出", error = "", output = "";

        public bool Busy { get { return busy; } }
        public bool Succeeded { get { return succeeded; } }
        public float Progress { get { return progress / 10000f; } }
        public double ProgressPercent { get { return progress / 100d; } }
        public string Status { get { return status; } }
        public string Error { get { return error; } }
        public string OutputFile { get { return output; } }
        public string AudioFile { get; set; }
        public double AudioStart { get; set; }
        public double AudioSpeed { get; set; } = 1;

        public ReplayExporter(string ffmpegPath = null) { executable = ffmpegPath; }

        public static string ToolName(string stem) => Path.DirectorySeparatorChar == '\\' ? stem + ".exe" : stem;

        public static string FindFFmpeg()
        {
            string name = ToolName("ffmpeg");
            string custom = Environment.GetEnvironmentVariable("RECAM_FFMPEG");
            if (!string.IsNullOrWhiteSpace(custom) && File.Exists(custom)) return Path.GetFullPath(custom);
            string plugin = Path.GetDirectoryName(typeof(ReplayExporter).Assembly.Location);
            string app = AppDomain.CurrentDomain.BaseDirectory;
            string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            string[] candidates = {
                string.IsNullOrEmpty(plugin) ? null : Path.Combine(plugin, "..", "PluginData", "Video", name),
                Path.Combine(app, "GameData", "ReCam", "PluginData", "Video", name),
                string.IsNullOrEmpty(local) ? null : Path.Combine(local, "ReCam", "Video", name)
            };
            foreach (string path in candidates)
                if (File.Exists(path)) return Path.GetFullPath(path);
            string system = FindTool(null, "ffmpeg");
            if (system != null) return system;
            // A checkout's local compiler/test output tree, never the current working directory.
            for (var dir = new DirectoryInfo(app); dir != null; dir = dir.Parent)
            {
                string file = Path.Combine(dir.FullName, "build", "VideoTools", name);
                if (File.Exists(file) && File.Exists(Path.Combine(dir.FullName, "Source", "ReCam", "ReCam.csproj")))
                    return file;
            }
            return null;
        }

        internal static string FindTool(string bin, string stem)
        {
            string name = ToolName(stem);
            if (!string.IsNullOrEmpty(bin))
            {
                string companion = Path.Combine(bin, name);
                if (File.Exists(companion)) return Path.GetFullPath(companion);
            }
            foreach (string value in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator))
            {
                try
                {
                    string dir = Path.DirectorySeparatorChar == '\\' ? value.Trim().Trim('"') : value;
                    if (!Path.IsPathRooted(dir)) continue;
                    string path = Path.Combine(dir, name);
                    if (File.Exists(path)) return Path.GetFullPath(path);
                }
                catch (ArgumentException) { } // Ignore malformed entries in an unrelated PATH.
            }
            // GUI launchers on macOS and Linux may omit Homebrew, MacPorts and system tools from PATH.
            if (Path.DirectorySeparatorChar == '/')
                foreach (string dir in new[] { "/opt/homebrew/bin", "/usr/local/bin", "/opt/local/bin", "/usr/bin", "/bin" })
                {
                    string path = Path.Combine(dir, name);
                    if (File.Exists(path)) return path;
                }
            return null;
        }

        // Keep the original CLR signature for plugins compiled against 0.1.x.
        public void Export(string[] paths, double[] seconds, string outputFile, int fps,
            bool upscale4K, bool opticalFlow, int captureFps)
        {
            Export(paths, seconds, outputFile, fps, upscale4K, opticalFlow, captureFps, 0, 0, false, null);
        }

        public void Export(string[] paths, double[] seconds, string outputFile, int fps,
            bool upscale4K = false, bool opticalFlow = true, int captureFps = 0,
            int width = 0, int height = 0, bool hdr = false, string dolbyRpu = null)
        {
            Start(paths, seconds, outputFile, fps, upscale4K, opticalFlow, captureFps, width, height, hdr, dolbyRpu, null);
        }

        // Flight re-renders already bake their playback rate into the source frames.
        internal void ExportRecording(string[] paths, double[] seconds, string outputFile, int fps,
            bool upscale4K, bool opticalFlow, int captureFps, double speed)
        {
            if (speed != .25 && speed != .5 && speed != 1 && speed != 2)
                throw new ArgumentOutOfRangeException(nameof(speed));
            Start(paths, seconds, outputFile, fps, upscale4K, opticalFlow, captureFps, 0, 0, false, null, speed);
        }

        private void Start(string[] paths, double[] seconds, string outputFile, int fps, bool upscale4K,
            bool opticalFlow, int captureFps, int width, int height, bool hdr, string dolbyRpu, double? recordingSpeed)
        {
            lock (gate)
            {
                if (disposed) throw new ObjectDisposedException(nameof(ReplayExporter));
                if (busy) return;
                string[] files = (string[])paths?.Clone();
                double[] stamps = (double[])seconds?.Clone();
                // These settings belong to this take, even if the UI immediately starts editing the next one.
                string audioFile = AudioFile;
                var audio = string.IsNullOrWhiteSpace(audioFile) ? null :
                    new AudioTrack(audioFile, AudioStart, recordingSpeed ?? AudioSpeed);
                output = outputFile ?? "";
                error = "";
                progress = 0;
                status = "准备导出";
                succeeded = canceled = false;
                busy = true;
                try
                {
                    var worker = new Thread(() => Encode(files, stamps, fps, upscale4K, opticalFlow, captureFps,
                        width, height, hdr, dolbyRpu, recordingSpeed ?? 1, audio))
                    {
                        Name = "ReCam Movie Export", IsBackground = true, Priority = ThreadPriority.BelowNormal
                    };
                    worker.Start();
                }
                catch (Exception ex) { Fail(ex); busy = false; }
            }
        }

        private void Encode(string[] files, double[] stamps, int fps, bool uhd, bool interpolate, int captureFps,
            int width, int height, bool hdr, string dolbyRpu, double speed, AudioTrack audio)
        {
            string workspace = null;
            try
            {
                if (width == 0 && height == 0)
                {
                    if (uhd) { width = 3840; height = 2160; }
                }
                else if (width < 64 || height < 64 || width > 4096 || height > 2304 || (width | height) % 2 != 0)
                    throw new ArgumentException("宽高需为 64×64 至 4096×2304 范围内的偶数。");
                string ffmpeg = string.IsNullOrWhiteSpace(executable) ? FindFFmpeg() : executable;
                if (string.IsNullOrWhiteSpace(ffmpeg) || !File.Exists(ffmpeg))
                    throw new FileNotFoundException("找不到 FFmpeg。请安装 FFmpeg 或设置 RECAM_FFMPEG。");
                if (!string.Equals(Path.GetExtension(output), ".mp4", StringComparison.OrdinalIgnoreCase))
                    throw new ArgumentException("请选择 .mp4 输出文件。");
                output = Path.GetFullPath(output);
                if (File.Exists(output)) throw new IOException("目标文件已存在，未覆盖。");
                // Keep everything on the destination volume, even when exporting from the standalone CLI.
                string dir = Path.Combine(Path.GetDirectoryName(output), ".recam-" + Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(dir);
                workspace = dir;
                string prefix = Path.Combine(dir, "render");
                string manifest = prefix + ".ffconcat", partial = prefix + ".mp4";
                VisionJob vision = null;
                var timeline = MovieTimeline.Write(manifest, files, stamps, fps, captureFps, () => canceled, speed);
                if (hdr != (timeline.Extension == ".exr"))
                    throw new ArgumentException("HDR10 只接受线性 EXR 序列，SDR 请使用 JPEG 或 PNG。");
                if (!hdr && timeline.Extension != ".jpg" && timeline.Extension != ".jpeg" && timeline.Extension != ".png")
                    throw new ArgumentException("仅支持 JPEG、PNG 或 EXR 图像。");
                if (hdr && (!timeline.Uniform || captureFps != fps))
                    throw new ArgumentException("HDR10 需要完整的逐帧 EXR。请使用与原始渲染相同的帧率。");
                if (!string.IsNullOrWhiteSpace(dolbyRpu))
                {
                    if (!hdr || fps > 120 || width > 3840 || height > 2160)
                        throw new ArgumentException("Dolby Vision 需要 HDR10，最高支持 3840×2160 120 fps。");
                    vision = new VisionJob(prefix, ffmpeg, dolbyRpu);
                    if (!vision.Auto) VerifyRpu(vision, timeline.FrameCount);
                }
                bool motion = !hdr && interpolate && timeline.SourceCount >= 2 &&
                    (!timeline.Uniform || fps > captureFps * speed);
                status = motion ? "运动补偿插帧并编码" : "编码视频";
                string args = Arguments(manifest, partial, timeline, fps, width, height, motion, hdr, vision, audio);
                Run(Path.GetFullPath(ffmpeg), args, dir, timeline.FrameCount, vision == null ? 10000 : 9000);
                if (vision != null) PublishVision(vision, partial, timeline.FrameCount, fps, audio != null);
                lock (gate)
                {
                    if (canceled) throw new OperationCanceledException();
                    if (!File.Exists(partial) || new FileInfo(partial).Length == 0) throw new IOException("编码器未写出视频。");
                    File.Move(partial, output);
                    progress = 10000;
                    succeeded = true;
                    status = timeline.Missing == 0 ? "导出完成" : "导出完成，补齐 " + timeline.Missing + " 个缺帧";
                }
            }
            catch (Exception ex)
            {
                if (canceled || ex is OperationCanceledException) status = "导出已取消";
                else Fail(ex);
            }
            finally
            {
                CleanupWorkspace(workspace);
                lock (gate) busy = false;
            }
        }

        private void Fail(Exception ex)
        {
            error = ex.Message;
            status = "导出失败";
        }

        private static void CleanupWorkspace(string path)
        {
            if (path == null) return;
            try
            {
                // Only the flat, unique directory created for this job. Never follow directory links.
                if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0) return;
                foreach (string item in Directory.GetFiles(path)) File.Delete(item);
                Directory.Delete(path);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        // ProcessStartInfo.Arguments has no argument list on KSP's Mono. Quote paths as one
        // argument, including literal backslashes and double quotes in POSIX file names.
        private static string Quote(string path)
        {
            if (Path.DirectorySeparatorChar == '/' && Type.GetType("Mono.Runtime") != null)
                path = path.Replace("\\", "\\\\");
            return "\"" + path.Replace("\"", "\\\"") + "\"";
        }

        private static string Arguments(string manifest, string partial, MovieTimeline timeline, int fps,
            int width, int height, bool motion, bool hdr, VisionJob vision, AudioTrack audio)
        {
            int threads = Math.Min(8, Math.Max(1, Environment.ProcessorCount / 2));
            const string flags = "lanczos+accurate_rnd+full_chroma_int";
            string input = timeline.Sequence == null ? "-f concat -safe 0 -threads 2 -i " + Quote(Path.GetFileName(manifest)) :
                "-f image2 -framerate " + fps + " -start_number 0 -threads 2 -i " + Quote(timeline.Sequence);
            // zscale accepts both HALF and FLOAT directly. An intermediate swscale
            // conversion from HALF to FLOAT can silently clamp super-white pixels.
            string filter = hdr ?
                "zscale=rangein=full:matrixin=gbr:transferin=linear:primariesin=bt709:" +
                "primaries=bt2020:transfer=smpte2084:matrix=bt2020nc:range=limited:npl=203:dither=ordered," +
                "format=yuv420p10le,limiter=min=64:max=723:planes=1,setsar=1" :
                "scale=w='min(4096,iw)':h='min(2304,ih)':force_original_aspect_ratio=decrease:" +
                "force_divisible_by=2:in_range=auto:out_range=tv:" +
                (timeline.Extension == ".png" ? "" : "in_color_matrix=bt601:") +
                "out_color_matrix=bt709:flags=" + flags + ",format=yuv420p,setsar=1";
            // Estimate at source size, before scaling. Re-rendered frames skip this step.
            if (timeline.Sequence == null)
                filter += motion
                    ? ",minterpolate=fps=" + fps + ":mi_mode=mci:mc_mode=aobmc:me_mode=bilat:me=epzs:vsbmc=1:scd=fdiff"
                    : ",fps=fps=" + fps + ":round=near";
            if (width > 0)
            {
                string size = width + ":" + height;
                filter += ",scale=" + size + ":force_original_aspect_ratio=decrease:force_divisible_by=2:flags=" + flags +
                    ",pad=" + size + ":(ow-iw)/2:(oh-ih)/2:black,setsar=1";
                if (!hdr) filter += ",unsharp=5:5:0.2:3:3:0";
            }
            // When muxing audio, finish the video filter without stopping the companion audio encoder.
            if (audio != null || (vision != null && vision.Auto)) filter += ",trim=end_frame=" + timeline.FrameCount;
            string graph = vision != null && vision.Auto ?
                "-filter_complex_threads " + threads + " -filter_complex \"[0:v]" + filter +
                ",split=2[enc][lum];[lum]scale=128:72:flags=area," +
                "signalstats,metadata=mode=print:file=" + Path.GetFileName(vision.Stats) + ",nullsink\" -map \"[enc]\"" :
                "-map 0:v:0 -filter_threads " + threads + " -vf \"" + filter + "\"";
            string codec = hdr ?
                "-c:v libx265 -preset fast -crf 16 -pix_fmt yuv420p10le -color_primaries bt2020 -color_trc smpte2084" +
                " -colorspace bt2020nc -x265-params \"pools=" + threads + ":frame-threads=2:rc-lookahead=12:hdr10=1" +
                ":hdr10-opt=1:colorprim=bt2020:transfer=smpte2084:colormatrix=bt2020nc:log-level=warning" +
                ":master-display=G(13250,34500)B(7500,3000)R(34000,16000)WP(15635,16450)L(10000000,1)" +
                (vision == null ? "\" -tag:v hvc1" : ":repeat-headers=1:dolby-vision-profile=8.1\"") :
                "-c:v libx264 -crf 16 -preset medium -threads " + threads +
                " -rc-lookahead 16 -pix_fmt yuv420p -colorspace bt709 -color_primaries bt709 -color_trc bt709";
            int scale = fps * 1000;
            string sound = audio == null ? "" : audio.Encode(timeline.FrameCount, fps);
            string limit = audio == null ? " -frames:v " + timeline.FrameCount : "";
            string mux = vision == null ? sound + " -movflags +faststart -movie_timescale " +
                (audio == null ? scale : AudioTrack.Timescale(fps)) +
                " -video_track_timescale " + scale + " -n " + Quote(Path.GetFileName(partial)) :
                " -f hevc -n " + Quote(Path.GetFileName(vision.Base)) +
                (audio == null ? "" : sound + " -movie_timescale 48000 " + AudioTrack.Intermediate);
            return "-nostdin -hide_banner -loglevel error -xerror -nostats -progress pipe:1 -stats_period 0.3" +
                " -protocol_whitelist file " + input + (audio == null ? " -an" : audio.Input()) + " -sn -dn " + graph +
                limit + " -r " + fps + " -fps_mode cfr " + codec + " -color_range tv" + mux;
        }

        internal static ProcessStartInfo ToolStartInfo(string file, string args, string workingDirectory)
        {
            var start = new ProcessStartInfo(file, args)
            {
                UseShellExecute = false, CreateNoWindow = true, WindowStyle = ProcessWindowStyle.Hidden,
                WorkingDirectory = workingDirectory, RedirectStandardOutput = true, RedirectStandardError = true,
                StandardErrorEncoding = Encoding.UTF8, StandardOutputEncoding = Encoding.UTF8
            };
            // Only the child process gets these settings. KSP and parallel exports keep their own paths.
            start.EnvironmentVariables["TMPDIR"] = workingDirectory;
            start.EnvironmentVariables["TMP"] = workingDirectory;
            start.EnvironmentVariables["TEMP"] = workingDirectory;
            start.EnvironmentVariables.Remove("FFREPORT");
            return start;
        }

        private string Run(string file, string args, string workingDirectory, int expected = 0, int share = 0)
        {
            var tail = new StringBuilder();
            var reply = new StringBuilder();
            using (var child = new Process())
            {
                child.StartInfo = ToolStartInfo(file, args, workingDirectory);
                child.ErrorDataReceived += (sender, e) =>
                {
                    if (string.IsNullOrWhiteSpace(e.Data)) return;
                    lock (tail)
                    {
                        tail.AppendLine(e.Data);
                        if (tail.Length > 2048) tail.Remove(0, tail.Length - 2048);
                    }
                };
                int actual = 0;
                try
                {
                    lock (gate)
                    {
                        if (canceled) throw new OperationCanceledException();
                        if (!child.Start()) throw new IOException("无法启动 " + Path.GetFileName(file));
                        process = child;
                        try { child.PriorityClass = ProcessPriorityClass.Idle; }
                        catch (Exception) { } // Some Mono platforms don't support priorities.
                    }
                    child.BeginErrorReadLine();
                    string line;
                    while ((line = child.StandardOutput.ReadLine()) != null)
                    {
                        if (expected == 0)
                        {
                            if (reply.Length < 65536) reply.AppendLine(line);
                            continue;
                        }
                        if (!line.StartsWith("frame=", StringComparison.Ordinal)) continue;
                        int n;
                        if (!int.TryParse(line.Substring(6), NumberStyles.Integer, CultureInfo.InvariantCulture, out n)) continue;
                        actual = n;
                        progress = Math.Max(progress, FrameProgress(n, expected, share));
                    }
                    child.WaitForExit();
                    if (canceled) throw new OperationCanceledException();
                    if (child.ExitCode != 0)
                    {
                        string details;
                        lock (tail) details = tail.ToString().Trim();
                        throw new InvalidOperationException((expected > 0 ? "FFmpeg" : Path.GetFileName(file)) +
                            " (" + child.ExitCode + ") " + details);
                    }
                    if (actual != expected)
                        throw new InvalidDataException("视频帧数不符，预期 " + expected + "，实际 " + actual + "。");
                    return reply.ToString();
                }
                finally
                {
                    lock (gate)
                    {
                        if (process != null) Stop(process);
                        process = null;
                    }
                }
            }
        }

        internal static int FrameProgress(int frame, int total, int share)
        {
            long count = Math.Min(total, Math.Max(0, frame));
            return Math.Min(9999, (int)((count * share + total / 2) / total));
        }

        private static void Stop(Process child)
        {
            try { if (!child.HasExited) child.Kill(); }
            catch (InvalidOperationException) { }
            catch (System.ComponentModel.Win32Exception) { }
        }

        public void Cancel()
        {
            lock (gate)
            {
                if (!busy || succeeded) return;
                canceled = true;
                if (process != null) Stop(process);
            }
        }

        public void Dispose()
        {
            lock (gate) { disposed = true; Cancel(); }
        }
    }
}
