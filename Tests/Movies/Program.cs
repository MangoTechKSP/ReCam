using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using ReCam;

internal static class Program
{
    private static int checks;
    private static string ffmpeg, folder;

    private static int Main(string[] args)
    {
        try { Run(args); return 0; }
        catch (Exception ex) { Console.Error.WriteLine(ex.Message); return 1; }
    }

    private static void Run(string[] args)
    {
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");
        ffmpeg = args.Length > 0 ? Path.GetFullPath(args[0]) : ReplayExporter.FindFFmpeg();
        Check(File.Exists(ffmpeg), "Missing FFmpeg");
        folder = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "movie " + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        CheckRuntime();
        Console.WriteLine("Encoder " + ffmpeg);
        Console.WriteLine("Fixtures " + folder);
        var jpg = Enumerable.Range(0, 5).Select(MakeFrame).ToArray();
        var stamps = new[] { 100d, 100.04, 100.08, 100.12, 100.16 };
        using (var encoder = new ReplayExporter(ffmpeg))
        {
            string output = Path.Combine(folder, "synthetic-4k120.mp4");
            encoder.Export(jpg, stamps, output, 120, true, true);
            Wait(encoder);
            Verify(encoder, output, 3840, 2160, 120, 24);
            VerifyMotion(output);
            CheckRecordingSpeed(encoder, jpg, stamps);
            CheckAudio(encoder, jpg, stamps);

            var variable = new[] { 0d, .009, .040, .076, .153 };
            output = Path.Combine(folder, "variable-60.mp4");
            encoder.Export(jpg, variable, output, 60);
            Wait(encoder);
            Verify(encoder, output, 320, 180, 60, 11);
            output = Path.Combine(folder, "capture-rate-24.mp4");
            encoder.Export(jpg, variable, output, 24, false, true, 15);
            Wait(encoder);
            Verify(encoder, output, 320, 180, 24, 5);

            string[] gaps = (string[])jpg.Clone();
            gaps[0] = null;
            gaps[2] = Path.Combine(folder, "missing.jpg");
            gaps[4] = "";
            output = Path.Combine(folder, "missing-30.mp4");
            encoder.Export(gaps, stamps, output, 30, false, false);
            Wait(encoder);
            Verify(encoder, output, 320, 180, 30, 6);
            Check(encoder.Status.Contains("3"), "Missing count");

            output = Path.Combine(folder, "custom output ' 100%", "still.mp4");
            encoder.Export(new[] { jpg[0] }, new[] { 1d }, output, 120);
            Wait(encoder);
            Verify(encoder, output, 320, 180, 120, 1);
            encoder.Export(jpg, stamps, output, 30);
            Wait(encoder);
            Check(!encoder.Succeeded && File.Exists(output), "Protect prior output");
            CheckOffline(encoder, jpg);
            output = Path.Combine(folder, "rejected.mp4");
            encoder.Export(jpg, stamps, output, 241);
            Wait(encoder);
            Check(!encoder.Succeeded && !File.Exists(output), "Invalid frame rate");
            encoder.Export(new string[5], stamps, output, 30);
            Wait(encoder);
            Check(!encoder.Succeeded && !File.Exists(output), "All frames missing");
            encoder.Export(jpg, new[] { 0d, 1, 1, 2, 3 }, output, 30);
            Wait(encoder);
            Check(!encoder.Succeeded && !File.Exists(output), "Duplicate time");
            string bad = Path.Combine(folder, "invalid.jpg");
            File.WriteAllText(bad, "invalid");
            encoder.Export(new[] { bad }, new[] { 0d }, output, 30);
            Wait(encoder);
            Check(!encoder.Succeeded && !File.Exists(output) && encoder.Error.Contains("FFmpeg"), "Undecodable input");
            encoder.Export(jpg, new[] { 0d, 1, 2, 3, 4 }, output, 120, true);
            var pending = Stopwatch.StartNew();
            while (encoder.Busy && !Directory.EnumerateDirectories(folder, ".recam-*")
                .Any(dir => File.Exists(Path.Combine(dir, "render.ffconcat"))) && pending.ElapsedMilliseconds < 2000)
                Thread.Sleep(10);
            Check(Directory.EnumerateDirectories(folder, ".recam-*")
                .Any(dir => File.Exists(Path.Combine(dir, "render.ffconcat"))), "Export workspace outside output folder");
            Thread.Sleep(250);
            Check(encoder.Busy, "Cancellation test not running");
            encoder.Cancel();
            Wait(encoder);
            Check(encoder.Status.Contains("取消") && !encoder.Succeeded && !File.Exists(output), "Cancel");
        }
        using (var noTool = new ReplayExporter(Path.Combine(folder, ReplayExporter.ToolName("missing"))))
        {
            noTool.Export(jpg, stamps, Path.Combine(folder, "no-tool.mp4"), 30);
            Wait(noTool);
            Check(!noTool.Succeeded && noTool.Error.Contains("FFmpeg"), "FFmpeg missing");
        }
        Check(!Directory.EnumerateFileSystemEntries(folder, ".recam-*", SearchOption.AllDirectories).Any(), "Temporary artifacts");
        Check(jpg.All(File.Exists), "Lost source files");
        Console.WriteLine("PASS " + checks + " movie checks");
    }

