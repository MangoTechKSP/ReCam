using System;
using UnityEngine;

namespace ReCam
{
    public sealed partial class ReCamScene
    {
        bool directedRecording, moveQueued, recordQueued, editingScript;
        string queuedCsv;
        bool MoveReady => running && !failed && state.Scene==Flight && !vehicleCabin && !FlightDriver.Pause &&
            !ShotDirector.CameraBusy && !director.DroneActive && !studio.Viewing && !replay.Playing;

        // IMGUI can run after the world camera. Start both operations on the
        // next Update, before the first pose and before binding the image hook.
        void PlayProgram(string csv,bool record)
        {
            queuedCsv=csv;
            moveQueued=true;
            recordQueued=record;
        }

        void StartQueuedMove()
        {
            if(!moveQueued) return;
            moveQueued=false;
            string csv=queuedCsv;
            queuedCsv=null;
            if(!MoveReady || directedRecording || (recordQueued && (studio.Busy || replay.Busy)))
            {
                ViewWarning("请先切回飞行外景并停止录像、回放或运镜。");
                return;
            }
            if(csv!=null)
            {
                string error=director.Import(csv);
                if(error!=null) { ViewWarning(error); return; }
            }
            else if(!director.ApplyChanges()) return;
            if(!director.Play(state.Lens)) { ViewWarning(director.Status); return; }
            if(!recordQueued) return;
            if(!replay.BeginDirected(state.RecordSound,state.CpuWorkers))
            {
                director.Stop();
                ViewWarning("请先切回飞行外景并停止录像、回放或运镜。");
                return;
            }
            directedRecording=true;
            if(visible) Toggle();
            ResetTop();
        }

        void EndDirectedMove()
        {
            moveQueued=false;
            if(!directedRecording) return;
            directedRecording=false;
            if(director.Playing) director.Stop();
            if(replay.IsRecording) replay.EndDirected();
            // Also surface errors if the recorder already stopped on its own.
            if(!failed && isActiveAndEnabled && state.Scene==Flight && CurrentScene()==Flight)
            {
                page=4; options=false; replayMode=VideoTab; ResetPage();
                if(!visible && !hidden) Toggle();
            }
        }

        void DrawMotion()
        {
            bool before=GUI.enabled;
            GUI.enabled=before && MoveReady && !studio.Busy && !replay.Busy && !director.Playing;
            if(GUILayout.Button(L.T("运镜并录制")+"    ·    MP4",GUILayout.Height(34))) PlayProgram(null,true);
            GUI.enabled=before;
            director.Draw(state.Lens,MoveReady && !directedRecording);
        }

        void DrawDirectedStatus()
        {
            if(Event.current.type!=EventType.Repaint) return;
            var t=TimeSpan.FromSeconds(director.CurrentTime);
            var rect=new Rect(Screen.width*.5f-105,10,210,28);
            GUI.Box(rect,"REC   "+t.ToString(@"mm\:ss")+"    ·    F7   II    F6   "+L.T("停止"));
            var previous=GUI.color;
            GUI.color=new Color(1,.17f,.12f);
            GUI.DrawTexture(new Rect(rect.x+8,rect.y+10,7,7),Texture2D.whiteTexture);
            GUI.color=previous;
        }
    }
}
