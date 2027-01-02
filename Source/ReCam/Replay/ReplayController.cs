using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Threading.Tasks;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ReCam
{
    internal static class ReplayDisplay
    {
        internal static string Percent(double percent) =>
            percent.ToString("F2", CultureInfo.InvariantCulture) + "%";

        internal static string Encoding(ReplayExporter exporter) =>
            L.Message(exporter.Status) + "  ·  CPU  " + Percent(exporter.ProgressPercent);

        internal static ProcessStartInfo FolderRequest(string folder, RuntimePlatform platform)
        {
            string path = Path.GetFullPath(folder);
            if (platform == RuntimePlatform.WindowsPlayer || platform == RuntimePlatform.WindowsEditor)
                return new ProcessStartInfo(path) { UseShellExecute = true, Verb = "open" };
            bool mac = platform == RuntimePlatform.OSXPlayer || platform == RuntimePlatform.OSXEditor;
            // File URIs preserve spaces, quotes and non-ASCII paths as one argument.
            return new ProcessStartInfo(mac ? "/usr/bin/open" : "xdg-open", new Uri(path).AbsoluteUri)
                { UseShellExecute = false, CreateNoWindow = true };
        }

        internal static void OpenFolder(string folder)
        {
            Directory.CreateDirectory(folder);
            using (Process.Start(FolderRequest(folder, Application.platform))) { }
        }
    }

    /// <summary>Records the final game camera only. Never pauses or seeks KSP simulation time.</summary>
    public sealed class ReplayController : IDisposable
    {
        private static readonly int[] CaptureRates = { 15, 24, 30, 60, 120 };
        private static readonly int[] OutputRates = { 24, 30, 60, 120 };
        private static readonly int[] Heights = { 720, 1080, 0 };
        private static readonly float[] Speeds = { .25f, .5f, 1, 2 };
        private static readonly string[] RatesUI = { "15", "24", "30", "60", "120" };
        private static readonly string[] OutputUI = { "24", "30", "60", "120" };
        private static readonly string[] SizeUI = { "720p", "1080p", "原尺寸" };
        private static readonly string[] QualityUI = { "轻量 JPG 88", "精细 JPG 98" };
        private static readonly string[] SpeedUI = { "0.25×", "0.5×", "1×", "2×" };
        private static readonly GUILayoutOption[] Column = { GUILayout.Width(92) };
        private readonly string root = RecordingPaths.Root(KSPUtil.ApplicationRootPath);
        private ReplayExporter exporter;
        private ReplayRecorder recorder;
        private readonly ReplaySound sound = new ReplaySound();
        internal bool RecordSound = true;
        internal int CpuWorkers { get; set; }
        private double audioEpoch;
        private ReplayClip clip;
        private Task<ReplayClip> loading;
        private Task<byte[]> read;
        private Texture2D decoded;
        private enum AfterSave { None, ReplayRecent, ExportMp4 }
        private AfterSave afterSave;
        private bool recording, replay, paused, flip, upscale, flow = true;
        private int rate = 2, size = 1, quality = 1, speed = 2, outputRate = 2, seekId, readId;
        private int loadedFrame = -1, readingFrame;
        private double position, last;
        private string note;
        private object[] noteValues;
        void Note(string text,params object[] values)
        {
            note=text;
            noteValues=values;
        }
        private static double Now => (double)Stopwatch.GetTimestamp() / Stopwatch.Frequency;
        public bool NeedsFrame => recording || replay;
        public bool IsRecording => recording;
        public bool Playing => replay;
        internal bool Busy => recording || replay || recorder != null || loading != null || (exporter != null && exporter.Busy);

        // Both entry points use the panel's resolution, rate, JPEG quality and orientation.
        // The first rendered frame supplies the actual dimensions and starts the audio clock.
        internal bool BeginDirected(bool sound, int workers)
        {
            if (Busy) return false;
            RecordSound = sound;
            CpuWorkers = Math.Max(0, Math.Min(4, workers));
            ClearExportStatus();
            afterSave = AfterSave.None;
            note = null;
            recording = true;
            return true;
        }

        internal void EndDirected()
        {
            if (recording) Finish(AfterSave.ExportMp4);
        }

        public void Tick()
        {
            if (recorder != null)
            {
                if (recording && (recorder.Issue != null || recorder.Closing)) Finish();
                sound.Tick(Now-audioEpoch);
                if (recorder.Finished && !sound.Saving)
                {
                    recording = false;
                    if (recorder.Clip != null) clip = recorder.Clip;
                    else if (clip != null) sound.Load(clip.Folder);
                    if(recorder.Issue!=null) Note(recorder.Issue);
                    else Note("已保存 {0} 帧，队列繁忙跳过 {1} 帧",recorder.Written,recorder.Skipped);
                    // The final JPEGs and WAV must be closed before starting FFmpeg.
                    // Never reuse a previous clip after a failed recording.
                    var action = recorder.Clip == null ? AfterSave.None : afterSave;
                    recorder = null;
                    afterSave = AfterSave.None;
                    if (action == AfterSave.ReplayRecent) Play(true);
                    else if (action == AfterSave.ExportMp4) Export(true);
                }
            }
            if (loading != null && loading.IsCompleted)
            {
                if (loading.IsFaulted) Note(loading.Exception.GetBaseException().Message);
                else { clip = loading.Result; sound.Load(clip.Folder); Note("已读取 " + Path.GetFileName(clip.Folder)); }
                loading = null;
            }
            if (!replay) return;
            double now = Now;
            if (!paused && loadedFrame >= 0)
            {
                position = Math.Min(clip.Duration, position + (now - last) * Speeds[speed]);
                if (position >= clip.Duration) paused = true;
            }
            last = now;
            sound.Sync(position+clip.FirstSecond,Speeds[speed],!paused && loadedFrame>=0);
            try
            {
                if (read != null && read.IsCompleted)
                {
                    var completed = read;
                    read = null;
                    if (completed.IsFaulted)
                    {
                        var error = completed.Exception.GetBaseException();
                        if (seekId == readId) throw error;
                    }
                    else if (seekId == readId)
                    {
                        if (decoded == null) decoded = new Texture2D(2, 2, TextureFormat.RGB24, false)
                            { hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Clamp };
                        if (!ImageConversion.LoadImage(decoded, completed.Result, false))
                            throw new InvalidDataException("回放帧解码失败");
                        loadedFrame = readingFrame;
                    }
                }
                int wanted = clip.At(position);
                if (read == null && loadedFrame != wanted)
                {
                    var current = clip;
                    readId = seekId;
                    readingFrame = wanted;
                    read = Task.Run(() => current.Read(wanted));
                }
            }
            catch (Exception e) { Note(e.Message); EndPlayback(); }
        }

        public void Render(RenderTexture frame, RenderTexture destination)
        {
            if (recording)
            {
                try
                {
                    if (recorder == null)
                    {
                        recorder = new ReplayRecorder(root, frame.width, frame.height, Heights[size],
                            CaptureRates[rate], quality == 0 ? 88 : 98, flip, workers: CpuWorkers);
                        sound.Begin(recorder.Folder,RecordSound);
                        audioEpoch=Now;
                    }
                    recorder.Capture(frame, Now);
                }
                catch (Exception e)
                {
                    Finish();
                    Note("录制失败。 " + e.Message);
                }
            }
            Graphics.Blit(replay && loadedFrame >= 0 && decoded != null ? (Texture)decoded : frame, destination);
        }

        private void Finish(AfterSave action = AfterSave.None)
        {
            recording = false;
            afterSave = action;
            if (recorder != null)
            {
                recorder.Stop();
                sound.Stop(recorder.Duration + 1d/CaptureRates[rate]);
            }
            else { afterSave = AfterSave.None; Note("尚未录到主相机画面"); }
        }

        private void Play(bool recent)
        {
            if (clip == null || recording || recorder != null) return;
            replay = true;
            paused = false;
            last = Now;
            position = recent ? Math.Max(0, clip.Duration - 10) : 0;
            seekId++;
        }

        private void EndPlayback()
        {
            sound.ClosePreview();
            replay = false;
            paused = false;
            seekId++;
            loadedFrame = -1;
            if (read != null)
            {
                read.ContinueWith(done => { _ = done.Exception; }, TaskContinuationOptions.OnlyOnFaulted);
                read = null;
            }
            if (decoded != null) Object.Destroy(decoded);
            decoded = null;
        }

        public void Stop()
        {
            if (recording) Finish();
            afterSave = AfterSave.None;
            EndPlayback();
        }

        public void Dispose()
        {
            Stop();
            sound.Dispose();
            exporter?.Dispose();
            exporter = null;
        }

        private static string TimeText(double value)
        {
            var t = TimeSpan.FromSeconds(value);
            return ((int)t.TotalMinutes).ToString("00") + ":" + t.Seconds.ToString("00") + "." + t.Milliseconds / 100;
        }

        private static int Pick(string label, int selected, string[] choices)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label(label, Column);
            int result = GUILayout.SelectionGrid(selected, L.List(choices), choices.Length);
            GUILayout.EndHorizontal();
            return result;
        }

        public void Draw(bool renderAvailable)
        {
            if (replay)
            {
                GUILayout.Label(L.T("画面回放中，游戏和飞行仍在继续"));
                GUILayout.Label(TimeText(position) + " / " + TimeText(clip.Duration));
                float seek = FocalSlider.Range((float)position, 0, (float)clip.Duration);
                if (Math.Abs(seek - (float)position) > .0001f)
                {
                    position = seek;
                    paused = true;
                    seekId++;
                }
                speed = Pick(L.T("播放速度"), speed, SpeedUI);
                GUILayout.BeginHorizontal();
                if (GUILayout.Button(paused ? L.T("继续播放") : L.T("暂停画面")))
                {
                    if (position >= clip.Duration) Play(false);
                    else paused = !paused;
                }
                if (GUILayout.Button(L.T("回到实时画面"))) EndPlayback();
                GUILayout.EndHorizontal();
                return;
            }

            if (recording)
            {
                if (recorder == null) GUILayout.Label(L.T("等待主相机送入画面…"));
                else
                {
                    GUILayout.Label(L.T("录制中  ") + TimeText(recorder.Duration) + "   " + recorder.Width + "×" + recorder.Height);
                    double fps = recorder.Duration > .5 ? recorder.Written / recorder.Duration : 0;
                    GUILayout.Label(recorder.Written + L.T(" 帧   ") + (recorder.Bytes >> 20) +
                        L.T(" MB   队列跳过 ") + recorder.Skipped + L.T(" 帧"));
                    if (fps > 0) GUILayout.Label(L.T("平均写入 ") + fps.ToString("0.0") + " fps   ·   CPU × " + recorder.Workers);
                }
                if (GUILayout.Button(L.T("停止并导出 MP4"))) EndDirected();
                GUILayout.Label(L.T("按录制尺寸和采样帧率原速导出，不插帧。保留原始帧。"));
                GUILayout.BeginHorizontal();
                if (GUILayout.Button(L.T("停止并保存"))) Finish();
                if (GUILayout.Button(L.T("停止并回放近 10 秒"))) Finish(AfterSave.ReplayRecent);
                GUILayout.EndHorizontal();
                GUILayout.Label(L.T("游戏仍在继续"));
                return;
            }
            if (recorder != null) { GUILayout.Label(sound.Saving ? L.T("正在保存录音…") : L.T("正在保存录制的最后几帧…")); return; }
            if (loading != null) { GUILayout.Label(L.T("正在读取录像索引…")); return; }
            if (exporter != null && exporter.Busy)
            {
                GUILayout.Label(ReplayDisplay.Encoding(exporter));
                if (GUILayout.Button(L.T("取消导出"))) exporter.Cancel();
                return;
            }
            bool enabled=GUI.enabled;
            if (!string.IsNullOrEmpty(note)) GUILayout.Label(noteValues.Length>0?L.Format(note,noteValues):L.Message(note));
            if (sound.Warning) GUILayout.Label(L.T("录音不完整，已保留画面。"));
            if (clip != null) DrawClip(renderAvailable);
            GUILayout.Label(L.T("录制主相机画面，不含界面"));
            GUI.enabled=enabled && renderAvailable;
            Color oldColor=GUI.backgroundColor;
            GUI.backgroundColor=new Color(1f,.5f,.47f);
            bool start=GUILayout.Button(L.T("开始录制")+"     ·     "+L.T(SizeUI[size])+"    /    "+RatesUI[rate]+" fps",GUILayout.Height(36));
            GUI.backgroundColor=oldColor;
            if(start) BeginDirected(RecordSound, CpuWorkers);
            if (GUILayout.Button(L.T("推荐设置")+"   ·   1080p   /   30 fps   /   JPG 98"))
            {
                size = 1;
                rate = 2;
                quality = 1;
            }
            size = Pick(L.T("录制尺寸"), size, SizeUI);
            rate = Pick(L.T("采样帧率"), rate, RatesUI);
            quality = Pick(L.T("画质"), quality, QualityUI);
            if (rate >= 3 || size == 2) GUILayout.Label(L.T("实际帧率受游戏帧率、显卡和磁盘限制"));
            flip = GUILayout.Toggle(flip, L.T("垂直翻转录制画面"));
            if (!SystemInfo.supportsAsyncGPUReadback)
                GUILayout.Label(L.T("此设备需同步读回，录制时可能降低帧率。"));
            GUI.enabled=enabled;
            GUILayout.Label(L.T("保存至 ReCam/，单段上限 8 GB"));
            GUILayout.BeginHorizontal();
            if (GUILayout.Button(L.T("读取磁盘中最近一段"))) { ClearExportStatus(); loading = Task.Run(() => ReplayClip.Latest(root)); }
            if (clip == null) FolderButton();
            GUILayout.EndHorizontal();
        }

        private void ClearExportStatus()
        {
            exporter?.Dispose();
            exporter = null;
        }

        private void FolderButton()
        {
            if (!GUILayout.Button(L.T("打开文件夹"))) return;
            try { ReplayDisplay.OpenFolder(clip?.Folder ?? root); }
            catch (Exception e) { Note(e.Message); }
        }

        private void DrawClip(bool renderAvailable)
        {
            bool enabled=GUI.enabled;
            GUILayout.Label(L.T("最近一段   ") + TimeText(clip.Duration) + "   " + clip.Paths.Length + L.T(" 帧"));
            if (exporter != null)
            {
                if (exporter.Succeeded) GUILayout.Label(L.T("已导出 ") + Path.GetFileName(exporter.OutputFile));
                else if (!string.IsNullOrEmpty(exporter.Error)) GUILayout.Label(L.Message(exporter.Error));
                else GUILayout.Label(L.Message(exporter.Status ?? ""));
            }
            GUILayout.BeginHorizontal();
            GUI.enabled=enabled && renderAvailable;
            if (GUILayout.Button(L.T("从头回放"))) Play(false);
            if (GUILayout.Button(L.T("回放近 10 秒"))) Play(true);
            GUI.enabled=enabled;
            FolderButton();
            GUILayout.EndHorizontal();
            GUILayout.Label(L.T("游戏仍在继续")+"   ·   "+(sound.FileName!=null?L.T("游戏声音"):L.T("无录音")));
            speed = Pick(L.T("回放和导出速度 ×"), speed, SpeedUI);
            outputRate = Pick(L.T("导出帧率"), outputRate, OutputUI);
            flow = GUILayout.Toggle(flow, L.T("运动补偿插帧（较慢）"));
            upscale = GUILayout.Toggle(upscale, L.T("导出 4K 视频（3840 × 2160）"));
            if (GUILayout.Button(L.T("导出 ") + (upscale ? "4K " : "") + OutputRates[outputRate] + " fps MP4")) Export();
            GUILayout.Space(8);
        }

        private void Export(bool quick = false)
        {
            try
            {
                if (exporter == null) exporter = new ReplayExporter();
                exporter.AudioFile=sound.FileName;
                exporter.AudioStart=clip.FirstSecond;
                string name = "ReCam-" + DateTime.Now.ToString("yyyyMMdd-HHmmss-fff", CultureInfo.InvariantCulture) + ".mp4";
                exporter.ExportRecording(clip.Paths, clip.Seconds, Path.Combine(clip.Folder, name),
                    quick ? clip.Fps : OutputRates[outputRate], !quick && upscale, !quick && flow,
                    clip.Fps, quick ? 1 : Speeds[speed]);
            }
            catch (Exception e) { Note("导出失败。 " + e.Message); }
        }
    }
}
