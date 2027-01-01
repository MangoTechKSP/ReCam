using System;
using System.IO;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ReCam.EditorTools
{
    public static class ReflectionRenderChecks
    {
        const int W=640,H=352;
        static void Check(bool ok,string what)
        {
            if(!ok) throw new InvalidOperationException("Lens reflections: "+what);
        }

        public static void Run(Shader[] shaders,string root)
        {
            var before=RenderTexture.active;
            var input=new RenderTexture(W,H,0,RenderTextureFormat.ARGBHalf,RenderTextureReadWrite.Linear);
            var result=new RenderTexture(W,H,0,RenderTextureFormat.ARGBHalf,RenderTextureReadWrite.Linear);
            var chart=new Texture2D(W,H,TextureFormat.RGBAFloat,false,true);
            var data=new Color[W*H];
            var lens=new CameraSettings();
            using(var stage=new FinishPipeline(n=>Array.Find(shaders,s=>s.name==n),n=>null))
            try
            {
                void Fill(float c)
                {
                    var background=new Color(c,c,c,.63f);
                    for(int j=0;j<data.Length;j++) data[j]=background;
                }
                void Lamp(int x,int y,Color color,int r=5)
                {
                    for(int v=-r;v<=r;v++)
                    for(int u=-r;u<=r;u++)
                        if(v*v+u*u<=r*r) data[(y+v)*W+x+u]=color;
                }
                Color[] Capture(bool mirror=false)
                {
                    chart.SetPixels(data);
                    chart.Apply(false);
                    Graphics.Blit(chart,input);
                    stage.Configure(null,1,mirror,false,0,reflections:lens);
                    stage.Render(input,result);
                    RenderTexture.active=result;
                    chart.ReadPixels(new Rect(0,0,W,H),0,0);
                    return chart.GetPixels();
                }
                float Energy(Color[] pixels)
                {
                    double sum=0;
                    for(int i=0;i<data.Length;i++)
                    {
                        Color p=pixels[i];
                        if(float.IsNaN(p.r+p.g+p.b) || float.IsInfinity(p.r+p.g+p.b)) throw new Exception("Invalid flare pixel");
                        if(data[i].r==0) sum+=p.r+p.g+p.b;
                    }
                    return (float)sum;
                }

                Fill(0);
                Lamp(159,98,Color.white*30,0);
                Check(Energy(Capture())<.01f,"isolated hot pixel");
                Fill(4);
                var flat=Capture();
                foreach(var pixel in flat)
                    Check(Math.Abs(pixel.g-4)<.01f,"uniform bright sky");
                Fill(0);
                Lamp(158,95,Color.white);
                Check(Energy(Capture())<.01f,"SDR highlight");
                Fill(0);
                Lamp(158,95,new Color(6,4,2,.63f));
                var lit=Capture();
                Check(lit[95*W+209].b>.005f && lit[(H-95)*W+209].b<.001f,"horizontal streak and orientation");
                Check(lit[213*W+394].g>.001f,"opposite coated ghost");
                Check(Math.Abs(lit[12].a-.63f)<.001f,"preserve alpha");
                Check(Energy(Capture(true))<.01f,"reflector bypass");
                lens.FlareStrength=0;
                Check(Energy(Capture())<.01f,"zero gain");
                lens.FlareStrength=1;
                lens.Ghosts=0;
                Check(Capture()[213*W+394].g<.001f,"ghost control");
                lens.Ghosts=1;
                lens.Streaks=0;
                Check(Capture()[95*W+209].b<.001f,"streak control");
                lens.Halos=0;
                lens.Ghosts=0;
                Capture();
                Check(!stage.Active,"all channels disabled skips the effect");
                lens.Streaks=lens.Halos=lens.Ghosts=1;
                float low=float.MaxValue,high=0;
                for(int x=184;x<=200;x+=2)
                {
                    Fill(0);
                    Lamp(x,95,Color.white*4);
                    float value=Energy(Capture());
                    low=Mathf.Min(low,value);
                    high=Mathf.Max(high,value);
                }
                Debug.Log("[ReCamTest] Flare crossing range "+low+" to "+high);
                Check(low>1 && high<low*1.2f,"tile crossing stability");
                Fill(0);
                Check(Energy(Capture())<.01f,"no trails after occlusion");
                Fill(.045f);
                Lamp(158,95,new Color(7,4,2),6);
                Lamp(488,276,new Color(2,4,7),4);
                Capture();
                var preview=new Texture2D(W,H,TextureFormat.RGB24,false);
                try
                {
                    preview.ReadPixels(new Rect(0,0,W,H),0,0);
                    File.WriteAllBytes(Path.Combine(root,"Reflections.png"),preview.EncodeToPNG());
                }
                finally { Object.DestroyImmediate(preview); }
                Debug.Log("[ReCamTest] HDR reflections, motion, occlusion and isolated noise passed");
            }
            finally
            {
                RenderTexture.active=before;
                Object.DestroyImmediate(input);
                Object.DestroyImmediate(result);
                Object.DestroyImmediate(chart);
            }
        }
    }
}