    private static void CheckRecordingSpeed(ReplayExporter encoder, string[] jpg, double[] stamps)
    {
        // 100 Hz at quarter speed has exactly the same motion as the 25 Hz reference.
        var fastCapture = Enumerable.Range(0, 5).Select(i => 100 + i / 100d).ToArray();
        string file = Path.Combine(folder, "quarter-4k120.mp4");
        encoder.ExportRecording(jpg, fastCapture, file, 120, true, true, 100, .25);
        Wait(encoder);
        Verify(encoder, file, 3840, 2160, 120, 24);
        VerifyMotion(file);
        foreach (double speed in new[] { .5, 1, 2 })
        {
            file = Path.Combine(folder, "speed-" + (int)(speed * 100) + ".mp4");
            encoder.ExportRecording(jpg, stamps, file, 120, false, true, 25, speed);
            Wait(encoder);
            int count = (int)(24 / speed);
            Verify(encoder, file, 320, 180, 120, count);
            VerifyMotion(file, count, 2.5 * speed);
        }
        file = Path.Combine(folder, "quarter-still.mp4");
        encoder.ExportRecording(new[] { jpg[0] }, new[] { 103d }, file, 60, false, false, 30, .25);
        Wait(encoder);
        Verify(encoder, file, 320, 180, 60, 8);
        file = Path.Combine(folder, "variable-half.mp4");
        encoder.ExportRecording(jpg, new[] { 0d, .009, .040, .076, .153 }, file, 60, false, false, 25, .5);
        Wait(encoder);
        Verify(encoder, file, 320, 180, 60, 23);
    }

    private static void CheckRuntime()
    {
        string suffix = Path.DirectorySeparatorChar == '\\' ? ".exe" : "";
        foreach (string stem in new[] { "ffmpeg", "ffprobe", "MP4Box", "dovi_tool" })
            Check(ReplayExporter.ToolName(stem) == stem + suffix, "Platform tool name " + stem);
        string[] names = { "TEMP", "TMP", "TMPDIR" };
        var previous = names.Select(key => Environment.GetEnvironmentVariable(key)).ToArray();
        var start = ReplayExporter.ToolStartInfo(ffmpeg, "-version", folder);
        Check(!start.UseShellExecute && start.WorkingDirectory == folder, "Child working directory");
        for (int i = 0; i < names.Length; i++)
        {
            Check(start.EnvironmentVariables[names[i]] == folder, "Child temp " + names[i]);
            Check(Environment.GetEnvironmentVariable(names[i]) == previous[i], "Parent temp changed " + names[i]);
        }
        Check(ReplayExporter.FrameProgress(1, 3, 10000) == 3333, "One third progress");
        Check(ReplayExporter.FrameProgress(2, 3, 10000) == 6667, "Progress rounding");
        Check(ReplayExporter.FrameProgress(1, 32, 10000) == 313, "Progress midpoint");
        Check(ReplayExporter.FrameProgress(int.MaxValue, int.MaxValue, 10000) == 9999, "Premature completion");
        Check(ReplayExporter.FrameProgress(100, 100, 9000) == 9000, "Dolby mux reserve");
    }

