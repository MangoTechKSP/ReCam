using System;
using System.IO;
using System.Text;
using ReCam;
using Point=ReCam.FlightData.Point;
using Attitude=ReCam.FlightData.Attitude;

internal static class Program
{
    static void Check(bool ok,string what)
    {
        if(!ok) throw new Exception(what);
    }

    static FlightData Read(byte[] bytes, int size)
    {
        using(var reader=new BinaryReader(new MemoryStream(bytes,0,size))) return FlightData.Read(reader);
    }

    static void Main()
    {
        var q=new Attitude(0,0,0,1);
        var d=new FlightData {Body="Kerbin",Ship="重型运载器"};
        var layout=new FlightData.Layout {Engines=1, Radius=15};
        layout.Meshes.Add(new FlightData.Mesh { Part="pod", Index=3,Layer=0,Rotation=q,Scale=new Point(1,1,1) });
        layout.Nozzles.Add(new FlightData.Nozzle { Engine=0, Position=new Point(0,0,-15),Rotation=q,Size=1 });
        byte[] bytes;
        int firstSampleSize=0;
        using(var memory=new MemoryStream())
        using(var writer=new BinaryWriter(memory,Encoding.UTF8,true))
        {
            d.Begin(writer);
            d.AddLayout(layout,writer);
            for(int i=0;i<1000;i++)
            {
                if(i==800)
                {
                    var next=new FlightData.Layout { Radius=6 };
                    next.Meshes.Add(layout.Meshes[0]);
                    d.AddLayout(next,writer);
                }
                d.Append(new FlightData.Frame {Time=i*.02,Rotation=q,Position=new Point(100000000+i*.01,Math.Min(i,100),0),
                    Speed=100,Altitude=i*2}, i<800 ? new byte[]{(byte)(i%256)} : new byte[0], writer);
                if(i==0) firstSampleSize=(int)memory.Length;
            }
            writer.Write((byte)0);
            writer.Flush();
            bytes=memory.ToArray();
        }
        var read=Read(bytes,bytes.Length);
        Check(!read.Recovered && read.Ship==d.Ship && read.Body==d.Body && read.Frames.Count==1000,"header");
        Check(read.Stages.Count==2 && read.Stages[0].Meshes[0].Part=="pod" && read.Stages[0].Nozzles[0].Position.Z==-15,"layout");
        Check(read.Throttles.Count==800 && read.Throttles[799]==799%256,"per-engine thrust");
        var pos=read.Evaluate(1.01,out var a,out var b,out var u);
        Check(Math.Abs(u-.5)<1e-8 && Math.Abs(pos.X-100000000.505)<1e-7 && b.Time>a.Time,"sub-frame precision");
        double previous=0;
        for(int tick=0;tick<2400;tick++)
        {
            var sample=read.Evaluate(tick/120.0,out a,out b,out u);
            Check(sample.Y>=previous && sample.Y<=100 && (tick<240 || sample.Y==100),"120 fps without overshoot");
            previous=sample.Y;
        }
        Check(read.Evaluate(1.99,out a,out b,out u).Y>99.5,"braking curve");
        read.Evaluate(15.99999,out a,out b,out u);
        Check(u==0 && a.Stage==0 && b.Stage==1,"no cross-stage blend");
        read.Evaluate(16,out a,out b,out u);
        Check(a.Stage==1,"stage boundary");
        read.Evaluate(-1,out a,out b,out u);
        Check(a.Time==0 && u==0,"start clamp");
        read.Evaluate(100,out a,out b,out u);
        Check(a.Time==read.Duration && b.Time==a.Time && u==0,"end clamp");
        var recovered=Read(bytes,bytes.Length-13);
        Check(recovered.Recovered && recovered.Frames.Count==999,"truncated tail");
        try { Read(bytes,firstSampleSize); throw new Exception("single frame accepted"); }
        catch(InvalidDataException) { }
        try { read.Evaluate(double.NaN,out a,out b,out u); throw new Exception("NaN accepted"); }
        catch(InvalidDataException) { }
        try { new FlightData().Evaluate(0,out a,out b,out u); throw new Exception("empty track accepted"); }
        catch(InvalidDataException) { }
        string file=Path.GetTempFileName();
        try
        {
            read.ExportCsv(file);
            var lines=File.ReadAllLines(file);
            Check(lines.Length==1001 && lines[801].StartsWith("16,1,") && lines[256].EndsWith(",100"),"CSV");
        }
        finally {File.Delete(file);}
        bytes[0]^=1;
        try { Read(bytes,bytes.Length); throw new Exception("invalid format accepted"); }
        catch(InvalidDataException) { }
        Console.WriteLine("Flight replay passed: 1,000 ticks, 2,400 playback samples at 120 fps, 2 stages, engine, timing, precision, CSV, interrupted writes.");
    }
}
