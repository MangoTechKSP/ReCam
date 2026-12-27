using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using UnityEngine;
using Object=UnityEngine.Object;

namespace ReCam.EditorTools
{
    // The probe and plates go through the same optics pass as the mod, with a unity
    // exposure multiplier. All statistics use the floating-point output before display.
    public static class SensorRenderChecks
    {
        const int W=384, H=224, Seed=1709;
        const float Gray=.18f;
        static readonly CultureInfo Inv=CultureInfo.InvariantCulture;
        static readonly string[] Models={"Full frame","APS-C","MFT","One inch","Phone 1/1.3","Phone 1/2.55",
            "Medium format","Cooled APS-C"};
        struct Reading
        {
            internal double Mean, Sigma;
            internal Color[] Pixels;
        }

        static void Check(bool valid,string label)
        {
            if(!valid) throw new InvalidOperationException("[ReCamTest] Sensor "+label);
        }

        static Reading Statistics(Color[] frame)
        {
            double mean=0,sum=0;
            for(int i=0;i<frame.Length;i++)
            {
                Color p=frame[i];
                if(!(Math.Abs(p.r)<=65504 && Math.Abs(p.g)<=65504 && Math.Abs(p.b)<=65504 && Math.Abs(p.a-.375f)<.00001f))
                    throw new InvalidDataException("Sensor non-finite or alpha error at "+i+": "+p);
                double d=p.g-mean;
                mean+=d/(i+1);
                sum+=d*(p.g-mean);
            }
            return new Reading { Mean=mean, Sigma=Math.Sqrt(sum/(frame.Length-1)), Pixels=frame };
        }

        static double Change(Reading a,Reading b)
        {
            double sum=0;
            for(int i=0;i<a.Pixels.Length;i++)
            {
                Color delta=a.Pixels[i]-b.Pixels[i];
                sum+=Math.Abs(delta.r)+Math.Abs(delta.g)+Math.Abs(delta.b);
            }
            return sum/(3*a.Pixels.Length);
        }

        static CameraSettings Settings(int format,int iso,bool cooled=false,bool enabled=true,bool longShot=false) =>
            new CameraSettings { Sensor=format, Iso=iso, SensorNoise=enabled, NoiseStrength=1, Cooling=cooled,
                Temperature=-15, Integration=longShot?30:0, ShutterSpeed=500 };

