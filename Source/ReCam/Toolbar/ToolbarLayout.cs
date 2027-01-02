using System;
using UnityEngine;

namespace ReCam
{
    // The line is passive. Only the expanded controls own a GUI window.
    public sealed class ToolbarLayout : IDisposable
    {
        public readonly ToolbarMotion Motion=new ToolbarMotion();
        public readonly ToolbarGuide Guide=new ToolbarGuide();
        // Pause and resume share a slot but have separate textures.
        readonly int[] items=new int[ToolbarApi.PhotoId];
        readonly Texture2D[] icons=new Texture2D[ToolbarApi.PhotoId+1];
        readonly float[] focus=new float[ToolbarApi.PhotoId+1];
        internal bool ShowVehicles,ShowViews,ShowPhoto;
        float highlightVelocity;
        public float HighlightX {get; private set;}
        public float Highlight {get; private set;}
        public Vector2 Pointer {get; private set;}
        public Vector2 Viewport {get; private set;}
        public Rect Row => new Rect(x,Bounds(0).y,Size*Count,Size);
        Texture2D down,up,focusMask;
        int cachedBase;
        public int Count { get; private set; }
        public int Item(int index) => items[index];
        public int Hovered { get; private set; }=-1;
        public float HoverTime { get; private set; }
        int pressed=-1;
        Rect pressedBounds;
        public bool Pressed => pressed>=0;
        public Rect Strip,Quick;
        public float Size { get; private set; }
        public int MaxLineY { get; private set; }
        float x,y;

        public void Arrange(int width,int height,int mask,float scale,float hintHeight=96,float lineY=216)
        {
            Viewport=new Vector2(width,height);
            Count=0;
            if(ToolbarApi.TogglePause!=null) items[Count++]=ToolbarApi.PauseId;
            if(ShowViews) items[Count++]=ToolbarApi.ViewId;
            if(ShowPhoto) items[Count++]=ToolbarApi.PhotoId;
            for(int i=0;i<5;i++) if((mask & (1<<i))!=0) items[Count++]=i;
            if(ShowVehicles)
            {
                items[Count++]=ToolbarApi.AircraftId;
                items[Count++]=ToolbarApi.TutorialId;
            }
            items[Count++]=ToolbarNavigation.Options;
            float dpi=Mathf.Clamp(height/1080f,1,1.7f);
            Size=Mathf.Floor(Mathf.Min(Mathf.Round(33*dpi*scale),(width-30f)/Count));
            float w=Count*Size;
            x=Mathf.Round((width-w)*.5f);
            int length=2*Mathf.RoundToInt(Mathf.Min(width-20,Mathf.Max(410*dpi,w+16))*.5f);
            // The guide offset uses screen pixels, independent of icon scale and
            // hint sensitivity. On short screens leave room for the camera flyout.
            int gap=Mathf.RoundToInt(22*dpi),flyoutGap=Mathf.RoundToInt(10*dpi);
            const int flyoutHeight=156;
            MaxLineY=Mathf.Max(20,height-gap-(int)Size-flyoutGap-flyoutHeight-4);
            int guideY=Mathf.Clamp(Mathf.RoundToInt(lineY),20,MaxLineY);
            Guide.Configure(width,length,dpi,hintHeight,guideY);
            y=Guide.Y+gap;
            float padding=Mathf.Max(4,Mathf.Ceil(Size*.42f));
            float top=Mathf.Max(0,Guide.Y-Guide.Depth-5);
            float bottom=y+Size+padding+Mathf.Ceil(.18f*(gap+Size));
            Strip=new Rect((width-length)*.5f-padding,top,length+2*padding,bottom-top);
            Strip.xMin=Mathf.Max(0,Strip.xMin);
            Strip.xMax=Mathf.Min(width,Strip.xMax);
            float panelWidth=Mathf.Min(width-12,Mathf.Clamp(470*dpi,436,650));
            Quick=new Rect(Mathf.Round((width-panelWidth)*.5f),y+Size+flyoutGap,panelWidth,flyoutHeight);
        }

