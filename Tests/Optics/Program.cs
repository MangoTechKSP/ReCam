using System;
using System.IO;
using System.Reflection;
using ReCam;

internal static class Program
{
    private static int assertions;

    private static void Check(bool result, string test)
    {
        if (!result) throw new Exception("FAILED " + test);
        assertions++;
    }

    private static bool Near(double a, double b, double tolerance = 0.0001) => Math.Abs(a - b) < tolerance;

    private static void Main(string[] args)
    {
        var settings = new CameraSettings();
        var pull = new FocusPull();
        foreach(int fps in new[]{24,60,120})
        {
            Check(pull.Step(10,.5f,0,false)==10,"first frame");
            float distance=10;
            for(int frame=0;frame<fps/2;frame++) distance=pull.Step(100,.5f,1f/fps,true);
            Check(Near(1.0/distance,.019,1e-6),"focus settling at "+fps);
            Check(Near(pull.Step(1,.5f,0,true),distance),"duplicate sample");
            Check(pull.Step(1,0,0,true)==1,"zero delay");
            Check(pull.Step(500,.5f,.01f,false)==500,"camera cut");
        }
        var timing=new CameraSettings { FocusTime=float.NaN,BrightTime=15,DarkTime=-1 };
        timing.Clamp();
        Check(timing.FocusTime==.2f && timing.BrightTime==5 && timing.DarkTime==0,"response bounds");
        timing.BrightTime=0;
        Check(!timing.LightResponse,"skip disabled scene meter");
        Check(settings.Noisy && !settings.AutoExposure && Near(settings.LinearGain,1),"physical defaults");
        for(int i=0;i<SensorFormat.Count;i++)
        {
            var lens=new CameraSettings { Sensor=i };
            float gray=lens.GrayNoise;
            float perElectron=lens.OutputPerElectron(lens.LinearGain);
            lens.Aperture=11.2f;
            Check(Near(lens.RelativeLight,.25) && Near(lens.LinearGain,.25) && lens.GrayNoise>gray*2,
                "smaller aperture reduces light and SNR "+i);
            lens.AutoExposure=true;
            Check(Near(lens.LinearGain,1) && Near(lens.OutputPerElectron(lens.LinearGain)/perElectron,4),
                "automatic compensation amplifies read and shot noise "+i);
            lens.AutoExposure=false;
            lens.ShutterSpeed=125;
            Check(Near(lens.RelativeLight,1) && Near(lens.GrayNoise,gray),"reciprocal shutter "+i);
            lens.Iso=800; lens.Exposure=-1;
            Check(Near(lens.LinearGain,4) && Near(lens.RelativeLight,1) && Near(lens.GrayNoise,gray),
                "ISO and EV cannot add photons "+i);
            lens.SensorNoise=false;
            Check(lens.GrayNoise==0 && Near(lens.LinearGain,4),"bypassing noise preserves exposure "+i);
        }
        var formatTest=new CameraSettings {FocalLength=200,FocusTrim=50,Integration=30,SensorNoise=true};
        double radius=formatTest.DefocusRadius(300,3840),airy=formatTest.AiryRadius(3840),shift=formatTest.FocusOffsetPixels(3840);
        for(int i=0;i<SensorFormat.Count;i++)
        {
            formatTest.Sensor=i;
            double crop=36d/formatTest.SensorWidth;
            Check(Near(formatTest.EquivalentFocalLength,200*crop,.001),"equivalent lens "+i);
            Check(Near(formatTest.DefocusRadius(300,3840),radius*crop),"CoC scales with format "+i);
            Check(Near(formatTest.AiryRadius(3840),airy*crop),"diffraction scales with format "+i);
            Check(Near(formatTest.FocusOffsetPixels(3840),shift*crop),"trim scales with format "+i);
            var borrowed=new CameraSettings();
            borrowed.CopySensor(formatTest);
            Check(borrowed.Sensor==i && borrowed.Noisy && Near(borrowed.DarkElectrons,formatTest.DarkElectrons),
                "passive and replay copy "+i);
        }
        formatTest.Sensor=1;
        formatTest.Cooling=true; formatTest.Temperature=-9;
        double warmer=formatTest.DarkElectrons;
        formatTest.Temperature=-15;
        Check(Near(formatTest.DarkElectrons,warmer*.5),"thermal current slope");
        formatTest.Integration=0;
        Check(Near(formatTest.DarkSeconds,.002f),"noise follows shutter");
        Check(Near(settings.VerticalFov(1.5f), 26.99147), "50 mm full-frame vertical FOV");
        Check(Near(CameraSettings.FocalFromVerticalFov(settings.VerticalFov(1.78f), 1.78f), 50),
            "CameraTools passive FOV round trip");
        Check(settings.SpikeCount == 6 && !settings.IsReflector, "default refractor");
        settings.Aperture = 2;
        Check(settings.SpikeCount == 0, "wide open");
        settings.Aperture = 8;
        Check(settings.SpikeCount == 8, "eight-point aperture");
        settings.FocalLength = 100;
        Check(!settings.IsReflector, "100 mm still refractive");
        settings.FocalLength = 100.1f;
        Check(settings.IsReflector && settings.SpikeCount == 4, "Newtonian spider");
        settings.Lens = 1;
        Check(!settings.IsReflector, "forced refraction");
        settings.Spikes = 0;
        Check(settings.SpikeCount == 0, "disable diffraction");
        settings.Lens = 2;
        settings.FocalLength = 28;
        settings.Spikes = 10;
        Check(settings.IsReflector && settings.SpikeCount == 10, "manual override");
        settings.Spikes = 7;
        settings.Turbulence = float.NaN;
        settings.FocalLength = float.NegativeInfinity;
        settings.Aperture = 0;
        settings.Clamp();
        Check(settings.Spikes == -1 && settings.Aperture == 1 && settings.Turbulence == 1 &&
              settings.FocalLength == 50, "sanitize invalid settings");
        settings.Aperture = 2.8f;
        settings.AutoExposure=true;
        Check(Near(settings.LinearGain, 1), "compensated aperture");
        settings.AutoExposure = false;
        Check(Near(settings.LinearGain, 4), "inverse-square exposure");
        settings.Exposure = -1;
        Check(Near(settings.LinearGain, 2),"one stop");
        Check(Near(settings.DefocusRadius(2.05f, 1920), 11.90476), "thin-lens CoC radius");
        var sensor=new CameraSettings { AutoExposure=false, Aperture=5.6f, ShutterSpeed=1000, Iso=200 };
        Check(Near(sensor.LinearGain,1),"shutter and ISO compensation");
        sensor.ShutterSpeed=500;
        Check(Near(sensor.LinearGain,2),"manual ISO");
        sensor.AutoExposure=true;
        sensor.ShutterSpeed=8000;
        Check(Near(sensor.LinearGain,2),"automatic compensation retains ISO");
        foreach(bool compensated in new[]{false,true})
        {
            sensor.AutoExposure=compensated;
            sensor.ShutterSpeed=500;
            for(int iso=25;iso<=12800;iso*=2)
            {
                sensor.Iso=iso;
                Check(Near(sensor.LinearGain,iso/100.0),"ISO stop "+iso);
            }
        }
        sensor.FocusTrim=63;
        Check(Near(sensor.FocusOffsetPixels(3840),.6),"micrometre offset projects to pixels");
        sensor.FocusTrim=-63;
        Check(Near(sensor.FocusOffsetPixels(3840),-.6),"signed focus offset");
        Check(Near(sensor.AiryRadius(3840),.40081,.001),"green diffraction radius");
        Check(Seeing.FrozenFraction(2,800,3840,6,8000)>Seeing.FrozenFraction(2,800,3840,6,15),"short shutter freezes seeing");
        sensor.FocusTrim=float.NaN; sensor.ShutterSpeed=float.PositiveInfinity;
        sensor.Iso=-60; sensor.Crosswind=95; sensor.Clamp();
        Check(sensor.FocusTrim==0 && sensor.ShutterSpeed==500 && sensor.Iso==25 && sensor.Crosswind==40,"sensor limits");
        double path = Seeing.Path(1000, 0, 0, 1000);
        Check(Near(path, 1000), "sea-level horizontal");
        Check(Near(Seeing.Path(100000, 0, 100000, 1000), 1000), "ground-to-space limiting layer");
        Check(Near(Seeing.Path(100000, 100000, 0, 1000), 1000), "reciprocal path");
        Check(Seeing.Path(1000, 30000, 30000, 1000) < 0.000001, "thin air");
        Check(Seeing.FwhmPixels(path, 0, 1000, 1920) == 0, "vacuum");
        float width = Seeing.FwhmPixels(path, 1, 1000, 1920);
        Check(Near(width, 1.92482), "daytime seeing");
        Check(Near(width, 2 * Seeing.FwhmPixels(path, 1, 500, 1920)), "magnification");

        if (args.Length > 0)
        {
            string managed = Path.Combine(args[0], "KSP_x64_Data", "Managed");
            string reAtmo = args.Length > 1 ? args[1] : Path.Combine(args[0], "GameData", "ReAtmo", "Plugins", "ReAtmo.dll");
            AppDomain.CurrentDomain.AssemblyResolve += (sender, evt) =>
            {
                string pathName = Path.Combine(managed, new AssemblyName(evt.Name).Name + ".dll");
                return File.Exists(pathName) ? Assembly.LoadFrom(pathName) : null;
            };
            if(File.Exists(reAtmo) || args.Length>1) TestReAtmo(Assembly.Load(File.ReadAllBytes(reAtmo)));
            else Console.WriteLine("SKIP optional ReAtmo flare integration (DLL not installed)");
        }
        Console.WriteLine("PASS optics, " + assertions + " assertions.");
    }

