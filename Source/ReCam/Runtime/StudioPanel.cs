using System;
using UnityEngine;

namespace ReCam
{
    public sealed partial class ReCamScene
    {
        static readonly string[] ReplayModes={"画面录像","轨迹重拍"};
        const int VideoTab=0,TrackTab=1;
        static readonly string[] WorkersUI={"自动","1","2","3","4"};
        static readonly string[] CameraModes={"自由机位","跟随飞船","飞越","无人机","前视"};
        static readonly string[] StudioPages={"机位","机位关键帧","离线渲染"};
        static readonly string[] RenderSizes={"原生渲染","半分辨率渲染"};
        static readonly string[] Formats={"JPG 98","PNG"};
        int replayMode,studioPage,folderPage,takePage;
        bool listOpen,moveCamera,takesOpen,showWorkers;
        Vector3 previousPointer;

        void ReplayPanel()
        {
            bool enabled=GUI.enabled;
            if(replay.Busy || state.Scene!=Flight) replayMode=VideoTab;
            if(studio.Busy && (state.Scene==Flight || state.Scene==Internal)) replayMode=TrackTab;
            GUI.enabled=enabled && !studio.Busy && !replay.Busy && state.Scene==Flight;
            int selected=GUILayout.Toolbar(replayMode,L.List(ReplayModes));
            if(selected!=replayMode) { replayMode=selected; ResetPage(); GUI.FocusControl(null); }
            GUI.enabled=enabled;
            if(!replay.Busy && !studio.Busy)
            {
                GUILayout.Label(replayMode==VideoTab ?
                    L.T("录下当前画面，停止时可直接导出 MP4。要换机位，请先录轨迹。") :
                    L.T("先录飞行轨迹，再暂停实飞换机位。可离线渲染 4K 120 fps。"),caption);
                bool capture=GUILayout.Toggle(state.RecordSound,L.T("录制游戏声音"));
                if(capture!=state.RecordSound)
                {
                    state.RecordSound=capture;
                    state.Dirty=true; lastChange=Time.unscaledTime;
                }
            }
            if(!replay.Busy && (!studio.Busy || (studio.Viewing && studioPage==2 && !studio.Exposing && !studio.Encoding)))
            {
                if(GUILayout.Button((showWorkers?"−  ":"+  ")+L.T("CPU 压缩线程")+"    "+L.T(WorkersUI[state.CpuWorkers])))
                    showWorkers=!showWorkers;
                if(showWorkers)
                {
                    int workers=GUILayout.Toolbar(state.CpuWorkers,L.List(WorkersUI));
                    if(workers!=state.CpuWorkers)
                    {
                        state.CpuWorkers=workers;
                        state.Dirty=true; lastChange=Time.unscaledTime;
                    }
                }
            }
            replay.RecordSound=studio.RecordSound=state.RecordSound;
            replay.CpuWorkers=studio.CpuWorkers=state.CpuWorkers;
            if(replayMode==VideoTab)
            {
                if(state.Scene!=Flight) GUILayout.Label(L.T("轨迹重拍")+"  /  "+L.T("在飞行外部视角使用"),dim);
                replay.Draw(!failed && !studio.Busy);
                return;
            }
            var s=studio;
            if(s.SavingAudio) { GUILayout.Label(L.T("正在保存录音…")); return; }
            if(s.AudioWarning) GUILayout.Label(L.T("录音不完整，已保留画面。"),dim);
            var info=s.Info;
            if(!string.IsNullOrEmpty(info)) GUILayout.Label(info,caption);
            if(s.Exposing || s.Encoding)
            {
                if(GUILayout.Button(L.T("取消导出"))) s.CancelExport();
                return;
            }
            if(s.Recording)
            {
                GUILayout.Label(L.Format("录制中  {0}   {1:F1} s   ·   {2}",s.Track.VesselName,s.Track.Duration,s.Track.Count),title);
                if(GUILayout.Button(L.T("停止并保存"))) s.Finish();
                GUILayout.Label(L.T("停止并保存")+"   →   "+L.T("重拍预览")+"   →   "+L.T("离线渲染"),dim);
                return;
            }
            if(!s.Viewing)
            {
                GUILayout.BeginHorizontal();
                if(GUILayout.Button(L.T("录制飞行轨迹"))) { Guard(s.Record); listOpen=false; }
                if(GUILayout.Button(L.T("飞行记录"))) { listOpen=!listOpen; if(listOpen) Guard(s.Refresh); }
                if(GUILayout.Button(L.T("打开文件夹"))) Guard(s.OpenFolder);
                GUILayout.EndHorizontal();
                if(listOpen)
                {
                    folderPage=Mathf.Clamp(folderPage,0,Math.Max(0,(s.Labels.Length-1)/6));
                    GUILayout.BeginHorizontal();
                    if(GUILayout.Button("◀")) folderPage=Math.Max(0,folderPage-1);
                    if(GUILayout.Button(L.T("刷新列表"))) Guard(s.Refresh);
                    if(GUILayout.Button("▶") && (folderPage+1)*6<s.Labels.Length) folderPage++;
                    GUILayout.EndHorizontal();
                    if(s.Labels.Length==0) GUILayout.Label(L.T("无记录"),dim);
                    for(int i=folderPage*6;i<Math.Min(s.Labels.Length,folderPage*6+6);i++)
                    {
                        if(!GUILayout.Button(s.Labels[i])) continue;
                        Guard(()=>s.Load(s.Folders[i]));
                        listOpen=false; break;
                    }
                }
                if(s.Track==null || s.Recording) return;
            }
            var track=s.Track;
            GUILayout.Label(track.VesselName+"    /    "+track.BodyName+"    ·    "+track.Duration.ToString("F2")+" s",title);
            if(!string.IsNullOrEmpty(track.Warning)) GUILayout.Label(s.Warning,dim);
            if(!s.Viewing)
            {
                GUILayout.BeginHorizontal();
                s.Title=GUILayout.TextField(s.Title??"",64);
                if(GUILayout.Button(L.T("改名"),GUILayout.Width(76))) Guard(s.Rename);
                if(GUILayout.Button("CSV",GUILayout.Width(62))) Guard(s.Csv);
                GUILayout.EndHorizontal();
                if(track.Count<2 || track.Duration<=0) { GUILayout.Label(L.T("至少需要两帧。"),dim); return; }
                if(vehicleCabin) { GUILayout.Label(L.T("在飞行外部视角使用"),dim); return; }
                GUILayout.Label(L.T("进入重拍时暂停实飞，退出时恢复。")+"    ·    Esc",dim);
                if(GUILayout.Button(L.T("重拍预览")+"    /    "+L.T("暂停实飞，自由重拍")))
                {
                    director.Stop(); Guard(s.Enter);
                    studioPage=0; takesOpen=false; scroll=Vector2.zero;
                }
                return;
            }
            if(s.RecordingCamera)
            {
                GUILayout.Label(L.T("运镜录制中")+"    "+s.Edit.OutputSeconds(s.Timecode-s.Edit.Start).ToString("0.00")+" s   /   "+
                    s.Edit.OutputDuration.ToString("0.00")+" s    ·    "+s.Edit.Speed.ToString("0.###")+"×",title);
                GUILayout.BeginHorizontal();
                if(GUILayout.Button(L.T(s.Play?"暂停构图":"继续录制")+"   F7")) HandlePlaybackKey();
                if(GUILayout.Button(L.T("结束运镜")+"   F6")) ToggleCameraTake();
                if(GUILayout.Button(L.T("放弃本次运镜"))) s.DiscardCamera();
                GUILayout.EndHorizontal();
                if(!s.RecordingCamera) return;
                GUILayout.Label(L.T("录制运镜时，Esc 结束录制并保留当前片段。"),dim);
                CameraControls(s);
                return;
            }
            GUILayout.BeginHorizontal();
            if(GUILayout.Button(L.T(s.Play?"暂停":"播放")+"   F7")) HandlePlaybackKey();
            if(GUILayout.Button(L.T("前一帧"))) s.Seek(s.Timecode-s.PlaybackPlan.Step);
            if(GUILayout.Button(L.T("后一帧"))) s.Seek(s.Timecode+s.PlaybackPlan.Step);
            if(GUILayout.Button(L.T("退出预览"))) s.Leave();
            GUILayout.EndHorizontal();
            if(!s.Viewing) return;
            studioPage=GUILayout.Toolbar(studioPage,L.List(StudioPages));
            if(studioPage==2)
            {
                GUILayout.Label(L.T("在机位页设置速度、入点和出点。选好规格后，点击下方导出。"),dim);
                RenderOptions(s);
                return;
            }
            GUILayout.Label(L.T("F7 播放或暂停。F6 录制运镜。机位固定时可直接离线渲染。"),dim);
            float t=Number("T  /  s",(float)s.Timecode,0,(float)track.Duration,reset:(float)s.Edit.Start);
            if(t!=(float)s.Timecode) s.Seek(t);
            var edit=s.Edit;
            edit.Speed=Number(L.T("回放和导出速度 ×"),edit.Speed,.05f,5,true,reset:1);
            GUILayout.BeginHorizontal();
            if(GUILayout.Button("0.1×")) { edit.Speed=.1f; editing=""; }
            if(GUILayout.Button("0.25×")) { edit.Speed=.25f; editing=""; }
            if(GUILayout.Button("0.5×")) { edit.Speed=.5f; editing=""; }
            if(GUILayout.Button("1×")) { edit.Speed=1; editing=""; }
            if(GUILayout.Button("2×")) { edit.Speed=2; editing=""; }
            GUILayout.EndHorizontal();
            bool full=GUILayout.Toggle(s.FullPlayback,L.T("满规格回放")+"    "+s.Width+" × "+s.Height+"  /  "+s.Fps+" fps");
            if(full!=s.FullPlayback) { s.FullPlayback=full; s.Seek(s.Timecode); }
            if(s.FullPlayback) GUILayout.Label(L.T("逐帧播放。性能不足时放慢，不跳帧。"),dim);
            GUILayout.BeginHorizontal();
            if(GUILayout.Button(L.T("入点")+"   "+edit.Start.ToString("F3")) && s.Timecode<edit.End) edit.Start=s.Timecode;
            if(GUILayout.Button(L.T("出点")+"   "+edit.End.ToString("F3")) && s.Timecode>edit.Start) edit.End=s.Timecode;
            if(GUILayout.Button("↺",GUI.skin.FindStyle("ReCamReset") ?? GUI.skin.button,GUILayout.Width(44))) { edit.Start=0; edit.End=track.Duration; }
            GUILayout.EndHorizontal();
            float length=(float)edit.OutputDuration;
            float max=(float)edit.OutputSeconds(track.Duration-edit.Start);
            float requested=Number(L.T("运镜时长 s"),length,Math.Min(.01f,max),max,true,reset:max,capAtMax:true);
            if(requested!=length) edit.SetOutputDuration(requested,track.Duration);
            GUILayout.Label(L.T("按成片秒数调整出点。实飞保持暂停。")+"    ≤ "+max.ToString("0.##")+" s",dim);
            GUILayout.BeginHorizontal();
            if(GUILayout.Button("●   "+L.T("录制运镜")+"   F6")) ToggleCameraTake();
            if(GUILayout.Button(L.T("运镜记录")))
            {
                takesOpen=!takesOpen; takePage=0;
                if(takesOpen) Guard(s.Takes.Refresh);
            }
            if(GUILayout.Button(L.T("渲染杜比视界"))) { NativeUhd(s,true); studioPage=2; takesOpen=false; }
            GUILayout.EndHorizontal();
            if(s.RecordingCamera) return;
            if(!string.IsNullOrEmpty(s.Takes.CurrentFile))
                GUILayout.Label(L.T("当前运镜")+"   "+System.IO.Path.GetFileNameWithoutExtension(s.Takes.CurrentFile),dim);
            if(takesOpen)
            {
                if(s.Takes.CanRestore && GUILayout.Button(L.T("恢复之前的机位"))) { s.PreviousCamera(); takesOpen=false; return; }
                var files=s.Takes.Files;
                if(files.Length==0) GUILayout.Label(L.T("无记录"),dim);
                if(files.Length>5)
                {
                    GUILayout.BeginHorizontal();
                    if(GUILayout.Button("◀") && takePage>0) takePage--;
                    GUILayout.Label((takePage+1)+" / "+((files.Length+4)/5),dim);
                    if(GUILayout.Button("▶") && (takePage+1)*5<files.Length) takePage++;
                    GUILayout.EndHorizontal();
                }
                for(int i=takePage*5;i<Math.Min(files.Length,takePage*5+5);i++)
                {
                    if(!GUILayout.Button(System.IO.Path.GetFileNameWithoutExtension(files[i]))) continue;
                    try { s.LoadTake(i); takesOpen=false; }
                    catch(Exception error) { s.Report(error); }
                    return;
                }
            }
            if(studioPage==2) return;
            if(studioPage==0) CameraControls(s);
            KeyControls(s);
        }
        void ToggleCameraTake()
        {
            if(studio.RecordingCamera) { Guard(studio.FinishCamera); return; }
            Guard(studio.StartCamera);
            if(!studio.RecordingCamera) return;
            takesOpen=false; studioPage=0; scroll=Vector2.zero; editing="";
        }

