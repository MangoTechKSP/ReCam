using System;
using System.IO;
using System.Globalization;
using UnityEngine;

namespace ReCam
{
    internal sealed class FlightStudio : IDisposable
    {
        internal const string Lock="MangoTech.ReCam.FlightStudio";
        readonly object owner;
        internal readonly string Root=RecordingPaths.Flights(KSPUtil.ApplicationRootPath);
        internal FlightTrack Track { get; private set; }
        internal TakeSession Takes { get; private set; }
        internal EditTrack Edit => Takes?.Edit;
        internal bool RecordingCamera => Takes!=null && Takes.Recording;
        internal bool Recording { get; private set; }
        internal bool Viewing => stage!=null;
        internal bool Exposing => writer!=null;
        internal bool Encoding => encoder!=null && encoder.Busy;
        readonly ReplaySound sound=new ReplaySound();
        internal bool RecordSound=true;
        internal int CpuWorkers;
        internal bool HasAudio => sound.FileName!=null;
        internal bool SavingAudio => sound.Saving;
        internal bool AudioWarning => sound.Warning;
        internal bool Busy => Recording || Viewing || Exposing || Encoding || SavingAudio;
        internal string Title,LastFolder;
        string message;
        object[] arguments;
        internal double Timecode;
        internal bool Play,Ship=true,Route,Hud,Half=true,Flow,Hdr,Dolby,FramesOnly,Flip;
        internal int Width=3840,Height=2160,Fps=120,Batch=1,Quality=1;
        internal float FlyRange=3000;
        internal bool FullPlayback;
        PlaybackClock playback;
        internal FramePlan PlaybackPlan => new FramePlan(Edit.Start,Edit.End,Fps,Edit.Speed);
        internal FramePlan ExportPlan => new FramePlan(Edit.Start,Edit.End,SourceFps,Edit.Speed);
        internal int PreviewWidth => PlaybackClock.Size(Width,Width,Height,FullPlayback);
        internal int PreviewHeight => PlaybackClock.Size(Height,Width,Height,FullPlayback);
        internal int SourceFps => Flow && !Hdr && !FramesOnly && Fps%2==0 ? Fps/2 : Fps;
        internal int SourceWidth => Half ? Width/2 & ~1 : Width;
        internal int SourceHeight => Half ? Height/2 & ~1 : Height;
        internal string[] Folders=new string[0],Labels=new string[0];
        internal string Info => Exposing ? writer.Written+" / "+plan.Count+"    "+
            ReplayDisplay.Percent(writer.Written*100d/plan.Count)+"    "+(writer.Bytes>>20)+" MiB   CPU × "+writer.Workers :
            Encoding ? ReplayDisplay.Encoding(encoder) :
            arguments==null ? L.Message(message) : L.Format(message,arguments);

        // Standalone replay code keeps its diagnostics and has no dependency on the UI.
        // Resolve the language at display time. Do not run file names or body names through L.Message.
        void Status(string key=null,params object[] values)
        {
            message=key;
            arguments=values.Length==0 ? null : values;
        }
        internal string Warning
        {
            get
            {
                string warning=Track?.Warning;
                switch(warning)
                {
                    case "Recovered complete samples from an interrupted recording.": return L.T("已从中断的录制中恢复完整采样。");
                    case "Recording requires two or more physics samples.": return L.T("录制至少需要两次物理采样。");
                    case "Line shader unavailable.": return L.T("轨迹线着色器不可用。");
                }
                if(warning!=null && warning.EndsWith(FlightTrack.MissingMeshesSuffix,StringComparison.Ordinal))
                    return L.Format("当前安装缺少的网格数为 {0}。",warning.Substring(0,warning.Length-FlightTrack.MissingMeshesSuffix.Length));
                return L.Message(warning);
            }
        }
        ReplayStage stage;
        ReplayRecorder writer;
        ReplayExporter encoder;
        FramePlan plan;
        PreviewStamp cached;
        int index;
        bool ownPause,aborted,exitAfterKeyUp;
        double anchorTime,lastTime;
        float lastLimit;
        string EditFile => Path.Combine(Track.Folder,"camera.csv");
        internal FlightStudio(object scene) { owner=scene; }