        public Rect Bounds(int index)
        {
            float rowY=Mathf.Round(Mathf.LerpUnclamped(Guide.Y+2-Size,y,Motion.Amount));
            return new Rect(x+index*Size,rowY,Size,Size);
        }

        // Keep the original press target through the last few pixels of travel.
        public void Press(Vector2 pointer)
        {
            pressed=-1;
            if(!Motion.Interactive) return;
            for(int i=0;i<Count;i++)
            {
                var r=Bounds(i);
                if(!r.Contains(pointer)) continue;
                pressed=i;
                pressedBounds=r;
                break;
            }
        }

        public void ReleasePress() { pressed=-1; }

        public Rect HitArea(int index)
        {
            Rect r=Bounds(index);
            if(pressed==index)
            {
                r.yMin=Mathf.Min(r.yMin,pressedBounds.yMin);
                r.yMax=Mathf.Max(r.yMax,pressedBounds.yMax);
            }
            return r;
        }

        public bool Pointed(Vector2 pointer,bool flyout)
        {
            return (Motion.Interactive && (Row.Contains(pointer) || (Pressed && pressedBounds.Contains(pointer)))) ||
                   (flyout && Quick.Contains(pointer));
        }

        public void Focus(Vector2 mouse,float dt)
        {
            Pointer=mouse;
            int previous=Hovered;
            Hovered=-1;
            for(int slot=0;slot<Count;slot++)
            {
                int item=items[slot];
                bool hot=Motion.Interactive && HitArea(slot).Contains(mouse);
                if(hot)
                {
                    Hovered=item;
                    float target=Bounds(slot).center.x;
                    if(Highlight<=0) { HighlightX=target; highlightVelocity=0; }
                    else HighlightX=Mathf.SmoothDamp(HighlightX,target,ref highlightVelocity,.048f,
                        Size*32,Mathf.Max(.00001f,dt));
                }
                focus[item]=Mathf.MoveTowards(focus[item],hot?1:0,dt*14);
            }
            Highlight=Mathf.MoveTowards(Highlight,Hovered<0?0:1,dt*12);
            HoverTime=Hovered>=0 && Hovered==previous ? HoverTime+dt : 0;
        }

        public void Reset()
        {
            Motion.Reset();
            Guide.Reset();
            ReleasePress();
            Array.Clear(focus,0,focus.Length);
            Highlight=HighlightX=highlightVelocity=0;
            Hovered=-1;
            HoverTime=0;
        }

        // One translucent, continuous shape per orientation. The base shares the
        // line's centre row. The two masks are cached at the actual screen scale.
        Texture2D Handle()
        {
            int w=Guide.Width,h=2*Guide.Depth+5;
            if(!down || down.width!=w || down.height!=h || cachedBase!=Guide.HalfBase)
            {
                Free(down); Free(up);
                cachedBase=Guide.HalfBase;
                var pixels=new Color32[w*h];
                for(int col=0;col<w;col++)
                {
                    float dx=col+.5f-w*.5f;
                    float ridge=Guide.Tip(dx);
                    float tint=Mathf.Lerp(.97f,.39f,Mathf.Abs(dx)*2/w);
                    for(int row=0;row<h;row++)
                    {
                        float dy=row-h/2;
                        float stroke=Guide.Stroke*.5f;
                        float edge=Mathf.Max(-stroke-dy,dy-stroke-ridge);
                        float ink=Mathf.Clamp01(.66f-edge);
                        pixels[row*w+col]=new Color(tint,tint,tint,.84f*ink);
                    }
                }
                up=Mask(w,h,pixels);
                Array.Reverse(pixels);
                down=Mask(w,h,pixels);
            }
            return Motion.Open?up:down;
        }

        static Texture2D Mask(int w,int h,Color32[] pixels)
        {
            var image=new Texture2D(w,h,TextureFormat.RGBA32,false)
                { wrapMode=TextureWrapMode.Clamp,hideFlags=HideFlags.HideAndDontSave,name="ReCam toolbar guide" };
            image.SetPixels32(pixels);
            image.Apply(false,true);
            return image;
        }

