using System;
using UnityEngine;

namespace ReCam
{
    internal sealed class FinishPipeline : IDisposable
    {
        readonly Func<string,Shader> shader;
        readonly Func<string,Texture> texture;
        readonly Material draw;
        readonly RenderTexture[] levels=new RenderTexture[9];
        readonly RenderTexture[] ev=new RenderTexture[2];
        GradeLut grade;
        LensReflections reflectionsPass;
        float captureGain;
        CameraSettings reflectionLens;
        bool metering, fixedEV, fresh, fast, constantLight, reuseExposure;
        bool sceneMeter, photoMeter, meterBeforeLens, protectHighlights, protectBeforeGrade;
        float brightTime=-1, darkTime=-1;
        float dirtAspect, lastSharpness, lastLight, lastKey;
        int current, steps;
        CamProfile last;
        int lastRevision=-1;
        bool lastMirror,lastAtmosphere;
        bool active;
        public bool Active => active || reflectionLens!=null || protectHighlights || protectBeforeGrade;
        internal int GradeBakes => grade?.BakeCount ?? 0;

        internal FinishPipeline(Func<string,Shader> find,Func<string,Texture> lookup)
        {
            shader=find;
            texture=lookup;
            draw=new Material(find("Hidden/ReCam/Finish")) { hideFlags=HideFlags.HideAndDontSave };
        }

        Texture Read(CamEffect effect,string field)
        {
            string url=effect?.Text(field);
            return string.IsNullOrEmpty(url)?null:texture(url);
        }

