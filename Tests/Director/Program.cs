using System;
using System.Globalization;
using System.Text;
using ReCam;

internal static class Program
{
    private static int count;

    private static void Check(bool ok, string title)
    {
        if (!ok) throw new InvalidOperationException("Director " + title);
        count++;
    }

    private static ShotPath Parse(string raw)
    {
        string error = ShotPath.Parse(raw, out ShotPath path);
        Check(error == null && path != null, "parse " + error);
        return path;
    }

    private static bool Close(double a, double b) => Math.Abs(a - b) < .00001;

    private static void CheckPrograms()
    {
        ShotPath Compile(string script)
        {
            bool ok = ShotProgram.TryCompile(script, out string csv, out double length, out int line, out string error);
            Check(ok && error == null && line == 0, "compile line " + line + " " + error);
            var path = Parse(csv);
            Check(path.Duration == length, "duration matches CSV");
            return path;
        }
        void Reject(string script, int expected)
        {
            bool ok = ShotProgram.TryCompile(script, out string csv, out double length, out int line, out string error);
            Check(!ok && csv == null && length == 0 && line == expected && !string.IsNullOrWhiteSpace(error),
                "expected an error at line " + expected + ", got " + line + " " + error);
        }
        var sample = Compile(ShotProgram.Example);
        Check(sample.Count == 8 && sample.Duration == 60, "one minute example");
        Check(sample[1].Time == 3 && sample[2].Yaw == 100 && sample[3].Pitch == 20 &&
            sample[4].Distance == 80 && sample[5].Focal == 80 && sample[6].Yaw == 180, "relative changes and absolute move");
        var held = sample.Sample(58);
        Check(Close(held.Yaw, 180) && Close(held.Pitch, 10) && Close(held.Distance, 160)
            && Close(held.Focal, 60), "hold stays stationary");
        const string bilingual = "# shot\r\n 起點，0，12，125，50\r\n等候 3\n環繞 20 ＋100  // orbit\n" +
            "俯仰　6　8\r推拉 8 −45\r變焦 6 30\n移动 14, 180, 10,160,60\nHOLD 3";
        Check(ShotProgram.TryParse(bilingual, out var blocks, out _, out _) &&
            ShotProgram.Format(blocks) == ShotProgram.Example, "canonical bilingual commands");
        Check(Compile(ShotProgram.Format(blocks)).ToString() == sample.ToString(), "program round trip");
        Check(Compile(ShotProgram.Format(ShotProgram.FromPath(sample))).ToString() == sample.ToString(), "keyframe import");
        var copy = blocks[2].Copy();
        copy.Yaw = 5;
        Check(blocks[2].Yaw == 100, "duplicated blocks are independent");
        var old = blocks[4];
        blocks.RemoveAt(4);
        blocks.Insert(1, old);
        Check(ShotProgram.TryCompile(blocks, out string reordered, out _, out _, out _) &&
            Parse(reordered)[1].Distance == 80, "reordered blocks recompile");
        blocks[1].Distance = double.NaN;
        Check(!ShotProgram.TryCompile(blocks, out _, out _, out int errorLine, out _) && errorLine == 2,
            "bad block values");
        blocks[1] = null;
        Check(!ShotProgram.TryCompile(blocks, out _, out _, out _, out _), "null block");
        blocks[1] = new ShotBlock((ShotOp)999);
        Check(!ShotProgram.TryCompile(blocks, out _, out _, out _, out _), "unknown block");

        const string first = "start 0 12 125 50\n";
        var limits = Compile("start -3600 -89 2 8\nmove 300 3600 89 60000 2000");
        Check(limits.Duration == 300 && limits[1].Yaw == 3600, "upper limits");
        Check(Compile(first + "pitch 0．25 -1.5\nzoom .25 -42").Duration == .5, "fractional durations");
        var tenths = new StringBuilder(first);
        for (int i = 0; i < 10; i++) tenths.Append("等待 .05\n");
        Check(Compile(tenths.ToString()).Duration == .5, "fractional lower duration boundary");
        Check(Compile(first + "组合运动 5 0 0 10 35")[1].Focal == 35, "combined block alias");
        var thirtyTwo = new StringBuilder(first);
        for (int i = 1; i < 32; i++) thirtyTwo.Append("hold 1\n");
        Check(Compile(thirtyTwo.ToString()).Count == 32, "32 blocks including start");
        Reject(thirtyTwo + "hold 1", 33);
        Reject(null, 1);
        Reject("    ", 1);
        Reject(new string('a', 8193), 1);
        Reject("orbit 5 90\nhold 10", 1);
        Reject(first, 1);
        Reject(first + "\n// pause\nstart 0 12 125 50", 4);
        Reject(first + "# skip\n\norbit 5 3600\n\n orbit 1 1", 6);
        Reject(first + "dolly 1 -120\ndolly 2 -4", 3);
        foreach (string bad in new[] {
            "hold 0", "hold -.5", "hold .499", "hold 301", "hold 1 2", "hold 1e-310",
            "zoom 5 -43", "zoom 5 1951", "pitch 1 -102", "pitch 1 78", "orbit 1 -3601",
            "dolly 8 60000", "move 5 2 2 10", "orbit", "move 1 2,,3 4 5",
            "zoom 3 NaN", "orbit 9 Infinity", "hold 1e999", "hold 1\0", "eval()", "hold 2; doSomething()",
            "hold 1+1", "System.IO.File.Delete(\"file\")" })
            Reject(first + bad, 2);
    }