    private static void CheckAudio(ReplayExporter encoder, string[] jpg, double[] stamps)
    {
        string source = Path.Combine(folder, "audio.wav");
        // A 997 Hz test tone with 180 ms of leading silence, mono at 44.1 kHz.
        RunTool(ffmpeg, "-v error -f lavfi -i sine=f=997:r=44100:d=0.74 -af adelay=180 " +
            "-c:a pcm_s16le -n \"" + source + "\"");
        encoder.AudioFile = source;
        encoder.AudioStart = .1;
        encoder.AudioSpeed = 5; // An ordinary recording must only apply the playback selector.
        string output = Path.Combine(folder, "audio-quarter.mp4");
        encoder.ExportRecording(jpg, stamps, output, 120, false, true, 25, .25);
        encoder.AudioStart = 0;
        encoder.AudioFile = null;
        Wait(encoder);
        Check(encoder.Succeeded, encoder.Error);
        short[] decoded = DecodeAudio(output, 38400);
        Check(Level(decoded, .02, .12) < 30 && Level(decoded, .52, .70) > 600, "Recording speed or start offset");

        var seconds = new[] { 0d, .2, .4, .6, .8 };
        encoder.AudioFile = source;
        encoder.AudioStart = .30;
        foreach (double speed in new[] { .05, 1, 5 })
        {
            output = Path.Combine(folder, "audio-" + (int)(speed * 100) + ".mp4");
            encoder.AudioSpeed = speed;
            encoder.Export(jpg, seconds, output, 30, opticalFlow: false, captureFps: 5);
            encoder.AudioSpeed = 1;
            Wait(encoder);
            Check(encoder.Succeeded, encoder.Error);
            decoded = DecodeAudio(output, 48000);
            Check(Level(decoded, .02, .08) > 600, "Missing source after trim at " + speed);
            int crossings = 0;
            for (int n = 960; n < 3840; n++)
                if (decoded[n] <= 0 && decoded[n+1] > 0) crossings++;
            Check(Math.Abs(crossings - 60) < 5, "Audio pitch changed at " + speed);
            if (speed != .05) Check(Level(decoded, .76, .95) < 20, "Missing silence pad");
            if (speed == 5) Check(Level(decoded, .25, .40) < 20, "Fast audio out of sync");
            else Check(Level(decoded, .25, .40) > 600, "Slow audio out of sync");
        }
        output = Path.Combine(folder, "audio-beyond-end.mp4");
        encoder.AudioStart = 2;
        encoder.Export(jpg, seconds, output, 30, opticalFlow: false, captureFps: 5);
        Wait(encoder);
        Check(encoder.Succeeded, encoder.Error);
        Check(Level(DecodeAudio(output, 48000), .05, .95) < 20, "Start beyond WAV not silent");
        encoder.AudioStart = 0;
        output = Path.Combine(folder, "audio-error.mp4");
        encoder.AudioSpeed = double.NaN;
        encoder.Export(jpg, seconds, output, 30);
        Wait(encoder);
        Check(!encoder.Succeeded && !File.Exists(output), "Invalid audio rate accepted");
        encoder.AudioSpeed = 1;
        encoder.AudioFile = Path.Combine(folder, "missing.wav");
        encoder.Export(jpg, seconds, output, 30);
        Wait(encoder);
        Check(!encoder.Succeeded && !File.Exists(output), "Missing explicit audio file ignored");
        encoder.AudioFile = null;
    }

    private static short[] DecodeAudio(string output, int samples)
    {
        string probe = ReplayExporter.FindTool(Path.GetDirectoryName(ffmpeg), "ffprobe");
        string info = RunTool(probe, "-v error -select_streams a:0 -show_entries " +
            "stream=codec_name,sample_rate,channels,time_base,start_pts,duration_ts -of default=nw=1 \"" + output + "\"");
        foreach (string value in new[] { "codec_name=aac", "sample_rate=48000", "channels=2",
            "time_base=1/48000", "start_pts=0", "duration_ts=" + samples })
            Check(info.Split('\n').Any(line => line.Trim() == value), "Audio mismatch " + value + " " + info);
        var start = new ProcessStartInfo(ffmpeg, "-v error -i \"" + output + "\" -map 0:a:0 -ac 1 -f s16le pipe:1")
            { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true };
        using (var child = Process.Start(start))
        using (var reader = new BinaryReader(child.StandardOutput.BaseStream))
        {
            byte[] data = reader.ReadBytes((samples + 2048) * 2);
            child.WaitForExit();
            Check(child.ExitCode == 0 && data.Length >= samples * 2 && data.Length < (samples + 1024) * 2,
                "Decoded audio length " + data.Length / 2 + " expected " + samples);
            var pcm = new short[samples];
            Buffer.BlockCopy(data, 0, pcm, 0, samples * 2);
            return pcm;
        }
    }