        public void Configure(CamProfile profile,int revision,bool mirror,bool atmosphere,float sharpness,
            CameraSettings lensSettings=null,CameraSettings reflections=null,bool sdrHighlights=false,bool meterPhoto=false)
        {
            captureGain=reflections!=null && lensSettings!=null ? lensSettings.LinearGain : 1;
            reflectionLens=mirror || reflections==null || !reflections.Reflections ? null : reflections;
            float bright=lensSettings?.BrightTime ?? -1, dark=lensSettings?.DarkTime ?? -1;
            bool changed=last!=profile;
            bool meterChanged=photoMeter!=meterPhoto;
            photoMeter=meterPhoto;
            meterBeforeLens=lensSettings!=null;
            if (profile==last && revision==lastRevision && lastMirror==mirror && lastAtmosphere==atmosphere &&
                lastSharpness==sharpness && brightTime==bright && darkTime==dark && !meterChanged &&
                (grade==null || grade.Ready))
            {
                ConfigureHighlights(sdrHighlights);
                return;
            }
            bool lensChanged=(brightTime<0)!=(bright<0);
            brightTime=bright;
            darkTime=dark;
            last=profile; lastRevision=revision; lastMirror=mirror; lastAtmosphere=atmosphere;
            var b=profile?.Get("Bloom");
            var ca=mirror?null:profile?.Get("ChromaticAberration");
            var v=profile?.Get("Vignette");
            var g=profile?.Get("Grain");
            var lens=profile?.Get("LensDistortion");
            var meter=profile?.Get("AutoExposure");
            var cg=profile?.Get("ColorGrading");
            var scatter=atmosphere?null:profile?.Get("Scattering");
            draw.SetFloat("_Sharpness",lastSharpness=sharpness);
            float airlight=scatter?.Float("Exposure",1)??0;
            draw.SetVector("_Airlight",new Vector4(airlight,.5f,scatter!=null && scatter.Bool("DoWhiteBalance",true)?1:0,0));
            if (cg!=null)
            {
                if (grade==null) grade=new GradeLut(shader("Hidden/ReCam/Grade"));
                draw.SetTexture("_Lut",grade.Bake(cg,texture));
            }
            else if (grade!=null) { grade.Dispose(); grade=null; }
            draw.SetFloat("_Grade",grade==null?0:grade.DisplayDomain?2:1);
            ConfigureHighlights(sdrHighlights);

            var warp=lens==null?new Vector4(0,0,0,1):new Vector4(
                Mathf.Clamp(lens.Float("Intensity"),-100,100)*.011f,lens.Float("IntensityX",1),
                lens.Float("IntensityY",1),1/Mathf.Max(.01f,lens.Float("Scale",1)));
            draw.SetVector("_Warp",warp);
            draw.SetVector("_Offset",lens==null?Vector4.zero:new Vector4(lens.Float("CenterX"),lens.Float("CenterY"),0,0));
            float fringe=ca?.Float("Intensity")??0;
            var lut=fringe>0?Read(ca,"SpectralLut"):null;
            draw.SetTexture("_Spectrum",lut);
            draw.SetVector("_Fringe",ca==null?Vector4.zero:new Vector4(
                fringe*.10f,ca.Bool("FastMode")?1:0,lut?1:0,lut ? .5f/lut.width : 0));
            float grain=g?.Float("Intensity")??0;
            draw.SetVector("_Grain",g==null?Vector4.zero:new Vector4(grain*.25f,
                Mathf.Max(g.Float("Size",1),.1f),g.Float("LumContrib",.8f),g.Bool("Colored",true)?1:0));
            bool masked=string.Equals(v?.Text("Mode"),"Masked",StringComparison.OrdinalIgnoreCase);
            var mask=masked && v.Float("Opacity",1)>0?Read(v,"Mask"):null;
            draw.SetTexture("_Mask",mask);
            if (v!=null)
            {
                Vector4 center=v.Vector("Center",new Vector4(.5f,.5f,0,0));
                center.z=v.Bool("Rounded")?1:0;
                draw.SetVector("_VCenter",center);
                draw.SetVector("_VColor",v.Vector("Color",Vector4.zero));
            }
            var vignette=v==null?Vector4.zero:new Vector4(masked?0:v.Float("Intensity")*3,
                Mathf.Max(.01f,v.Float("Smoothness",.2f)*5),Mathf.Lerp(5,1,v.Float("Roundness",1)),
                mask?Mathf.Clamp01(v.Float("Opacity",1)):0);
            draw.SetVector("_Vignette",vignette);

            steps=0; dirtAspect=0;
            Vector4 bloom=Vector4.zero;
            if (b!=null && b.Float("Intensity")>0)
            {
                bloom=b.Vector("Color",Vector4.one);
                bloom.w=Mathf.Pow(2, Mathf.Min(40,b.Float("Intensity"))*.1f)-1;
                fast=b.Bool("FastMode");
                float diffusion=Mathf.Clamp(b.Float("Diffusion",7),1,20);
                steps=Mathf.Clamp(Mathf.CeilToInt(diffusion*.63f)+(fast?0:1),1,levels.Length);
                float ratio=Mathf.Clamp(b.Float("AnamorphicRatio"),-1,1);
                draw.SetVector("_Stretch",new Vector4(1+Mathf.Max(0,ratio)*2,1-Mathf.Min(0,ratio)*2,0,0));
                // Profiles use gamma-space thresholds. The downsample pyramid is linear.
                float threshold=Mathf.GammaToLinearSpace(Mathf.Clamp(b.Float("Threshold",1),0,128));
                float high=Mathf.Min(65472,Mathf.GammaToLinearSpace(Mathf.Clamp(b.Float("Clamp",65472),0,65472)));
                draw.SetVector("_Prefilter",new Vector4(threshold,threshold*Mathf.Clamp01(b.Float("SoftKnee",.5f)),high,0));
                draw.SetFloat("_Spread",Mathf.Lerp(.4f,.93f,diffusion/20));
                var dirt=Read(b,"DirtTexture");
                draw.SetTexture("_Dirt",dirt);
                if (dirt) dirtAspect=dirt.width/(float)dirt.height;
                draw.SetFloat("_DirtPower",dirt?b.Float("DirtIntensity"):0);
            }
            draw.SetVector("_Bloom",bloom);

            // Keep a pending reset through multiple edits before the next render.
            bool useScene=meterPhoto || (meter==null && (bright>0 || dark>0));
            fresh |= changed || meterChanged || lensChanged || !metering || sceneMeter!=useScene;
            sceneMeter=useScene;
            metering=meter!=null || sceneMeter;
            draw.SetFloat("_UseExposure",metering?1:0);
            if (sceneMeter)
            {
                // Photo AE can hold its correction on a bright scene. The
                // manual response only compensates while the light changes.
                constantLight=reuseExposure=fixedEV=false;
                draw.SetVector("_Meter",new Vector4(0,0,0,meterPhoto?2:1));
            }
            else if (meter!=null)
            {
                Vector4 bounds=meter.Vector("Filtering",new Vector4(50,95,0,0))*.01f;
                float a=meter.Float("MinLuminance"),z=meter.Float("MaxLuminance");
                float key=meter.Float("KeyValue",1);
                constantLight=a==z;
                reuseExposure &= constantLight && !fresh && a==lastLight && key==lastKey;
                lastLight=a;
                lastKey=key;
                float bottom=Mathf.Clamp(Mathf.Min(bounds.x,bounds.y),0,.99f);
                draw.SetVector("_Lum",new Vector4(bottom,Mathf.Clamp(Mathf.Max(bounds.x,bounds.y),bottom+.01f,1),
                    Mathf.Min(a,z),Mathf.Max(a,z)));
                draw.SetVector("_Meter",new Vector4(key,meter.Float("SpeedUp",2),meter.Float("SpeedDown",1),0));
                fixedEV=string.Equals(meter.Text("EyeAdaption"),"Fixed",StringComparison.OrdinalIgnoreCase);
            }
            else draw.SetTexture("_EV",Texture2D.whiteTexture);

            bool distorted=warp.w!=1 || (warp.x!=0 && (warp.y!=0 || warp.z!=0));
            active=steps>0 || fringe>0 || vignette.x>0 || vignette.w>0 || grain>0 || distorted ||
                metering || grade!=null || airlight>0 || sharpness>0;
        }

        void ConfigureHighlights(bool enabled)
        {
            // An LDR LUT needs the detail before its input clamp. A profile
            // with a filmic curve or an external LUT owns its display mapping.
            protectBeforeGrade=enabled && grade!=null && grade.DisplayDomain;
            protectHighlights=enabled && !protectBeforeGrade && (grade==null || !grade.MapsHighlights);
        }