    private static void Main()
    {
        CultureInfo.CurrentCulture = new CultureInfo("fr-FR");
        CheckPrograms();
        var path = Parse("```csv\ntime,yaw,pitch,distance,focal\n0,0,12.5,30,50\n6,720,30,120,200\n```");
        Check(path.Count == 2 && path.Duration == 6, "fenced CSV");
        Check(path.Sample(-1).Pitch == 12.5 && path.Sample(7).Yaw == 720, "clamp");
        var mid = path.Sample(3);
        Check(Close(mid.Yaw, 360) && Close(mid.Pitch, 21.25), "unwrapped rotation");
        Check(Close(mid.Distance, 60) && Close(mid.Focal, 100), "log space");
        Check(Parse(path.ToString()).ToString() == path.ToString(), "locale-independent round trip");
        Check(Parse("0，0，0，10，50;1，0，0，10，50").Count == 2, "Chinese punctuation");
        const string head = "0,0,0,10,50\n";
        string[] invalid =
        {
            null, "", head, "1,1,1,10,50\n2,2,2,20,100", head + "0,0,0,10,50", head + "0.4,0,0,10,50",
            head + "301,0,0,10,50", head + "10,0,0,10,50\n5,1,1,10,50", head + "1,3601,0,10,50",
            head + "1,0,-90,10,50", head + "1,0,0,0,50", head + "1,0,0,60001,50", head + "1,0,0,1e2,7",
            head + "1,0,0,10,2001", head + "1,0,0,10,NaN", head + "1,0,0,10,Infinity", head + "1,2,3,4",
            head + "1,2,3,4,5,6", head + "1,2,3,4,doSomething()", new string('x', 8200)
        };
        foreach (var input in invalid)
            Check(ShotPath.Parse(input, out var bad) != null && bad == null, "reject " + input?.Length);
        var rows = new StringBuilder();
        for (int i = 0; i < 32; i++) rows.Append(i).Append(",0,0,8,50\n");
        Check(Parse(rows.ToString()).Count == 32, "max keys");
        Check(ShotPath.Parse(rows + "32,0,0,8,50", out _) != null, "reject excess keys");
        var uneven = Parse("0,0,0,12,50\n3.7,275,87,400,800\n4,530,-84,60,12\n20,-180,10,120,110");
        foreach (double length in new[] { .5, 6.25, 20, 300 })
        {
            Check(uneven.Retime(length, out var resized) == null && resized.Duration == length &&
                resized.Count == uneven.Count && uneven.Duration == 20, "retime endpoints");
            var saved = Parse(resized.ToString());
            for (int i = 0; i <= 100; i++)
            {
                var a = uneven.Sample(i * .2);
                var b = saved.Sample(i * length / 100);
                Check(Close(a.Yaw, b.Yaw) && Close(a.Pitch, b.Pitch) && Close(a.Distance, b.Distance)
                    && Close(a.Focal, b.Focal), "retime preserves motion and zoom");
            }
        }
        foreach (double length in new[] { 0, .499, 300.1, double.NaN, double.PositiveInfinity })
            Check(uneven.Retime(length, out var invalidPath) != null && invalidPath == null, "invalid duration");
        Check(Close(uneven.Sample(3.7).Distance, 400) && Close(uneven.Sample(4).Focal, 12), "through keys");
        double dl = (uneven.Sample(3.7).Yaw - uneven.Sample(3.699999).Yaw) / .000001;
        double dr = (uneven.Sample(3.700001).Yaw - uneven.Sample(3.7).Yaw) / .000001;
        Check(Math.Abs(dl - dr) < .02, "C1 tangent");
        bool bounded = true;
        for (int i = 0; i <= 10000; i++)
        {
            var k = uneven.Sample(.002 * i);
            bounded &= k.Pitch >= -84.0001 && k.Pitch <= 87.0001 && k.Distance <= 400.001 &&
                k.Distance >= 11.999 && k.Focal >= 11.999 && k.Focal <= 800.001;
        }
        Check(bounded, "no overshoot");
        foreach (Move move in Enum.GetValues(typeof(Move)))
        {
            var template = Parse(ShotTemplates.Build(move, 12, -720, 7, 125, 50, 24));
            Check(template.Duration == 12, "duration " + move);
            Check(Parse(ShotTemplates.Build(move, .5, 3600, -89, 60000, 2000, 1000)).Duration == .5,
                "limit " + move);
            if (move != Move.DollyZoom) continue;
            bool constant = true;
            for (int i = 0; i <= 120; i++)
            {
                var k = template.Sample(i * .1);
                constant &= Close(k.Distance / k.Focal, 2.5);
            }
            Check(constant, "constant target size");
        }
        Console.WriteLine("PASS director, " + count + " assertions.");
    }
}
