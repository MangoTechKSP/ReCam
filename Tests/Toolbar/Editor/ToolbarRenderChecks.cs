#if UNITY_EDITOR
using System;
using System.IO;
using UnityEngine;
using Object=UnityEngine.Object;

namespace ReCam.EditorTools
{
    public static class ToolbarRenderChecks
    {
        const int W=960,H=540;
        static void Check(bool ok,string detail)
        {
            if(!ok) throw new InvalidOperationException("Toolbar: "+detail);
        }

        // Submit the same textured quads as the IMGUI layer to an isolated render target.
        public static void Run(string root,Color32[] scene,Shader[] shaders)
        {
            bool demo=Environment.GetEnvironmentVariable("RECAM_BAR_DEMO")=="1";
            var old=RenderTexture.active;
            var frame=RenderTexture.GetTemporary(W,H,0,RenderTextureFormat.ARGB32,RenderTextureReadWrite.Linear);
            var sky=new Texture2D(640,360,TextureFormat.RGBA32,false,true);
            var screen=new Texture2D(W,H,TextureFormat.RGB24,false,true);
            var sprites=new Material(Shader.Find("Sprites/Default"));
            sky.SetPixels32(scene); sky.Apply();
            var layout=new ToolbarLayout();
            var glass=new ToolbarGlass(Array.Find(shaders,s=>s.name=="Hidden/ReCam/Glass"));
            string folder=Path.Combine(root,"BarFrames");
            if(demo) Directory.CreateDirectory(folder);
            void Quad(Rect r,Texture texture,Color c)
            {
                float upper;
                if(!layout.Clip(ref r,texture,out upper)) return;
                sprites.mainTexture=texture;
                sprites.SetPass(0);
                GL.Begin(GL.QUADS);
                GL.Color(c);
                GL.TexCoord2(0,upper); GL.Vertex3(r.xMin,r.yMin,0);
                GL.TexCoord2(1,upper); GL.Vertex3(r.xMax,r.yMin,0);
                GL.TexCoord2(1,0); GL.Vertex3(r.xMax,r.yMax,0);
                GL.TexCoord2(0,0); GL.Vertex3(r.xMin,r.yMax,0);
                GL.End();
            }
            void Pointer(Vector2 p,float size,Color tint)
            {
                sprites.mainTexture=Texture2D.whiteTexture;
                sprites.SetPass(0);
                GL.Begin(GL.TRIANGLES);
                GL.Color(tint);
                GL.Vertex3(p.x,p.y,0); GL.Vertex3(p.x+size,p.y+size*.83f,0); GL.Vertex3(p.x+size*.35f,p.y+size*.81f,0);
                GL.Vertex3(p.x,p.y,0); GL.Vertex3(p.x+size*.48f,p.y+size*.70f,0); GL.Vertex3(p.x+size*.16f,p.y+size*1.27f,0);
                GL.End();
            }
            try
            {
                foreach(int width in new[]{640,1280,1920,3840})
                for(int mask=0;mask<32;mask++)
                foreach(float scale in new[]{.75f,1,1.5f})
                {
                    layout.Arrange(width,width*9/16,mask,scale);
                    Check(layout.Strip.xMin>=0 && layout.Strip.xMax<=width && layout.Item(layout.Count-1)==5,"bounds");
                    Check(layout.Quick.xMin>=0 && layout.Quick.xMax<=width,"camera selector");
                    Check(layout.Guide.Y+layout.Guide.Depth+1<layout.Quick.y,"guide inside screen");
                    Check(layout.Quick.yMax<=width*9/16,"flyout inside screen");
                    if(width>=1280) Check(layout.Guide.Y==216 && layout.Strip.yMin>150,"flight HUD clearance");
                    layout.Arrange(width,width*9/16,mask,scale,96,16384);
                    Check(layout.Guide.Y==layout.MaxLineY && layout.Quick.yMax<=width*9/16-3,"lower slider limit");
                    if(width>=1920) Check(layout.Guide.Y>480,"tall screen can position guide below old limit");
                    layout.Arrange(width,width*9/16,mask,scale,96,32);
                    Check(layout.Guide.Y==32 && layout.Strip.yMin>=0,"upper slider limit");
                }
                layout.Arrange(W,H,31,1);
                int previews=0;
                layout.PaintGuide((rect,texture,tint)=>previews++,true);
                layout.PaintGuide((rect,texture,tint)=>previews++);
                Check(previews==1 && !layout.Motion.Open,"settings preview visible without opening buttons");
                Check(layout.Guide.Y==216 && !layout.Strip.Contains(new Vector2(W/2,72)),"altimeter remains outside UI window");
                layout.Motion.Tick(0,true,false,.36f);
                layout.Motion.Tick(.202f,false,true,.36f);
                var click=new Vector2(layout.Bounds(1).center.x,layout.Bounds(1).yMax-1);
                layout.Press(click);
                Check(layout.Pressed && layout.Pointed(click,false),"press inside camera tile");
                layout.Motion.Tick(.9f,false,true,.36f);
                int bare=0;
                layout.Paint((rect,texture,tint)=>
                {
                    if(rect.yMax<=layout.Guide.Y+layout.Guide.Depth+3) return;
                    Check(rect.width<layout.Size && rect.height<layout.Size && texture.name.StartsWith("ReCam toolbar "),"icon-only idle row");
                    bare++;
                },3,31);
                Check(bare>=layout.Count,"idle icons missing");
                glass.Render(sky,layout,.8f);
                Check(!glass.Image,"no glass allocation while idle");
                Check(!layout.Bounds(1).Contains(click) && layout.HitArea(1).Contains(click),"press survived rebound");
                Check(!layout.HitArea(0).Contains(click) && !layout.HitArea(2).Contains(click),"neighbouring tiles");
                layout.ReleasePress();
                Check(!layout.Pointed(click,false),"released edge");
                var blank=new Vector2(layout.Strip.x+5,layout.Row.center.y);
                Check(layout.Strip.Contains(blank) && !layout.Pointed(blank,false),"passive margin");
                Check(layout.Pointed(layout.Quick.center,true) && !layout.Pointed(layout.Quick.center,false),"flyout lock");
                layout.Reset();
                Debug.Log("[ReCamTest] Toolbar click retention and passive margins passed");
                float Curve(float time,float start,float end) => Mathf.SmoothStep(0,1,Mathf.InverseLerp(start,end,time));
                float peak=-100;
                for(int f=0;f<240;f++)
                {
                    float now=f/60f;
                    Vector2 mouse=Vector2.Lerp(new Vector2(660,410),new Vector2(410,260),Curve(now,.12f,.55f));
                    mouse=Vector2.Lerp(mouse,new Vector2(410,216),Curve(now,1.02f,1.32f));
                    mouse=Vector2.Lerp(mouse,new Vector2(431,259),Curve(now,1.58f,1.92f));
                    mouse=Vector2.Lerp(mouse,new Vector2(530,259),Curve(now,2.30f,2.60f));
                    mouse=Vector2.Lerp(mouse,new Vector2(645,395),Curve(now,2.85f,3.10f));
                    var guide=layout.Guide;
                    bool hit=guide.Sample(mouse.x,mouse.y,true,1/60f);
                    layout.Motion.Tick(now,hit,layout.Strip.Contains(mouse),.36f);
                    layout.Focus(mouse,1/60f);
                    if(f==48) Check(!layout.Motion.Visible && guide.Alpha==1,"passive hint");
                    if(f==80) Check(layout.Motion.Amount>0 && layout.Motion.Amount<1,"vertical transition");
                    if(f==122) Check(layout.Hovered==1 && layout.Motion.Amount==1,"camera hit test");
                    if(f==239) Check(!layout.Motion.Visible && guide.Alpha==0,"reverse close");
                    float row=layout.Bounds(0).y;
                    peak=Mathf.Max(peak,row);
                    if(f==122) Check(peak>=242 && peak<=244 && row==238,"spring rebound");
                    for(int i=0;i<6;i++) Check(layout.Bounds(i).y==row && layout.Bounds(i).x==381+i*33,"simultaneous descent");
                    if(!demo && f!=122 && f!=48 && f!=89) continue;
                    if(layout.Motion.Visible)
                    {
                        if(f==122) CheckGlass(glass,layout);
                        glass.Render(sky,layout,.8f);
                    }
                    Graphics.Blit(sky,frame);
                    RenderTexture.active=frame;
                    GL.PushMatrix();
                    try
                    {
                        GL.LoadPixelMatrix(0,W,H,0);
                        layout.Paint(Quad,-1,3,glass);
                        Pointer(mouse,17,new Color(.025f,.04f,.06f));
                        Pointer(mouse+new Vector2(1.6f,3),12,Color.white);
                    }
                    finally { GL.PopMatrix(); }
                    screen.ReadPixels(new Rect(0,0,W,H),0,0,false);
                    if(f==48 || f==122)
                    {
                        int sign=f==48?1:-1;
                        for(int z=0;z<=5;z++)
                            Check(screen.GetPixel(W/2-1,H-1-guide.Y-sign*z).g>.69f,"triangle must meet line");
                        Check(screen.GetPixel(W/2-1,H-1-guide.Y+sign*5).g<.6f,"wrong arrow orientation");
                        Check(screen.GetPixel(W/2+65,H-1-guide.Y).g>.55f,"horizontal stroke");
                        if(f==48) File.WriteAllBytes(Path.Combine(root,"ToolbarHint.png"),screen.EncodeToPNG());
                    }
                    if(f==122)
                    {
                        var camera=layout.Bounds(1);
                        Color active=screen.GetPixel((int)camera.center.x,H-(int)camera.y-5);
                        Color idle=screen.GetPixel((int)layout.Bounds(3).center.x,H-(int)layout.Bounds(3).y-5);
                        File.WriteAllBytes(Path.Combine(root,"Toolbar.png"),screen.EncodeToPNG());
                        Check(active.g>idle.g+.1f,"hover color");
                    }
                    if(demo) File.WriteAllBytes(Path.Combine(folder,f.ToString("D4")+".jpg"),screen.EncodeToJPG(96));
                }
                CheckAircraftButtons(layout);
                CheckFlightViews(layout);
                Debug.Log("[ReCamTest] Toolbar connected guide, glass, simultaneous descent and spring passed, peak="+peak);
            }
            finally
            {
                RenderTexture.active=old;
                layout.Dispose();
                glass.Dispose();
                RenderTexture.ReleaseTemporary(frame);
                Object.DestroyImmediate(sky); Object.DestroyImmediate(screen); Object.DestroyImmediate(sprites);
            }
        }

