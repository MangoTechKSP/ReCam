using UnityEngine;
using Dial=ReCam.PhotoSettings.Dial;

namespace ReCam
{
    // All coordinates are in viewfinder units. IMGUI applies the same
    // transform to pointer events and rendering, including at noninteger DPI.
    internal sealed class PhotoOverlay
    {
        static readonly Color Ink=new Color(.035f,.061f,.096f,.81f);
        static readonly Color Hover=new Color(.08f,.17f,.23f,.94f);
        static readonly Color Gold=new Color(1,.84f,.24f);
        static readonly Color Cyan=new Color(.38f,.89f,1);
        static readonly Color Pale=new Color(.87f,.93f,.98f);
        static readonly Color White=Color.white;
        static readonly Color Edge=new Color(1,1,1,.29f);
        static readonly float[] Marks={8,16,24,35,50,85,135,200,300,500,1000,2000};
        static readonly string[] Dials={"","光圈","快门","ISO","曝光","对焦","速度"};
        readonly GUIContent content=new GUIContent();
        GUIStyle font;
        bool painting;
        float w,h;

        void Box(Rect r,Color color,float round=5)
        {
            if(painting) GUI.DrawTexture(r,Texture2D.whiteTexture,ScaleMode.StretchToFill,true,0,color,0,round);
        }
        void Label(Rect r,string text,Color color,int size=13,bool bold=false)
        {
            if(!painting) return;
            font.fontStyle=bold?FontStyle.Bold:FontStyle.Normal;
            font.fontSize=size;
            content.text=text;
            float measured=font.CalcSize(content).x;
            if(measured>r.width-6) font.fontSize=Mathf.Max(8,Mathf.FloorToInt(size*(r.width-6)/measured));
            font.normal.textColor=color;
            GUI.Label(r,content,font);
        }
        bool Button(Rect area,string name,bool on=false,bool accent=false)
        {
            bool over=area.Contains(Event.current.mousePosition);
            Box(area,on ? (accent?Gold:Cyan) : over ? Hover : Ink);
            Label(area,name,on ? Ink : White,13,on);
            return GUI.Button(area,GUIContent.none,GUIStyle.none);
        }

        static string Value(PhotoSettings s,Dial d)
        {
            var c=s.Lens;
            switch(d)
            {
                case Dial.Aperture: return "f/"+c.Aperture.ToString("0.0");
                case Dial.Shutter: return "1/"+c.ShutterSpeed.ToString("0")+" s";
                case Dial.Iso: return "ISO "+c.Iso.ToString("0");
                case Dial.Exposure: return c.Exposure.ToString("+0.0;-0.0;0.0")+" EV";
                case Dial.Focus: return c.DepthOfField ? s.ManualFocus.ToString("0.#")+" m" : "DOF —";
                case Dial.Speed: return s.Speed.ToString("0.#")+" m/s";
                default: return "";
            }
        }