    private static double Level(short[] pcm, double from, double to)
    {
        int first = (int)(from * 48000), last = (int)(to * 48000);
        long sum = 0;
        for (int i = first; i < last; i++) sum += Math.Abs((int)pcm[i]);
        return sum / (double)(last - first);
    }

    private static void CheckOffline(ReplayExporter encoder, string[] jpg)
    {
        var stamps = Enumerable.Range(0, 5).Select(i => i / 48d).ToArray();
        string[] png = Enumerable.Range(0, 5).Select(i => Path.Combine(folder, i.ToString("D7") + ".png")).ToArray();
        for (int i = 0; i < png.Length; ++i)
            using (var image = new Bitmap(jpg[i])) image.Save(png[i], ImageFormat.Png);
        string output = Path.Combine(folder, "png.mp4");
        encoder.Export(png, stamps, output, 48, false, true, 48, 640, 360);
        Wait(encoder);
        Verify(encoder, output, 640, 360, 48, 5);
        output = Path.Combine(folder, "invalid-parameters.mp4");
        encoder.Export(png, stamps, output, 48, false, true, 48, 321, 180);
        Wait(encoder);
        Check(!encoder.Succeeded && !File.Exists(output), "Odd size accepted");
        encoder.Export(png, stamps, output, 48, false, true, 48, hdr: true);
        Wait(encoder);
        Check(!encoder.Succeeded && !File.Exists(output), "SDR mislabeled as HDR");
        encoder.Export(png, stamps, output, 48, false, true, 48, dolbyRpu: "auto");
        Wait(encoder);
        Check(!encoder.Succeeded && !File.Exists(output), "SDR accepted as Dolby");

        string[] exr = png.Select(p => Path.ChangeExtension(p, ".exr")).ToArray();
        const string eq = "'if(lt(X,W/2),1,4)'";
        RunTool(ffmpeg, "-v error -f lavfi -i \"nullsrc=s=320x180:r=48,format=gbrapf32le,geq=r=" + eq +
            ":g=" + eq + ":b=" + eq + ":a='1'\" -start_number 0 -frames:v 5 -c:v exr -format half -n \"" +
            Path.Combine(folder, "%07d.exr") + "\"");
        encoder.Export(exr, stamps, output, 120, captureFps: 48, hdr: true);
        Wait(encoder);
        Check(!encoder.Succeeded && !File.Exists(output), "8-bit HDR interpolation");
        output = Path.Combine(folder, "hdr.mp4");
        encoder.Export(exr, stamps, output, 48, captureFps: 48, hdr: true);
        Wait(encoder);
        Check(encoder.Succeeded, encoder.Error);
        string dir = Path.GetDirectoryName(ffmpeg);
        const string fields = "-v error -show_streams -show_frames -show_entries " +
            "stream=codec_name,pix_fmt,color_primaries,color_transfer,color_space,nb_frames,avg_frame_rate:" +
            "stream_side_data:frame_side_data=side_data_type -of default=nw=1 ";
        string probe = ReplayExporter.FindTool(dir, "ffprobe");
        string info = RunTool(probe, fields + "\"" + output + "\"");
        foreach (string token in new[] { "codec_name=hevc", "pix_fmt=yuv420p10le", "color_transfer=smpte2084",
            "color_primaries=bt2020", "color_space=bt2020nc", "avg_frame_rate=48/1", "nb_frames=5", "Mastering display metadata" })
            Check(info.Contains(token), "HDR metadata missing " + token);
        string stats = RunTool(ffmpeg, "-v error -i \"" + output +
            "\" -vf signalstats,metadata=mode=print:file=- -frames:v 1 -f null -");
        // For PQ 10-bit limited range, 203 and 812 cd/m² map to 573 and 703.
        foreach (string key in new[] { "YLOW", "YHIGH" })
        {
            string value = stats.Split('\n').First(x => x.StartsWith("lavfi.signalstats." + key + "=")).Split('=')[1];
            Console.WriteLine("Decoded HDR " + key + " " + value.Trim());
            Check(Math.Abs(int.Parse(value) - (key == "YLOW" ? 573 : 703)) < 6, "PQ transfer or EXR clipping");
        }
        encoder.AudioFile = Path.Combine(folder, "audio.wav");
        encoder.AudioStart = .25;
        output = Path.Combine(folder, "hdr-audio.mp4");
        encoder.Export(exr, stamps, output, 48, captureFps: 48, hdr: true);
        Wait(encoder);
        Check(encoder.Succeeded, encoder.Error);
        Check(Level(DecodeAudio(output, 5000), .02, .08) > 600, "Silent HDR audio");
        Check(RunTool(probe, fields + "\"" + output + "\"").Contains("Mastering display metadata"),
            "Audio mux lost HDR mastering metadata");
        encoder.AudioFile = null;
        if (ReplayExporter.FindTool(dir, "dovi_tool") == null || ReplayExporter.FindTool(dir, "MP4Box") == null)
        {
            Console.WriteLine("SKIP optional Dolby Vision tooling");
            return;
        }
        output = Path.Combine(folder, "vision.mp4");
        encoder.Export(exr, stamps, output, 48, captureFps: 48, hdr: true, dolbyRpu: "auto");
        Wait(encoder);
        Check(encoder.Succeeded, encoder.Error);
        info = RunTool(probe, fields + "\"" + output + "\"");
        Check(info.Contains("dv_profile=8") && info.Contains("dv_bl_signal_compatibility_id=1") &&
            info.Split('\n').Count(x => x.Contains("Dolby Vision RPU Data")) == 5, "Missing Dolby metadata");
        Console.WriteLine("Verified Dolby Vision 8.1 RPU in all 5 frames");
        encoder.AudioFile = Path.Combine(folder, "audio.wav");
        output = Path.Combine(folder, "vision-audio.mp4");
        encoder.Export(exr, stamps, output, 48, captureFps: 48, hdr: true, dolbyRpu: "auto");
        Wait(encoder);
        Check(encoder.Succeeded, encoder.Error);
        Check(Level(DecodeAudio(output, 5000), .02, .08) > 600, "Silent Dolby Vision audio");
        info = RunTool(probe, fields + "\"" + output + "\"");
        Check(info.Contains("dv_profile=8") && info.Contains("dv_bl_signal_compatibility_id=1") &&
            info.Split('\n').Count(x => x.Contains("Dolby Vision RPU Data")) == 5, "Audio mux lost RPU");
        Console.WriteLine("Verified Dolby Vision 8.1 + decoded stereo AAC");
        encoder.AudioFile = null;
        encoder.AudioStart = 0;
        string rpu = Path.Combine(folder, "user.bin");
        File.WriteAllText(rpu, "invalid");
        output = Path.Combine(folder, "invalid-rpu.mp4");
        encoder.Export(exr, stamps, output, 48, captureFps: 48, hdr: true, dolbyRpu: rpu);
        Wait(encoder);
        Check(!encoder.Succeeded && !File.Exists(output) && File.ReadAllText(rpu) == "invalid", "Invalid RPU handling");
    }

