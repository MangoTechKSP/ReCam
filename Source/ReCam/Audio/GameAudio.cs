using System;
using UnityEngine;
using Object=UnityEngine.Object;

namespace ReCam
{
    // Main-thread lifetime of a non-destructive tap on KSP's existing listener.
    internal sealed class GameAudio : IDisposable
    {
        readonly AudioTimeline timeline;
        AudioListener listener;
        GameAudioTap tap;
        double latest;
        float nextSearch;
        bool stopped;
        string failure;
        internal bool Finished => timeline==null || timeline.Finished;
        internal string Issue => failure ?? timeline?.Issue;

        internal GameAudio(string folder)
        {
            try
            {
                int rate=AudioSettings.outputSampleRate;
                timeline=new AudioTimeline(folder,rate>0 ? rate : 48000);
                LocateListener();
            }
            catch(Exception error) { failure=error.Message; Stop(0); }
        }

        void LocateListener()
        {
            if(listener && listener.isActiveAndEnabled && tap && tap.isActiveAndEnabled) return;
            Detach();
            float now=Time.unscaledTime;
            if(now<nextSearch) return;
            nextSearch=now+.25f;
            foreach(var candidate in Object.FindObjectsOfType<AudioListener>())
            {
                if(!candidate.isActiveAndEnabled) continue;
                listener=candidate;
                tap=candidate.gameObject.AddComponent<GameAudioTap>();
                tap.hideFlags=HideFlags.HideInInspector|HideFlags.DontSave;
                tap.Capture=timeline.Capture;
                return;
            }
        }

        internal void Tick(double sourceTime)
        {
            if(stopped) return;
            try
            {
                if(Finished || timeline.Issue!=null) { Stop(latest); return; }
                LocateListener();
                latest=sourceTime;
                timeline.Tick(sourceTime);
            }
            catch(Exception error) { failure=error.Message; Stop(latest); }
        }

        void Detach()
        {
            if(!ReferenceEquals(tap,null)) tap.Capture=null;
            if(tap) Object.Destroy(tap);
            tap=null; listener=null;
        }

        internal void Stop(double finalSeconds)
        {
            if(stopped) return;
            stopped=true;
            try { Detach(); }
            catch(Exception error) { failure=error.Message; }
            finally { timeline?.Stop(finalSeconds); }
        }

        public void Dispose() => Stop(latest);
    }
}
