using System;
using System.IO;
using UnityEngine;

namespace ReCam
{
    // A recording and its previews share one timeline. Wait for the WAV's
    // atomic rename without blocking IMGUI or the main game loop.
    internal sealed class ReplaySound : IDisposable
    {
        GameAudio capture;
        PreviewAudio preview;
        string folder;
        bool stopping;
        internal string FileName { get; private set; }
        internal bool Warning { get; private set; }
        internal bool Saving => stopping && capture!=null;

        internal void Load(string directory)
        {
            ClosePreview();
            folder=directory;
            Warning=false;
            string path=Path.Combine(directory,"audio.wav");
            FileName=File.Exists(path) ? path : null;
        }

        internal void Begin(string directory,bool enable)
        {
            Load(directory);
            if(enable) capture=new GameAudio(folder);
        }

        internal void Tick(double seconds)
        {
            if(capture==null) return;
            if(!stopping) capture.Tick(seconds);
            if(!stopping || !capture.Finished) return;
            var issue=capture.Issue;
            capture.Dispose();
            capture=null;
            stopping=false;
            Load(folder);
            Warning=issue!=null || FileName==null;
            if(Warning) Debug.LogWarning("[ReCam] Game audio: "+(issue ?? "No audio samples received."));
        }

        internal void Stop(double seconds)
        {
            if(capture==null || stopping) return;
            stopping=true;
            capture.Stop(seconds);
            Tick(seconds);
        }

        internal void Sync(double seconds,float speed,bool play)
        {
            if(FileName==null || Saving) return;
            if(preview==null && play) preview=new PreviewAudio(FileName);
            preview?.Sync(seconds,speed,play);
        }

        internal void ClosePreview()
        {
            preview?.Dispose();
            preview=null;
        }

        public void Dispose()
        {
            ClosePreview();
            capture?.Dispose();
            capture=null;
        }
    }
}
