using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using Object=UnityEngine.Object;

namespace ReCam.EditorTools
{
    public static class ColorRenderChecks
    {
        const int N=8, W=64, H=32;
        static float Display(float linear) => Mathf.LinearToGammaSpace(linear);
        static float Linear(float display) => Mathf.GammaToLinearSpace(display);
        static bool Gamma => QualitySettings.activeColorSpace==ColorSpace.Gamma;

        static Texture2D Strip(bool vertical)
        {
            var t=new Texture2D(vertical?N:N*N,vertical?N*N:N,TextureFormat.RGBAFloat,false,true)
                {filterMode=FilterMode.Bilinear,wrapMode=TextureWrapMode.Clamp};
            for(int z=0;z<N;z++) for(int y=0;y<N;y++) for(int x=0;x<N;x++)
            {
                float d=N-1;
                t.SetPixel(vertical?y:z*N+x,vertical?z*N+x:y,new Color(1-x/d,y/d,z/d,1));
            }
            t.Apply();
            return t;
        }
        static Texture3D Cube()
        {
            var cube=new Texture3D(N,N,N,TextureFormat.RGBAHalf,false)
                {filterMode=FilterMode.Bilinear,wrapMode=TextureWrapMode.Clamp};
            var data=new Color[N*N*N];
            for(int z=0;z<N;z++) for(int y=0;y<N;y++) for(int x=0;x<N;x++)
                data[(z*N+y)*N+x]=new Color(z/(N-1f),x/(N-1f),y/(N-1f),1);
            cube.SetPixels(data);
            cube.Apply();
            return cube;
        }
        static float LogC(float v) => v<.011361f ? v*5.301883f+.092814f :
            .244161f*Mathf.Log10(5.555556f*v+.047996f)+.386036f;