    private static void TestReAtmo(Assembly assembly)
    {
        Type type = assembly.GetType("ReAtmo.RenderCore.SunFlareStyle", true);
        object style = Activator.CreateInstance(type);
        var settings = new CameraSettings();
        float Read(string key) => (float)type.GetField(key).GetValue(style);
        int Count() => (int)type.GetField("Spikes").GetValue(style);
        type.GetField("Spikes").SetValue(style, 14);
        type.GetField("Ghosts").SetValue(style, 0.42f);
        using (var lease = new StyleLease(style))
        {
            lease.Apply(settings);
            Check(Count() == 6 && Near(Read("Ghosts"), 0.42f), "ReAtmo refractor");
            settings.FocalLength = 600;
            lease.Apply(settings);
            Check(Count() == 4 && Read("Ghosts") == 0 && Read("Streak") == 0 && Read("Halo") == 0,
                "ReAtmo mirror");
            settings.FocalLength = 50;
            settings.Aperture = 11;
            settings.FlareStrength = 2;
            lease.Apply(settings);
            lease.Apply(settings);
            Check(Count() == 8 && Near(Read("Ghosts"), 0.84f), "no cumulative gain");
            type.GetField("Glow").SetValue(style, 0.123f);
        }
        Check(Near(Read("Glow"), 0.123f), "preserve subsequent external edit");
        Check(Count() == 14 && Near(Read("Ghosts"), 0.42f), "restore original style");
        type.GetField("Rays").SetValue(style, .1f);
        type.GetField("SpikeIntensity").SetValue(style, .11f);
        using (var lamp = new StyleLease(style, vesselLight: true))
        {
            foreach (int spikes in new[]{4, 6, 8, 12})
            {
                settings.Spikes = spikes;
                lamp.Apply(settings);
                Check(Count()==0 && Read("Rays")==0 && Read("SpikeIntensity")==0, "no vessel lamp starburst");
                Check(Near(Read("Glow"), .123f) && Near(Read("Ghosts"), .42f), "preserve native lamp light");
            }
        }
        Check(Count()==14 && Near(Read("Rays"), .1f) && Near(Read("SpikeIntensity"), .11f), "restore vessel lamp");
        using (var link = new ReAtmoLink())
        {
            Check(link.AllowFallback, "ReAtmo API binding");
            link.Update(settings, 0);
            Check(!link.Linked && link.AllowFallback, "ReAtmo inactive scene");
        }
        Console.WriteLine("Inspected runtime style from " + assembly.FullName);
    }
}
