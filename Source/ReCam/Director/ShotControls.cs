using System;
using System.Globalization;
using UnityEngine;

namespace ReCam
{
    public sealed partial class ShotDirector
    {
        private string duration = "30", orbit = "180";
        private bool editing, durationEdited;

        internal void ToggleMove(CameraSettings settings)
        {
            if (Playing) Stop();
            else if (ApplyChanges()) Play(settings);
        }

        internal void TogglePause()
        {
            if (Playing) paused = !paused;
        }

        public void Draw(CameraSettings settings,bool canPlay)
        {
            GUILayout.Label(Playing
                ? (paused ? L.T("暂停   ") : L.T("播放   ")) + elapsed.ToString("0.0") + " / " + path.Duration.ToString("0.0") + L.T(" 秒")
                : L.T("镜头轨迹   ") + path.Count + L.T(" 帧    ") + path.Duration.ToString("0.##") + L.T(" 秒"));
            GUILayout.BeginHorizontal();
            bool enabled=GUI.enabled;
            GUI.enabled=enabled && canPlay;
            if (GUILayout.Button(Playing ? L.T("重新播放") : L.T("播放") + "   F6") && ApplyChanges()) Play(settings);
            GUI.enabled=enabled && Playing;
            if (GUILayout.Button((paused ? L.T("继续") : L.T("暂停")) + "   F7")) TogglePause();
            if (GUILayout.Button(L.T("停止") + "   F6")) Stop();
            GUI.enabled=enabled;
            GUILayout.EndHorizontal();
            if (Playing)
            {
                float position = FocalSlider.Range(Progress);
                if (Mathf.Abs(position - Progress) > 0.00001f) elapsed = position * path.Duration;
            }
            GUILayout.Label(L.Message(Status));
            GUILayout.Space(5);
            GUILayout.BeginHorizontal();
            GUILayout.Label(L.T("时长 s"));
            string seconds = GUILayout.TextField(duration, 10, GUILayout.Width(78));
            if (seconds != duration) { duration = seconds; durationEdited = true; }
            if (GUILayout.Button(L.T("应用路径"))) ApplyChanges();
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            GUILayout.Label(L.T("环绕角 °"));
            orbit = GUILayout.TextField(orbit, 7, GUILayout.Width(75));
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            Preset(L.T("环绕"), Move.Orbit, settings);
            Preset(L.T("推进"), Move.Push, settings);
            Preset(L.T("拉远"), Move.Pull, settings);
            Preset(L.T("跟拍"), Move.Follow, settings);
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            Preset(L.T("等比推拉变焦"), Move.DollyZoom, settings);
            Preset(L.T("低角度发射"), Move.Launch, settings);
            Preset(L.T("回收塔俯冲"), Move.Recovery, settings);
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            Preset(L.T("定点追踪"), Move.Ground, settings);
            Preset(L.T("左过顶"), Move.Over, settings);
            Preset(L.T("右过顶"), Move.Reverse, settings);
            Preset(L.T("盘旋追焦"), Move.Spiral, settings);
            GUILayout.EndHorizontal();
            if (groundMode) GUILayout.Label(L.T("机位锁在首帧的经纬度和高度，持续跟踪飞船。"));
            offsetX = Slide(L.T("水平取景"), offsetX, -.4f, .4f);
            offsetY = Slide(L.T("垂直取景"), offsetY, -.4f, .4f);
            lead = Slide(L.T("速度前视 s"), lead, 0, 2);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button(L.T("构图居中"))) offsetX = offsetY = lead = 0;
            if (GUILayout.Button(editing ? L.T("收起关键帧") : L.T("编辑关键帧"))) editing = !editing;
            GUILayout.EndHorizontal();
            if (!editing) return;
            GUILayout.Label(L.T("秒，环绕角，俯仰角，距离 m，焦距 mm"));
            draft = GUILayout.TextArea(draft, 8192, GUILayout.MinHeight(96));
            GUILayout.BeginHorizontal();
            if (GUILayout.Button(L.T("应用路径"))) ApplyChanges();
            if (GUILayout.Button(L.T("撤销编辑"))) ResetDraft();
            if (GUILayout.Button(L.T("复制"))) GUIUtility.systemCopyBuffer = draft;
            GUILayout.EndHorizontal();
        }

        private void ResetDraft()
        {
            draft = path.ToString();
            duration = path.Duration.ToString("0.######", CultureInfo.InvariantCulture);
            durationEdited = false;
        }

        internal bool ApplyChanges()
        {
            bool edited = draft != path.ToString();
            if (!edited && !durationEdited) return true;
            ShotPath next = path;
            string error = edited ? ShotPath.Parse(draft, out next) : null;
            if (error == null && durationEdited)
            {
                double.TryParse(duration.Replace(',', '.'), NumberStyles.Float,
                    CultureInfo.InvariantCulture, out double seconds);
                error = next.Retime(seconds, out next);
            }
            if (error != null) { Status = error; return false; }
            SetPath(next, !edited && groundMode);
            return true;
        }

        private static float Slide(string label, float current, float min, float max)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label(label);
            GUILayout.Label(current.ToString("0.00"), GUILayout.Width(60));
            GUILayout.EndHorizontal();
            return FocalSlider.Range(current,min,max);
        }

        private void Preset(string label, Move move, CameraSettings settings)
        {
            if (!GUILayout.Button(label)) return;
            if (!Number(duration, .5f, 300, out float seconds))
            {
                Status = "时长应为 0.5 到 300 秒。";
                return;
            }
            if (!Number(orbit, -3600, 3600, out float angle))
            {
                Status = "环绕角应在 ±3600° 内。";
                return;
            }
            Stop();
            double distance = 125, pitch = 12, size = 35;
            if (ExternalView && FlightGlobals.ActiveVessel != null && !CameraBusy)
            {
                var craft = FlightGlobals.ActiveVessel;
                Vector3 offset = FlightCamera.fetch.transform.position - craft.CoM;
                distance = Mathf.Clamp(offset.magnitude, 2, 60000);
                pitch = Mathf.Asin(Mathf.Clamp(Vector3.Dot(offset.normalized, LocalUp(craft)), -1, 1)) * Mathf.Rad2Deg;
                size = Mathf.Clamp(craft.vesselSize.magnitude, 5, 1000);
            }
            string error = Import(ShotTemplates.Build(move, seconds, angle, pitch, distance,
                settings.FocalLength, size));
            if (error != null) Status = error;
            else groundMode = move == Move.Ground;
        }

        private static bool Number(string text, float min, float max, out float number) =>
            float.TryParse(text.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out number)
            && number >= min && number <= max;
    }
}
