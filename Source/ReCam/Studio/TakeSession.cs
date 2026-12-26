using System;
using System.Globalization;
using System.IO;

namespace ReCam
{
    // Free camera recordings live alongside the flight. Only the explicit Save
    // Camera command can replace camera.csv. Original telemetry stays immutable.
    internal sealed class TakeSession
    {
        readonly string folder;
        readonly double length;
        FreeTake capture;
        EditTrack previous;
        string previousFile;
        internal string CurrentFile { get; private set; }
        internal EditTrack Edit { get; private set; }
        internal bool Recording => capture!=null;
        internal bool CanRestore => !Recording && previous!=null;
        internal string[] Files { get; private set; }=Array.Empty<string>();

        internal TakeSession(string flight, double duration, EditTrack edit)
        {
            folder=Path.Combine(flight,"CameraTakes");
            length=duration;
            Edit=edit;
        }

        internal void Start()
        {
            if(Recording) return;
            capture=new FreeTake(Edit,Edit.Start);
            Edit=capture.Edit;
        }

        internal void Sample(double time) => capture?.Sample(time);

        internal void Discard()
        {
            if(!Recording) return;
            Edit=capture.Previous;
            capture=null;
        }

        // Commit in memory first so a full disk never destroys the new shot.
        internal bool Finish(double time)
        {
            if(!Recording) return false;
            var next=capture.Finish(time);
            if(next==null) return false;
            previous=capture.Previous;
            previousFile=CurrentFile;
            capture=null;
            Edit=next;
            CurrentFile=null;
            Directory.CreateDirectory(folder);
            string path=Path.Combine(folder,"camera-"+DateTime.Now.ToString("yyyyMMdd-HHmmss-fff",CultureInfo.InvariantCulture)+
                "-"+Guid.NewGuid().ToString("N").Substring(0,6)+".csv");
            Edit.Save(path);
            CurrentFile=path;
            return true;
        }

        internal void Restore()
        {
            if(!CanRestore) return;
            Edit=previous;
            CurrentFile=previousFile;
            previous=null; previousFile=null;
        }

        internal void Refresh()
        {
            Files=Directory.Exists(folder)?Directory.GetFiles(folder,"camera-*.csv"):Array.Empty<string>();
            Array.Sort(Files,StringComparer.Ordinal);
            Array.Reverse(Files);
        }

        internal void Load(int index)
        {
            if(Recording || (uint)index>=(uint)Files.Length) throw new InvalidOperationException();
            var path=Files[index];
            var loaded=EditTrack.Load(path,length);
            previous=Edit; previousFile=CurrentFile;
            Edit=loaded; CurrentFile=path;
        }
    }
}