    private static string RunTool(string file, string args)
    {
        var start = new ProcessStartInfo(file, args)
        { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true };
        using (var process = Process.Start(start))
        {
            string result = process.StandardOutput.ReadToEnd();
            process.WaitForExit();
            Check(process.ExitCode == 0, Path.GetFileName(file) + " failed");
            return result;
        }
    }

    private static string MakeFrame(int index)
    {
        string file = Path.Combine(folder, (Path.DirectorySeparatorChar == '/' ? "样片\\\" ' " : "样片 ' ") + index + ".jpg");
        using (var image = new Bitmap(320, 180, PixelFormat.Format24bppRgb))
        using (var g = Graphics.FromImage(image))
        {
            g.Clear(Color.MidnightBlue);
            for (int i = 0; i < 320; i += 20) g.DrawLine(Pens.DarkSlateBlue, i, 0, i, 180);
            for (int i = 0; i < 180; i += 20) g.DrawLine(Pens.DarkSlateBlue, 0, i, 320, i);
            g.FillEllipse(Brushes.Orange, 40 + index * 12, 44, 88, 88);
            g.FillRectangle(Brushes.White, 64 + index * 12, 76, 33, 10);
            image.Save(file, ImageFormat.Jpeg);
        }
        return file;
    }

    private static void Wait(ReplayExporter encoder)
    {
        var elapsed = Stopwatch.StartNew();
        float previous = 0;
        while (encoder.Busy)
        {
            if (elapsed.Elapsed.TotalSeconds > 180) throw new TimeoutException(encoder.Status);
            float progress = encoder.Progress;
            if (progress < previous || progress > 1) throw new InvalidOperationException("Nonmonotonic progress");
            previous = progress;
            Thread.Sleep(25);
        }
    }