        void Measure(RenderTexture src,float elapsed)
        {
            if (!ev[0])
            {
                // Red carries linear gain. Green stores the scene meter in stops.
                for(int i=0;i<2;i++) ev[i]=new RenderTexture(1,1,0,RenderTextureFormat.ARGBFloat,RenderTextureReadWrite.Linear)
                    { hideFlags=HideFlags.HideAndDontSave };
                fresh=true;
            }
            fresh |= !ev[current].IsCreated();
            if (!fresh && reuseExposure) return;
            // Equal bounds make the target independent of the image. A change
            // in progressive mode still needs the previous 1x1 exposure.
            var bins=constantLight || sceneMeter?null:RenderTexture.GetTemporary(48,1,0,RenderTextureFormat.RFloat,RenderTextureReadWrite.Linear);
            try
            {
                draw.SetTexture("_EV",fresh?(Texture)Texture2D.whiteTexture:ev[current]);
                draw.SetVector("_TimeStep",new Vector4(Mathf.Max(0,elapsed),fresh||fixedEV?1:0,brightTime,darkTime));
                if (bins) Graphics.Blit(src,bins,draw,4);
                Graphics.Blit(bins?bins:src,ev[1-current],draw,5);
                current=1-current;
                draw.SetTexture("_EV",ev[current]);
                reuseExposure=constantLight && (fresh || fixedEV);
                fresh=false;
            }
            finally { if (bins) RenderTexture.ReleaseTemporary(bins); }
        }

        static RenderTexture Temp(int width,int height)
        {
            var rt=RenderTexture.GetTemporary(width,height,0,RenderTextureFormat.ARGBHalf,RenderTextureReadWrite.Linear);
            rt.filterMode=FilterMode.Bilinear;
            rt.wrapMode=TextureWrapMode.Clamp;
            return rt;
        }

        public void Render(RenderTexture source,RenderTexture destination,Texture water=null,bool stillSample=false,
            RenderTexture scene=null,float elapsed=-1)
        {
            if (!Active && !water) { Graphics.Blit(source,destination); return; }
            draw.SetFloat("_WetLens",water?1:0);
            draw.SetFloat("_HighlightShoulder",protectBeforeGrade?2:protectHighlights?1:0);
            if(water) draw.SetTexture("_DropsMap",water);
            if (metering && (!stillSample || fresh || !ev[current] || !ev[current].IsCreated()))
                Measure((sceneMeter || meterBeforeLens) && scene ? scene : source,elapsed<0 ? Time.unscaledDeltaTime : elapsed);
            draw.SetFloat("_Seed",Time.frameCount%4096);
            RenderTexture images=null;
            try
            {
                if (reflectionLens!=null)
                {
                    if(reflectionsPass==null) reflectionsPass=new LensReflections(shader("Hidden/ReCam/Reflections"));
                    images=Temp((source.width+1)/2,(source.height+1)/2);
                    reflectionsPass.Render(scene?scene:source,images,metering?(Texture)ev[current]:Texture2D.whiteTexture,
                        reflectionLens,scene ? captureGain : 1);
                    draw.SetTexture("_Reflections",images);
                }
                draw.SetFloat("_HasReflections",images?1:0);
                if (steps>0)
                {
                    int w=source.width,h=source.height,count=0;
                    if(dirtAspect>0)
                    {
                        float ratio=w/(h*dirtAspect);
                        draw.SetVector("_DirtScale",new Vector4(Mathf.Min(1,ratio),Mathf.Min(1,1/ratio),0,0));
                    }
                    if (fast) { w/=2; h/=2; }
                    do
                    {
                        w=Mathf.Max(1,w/2); h=Mathf.Max(1,h/2);
                        var rt=levels[count]=Temp(w,h);
                        Graphics.Blit(count==0?source:levels[count-1],rt,draw,count==0?1:2);
                        count++;
                    } while (count<steps && w>2 && h>2);
                    for(int i=count-2;i>=0;i--)
                    {
                        // Blend the smaller level into the existing larger one.
                        Graphics.Blit(levels[i+1],levels[i],draw,3);
                        RenderTexture.ReleaseTemporary(levels[i+1]); levels[i+1]=null;
                    }
                    draw.SetTexture("_Glare",levels[0]);
                }
                Graphics.Blit(source,destination,draw,0);
            }
            finally
            {
                if(images)
                {
                    draw.SetTexture("_Reflections",null);
                    RenderTexture.ReleaseTemporary(images);
                }
                for(int i=0;i<steps;i++) if (levels[i])
                {
                    RenderTexture.ReleaseTemporary(levels[i]);
                    levels[i]=null;
                }
                if (steps>0) draw.SetTexture("_Glare",null);
            }
        }

        public void Dispose()
        {
            foreach (var rt in ev) if(rt) { rt.Release(); GradeLut.Release(rt); }
            reflectionsPass?.Dispose();
            grade?.Dispose();
            GradeLut.Release(draw);
        }
    }
}
