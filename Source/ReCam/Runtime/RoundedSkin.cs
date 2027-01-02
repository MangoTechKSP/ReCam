using System;
using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ReCam
{
    // Per scene, shared across language changes. Apply only to ReCam's private
    // copy after PanelStyles has configured the font, layouts and pill switches.
    internal sealed class RoundedSkin : IDisposable
    {
        readonly List<Texture2D> images=new List<Texture2D>(28);
        Faces window,box,button,selected,field,track,thumb,up,down,left,right;
        static readonly Color Text=Rgb(0xEAF4FC);

        sealed class Faces
        {
            internal readonly int Edge;
            internal readonly Texture2D Normal,Hover,Pressed;
            internal Faces(int edge,Texture2D normal,Texture2D hover=null,Texture2D pressed=null)
            {
                Edge=edge;
                Normal=normal;
                Hover=hover ? hover : normal;
                Pressed=pressed ? pressed : Hover;
            }
        }

        internal void Apply(GUISkin skin)
        {
            if(window==null || !window.Normal)
            {
                if(images.Count!=0) Dispose();
                Build();
            }
            skin.window=Paint(skin.window,window);
            skin.window.padding=new RectOffset(12,12,10,12);
            skin.box=Paint(skin.box,box);
            skin.button=Paint(skin.button,button,selected);
            skin.textField=Paint(skin.textField,field,null,true);
            var area=Paint(skin.textArea,field,null,true);
            if(skin.textField.font) area.font=skin.textField.font;
            skin.textArea=area;
            // Stretch only the transparent outside edge of PanelStyles' switch.
            // Sampling its penultimate texel in the center would smear the rim under the label.
            var pill=skin.toggle.normal.background;
            if(pill && pill.width==34 && pill.height==26)
                skin.toggle=new GUIStyle(skin.toggle) { border=new RectOffset(pill.width,0,pill.height,0) };
            if(skin.scrollView.normal.background) skin.scrollView=Paint(skin.scrollView,box);
            skin.horizontalSlider=Paint(skin.horizontalSlider,track);
            skin.horizontalSliderThumb=Paint(skin.horizontalSliderThumb,thumb);
            skin.verticalSlider=Paint(skin.verticalSlider,track);
            skin.verticalSliderThumb=Paint(skin.verticalSliderThumb,thumb);
            skin.verticalScrollbar=Paint(skin.verticalScrollbar,track);
            skin.verticalScrollbarThumb=Paint(skin.verticalScrollbarThumb,thumb);
            skin.verticalScrollbarUpButton=ArrowButton(skin.verticalScrollbarUpButton,up,true);
            skin.verticalScrollbarDownButton=ArrowButton(skin.verticalScrollbarDownButton,down,true);
            skin.horizontalScrollbar=Paint(skin.horizontalScrollbar,track);
            skin.horizontalScrollbarThumb=Paint(skin.horizontalScrollbarThumb,thumb);
            skin.horizontalScrollbarLeftButton=ArrowButton(skin.horizontalScrollbarLeftButton,left,false);
            skin.horizontalScrollbarRightButton=ArrowButton(skin.horizontalScrollbarRightButton,right,false);

            // Toolbar looks up buttonleft/mid/right by name before falling
            // back to the button. Keep each tab rounded, including the middle.
            var custom=skin.customStyles ?? Array.Empty<GUIStyle>();
            var copy=new List<GUIStyle>(custom.Length+1);
            foreach(var original in custom)
            {
                string name=original?.name;
                if(original==null || string.Equals(name,"ReCamReset",StringComparison.OrdinalIgnoreCase)) continue;
                if(string.Equals(name,"buttonleft",StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(name,"buttonmid",StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(name,"buttonright",StringComparison.OrdinalIgnoreCase))
                    copy.Add(new GUIStyle(skin.button) { name=name });
                else copy.Add(original);
            }
            copy.Add(new GUIStyle(skin.button)
            {
                name="ReCamReset",fontSize=21,wordWrap=false,alignment=TextAnchor.MiddleCenter,
                padding=new RectOffset(0,0,1,1),contentOffset=Vector2.zero
            });
            skin.customStyles=copy.ToArray();
        }

        static GUIStyle ArrowButton(GUIStyle basis,Faces faces,bool vertical)
        {
            var style=Paint(basis,faces);
            // The default skin can reserve zero space for arrow buttons. Give
            // each a hit target inside the existing scrollbar, without widening it.
            if(vertical) style.fixedHeight=Mathf.Max(15,style.fixedHeight);
            else style.fixedWidth=Mathf.Max(15,style.fixedWidth);
            return style;
        }

        static GUIStyle Paint(GUIStyle basis,Faces off,Faces on=null,bool input=false)
        {
            // Preserve padding, content offsets, text editing, wrapping and
            // fixed scrollbar dimensions. The border only slices the texture.
            int edge=off.Edge;
            var style=new GUIStyle(basis)
            {
                border=new RectOffset(edge,edge,edge,edge),
                overflow=new RectOffset()
            };
            Set(style.normal,off.Normal,Text);
            Set(style.hover,off.Hover,Color.white);
            Set(style.active,off.Pressed,Color.white);
            Set(style.focused,input ? off.Pressed : off.Hover,Color.white);
            on=on ?? off;
            Set(style.onNormal,on.Normal,Color.white);
            Set(style.onHover,on.Hover,Color.white);
            Set(style.onActive,on.Pressed,Color.white);
            Set(style.onFocused,input ? on.Pressed : on.Hover,Color.white);
            return style;
        }

        static void Set(GUIStyleState state,Texture2D image,Color text)
        {
            state.background=image;
            state.textColor=text;
        }

        void Build()
        {
            window=new Faces(16,Tile(15,0x0E151F,0x35414F,.985f));
            box=new Faces(9,Tile(8,0x151F2B,0x202F40));
            button=new Faces(8,Tile(7,0x22303F,0x2D3C4B),Tile(7,0x2A506A,0x74C6E4),Tile(7,0x122C43,0x69D6F1));
            selected=new Faces(8,Tile(7,0x11576B,0x32A2BA),Tile(7,0x15738B,0xA9F4FF),Tile(7,0x0D4F65,0x72DBF3));
            field=new Faces(7,Tile(6,0x09141F,0x3E586D),Tile(6,0x0F2435,0x699CB7),Tile(6,0x0B2030,0x69D7F4));
            track=new Faces(5,Tile(4,0x091621,0x1B3143));
            thumb=new Faces(6,Tile(5,0x42647C,0x587A92),Tile(5,0x5189A6,0x80BDD5),Tile(5,0x2586A0,0x81DCEC));
            up=Arrows(Vector2.up);
            down=Arrows(Vector2.down);
            left=Arrows(Vector2.left);
            right=Arrows(Vector2.right);
        }

        Faces Arrows(Vector2 direction) => new Faces(4,
            Tile(3,0x1D3447,0x36566D,1,direction),Tile(3,0x325974,0x70BED8,1,direction));

        static Color Rgb(int hex) => new Color32((byte)(hex>>16),(byte)(hex>>8),(byte)hex,255);

        static Texture2D Image(int size,string label) => new Texture2D(size,size,TextureFormat.RGBA32,false)
        {
            name=label,hideFlags=HideFlags.HideAndDontSave,
            wrapMode=TextureWrapMode.Clamp,filterMode=FilterMode.Bilinear
        };

        // The one-pixel antialiased stroke and rounded corners never stretch.
        // Only a solid center and the straight parts of the edges are resized.
        Texture2D Tile(int radius,int fill,int outline,float alpha=1,Vector2 arrow=default)
        {
            bool mark=arrow!=Vector2.zero;
            int center=radius+(mark ? 4 : 2),size=2*center+1;
            var image=Image(size,"ReCam • panel");
            images.Add(image);
            var body=Rgb(fill);
            var line=Rgb(outline);
            var pixels=new Color32[size*size];
            for(int y=0;y<size;y++) for(int x=0;x<size;x++)
            {
                float dx=x-center,dy=y-center;
                float a=Mathf.Abs(dx)-center-.5f+radius,b=Mathf.Abs(dy)-center-.5f+radius;
                float distance=Mathf.Min(0,Mathf.Max(a,b))-radius;
                a=Mathf.Max(0,a); b=Mathf.Max(0,b);
                distance+=Mathf.Sqrt(a*a+b*b);
                Color ink=Color.Lerp(body,line,Mathf.Clamp01(distance+1.5f));
                if(mark)
                {
                    float u=Mathf.Abs(dx*arrow.y-dy*arrow.x),v=dx*arrow.x+dy*arrow.y;
                    float stroke=Mathf.Max(u-3.3f,Mathf.Abs(v+u*.85f-1.4f)*.76f);
                    ink=Color.Lerp(ink,Text,Mathf.Clamp01(1.25f-stroke));
                }
                ink.a=alpha*Mathf.Clamp01(.5f-distance);
                pixels[y*size+x]=ink;
            }
            image.SetPixels32(pixels);
            image.Apply(false,true);
            return image;
        }

        // KSP owns the launcher tile. Only the iris blades and outer ring
        // carry coverage, with straight-alpha edge colors to avoid a dark halo.
        internal static Texture2D LauncherIcon()
        {
            const int size=38,steps=4;
            var image=Image(size,"ReCam • aperture");
            var pale=Rgb(0xD2F5FF);
            var deep=Rgb(0x26B2CD);
            var pixels=new Color32[size*size];
            for(int y=0;y<size;y++) for(int x=0;x<size;x++)
            {
                Color sum=Color.clear;
                for(int j=0;j<steps;j++) for(int i=0;i<steps;i++)
                {
                    float dx=x+(i+.5f)/steps-size*.5f,dy=y+(j+.5f)/steps-size*.5f;
                    float r=Mathf.Sqrt(dx*dx+dy*dy);
                    if(r>17.8f || r<5) continue;
                    if(r>=16) { sum+=pale; continue; }
                    if(r>14.8f) continue;
                    float sector=Mathf.Repeat(Mathf.Atan2(dy,dx)*3/Mathf.PI+r*.045f,1);
                    if(sector>.08f) sum+=Color.Lerp(deep,pale,sector);
                }
                float coverage=sum.a;
                Color color=coverage>0 ? sum/coverage : pale;
                color.a=coverage/(steps*steps);
                pixels[y*size+x]=color;
            }
            image.SetPixels32(pixels);
            image.Apply(false,false);
            return image;
        }

        public void Dispose()
        {
            foreach(var image in images)
            {
                if(!image) continue;
                if(Application.isPlaying) Object.Destroy(image);
                else Object.DestroyImmediate(image);
            }
            images.Clear();
            window=box=button=selected=field=track=thumb=up=down=left=right=null;
        }
    }
}