        static void CheckAircraftButtons(ToolbarLayout layout)
        {
            var detach=ToolbarApi.AttachPause(()=>{},()=>true,()=>"Resume");
            try
            {
                layout.Reset();
                layout.ShowVehicles=true;
                layout.Arrange(640,360,31,1.5f);
                Check(layout.Count==9 && layout.Item(0)==ToolbarApi.PauseId && layout.Item(8)==5,"aircraft row bounds");
                layout.Motion.Tick(0,true,false,.36f);
                layout.Motion.Tick(.9f,false,true,.36f);
                for(int i=6;i<=7;i++)
                {
                    int id=i==6?ToolbarApi.AircraftId:ToolbarApi.TutorialId;
                    Check(layout.Item(i)==id,"aircraft control order");
                    var pointer=layout.Bounds(i).center;
                    layout.Focus(pointer,.1f);
                    layout.Press(pointer);
                    Check(layout.Hovered==id && layout.Pressed && layout.Pointed(pointer,false),"aircraft hit target");
                    layout.ReleasePress();
                }
                bool plane=false,book=false,resume=false;
                layout.Paint((rect,image,color)=>
                {
                    plane|=image.name=="ReCam toolbar "+ToolbarApi.AircraftId;
                    book|=image.name=="ReCam toolbar "+ToolbarApi.TutorialId;
                    resume|=image.name=="ReCam toolbar "+ToolbarIcons.Resume;
                },-1,0);
                Check(plane && book && resume,"independent plane, book and resume icons");
                layout.Reset();
                layout.Arrange(W,H,0,1);
                Check(layout.Count==4 && layout.Item(3)==5,"aircraft buttons independent of saved tab mask");
                layout.ShowVehicles=false;
                layout.Arrange(W,H,0,1);
                Check(layout.Count==2 && layout.Item(1)==5,"restore normal toolbar");
                Debug.Log("[ReCamTest] Aircraft panel, tutorial, pause and settings coexist");
            }
            finally { detach(); }
        }