    private static void Verify(ReplayExporter encoder, string output, int width, int height, int fps, int count)
    {
        Check(encoder.Succeeded, encoder.Error);
        Check(encoder.OutputFile == output && encoder.Progress == 1 && encoder.ProgressPercent == 100 &&
            File.Exists(output), "Output not published");
        var start = new ProcessStartInfo(ReplayExporter.FindTool(Path.GetDirectoryName(ffmpeg), "ffprobe"),
            "-v error -count_frames -show_entries stream=codec_type,codec_name,width,height,avg_frame_rate,r_frame_rate,nb_read_frames,duration " +
            "-of default=nw=1 \"" + output + "\"")
        { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true };
        using (var child = Process.Start(start))
        {
            string text = child.StandardOutput.ReadToEnd();
            child.WaitForExit();
            Console.WriteLine(Path.GetFileName(output) + " " + text.Trim().Replace("\r", "").Replace("\n", " "));
            Check(child.ExitCode == 0, "ffprobe failed");
            var values = text.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(x => x.Split('=')).ToDictionary(parts => parts[0], parts => parts[1]);
            Check(values["codec_name"] == "h264" && values["codec_type"] == "video", "Unexpected video/audio stream");
            Check(values["width"] == width.ToString() && values["height"] == height.ToString(), "Dimensions");
            Check(values["avg_frame_rate"] == fps + "/1" && values["r_frame_rate"] == fps + "/1", "Frame rate");
            Check(values["nb_read_frames"] == count.ToString(), "Frame count");
            Check(Math.Abs(double.Parse(values["duration"], CultureInfo.InvariantCulture) - (double)count / fps) < 1e-5,
                "Duration");
        }
    }

    private static void Check(bool condition, string message)
    {
        checks++;
        if (!condition) throw new InvalidOperationException(message);
    }

    // Measure the white rectangle after decoding. A frame-count-only check would also
    // pass an encoder that just repeated the five inputs or froze the final image.
    private static void VerifyMotion(string file, int countFrames = 24, double movement = 2.5)
    {
        var start = new ProcessStartInfo(ffmpeg, "-v error -i \"" + file +
            "\" -vf scale=320:180:flags=area -pix_fmt gray -f rawvideo pipe:1")
        { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true };
        using (var child = Process.Start(start))
        using (var reader = new BinaryReader(child.StandardOutput.BaseStream))
        {
            var centers = new int[countFrames];
            for (int i = 0; i < centers.Length; ++i)
            {
                byte[] gray = reader.ReadBytes(320 * 180);
                Check(gray.Length == 320 * 180, "Missing decoded frame");
                int x = 0, count = 0;
                for (int j = 75 * 320; j < 87 * 320; ++j)
                    if (gray[j] > 210) { x += j % 320; ++count; }
                Check(count > 100, "Moving subject lost");
                centers[i] = (int)Math.Round((double)x / count);
                Check(Math.Abs(centers[i] - Math.Min(128, 80 + i * movement)) < 5, "Motion timing error");
            }
            child.WaitForExit();
            Console.WriteLine("Decoded marker x " + string.Join(", ", centers));
            Check(centers.Distinct().Count() >= Math.Min(12, countFrames - 2), "Output only duplicates source frames");
        }
    }
}
