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

            output = Path.Combine(folder, "still.mp4");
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
            Thread.Sleep(250);
            Check(encoder.Busy, "Cancellation test not running");
            encoder.Cancel();
            Wait(encoder);
            Check(encoder.Status.Contains("取消") && !encoder.Succeeded && !File.Exists(output), "Cancel");
        }
        using (var noTool = new ReplayExporter(Path.Combine(folder, "missing.exe")))
        {
            noTool.Export(jpg, stamps, Path.Combine(folder, "no-tool.mp4"), 30);
            Wait(noTool);
            Check(!noTool.Succeeded && noTool.Error.Contains("FFmpeg"), "FFmpeg missing");
        }
        Check(!Directory.EnumerateFiles(folder, ".recam-*").Any(), "Temporary artifacts");
        Check(jpg.All(File.Exists), "Lost source files");
        Console.WriteLine("PASS " + checks + " movie checks");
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
        string probe = Path.Combine(dir, "ffprobe.exe");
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
        if (!File.Exists(Path.Combine(dir, "dovi_tool.exe")) ||
            (!File.Exists(Path.Combine(dir, "MP4Box.exe")) && !(Environment.GetEnvironmentVariable("PATH") ?? "")
                .Split(Path.PathSeparator).Any(d => File.Exists(Path.Combine(d.Trim().Trim('"'), "MP4Box.exe")))))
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
        string file = Path.Combine(folder, "样片 ' " + index + ".jpg");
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
        Check(encoder.OutputFile == output && encoder.Progress == 1 && File.Exists(output), "Output not published");
        var start = new ProcessStartInfo(Path.Combine(Path.GetDirectoryName(ffmpeg), "ffprobe.exe"),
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
    private static void VerifyMotion(string file)
    {
        var start = new ProcessStartInfo(ffmpeg, "-v error -i \"" + file +
            "\" -vf scale=320:180:flags=area -pix_fmt gray -f rawvideo pipe:1")
        { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true };
        using (var child = Process.Start(start))
        using (var reader = new BinaryReader(child.StandardOutput.BaseStream))
        {
            var centers = new int[24];
            for (int i = 0; i < centers.Length; ++i)
            {
                byte[] gray = reader.ReadBytes(320 * 180);
                Check(gray.Length == 320 * 180, "Missing decoded frame");
                int x = 0, count = 0;
                for (int j = 75 * 320; j < 87 * 320; ++j)
                    if (gray[j] > 210) { x += j % 320; ++count; }
                Check(count > 100, "Moving subject lost");
                centers[i] = (int)Math.Round((double)x / count);
                Check(Math.Abs(centers[i] - Math.Min(128, 80 + i * 2.5)) < 5, "Motion timing error");
            }
            child.WaitForExit();
            Console.WriteLine("Decoded marker x " + string.Join(", ", centers));
            Check(centers.Distinct().Count() >= 12, "Output only duplicates source frames");
        }
    }
}