        static string ReadTitle(string dir)
        {
            string path=Path.Combine(dir,"title.txt");
            return File.Exists(path) && new FileInfo(path).Length<=512 ? File.ReadAllText(path).Trim() : "";
        }
        internal void Refresh()
        {
            Directory.CreateDirectory(Root);
            var dirs=Array.FindAll(Directory.GetDirectories(Root,"flight-*"),x=>File.Exists(Path.Combine(x,"flight.bin")));
            Array.Sort(dirs,StringComparer.Ordinal); Array.Reverse(dirs);
            var labels=new string[dirs.Length];
            for(int i=0;i<dirs.Length;i++)
            {
                string name=Path.GetFileName(dirs[i]).Substring(7);
                labels[i]=name.Substring(0,Math.Min(name.Length,15))+"   "+ReadTitle(dirs[i]);
            }
            Folders=dirs; Labels=labels;
        }
        internal void Rename()
        {
            File.WriteAllText(Path.Combine(Track.Folder,"title.txt"),Title.Trim());
            Refresh();
        }
        internal void OpenFolder() => ReplayDisplay.OpenFolder(writer?.Folder ?? LastFolder ?? Track?.Folder ?? Root);
        internal void Record()
        {
            if(Busy) return;
            string folder=Path.Combine(Root,"flight-"+DateTime.Now.ToString("yyyyMMdd-HHmmss-fff",CultureInfo.InvariantCulture)
                +"-"+Guid.NewGuid().ToString("N").Substring(0,5));
            var next=FlightTrack.Record(folder);
            Track?.Dispose(); Track=next;
            Recording=true; LastFolder=null; Title=Track.VesselName; Status();
            sound.Begin(Track.Folder,RecordSound);
        }
        internal void Sample()
        {
            try { Track.Sample(); }
            catch(Exception e) { Finish(); Report(e); }
        }
        internal void Finish()
        {
            if(!Recording) return;
            Recording=false;
            sound.Stop(Track.Duration);
            try { Track.Finish(); Reset(); Rename(); }
            catch(Exception e) { Report(e); }
        }
        internal void Load(string folder)
        {
            var loaded=FlightTrack.Load(folder);
            Track?.Dispose(); Track=loaded;
            sound.Load(Track.Folder);
            Reset(); Title=ReadTitle(folder);
            if(File.Exists(EditFile)) RestoreEdit();
        }
        void Reset()
        {
            Timecode=0; lastTime=-1; LastFolder=null; Status();
            Takes=new TakeSession(Track.Folder,Track.Duration,new EditTrack(Track.Duration));
            Edit.Manual.Range=Mathf.Clamp(Track.Radius*5,10,60000);
        }
        internal void SaveEdit()
        {
            if(RecordingCamera) return;
            Edit.Save(EditFile); Status("已保存机位");
        }
        internal void RestoreEdit()
        {
            if(RecordingCamera) return;
            Takes=new TakeSession(Track.Folder,Track.Duration,EditTrack.Load(EditFile,Track.Duration));
            Seek(Edit.Start);
        }
        internal void StartCamera()
        {
            if(!Viewing || !FlightDriver.Pause || Exposing || Encoding || RecordingCamera) return;
            Takes.Start();
            Seek(Edit.Start);
            lastTime=-1; Play=true; LastFolder=null;
            Status();
        }
        internal void FinishCamera()
        {
            if(!RecordingCamera) return;
            Play=false;
            try
            {
                Takes.Sample(Timecode);
                if(!Takes.Finish(Timecode)) { Status("运镜片段太短，请播放轨迹后再结束。"); return; }
                Status("运镜已保存");
            }
            catch(Exception e)
            {
                Debug.LogWarning("[ReCam] Could not save camera take: "+e);
                if(RecordingCamera) { Report(e); return; }
                Status("运镜已录完，但文件保存失败。");
            }
            Seek(Edit.Start);
        }
        internal void DiscardCamera()
        {
            Takes.Discard();
            Seek(Edit.Start);
            Status("已还原之前的机位");
        }
        internal void PreviousCamera()
        {
            Takes.Restore();
            Seek(Edit.Start);
            Status("已还原之前的机位");
        }
        internal void LoadTake(int index)
        {
            Takes.Load(index);
            Seek(Edit.Start);
            LastFolder=null;
            Status();
        }
        internal void Csv()
        {
            string path=Path.Combine(Track.Folder,"telemetry.csv");
            Track.ExportCsv(path); Status("已导出 {0}",path);
        }
        internal void Enter()
        {
            if(Viewing) return;
            if(Exposing || Encoding) throw new InvalidOperationException("请先完成当前视频导出。");
            if(Track==null || Track.Count<2 || Track.Duration<=0) throw new InvalidOperationException("至少需要两帧。");
            if(!HighLogic.LoadedSceneIsFlight || FlightGlobals.ActiveVessel==null ||
                FlightGlobals.ActiveVessel.mainBody.bodyName!=Track.BodyName)
                throw new InvalidOperationException(Track.RequiredBodyMessage);
            if(ShotDirector.CameraToolsActive) throw new InvalidOperationException("CameraTools 正在运镜，请先停止它的镜头。");
            stage=new ReplayStage();
            try
            {
                InputLockManager.SetControlLock(ControlTypes.ALL_SHIP_CONTROLS_ALLOW_UIMODE | ControlTypes.PAUSE |
                    ControlTypes.TIMEWARP | ControlTypes.MAP | ControlTypes.CAMERAMODES | ControlTypes.CAMERACONTROLS |
                    ControlTypes.VESSEL_SWITCHING | ControlTypes.QUICKSAVE | ControlTypes.QUICKLOAD,Lock);
                ownPause=!FlightDriver.Pause;
                if(ownPause) FlightDriver.SetPause(true,false);
                if(!FlightDriver.Pause) throw new InvalidOperationException("暂停实飞失败，无法重拍。");
                exitAfterKeyUp=false;
                Play=false; lastTime=-1; Status();
            }
            catch { Leave(); throw; }
        }
        internal void Seek(double time)
        {
            playback.Reset();
            Play=false;
            Timecode=Math.Max(0,Math.Min(Track.Duration,time));
        }
        internal void TogglePlay()
        {
            playback.Reset();
            if(RecordingCamera) { Play=!Play; Status(); return; }
            if(!Play && (Timecode>=Edit.End || Timecode<Edit.Start ||
                (FullPlayback && Timecode+PlaybackPlan.Step>=Edit.End-1e-10))) Timecode=Edit.Start;
            Play=!Play;
        }
        internal void BeginExport()
        {
            if(Exposing || Encoding) return;
            if(RecordingCamera) throw new InvalidOperationException("录制运镜时请先结束或放弃本次运镜。");
            if(!Viewing || !FlightDriver.Pause) throw new InvalidOperationException("暂停实飞失败，无法重拍。");
            plan=ExportPlan;
            if(plan.Count>ReplayClip.MaxOfflineFrames) throw new InvalidOperationException("单段达到录制上限，已停止");
            if(!FramesOnly && ReplayExporter.FindFFmpeg()==null)
                throw new InvalidOperationException("找不到 FFmpeg。请安装 FFmpeg 或设置 RECAM_FFMPEG。");
            if(Hdr && Dolby && !FramesOnly) ReplayExporter.CheckVisionTools();
            Seek(plan.Start);
            sound.ClosePreview();
            index=0; aborted=false; lastTime=-1;
            writer=new ReplayRecorder(Path.Combine(Track.Folder,"Renders"),SourceWidth,SourceHeight,0,SourceFps,
                98,Flip,Hdr,true,QualitySettings.activeColorSpace==ColorSpace.Linear,Quality==1 || FramesOnly,workers:CpuWorkers);
        }
        internal void CancelExport()
        {
            aborted=true; writer?.Stop(); encoder?.Cancel();
        }
        internal void Tick()
        {
            try
            {
                if(Recording || SavingAudio) sound.Tick(Track.Duration);
                if(Viewing && (!FlightDriver.Pause || ShotDirector.CameraToolsActive)) Leave();
                // Keep the PAUSE lock until KSP's PauseMenu has consumed Esc's key-up.
                if(Viewing && exitAfterKeyUp)
                {
                    exitAfterKeyUp=false;
                    if(RecordingCamera) FinishCamera();
                    else Leave();
                }
                if(Viewing && Input.GetKeyUp(KeyCode.Escape)) exitAfterKeyUp=true;
                if(Exposing)
                {
                    if(writer.Issue!=null && !writer.Closing) writer.Stop();
                    if(writer.Finished) FinalizeFrames();
                }
                if(encoder!=null && !encoder.Busy)
                {
                    if(encoder.Succeeded) Status("已导出 {0}",encoder.OutputFile);
                    else Status(string.IsNullOrEmpty(encoder.Error)?encoder.Status:encoder.Error);
                    encoder.Dispose(); encoder=null;
                }
                if(Viewing && Play && !Exposing)
                {
                    double next=FullPlayback ? playback.Next(Timecode,Time.unscaledDeltaTime,PlaybackPlan)
                        : Timecode+Time.unscaledDeltaTime*Edit.Speed;
                    if(next>=Edit.End-1e-10)
                    {
                        if(RecordingCamera) { Timecode=Edit.End; FinishCamera(); }
                        else if(FullPlayback) Play=false;
                        else Seek(Edit.End);
                    }
                    else Timecode=next;
                }
                if(Viewing) sound.Sync(Timecode,Edit.Speed,Play && !Exposing && !Encoding);
            }
            catch(Exception e) { Leave(); Report(e); }
        }
        void FinalizeFrames()
        {
            var done=writer; writer=null;
            if(done.Clip!=null) LastFolder=done.Clip.Folder;
            if(done.Issue!=null) { Status(done.Issue); return; }
            if(aborted) { Status("导出已取消"); return; }
            if(done.Clip==null || done.Written!=plan.Count || done.Clip.Paths.Length!=plan.Count)
            {
                Status("重拍帧数不符，应有 {0} 帧，实际写入 {1} 帧。",plan.Count,done.Written);
                Debug.LogWarning("[ReCam] Studio: "+Info);
                Leave();
                return;
            }
            if(FramesOnly) { Status("已导出 {0}",LastFolder); return; }
            var c=done.Clip;
            encoder=new ReplayExporter { AudioFile=sound.FileName,AudioStart=plan.Start,AudioSpeed=plan.Step*plan.Rate };
            encoder.Export(c.Paths,c.Seconds,Path.Combine(LastFolder,"ReCam.mp4"),Fps,false,SourceFps!=Fps,c.Fps,
                Half?Width:0,Half?Height:0,Hdr,Hdr && Dolby?"auto":null);
        }