        static void CheckFlightViews(ToolbarLayout bar)
        {
            bar.ShowViews=true;
            try
            {
                for(int options=0;options<8;options++)
                {
                    bar.ShowVehicles=(options&1)!=0;
                    bar.ShowPhoto=(options&4)!=0;
                    var detach=(options&2)!=0?ToolbarApi.AttachPause(()=>{},()=>false,()=>"Pause"):null;
                    try
                    {
                        foreach(int width in new[]{640,800,960,1280,1920,2560,3840})
                        foreach(float scale in new[]{.75f,1,1.5f})
                        for(int mask=0;mask<32;mask++)
                        {
                            bar.Reset();
                            bar.Arrange(width,width*9/16,mask,scale);
                            bar.Motion.Tick(0,true,false,0);
                            int wanted=mask|(1<<ToolbarApi.ViewId)|(1<<ToolbarNavigation.Options);
                            if(bar.ShowVehicles) wanted|=(1<<ToolbarApi.AircraftId)|(1<<ToolbarApi.TutorialId);
                            if(detach!=null) wanted|=1<<ToolbarApi.PauseId;
                            if(bar.ShowPhoto)
                            {
                                wanted|=1<<ToolbarApi.PhotoId;
                                int view=detach==null?0:1;
                                Check(bar.Item(view)==ToolbarApi.ViewId && bar.Item(view+1)==ToolbarApi.PhotoId,
                                    "shutter beside flight views");
                            }
                            int seen=0;
                            for(int i=0;i<bar.Count;i++)
                            {
                                int id=bar.Item(i);
                                var rect=bar.Bounds(i);
                                Check((seen&(1<<id))==0 && rect.xMin>=0 && rect.xMax<=width,"duplicate or clipped button");
                                Check(i==0 || bar.Bounds(i-1).xMax<=rect.xMin,"overlapping flight controls");
                                seen|=1<<id;
                                bar.Focus(rect.center,.1f);
                                bar.Press(rect.center);
                                Check(bar.Hovered==id && bar.Pressed,"flight control hit");
                                bar.ReleasePress();
                            }
                            Check(seen==wanted && bar.Quick.yMax<=width*9/16,"missing flight controls");
                        }
                        bool icon=false;
                        Texture2D iris=null;
                        bar.Paint((rect,image,tint)=>
                        {
                            icon|=image.name=="ReCam toolbar "+ToolbarApi.ViewId;
                            if(image.name=="ReCam toolbar "+ToolbarApi.PhotoId) iris=(Texture2D)image;
                        },-1,0);
                        Check(icon,"missing view selector icon");
                        Check((iris!=null)==bar.ShowPhoto,"shutter visibility");
                        if(iris)
                        {
                            int mid=iris.width/2;
                            Check(iris.GetPixel(0,0).a==0 && iris.GetPixel(mid,mid).a==0 &&
                                iris.GetPixel(mid+iris.width/6,mid).a>.9f,"transparent shutter with open iris");
                        }
                    }
                    finally { detach?.Invoke(); }
                }
            }
            finally { bar.ShowPhoto=bar.ShowViews=bar.ShowVehicles=false; bar.Reset(); }

            var drone=new DroneMotion();
            var up=Vector3.up;
            var centre=Vector3.zero;
            var start=new Vector3(0,0,-20);
            var moved=new Vector3(100,0,50);
            drone.Begin(start,Quaternion.identity,centre,true);
            var approach=drone.Step(start,centre,up,true,Vector3.forward,Vector2.zero,500,.1f);
            Check(approach.z<=-1,"high-speed approach crossed the vessel");
            drone.Begin(start,Quaternion.identity,centre,true);
            var eye=drone.Step(start,moved,up,true,Vector3.zero,Vector2.zero,10,.1f);
            Check(eye==start+moved,"follow offset");
            drone.Commit(eye,moved,up);
            eye=drone.Step(eye,moved,up,true,Vector3.zero,new Vector2(90,0),10,.1f);
            drone.Commit(eye,moved,up);
            Check(Mathf.Abs(Vector3.Distance(eye,moved)-20)<.001f &&
                Vector3.Dot((moved-eye).normalized,drone.Rotation*Vector3.forward)>.999f,"orbit and aim");
            var frozen=drone.Step(eye,moved,up,false,Vector3.zero,Vector2.zero,10,.1f);
            Check(frozen==eye,"no jump leaving tracking");
            drone.Commit(frozen,moved,up);
            Check(drone.Step(frozen,centre,up,false,Vector3.zero,Vector2.zero,10,.1f)==frozen,"body-fixed camera");
            foreach(var keys in new[]{Vector3.forward,Vector3.back,Vector3.left,Vector3.right,Vector3.down,Vector3.up,Vector3.one})
            {
                drone.Begin(start,Quaternion.identity,centre,false);
                var step=drone.Step(start,centre,up,false,keys,Vector2.zero,20,.05f);
                Check((step-start-keys.normalized).magnitude<.001f,"drone axes and normalized speed");
            }
            Debug.Log("[ReCamTest] Flight views, optional controls, drone tracking, orbit and free movement passed");
        }

