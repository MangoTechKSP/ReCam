using System;
using System.IO;
using System.Threading;
using UnityEngine;
using Object=UnityEngine.Object;

namespace ReCam
{
    // ReCam's own WAV sidecars use a 44-byte RIFF header and little-endian
    // stereo PCM16. All positions below are stereo sample frames, never bytes.
    internal sealed class PreviewStream : IDisposable
    {
        const int Header=44,Stride=4;
        readonly Stream input;
        readonly object gate=new object();
        readonly Thread reader;
        internal readonly int Rate,Frames;
        byte[] ready,spare;
        int first,count,requested=-1;
        double phase,step,lastTarget,lastClock,anchor,anchorClock,actualSpeed;
        float previousSpeed;
        bool playing,closed;

        internal PreviewStream(Stream input)
        {
            this.input=input;
            try
            {
                using(var r=new BinaryReader(input,System.Text.Encoding.ASCII,true))
                {
                    Check(r.ReadUInt32()==0x46464952);
                    long size=r.ReadUInt32();
                    Check(r.ReadUInt32()==0x45564157 && r.ReadUInt32()==0x20746d66 && r.ReadUInt32()==16);
                    Check(r.ReadUInt16()==1 && r.ReadUInt16()==2);
                    Rate=r.ReadInt32();
                    Check(Rate>=8000 && Rate<=192000 && r.ReadInt32()==Rate*Stride);
                    Check(r.ReadUInt16()==Stride && r.ReadUInt16()==16 && r.ReadUInt32()==0x61746164);
                    long bytes=r.ReadUInt32();
                    Check(bytes>=Stride && bytes%Stride==0 && bytes+36==size && bytes+Header<=input.Length);
                    Frames=(int)(bytes/Stride);
                }
                // Two windows with a quarter-second of overlap behind the playhead.
                // Total storage at 48 kHz is 864,000 bytes regardless of recording length.
                int capacity=Math.Min(Frames,Rate*2+Rate/4)*Stride;
                ready=new byte[capacity]; spare=new byte[capacity];
                reader=new Thread(Read) {Name="ReCam preview audio",IsBackground=true};
                reader.Start();
            }
            catch { input.Dispose(); throw; }
        }

        static void Check(bool valid)
        {
            if(!valid) throw new InvalidDataException("Unsupported ReCam WAV.");
        }

        void Read()
        {
            try
            {
                int loaded=-1;
                while(true)
                {
                    int page;
                    lock(gate)
                    {
                        while(!closed && requested==loaded) Monitor.Wait(gate);
                        if(closed) return;
                        page=requested;
                    }
                    int start=Math.Max(0,page*Rate-Rate/4);
                    int bytes=Math.Min(spare.Length/Stride,Frames-start)*Stride;
                    input.Position=Header+(long)start*Stride;
                    for(int used=0;used<bytes;)
                    {
                        int n=input.Read(spare,used,bytes-used);
                        if(n<=0) throw new EndOfStreamException();
                        used+=n;
                    }
                    lock(gate)
                    {
                        if(closed) return;
                        if(page!=requested) continue;
                        var previous=ready; ready=spare; spare=previous;
                        first=start; count=bytes/Stride; loaded=page;
                    }
                }
            }
            catch(IOException) { }
            catch(ObjectDisposedException) { }
            finally
            {
                lock(gate) { closed=true; playing=false; }
                try { input.Dispose(); } catch(IOException) { }
            }
        }

        internal double Position { get { lock(gate) return phase/Rate; } }
        internal bool Buffered { get { lock(gate) return !closed && phase>=first && phase<first+count; } }
        internal int BufferBytes => ready.Length+spare.Length;

        internal bool Sync(double seconds,float speed,bool run,int outputRate,double now)
        {
            lock(gate)
            {
                if(closed) return false;
                double target=seconds*Rate;
                if(!(target>=0 && target<Frames) || !(speed>0 && speed<=5) || outputRate<=0)
                {
                    playing=false;
                    phase=target>=Frames ? Frames : 0;
                    return false;
                }
                int page=(int)target/Rate;
                if(requested!=page) { requested=page; Monitor.Pulse(gate); }
                // Keep the audio clock free-running between display updates. Snap
                // on seeks and rate changes, or if a slow display falls behind.
                double tolerance=Rate*Math.Max(.006,.065*speed);
                double advance=(now-lastClock)*Rate*speed;
                bool seek=target<lastTarget || target-lastTarget>advance+tolerance;
                if(!playing || !run || previousSpeed!=speed || seek)
                {
                    phase=target;
                    anchor=target; anchorClock=now; actualSpeed=speed;
                }
                else if(now-anchorClock>=.125)
                {
                    // Full-quality playback advances by at most one frame per
                    // update. Follow its actual cadence under load instead of
                    // playing at nominal speed and repeatedly jumping backwards.
                    double measured=(target-anchor)/(Rate*(now-anchorClock));
                    double adjusted=measured<speed*.85 ? measured : speed;
                    if(Math.Abs(actualSpeed-adjusted)>.15*speed) phase=target;
                    actualSpeed=adjusted;
                    anchor=target; anchorClock=now;
                }
                if(Math.Abs(target-phase)>tolerance) phase=target;
                step=(double)Rate/outputRate*actualSpeed;
                lastTarget=target; lastClock=now; previousSpeed=speed;
                playing=run;
                return playing && step>0;
            }
        }

