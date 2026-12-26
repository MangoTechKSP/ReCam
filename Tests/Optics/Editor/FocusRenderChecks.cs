using System;
using System.IO;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ReCam.EditorTools
{
    // Six exposures of one stationary subject. Only lens, atmosphere and exposure
    // parameters change. The launch image comes from StageDemoRenderChecks.
    public static class FocusRenderChecks
    {
        const int W=960,H=540,Crop=496,Rows=416,Margin=12,Caption=40;
        const float Near=1,Far=4000,Focus=1000;

        static void Check(bool pass,string why)
        {
            if(!pass) throw new InvalidOperationException("[ReCamTest] Focus: "+why);
        }

        static double Delta(Color32[] a,Color32[] b,int left=200,int right=650)
        {
            double diff=0;
            for(int y=45;y<475;y++)
                for(int j=y*W+left;j<y*W+right;j++) diff+=Math.Abs(a[j].g-b[j].g);
            return diff/(430*(right-left));
        }

        static void Panel(Texture2D page,Color32[] data,int index,string label)
        {
            int x=Margin+(index%3)*(Crop+Margin),y=Margin+(1-index/3)*(Rows+Margin+Caption);
            var frame=new Color32[Crop*Rows];
            for(int j=0;j<Rows;j++) Array.Copy(data,(j+38)*W+190,frame,j*Crop,Crop);
            page.SetPixels32(x,y+Caption,Crop,Rows,frame);
            const string letters="0123456789/+ABCDEFGHIKLMNOPRSTUV";
            string[] glyphs={"7CAA92AA7C","0042FE4000","C4A292928C","448292926C","302824FE20",
                "4E8A8A8A72","7C92929264","02E2120A06","6C9292927C","4C9292927C","8040201008",
                "10107C1010","FC121212FC","FE9292926C","7C82828244","FE82824438","FE92929282",
                "FE12121202","7C82829274","FE101010FE","0082FE8200","FE10284482","FE80808080",
                "FE040804FE","FE081020FE","7C8282827C","FE1212120C","FE1232528C","4C92929264",
                "0202FE0202","7E8080807E","1E6080601E"};
            string text="0"+(index+1)+"   "+label;
            for(int i=0;i<text.Length;i++)
            {
                int slot=letters.IndexOf(text[i]);
                if(slot<0) continue;
                Color32 tint=i<2?new Color32(255,165,100,255):new Color32(219,236,242,255);
                for(int c=0;c<5;c++)
                {
                    int bits=Convert.ToInt32(glyphs[slot].Substring(2*c,2),16);
                    for(int r=0;r<7;r++) if((bits&(2<<r))!=0)
                        for(int k=0;k<4;k++)
                            page.SetPixel(x+6+i*14+c*2+k%2,y+25-r*2+k/2,tint);
                }
            }
        }

        static void Sensor(Material m)
        {
            var prev=RenderTexture.active;
            var src=RenderTexture.GetTemporary(8,8,0,RenderTextureFormat.ARGBHalf,RenderTextureReadWrite.Linear);
            var target=RenderTexture.GetTemporary(8,8,0,RenderTextureFormat.ARGBHalf,RenderTextureReadWrite.Linear);
            var sample=new Texture2D(1,1,TextureFormat.RGBAFloat,false,true);
            try
            {
                RenderTexture.active=src;
                GL.Clear(false,true,new Color(.125f,.25f,.5f,1));
                var sensor=new CameraSettings();
                foreach(bool auto in new[]{true,false})
                for(int iso=25;iso<=12800;iso*=2)
                {
                    sensor.Iso=iso;
                    sensor.AutoExposure=auto;
                    sensor.ShutterSpeed=1000;
                    m.SetVector("_Lens",new Vector4(sensor.Gain(false),0,1000,0));
                    LensSampling.Blit(src,target,m,false);
                    RenderTexture.active=target;
                    sample.ReadPixels(new Rect(4,4,1,1),0,0,false);
                    Color c=sample.GetPixel(0,0);
                    float scale=iso/100f*(auto?1:.5f);
                    Check(Mathf.Abs(c.r-.125f*scale)<.001f && Mathf.Abs(c.g-.25f*scale)<.001f &&
                        Mathf.Abs(c.b-.5f*scale)<.001f && c.a==1,"ISO gain "+iso);
                }
                Debug.Log("[ReCamTest] ISO 25-12800 linear HDR gain, 20 exposures passed");
            }
            finally
            {
                RenderTexture.active=prev;
                RenderTexture.ReleaseTemporary(src); RenderTexture.ReleaseTemporary(target);
                Object.DestroyImmediate(sample);
            }
        }

        public static void Run(Shader[] shaders,string root)
        {
            var shader=Array.Find(shaders,x=>x.name=="Hidden/ReCam/Optics");
            Check(shader,"optics shader missing");
            var old=RenderTexture.active;
            var m=new Material(shader);
            var pair=new Texture2D(2,2,TextureFormat.RGBA32,false,true);
            var src=new Texture2D(W,H,TextureFormat.RGBA32,false,true){wrapMode=TextureWrapMode.Clamp};
            var read=new Texture2D(W,H,TextureFormat.RGBA32,false,true);
            var depth=new Texture2D(W,1,TextureFormat.RFloat,false,true){filterMode=FilterMode.Point,wrapMode=TextureWrapMode.Clamp};
            var noise=new Texture2D(128,128,TextureFormat.RGBA32,false,true){filterMode=FilterMode.Bilinear,wrapMode=TextureWrapMode.Repeat};
            var target=RenderTexture.GetTemporary(W,H,0,RenderTextureFormat.ARGB32,RenderTextureReadWrite.Linear);
            var sheet=new Texture2D(3*Crop+4*Margin,2*(Rows+Caption)+3*Margin,TextureFormat.RGBA32,false,true);
            try
            {
                Sensor(m);
                Check(pair.LoadImage(File.ReadAllBytes(Path.Combine(root,"StudioViews.png"))) &&
                    pair.width==W*2 && pair.height==H,"expected launch reference");
                var pixels=pair.GetPixels32();
                var left=new Color32[W*H];
                for(int j=0;j<H;j++) Array.Copy(pixels,2*j*W,left,j*W,W);
                src.SetPixels32(left);
                src.Apply(false);
                var random=new System.Random(915);
                var bytes=new byte[128*128*4];
                random.NextBytes(bytes);
                noise.LoadRawTextureData(bytes);
                noise.Apply(false);
                var backdrop=new Color32[sheet.width*sheet.height];
                for(int n=0;n<backdrop.Length;n++) backdrop[n]=new Color32(13,22,34,255);
                sheet.SetPixels32(backdrop);
                float x=1f/Near,y=1f/Far-x;
                void Range(float foreground,float background)
                {
                    var samples=new float[W];
                    for(int j=0;j<W;j++) samples[j]=(1f/(j<364?foreground:background)-x)/y;
                    var raw=new byte[W*4];
                    System.Buffer.BlockCopy(samples,0,raw,0,raw.Length);
                    depth.LoadRawTextureData(raw);
                    depth.Apply(false);
                }
                Color32[] Capture()
                {
                    LensSampling.Blit(src,target,m,m.IsKeywordEnabled("RECAM_DOF"));
                    RenderTexture.active=target;
                    read.ReadPixels(new Rect(0,0,W,H),0,0,false);
                    RenderTexture.active=old;
                    return read.GetPixels32();
                }
                var settings=new CameraSettings { FocalLength=800,Aperture=2,FocusDistance=Focus,DepthOfField=true };
                m.SetTexture("_FlowTex",noise);
                m.SetTexture("_ReplayDepth",depth);
                m.SetVector("_ReplayClip",new Vector4(x,y,0,0));
                m.SetVector("_Capture",new Vector4(Focus,1,0,0));
                m.SetVector("_Lens",new Vector4(1,settings.DefocusRadius(Focus,W),Focus,1));
                Range(Focus,Focus);
                var original=Capture();
                m.EnableKeyword("RECAM_DOF");
                Color32[] Lens(float offset)
                {
                    settings.FocusTrim=offset;
                    m.SetVector("_FocusTrim",new Vector4(settings.FocusOffsetPixels(W),settings.FocalLength*.001f,0,0));
                    return Capture();
                }
                var sharp=Lens(0);
                var fine=Lens(90);
                var other=Lens(-90);
                Range(350,350);
                var outside=Lens(0);
                double focused=Delta(original,sharp),trim=Delta(fine,sharp),defocus=Delta(outside,sharp);
                Debug.Log("[ReCamTest] Focus plane "+focused+" / +90um "+trim+" / 350m "+defocus);
                Check(focused<.08 && trim>.01 && trim<defocus*.55 && defocus>1,"focus and trim scale");
                Check(Delta(fine,other)<.05,"symmetric focal plane trim");
                Panel(sheet,sharp,0,"800 MM   /   IN FOCUS");
                Panel(sheet,fine,1,"TRIM   /   +90 UM");
                Panel(sheet,outside,2,"OFF PLANE   /   350 M");

                m.DisableKeyword("RECAM_DOF");
                m.EnableKeyword("RECAM_AIR");
                double path=Seeing.Path(10000,3,20,1500);
                float air=Math.Min(5.9f,Seeing.FwhmPixels(path,1,settings.FocalLength,W)*3);
                float vacuum=Seeing.FwhmPixels(path,0,settings.FocalLength,W);
                float Frozen(float speed)=>Seeing.FrozenFraction(air,settings.FocalLength,W,6,speed);
                Color32[] Ripple(float strength,float time,float fraction)
                {
                    m.SetVector("_Capture",new Vector4(Focus,fraction,0,0));
                    m.SetVector("_Air",new Vector4(strength,time,23,6));
                    return Capture();
                }
                Range(2000,2000);
                var calm=Ripple(vacuum,0,1);
                var fast=Ripple(air,1,Frozen(8000));
                var slow=Ripple(air,1,Frozen(15));
                var moved=Ripple(air,1.31f,Frozen(8000));
                Check(air>0 && vacuum==0 && Delta(calm,original)<.03,"vacuum");
                Check(Frozen(8000)>Frozen(15) && Delta(fast,slow)>.05 && Delta(fast,moved)>.05,"shutter or motion");
                Range(Focus,Focus);
                m.EnableKeyword("RECAM_DOF");
                var moment=Ripple(air,1,Frozen(8000));
                var later=Ripple(air,1.25f,Frozen(8000));
                var rewind=Ripple(air,1,Frozen(8000));
                Check(Delta(moment,later)>.05 && Delta(moment,rewind)<.01,"focus locked replay time");
                m.DisableKeyword("RECAM_DOF");
                Range(2000,2000);
                m.SetVector("_Jet",new Vector4(.30f,.56f,.23f,-.35f));
                m.SetVector("_Heat",new Vector4(12,.21f,800,1200));
                var open=Ripple(0,1,1);
                Range(2,2000);
                var protectedFrame=Ripple(0,1,1);
                double leak=Delta(calm,protectedFrame,230,350),exposed=Delta(calm,open,230,350);
                double plume=Delta(calm,protectedFrame,380,540);
                Debug.Log("[ReCamTest] Focus air "+air+" / shutter delta "+Delta(fast,slow)+
                    " / heat foreground "+exposed+" -> "+leak+" / behind "+plume);
                Check(exposed>.2 && leak<exposed*.05 && plume>.2,"foreground heat exclusion");
                Panel(sheet,fast,3,"AIR   /   1/8000 S");
                Panel(sheet,slow,4,"AIR   /   1/15 S");
                Panel(sheet,protectedFrame,5,"HEAT   /   NEAR MASK");
                // Use the same 24-bit depth attachment as ReplayStage, with all turbulence disabled.
                m.DisableKeyword("RECAM_AIR");
                m.EnableKeyword("RECAM_DOF");
                var frame=RenderTexture.GetTemporary(W,H,24,RenderTextureFormat.ARGBHalf,RenderTextureReadWrite.Linear);
                try
                {
                    frame.filterMode=FilterMode.Bilinear;
                    Graphics.Blit(src,frame);
                    m.SetVector("_ReplayClip",new Vector4(.0015f,-.001f,0,0));
                    m.SetTexture("_ReplayDepth",frame,UnityEngine.Rendering.RenderTextureSubElement.Depth);
                    Color32[] AtDepth(float raw)
                    {
                        RenderTexture.active=frame;
                        GL.Clear(true,false,Color.clear,raw);
                        RenderTexture.active=old;
                        LensSampling.Blit(frame,target,m,true);
                        RenderTexture.active=target;
                        read.ReadPixels(new Rect(0,0,W,H),0,0,false);
                        RenderTexture.active=old;
                        return read.GetPixels32();
                    }
                    double onPlane=Delta(original,AtDepth(.5f)),offPlane=Delta(original,AtDepth(.8f));
                    Check(onPlane<.1 && offPlane>1,"replay depth attachment "+onPlane+" / "+offPlane);
                    Debug.Log("[ReCamTest] Manual focus with replay depth and air disabled passed");
                }
                finally { RenderTexture.active=old; RenderTexture.ReleaseTemporary(frame); }
                sheet.Apply(false);
                File.WriteAllBytes(Path.Combine(root,"FocusViews.png"),sheet.EncodeToPNG());
                Debug.Log("[ReCamTest] Focus trim, depth-gated heat, shutter and vacuum passed");
            }
            finally
            {
                RenderTexture.active=old;
                RenderTexture.ReleaseTemporary(target);
                foreach(var o in new Object[]{m,pair,src,read,depth,noise,sheet}) Object.DestroyImmediate(o);
            }
        }
    }
}
