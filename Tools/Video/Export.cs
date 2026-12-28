using System;
using System.Globalization;
using System.IO;
using System.Collections.Generic;
using System.Threading;
using System.Text;

namespace ReCam
{
    internal static class ExportCommand
    {
        private const string Syntax =
#if NET10_0_OR_GREATER
            "dotnet ReCam.Export.dll " +
#else
            "ReCam.Export.exe " +
#endif
            "<take-folder> [--fps 1..240] [--4k | --size 1920x1080] [--no-interpolate] " +
            "[--hdr] [--dolby-rpu auto|file.bin] " +
            "[--audio file.wav | --no-audio] [--audio-start seconds] [--audio-speed 0.05..5] " +
            "[--output file.mp4] [--ffmpeg path-to-ffmpeg] [--lang code]";
        private static string Help => L.T("将 ReCam 帧序列导出为 MP4。") + Environment.NewLine + Syntax +
            Environment.NewLine + L.T("语言选项") + "    --lang " +
            "auto|zh-cn|en|zh-tw|ja|ru|de|es|fr|it|pt|ko|pl    /    RECAM_LANG";

        private static int Main(string[] args)
        {
            var previous = Console.OutputEncoding;
            try
            {
                Console.OutputEncoding = new UTF8Encoding(false);
                string locale = Environment.GetEnvironmentVariable("RECAM_LANG");
                var parameters = new List<string>();
                // Parse the language before constructing diagnostics, even with --help.
                for (int i = 0; i < args.Length; i++)
                {
                    if (args[i] == "--lang" || args[i].StartsWith("--lang=", StringComparison.Ordinal))
                    {
                        string code = args[i] == "--lang" ? (++i < args.Length ? args[i] : "") : args[i].Substring(7);
                        if (string.IsNullOrWhiteSpace(code) || code[0] == '-')
                        {
                            SetLocale(locale);
                            Console.Error.WriteLine(Help);
                            return 2;
                        }
                        locale = code;
                    }
                    else parameters.Add(args[i]);
                }
                SetLocale(locale);
                return Run(parameters.ToArray());
            }
            finally { Console.OutputEncoding = previous; }
        }

        private static void SetLocale(string locale)
        {
            locale = (locale ?? "").Trim();
            if (locale.Length == 0) locale = "en";
            if (locale.Equals("auto", StringComparison.OrdinalIgnoreCase))
                locale = CultureInfo.CurrentUICulture.Name;
            L.Set(0, locale);
        }

        private static int Run(string[] args)
        {
            bool interactive = args.Length == 0 && !Console.IsInputRedirected;
            if (interactive)
            {
                Console.WriteLine(L.T("ReCam 离线导出 · 按 Ctrl+C 取消编码"));
                Console.Write(L.T("将含 frames.tsv 的录像文件夹拖入此窗口，然后按回车。") + "\n> ");
                string folder = (Console.ReadLine() ?? "").Trim().Trim('"');
                if (folder.Length == 0) return 2;
                var selected = new List<string> { folder };
                Console.Write(L.T("输出帧率为 1–240 fps，直接按回车保留原帧率。") + "\n> ");
                string fps = (Console.ReadLine() ?? "").Trim();
                if (fps.Length > 0) { selected.Add("--fps"); selected.Add(fps); }
                Console.Write(L.T("导出为 3840×2160？") + " [y/N] ");
                if (string.Equals(Console.ReadLine(), "y", StringComparison.OrdinalIgnoreCase)) selected.Add("--4k");
                Console.Write(L.T("使用运动补偿插帧？") + " [Y/n] ");
                if (string.Equals(Console.ReadLine(), "n", StringComparison.OrdinalIgnoreCase)) selected.Add("--no-interpolate");
                args = selected.ToArray();
            }
            int code = Execute(args);
            if (interactive)
            {
                Console.WriteLine(L.T("按回车关闭"));
                Console.ReadLine();
            }
            return code;
        }

