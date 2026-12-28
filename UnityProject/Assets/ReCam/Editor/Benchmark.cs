using System;
using System.Diagnostics;
using UnityEngine;
using Object = UnityEngine.Object;
using Debug = UnityEngine.Debug;

namespace ReCam.EditorTools
{
    internal static class Benchmark
    {
        public static void Run(Func<string,Shader> find, Texture2D chart)
        {
            var old=RenderTexture.active;
            var pixel=new Texture2D(1,1,TextureFormat.RGBAFloat,false,true);
            var source=new RenderTexture(3840,2160,24,RenderTextureFormat.ARGBHalf);
            var output=new RenderTexture(3840,2160,0,RenderTextureFormat.ARGBHalf);
            var p=new CamProfile();
            p.Ensure("ColorGrading").Set("Saturation",6);
            p.Ensure("Vignette").Set("Intensity",.25f);
            try
            {
                // A sparse distribution of isolated highlights, plus the broad white patch.
                for(int y=4;y<144;y+=25)
                    for(int x=5;x<256;x+=27) chart.SetPixel(x,y,Color.white*3);
                chart.Apply();
                Graphics.Blit(chart,source);
                // Use a real camera-style depth attachment. Synchronize once per batch,
                // never in the game's render path.
                var focus=new Material(find("Hidden/ReCam/Optics"));
                try
                {
                    RenderTexture.active=source;
                    GL.Clear(true,false,Color.clear,.5f);
                    RenderTexture.active=old;
                    focus.EnableKeyword("RECAM_DOF");
                    focus.SetTexture("_ReplayDepth",source,UnityEngine.Rendering.RenderTextureSubElement.Depth);
                    focus.SetVector("_ReplayClip",new Vector4(.0015f,-.001f,0,0));
                    focus.SetVector("_Lens",new Vector4(1,1,1000,0));
                    // Rotate the order so warm-up and clock changes do not favour the last mode.
                    var samples=new[]{new double[9],new double[9],new double[9],new double[9],new double[9]};
                    var sensor=new CameraSettings { Sensor=4, Iso=3200 };
                    for(int k=-2;k<9;k++)
                        for(int step=0;step<samples.Length;step++)
                        {
                            int mode=(step+k+samples.Length)%samples.Length;
                            sensor.SensorNoise=mode==4;
                            SensorNoiseModel.Bind(focus,sensor,0,1f);
                            focus.SetVector("_FocusTrim",new Vector4(mode==2 || mode==4?.6f:mode==3?11:0,.5f,0,0));
                            var clock=Stopwatch.StartNew();
                            for(int j=0;j<16;j++)
                            {
                                if(mode==0) Graphics.Blit(source,output);
                                else
                                {
                                    if(mode==4) SensorNoiseModel.Bind(focus,sensor,j,1f);
                                    LensSampling.Blit(source,output,focus,mode==3);
                                }
                            }
                            RenderTexture.active=output;
                            pixel.ReadPixels(new Rect(0,0,1,1),0,0,false);
                            clock.Stop();
                            if(k>=0) samples[mode][k]=clock.Elapsed.TotalMilliseconds/16;
                        }
                    double Median(int mode)
                    {
                        Array.Sort(samples[mode]);
                        return samples[mode][4];
                    }
                    Debug.Log("[ReCamTest] UHD HDR focus batch ms/frame, copy="+Median(0).ToString("F4")+
                        " sharp="+Median(1).ToString("F4")+" fine="+Median(2).ToString("F4")+" wide="+Median(3).ToString("F4")+
                        " fine+sensor="+Median(4).ToString("F4")+" noiseDiff="+(Median(4)-Median(2)).ToString("F4"));
                }
                finally { Object.DestroyImmediate(focus); }
                using(var finish=new FinishPipeline(find,name=>null))
                using(var glints=new HighlightGlints(find))
                {
                    finish.Configure(p,0,false,false,0);
                    var watch=new Stopwatch();
                    const int batch=32;
                    // The editor runs the entire benchmark in one Unity frame.
                    // Advance each simulated exposure so the timed loop measures
                    // detection and scattering instead of same-frame reuse.
                    int exposure=0;
                    var baseline=new double[5]; var extra=new double[5];
                    for(int i=-2;i<10;i++)
                    {
                        bool on=i%2!=0;
                        watch.Restart();
                        for(int j=0;j<batch;j++)
                            finish.Render(source,output,on?glints.Render(source,8,1.5f,1,++exposure):null);
                        RenderTexture.active=output;
                        pixel.ReadPixels(new Rect(0,0,1,1),0,0,false);
                        watch.Stop();
                        if(i>=0) (on?extra:baseline)[i/2]=watch.Elapsed.TotalMilliseconds/batch;
                    }
                    Array.Sort(baseline);
                    Array.Sort(extra);
                    Debug.Log("[ReCamTest] 4K HDR 32-blit batch median ms/frame: grade+vignette="+baseline[2].ToString("F4")+
                        " with-glints="+extra[2].ToString("F4")+" diff="+(extra[2]-baseline[2]).ToString("F4"));
                }
            }
            finally
            {
                RenderTexture.active=old;
                Object.DestroyImmediate(pixel); Object.DestroyImmediate(source); Object.DestroyImmediate(output);
            }
        }
    }
}
