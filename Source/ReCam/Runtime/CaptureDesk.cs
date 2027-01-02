using UnityEngine;

namespace ReCam
{
    // Shared by the flight window and the standalone Unity layout test.
    internal sealed class CaptureDesk
    {
        internal const int Home=-1, Settings=5, Close=6, NoAction=-2;
        static readonly string[] Nav={"首页","滤镜","镜头","运镜","运镜编程","回放"};
        static readonly string[] Cards={"拍照模式","画面录像","轨迹重拍","运镜编程"};
        static readonly string[] Help={
            "暂停飞行，自由取景。按空格保存照片。","录下当前视角和游戏声音，停止后导出视频。",
            "先记录航迹，飞完再换机位、调慢动作。","拖动积木编排镜头，或直接试录一分钟示例。"};
        static readonly string[] Tags={"Alt + P","MP4","4K 120","60 s"};
        static readonly int[] Symbols={11,10,4,3};
        static readonly Color[] Tints={new Color(1,.84f,.38f),new Color(1,.57f,.54f),
            new Color(.37f,.87f,1),new Color(.71f,.68f,1)};
        static readonly Color Accent=new Color(.43f,.89f,1);
        static readonly Color Subtle=new Color(.71f,.78f,.84f);
        static readonly Color Surface=new Color(.116f,.16f,.211f);
        static readonly Color Hover=new Color(.165f,.244f,.31f);
        readonly Texture2D[] icons=new Texture2D[4];
        readonly GUIContent content=new GUIContent();
        GUIStyle line,body;
        Font typeface;

        static void Fill(Rect rect,Color color,float radius=0)
        {
            if(Event.current.type==EventType.Repaint)
                GUI.DrawTexture(rect,Texture2D.whiteTexture,ScaleMode.StretchToFill,true,0,color,0,radius);
        }
        static bool Over(Rect r) => r.Contains(Event.current.mousePosition);
        static bool Click(Rect r) => GUI.Button(r,GUIContent.none,GUIStyle.none);
        void Text(Rect r,string value,int size,Color tint,bool bold=false,bool center=false,bool wrap=false)
        {
            if(Event.current.type!=EventType.Repaint) return;
            var style=wrap ? body : line;
            style.fontSize=size;
            style.fontStyle=bold?FontStyle.Bold:FontStyle.Normal;
            style.normal.textColor=tint;
            style.alignment=center ? TextAnchor.MiddleCenter : TextAnchor.MiddleLeft;
            content.text=value;
            if(!wrap)
            {
                float width=style.CalcSize(content).x;
                if(width>r.width) style.fontSize=Mathf.Max(9,(int)(size*r.width/width));
            }
            else while(style.fontSize>10 && style.CalcHeight(content,r.width)>r.height) style.fontSize--;
            GUI.Label(r,content,style);
        }

        internal int Header(int current,Font font,string version,string language,bool busy)
        {
            if(line==null || font!=typeface)
            {
                typeface=font;
                line=new GUIStyle{font=font,clipping=TextClipping.Clip};
                body=new GUIStyle(line){wordWrap=true};
            }
            var row=GUILayoutUtility.GetRect(0,busy?50:89,GUILayout.ExpandWidth(true));
            float x=row.x+7,y=row.y+3,w=row.width-14;
            Text(new Rect(x,y,82,36),"ReCam",21,Color.white,true);
            Text(new Rect(x+84,y+3,56,32),version,12,Subtle);
            var options=new Rect(x+w-180,y+2,133,32);
            Fill(options,Over(options)?Hover:Surface,7);
            Text(new Rect(options.x+5,options.y,123,32),L.T("设置")+"    /    "+language,13,current==Settings?Accent:Color.white,false,true);
            var close=new Rect(x+w-37,y+2,36,32);
            if(Over(close)) Fill(close,Hover,7);
            Text(close,"×",23,Subtle,false,true);
            int result=NoAction;
            if(Click(options) && !busy) result=Settings;
            if(Click(close)) result=Close;
            if(busy) return result;
            float cell=w/Nav.Length;
            Fill(new Rect(x,y+79,w,1),new Color(1,1,1,.13f));
            for(int i=0;i<Nav.Length;i++)
            {
                bool chosen=current==i-1;
                var tab=new Rect(x+cell*i,y+42,cell,36);
                if(Over(tab)) Fill(tab,Surface,6);
                Text(new Rect(tab.x+3,tab.y,cell-6,tab.height),L.T(Nav[i]),14,
                    chosen ? Accent : Over(tab) ? Color.white : Subtle,chosen,true);
                if(chosen) Fill(new Rect(tab.x+4,y+78,cell-8,3),Accent,1);
                if(Click(tab)) result=i-1;
            }
            return result;
        }

        internal int DrawHome(bool photoAvailable,bool reshootAvailable=true)
        {
            int result=NoAction;
            var title=GUILayoutUtility.GetRect(0,52,GUILayout.ExpandWidth(true));
            Text(new Rect(title.x+8,title.y,title.width-130,48),L.T("开始拍摄"),19,Color.white,true);
            Text(new Rect(title.xMax-111,title.y,109,48),"Alt + F8",12,Subtle,false,true);
            for(int i=0;i<Cards.Length;i++)
            {
                var row=GUILayoutUtility.GetRect(0,92,GUILayout.ExpandWidth(true));
                row.xMin+=6; row.xMax-=6; row.height-=8;
                var tint=Tints[i];
                bool allowed=i==0 ? photoAvailable : i!=2 || reshootAvailable;
                Fill(row,Over(row) && allowed ? Hover : Surface,11);
                Rect tile=new Rect(row.x+15,row.center.y-21,42,42);
                Fill(tile,new Color(tint.r,tint.g,tint.b,.115f),10);
                if(Event.current.type==EventType.Repaint)
                {
                    if(!icons[i]) icons[i]=ToolbarIcons.Create(Symbols[i]);
                    GUI.DrawTexture(new Rect(tile.x+7,tile.y+7,28,28),icons[i],ScaleMode.ScaleToFit,true,0,tint,0,0);
                }
                float start=row.x+72;
                Text(new Rect(start,row.y+11,row.width-173,24),L.T(Cards[i]),16,Color.white,true);
                Text(new Rect(start,row.y+35,row.width-118,40),L.T(allowed?Help[i]:"在飞行外部视角使用"),13,Subtle,false,false,true);
                Text(new Rect(row.xMax-110,row.y+11,67,24),Tags[i],12,tint,true,true);
                if(allowed)
                {
                    Text(new Rect(row.xMax-35,row.y+15,25,row.height-30),"›",25,Over(row)?Color.white:Subtle,false,true);
                    if(Click(row)) result=i;
                }
            }
            var footer=GUILayoutUtility.GetRect(0,49,GUILayout.ExpandWidth(true));
            Text(new Rect(footer.x+10,footer.y,footer.width-162,46),L.T("保存位置")+"    /    ReCam/",13,Subtle);
            var folder=new Rect(footer.xMax-146,footer.y+7,139,32);
            if(Over(folder)) Fill(folder,Surface,6);
            Text(folder,L.T("打开文件夹")+"   ↗",13,Accent,false,true);
            if(Click(folder)) result=4;
            return result;
        }

        internal void Dispose()
        {
            for(int i=0;i<icons.Length;i++)
            {
                if(icons[i]) Object.Destroy(icons[i]);
                icons[i]=null;
            }
        }
    }
}