        static int Pcm(byte[] data,int i) => unchecked((short)(data[i]|data[i+1]<<8));

        // Unity's audio thread must never wait on disk, allocate, or call Unity APIs.
        internal void Mix(float[] output,int channels)
        {
            Array.Clear(output,0,output.Length);
            if(channels<1 || !Monitor.TryEnter(gate)) return;
            try
            {
                if(!playing || closed || step<=0) return;
                int end=first+count;
                for(int at=0;at<=output.Length-channels;at+=channels)
                {
                    if(phase<first || phase>=end) return;
                    int index=(int)phase;
                    int a=(index-first)*Stride;
                    int b=index+1<end ? a+Stride : a;
                    float f=(float)(phase-index);
                    int l=Pcm(ready,a),r=Pcm(ready,a+2);
                    float left=(l+(Pcm(ready,b)-l)*f)/32768f;
                    float right=(r+(Pcm(ready,b+2)-r)*f)/32768f;
                    if(channels==1) output[at]=(left+right)*.5f;
                    else { output[at]=left; output[at+1]=right; }
                    phase+=step;
                }
            }
            finally { Monitor.Exit(gate); }
        }

        public void Dispose()
        {
            lock(gate)
            {
                closed=true; playing=false;
                Monitor.Pulse(gate);
            }
        }
    }

    // An isolated two-channel source keeps the callback independent of KSP's
    // listener, microphone, active vessel and time scale.
    public sealed class PreviewAudioFilter : MonoBehaviour
    {
        internal volatile PreviewStream Stream;
        void OnAudioFilterRead(float[] data,int channels)
        {
            var current=Stream;
            if(current!=null) current.Mix(data,channels);
            else Array.Clear(data,0,data.Length);
        }
    }

    internal sealed class PreviewAudio : IDisposable
    {
        readonly string path;
        readonly double deadline;
        double retry;
        PreviewStream stream;
        GameObject host;
        AudioSource source;
        AudioClip clock;
        PreviewAudioFilter filter;
        bool disposed;

        static double Now => (double)System.Diagnostics.Stopwatch.GetTimestamp()/System.Diagnostics.Stopwatch.Frequency;
        internal PreviewAudio(string wavPath)
        {
            path=wavPath;
            deadline=Now+2;
        }

        internal void Sync(double seconds,float speed,bool playing)
        {
            if(disposed || string.IsNullOrEmpty(path)) return;
            try
            {
                double now=Now;
                if(stream==null)
                {
                    // A capture becomes visible by atomic rename just after its writer drains.
                    if(now<retry) return;
                    if(!File.Exists(path))
                    {
                        if(now>=deadline) disposed=true;
                        retry=now+.15;
                        return;
                    }
                    stream=new PreviewStream(new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read|FileShare.Delete));
                }
                int rate=AudioSettings.outputSampleRate;
                if(!stream.Sync(seconds,speed,playing,rate,now))
                {
                    if(source && source.isPlaying) source.Stop();
                    return;
                }
                if(!source)
                {
                    host=new GameObject("ReCam preview audio") {hideFlags=HideFlags.HideAndDontSave};
                    source=host.AddComponent<AudioSource>();
                    source.playOnAwake=false;
                    source.ignoreListenerPause=true;
                    source.spatialBlend=0;
                    source.dopplerLevel=0;
                    source.bypassReverbZones=true;
                    source.bypassListenerEffects=true;
                    source.loop=true;
                    // A short silent carrier drives the source filter. The WAV itself
                    // is never copied into a Unity clip or buffered by Unity's streamer.
                    clock=AudioClip.Create("ReCam preview clock",2048,2,rate,false);
                    source.clip=clock;
                    filter=host.AddComponent<PreviewAudioFilter>();
                    filter.Stream=stream;
                }
                if(!source.isPlaying && stream.Buffered) source.Play();
            }
            catch(Exception e)
            {
                Dispose();
                Debug.LogWarning("[ReCam] Preview audio unavailable: "+e.Message);
            }
        }

        public void Dispose()
        {
            if(disposed) return;
            disposed=true;
            if(filter) filter.Stream=null;
            stream?.Dispose();
            stream=null;
            if(source) { source.Stop(); source.clip=null; }
            if(host) Object.Destroy(host);
            if(clock) Object.Destroy(clock);
        }
    }
}
