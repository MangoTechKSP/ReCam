using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Text;
using ReCam;

internal static partial class Program
{
    // Independent list of publicly named fields, so dropping a field from the runtime
    // catalog will not also drop it from this test. Scattering's stock loader has no fields.
    static readonly Dictionary<string,string> Contract=new Dictionary<string,string> {
        ["AmbientOcclusion"]="Mode Intensity Color AmbientOnly NoiseFilterTolerance BlurTolerance UpsampleTolerance ThicknessModifier ZBias DirectLightingStrength Radius Quality",
        ["AutoExposure"]="Filtering MinLuminance MaxLuminance KeyValue EyeAdaption SpeedUp SpeedDown",
        ["Bloom"]="Intensity Threshold SoftKnee Clamp Diffusion AnamorphicRatio Color FastMode DirtTexture DirtIntensity",
        ["ChromaticAberration"]="SpectralLut Intensity FastMode",
        ["ColorGrading"]="GradingMode ExternalLut Tonemapper ToneCurveToeStrength ToneCurveToeLength ToneCurveShoulderStrength ToneCurveShoulderLength ToneCurveShoulderAngle ToneCurveGamma LdrLut LdrLutContribution Temperature Tint ColorFilter HueShift Saturation Brightness PostExposure Contrast MixerRedOutRedIn MixerRedOutGreenIn MixerRedOutBlueIn MixerGreenOutRedIn MixerGreenOutGreenIn MixerGreenOutBlueIn MixerBlueOutRedIn MixerBlueOutGreenIn MixerBlueOutBlueIn Lift Gamma Gain",
        ["DepthOfField"]="FocusDistance Aperture FocalLength KernelSize UseCameraFov",
        ["Grain"]="Colored Intensity Size LumContrib",
        ["LensDistortion"]="Intensity IntensityX IntensityY CenterX CenterY Scale",
        ["MotionBlur"]="ShutterAngle SampleCount",
        ["Scattering"]="",
        ["Vignette"]="Mode Color Center Intensity Smoothness Roundness Rounded Mask Opacity"
    };
    static void TestInstalledFiles(string root,HashSet<string> paths,StringBuilder tsv)
    {
        string folder=Path.GetFullPath(Path.Combine(root,"GameData"))+Path.DirectorySeparatorChar;
        paths.Add("TUFX/Profiles/TUFX-Default.cfg");
        paths.Add("TUFX/Textures/BuiltinTextures.cfg");
        paths.Add("TUFX/TUFX.cfg");
        int files=0,entries=0;
        foreach(string rel in paths.OrderBy(p=>p,StringComparer.OrdinalIgnoreCase))
        {
            string file=Path.GetFullPath(Path.Combine(folder,rel));
            if(!file.StartsWith(folder,StringComparison.OrdinalIgnoreCase) || !File.Exists(file)) continue;
            var source=ConfigNode.Parse(File.ReadAllText(file));
            if(source==null) continue;
            var raw=ProfileLoader.Load(source.GetNodes,_=>{});
            foreach(var p in raw)
            {
                RoundTrip(p);
                if(tsv!=null) AppendFixture(tsv,p,"source");
                entries++;
            }
            files++;
        }
        Console.WriteLine("Direct CFG check ("+root+"): "+files+" files, "+entries+" profile definitions, before patches");
    }

