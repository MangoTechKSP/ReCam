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

    private static void Main()
    {
        CultureInfo.CurrentCulture = new CultureInfo("fr-FR");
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
