using System;
using System.IO;
using System.Threading;

namespace ReCam
{
    // The mixer, flight physics and wall-clock video all advance independently.
    // Send pairs of absolute sample positions to the writer, never one packet per tick.
    internal sealed class AudioTimeline
    {
        struct Mark { internal long Input,Output; }
        const long MaxFrames=(uint.MaxValue-36L)/4;
        readonly Mark[] marks=new Mark[64];
        readonly int rate;
        readonly string final,temp;
        int read,count;
        volatile bool stopping;
        long lastInput,lastOutput,advanced,clock;
        bool paused;
        internal readonly PcmCapture Capture=new PcmCapture();
        internal volatile bool Finished;
        internal volatile string Issue;

        internal AudioTimeline(string folder,int sampleRate)
        {
            if(sampleRate<8000 || sampleRate>192000) throw new ArgumentOutOfRangeException(nameof(sampleRate));
            rate=sampleRate;
            final=Path.Combine(folder,"audio.wav");
            temp=Path.Combine(folder,"audio-"+Guid.NewGuid().ToString("N")+".part");
            new Thread(Write) { IsBackground=true,Name="ReCam game audio" }.Start();
        }

        internal void Tick(double seconds) => Advance(seconds,false);
        internal void Stop(double seconds) => Advance(seconds,true);

        void Advance(double seconds,bool stop)
        {
            if(stopping || Finished) return;
            double position=seconds*rate;
            if(!(position>=0) || position>MaxFrames)
            {
                Fail("WAV recording length exceeded.");
                return;
            }
            long target=(long)Math.Round(position),input=Capture.End;
            if(!stop && target<clock) return;
            if(target>clock)
            {
                advanced=input;
                clock=target;
                paused=false;
            }
            else if(!paused && input-advanced>=rate/8)
            {
                // KSP stops FixedUpdate while paused. Discard the mix between the
                // last progressing sample and the frozen clock, including menu sounds.
                Commit(advanced,clock);
                paused=true;
            }
            if(stop || paused || input-lastInput>=rate/4 || target-lastOutput>=rate/2)
                Commit(input,target);
            if(stop)
            {
                lock(marks) { stopping=true; Monitor.Pulse(marks); }
            }
        }

        void Commit(long input,long output)
        {
            if(input==lastInput && output==lastOutput) return;
            lock(marks)
            {
                if(count==marks.Length) { Fail("WAV writer queue full."); return; }
                marks[(read+count)%marks.Length]=new Mark { Input=input,Output=output };
                count++;
                lastInput=input; lastOutput=output;
                Monitor.Pulse(marks);
            }
        }

        void Fail(string issue)
        {
            lock(marks) { Issue=issue; stopping=true; Monitor.Pulse(marks); }
        }

        bool Take(out Mark mark)
        {
            lock(marks)
            {
                while(count==0 && !stopping) Monitor.Wait(marks);
                if(count==0 || Issue!=null) { mark=default; return false; }
                mark=marks[read];
                read=(read+1)%marks.Length; count--;
                return true;
            }
        }

        // Only the writer thread touches files and output buffers.
        readonly byte[] block=new byte[16384];
        long source,written,goal;
        FileStream stream;
        bool ownsTemp;
        void Write()
        {
            try
            {
                while(Take(out Mark mark))
                {
                    long incoming=mark.Input-source;
                    if(mark.Output>goal)
                    {
                        long needed=mark.Output-written;
                        // Do not pitch-modulate normal playback to chase individual
                        // DSP buffers or the 50 Hz physics clock. Correct larger drift,
                        // including time warp, against absolute output positions.
                        if(incoming>0 && Math.Abs(incoming-needed)<=rate/25 && written+incoming<=MaxFrames)
                            needed=incoming;
                        if(needed>0) Convert(incoming,needed);
                    }
                    source=mark.Input;
                    goal=mark.Output;
                    Capture.Release(source);
                }
                if(Issue!=null || stream==null || goal==0) return;
                stream.SetLength(44+4*goal);
                stream.Position=0;
                using(var header=new BinaryWriter(stream,System.Text.Encoding.ASCII,true))
                {
                    header.Write(0x46464952); // RIFF
                    header.Write((uint)(36+goal*4));
                    header.Write(0x45564157); // WAVE
                    header.Write(0x20746d66); // fmt
                    header.Write(16); header.Write((short)1); header.Write((short)2);
                    header.Write(rate); header.Write(rate*4);
                    header.Write((short)4); header.Write((short)16);
                    header.Write(0x61746164); // data
                    header.Write((uint)(goal*4));
                }
                stream.Dispose(); stream=null;
                // A preview can only observe a complete header and payload.
                File.Move(temp,final);
                ownsTemp=false;
                if(Capture.Dropped!=0) Issue="Game audio dropped samples. Gaps were filled with silence.";
            }
            catch(Exception error) { Issue=error.Message; }
            finally
            {
                try { stream?.Dispose(); }
                catch(Exception error) { Issue=error.Message; }
                if(ownsTemp) try { File.Delete(temp); } catch(IOException) { } catch(UnauthorizedAccessException) { }
                Finished=true;
            }
        }

        void Convert(long incoming,long needed)
        {
            // Leave empty intervals sparse. Never publish an all-silent take.
            if(incoming==0) { written+=needed; return; }
            double step=incoming/(double)needed;
            long offset=0;
            while(needed>0)
            {
                int frames=(int)Math.Min(needed,block.Length/4);
                bool audible=false;
                for(int i=0;i<frames;i++)
                {
                    double cursor=offset*step;
                    long frame=(long)cursor;
                    Capture.Get(source+frame,out float l,out float r);
                    if(step!=1 && frame+1<incoming)
                    {
                        Capture.Get(source+frame+1,out float l2,out float r2);
                        float t=(float)(cursor-frame);
                        l+=(l2-l)*t; r+=(r2-r)*t;
                    }
                    int a=Pcm(l),b=Pcm(r),p=i*4;
                    audible|=(a|b)!=0;
                    block[p]=(byte)a; block[p+1]=(byte)(a>>8);
                    block[p+2]=(byte)b; block[p+3]=(byte)(b>>8);
                    offset++;
                }
                if(audible)
                {
                    if(stream==null)
                    {
                        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(temp)));
                        stream=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None,65536);
                        ownsTemp=true;
                    }
                    long at=44+written*4;
                    if(stream.Position!=at) stream.Position=at;
                    stream.Write(block,0,frames*4);
                }
                needed-=frames;
                written+=frames;
            }
        }
        static int Pcm(float sample) => float.IsNaN(sample) ? 0 :
            sample>=1 ? 32767 : sample<=-1 ? -32768 :
            sample<0 ? (int)(sample*32768-.5f) : (int)(sample*32767+.5f);
    }
}