        void CameraRow(PhotoSettings s,bool paused)
        {
            if(Button(new Rect(22,22,110,33),L.T("自动对焦"),s.Autofocus,true)) s.ToggleFocus();
            if(Button(new Rect(137,22,110,33),L.T("自动曝光"),s.Lens.AutoExposure,true))
                s.Lens.AutoExposure=!s.Lens.AutoExposure;
            if(Button(new Rect(252,22,148,33),L.T("拍摄参数")+(s.Expanded?"   −":"   +"),s.Expanded)) s.Expanded=!s.Expanded;
            if(Button(new Rect(w-291,22,92,33),"P  "+L.T(paused?"继续":"暂停"),paused)) s.TogglePause=true;
            if(Button(new Rect(w-194,22,74,33),"C  "+L.T("网格"),s.Grid)) s.Grid=!s.Grid;
            if(Button(new Rect(w-115,22,93,33),"Esc   "+L.T("退出"))) s.Exit=true;
            if(!s.Expanded) { s.Adjusting=false; return; }
            float width=Mathf.Min(101,(w-347)/6);
            for(int i=1;i<=6;i++)
            {
                var dial=(Dial)i;
                Rect r=new Rect(22+(i-1)*width,64,width-3,53);
                bool selected=s.Selected==dial;
                Box(r,selected ? Hover : Ink);
                Label(new Rect(r.x,r.y+4,r.width,20),L.T(Dials[i]),selected?Cyan:Pale,12);
                Label(new Rect(r.x,r.y+23,r.width,25),Value(s,dial),White,14,true);
                if(GUI.Button(r,GUIContent.none,GUIStyle.none)) s.Selected=selected?Dial.None:dial;
            }
            if(Button(new Rect(w-116,65,94,30),"V  "+L.T("跟随"),s.Follow)) s.Follow=!s.Follow;
            if(Button(new Rect(w-206,65,85,30),L.T("景深"),s.Lens.DepthOfField)) s.Lens.DepthOfField=!s.Lens.DepthOfField;
            if(Button(new Rect(w-291,65,80,30),L.T("复位"))) s.Reset();
            LabelOnDark(new Rect(w-291,101,269,28),"Z/X  "+L.T("翻滚")+"     MMB  "+L.T("水平")+"     Shift  "+L.T("微调"));
            if(s.Selected==Dial.None) { s.Adjusting=false; return; }
            float left=Mathf.Clamp(22+((int)s.Selected-.5f)*width-172,22,w-660);
            Box(new Rect(left,124,344,42),Ink);
            Label(new Rect(left+4,129,80,32),L.T(Dials[(int)s.Selected]),White);
            var line=new Rect(left+93,144,168,3);
            float end=line.width*s.Normal(s.Selected);
            Box(line,Edge,1);
            Box(new Rect(line.x,line.y,end,3),Cyan,1);
            Box(new Rect(line.x+end-5,line.y-5,12,12),White,6);
            var e=Event.current;
            var area=new Rect(line.x-8,126,line.width+16,38);
            if(e.type==EventType.MouseDown && e.button==0 && area.Contains(e.mousePosition)) s.Adjusting=true;
            if(s.Adjusting && (e.type==EventType.MouseDown || e.type==EventType.MouseDrag))
            {
                s.Adjust(s.Selected,(e.mousePosition.x-line.x)/line.width);
                e.Use();
            }
            if(e.rawType==EventType.MouseUp) s.Adjusting=false;
            if(Button(new Rect(left+277,130,60,30),L.T("复位"))) s.ResetDial();
        }

        void FocalRail(PhotoSettings s)
        {
            float length=Mathf.Min(h*.39f,342);
            float x=33,y=(h-length)*.5f;
            var area=new Rect(x-14,y-12,46,length+24);
            var e=Event.current;
            if(e.type==EventType.MouseDown && e.button==0 && area.Contains(e.mousePosition)) s.Dragging=true;
            if(s.Dragging && (e.type==EventType.MouseDown || e.type==EventType.MouseDrag))
            {
                s.SetScale(1-(e.mousePosition.y-y)/length);
                e.Use();
            }
            if(e.rawType==EventType.MouseUp) s.Dragging=false;
            float mark=y+length*(1-s.Scale);
            Box(new Rect(x-11,y-10,22,length+20),Ink,8);
            Box(new Rect(x-3,y,6,length),Edge,3);
            Box(new Rect(x-3,mark,6,Mathf.Max(1,y+length-mark)),Cyan,3);
            for(int i=0;i<Marks.Length;i++)
            {
                float pos=y+length*(1-Mathf.Log(Marks[i]/8)/Mathf.Log(250));
                Box(new Rect(x+5,pos,i%3==0 ? 5:3,1),Pale,0);
            }
            Box(new Rect(x-11,mark-3,22,6),White,3);
            var readout=new Rect(x+16,mark-15,93,30);
            Box(readout,Ink);
            Label(readout,s.Lens.FocalLength.ToString("0.#")+" mm",White,15,true);
            LabelOnDark(new Rect(x-14,y-39,76,23),L.T("焦距"));
            LabelOnDark(new Rect(x-14,y+length+14,44,22),"8");
        }