        public static void Run(Shader[] shaders,string root)
        {
            var shader=Array.Find(shaders,s=>s.name=="Hidden/ReCam/Optics");
            if(!shader) throw new InvalidOperationException("Missing optics shader");
            var active=RenderTexture.active;
            var m=new Material(shader);
            var src=new Texture2D(W,H,TextureFormat.RGBAFloat,false,true){filterMode=FilterMode.Point};
            var read=new Texture2D(W,H,TextureFormat.RGBAFloat,false,true);
            var rt=RenderTexture.GetTemporary(W,H,0,RenderTextureFormat.ARGBFloat,RenderTextureReadWrite.Linear);
            var pair=new Texture2D(2,2,TextureFormat.RGBA32,false,true);
            var page=new Texture2D(PageWidth,PageHeight,TextureFormat.RGBA32,false,true);
            var log=new List<string> { "sample\tsensor\tISO\tseconds\tcooling\tnoise\tseed\tgamma\tgreen_mean\tgreen_stddev\tpixels" };
            try
            {
                m.SetVector("_Lens",new Vector4(1,0,100,0));
                var input=new Color[W*H];
                void Fill(float level)
                {
                    var value=new Color(level,level,level,.375f);
                    for(int i=0;i<input.Length;i++) input[i]=value;
                    src.SetPixels(input); src.Apply(false,false);
                }
                Reading Sample(CameraSettings s,string tag,int seed=Seed,bool gamma=false,bool expose=false)
                {
                    // Legacy plates feed the shader an already exposed output gray.
                    float scale=expose?s.LinearGain:1;
                    m.SetVector("_Lens",new Vector4(scale,0,100,0));
                    m.SetFloat("_LensGamma",gamma?1:0);
                    SensorNoiseModel.Bind(m,s,seed,s.LinearGain);
                    Graphics.Blit(src,rt,m,0);
                    RenderTexture.active=rt;
                    read.ReadPixels(new Rect(0,0,W,H),0,0,false);
                    RenderTexture.active=active;
                    var stats=Statistics(read.GetPixels());
                    string label=s.Sensor==7 || s.Cooling ? s.Temperature.ToString("0",Inv)+" C" : "ambient";
                    float seconds=s.Integration>0?s.Integration:1/s.ShutterSpeed;
                    log.Add(FormattableString.Invariant($"{tag}\t{Models[s.Sensor]}\t{s.Iso}\t{seconds:R}\t{label}\t{s.SensorNoise}\t{seed}\t{gamma}\t{stats.Mean:R}\t{stats.Sigma:R}\t{input.Length}"));
                    return stats;
                }

                var low=Settings(0,100);
                var high=Settings(0,3200);
                var small=Settings(4,3200);
                var off=Settings(1,6400,false,false,true);
                var ambient=Settings(1,6400,false,true,true);
                var cooled=Settings(1,6400,true,true,true);
                Fill(Gray);
                var iris=Settings(0,100);
                foreach(bool compensated in new[]{false,true})
                foreach(float aperture in new[]{2.8f,5.6f,11.2f,22.4f})
                {
                    iris.AutoExposure=compensated;
                    iris.Aperture=aperture;
                    var patch=Sample(iris,(compensated?"locked":"manual")+" f/"+aperture.ToString(Inv),expose:true);
                    double light=Math.Pow(5.6/aperture,2);
                    double electrons=Gray*65000*light;
                    double rms=Math.Sqrt(electrons+4+.12/500)/electrons;
                    Check(Math.Abs(patch.Mean/(Gray*(compensated?1:light))-1)<.002,"aperture brightness");
                    Check(Math.Abs(patch.Sigma/patch.Mean/rms-1)<.04,"aperture relative noise");
                }
                iris.AutoExposure=false;
                iris.Aperture=11.2f;
                iris.SensorNoise=false;
                foreach(float level in new[]{.001f,Gray,6f})
                {
                    Fill(Mathf.LinearToGammaSpace(level));
                    var patch=Sample(iris,"gamma f/11.2",gamma:true,expose:true);
                    Check(Math.Abs(patch.Mean/Mathf.LinearToGammaSpace(level*.25f)-1)<.002,"gamma exposure "+level);
                }
                Fill(Mathf.LinearToGammaSpace(Gray));
                iris.SensorNoise=true;
                var noisy=Sample(iris,"gamma noisy f/11.2",gamma:true,expose:true);
                Check(Math.Abs(noisy.Mean/Mathf.LinearToGammaSpace(Gray*.25f)-1)<.002 && noisy.Sigma>0,"gamma noise");
                Debug.Log("[ReCamTest] Aperture manual and compensated light, noise and gamma passed");
                Fill(Gray);
                Reading clean=Sample(off,"18% gray");
                Check(Math.Abs(clean.Mean-Gray)<.000001 && clean.Sigma<.000001,"disabled path modifies gray");
                Reading iso100=Sample(low,"18% gray");
                Reading iso3200=Sample(high,"18% gray");
                Reading same=Sample(high,"repeat");
                Reading next=Sample(high,"next",Seed+1);
                Check(Change(iso3200,same)<1e-8,"fixed seed must be reproducible");
                Check(Change(iso3200,next)>1e-6,"seed has no effect");
                Check(iso100.Sigma>0 && iso3200.Sigma>iso100.Sigma,"ISO does not increase noise");
                // The FF model has 65,000 e- per unit at base gain and 2 e- read noise.
                // Check absolute variance on gray rather than only checking its ordering.
                double gain=32.0/65000;
                double expected=Math.Sqrt(Gray*gain+(4+.12/500)*gain*gain);
                Check(Math.Abs(iso3200.Sigma/expected-1)<.04,"full-frame variance scale");
                Check(Math.Abs(iso100.Mean-Gray)<.005 && Math.Abs(iso3200.Mean-Gray)<.01,"gray level drift");
                Reading phone=Sample(small,"18% gray");
                Check(phone.Sigma>iso3200.Sigma,"smaller sensor did not raise noise");
                for(int i=1;i<Models.Length;i++)
                {
                    if(i==4) continue;
                    var sample=Sample(Settings(i,3200),"18% gray");
                    Check(sample.Sigma>0,"unexpected zero variance for "+Models[i]);
                }
                Reading coldGray=Sample(cooled,"18% gray");
                Fill(0);
                Reading reference=Sample(off,"dark");
                Reading warm=Sample(ambient,"dark");
                Reading cold=Sample(cooled,"dark");
                Check(reference.Sigma<1e-7 && Math.Abs(reference.Mean)<1e-7,"dark bypass");
                Check(warm.Sigma>cold.Sigma && cold.Sigma>0,"thermal contrast "+warm.Sigma+" / "+cold.Sigma);
                // Identical draw and clipping on a dark frame make the sigma ratio
                // independent of the innovation distribution.
                double thermalRatio=Math.Sqrt((4+30*.24*Math.Pow(2,-40.0/6))/(4+30*.24));
                Check(Math.Abs(cold.Sigma/warm.Sigma-thermalRatio)<.01,"dark current temperature law");
                Check(coldGray.Sigma>cold.Sigma,"cooling removed photon noise");
                var astro=Sample(Settings(7,6400,false,true,true),"dark");
                Check(astro.Sigma<warm.Sigma,"astronomy sensor cooling");
                Fill(3.5f);
                var bright=Sample(high,"HDR");
                Check(bright.Mean>2 && bright.Sigma>0,"HDR clipping");
                var bypass=Sample(off,"HDR bypass");
                Check(Math.Abs(bypass.Mean-3.5)<.00001 && bypass.Sigma<.00001,"post-noise disable");
                Fill(Mathf.LinearToGammaSpace(Gray));
                var encoded=Sample(high,"sRGB gray",Seed,true);
                Check(encoded.Sigma>0 && Math.Abs(encoded.Mean-Mathf.LinearToGammaSpace(Gray))<.025,"sRGB mean");

                Check(pair.LoadImage(File.ReadAllBytes(Path.Combine(root,"StudioViews.png"))) &&
                    pair.width==1920 && pair.height==540,"requires StudioViews first");
                void Scene(bool shadow)
                {
                    var patch=pair.GetPixels(220,188,W,H);
                    float light=shadow?1f/32:1;
                    for(int i=0;i<patch.Length;i++)
                    {
                        Color c=patch[i].linear*light;
                        c.a=.375f;
                        patch[i]=c;
                    }
                    src.SetPixels(patch); src.Apply(false,false);
                }
                Header(page);
                Scene(false);
                Panel(page,0,"FULL FRAME","ISO 100",Sample(low,"daylight crop"),iso100);
                Panel(page,1,"FULL FRAME","ISO 3200",Sample(high,"daylight crop"),iso3200);
                Panel(page,2,"PHONE 1/1.3","ISO 3200",Sample(small,"daylight crop"),phone);
                Scene(true);
                Panel(page,3,"APS-C","NOISE OFF",Sample(off,"shadow crop"),reference);
                Panel(page,4,"APS-C","AMBIENT",Sample(ambient,"shadow crop"),warm);
                Panel(page,5,"APS-C","COOLED -15 C",Sample(cooled,"shadow crop"),cold);
                page.Apply(false,false);
                File.WriteAllBytes(Path.Combine(root,"SensorViews.png"),page.EncodeToPNG());
                Debug.Log(FormattableString.Invariant($"[ReCamTest] Sensor GPU 8 formats, seed, alpha, HDR, sRGB and cooling passed. Green sigma FF100={iso100.Sigma:F6}, FF3200={iso3200.Sigma:F6}, phone3200={phone.Sigma:F6}, dark ambient={warm.Sigma:F6}, cooled={cold.Sigma:F6}"));
            }
            finally
            {
                RenderTexture.active=active;
                RenderTexture.ReleaseTemporary(rt);
                foreach(var o in new Object[]{m,src,read,pair,page}) Object.DestroyImmediate(o);
                File.WriteAllLines(Path.Combine(root,"SensorChecks.tsv"),log);
            }
        }

