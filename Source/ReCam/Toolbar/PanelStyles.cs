using UnityEngine;

namespace ReCam
{
    // Only configure the private skin. The stock KSP toggle is sized for a radio
    // button, so text laid out by that style can spill through every row below it.
    internal sealed class PanelStyles
    {
        Texture2D off, on, hoverOff, hoverOn;

        internal void Apply(GUISkin skin, Font font)
        {
            if (font) skin.font=font;
            if (!off)
            {
                off=Switch(false,false);
                on=Switch(true,false);
                hoverOff=Switch(false,true);
                hoverOn=Switch(true,true);
            }
            var toggle=new GUIStyle
            {
                name="toggle",font=font,fontSize=14,stretchWidth=true,stretchHeight=false,
                alignment=TextAnchor.MiddleLeft,clipping=TextClipping.Clip,wordWrap=true,
                border=new RectOffset(33,0,25,0),padding=new RectOffset(39,4,5,5),
                margin=new RectOffset(3,3,3,3)
            };
            State(toggle.normal,off,false);
            State(toggle.onNormal,on,true);
            State(toggle.focused,hoverOff,false);
            State(toggle.onFocused,hoverOn,true);
            State(toggle.hover,hoverOff,false);
            State(toggle.onHover,hoverOn,true);
            State(toggle.active,hoverOff,false);
            State(toggle.onActive,hoverOn,true);
            skin.toggle=toggle;
            skin.label=new GUIStyle
            {
                name="label",font=font,fontSize=14,stretchWidth=true,wordWrap=true,
                alignment=TextAnchor.MiddleLeft,clipping=TextClipping.Clip,
                padding=new RectOffset(2,2,2,2),margin=new RectOffset(3,3,3,3)
            };
            skin.label.normal.textColor=new Color(.91f,.96f,1);
            skin.button=new GUIStyle(skin.button)
            {
                fixedWidth=0,fixedHeight=0,stretchWidth=true,stretchHeight=false,
                wordWrap=true,clipping=TextClipping.Clip,font=font,fontSize=13,
                padding=new RectOffset(6,6,6,6),margin=new RectOffset(3,3,3,3)
            };
            skin.textField=new GUIStyle(skin.textField)
            {
                fixedWidth=0,fixedHeight=0,stretchWidth=true,stretchHeight=false,
                font=font,fontSize=14,alignment=TextAnchor.MiddleLeft,
                padding=new RectOffset(6,6,5,5),clipping=TextClipping.Clip,wordWrap=false
            };
        }

        static void State(GUIStyleState state,Texture2D image,bool active)
        {
            state.background=image;
            state.textColor=active?new Color(.67f,.96f,1):new Color(.93f,.95f,.98f);
        }

        static Texture2D Switch(bool active,bool hover)
        {
            var t=new Texture2D(34,26,TextureFormat.RGBA32,false)
                { hideFlags=HideFlags.HideAndDontSave,wrapMode=TextureWrapMode.Clamp };
            Color fill=active?new Color(.055f,.64f,.75f):new Color(.17f,.21f,.26f);
            Color rim=active?new Color(.4f,.93f,1):new Color(.59f,.66f,.73f);
            if(hover) fill=Color.Lerp(fill,rim,.4f);
            for(int y=0;y<26;y++) for(int x=0;x<34;x++)
            {
                float dx=x-Mathf.Clamp(x,10,23),dy=y-12;
                float d=Mathf.Sqrt(dx*dx+dy*dy);
                float k=x-(active?23:10);
                Color color=Color.Lerp(fill,rim,Mathf.Clamp01(d-7.3f));
                color=Color.Lerp(color,Color.white,Mathf.Clamp01(6.6f-Mathf.Sqrt(k*k+dy*dy)));
                color.a=Mathf.Clamp01(9.5f-d);
                t.SetPixel(x,y,color);
            }
            t.Apply(false,true);
            return t;
        }

        internal void Dispose()
        {
            Drop(off); Drop(on); Drop(hoverOff); Drop(hoverOn);
            off=on=hoverOff=hoverOn=null;
        }
        static void Drop(Texture2D t)
        {
            if(!t) return;
            if(Application.isPlaying) Object.Destroy(t);
            else Object.DestroyImmediate(t);
        }
    }
}