    static void TestContract(StringBuilder tsv)
    {
        string[] curves="MasterCurve RedCurve GreenCurve BlueCurve HueVsHueCurve HueVsSatCurve SatVsSatCurve LumVsSatCurve".Split(' ');
        Check(EffectCatalog.CurveNames.SequenceEqual(curves),"TUFX curves contract");
        int count=0;
        var profile=new CamProfile{Name="Coverage-Standard",Hdr=true,Antialiasing="TemporalAntialiasing",
            SecondaryAntialiasing="SubpixelMorphologicalAntialiasing"};
        foreach(var item in Contract)
        {
            var e=profile.Ensure(item.Key);
            Check(EffectCatalog.Names.Contains(item.Key),"Missing effect "+item.Key);
            foreach(string key in item.Value.Split(new[]{' '},StringSplitOptions.RemoveEmptyEntries))
            {
                var field=EffectCatalog.Fields(item.Key).Single(x=>x.Key==key);
                count++;
                if(field.Components!=0) e.Set(key,field.DefaultText);
            }
        }
        foreach(var key in "jitterSpread sharpness stationaryBlending motionBlending quality fastMode keepAlpha".Split(' '))
        {
            var f=EffectCatalog.Fields("Antialiasing").Single(x=>x.Key==key);
            profile.PrimaryAA.Set(key,f.DefaultText);
            profile.SecondaryAA.Set(key,f.DefaultText);
        }
        Check(profile.Get("Bloom").Float("Intensity")==0 && profile.Get("AutoExposure").Float("MinLuminance")==0 &&
            profile.Get("AutoExposure").Float("MaxLuminance")==0 && profile.Get("MotionBlur").Float("ShutterAngle")==270,
            "TUFX defaults");
        var ao=profile.Get("AmbientOcclusion");
        Check(ao.Text("Mode")=="MultiScaleVolumetricObscurance" && ao.Bool("AmbientOnly") &&
            ao.Float("ZBias")==1e-7f && ao.Float("NoiseFilterTolerance")==0,"TUFX AO defaults");
        var color=profile.Get("ColorGrading");
        color.Set("GradingMode","LowDefinitionRange");
        color.Set("Saturation",-16);
        for(int i=0;i<curves.Length;i++)
            color.Curves.Add(curves[i],i<4?new CamCurve(new[]{"0,0,1,1",".5,.58,.9,1","1,1,1,1"}):
                new CamCurve(new[]{".2,.48",".7,.52"},.5f,i<6,1));
        profile.Get("Bloom").Set("DirtTexture","TUFX/Textures/LensDirt00");
        profile.Get("Bloom").Set("Intensity",1.5f);
        profile.Get("Bloom").Set("DirtIntensity",.25f);
        profile.Get("ChromaticAberration").Set("SpectralLut","TUFX/Textures/SpectralLut_BlueRed");
        profile.Get("ChromaticAberration").Set("Intensity",.06f);
        profile.Get("Vignette").Set("Intensity",.15f);
        profile.Get("Grain").Set("Intensity",.1f);
        profile.Get("LensDistortion").Set("Intensity",-8);
        RoundTrip(profile);
        var canon=profile.ToNode();
        Check(canon.GetValue("antialiasing")==profile.Antialiasing,"legacy AA export");
        var parsed=ProfileLoader.Parse(ConfigNode.Parse(canon.ToString()).GetNode("TUFX_PROFILE"));
        if(tsv!=null) AppendFixture(tsv,parsed);
        var extra=ProfileLoader.Parse(ConfigNode.Parse(@"RECAM_PROFILE
{
    name = Coverage-Aliases
    antialiasing = FXAA
    hdr = off
    VendorTag = saved
    Antialiasing
    {
        FXAA
        {
            mobileOptimized = on
            Custom = one
            Custom = two
            VENDOR
            {
                Edge = custom
            }
        }
    }
    EFFECT
    {
        NAME = colorgrading
        gradingmode = hdr
        temperature = -12,5
        SPLINE
        {
            NAME = huevshuecurve
            KEY = .25,.4
            key = .65,.5,0,0
            zero = .5
            range = 2
            LOOP = True
        }
    }
    EFFECT
    {
        name = bloom
        enabled = off
        mobileOptimized = on
        Intensity = 16
    }
    EFFECT
    {
        name = ScreenSpaceReflections
        Thickness = 7
    }
}").GetNode("RECAM_PROFILE"));
        Check(extra.Get("ColorGrading").Text("GradingMode")=="HighDefinitionRange" &&
            extra.Get("ColorGrading").Float("Temperature")==-12.5f,"legacy and locale");
        Check(extra.Get("Bloom")==null && extra.Effects["Bloom"].Bool("FastMode"),"disabled and alias");
        var fxaa=extra.Clone().ToNode("EDIT").GetNode("Antialiasing").GetNode("FastApproximateAntialiasing");
        Check(fxaa.GetValue("fastMode")=="True" && fxaa.GetValues("Custom").Length==2 &&
            fxaa.GetNode("VENDOR").GetValue("Edge")=="custom","AA nested extensions");
        var curve=extra.ToNode().GetNodes("EFFECT")[0].GetNode("SPLINE");
        Check(curve.GetValue("name")=="HueVsHueCurve" && curve.GetValue("range")=="2" &&
            curve.GetValues("key").All(k=>k.Split(',').Length==6),"canonical spline keys");
        RoundTrip(extra);
        if(tsv!=null) AppendFixture(tsv,extra);
        Console.WriteLine("TUFX schema: "+Contract.Count+" effects, "+count+" fields, 8 curves, 7 AA parameters per camera, 2 synthetic fixtures");
    }
}