        public static void Run(Shader[] shaders,string root)
        {
            var old=RenderTexture.active;
            var chart=new Texture2D(W,H,TextureFormat.RGBAFloat,false,true);
            var pixel=new Texture2D(1,1,TextureFormat.RGBAFloat,false,true);
            var input=new RenderTexture(W,H,0,RenderTextureFormat.ARGBHalf,RenderTextureReadWrite.Linear);
            var output=new RenderTexture(W,H,0,RenderTextureFormat.ARGBHalf,RenderTextureReadWrite.Linear);
            var map=new Dictionary<string,Texture> { ["flat"]=Strip(false),["vertical"]=Strip(true),["cube"]=Cube() };
            var report=new List<string> {"case\tactual\texpected\ttolerance"};
            int revision=0;
            try
            {
                void Fill(float r,float g,float b)
                {
                    var c=Gamma ? new Color(r,g,b,.75f) : new Color(Linear(r),Linear(g),Linear(b),.75f);
                    for(int i=0;i<W*H;i++) chart.SetPixel(i%W,i/W,c);
                    chart.Apply();
                    Graphics.Blit(chart,input);
                }
                void Check(string label,float actual,float expected,float tolerance=.008f)
                {
                    report.Add(FormattableString.Invariant($"{label}\t{actual:R}\t{expected:R}\t{tolerance:R}"));
                    if(!(Mathf.Abs(actual-expected)<tolerance))
                        throw new Exception("Color check "+label+" got "+actual+" expected "+expected);
                }
                Texture Find(string id) => map.TryGetValue(id,out var t)?t:null;
                using(var stage=new FinishPipeline(name=>Array.Find(shaders,s=>s.name==name),Find))
                {
                    Color Read(CamProfile p,int x=W/2,bool stillSample=false,Texture water=null)
                    {
                        if(!stillSample) stage.Configure(p,++revision,false,false,0);
                        stage.Render(input,output,water,stillSample);
                        RenderTexture.active=output;
                        pixel.ReadPixels(new Rect(x,H/2,1,1),0,0,false);
                        var raw=pixel.GetPixel(0,0);
                        return Gamma?raw:new Color(Display(raw.r),Display(raw.g),Display(raw.b),raw.a);
                    }
                    Fill(.2f,.45f,.8f);
                    var profile=new CamProfile();
                    var grade=profile.Ensure("ColorGrading");
                    grade.Set("GradingMode","LowDefinitionRange");
                    grade.Set("Tonemapper","ACES");
                    grade.Set("PostExposure",4);
                    grade.Set("LdrLut","flat");
                    var v=Read(profile);
                    Check("LDR prior to grading",v.r,.8f);
                    Check("LDR green",v.g,.45f);
                    Check("LDR blue",v.b,.8f);
                    Check("alpha preservation",v.a,.75f);
                    grade.Set("LdrLut","vertical");
                    Check("vertical strip",Read(profile).r,.8f);
                    grade.Set("LdrLutContribution",.5f);
                    Check("display-domain LUT blend",Read(profile).r,.5f);
                    grade.Set("Brightness",-50);
                    Check("brightness applied after lookup",Read(profile).r,.25f);
                    grade.Set("GradingMode","HighDefinitionRange");
                    grade.Set("Tonemapper","None");
                    grade.Set("PostExposure",0);
                    Check("HDR isolates LDR controls",Read(profile).r,.2f);
                    int bakes=stage.GradeBakes;
                    for(int i=0;i<128;i++) stage.Configure(profile,++revision,(i&1)>0,false,i*.001f);
                    Check("no rebakes during unrelated changes",stage.GradeBakes,bakes,.5f);
                    grade.Set("PostExposure",1);
                    Check("HDR post exposure",Linear(Read(profile).b),2*Linear(.8f),.012f);
                    Check("grade change baked once",stage.GradeBakes,bakes+1,.5f);
                    grade.Set("GradingMode","External");
                    grade.Set("ExternalLut","cube");
                    grade.Set("Saturation",-100);
                    v=Read(profile);
                    Check("LogC3 cube R from B",Linear(v.r),LogC(2*Linear(.8f)));
                    Check("LogC3 cube G from R",Linear(v.g),LogC(2*Linear(.2f)));
                    Check("LogC3 cube B from G",Linear(v.b),LogC(2*Linear(.45f)));
                    grade.Set("ExternalLut","flat");
                    Check("LogC3 strip",Linear(Read(profile).r),1-LogC(2*Linear(.2f)));
                    grade.Set("ExternalLut","not-found");
                    Check("missing LUT bypass",Linear(Read(profile).b),2*Linear(.8f),.012f);
                    profile=new CamProfile();
                    grade=profile.Ensure("ColorGrading");
                    grade.Set("GradingMode","LowDefinitionRange");
                    grade.Curves["MasterCurve"]=new CamCurve(new[]{"0,0.4","1,0.4"});
                    grade.Curves["RedCurve"]=new CamCurve(new[]{"0,1,-1,-1","1,0,-1,-1"});
                    v=Read(profile);
                    Check("master spline",v.b,.4f);
                    Check("per-channel spline",v.r,.6f);
                    profile=new CamProfile();
                    var vignette=profile.Ensure("Vignette");
                    vignette.Set("Intensity",1);
                    vignette.Set("Mode","Masked");
                    vignette.Set("Mask","flat");
                    vignette.Set("Opacity",0);
                    Check("zero mask opacity",Read(profile,1).b,.8f);
                    profile.Ensure("LensDistortion");
                    profile.Ensure("ChromaticAberration");
                    profile.Ensure("Grain");
                    profile.Ensure("Bloom");
                    profile.Ensure("Scattering").Set("Exposure",0);
                    Check("neutral finish preserves alpha",Read(profile).a,.75f);
                    Check("neutral finish bypass",stage.Active?1:0,0);
                    profile.Get("LensDistortion").Set("Scale",.75f);
                    Check("scale without radial distortion",Read(profile,0).r,0);
                    vignette.Set("Opacity",1);
                    profile.Get("LensDistortion").Set("Scale",1);
                    Read(profile);
                    Check("masked finish stays active",stage.Active?1:0,1);

                    var red=new Texture2D(1,1,TextureFormat.RGBA32,false,true);
                    red.SetPixel(0,0,Color.red);
                    red.Apply();
                    map.Add("red",red);
                    Check("wet lens without a filter",Linear(Read(null,water:red).b),Linear(.8f)*.83f);
                    profile=new CamProfile();
                    var fringe=profile.Ensure("ChromaticAberration");
                    fringe.Set("Intensity",1);
                    fringe.Set("SpectralLut","red");
                    foreach(string fast in new[]{"True","False"})
                    {
                        fringe.Set("FastMode",fast);
                        v=Read(profile,1);
                        Check("sparse spectrum red "+fast,v.r,.2f);
                        Check("sparse spectrum missing green "+fast,v.g,.45f);
                        Check("sparse spectrum missing blue "+fast,v.b,.8f);
                        Check("sparse spectrum alpha "+fast,v.a,.75f);
                    }
                    // Repeating sources must not leak the opposite edge into blue.
                    for(int y=0;y<H;y++) chart.SetPixel(0,y,Color.black);
                    chart.Apply();
                    Graphics.Blit(chart,input);
                    input.wrapMode=TextureWrapMode.Repeat;
                    fringe.Set("SpectralLut","");
                    fringe.Set("Intensity",4);
                    Check("clamped chromatic edge",Read(profile,0).b,0);
                    input.wrapMode=TextureWrapMode.Clamp;
                    Fill(.6f,.6f,.6f);
                    profile=new CamProfile();
                    var bloom=profile.Ensure("Bloom");
                    bloom.Set("Threshold",.5f);
                    bloom.Set("SoftKnee",0);
                    Check("zero default bloom",Read(profile).r,.6f);
                    bloom.Set("Intensity",10);
                    Check("gamma threshold",Linear(Read(profile).r),2*Linear(.6f)-Linear(.5f),.012f);
                    bloom.Set("Clamp",.45f);
                    Check("gamma clamp",Read(profile).r,.6f);
                    profile=new CamProfile();
                    var meter=profile.Ensure("AutoExposure");
                    Check("default exposure",Read(profile).r,.6f);
                    meter.Set("EyeAdaption","Fixed");
                    meter.Set("KeyValue",.5f);
                    Check("fixed exposure",Linear(Read(profile).r),.5f*Linear(.6f));
                    Fill(.35f,.35f,.35f);
                    Check("screenshot holds metering",Linear(Read(profile,stillSample:true).r),.5f*Linear(.35f));
                    meter.Set("MinLuminance",-1);
                    meter.Set("MaxLuminance",-1);
                    Check("changed constant luminance",Read(profile).r,.35f);
                    meter.Set("EyeAdaption","Progressive");
                    meter.Set("KeyValue",.25f);
                    meter.Set("SpeedDown",0);
                    Check("constant target keeps adaptation history",Read(profile).r,.35f);
                    meter.Set("EyeAdaption","Fixed");
                    Check("fixed target replaces history",Linear(Read(profile).r),.5f*Linear(.35f));
                    meter.Set("MinLuminance",-6);
                    meter.Set("MaxLuminance",6);
                    meter.Set("Filtering","0,100");
                    float measured=Linear(Read(profile).r);
                    Check("variable bounds restore histogram",measured,.25f);
                    Fill(.7f,.7f,.7f);
                    Check("variable exposure holds across samples",Linear(Read(profile,stillSample:true).r),
                        measured*Linear(.7f)/Linear(.35f));
                    Check("variable exposure follows next frame",Linear(Read(profile).r),.25f);

                    var response=new CameraSettings { BrightTime=.25f, DarkTime=.75f };
                    float Frame(float gray,float dt,bool sample=false,CamProfile preset=null)
                    {
                        Fill(gray,gray,gray);
                        stage.Configure(preset,revision,false,false,0,response);
                        stage.Render(input,output,stillSample:sample,elapsed:dt);
                        RenderTexture.active=output;
                        pixel.ReadPixels(new Rect(W/2,H/2,1,1),0,0,false);
                        float value=pixel.GetPixel(0,0).r;
                        return (Gamma?Linear(value):value)/Linear(gray);
                    }
                    float jump=Mathf.Log(Linear(.6f)/Linear(.3f),2);
                    float brightGain=Mathf.Pow(2,-.03f*jump);
                    Check("meter starts neutral",Frame(.3f,0),1);
                    Check("bright response",Frame(.6f,.25f),brightGain);
                    Check("still holds exposure",Frame(.6f,.5f,true),brightGain);
                    Check("steady manual light",Frame(.6f,5),1);
                    Check("dark response",Frame(.3f,.75f),1/brightGain);
                    Check("steady low light",Frame(.3f,5),1);
                    foreach(int fps in new[]{24,60,120})
                    {
                        float value=0;
                        for(int i=0;i<fps/4;i++) value=Frame(.6f,1f/fps);
                        Check("meter at "+fps+" fps",value,brightGain);
                        Frame(.3f,5);
                    }
                    response.BrightTime=0;
                    Check("instant light",Frame(.6f,.01f),1);
                    Check("independent darkness",Frame(.3f,.75f),1/brightGain);
                    response.DarkTime=0;
                    Check("meter disabled",Frame(.6f,0),1);
                    if(stage.Active) throw new Exception("Disabled scene meter kept a full-screen pass");
                    response.BrightTime=.25f;
                    response.DarkTime=.75f;
                    Check("meter re-enabled without stale history",Frame(.3f,.01f),1);
                    meter.Set("EyeAdaption","Progressive");
                    float low=Frame(.3f,0,preset:profile);
                    float high=Frame(.6f,.25f,preset:profile);
                    float settled=Frame(.6f,4,preset:profile);
                    Check("profile takes one exposure step",high,settled*Mathf.Pow(low/settled,.1f),.012f);
                    Check("profile keeps target",settled*Linear(.6f),.25f);
                    Check("profile steps into shade",Frame(.3f,.75f,preset:profile),
                        low*Mathf.Pow(settled/low,.1f),.025f);
                    // Check isolated, steady and flashing HDR lamps with a live finish pass.
                    var lights=new CamProfile();
                    lights.Ensure("Vignette").Set("Intensity",.1f);
                    foreach(float power in new[]{3f,3f,0f,6f,0f})
                    {
                        Fill(0,0,0);
                        for(int y=H/2-1;y<=H/2+1;y++)
                            for(int x=W/2-1;x<=W/2+1;x++)
                                chart.SetPixel(x,y,new Color(power,power,power,1));
                        chart.Apply();
                        Graphics.Blit(chart,input);
                        Read(lights);
                        Check("lamp emission",pixel.GetPixel(0,0).r,power,.04f);
                        Check("no horizontal rays",Read(lights,W/2+4).r,0);
                        RenderTexture.active=output;
                        pixel.ReadPixels(new Rect(W/2+4,H/2+4,1,1),0,0,false);
                        Check("no diagonal rays",pixel.GetPixel(0,0).r,0);
                    }
                    Debug.Log("[ReCamTest] Bright lamps retain emission without starbursts");
                    Debug.Log("[ReCamTest] Camera response, light transitions, frame rate and profile metering passed");

                    float DisplayValue(float linear) => Gamma?Display(linear):linear;
                    void FillLinear(float r,float g,float b)
                    {
                        var color=new Color(DisplayValue(r),DisplayValue(g),DisplayValue(b),.75f);
                        for(int y=0;y<H;y++) for(int x=0;x<W;x++) chart.SetPixel(x,y,color);
                        chart.Apply();
                        Graphics.Blit(chart,input);
                    }
                    Color Protect(bool sdr,bool auto=false,CamProfile filter=null,bool still=false)
                    {
                        stage.Configure(filter,++revision,false,false,0,
                            auto?response:null,sdrHighlights:sdr,meterPhoto:auto);
                        stage.Render(input,output,stillSample:still,elapsed:.25f);
                        RenderTexture.active=output;
                        pixel.ReadPixels(new Rect(W/2,H/2,1,1),0,0,false);
                        Color raw=pixel.GetPixel(0,0);
                        return Gamma?new Color(Linear(raw.r),Linear(raw.g),Linear(raw.b),raw.a):raw;
                    }
                    FillLinear(.18f,.18f,.18f);
                    Check("SDR preserves middle gray",Protect(true).r,.18f);
                    FillLinear(2,1,.5f);
                    var rolled=Protect(true);
                    if(rolled.r<.88f || rolled.r>=.97f) throw new Exception("SDR shoulder at 2x signal "+rolled);
                    Check("shoulder preserves hue",rolled.g/rolled.r,.5f);
                    Check("shoulder preserves alpha",rolled.a,.75f);
                    Check("HDR output keeps headroom",Protect(false).r,2,.015f);
                    FillLinear(6,3,1.5f);
                    var intense=Protect(true);
                    if(intense.r<=rolled.r+.02f || intense.r>=1)
                        throw new Exception("SDR lost high exposure detail "+intense);

                    var ldr=new CamProfile();
                    ldr.Ensure("ColorGrading").Set("GradingMode","LDR");
                    if(Protect(true,filter:ldr).r>=Protect(false,filter:ldr).r-.005f)
                        throw new Exception("SDR shoulder must run before the display LUT");
                    var film=new CamProfile();
                    film.Ensure("ColorGrading").Set("Tonemapper","Neutral");
                    Check("explicit profile keeps tone curve",Protect(true,filter:film).r,Protect(false,filter:film).r);

                    FillLinear(.18f,.18f,.18f);
                    Check("photo meter starts neutral",Protect(true,true).r,.18f);
                    FillLinear(8,8,8);
                    Check("photo meter holds across added samples",Protect(true,true,still:true).r,
                        .65f+(8-.65f)/(1+(8-.65f)/.35f),.015f);
                    float adaptedPhoto=Protect(true,true).r;
                    if(adaptedPhoto<.41f || adaptedPhoto>.69f)
                        throw new Exception("Photo exposure did not react to a bright frame: "+adaptedPhoto);
                    for(int i=0;i<12;i++) adaptedPhoto=Protect(true,true).r;
                    Check("photo exposure holds on bright scene",adaptedPhoto,.42f,.015f);
                    FillLinear(.18f,.18f,.18f);
                    for(int y=H/2-2;y<H/2+2;y++) for(int x=W/2-3;x<W/2+3;x++)
                        chart.SetPixel(x,y,new Color(DisplayValue(32),DisplayValue(32),DisplayValue(32),1));
                    chart.Apply();
                    Graphics.Blit(chart,input);
                    Protect(true);
                    foreach (int x in new[]{ W/4, W/2-6, W/2+6, W*3/4 })
                    {
                        pixel.ReadPixels(new Rect(x,H/2,1,1),0,0,false);
                        float raw=pixel.GetPixel(0,0).r;
                        Check("exposure adds no solar veil at "+x,Gamma?Linear(raw):raw,.18f,.003f);
                    }
                    for(int i=0;i<15;i++) Protect(true,true);
                    pixel.ReadPixels(new Rect(W/4,H/4,1,1),0,0,false);
                    Check("photo meter ignores a small lamp",Gamma?Linear(pixel.GetPixel(0,0).r):pixel.GetPixel(0,0).r,.18f);
                    Debug.Log("[ReCamTest] SDR highlight rolloff, HDR passthrough, profile curves and photo exposure passed");
                }
                // A jump in blue moves the lookup across many adjacent tiles of
                // the packed LUT. The same input must grade identically even if
                // the player forces anisotropy on all eligible textures.
                var filtering=QualitySettings.anisotropicFiltering;
                try
                {
                    input.anisoLevel=0;
                    for(int y=0;y<H;y++) for(int x=0;x<W;x++)
                    {
                        float b=x/(W-1f);
                        chart.SetPixel(x,y,(y&1)==0 ? new Color(.012f,.11f,b,.75f) : new Color(.8f,.83f,.9f,.75f));
                    }
                    chart.Apply();
                    Graphics.Blit(chart,input);
                    Color[] GradeEdges(CamProfile profile,AnisotropicFiltering mode)
                    {
                        QualitySettings.anisotropicFiltering=mode;
                        using(var stage=new FinishPipeline(name=>Array.Find(shaders,s=>s.name==name),Find))
                        {
                            stage.Configure(profile,++revision,false,false,0);
                            stage.Render(input,output);
                            RenderTexture.active=output;
                            chart.ReadPixels(new Rect(0,0,W,H),0,0,false);
                            return chart.GetPixels();
                        }
                    }
                    foreach(string mode in new[]{"HighDefinitionRange","LowDefinitionRange","External"})
                    {
                        var profile=new CamProfile();
                        var grade=profile.Ensure("ColorGrading");
                        grade.Set("GradingMode",mode);
                        grade.Set("Tonemapper","Neutral");
                        grade.Set("Saturation",6);
                        grade.Set("Temperature",3);
                        grade.Set("Contrast",5);
                        grade.Set("ExternalLut","cube");
                        var reference=GradeEdges(profile,AnisotropicFiltering.Disable);
                        var forced=GradeEdges(profile,AnisotropicFiltering.ForceEnable);
                        float error=0;
                        for(int i=0;i<forced.Length;i++) for(int channel=0;channel<4;channel++)
                            error=Mathf.Max(error,Mathf.Abs(forced[i][channel]-reference[i][channel]));
                        Check("forced anisotropy at color edges "+mode,error,0,.002f);
                    }
                }
                finally { QualitySettings.anisotropicFiltering=filtering; }
                Debug.Log("[ReCamTest] TUFX color modes, LUT strips and 3D volume, curves, cache, mask and bloom passed ("+(report.Count-1)+" probes)");
            }
            finally
            {
                RenderTexture.active=old;
                Object.DestroyImmediate(chart); Object.DestroyImmediate(pixel);
                Object.DestroyImmediate(input); Object.DestroyImmediate(output);
                foreach(var t in map.Values) Object.DestroyImmediate(t);
                File.WriteAllLines(Path.Combine(root,"ColorChecks.tsv"),report);
            }
        }
    }
}