        void LabelOnDark(Rect r,string text)
        {
            Box(r,Ink);
            Label(r,text,Pale,12);
        }

        void Hint(float x,float y,float width,string key,string label)
        {
            float k=key.Length>4 ? 49 : 37;
            Box(new Rect(x+3,y+5,k,22),new Color(.8f,.89f,.98f,.16f),4);
            Label(new Rect(x+3,y+5,k,22),key,White,12,true);
            Label(new Rect(x+k+4,y,width-k-4,32),label,Pale,12);
        }

        void Footer(PhotoSettings s,bool busy)
        {
            float y=h-56;
            float cell=Mathf.Min(133,(w-219)/7);
            float x=(w-cell*7-172)*.5f;
            Box(new Rect(x-6,y-4,cell*7+12,40),Ink,9);
            Hint(x,y,cell,"WASD",L.T("移动"));
            Hint(x+cell,y,cell,"Q/E",L.T("升降"));
            Hint(x+cell*2,y,cell,L.T("右键"),L.T("转向"));
            Hint(x+cell*3,y,cell,L.T("滚轮"),L.T("焦距"));
            Hint(x+cell*4,y,cell,"R/F",L.T("对焦"));
            Hint(x+cell*5,y,cell,"T/G",L.T("曝光"));
            Hint(x+cell*6,y,cell,"H",L.T("隐藏界面"));
            if(Button(new Rect(x+cell*7+18,y-4,158,40),busy ? L.T("正在保存照片") :
                 L.T("空格")+"   "+L.T("拍照"),true,true) && !busy) s.Shoot=true;
        }

        internal void Draw(PhotoSettings s,Font face,bool paused,bool busy,Texture thumbnail)
        {
            var saved=GUI.matrix;
            var tint=GUI.color;
            float scale=Mathf.Min(WidthScale(Screen.width),Mathf.Clamp(Screen.height/840f,.9f,2.5f));
            w=Screen.width/scale;
            h=Screen.height/scale;
            painting=Event.current.type==EventType.Repaint;
            if(font==null) font=new GUIStyle { alignment=TextAnchor.MiddleCenter,clipping=TextClipping.Clip };
            font.font=face;
            try
            {
                GUI.matrix=Matrix4x4.Scale(new Vector3(scale,scale,1));
                GUI.color=White;
                if(!s.Clean)
                {
                    if(s.Grid && painting)
                    {
                        for(int i=1;i<=2;i++)
                        {
                            Box(new Rect(w*i/3,0,1/scale,h),Edge,0);
                            Box(new Rect(0,h*i/3,w,1/scale),Edge,0);
                        }
                    }
                    CameraRow(s,paused);
                    FocalRail(s);
                    Footer(s,busy || s.Pending);
                }
                float bottom=h-86;
                if(painting && thumbnail && s.PreviewUntil>Time.unscaledTime)
                {
                    float width=Mathf.Min(235,w*.19f);
                    float height=width*thumbnail.height/thumbnail.width;
                    Box(new Rect(w-width-24,bottom-height-3,width+4,height+4),White,2);
                    GUI.DrawTexture(new Rect(w-width-22,bottom-height-1,width,height),thumbnail);
                }
                if(s.NoticeUntil>Time.unscaledTime)
                    LabelOnDark(new Rect(w*.5f-180,bottom-32,360,29),L.T(s.Notice)+
                        (s.Notice=="照片已保存"?"    ·    ReCam/Photos/":""));
                if(busy && s.Clean) LabelOnDark(new Rect(w*.5f-100,bottom-32,200,29),L.T("正在保存照片"));
            }
            finally { GUI.matrix=saved; GUI.color=tint; }
        }
        static float WidthScale(float width) => Mathf.Max(.35f,width/955);
    }
}