        private static int Execute(string[] args)
        {
            if (args.Length == 0 || args[0] == "--help" || args[0] == "/?")
            {
                Console.WriteLine(Help);
                return args.Length == 0 ? 2 : 0;
            }
            try
            {
                int fps = 0, width = 0, height = 0;
                bool uhd = false, interpolate = true, hdr = false;
                string output = null, ffmpeg = null, rpu = null, audio = null;
                bool mute = false, audioEdit = false, startSet = false;
                double audioStart = 0, audioSpeed = 1;
                for (int i = 1; i < args.Length; ++i)
                {
                    switch (args[i])
                    {
                        case "--4k": uhd = true; break;
                        case "--hdr": hdr = true; break;
                        case "--dolby-rpu": rpu = Argument(args, ref i); break;
                        case "--size":
                            string[] size = Argument(args, ref i).Split('x', 'X', '×');
                            if (size.Length != 2 || !int.TryParse(size[0], out width) ||
                                !int.TryParse(size[1], out height) || width <= 0 || height <= 0)
                                throw new ArgumentException(Help);
                            break;
                        case "--no-interpolate": interpolate = false; break;
                        case "--no-audio": mute = true; break;
                        case "--audio":
                            audio = Argument(args, ref i);
                            if (string.IsNullOrWhiteSpace(audio)) throw new ArgumentException(Help);
                            break;
                        case "--audio-start":
                            startSet = true;
                            audioEdit = true;
                            if (!double.TryParse(Argument(args, ref i), NumberStyles.Float, CultureInfo.InvariantCulture,
                                out audioStart) || !(audioStart >= 0 && audioStart < double.PositiveInfinity))
                                throw new ArgumentException(L.T("音频起点或速度无效。"));
                            break;
                        case "--audio-speed":
                            audioEdit = true;
                            if (!double.TryParse(Argument(args, ref i), NumberStyles.Float, CultureInfo.InvariantCulture,
                                out audioSpeed) || !(audioSpeed >= .05 && audioSpeed <= 5))
                                throw new ArgumentException(L.T("音频起点或速度无效。"));
                            break;
                        case "--output": output = Argument(args, ref i); break;
                        case "--ffmpeg": ffmpeg = Argument(args, ref i); break;
                        case "--fps":
                            if (!int.TryParse(Argument(args, ref i), NumberStyles.Integer, CultureInfo.InvariantCulture, out fps) ||
                                fps < 1 || fps > 240) throw new ArgumentException(L.T("帧率需为 1–240 fps。"));
                            break;
                        default: throw new ArgumentException(Help);
                    }
                }
                if ((uhd && width > 0) || (mute && (audioEdit || audio != null))) throw new ArgumentException(Help);
                if (!File.Exists(Path.Combine(args[0], ReplayClip.IndexName)))
                {
                    Console.Error.WriteLine(L.Format("在录像文件夹中找不到 frames.tsv（{0}）。",args[0]));
                    return 1;
                }
                var clip = new ReplayClip(args[0]);
                if (!mute && audio == null)
                {
                    string recorded = Path.Combine(clip.Folder, "audio.wav");
                    if (audioEdit || File.Exists(recorded)) audio = recorded;
                    if (!startSet && audio != null) audioStart = clip.FirstSecond;
                }
                if (fps == 0) fps = clip.Fps;
                hdr |= clip.IsHdr;
                // Prefer the companion encoder only in this standalone tool. The in-game
                // plugin keeps its own discovery order. An explicit --ffmpeg always wins.
                string companion = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, ReplayExporter.ToolName("ffmpeg"));
                if (string.IsNullOrWhiteSpace(ffmpeg) && File.Exists(companion)) ffmpeg = companion;
                if (output == null)
                    output = Path.Combine(clip.Folder, "ReCam-" +
                        DateTime.Now.ToString("yyyyMMdd-HHmmss-fff", CultureInfo.InvariantCulture) + ".mp4");
                Console.WriteLine(L.Format("{0} 帧，{1:0.000} s → {2} fps，{3}，{4}", clip.Paths.Length,clip.Duration,fps,
                    uhd ? "3840×2160" : width > 0 ? width + "×" + height : L.T("原尺寸"),
                    hdr ? (rpu == null ? "HDR10" : "Dolby Vision 8.1") :
                    L.T(interpolate ? "自适应插帧" : "按时间戳采样")));
                using (var job = new ReplayExporter(ffmpeg)
                    { AudioFile = audio, AudioStart = audioStart, AudioSpeed = audioSpeed })
                {
                    ConsoleCancelEventHandler cancel = (sender, ev) => { ev.Cancel = true; job.Cancel(); };
                    Console.CancelKeyPress += cancel;
                    try
                    {
                        job.Export(clip.Paths, clip.Seconds, output, fps, uhd, interpolate, clip.Fps, width, height, hdr, rpu);
                        double last = -1;
                        while (job.Busy)
                        {
                            double current = job.ProgressPercent;
                            if (last != current) { Console.Write("\r{0,6}% ", current.ToString("F2",CultureInfo.InvariantCulture)); last = current; }
                            Thread.Sleep(100);
                        }
                        if (job.Succeeded)
                        {
                            Console.WriteLine("\r100.00% {0}  {1}", L.Message(job.Status), job.OutputFile);
                            return 0;
                        }
                        Console.Error.WriteLine("\n" + L.Message(job.Status) + " " + L.Message(job.Error));
                        return string.IsNullOrEmpty(job.Error) ? 130 : 1;
                    }
                    finally { Console.CancelKeyPress -= cancel; }
                }
            }
            catch (Exception ex) { Console.Error.WriteLine(L.Message(ex.Message)); return 1; }
        }

        private static string Argument(string[] args, ref int index)
        {
            if (++index >= args.Length) throw new ArgumentException(Help);
            return args[index];
        }
    }
}
