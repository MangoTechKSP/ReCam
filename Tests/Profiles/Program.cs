using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;
using ReCam;
using UnityEngine;

internal static partial class Program
{
    private static void Main(string[] args)
    {
        var root = args.Length > 0 ? args[0] : @"E:\SteamLibrary\steamapps\common\Kerbal Space Program";
        AppDomain.CurrentDomain.AssemblyResolve += (sender, e) =>
        {
            var path = Path.Combine(root, "KSP_x64_Data", "Managed", new AssemblyName(e.Name).Name + ".dll");
            return File.Exists(path) ? Assembly.LoadFrom(path) : null;
        };
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");
        try { Run(args.Length > 0 ? args : new[] { root }); }
        catch (Exception e)
        {
            while(e!=null)
            {
                Console.Error.WriteLine(e.GetType().FullName+" "+e.Message);
                foreach(var line in new System.Diagnostics.StackTrace(e).GetFrames()??Array.Empty<System.Diagnostics.StackFrame>())
                    Console.Error.WriteLine(line.GetMethod().Name);
                e=e.InnerException;
            }
            Environment.ExitCode=1;
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void Run(string[] roots)
    {
        TestCatalog();
        TestEdges();
        Settings();
        string fixture = Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,
            "..", "..", "..", "..", "..", "GameData", "ReCam", "Profiles", "ReCam.cfg"));
        string tsvPath = Environment.GetEnvironmentVariable("RECAM_PROFILE_FIXTURES");
        var tsv = string.IsNullOrWhiteSpace(tsvPath) ? null : new StringBuilder();
        TestDatabase(fixture, ConfigNode.Parse(File.ReadAllText(fixture)), tsv, "source");
        TestContract(tsv);
        foreach (var root in roots)
        {
            string path = Path.Combine(root, "GameData", "ModuleManager.ConfigCache");
            var paths=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (File.Exists(path))
            {
                var data = ReadCache(path, paths);
                if (data.HasNode("TUFX_PROFILE") || data.HasNode("RECAM_PROFILE"))
                    TestDatabase(path, data, tsv, "cache");
                else Console.WriteLine("No optional TUFX or ReCam profiles in " + path);
            }
            else Console.WriteLine("Skipped missing optional ModuleManager cache " + path);
            TestInstalledFiles(root,paths,tsv);
        }
        if (tsv != null)
        {
            if (tsv.Length == 0) throw new InvalidOperationException("No profile fixtures to export.");
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(tsvPath)));
            File.WriteAllText(tsvPath, tsv.ToString(), new UTF8Encoding(false));
            Console.WriteLine("Wrote editor fixtures to " + tsvPath);
        }
        Console.WriteLine("PASS: " + assertions + " profile checks");
    }

    private static int assertions;
    private static void Check(bool ok, string description)
    {
        ++assertions;
        if (!ok) throw new InvalidOperationException(description);
    }

    private static void Settings()
    {
        List<CamProfile> Entries() => new List<CamProfile> {new CamProfile {Name="A"}, new CamProfile {Name="B"}};
        var old=ConfigNode.Parse(@"RECAM_STATE
{
    camera = True
    filter = True
    mm = 300
    ev = -0.75
    wind = 1.5
    droplets = False
    evaporate = 24
    language = 4
    glints = True
    threshold = 1.2
    glintGain = 2
    flare = 1.25
    spikes = 4
    SCENES
    {
        FlightSceneProfile = B
    }
    EDIT
    {
        name = B
        EFFECT
        {
            name = ColorGrading
            Saturation = 19
        }
    }
}").GetNode("RECAM_STATE");
        Check(new Library(false,Entries(),null).Language==2,"English on a fresh install");
        var a=new Library(true,Entries(),old);
        Check(a.DroneSpeed==10 && a.DroneFollow,"Drone defaults on upgrade");
        Check(a.Lens.FocusTime==.2f && a.Lens.BrightTime==.35f && a.Lens.DarkTime==.9f,"Response defaults on upgrade");
        a.Lens.FocusTime=.12f;
        a.Lens.BrightTime=0;
        a.Lens.DarkTime=2.7f;
        a.DroneSpeed=42.5f;
        Check(a.Lens.Reflections && a.Lens.FlareThreshold==1.65f && a.Lens.StreakLength==1,
            "HDR lens defaults on upgrade");
        a.Lens.Streaks=.4f; a.Lens.Halos=.7f; a.Lens.Ghosts=0;
        a.Lens.StreakLength=1.35f; a.Lens.FlareThreshold=4.5f;
        a.DroneFollow=false;
        a.Switch("FlightSceneProfile");
        Check(a.TopBar && a.TopItems==31 && a.TopHintHeight==96 && a.TopDuration==.36f && a.TopScale==1,"New toolbar defaults");
        Check(a.RecordSound && a.CpuWorkers==0,"Legacy settings default to game sound and automatic CPU compression");
        Check(!a.HighQualityScreenshots && !new Library(false,Entries(),null).HighQualityScreenshots,
            "Stock screenshots unchanged on upgrade or first run");
        Check(a.TopLineY==216,"Legacy settings move below the stock HUD");
        Check(a.Camera && a.Filter && a.Lens.FocalLength==300 && a.Lens.Exposure==-.75f,"Existing lens");
        Check(a.Lens.Sensor==0 && !a.Lens.SensorNoise && a.Lens.NoiseStrength==1f &&
              !a.Lens.Cooling && a.Lens.Temperature==-15f && a.Lens.Integration==0f &&
              a.Lens.ChromaNoise==.3f,"Older settings default to full frame without noise or cooling");
        Check(a.Lens.Iso==100f && a.Lens.FocusDistance==0f && a.Lens.FocusTrim==0f &&
              a.Lens.ShutterSpeed==500f && a.Lens.Diffraction,"Legacy exposure and focus defaults");
        var from021=ConfigNode.Parse(@"RECAM_STATE
{
    iso = 640
    focus = 2450.75
    focusTrim = -18.25
    shutterSpeed = 1250
    crosswind = -7.5
    diffraction = False
    dof = True
}").GetNode("RECAM_STATE");
        var sensorEdit=new Library(true,Entries(),from021);
        var lens=sensorEdit.Lens;
        Check(lens.Iso==640f && lens.FocusDistance==2450.75f && lens.FocusTrim==-18.25f &&
              lens.ShutterSpeed==1250f && lens.Crosswind==-7.5f && !lens.Diffraction &&
              lens.DepthOfField && lens.Sensor==0 && !lens.SensorNoise,"0.2.1 camera migration");
        lens.Sensor=7; lens.SensorNoise=true; lens.NoiseStrength=1.625f;
        lens.Cooling=true; lens.Temperature=-31.5f; lens.Integration=90.25f; lens.ChromaNoise=.625f;
        var sensorNode=ConfigNode.Parse(sensorEdit.Snapshot().GetNode("RECAM_STATE").ToString()).GetNode("RECAM_STATE");
        foreach(string key in new[]{"sensor","sensorNoise","noiseStrength","cooling","temperature","integration","chromaNoise"})
            Check(sensorNode.GetValues(key).Length==1,"One persisted camera setting for "+key);
        var restored=new Library(true,Entries(),sensorNode).Lens;
        Check(restored.Sensor==7 && restored.SensorNoise && restored.NoiseStrength==1.625f &&
              restored.Cooling && restored.Temperature==-31.5f && restored.Integration==90.25f &&
              restored.ChromaNoise==.625f,"Sensor controls round trip under a decimal-comma culture");
        Check(restored.Iso==640f && restored.FocusDistance==2450.75f && restored.FocusTrim==-18.25f &&
              restored.ShutterSpeed==1250f && restored.Crosswind==-7.5f && !restored.Diffraction &&
              restored.DepthOfField,"Sensor selection preserves exposure and focus");
        sensorNode.SetValue("sensor","-1"); sensorNode.SetValue("temperature","-75");
        sensorNode.SetValue("noiseStrength","6"); sensorNode.SetValue("integration","1000");
        sensorNode.SetValue("chromaNoise","-2"); sensorNode.SetValue("iso","50000");
        sensorNode.SetValue("focus","-5"); sensorNode.SetValue("focusTrim","500");
        var bounded=new Library(true,Entries(),sensorNode).Lens;
        Check(bounded.Sensor==0 && bounded.NoiseStrength==3f && bounded.Temperature==-40f &&
              bounded.Integration==300f && bounded.ChromaNoise==0f,"Clamp invalid sensor controls");
        Check(bounded.Iso==12800f && bounded.FocusDistance==0f && bounded.FocusTrim==300f,
              "Clamp ISO, focus distance and trim");
        sensorNode.SetValue("sensor","97"); sensorNode.SetValue("temperature","90");
        sensorNode.SetValue("noiseStrength","-1"); sensorNode.SetValue("integration","-80");
        sensorNode.SetValue("chromaNoise","2");
        var opposite=new Library(true,Entries(),sensorNode).Lens;
        Check(opposite.Sensor>=0 && opposite.Sensor<=7 && opposite.NoiseStrength==0f &&
              opposite.Temperature==15f && opposite.Integration==0f && opposite.ChromaNoise==1f,
              "Opposite sensor bounds");
        foreach(string key in new[]{"sensor","sensorNoise","noiseStrength","cooling","temperature",
            "integration","chromaNoise","focusTrim","focus","iso"}) sensorNode.SetValue(key,"NaN");
        var repaired=new Library(true,Entries(),sensorNode).Lens;
        Check(repaired.Sensor==0 && !repaired.SensorNoise && repaired.NoiseStrength==1f &&
              !repaired.Cooling && repaired.Temperature==-15f && repaired.Integration==0f &&
              repaired.ChromaNoise==.3f && repaired.FocusDistance==0f && repaired.FocusTrim==0f &&
              repaired.Iso==100f,"Non-finite or malformed camera controls restore defaults");
        Console.WriteLine("PASS: 0.2.1 ISO and focus migration, 0.2.2 sensor settings and validation");
        a.Compare=true;
        Check(!a.Applying && a.Filter && a.Camera, "Temporary compare bypasses filter, preserves lens");
        Check(a.Language==4 && !a.Droplets && a.Evaporate==24 && a.Wind==1.5f,"Existing options");
        Check(a.Profile.Name=="B" && a.Profile.Get("ColorGrading").Float("Saturation")==19,"Old scenes and edits");
        old.AddValue("topDwell","0.18");
        old.AddValue("topBar","False");
        old.AddValue("topItems","9");
        old.AddValue("topDuration","0.53");
        old.AddValue("topScale","1.15");
        var migrated=new Library(true,Entries(),old);
        migrated.Switch("FlightSceneProfile");
        Check(migrated.TopHintHeight==96 && !migrated.Snapshot().GetNode("RECAM_STATE").HasValue("topDwell"),"Ignore retired 0.1.1 dwell");
        Check(!migrated.TopBar && migrated.TopItems==9 && migrated.TopDuration==.53f && migrated.TopScale==1.15f,"Keep 0.1.1 toolbar choices");
        Check(migrated.Profile.Name=="B" && migrated.Profile.Get("ColorGrading").Float("Saturation")==19 && migrated.Lens.FocalLength==300,"Keep 0.1.1 scene and lens settings");
        old.RemoveValue("topDwell");
        old.AddValue("topHintHeight","125.5");
        var from012=new Library(true,Entries(),old);
        Check(from012.TopGlass && from012.GlassStrength==.8f && from012.TopBounce==.32f,"0.1.2 receives glass and bounce defaults");
        Check(!from012.TopBar && from012.TopHintHeight==125.5f && from012.TopItems==9 && from012.TopScale==1.15f && from012.TopDuration==.53f,"Keep 0.1.2 toolbar choices");
        a.TopItems=9; a.TopBar=false; a.TopHintHeight=125.5f; a.TopDuration=.53f; a.TopScale=1.15f;
        a.TopBounce=.57f; a.TopGlass=false; a.GlassStrength=.42f;
        a.RecordSound=false; a.CpuWorkers=3;
        a.HighQualityScreenshots=true;
        a.TopLineY=190;
        a.Switch("IVAProfile");
        a.Select(0);
        a.Switch("FlightSceneProfile");
        Check(a.Profile.Name=="B" && a.Lens.FocalLength==300,"Cockpit selection preserves the exterior lens and preset");
        a.Clean=true; a.MistUntil=10;
        var text=a.Snapshot().GetNode("RECAM_STATE").ToString();
        var snapshot=ConfigNode.Parse(text).GetNode("RECAM_STATE");
        Check(!snapshot.HasValue("glints") && !snapshot.HasValue("glintGain") && !snapshot.HasValue("threshold"),
            "Discard retired highlight settings");
        Check(a.Lens.FlareStrength==1.25f && a.Lens.Spikes==4,"Preserve solar flare controls");
        Check(snapshot!=null,"Settings root: "+text);
        var b=new Library(true,Entries(),snapshot);
        Check(b.Lens.Streaks==.4f && b.Lens.Halos==.7f && b.Lens.Ghosts==0 &&
            b.Lens.StreakLength==1.35f && b.Lens.FlareThreshold==4.5f,"HDR lens settings round trip");
        Check(!b.DroneFollow && b.DroneSpeed==42.5f && !snapshot.HasValue("droneActive"),
            "Persist drone preferences without resuming control on load");
        Check(b.Lens.FocusTime==.12f && b.Lens.BrightTime==0 && b.Lens.DarkTime==2.7f,"Persist response times");
        Check(b.HighQualityScreenshots && snapshot.GetValues("highQualityScreenshots").Length==1,
            "High quality screenshot opt-in round trip");
        Check(!b.Compare && b.Applying, "Compare is a transient preview control");
        Check(!b.Clean && b.MistUntil==0,"Temporary preview excluded from settings");
        b.Switch("IVAProfile");
        Check(b.Profile.Name=="A" && b.Scenes["IVAProfile"]=="A","Keep a separate cockpit preset on reload");
        b.Switch("FlightSceneProfile");
        Check(b.Profile.Name=="B" && b.Profile.Get("ColorGrading").Float("Saturation")==19,"Round trip edits");
        Check(b.TopItems==9 && !b.TopBar && b.TopScale==1.15f && b.TopHintHeight==125.5f && b.TopDuration==.53f,"Toolbar round trip");
        Check(b.TopBounce==.57f && !b.TopGlass && b.GlassStrength==.42f,"Keep bounce and glass intensity when glass is off");
        Check(!b.RecordSound && b.CpuWorkers==3,"Persist disabled sound and manual CPU workers");
        Check(b.TopLineY==190,"Persist guide offset independently from hint height");
        snapshot.SetValue("topLineY","1500");
        snapshot.SetValue("cpuWorkers","19");
        snapshot.SetValue("topBounce","-1");
        snapshot.SetValue("glassStrength","12");
        snapshot.SetValue("topHintHeight","1000");
        snapshot.SetValue("topScale","-2");
        snapshot.SetValue("topDuration","NaN");
        snapshot.SetValue("topItems","500");
        var c=new Library(true,Entries(),snapshot);
        Check(c.TopScale==.75f && c.TopHintHeight==200 && c.TopDuration==.36f && c.TopItems==31,"Toolbar bounds");
        Check(c.TopBounce==0 && c.GlassStrength==1,"Clamp bounce minimum and glass maximum");
        Check(c.CpuWorkers==4,"Bound compressor requests");
        Check(c.TopLineY==1500,"Keep tall-screen guide position beyond the old 480 px limit");
        snapshot.SetValue("topLineY","-99");
        Check(new Library(true,Entries(),snapshot).TopLineY==32,"Minimum guide offset");
        snapshot.SetValue("topLineY","NaN");
        Check(new Library(true,Entries(),snapshot).TopLineY==216,"Invalid guide offset restores default");
        snapshot.SetValue("cpuWorkers","-3");
        snapshot.SetValue("topBounce","10");
        snapshot.SetValue("glassStrength","-0.1");
        var d=new Library(true,Entries(),snapshot);
        Check(d.TopBounce==1 && d.GlassStrength==0,"Clamp bounce maximum and glass minimum");
        Check(d.CpuWorkers==0,"Negative worker counts select automatic compression");
        snapshot.SetValue("topBounce","NaN");
        snapshot.SetValue("glassStrength","Infinity");
        var e=new Library(true,Entries(),snapshot);
        Check(e.TopBounce==.32f && e.GlassStrength==.8f,"Non-finite bounce and glass use defaults");
        snapshot.SetValue("topHintHeight","0");
        Check(new Library(true,Entries(),snapshot).TopHintHeight==48,"Minimum hint area");
        snapshot.SetValue("topHintHeight","NaN");
        Check(new Library(true,Entries(),snapshot).TopHintHeight==96,"Invalid hint area");
        Console.WriteLine("PASS: ReCam 0.1.0 through 0.1.2 settings, scene edits, toolbar persistence, bounce and glass bounds");
    }

    private static void TestCatalog()
    {
        int fields = 0;
        foreach (var name in EffectCatalog.Names.Concat(new[] { "Antialiasing" }))
        {
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var f in EffectCatalog.Fields(name))
            {
                ++fields;
                Check(seen.Add(f.Key), name + " duplicate key " + f.Key);
                Check(f.Components >= 0 && f.Components <= 4, f.Key);
                Check(f.Default >= f.Min && f.Default <= f.Max, name + " bad default " + f.Key);
                if (f.Options != null)
                    Check(f.Options.Contains(f.DefaultText), f.Key + " bad option");
            }
            Check(seen.Count > 0, name + " has no fields");
        }
        Console.WriteLine(EffectCatalog.Names.Length + " effect types, " + fields + " UI fields including AA");
    }

    // Extract the actual post-patch root nodes from the cache. Avoid parsing other mods and
    // invoking any KSP scene code. The text parser below is KSP's real ConfigNode.Parse.
    private static ConfigNode ReadCache(string file, HashSet<string> paths)
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase) {
            "TUFX_PROFILE", "TUFX_TEXTURES", "TUFX_CONFIGURATION",
            "RECAM_PROFILE", "RECAM_TEXTURES", "RECAM_CONFIGURATION"
        };
        var selected = new StringBuilder();
        int depth = 0;
        bool capture = false;
        string parent="";
        foreach (var line in File.ReadLines(file))
        {
            string token = line.Trim();
            if(depth==1 && token.StartsWith("parentUrl = ", StringComparison.Ordinal))
                parent=token.Substring(12).Trim().TrimStart('/','\\');
            if (!capture && depth == 1 && names.Contains(token))
            {
                capture = true;
                if(parent.EndsWith(".cfg",StringComparison.OrdinalIgnoreCase)) paths.Add(parent);
            }
            if (capture) selected.AppendLine(line);
            if (token == "{") ++depth;
            if (token == "}" && --depth <= 1) capture = false;
        }
        Check(depth == 0 && !capture, "Incomplete cache " + file);
        return ConfigNode.Parse(selected.ToString());
    }

    private static void TestDatabase(string file, ConfigNode data, StringBuilder tsv, string origin)
    {
        var warnings = new List<string>();
        var profiles = ProfileLoader.Load(data.GetNodes, warnings.Add);
        int expected = data.GetNodes("TUFX_PROFILE").Length + data.GetNodes("RECAM_PROFILE").Length;
        Check(profiles.Count == expected && expected > 0, "Missing profiles in " + file);
        int effects = 0, settings = 0;
        var unsupported = new HashSet<string>();
        foreach (var profile in profiles)
        {
            RoundTrip(profile);
            if (tsv != null) AppendFixture(tsv, profile, origin);
            foreach (var effect in profile.Effects.Values)
            {
                ++effects;
                foreach (var kv in effect.Values)
                {
                    ++settings;
                    if (!EffectCatalog.Fields(effect.Name).Any(f => f.Key.Equals(kv.Key, StringComparison.OrdinalIgnoreCase)))
                        unsupported.Add(effect.Name + "." + kv.Key);
                }
            }
        }
        foreach (var warning in warnings)
        {
            Check(warning.StartsWith("Renamed duplicate"), warning);
            Console.WriteLine(warning);
        }
        Console.WriteLine(file);
        Console.WriteLine("  " + profiles.Count + " profiles, " + effects + " effects, " + settings +
            " scalar/vector/texture fields, " + ProfileLoader.SceneProfiles.Count +
            " scene assignments, " + unsupported.Count + " unlisted fields: " + string.Join(", ", unsupported));
    }

    private static void AppendFixture(StringBuilder output, CamProfile profile,string origin="test")
    {
        AppendRow(output, "p", profile.Name, profile.Antialiasing, profile.SecondaryAntialiasing, profile.Hdr.ToString(),origin);
        foreach (var entry in profile.PrimaryAA.Values) AppendRow(output, "a", entry.Key, entry.Value);
        foreach (var entry in profile.SecondaryAA.Values) AppendRow(output, "b", entry.Key, entry.Value);
        foreach (var effect in profile.Effects.Values)
        {
            AppendRow(output, "e", effect.Name,effect.Enabled.ToString());
            foreach (var entry in effect.Values) AppendRow(output, "v", entry.Key, entry.Value);
            foreach(var entry in effect.Curves)
            {
                var curve=entry.Value;
                var cells=new string[4+curve.Count];
                cells[0]=entry.Key;
                cells[1]=curve.Zero.ToString("R",CultureInfo.InvariantCulture);
                cells[2]=curve.Loop.ToString();
                cells[3]=curve.Range.ToString("R",CultureInfo.InvariantCulture);
                for(int i=0;i<curve.Count;i++) cells[i+4]=curve.Key(i);
                AppendRow(output,"c",cells);
            }
        }
    }

    private static void AppendRow(StringBuilder output, string record, params string[] fields)
    {
        output.Append(record);
        foreach (var field in fields)
            output.Append('\t').Append(field.Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' '));
        output.Append('\n');
    }

    private static void RoundTrip(CamProfile original)
    {
        var text = original.Clone().ToNode("RECAM_PROFILE").ToString();
        var copy = ProfileLoader.Parse(ConfigNode.Parse(text).GetNode("RECAM_PROFILE"));
        Check(copy.Name == original.Name && copy.Hdr == original.Hdr, "Header " + original.Name);
        Check(copy.Antialiasing == original.Antialiasing &&
              copy.SecondaryAntialiasing == original.SecondaryAntialiasing, "AA " + original.Name);
        Compare(original.PrimaryAA, copy.PrimaryAA);
        Compare(original.SecondaryAA, copy.SecondaryAA);
        Check(copy.Effects.Count == original.Effects.Count, "Effect count " + original.Name);
        foreach (var e in original.Effects) Compare(e.Value, copy.Effects[e.Key]);
        Compare(original.Metadata,copy.Metadata);
        var standard=original.ToNode("TUFX_PROFILE").ToString();
        var native=ProfileLoader.Parse(ConfigNode.Parse(standard).GetNode("TUFX_PROFILE"));
        Check(original.Name==native.Name && original.Hdr==native.Hdr,"TUFX header");
        Check(original.Antialiasing==native.Antialiasing && original.SecondaryAntialiasing==native.SecondaryAntialiasing,"TUFX AA");
        Compare(original.PrimaryAA,native.PrimaryAA);
        Compare(original.SecondaryAA,native.SecondaryAA);
        foreach(var pair in original.Effects)
        {
            bool valid=pair.Value.Enabled && Contract.ContainsKey(pair.Key);
            Check(native.Effects.ContainsKey(pair.Key)==valid,"TUFX export "+pair.Key);
            if(valid) Compare(pair.Value,native.Effects[pair.Key]);
        }
    }

    private static void Compare(CamEffect expected, CamEffect actual)
    {
        Check(expected.Enabled == actual.Enabled, expected.Name + " enabled");
        Check(expected.Values.Count == actual.Values.Count, expected.Name + " field count");
        foreach (var kv in expected.Values)
            Check(actual.Values[kv.Key] == kv.Value, expected.Name + "." + kv.Key);
        Check(expected.Curves.Count == actual.Curves.Count, "Missing curves");
        foreach (var pair in expected.Curves)
        {
            Check(pair.Value.Range==actual.Curves[pair.Key].Range && pair.Value.Loop==actual.Curves[pair.Key].Loop &&
                pair.Value.Zero==actual.Curves[pair.Key].Zero && pair.Value.Count==actual.Curves[pair.Key].Count, "Curve metadata");
            for (int i = 0; i <= 20; i++)
                Check(pair.Value.Evaluate(i * .05f) == actual.Curves[pair.Key].Evaluate(i * .05f), pair.Key);
        }
    }

    private static void TestEdges()
    {
        var db = ConfigNode.Parse(@"
TUFX_CONFIGURATION
{
    FlightSceneProfile = A
    ShowToolbarButton = False
}
TUFX_TEXTURES
{
    EFFECT
    {
        name = Bloom
        DirtTexture = TUFX/Textures/LensDirt02
        DirtTexture = TUFX/Textures/LensDirt02
        DirtTexture = BUILTIN:Sample
    }
}
TUFX_PROFILE
{
    name = A
    antialiasing = FXAA
    Antialiasing
    {
        Mode = TemporalAntialiasing
        TemporalAntialiasing
        {
            jitterSpread = 0.05
        }
        FastApproximateAntialiasing
        {
            keepAlpha = True
        }
    }
    SecondaryCameraAntialiasing
    {
        Mode = SMAA
        SubpixelMorphologicalAntialiasing
        {
            quality = Medium
        }
    }
    EFFECT
    {
        name = ColorGrading
        Saturation = -12.75
        Gain = 1,1.5,0.25,0
        SPLINE
        {
            name = MasterCurve
            key = 1,1,1,1,0,0
            key = invalid
            key = 0,0,1,1,0,0
        }
        SPLINE
        {
            name = HueVsHueCurve
            zero = 0.5
            loop = True
            key = .25,1,0,0,0,0
            key = .75,0,0,0,0,0
        }
    }
    EFFECT
    {
        name = colorgrading
        Contrast = 5e-3
    }
    EFFECT
    {
        name = VendorEffect
        enabled = False
        VendorKey = Future
        EXTRA
        {
            key = 42
        }
    }
}
RECAM_PROFILE
{
    name = A
    antialiasing = FastApproximateAntialiasing
}
RECAM_PROFILE
{
    hdr = true
}");
        var warnings = new List<string>();
        var profiles = ProfileLoader.Load(db.GetNodes, warnings.Add);
        Check(profiles.Count == 2 && profiles[1].Name == "A (2)" && warnings.Count == 2, "Duplicate / nameless");
        Check(ProfileLoader.SceneProfiles["flightsceneprofile"] == "A" && !ProfileLoader.ShowToolbarButton, "Global settings");
        Check(ProfileLoader.Textures("bloom", "dirtTexture").SequenceEqual(
            new[] { "TUFX/Textures/LensDirt02", "BUILTIN:Sample" }), "Textures");
        var a = profiles[0];
        Check(!a.Hdr && a.Antialiasing == "TemporalAntialiasing" &&
              profiles[1].Antialiasing == "FastApproximateAntialiasing", "Legacy and nested AA");
        Check(a.PrimaryAA.Float("JitterSpread") == .05f && a.PrimaryAA.Bool("KeepAlpha"), "Primary AA");
        Check(a.SecondaryAntialiasing == "SubpixelMorphologicalAntialiasing" &&
              a.SecondaryAA.Text("Quality") == "Medium", "Secondary AA");
        Check(a.Get("VendorEffect") == null && a.Effects["vendoreffect"].Text("vendorKey") == "Future",
            "Keep disabled unknown effect");
        Check(a.ToNode().GetNodes("EFFECT").Length == 1, "Disabled TUFX effects must be omitted");
        var extended = a.Clone();
        extended.Ensure("ScreenSpaceReflections").Set("Thickness", 8f);
        extended.Ensure("VendorEffect");
        Check(extended.ToNode().GetNodes("EFFECT").Length == 1 &&
              extended.ToNode("EDIT").GetNodes("EFFECT").Length == 3, "TUFX export includes only supported effects");
        Check(a.ToNode("RECAM_PROFILE").ToString().Contains("key = 42"), "Nested extension");
        RoundTrip(a);
        var fx = a.Get("COLORGRADING");
        fx.Curves["BlueCurve"] = new CamCurve(new[] { "0,.5", "1,1" });
        RoundTrip(a);
        var numeric = new ConfigNode("TUFX_PROFILE");
        numeric.AddValue("name", "Numeric");
        var grading = numeric.AddNode("EFFECT");
        grading.AddValue("name", "4");
        grading.AddValue("Tonemapper", "2");
        grading.AddValue("GradingMode", "1");
        var mapped = ProfileLoader.Parse(numeric).Get("ColorGrading");
        Check(mapped.Text("Tonemapper") == "ACES" && mapped.Text("GradingMode") == "HighDefinitionRange", "Numeric enum values");
        Check(fx.Float("saturation") == -12.75f && fx.Float("contrast") == .005f, "Culture-independent and merged");
        Check(fx.Vector("Gain", Vector4.zero).y == 1.5f, "Vector");
        Check(Math.Abs(fx.Curves["MasterCurve"].Evaluate(.4f) - .4f) < .00001f, "Sorted Hermite");
        Check(Math.Abs(fx.Curves["HueVsHueCurve"].Evaluate(0f) - .5f) < .00001f, "Hue seam");
        Check(new CamCurve(new string[0], .4f).Evaluate(.2f) == .4f, "Empty curve");
        Check(new CamCurve(new[] { "0,0,0,Infinity", "1,1,0,0" }).Evaluate(.5f) == 0f, "Step tangent");
        Check(Math.Abs(new CamCurve(new[] { "0,0,1,1,.15,.2", "1,1,1,1,.8,.7" }).Evaluate(.42f) - .42f) < .00001f,
            "Weighted tangents");
        a.Clone().Ensure("ColorGrading").Set("saturation", 100f);
        Check(fx.Float("saturation") == -12.75f, "Editing clone changed source");
        fx.Set("Saturation", 5.25f);
        Check(fx.Text("Saturation") == "5.25" && fx.Float("Saturation") == 5.25f, "Number cache invalidation");
        fx.Values["saturation"] = "NaN";
        fx.Values["gain"] = "1,Infinity,0,0";
        Check(fx.Float("Saturation", 9) == 9 && fx.Vector("gain", Vector4.one).z == 1f, "Non-finite values");
        fx.Set("gain", "1 2");
        Check(fx.Vector("gain", Vector4.one).y == 2f && fx.Vector("gain", Vector4.one).w == 1f, "Short vector");
        var empty = new ConfigNode();
        ProfileLoader.Load(empty.GetNodes, warnings.Add);
        Check(ProfileLoader.SceneProfiles.Count == 0 && ProfileLoader.Textures("Bloom", "DirtTexture").Length == 0, "Reload");
    }
}