        // Fixed steps make the fly-by station independent of preview FPS and seeking direction.
        Vector3 Anchor(Rig mode)
        {
            if(mode==Rig.Drone) return Track.PositionAt(Edit.Start);
            if(mode!=Rig.FlyBy) { lastTime=-1; return Track.Center; }
            double start=Math.Min(Edit.Start,Timecode);
            if(lastTime<start || Timecode<lastTime || FlyRange!=lastLimit || anchorTime<start)
                anchorTime=lastTime=start;
            lastLimit=FlyRange;
            var pos=Track.PositionAt(anchorTime);
            if(FlyRange>0)
            {
                double step=Math.Max(.1,Track.Duration/12000);
                while(lastTime+step<=Timecode)
                {
                    lastTime+=step;
                    var point=Track.PositionAt(lastTime);
                    if((pos-point).sqrMagnitude>FlyRange*FlyRange) { pos=point; anchorTime=lastTime; }
                }
            }
            return pos;
        }
        internal void Render(Library state,bool atmo)
        {
            try
            {
                if(!FlightDriver.Pause) { Leave(); return; }
                if(Exposing && writer.Closing) return;
                if(RecordingCamera) Takes.Sample(Timecode);
                int frames=Exposing && !writer.Synchronous ? Batch : 1;
                for(int i=0;i<frames;i++)
                {
                    if(Exposing)
                    {
                        if(!writer.CanAccept) break;
                        Timecode=plan.At(index);
                    }
                    var key=Edit.Sample(Timecode);
                    int w=Exposing?SourceWidth:PreviewWidth;
                    int h=Exposing?SourceHeight:PreviewHeight;
                    if(!Exposing)
                    {
                        var next=new PreviewStamp { Pose=key, Time=Timecode, Anchor=Edit.Start, Width=w, Height=h,
                            Revision=state.Revision, Lens=state.Lens.Lens, MirrorAt=state.Lens.ReflectorAt,
                            SensorWidth=StudioCamera.Gate(state.Camera,state.Lens.SensorWidth),
                            Camera=state.Camera,Filter=state.Applying, Ship=Ship, Route=Route, Hud=Hud, Hdr=Hdr, FlyRange=FlyRange };
                        if(stage.Output && stage.Output.IsCreated() && cached.Matches(next)) return;
                        cached=next;
                    }
                    else cached=default;
                    Track.ToggleView(Ship,Route);
                    Track.Show(Timecode);
                    stage.Draw(owner,state,atmo,Track,key,Anchor(key.Mode),w,h,Hdr,Hud,Timecode);
                    if(!Exposing || !writer.TryFrame(stage.Output,index)) break;
                    if(++index==plan.Count) { writer.Stop(); break; }
                }
            }
            catch(Exception e) { Leave(); Report(e); }
        }
        internal void DrawFrame(bool hidden)
        {
            if(stage.Output && Event.current.type==EventType.Repaint)
            {
                var rect=new Rect(0,0,Screen.width,Screen.height);
                var tint=GUI.color;
                GUI.color=Color.black;
                GUI.DrawTexture(rect,Texture2D.whiteTexture,ScaleMode.StretchToFill,false);
                GUI.color=Color.white;
                GUI.DrawTexture(rect,stage.Output,ScaleMode.ScaleToFit,false);
                GUI.color=tint;
            }
            if(!hidden) GUI.Box(new Rect(Screen.width/2-225,4,450,29),
                L.T("暂停飞行中")+"    "+(RecordingCamera?L.T(Play?"运镜录制中":"暂停构图")+"   ":"")+
                (Exposing ? Info : Timecode.ToString("F2")+" s")+"    /    Esc");
        }
        internal void Leave()
        {
            sound.ClosePreview();
            Play=false;
            exitAfterKeyUp=false;
            if(RecordingCamera)
            {
                FinishCamera();
                if(RecordingCamera) Takes.Discard();
            }
            if(Exposing) CancelExport();
            if(stage==null) return;
            var old=stage; stage=null;
            CameraApi.Clear(owner);
            try { Track?.Hide(); old.Dispose(); }
            finally
            {
                InputLockManager.RemoveControlLock(Lock);
                bool resume=ownPause; ownPause=false;
                if(resume && HighLogic.LoadedSceneIsFlight && FlightDriver.Pause) FlightDriver.SetPause(false,false);
            }
        }
        internal void Report(Exception e)
        {
            Debug.LogWarning("[ReCam] Studio: "+e);
            const string renderPrefix="Replay RenderTexture ";
            string detail=e.Message;
            if(Track!=null && detail==Track.RequiredBodyMessage)
                Status("请返回天体 {0} 后再重拍。",Track.BodyName);
            else if(detail.StartsWith(renderPrefix,StringComparison.Ordinal))
                Status("无法创建 {0} 的重拍渲染目标。",detail.Substring(renderPrefix.Length));
            else Status(DiagnosticKey(detail));
        }
        static string DiagnosticKey(string detail)
        {
            switch(detail)
            {
                case "Invalid or oversized ReCam flight data.": return "飞行数据无效或过大。";
                case "Recording requires a loaded, unpacked vessel.": return "录制需要已加载且正在进行物理模拟的飞船。";
                case "Recording ended after vessel, physics or celestial body change.": return "飞船、物理模拟状态或天体已改变，录制结束。";
                case "Game time moved backwards.": return "游戏时间发生回退。";
                case "No visible vessel meshes.": return "找不到可见的飞船网格。";
                case "Finish recording at least two samples first.": return "请先录制至少两个采样点并结束录制。";
                case "No compatible part meshes for this replay.": return "找不到与此回放兼容的部件网格。";
                case "HUD shader unavailable.": return "HUD 着色器不可用。";
                case "Could not draw replay telemetry.": return "无法绘制回放遥测数据。";
                case "Invalid ReCam camera key.": return "机位关键帧无效。";
                case "Camera key out of range.": return "机位关键帧参数超出范围。";
                case "2048 keys": return "最多支持 2048 个机位关键帧。";
                case "Camera file too large.": return "机位文件过大。";
                case "Unknown camera format": return "无法识别机位文件格式。";
                case "Invalid IN/OUT": return "入点或出点无效。";
                case "ARGBHalf": return "HDR 需要浮点渲染目标";
                default: return detail;
            }
        }
        internal void Stop()
        {
            Finish(); Leave(); CancelExport();
        }
        public void Dispose()
        {
            Stop(); sound.Dispose(); Track?.Dispose(); encoder?.Dispose();
        }
    }
}
