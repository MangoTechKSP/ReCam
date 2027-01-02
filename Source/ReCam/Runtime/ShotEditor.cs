using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace ReCam
{
    public sealed partial class ReCamScene
    {
        ProgramPanel programPanel;
        void ShotEditorPanel()
        {
            if(programPanel==null) programPanel=new ProgramPanel(this);
            programPanel.Draw();
        }

        // The two editors share one document. Preserve hand-written comments and
        // formatting until an actual block edit, and never compile on repaint.
        sealed class ProgramPanel
        {
            static readonly string[] Tabs={"积木","代码","脚本库"};
            static readonly string[] Names={"起点","环绕","俯仰","推拉","变焦","等待","组合运动"};
            static readonly Color[] Colors={
                new Color(.86f,.9f,.97f),new Color(.29f,.81f,.99f),new Color(.53f,.68f,1),
                new Color(.31f,.88f,.75f),new Color(1,.78f,.41f),new Color(.65f,.7f,.77f),
                new Color(.82f,.61f,1)};
            static readonly Color Warning=new Color(1,.48f,.41f);
            readonly ReCamScene host;
            readonly List<string> history=new List<string>(40);
            string source,csv,error,notice="",label="";
            ShotPath path;
            List<ShotBlock> blocks;
            int tab,selected=2,errorLine,drag=-1,target=-1;
            string previewCsv;
            bool code,sliding;
            float scrub;
            Vector2 blockScroll,codeScroll;
            string[] files=Array.Empty<string>();
            GUIStyle multiline;
            GUISkin skin;
            Action pending;
            const int Row=34;

            internal ProgramPanel(ReCamScene host)
            {
                this.host=host;
                SetText(ShotProgram.Example);
                Select(selected);
            }

            static string F(double v)=>v.ToString("0.##",CultureInfo.InvariantCulture);
            static string Signed(double v)=>v.ToString("+0.##;-0.##;0",CultureInfo.InvariantCulture);
            static string Root=>RecordingPaths.Root(KSPUtil.ApplicationRootPath);
            static string Name(ShotOp op)=>L.T(Names[(int)op]);

            void Remember()
            {
                if(history.Count>0 && history[history.Count-1]==source) return;
                if(history.Count>=40) history.RemoveAt(0);
                history.Add(source);
            }

            void SetText(string next)
            {
                source=next;
                ShotProgram.TryParse(source,out blocks,out _,out _);
                Validate();
                selected=blocks==null?0:Mathf.Clamp(selected,0,blocks.Count-1);
            }

            void Validate()
            {
                path=null;
                bool ok=code || blocks==null ?
                    ShotProgram.TryCompile(source,out csv,out _,out errorLine,out error) :
                    ShotProgram.TryCompile(blocks,out csv,out _,out errorLine,out error);
                if(ok) error=ShotPath.Parse(csv,out path);
            }

            void Change()
            {
                source=ShotProgram.Format(blocks);
                Validate();
            }

            void Select(int index)
            {
                selected=Mathf.Clamp(index,0,blocks.Count-1);
                blockScroll.y=Mathf.Clamp(blockScroll.y,(selected-4)*Row,selected*Row);
                if(path!=null) scrub=(float)(path[selected].Time/path.Duration);
            }

            void Replace(string next)
            {
                Remember();
                selected=0;
                SetText(next);
                if(blocks==null) code=true;
                tab=code?1:0;
                blockScroll=codeScroll=Vector2.zero;
                scrub=0;
            }

            void ToTab(int i)
            {
                if(i==2)
                {
                    tab=2;
                    files=Array.Empty<string>();
                    files=ShotEditorFiles.List(Root);
                    return;
                }
                code=i==1 || blocks==null;
                tab=code?1:0;
                Validate();
                if(!code) Select(selected);
            }

            void PrimaryActions()
            {
                bool on=GUI.enabled;
                GUILayout.BeginHorizontal();
                if(host.director.Playing)
                {
                    if(GUILayout.Button(L.T("暂停")+" / "+L.T("继续")+"  F7")) host.director.TogglePause();
                    if(GUILayout.Button(L.T("停止")+"  F6")) pending=host.director.Stop;
                }
                else
                {
                    GUI.enabled=on && path!=null;
                    if(GUILayout.Button(L.T("应用路径"))) pending=()=> {
                        string issue=host.director.Import(csv);
                        notice=issue==null ? L.T("已载入，可在运镜页修改") : L.Message(issue);
                    };
                    GUI.enabled=GUI.enabled && host.MoveReady;
                    if(GUILayout.Button(L.T("播放"))) { previewCsv=csv; host.PlayProgram(csv,false); }
                    GUI.enabled=GUI.enabled && !host.replay.Busy && !host.studio.Busy;
                    Color old=GUI.backgroundColor;
                    GUI.backgroundColor=new Color(.52f,.96f,1);
                    if(GUILayout.Button(L.T("运镜并录制"))) { previewCsv=csv; host.PlayProgram(csv,true); }
                    GUI.backgroundColor=old;
                }
                GUI.enabled=on;
                GUILayout.EndHorizontal();
            }

            internal void Draw()
            {
                // Change structure between IMGUI passes, never halfway through a row.
                if(pending!=null && Event.current.type==EventType.Layout)
                {
                    var apply=pending; pending=null;
                    drag=-1; notice=""; host.editing="";
                    GUI.FocusControl(null);
                    try { apply(); }
                    catch(Exception ex)
                    {
                        notice=L.T("无法读写运镜脚本，请检查文件名、大小和权限。");
                        Debug.LogWarning("[ReCam] Shot editor: "+ex);
                    }
                }
                if(!Application.isFocused || (!Input.GetMouseButton(0) && !Input.GetMouseButtonUp(0)))
                    drag=-1;
                if(skin!=GUI.skin)
                {
                    skin=GUI.skin;
                    multiline=new GUIStyle(skin.textField){alignment=TextAnchor.UpperLeft,wordWrap=true};
                }

                int next=GUILayout.Toolbar(tab,L.List(Tabs));
                if(next!=tab && next>=0) pending=()=>ToTab(next);
                PrimaryActions();
                if(!string.IsNullOrEmpty(notice)) GUILayout.Label(notice,host.dim);
                if(tab==2) { Files(); return; }
                if(path==null)
                {
                    var old=GUI.contentColor;
                    GUI.contentColor=Warning;
                    GUILayout.Label("#"+errorLine+"   "+L.T(error),host.caption);
                    GUI.contentColor=old;
                }
                else Timeline();
                if(code) Code(); else Blocks();
                GUILayout.BeginHorizontal();
                bool on=GUI.enabled;
                GUI.enabled=on && history.Count>0;
                if(GUILayout.Button(L.T("撤销编辑"))) pending=()=> {
                    SetText(history[history.Count-1]);
                    history.RemoveAt(history.Count-1);
                    if(blocks==null) { tab=1; code=true; }
                    else Select(selected);
                };
                GUI.enabled=on;
                if(GUILayout.Button(L.T("示例")+" 60 s")) pending=()=>Replace(ShotProgram.Example);
                if(GUILayout.Button(L.T("载入当前路径"))) pending=()=> {
                    if(ShotPath.Parse(host.director.Export(),out var p)==null)
                        Replace(ShotProgram.Format(ShotProgram.FromPath(p)));
                };
                if(GUILayout.Button(L.T("复制"))) GUIUtility.systemCopyBuffer=source;
                GUILayout.EndHorizontal();
            }

            static void Fill(Rect box,Color color,float radius=3)
            {
                if(Event.current.type==EventType.Repaint)
                    GUI.DrawTexture(box,Texture2D.whiteTexture,ScaleMode.StretchToFill,true,0,color,0,radius);
            }

            void Timeline()
            {
                Rect area=GUILayoutUtility.GetRect(0,24,GUILayout.ExpandWidth(true));
                var e=Event.current;
                if((e.type==EventType.MouseDown || e.type==EventType.MouseDrag) && e.button==0 &&
                    area.Contains(e.mousePosition) && area.width>0 && drag<0 && GUIUtility.hotControl==0)
                {
                    scrub=Mathf.InverseLerp(area.x,area.xMax,e.mousePosition.x);
                    e.Use();
                }
                for(int i=1;i<path.Count;i++)
                {
                    float left=area.x+area.width*(float)(path[i-1].Time/path.Duration);
                    float right=area.x+area.width*(float)(path[i].Time/path.Duration);
                    var color=Colors[(int)blocks[i].Op];
                    if(!code && i!=selected) color.a=.55f;
                    Fill(new Rect(left,area.y+5,Mathf.Max(1,right-left-2),14),color);
                }
                float at=host.director.Playing && previewCsv==csv ? host.director.Progress : scrub;
                Fill(new Rect(area.x+area.width*at-1,area.y+1,3,22),Color.white,1);
                var pose=path.Sample(at*path.Duration);
                GUILayout.Label(F(pose.Time)+" / "+F(path.Duration)+" s     "+F(pose.Yaw)+"°  ·  "+
                    F(pose.Pitch)+"°     "+F(pose.Distance)+" m     "+F(pose.Focal)+" mm",host.dim);
            }

            // Large signed ranges need precision near zero on both sides.
            float SignedSlider(string key,float value,float extent,float reset)
            {
                GUILayout.BeginHorizontal();
                GUILayout.Label(key,host.caption);
                value=host.NumericField(key,value,-extent,extent);
                GUILayout.EndHorizontal();
                float span=Mathf.Log(1+extent/10);
                float t=.5f+.5f*Mathf.Sign(value)*Mathf.Log(1+Mathf.Min(extent,Mathf.Abs(value))/10)/span;
                float next=FocalSlider.Unit(t,out bool restore);
                if(!restore && Mathf.Approximately(t,next)) return value;
                host.editing=""; GUI.FocusControl(null);
                if(restore) return reset;
                return Mathf.Sign(next-.5f)*Mathf.Min(extent,10*(Mathf.Exp(Mathf.Abs(2*next-1)*span)-1));
            }

            static string Summary(ShotBlock b)
            {
                switch(b.Op)
                {
                    case ShotOp.Orbit: return Signed(b.Yaw)+"°";
                    case ShotOp.Pitch: return Signed(b.Pitch)+"°";
                    case ShotOp.Dolly: return Signed(b.Distance)+" m";
                    case ShotOp.Zoom: return Signed(b.Focal)+" mm";
                    case ShotOp.Hold: return "";
                    default: return F(b.Distance)+" m  ·  "+F(b.Focal)+" mm";
                }
            }

            void Move(int from,int to)
            {
                if(from!=to && from>0 && to>0)
                {
                    Remember();
                    var item=blocks[from];
                    blocks.RemoveAt(from);
                    blocks.Insert(to,item);
                    Change();
                }
                Select(to);
            }

            void Card(Rect row,int index)
            {
                var b=blocks[index];
                var e=Event.current;
                bool active=selected==index;
                bool over=row.Contains(e.mousePosition);
                Color accent=errorLine==index+1 ? Warning : Colors[(int)b.Op];
                Fill(row,active?new Color(.10f,.28f,.38f,.99f):
                    over?new Color(.15f,.22f,.28f,.95f):new Color(.055f,.09f,.14f,.94f),7);
                Fill(new Rect(row.x+3,row.y+4,4,row.height-8),accent,2);
                if(index>0)
                    for(int j=0;j<6;j++)
                        Fill(new Rect(row.x+12+j%2*5,row.center.y-6+j/2*5,2,2),accent,1);
                var old=GUI.contentColor;
                GUI.contentColor=accent;
                GUI.Label(new Rect(row.x+24,row.y,125,row.height),index.ToString("00")+"   "+Name(b.Op),host.caption);
                GUI.contentColor=old;
                GUI.Label(new Rect(row.x+149,row.y,Mathf.Max(0,row.width-306),row.height),Summary(b),host.dim);
                if(index>0)
                {
                    GUI.Label(new Rect(row.xMax-151,row.y,57,row.height),F(b.Seconds)+" s",host.dim);
                    bool enabled=GUI.enabled;
                    GUI.enabled=enabled && index>1;
                    if(GUI.Button(new Rect(row.xMax-94,row.y+1,29,28),"↑")) pending=()=>Move(index,index-1);
                    GUI.enabled=enabled && index<blocks.Count-1;
                    if(GUI.Button(new Rect(row.xMax-63,row.y+1,29,28),"↓")) pending=()=>Move(index,index+1);
                    GUI.enabled=enabled;
                    if(GUI.Button(new Rect(row.xMax-32,row.y+1,29,28),"×"))
                        pending=()=>{ Remember(); blocks.RemoveAt(index); Change(); Select(index-1); };
                }
                if(!over || e.button!=0) return;
                if(e.type==EventType.MouseDown && GUIUtility.hotControl==0 && (index==0 || e.mousePosition.x<row.xMax-94))
                {
                    drag=target=index;
                    GUI.FocusControl(null); e.Use();
                }
                else if(drag>0 && index>0 && e.type==EventType.MouseDrag)
                {
                    target=index; e.Use();
                }
                if(index==target && drag>0 && drag!=target)
                    Fill(new Rect(row.x,row.y+(drag<target?row.height:-3),row.width,3),accent,1);
            }

            void Blocks()
            {
                GUILayout.Label(L.T("拖动积木排序，点选后可改参数或插入下一步。"),host.dim);
                blockScroll=GUILayout.BeginScrollView(blockScroll,false,true,GUIStyle.none,GUI.skin.verticalScrollbar,
                    GUILayout.Height(Math.Min(5,blocks.Count)*Row));
                Rect area=GUILayoutUtility.GetRect(0,Row*blocks.Count,GUILayout.ExpandWidth(true));
                for(int i=0;i<blocks.Count;i++)
                    Card(new Rect(area.x,area.y+i*Row,area.width-3,Row-4),i);
                var e=Event.current;
                if(drag>=0 && e.rawType==EventType.MouseUp && e.button==0)
                {
                    int from=drag,to=target;
                    drag=-1;
                    if(area.Contains(e.mousePosition)) pending=()=>Move(from,to);
                    if(e.type!=EventType.Used) e.Use();
                }
                GUILayout.EndScrollView();
                bool on=GUI.enabled;
                GUI.enabled=on && blocks.Count<32;
                for(int row=0;row<2;row++)
                {
                    GUILayout.BeginHorizontal();
                    for(int col=0;col<3;col++)
                    {
                        var op=(ShotOp)(1+3*row+col);
                        Color old=GUI.contentColor;
                        GUI.contentColor=Colors[(int)op];
                        if(GUILayout.Button("+  "+Name(op))) pending=()=> {
                            Remember();
                            blocks.Insert(selected+1,new ShotBlock(op));
                            Change(); Select(selected+1);
                        };
                        GUI.contentColor=old;
                    }
                    GUILayout.EndHorizontal();
                }
                GUI.enabled=on;
                var b=blocks[selected];
                bool absolute=b.Op==ShotOp.Start || b.Op==ShotOp.Move;
                GUILayout.Label(selected.ToString("00")+"   "+Name(b.Op),host.title);
                bool changed=false;
                void Adjust(ref double value,string key,float min,float max,float reset,bool log=false,bool delta=false)
                {
                    float before=(float)value;
                    string text=(delta?"Δ  ":"")+L.T(key);
                    float after=min<0 && max>180 ? SignedSlider(text,before,max,reset) :
                        host.Number(text,before,min,max,log,reset:reset);
                    if(after==before) return;
                    if(!sliding) Remember();
                    changed=true; value=Math.Round(after,4);
                }
                if(b.Op!=ShotOp.Start) Adjust(ref b.Seconds,"时长 s",.01f,300,6,true);
                if(absolute || b.Op==ShotOp.Orbit)
                    Adjust(ref b.Yaw,"环绕角 °",absolute?-3600:-7200,absolute?3600:7200,absolute?0:45,delta:!absolute);
                if(absolute || b.Op==ShotOp.Pitch)
                    Adjust(ref b.Pitch,"俯仰角 °",absolute?-89:-178,absolute?89:178,absolute?12:5,delta:!absolute);
                if(absolute || b.Op==ShotOp.Dolly)
                    Adjust(ref b.Distance,"距离 m",absolute?2:-59998,absolute?60000:59998,absolute?125:25,absolute,!absolute);
                if(absolute || b.Op==ShotOp.Zoom)
                    Adjust(ref b.Focal,"焦距 mm",absolute?8:-1992,absolute?2000:1992,absolute?50:15,absolute,!absolute);
                if(changed) { Change(); Select(selected); notice=""; }
                sliding=FocalSlider.Dragging && (sliding || changed);
            }

            void Code()
            {
                GUILayout.Label("start  °  °  m  mm      move  s  °  °  m  mm      hold  s\n"+
                    "orbit  s  Δ°     pitch  s  Δ°     dolly  s  Δm     zoom  s  Δmm",host.dim);
                codeScroll=GUILayout.BeginScrollView(codeScroll,GUILayout.Height(230));
                GUI.SetNextControlName("ShotTextProgram");
                string text=GUILayout.TextArea(source,ShotEditorFiles.Limit,multiline,GUILayout.MinHeight(215));
                if(text!=source) { Remember(); notice=""; SetText(text); }
                GUILayout.EndScrollView();
            }

            void Files()
            {
                GUILayout.Label("ReCam / Shots /",host.caption);
                GUILayout.BeginHorizontal();
                GUI.SetNextControlName("ShotTextFilename");
                label=GUILayout.TextField(label,36,GUILayout.MinWidth(105));
                if(GUILayout.Button(L.T("保存副本"))) pending=()=> {
                    string name=ShotEditorFiles.Save(Root,source,label);
                    notice=L.T("已保存")+"  "+name;
                    files=ShotEditorFiles.List(Root);
                };
                if(GUILayout.Button("↻",GUILayout.Width(38))) pending=()=>ToTab(2);
                GUILayout.EndHorizontal();
                foreach(string file in files)
                {
                    if(GUILayout.Button(file)) pending=()=> {
                        Replace(ShotEditorFiles.Read(Root,file));
                        notice=L.T("已读取")+"  "+file;
                    };
                }
            }
        }
    }
}
