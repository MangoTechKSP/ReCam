using System;
using UnityEngine;

namespace ReCam
{
    // The line is passive. Only the expanded controls own a GUI window.
    public sealed class ToolbarLayout : IDisposable
    {
        public readonly ToolbarMotion Motion=new ToolbarMotion();
        public readonly ToolbarGuide Guide=new ToolbarGuide();
        readonly int[] items=new int[6];
        readonly Texture2D[] icons=new Texture2D[6];
        readonly float[] focus=new float[6];
        float highlightVelocity;
        public float HighlightX {get; private set;}
        public float Highlight {get; private set;}
        public Vector2 Pointer {get; private set;}
        public Vector2 Viewport {get; private set;}
        public Rect Row => new Rect(x,Bounds(0).y,Size*Count,Size);
        Texture2D down,up;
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
        float x,y;

        public void Arrange(int width,int height,int mask,float scale,float hintHeight=96)
        {
            Viewport=new Vector2(width,height);
            Count=0;
            for(int i=0;i<6;i++) if(i==5 || (mask & (1<<i))!=0) items[Count++]=i;
            float dpi=Mathf.Clamp(height/1080f,1,1.7f);
            Size=Mathf.Floor(Mathf.Min(Mathf.Round(33*dpi*scale),(width-30f)/Count));
            float w=Count*Size;
            x=Mathf.Round((width-w)*.5f);
            int length=2*Mathf.RoundToInt(Mathf.Min(width-20,Mathf.Max(410*dpi,w+16))*.5f);
            Guide.Configure(width,length,dpi,hintHeight);
            y=Guide.Y+Mathf.Round(22*dpi);
            float padding=Mathf.Max(4,Mathf.Ceil(Size*.42f));
            Strip=new Rect((width-length)*.5f-padding,0,length+2*padding,y+Size+padding+Mathf.Ceil(.18f*(y+Size)));
            Strip.xMin=Mathf.Max(0,Strip.xMin);
            Strip.xMax=Mathf.Min(width,Strip.xMax);
            float panelWidth=Mathf.Min(width-12,Mathf.Clamp(470*dpi,436,650));
            Quick=new Rect(Mathf.Round((width-panelWidth)*.5f),y+Size+Mathf.Round(10*dpi),panelWidth,122);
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

        public void PaintGuide(Action<Rect,Texture,Color> paint)
        {
            float alpha=Motion.Visible?1:Guide.Alpha;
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

        public void Paint(Action<Rect,Texture,Color> paint,int active,int flags,ToolbarGlass glass=null)
        {
            PaintGuide(paint);
            if(!Motion.Visible || Motion.Amount<=0) return;
            var row=Row;
            var white=Texture2D.whiteTexture;
            float a=Mathf.Clamp01(Motion.Amount*2.5f);
            bool liquid=glass!=null && glass.Image;
            if(liquid) paint(glass.Area,glass.Image,new Color(1,1,1,a));
            else
            {
                paint(new Rect(row.x-1,row.y-1,row.width+2,row.height+2),white,new Color(.35f,.38f,.42f,.33f*a));
                paint(row,white,new Color(.035f,.041f,.053f,.94f*a));
            }
            for(int slot=0;slot<Count;slot++)
            {
                int id=items[slot];
                if(!icons[id]) icons[id]=ToolbarIcons.Create(id);
                Rect r=Bounds(slot);
                float hover=focus[id];
                if(liquid) hover=Highlight*Mathf.SmoothStep(0,1,Mathf.InverseLerp(.52f,.20f,Mathf.Abs(HighlightX-r.center.x)/Size));
                else if(hover>0) paint(r,white,new Color(.97f,.98f,.99f,.98f*a*hover));
                else if(active==id) paint(r,white,new Color(.44f,.51f,.59f,.37f*a));
                Color ink=Color.Lerp(new Color(.96f,.97f,.99f,a),new Color(.07f,.09f,.12f,a),hover);
                float inset=Mathf.Round(Size*.16f)-(liquid?hover*Size*.042f:0);
                paint(new Rect(r.x+inset,r.y+inset,Size-2*inset,Size-2*inset),icons[id],ink);
                if(((flags & (1<<id))!=0 || (liquid && active==id)) && hover<1)
                {
                    float len=Mathf.Round(Size*.32f);
                    paint(new Rect(Mathf.Round(r.center.x-len*.5f),r.yMax-2,len,1),white,
                          new Color(.82f,.93f,1,.75f*a*(1-hover)));
                }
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
            Free(down); Free(up);
            foreach(var t in icons) Free(t);
        }
    }
}