        void Guard(Action action)
        {
            try { action(); } catch(Exception error) { studio.Report(error); }
        }
        void CameraControls(FlightStudio s)
        {
            var edit=s.Edit;
            var k=edit.Sample(s.Timecode);
            GUILayout.Label(L.T("右键旋转，滚轮推拉，Shift + 滚轮变焦。暂停轨迹可重新构图。"),dim);
            GUILayout.BeginHorizontal();
            s.Ship=GUILayout.Toggle(s.Ship,L.T("显示飞船"));
            s.Route=GUILayout.Toggle(s.Route,L.T("显示轨迹"));
            s.Hud=GUILayout.Toggle(s.Hud,L.T("飞行数据 HUD"));
            GUILayout.EndHorizontal();
            var before=k;
            int mode=GUILayout.SelectionGrid((int)k.Mode,L.List(CameraModes),3);
            if(mode!=(int)k.Mode)
            {
                k.Mode=(Rig)mode; k.East=k.Height=k.North=k.Pan=k.Tilt=k.Roll=0;
                if(k.Mode==Rig.Drone) { k.North=-k.Range; k.Height=3; k.Yaw=k.Pitch=0; }
            }
            if(k.Mode==Rig.Drone) GUILayout.Label(L.T("无人机模式下，在面板外按住鼠标右键，用 WASD 飞行，Q/E 升降。"),dim);
            GUILayout.BeginHorizontal();
            if(GUILayout.Button(L.T("船头"))) Preset(ref k,0);
            if(GUILayout.Button(L.T("船尾"))) Preset(ref k,180);
            if(GUILayout.Button(L.T("侧面"))) Preset(ref k,90);
            GUILayout.EndHorizontal();
            k.Mm=FocalControl(k.Mm);
            float aspect=s.SourceWidth/(float)s.SourceHeight;
            float focusTarget=k.Range;
            if(state.Camera)
            {
                bool saved=GUI.changed; GUI.changed=false;
                FormatControls(state.Lens,ref k.Mm,aspect);
                SensorControls(state.Lens);
                if(GUI.changed) { state.Mark(); lastChange=Time.unscaledTime; }
                GUI.changed|=saved;
            }
            else GateInfo(k.Mm,aspect,36);
            if(CameraApi.TryGetView(out var view) && view.IsReplay)
            {
                float axial=Vector3.Dot(s.Track.Center-view.Position,view.Rotation*Vector3.forward);
                focusTarget=axial>.1f ? axial : 1500;
            }
            FocusControls(ref k.Dof,ref k.Focus,ref k.Trim,state.Lens.Aperture,
                StudioCamera.Gate(state.Camera,state.Lens.SensorWidth),s.SourceWidth,focusTarget);
            if(k.Mode!=Rig.Pov)
            {
                k.Yaw=Number(L.T("环绕角 °"),k.Yaw,-3600,3600,reset:k.Mode==Rig.Drone?0:Framing.Default.Yaw);
                k.Pitch=Number(L.T("俯仰角 °"),k.Pitch,-89,89,reset:k.Mode==Rig.Drone?0:Framing.Default.Pitch);
            }
            if(k.Mode!=Rig.Drone && k.Mode!=Rig.Pov) k.Range=Number(L.T("距离 m"),k.Range,.1f,60000,true,reset:Mathf.Clamp(s.Track.Radius*5,10,60000));
            if(k.Mode==Rig.FlyBy) s.FlyRange=Number(L.T("自动重定位 m"),s.FlyRange,0,60000,true,reset:3000);
            if(k.Mode!=Rig.Drone)
            {
                k.Pan=Number(L.T("水平偏转 °"),k.Pan,-180,180);
                k.Tilt=Number(L.T("垂直偏转 °"),k.Tilt,-89,89);
            }
            k.Roll=Number(L.T("横滚 °"),k.Roll,-180,180);
            if(GUILayout.Button(L.T("相机位置")+"    X / Y / Z")) moveCamera=!moveCamera;
            if(moveCamera || k.Mode==Rig.Drone || k.Mode==Rig.Pov)
            {
                k.East=Number("X  /  m",k.East,-60000,60000);
                k.Height=Number("Y  /  m",k.Height,-60000,60000);
                k.North=Number("Z  /  m",k.North,-60000,60000,reset:k.Mode==Rig.Drone?-k.Range:0);
            }
            if(!k.Equals(before)) SetManual(edit,k);
        }
        static void Preset(ref Framing k,float yaw)
        {
            k=new Framing {Mode=Rig.Ship,Yaw=yaw,Pitch=0,Range=k.Range,Mm=k.Mm,Dof=k.Dof,Focus=k.Focus,Trim=k.Trim};
        }
        static void SetManual(EditTrack edit,Framing key) { edit.Follow=false; edit.Manual=key; }
        void StudioMouse(Vector2 pointer,bool over)
        {
            var delta=Input.mousePosition-previousPointer;
            previousPointer=Input.mousePosition;
            if(vehicleCabin || !studio.Viewing || studio.Exposing || studio.Encoding || over || !Application.isFocused) return;
            float wheel=Input.mouseScrollDelta.y;
            bool right=Input.GetMouseButton(1);
            bool turn=right && !Input.GetMouseButtonDown(1) && delta.sqrMagnitude>0;
            if(!right && wheel==0) return;
            var edit=studio.Edit;
            var k=edit.Sample(studio.Timecode);
            if(turn)
            {
                if(k.Mode==Rig.Pov)
                {
                    k.Pan=Mathf.Clamp(k.Pan+delta.x*.2f,-180,180); k.Tilt=Mathf.Clamp(k.Tilt+delta.y*.2f,-89,89);
                }
                else
                {
                    k.Yaw=Mathf.Clamp(k.Yaw+delta.x*.2f,-3600,3600);
                    k.Pitch=Mathf.Clamp(k.Pitch+delta.y*(k.Mode==Rig.Drone?-.2f:.2f),-89,89);
                }
            }
            bool move=false;
            if(right && k.Mode==Rig.Drone && editing.Length==0)
            {
                int Axis(KeyCode positive,KeyCode negative) => (Input.GetKey(positive)?1:0)-(Input.GetKey(negative)?1:0);
                var local=new Vector3(Axis(KeyCode.D,KeyCode.A),0,Axis(KeyCode.W,KeyCode.S));
                var velocity=Quaternion.Euler(k.Pitch,k.Yaw,0)*local+Vector3.up*Axis(KeyCode.E,KeyCode.Q);
                if(velocity.sqrMagnitude>0)
                {
                    float speed=Mathf.Clamp(k.Range*.25f,1,500);
                    var v=velocity.normalized*speed*Mathf.Min(.1f,Time.unscaledDeltaTime);
                    k.East=Mathf.Clamp(k.East+v.x,-60000,60000);
                    k.Height=Mathf.Clamp(k.Height+v.y,-60000,60000);
                    k.North=Mathf.Clamp(k.North+v.z,-60000,60000);
                    move=true;
                }
            }
            if(!turn && !move && wheel==0) return;
            if(k.Mode==Rig.Pov || k.Mode==Rig.Drone || Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift))
                k.Mm=Mathf.Clamp(k.Mm*Mathf.Pow(1.12f,wheel),8,2000);
            else k.Range=Mathf.Clamp(k.Range*Mathf.Pow(1.12f,-wheel),.1f,60000);
            SetManual(edit,k);
        }
        void KeyControls(FlightStudio s)
        {
            if(s.RecordingCamera || s.Exposing || s.Encoding) return;
            var e=s.Edit;
            bool follow=GUILayout.Toggle(e.Follow,L.T("跟随关键帧")+"    ("+e.Count+")");
            if(follow!=e.Follow)
            {
                if(!follow) e.Manual=e.Sample(s.Timecode);
                e.Follow=follow && e.Count>0;
            }
            var key=e.Sample(s.Timecode);
            bool cut=GUILayout.Toggle(key.Cut,L.T("硬切"));
            if(cut!=key.Cut) { key.Cut=cut; SetManual(e,key); }
            int i=e.Index(s.Timecode);
            GUILayout.BeginHorizontal();
            if(GUILayout.Button(L.T("新增或更新"))) Guard(()=>{ e.Put(s.Timecode,key); e.Follow=true; });
            if(e.At(s.Timecode,i) && GUILayout.Button(L.T("删除此帧"))) { e.Manual=key; e.Delete(i); }
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            if(GUILayout.Button(L.T("保存机位"))) Guard(s.SaveEdit);
            if(GUILayout.Button(L.T("加载机位"))) Guard(s.RestoreEdit);
            if(GUILayout.Button(L.T("导入运镜"))) Guard(()=>{ e.Import(director.Export()); s.Seek(e.Start); });
            GUILayout.EndHorizontal();
            if(studioPage!=1) return;
            GUILayout.BeginHorizontal();
            if(GUILayout.Button("◀") && i>0) { s.Seek(e[i-1].Time); e.Follow=true; }
            int next=e.At(s.Timecode,i)?i+1:i;
            if(GUILayout.Button("▶") && next<e.Count) { s.Seek(e[next].Time); e.Follow=true; }
            GUILayout.EndHorizontal();
            for(int j=Math.Max(0,i-5);j<Math.Min(e.Count,i+8);j++)
            {
                var frame=e[j];
                if(GUILayout.Button((e.At(s.Timecode,j)?"●  ":"")+frame.Time.ToString("F3")+" s   /   "+
                    L.T(CameraModes[(int)frame.Mode])+"   /   "+frame.Mm.ToString("F1")+" mm"+(frame.Cut?"   ✂":"")))
                { s.Seek(frame.Time); e.Follow=true; }
            }
        }
        void RenderOptions(FlightStudio s)
        {
            GUILayout.BeginHorizontal();
            if(GUILayout.Button("4K 120   ·   "+L.T("原生渲染"))) NativeUhd(s,false);
            if(GUILayout.Button("4K 120   ·   Dolby Vision 8.1")) NativeUhd(s,true);
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            if(GUILayout.Button("720p")) { s.Width=1280; s.Height=720; }
            if(GUILayout.Button("1080p")) { s.Width=1920; s.Height=1080; }
            if(GUILayout.Button("4K UHD")) { s.Width=3840; s.Height=2160; }
            GUILayout.EndHorizontal();
            s.Width=(int)Number(L.T("输出宽度 px"),s.Width,320,4096,false,true,reset:3840) & ~1;
            s.Height=(int)Number(L.T("输出高度 px"),s.Height,180,2304,false,true,reset:2160) & ~1;
            s.Fps=(int)Number(L.T("目标帧率"),s.Fps,1,240,false,true,reset:120);
            s.FramesOnly=GUILayout.Toggle(s.FramesOnly,L.T("仅保存序列"));
            if(!s.FramesOnly)
                s.Half=GUILayout.Toolbar(s.Half?1:0,L.List(RenderSizes))==1;
            else s.Half=false;
            s.Hdr=GUILayout.Toggle(s.Hdr,"HDR10    ·    EXR → PQ / Rec.2020");
            if(s.Hdr && !s.FramesOnly && s.Width<=3840 && s.Height<=2160 && s.Fps<=120)
                s.Dolby=GUILayout.Toggle(s.Dolby,L.T("Dolby Vision 8.1    ·    自动生成 RPU"));
            else s.Dolby=false;
            if(!s.Hdr && !s.FramesOnly)
            {
                s.Quality=GUILayout.Toolbar(s.Quality,Formats);
                if(s.Fps%2==0) s.Flow=GUILayout.Toggle(s.Flow,L.T("运动补偿插帧（较慢）"));
            }
            s.Flip=GUILayout.Toggle(s.Flip,L.T("垂直翻转录制画面"));
            s.Batch=(int)Number(L.T("每轮帧数"),s.Batch,1,4,false,true,reset:1);
            long frames=s.ExportPlan.Count;
            double raw=frames*(double)s.SourceWidth*s.SourceHeight*(s.Hdr?8:4)/(1L<<30);
            GUILayout.Label(s.SourceWidth+" × "+s.SourceHeight+"    "+s.SourceFps+" fps    →    "+s.Width+" × "+s.Height+"    "+s.Fps+" fps",caption);
            GUILayout.Label((s.PlaybackPlan.Count/(double)s.Fps).ToString("0.00")+" s    ·    "+s.Edit.Speed.ToString("0.###")+"×    ·    CPU    ·    ReCam/Flights",dim);
            GUILayout.Label(L.Format("帧数 {0}    ·    RAW ≈ {1:F2} GiB",frames,raw)+"    ·    "+(s.HasAudio?L.T("游戏声音"):L.T("无录音")),dim);
            if(GUILayout.Button(L.Format("导出 {0}",s.FramesOnly ? s.Hdr?"EXR":"PNG" : s.Dolby?"MP4  /  Dolby Vision 8.1":s.Hdr?"MP4  /  HEVC":"MP4  /  H.264")))
                Guard(s.BeginExport);
            if(GUILayout.Button(L.T("打开文件夹"))) Guard(s.OpenFolder);
        }

        void NativeUhd(FlightStudio s,bool vision)
        {
            s.Width=3840; s.Height=2160; s.Fps=120;
            s.FramesOnly=s.Half=s.Flow=false;
            s.Dolby=s.Hdr=vision;
            s.FullPlayback=true;
            s.Seek(s.Edit.Start);
            editing=""; GUI.FocusControl(null);
        }
    }
}
