using System;
using UnityEngine;

namespace ReCam
{
    public sealed partial class ReCamScene
    {
        static readonly string[] ReplayModes={"轨迹重拍","画面录像"};
        static readonly string[] CameraModes={"自由机位","跟随飞船","飞越","无人机","前视"};
        static readonly string[] StudioPages={"机位","机位关键帧","离线渲染"};
        static readonly string[] RenderSizes={"原生渲染","半分辨率渲染"};
        static readonly string[] Formats={"JPG 98","PNG"};
        int replayMode,studioPage,folderPage;
        bool listOpen,moveCamera;
        Vector3 previousPointer;

        void ReplayPanel()
        {
            bool enabled=GUI.enabled;
            if(replay.Busy || state.Scene!=Flight) replayMode=1;
            if(studio.Busy && state.Scene==Flight) replayMode=0;
            GUI.enabled=enabled && !studio.Busy && !replay.Busy && state.Scene==Flight;
            replayMode=GUILayout.Toolbar(replayMode,L.List(ReplayModes));
            GUI.enabled=enabled;
            if(replayMode==1)
            {
                if(state.Scene!=Flight) GUILayout.Label(L.T("轨迹重拍")+"  /  "+L.T("在飞行外部视角使用"),dim);
                replay.Draw(!failed && !studio.Busy);
                return;
            }
            var s=studio;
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
                GUILayout.Label(L.T("播放时暂停飞行")+"    ·    Esc",dim);
                if(GUILayout.Button(L.T("重拍预览"))) { director.Stop(); Guard(s.Enter); }
                return;
            }
            GUILayout.BeginHorizontal();
            if(GUILayout.Button(L.T(s.Play?"暂停":"播放"))) s.TogglePlay();
            if(GUILayout.Button(L.T("前一帧"))) s.Seek(s.Timecode-s.PlaybackPlan.Step);
            if(GUILayout.Button(L.T("后一帧"))) s.Seek(s.Timecode+s.PlaybackPlan.Step);
            if(GUILayout.Button(L.T("退出预览"))) s.Leave();
            GUILayout.EndHorizontal();
            if(!s.Viewing) return;
            float t=Number("T  /  s",(float)s.Timecode,0,(float)track.Duration);
            if(t!=(float)s.Timecode) s.Seek(t);
            var edit=s.Edit;
            edit.Speed=Number(L.T("回放和导出速度 ×"),edit.Speed,.05f,5,true);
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
            if(GUILayout.Button("↺",GUILayout.Width(44))) { edit.Start=0; edit.End=track.Duration; }
            GUILayout.EndHorizontal();
            studioPage=GUILayout.Toolbar(studioPage,L.List(StudioPages));
            if(studioPage==2) { RenderOptions(s); return; }
            if(studioPage==0) CameraControls(s);
            KeyControls(s);
        }
        void Guard(Action action)
        {
            try { action(); } catch(Exception error) { studio.Report(error); }
        }
        void CameraControls(FlightStudio s)
        {
            var edit=s.Edit;
            var k=edit.Sample(s.Timecode);
            GUILayout.Label(L.T("按右键拖动旋转，滚轮调整距离。"),dim);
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
                k.Yaw=Number(L.T("环绕角 °"),k.Yaw,-3600,3600);
                k.Pitch=Number(L.T("俯仰角 °"),k.Pitch,-89,89);
            }
            if(k.Mode!=Rig.Drone && k.Mode!=Rig.Pov) k.Range=Number(L.T("距离 m"),k.Range,.1f,60000,true);
            if(k.Mode==Rig.FlyBy) s.FlyRange=Number(L.T("自动重定位 m"),s.FlyRange,0,60000,true);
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
                k.North=Number("Z  /  m",k.North,-60000,60000);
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
            if(!studio.Viewing || studio.Exposing || studio.Encoding || over) return;
            float wheel=Input.mouseScrollDelta.y;
            bool turn=Input.GetMouseButton(1) && !Input.GetMouseButtonDown(1) && delta.sqrMagnitude>0;
            if(!turn && wheel==0) return;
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
                    k.Yaw=Mathf.Clamp(k.Yaw+delta.x*.2f,-3600,3600); k.Pitch=Mathf.Clamp(k.Pitch+delta.y*.2f,-89,89);
                }
            }
            if(k.Mode==Rig.Pov || k.Mode==Rig.Drone || Input.GetKey(KeyCode.LeftShift))
                k.Mm=Mathf.Clamp(k.Mm*Mathf.Pow(1.12f,wheel),8,2000);
            else k.Range=Mathf.Clamp(k.Range*Mathf.Pow(1.12f,-wheel),.1f,60000);
            SetManual(edit,k);
        }
        void KeyControls(FlightStudio s)
        {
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
            s.Width=(int)Number(L.T("输出宽度 px"),s.Width,320,4096,false,true) & ~1;
            s.Height=(int)Number(L.T("输出高度 px"),s.Height,180,2304,false,true) & ~1;
            s.Fps=(int)Number(L.T("目标帧率"),s.Fps,1,240,false,true);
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
            s.Batch=(int)Number(L.T("每轮帧数"),s.Batch,1,4,false,true);
            long frames=s.ExportPlan.Count;
            double raw=frames*(double)s.SourceWidth*s.SourceHeight*(s.Hdr?8:4)/(1L<<30);
            GUILayout.Label(s.SourceWidth+" × "+s.SourceHeight+"    "+s.SourceFps+" fps    →    "+s.Width+" × "+s.Height+"    "+s.Fps+" fps",caption);
            GUILayout.Label((s.PlaybackPlan.Count/(double)s.Fps).ToString("0.00")+" s    ·    "+s.Edit.Speed.ToString("0.###")+"×    ·    CPU    ·    Screenshots/ReCam/Flights",dim);
            GUILayout.Label(L.Format("帧数 {0}    ·    RAW ≈ {1:F2} GiB",frames,raw)+"    ·    "+L.T("不包含界面和声音"),dim);
            if(GUILayout.Button(L.Format("导出 {0}",s.FramesOnly ? s.Hdr?"EXR":"PNG" : s.Hdr?"MP4  /  HEVC":"MP4  /  H.264")))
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