        // A two-times point crop reveals the shader output without modifying its amplitude.
        // The lower strip of each tile is a real flat-field capture at the same settings.
        const int PageWidth=1536,PageHeight=1112,Pad=24,Width=480;
        static readonly Color32 Base=new Color32(11,18,27,255),Card=new Color32(23,34,47,255),
            White=new Color32(232,242,248,255),Silver=new Color32(153,177,196,255),
            Mint=new Color32(103,228,204,255),Gold=new Color32(255,179,111,255);
        static void Box(Texture2D page,int x,int top,int width,int height,Color32 color)
        {
            var row=new Color32[width];
            for(int i=0;i<width;i++) row[i]=color;
            for(int i=0;i<height;i++) page.SetPixels32(x,PageHeight-1-top-i,width,1,row);
        }
        static void Header(Texture2D page)
        {
            Box(page,0,0,PageWidth,PageHeight,Base);
            Box(page,Pad,25,6,30,Mint);
            Text(page,48,26,"SENSOR RESPONSE",4,White);
            Text(page,PageWidth-Pad,32,"RECAM    /    GPU CAPTURE",2,Mint,true);
            Box(page,Pad,80,PageWidth-2*Pad,1,Card);
            Text(page,Pad,108,"01",3,Gold);
            Text(page,86,108,"FORMAT AND ISO",3,White);
            Text(page,PageWidth-Pad,112,"1/500 S    /    FIXED BRIGHTNESS    /    18% GRAY TEST",2,Silver,true);
            Text(page,Pad,577,"02",3,Gold);
            Text(page,86,577,"SENSOR COOLING",3,White);
            Text(page,PageWidth-Pad,581,"30 S    /    ISO 6400    /    DARK FRAME TEST",2,Silver,true);
            Box(page,Pad,1045,PageWidth-2*Pad,1,Card);
            Text(page,Pad,1071,"2X DETAIL   /   NO NOISE BOOST",2,Mint);
            Text(page,PageWidth-Pad,1071,"SD = GREEN CHANNEL STANDARD DEVIATION IN LINEAR LIGHT",2,Silver,true);
        }
        static void Panel(Texture2D page,int n,string title,string label,Reading shot,Reading flat)
        {
            int x=Pad+n%3*(Width+Pad), top=n<3?152:621;
            Box(page,x,top,Width,392,Card);
            Text(page,x+16,top+16,title,2,White);
            Text(page,x+Width-16,top+16,label,2,n==4?Gold:Mint,true);
            const int h=264,band=36;
            var pixels=new Color32[Width*h];
            for(int y=0;y<h;y++) for(int j=0;j<Width;j++)
                pixels[y*Width+j]=shot.Pixels[(y/2+62)*W+70+j/2].gamma;
            page.SetPixels32(x,PageHeight-top-45-h,Width,h,pixels);
            var row=new Color32[Width*band];
            for(int y=0;y<band;y++) for(int j=0;j<Width;j++)
                row[y*Width+j]=flat.Pixels[(y/2+62)*W+70+j/2].gamma;
            page.SetPixels32(x,PageHeight-top-313-band,Width,band,row);
            Text(page,x+16,top+363,n<3?"18% GRAY":"DARK FRAME",2,Silver);
            Text(page,x+Width-16,top+363,"SD  "+flat.Sigma.ToString("0.000000",Inv),2,White,true);
        }