        static void CheckGlass(ToolbarGlass glass,ToolbarLayout layout)
        {
            var old=RenderTexture.active;
            var sample=new Texture2D(1,1,TextureFormat.RGBA32,false,true);
            try
            {
                Color Sample(Texture background)
                {
                    glass.Render(background,layout,.8f);
                    RenderTexture.active=glass.Image;
                    sample.ReadPixels(new Rect(glass.Image.width/2,glass.Image.height/2,1,1),0,0);
                    return sample.GetPixel(0,0);
                }
                var dark=Sample(Texture2D.blackTexture);
                var bright=Sample(Texture2D.whiteTexture);
                var fallback=Sample(null);
                Check(bright.g>dark.g+.12f && dark.g>.48f,"adaptive bright hover");
                Check(fallback.a>.65f && fallback.a<1 && fallback.g>.75f,"translucent fallback");
                sample.ReadPixels(new Rect(4,4,1,1),0,0);
                Check(sample.GetPixel(0,0).a<.01f,"transparent rounded highlight corners");
                Check(glass.Image.width*glass.Image.height<1600,"single glyph glass target");
                Debug.Log("[ReCamTest] Glass region "+glass.Image.width+"x"+glass.Image.height+
                    " brightness "+dark.g+" -> "+bright.g+" fallback opacity "+fallback.a);
            }
            finally { RenderTexture.active=old; Object.DestroyImmediate(sample); }
        }
    }
}
#endif
