using System;
using System.IO;
using ReCam;

internal static class Program
{
    private static int total;
    private static void Check(bool passed, string message)
    {
        if (!passed) throw new InvalidOperationException(message);
        ++total;
    }

    private static void Main()
    {
        Check(ReplayRecorder.WorkerCount(0,4,1)==1 && ReplayRecorder.WorkerCount(0,4,8)==4 &&
            ReplayRecorder.WorkerCount(4,2,16)==2 && ReplayRecorder.WorkerCount(1,4,32)==1 &&
            ReplayRecorder.WorkerCount(4,4,3)==3,"CPU compressor capacity");
        foreach (int fps in new[] { 15, 24, 30, 60, 120 })
        {
            var clock = new CaptureClock(fps);
            double last = -1;
            int count = 0;
            for (int i = 0; i < 2400; ++i)
            {
                double time = 3600 + i / 240.0;
                if (!clock.Due(time, out double seconds)) continue;
                Check(seconds > last, "monotonic frame stamps");
                Check(!clock.Due(time, out _), "no duplicate capture at same time");
                last = seconds;
                count++;
            }
            Check(count == 10 * fps, "clock rate " + fps);
            Check(clock.Due(3612.345, out double gap) && gap > 12.3, "frame stutter gap");
            Check(!clock.Due(3612.345, out _), "no catch-up burst");
        }
        ReplayClip.Layout(3840, 2160, 0, out int w, out int h, out int slots);
        Check(w == 3840 && h == 2160 && slots == 2, "4K native bounded");
        ReplayClip.Layout(3840, 2160, 720, out w, out h, out slots);
        Check(w == 1280 && h == 720 && slots == 4, "light capture");
        ReplayClip.Layout(1279, 721, 0, out w, out h, out slots);
        Check(w == 1278 && h == 720, "even output for yuv420p");
        ReplayClip.Layout(7680, 4320, 0, out w, out h, out slots);
        Check(w * h <= 4096 * 2304 && slots == 2, "high resolution cap");

        string baseDir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "probe");
        CheckMigration(Path.Combine(baseDir,"KSP 安装 "+Guid.NewGuid().ToString("N")));
        string folder = Path.Combine(baseDir, "take-2");
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, ReplayClip.IndexName),
            "120\n2\t7.250\n0\t7.00\n1\t7.1\n3\tNaN\n4\t0.0junk\n-1\t8\nmalformed\n../file\t1\n");
        File.WriteAllBytes(Path.Combine(folder, ReplayClip.FrameName(1)), new byte[] { 1, 2, 3 });
        var clip = ReplayClip.Latest(baseDir);
        Check(clip.Paths.Length == 3, "ignore interrupted index rows");
        Check(clip.Fps == 120 && Math.Abs(clip.Duration - (.25 + 1.0 / 120)) < 1e-7, "tail duration");
        Check(clip.Seconds[0] == 0 && clip.Seconds[2] == .25, "normalize time base");
        Check(clip.FirstSecond == 7, "keep audio origin when the first frames are missing");
        Check(clip.At(-1) == 0 && clip.At(0) == 0, "seek lower bound");
        Check(clip.At(.15) == 1 && clip.At(.24) == 1, "hold across drops");
        Check(clip.At(.25) == 2 && clip.At(99) == 2, "seek upper bound");
        Check(clip.Read(1).Length == 3, "disk indexing");
        string offlineRoot = Path.Combine(baseDir, "offline");
        foreach (string extension in new[] { ".png", ".exr" })
        {
            string take = Path.Combine(offlineRoot, extension == ".png" ? "take-1" : "take-2");
            Directory.CreateDirectory(take);
            File.WriteAllText(Path.Combine(take, ReplayClip.IndexName),
                "240\n2\t0.008333333333333333\n0\t0\n1\t0.004166666666666667\n180000\t750\n1000000\t8000\n");
            foreach (int frame in new[] { 0, 1, 2, 180000 })
                File.WriteAllBytes(Path.Combine(take, ReplayClip.FrameName(frame, extension)), new byte[] { 1, 2, 3 });
            var offline = new ReplayClip(take);
            Check(offline.IsHdr == (extension == ".exr") && offline.IsPng == (extension == ".png"), "detect offline formats");
            Check(offline.Paths.Length == 4 && offline.Paths[0].EndsWith("0000000" + extension) &&
                offline.Paths[3].EndsWith("0180000" + extension), "offline limits and sorting");
            Check(offline.Fps == 240 && offline.Seconds[1] == 1d / 240 && offline.Seconds[2] == 2d / 240, "offline timescale");
        }
        Check(ReplayClip.Latest(offlineRoot).IsPng, "EXR excluded from LoadImage replay");
        var gamma = ReplayHalf.Table(false);
        var linear = ReplayHalf.Table(true);
        Check(gamma[0] == 0 && gamma[0x3800] == 0x32d9 && gamma[0x3c00] == 0x3c00 && gamma[0x4000] == 0x4498,
            "half-float 0, 0.5, 1, 2 gamma transfer");
        Check(gamma[0xbc00] == 0 && gamma[0x7c00] == 0x7bff && gamma[0x7fff] == 0, "invalid radiance handling");
        for (int i = 1; i < 0x7c00; ++i)
            Check(linear[i] == i && gamma[i] >= gamma[i - 1] && gamma[i] <= 0x7bff, "monotonic HDR transfer");
        Console.WriteLine("Replay checks passed: " + total);
    }

    private static void CheckMigration(string game)
    {
        var root=RecordingPaths.Root(game);
        var old=Path.Combine(game,"Screenshots","ReCam");
        var flights=RecordingPaths.Flights(game);
        Check(root==Path.Combine(game,"ReCam") && flights==Path.Combine(root,"Flights"),"root");
        var take=Path.Combine(old,"take-01");
        var live=Path.Combine(old,"take-02");
        var flight=Path.Combine(old,"Flights","flight-1");
        var same=Path.Combine(old,"take-03");
        var existing=Path.Combine(root,"take-03");
        var unrelated=Path.Combine(old,"take-something");
        foreach(var dir in new[]{take,flight,same,existing,unrelated,Path.Combine(live,".recam-current")})
            Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(take,"frames.tsv"),"120\n0\t0\n");
        File.WriteAllText(Path.Combine(take,"0000000.jpg"),"frame");
        File.WriteAllText(Path.Combine(live,"frames.tsv"),"active");
        File.WriteAllText(Path.Combine(flight,"flight.bin"),"trajectory");
        File.WriteAllText(Path.Combine(same,"frames.tsv"),"old");
        File.WriteAllText(Path.Combine(existing,"frames.tsv"),"keep");
        for(int i=0;i<2;i++) RecordingPaths.Import(game,msg=>throw new IOException(msg));
        Check(!Directory.Exists(take) && !Directory.Exists(flight),"move old takes and flights");
        Check(File.ReadAllText(Path.Combine(flights,"flight-1","flight.bin"))=="trajectory","flight intact");
        Check(File.ReadAllText(Path.Combine(root,"take-01","0000000.jpg"))=="frame","frame intact");
        Check(Directory.Exists(live) && Directory.Exists(unrelated) && !Directory.Exists(Path.Combine(root,"take-02")),
            "skip active exports and non-recordings");
        Check(File.ReadAllText(Path.Combine(same,"frames.tsv"))=="old" &&
            File.ReadAllText(Path.Combine(existing,"frames.tsv"))=="keep","never overwrite colliding names");
    }
}