        // Match the pixel labels in the other editor optics sheets. No fonts or platform UI needed.
        const string Letters="0123456789.ABCDEFGHIJKLMNOPQRSTUVWXYZ/%-=";
        static readonly string[] Glyphs={"7CAA92AA7C","0042FE4000","C4A292928C","448292926C","302824FE20",
            "4E8A8A8A72","7C92929264","02E2120A06","6C9292926C","4C9292927C","00C0C00000",
            "FC121212FC","FE9292926C","7C82828244","FE82824438","FE92929282","FE12121202","7C82829274",
            "FE101010FE","0082FE8200","4080827E02","FE10284482","FE80808080","FE040804FE","FE081020FE",
            "7C8282827C","FE1212120C","7C82A242BC","FE1232528C","4C92929264","0202FE0202","7E8080807E",
            "3E4080403E","7E8070807E","C6281028C6","0608F00806","C2A2928A86","8040201008","8C4C103262",
            "1010101010","2828282828"};
        static void Text(Texture2D sheet,int x,int top,string value,int scale,Color32 ink,bool right=false)
        {
            int advance=scale*6+1;
            if(right) x-=advance*value.Length-scale;
            for(int i=0;i<value.Length;i++)
            {
                int slot=Letters.IndexOf(value[i]);
                if(slot<0) continue;
                for(int col=0;col<5;col++)
                {
                    int bits=Convert.ToInt32(Glyphs[slot].Substring(2*col,2),16);
                    for(int r=0;r<7;r++) if((bits&(2<<r))!=0)
                        for(int v=0;v<scale;v++) for(int u=0;u<scale;u++)
                            sheet.SetPixel(x+i*advance+col*scale+u,PageHeight-1-top-r*scale-v,ink);
                }
            }
        }
    }
}