        public void PaintGuide(Action<Rect,Texture,Color> paint,bool preview=false)
        {
            float alpha=Motion.Visible || preview?1:Guide.Alpha;
            if(alpha<=0) return;
            var tex=Handle();
            var rect=new Rect(Mathf.Round(Guide.Center-tex.width*.5f),Guide.Y-tex.height/2,tex.width,tex.height);
            paint(rect,tex,new Color(1,1,1,alpha));
        }

        // Keep the line stationary. The moving strip is revealed below it.
        public bool Clip(ref Rect rect,Texture texture,out float upperV)
        {
            upperV=1;
            float boundary=Guide.Y+2;
            if(texture==up || texture==down || rect.yMin>=boundary) return true;
            if(rect.yMax<=boundary) return false;
            upperV=(rect.yMax-boundary)/rect.height;
            rect.yMin=boundary;
            return true;
        }

        Texture2D FocusMask()
        {
            if(focusMask) return focusMask;
            const int size=64;
            var pixels=new Color32[size*size];
            for(int j=0;j<size;j++)
                for(int i=0;i<size;i++)
                {
                    float dx=Mathf.Max(0,Mathf.Abs(i-31.5f)-13);
                    float dy=Mathf.Max(0,Mathf.Abs(j-31.5f)-13);
                    byte alpha=(byte)(Mathf.Clamp01(17.5f-Mathf.Sqrt(dx*dx+dy*dy))*255);
                    pixels[j*size+i]=new Color32(255,255,255,alpha);
                }
            focusMask=Mask(size,size,pixels);
            return focusMask;
        }

        public void Paint(Action<Rect,Texture,Color> paint,int active,int flags,ToolbarGlass glass=null,bool? playbackPaused=null)
        {
            PaintGuide(paint);
            if(!Motion.Visible || Motion.Amount<=0) return;
            float a=Mathf.Clamp01(Motion.Amount*2.5f);
            bool liquid=Highlight>0 && glass!=null && glass.Image;
            if(liquid) paint(glass.Area,glass.Image,new Color(1,1,1,a));
            for(int slot=0;slot<Count;slot++)
            {
                int id=items[slot];
                bool resume=id==ToolbarApi.PauseId && (playbackPaused ?? (ToolbarApi.IsPaused?.Invoke()==true));
                int icon=resume?ToolbarIcons.Resume:id;
                if(!icons[icon]) icons[icon]=ToolbarIcons.Create(icon);
                Rect r=Bounds(slot);
                float hover=focus[id];
                if(liquid) hover=Highlight*Mathf.SmoothStep(0,1,Mathf.InverseLerp(.52f,.20f,Mathf.Abs(HighlightX-r.center.x)/Size));
                else if(hover>0) paint(r,FocusMask(),new Color(.94f,.98f,1,.94f*a*hover));
                bool selected=active==id || (flags & (1<<id))!=0;
                Color resting=resume?new Color(1,.78f,.35f,a):selected?new Color(.53f,.95f,1,a):new Color(.98f,.99f,1,a);
                Color ink=Color.Lerp(resting,new Color(.06f,.13f,.20f,a),hover);
                float inset=Mathf.Round(Size*.15f)-hover*Size*.036f;
                var glyph=new Rect(r.x+inset,r.y+inset,Size-2*inset,Size-2*inset);
                // A shadow follows only the glyph strokes on sunlit terrain.
                if(hover<1) paint(new Rect(glyph.x,glyph.y+1,glyph.width,glyph.height),icons[icon],
                    new Color(.035f,.12f,.19f,.72f*a*(1-hover)));
                paint(glyph,icons[icon],ink);
            }
        }

        static void Free(Texture2D texture)
        {
            if(!texture) return;
            if(Application.isPlaying) UnityEngine.Object.Destroy(texture);
            else UnityEngine.Object.DestroyImmediate(texture);
        }
        public void Dispose()
        {
            Free(down); Free(up); Free(focusMask);
            foreach(var t in icons) Free(t);
        }
    }
}
