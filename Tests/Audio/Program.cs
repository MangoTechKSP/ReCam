using System;
using System.IO;
using System.Threading;
using ReCam;

static class Program
{
    const int Rate=48000;
    static readonly string Root=Path.Combine(Path.GetTempPath(),"ReCam-audio-"+Guid.NewGuid().ToString("N"));
    static int checks;
    static void Check(bool passed,string reason)
    {
        checks++;
        if(!passed) throw new Exception(reason);
    }

    static float[] Constant(int count,float value)
    {
        var frames=new float[count];
        for(int i=0;i<count;i++) frames[i]=value;
        return frames;
    }

    static string Folder(string test) => Path.Combine(Root,test);
    static string Wave(string test) => Path.Combine(Folder(test),"audio.wav");
    static void End(AudioTimeline sink,double seconds,bool success=true)
    {
        sink.Stop(seconds);
        sink.Stop(seconds+1);
        sink.Tick(900);
        Check(SpinWait.SpinUntil(()=>sink.Finished,5000),"Audio thread stalled");
        Check(success==(sink.Issue==null),"Unexpected audio result "+sink.Issue);
    }
    static byte[] Read(string test,int rate,int frames)
    {
        var data=File.ReadAllBytes(Wave(test));
        Check(data.Length==44+4*frames,"Audio duration");
        Check(BitConverter.ToInt32(data,0)==0x46464952 && BitConverter.ToInt32(data,4)==data.Length-8,"RIFF header");
        Check(BitConverter.ToInt32(data,8)==0x45564157 && BitConverter.ToInt32(data,12)==0x20746d66,"WAVE fmt");
        Check(BitConverter.ToInt16(data,20)==1 && BitConverter.ToInt16(data,22)==2,"PCM stereo");
        Check(BitConverter.ToInt32(data,24)==rate && BitConverter.ToInt32(data,28)==rate*4,"Sample rate");
        Check(BitConverter.ToInt16(data,32)==4 && BitConverter.ToInt16(data,34)==16,"Frame size");
        Check(BitConverter.ToInt32(data,36)==0x61746164 && BitConverter.ToInt32(data,40)==frames*4,"Payload size");
        return data;
    }
    static int L(byte[] data,int frame) => BitConverter.ToInt16(data,44+frame*4);
    static int R(byte[] data,int frame) => BitConverter.ToInt16(data,46+frame*4);

    static void Channels()
    {
        var sink=new AudioTimeline(Folder("channels"),44100);
        float[] samples={1,-1,float.NaN,.5f,2,-2};
        sink.Capture.Feed(samples,2);
        Check(samples[4]==2 && samples[5]==-2 && float.IsNaN(samples[2]),"Source audio changed");
        sink.Capture.Feed(new[]{.25f},1);
        sink.Capture.Feed(new[]{0f,0f,1f,0f,0f,0f},6);
        sink.Capture.Feed(new[]{0f,0f,.5f,0f},4);
        End(sink,6d/44100);
        var data=Read("channels",44100,6);
        Check(L(data,0)==32767 && R(data,0)==-32768,"Stereo direction");
        Check(L(data,1)==0 && R(data,1)==16384,"NaN and rounding");
        Check(L(data,2)==32767 && R(data,2)==-32768,"Limiter");
        Check(L(data,3)==8192 && R(data,3)==8192,"Mono duplication");
        Check(L(data,4)>23000 && R(data,4)==L(data,4),"5.1 centre");
        Check(L(data,5)>11500 && R(data,5)==0,"Quad channel order");
    }

    static void Sync()
    {
        var sink=new AudioTimeline(Folder("sync"),Rate);
        sink.Capture.Feed(Constant(Rate/2,.25f),1); sink.Tick(.5);
        Check(!File.Exists(Wave("sync")),"Published unfinished WAV");
        sink.Capture.Feed(Constant(Rate,-1),1); sink.Tick(.5); // Frozen game time.
        sink.Capture.Feed(Constant(Rate/2,.5f),1); sink.Tick(1.5); // 2x warp.
        sink.Capture.Feed(Constant(Rate/2,.75f),1); sink.Tick(1.75); // Slow game.
        sink.Tick(1.7); // Stale tick.
        sink.Capture.Feed(Constant(Rate/2,1),1);
        End(sink,2.25);
        var data=Read("sync",Rate,Rate*9/4);
        Check(L(data,Rate/2-1)==8192 && L(data,Rate/2)==16384,"Paused mix leaked");
        Check(L(data,Rate*3/2-1)==16384 && L(data,Rate*3/2)==24575,"Time warp alignment");
        Check(L(data,Rate*7/4-1)==24575 && L(data,Rate*7/4)==32767,"Slow motion alignment");

        sink=new AudioTimeline(Folder("gap"),Rate);
        sink.Tick(.5); // A listener appears late.
        sink.Capture.Feed(Constant(Rate/2,.5f),1); sink.Tick(1);
        End(sink,1.5);
        data=Read("gap",Rate,Rate*3/2);
        Check(L(data,Rate/2-1)==0 && L(data,Rate/2)==16384 && L(data,Rate)==0,"Listener gaps");

        sink=new AudioTimeline(Folder("jitter"),Rate);
        var sequence=new float[1024];
        for(int i=0;i<sequence.Length;i++) sequence[i]=(i%16)/16f;
        for(int tick=1,sent=0;tick<=100;tick++)
        {
            while(sent<tick*960) { sink.Capture.Feed(sequence,1); sent+=1024; }
            sink.Tick(tick*.02);
        }
        End(sink,2);
        data=Read("jitter",Rate,Rate*2);
        bool stable=true;
        for(int i=0;i<Rate*2;i++) stable&=L(data,i)==(int)((i%16)/16f*32767+.5f);
        Check(stable,"DSP block jitter must not modulate normal playback");
    }

    static void Limits()
    {
        var sink=new AudioTimeline(Folder("empty"),Rate);
        End(sink,2);
        Check(!File.Exists(Wave("empty")),"No listener");
        sink=new AudioTimeline(Folder("silent"),Rate);
        sink.Capture.Feed(new float[Rate],1); End(sink,1);
        Check(!File.Exists(Wave("silent")),"Silent recording");
        sink=new AudioTimeline(Folder("long"),Rate);
        sink.Capture.Feed(Constant(1000,.5f),1); End(sink,30000,false);
        Check(!File.Exists(Wave("long")),"RIFF length overflow");
        Directory.CreateDirectory(Folder("exists"));
        File.WriteAllText(Wave("exists"),"existing");
        sink=new AudioTimeline(Folder("exists"),Rate);
        sink.Capture.Feed(Constant(Rate,.5f),1); End(sink,1,false);
        Check(File.ReadAllText(Wave("exists"))=="existing","Overwrote existing audio");
        Check(Directory.GetFiles(Folder("exists"),"*.part").Length==0,"Temporary file leaked");

        var ring=new PcmCapture(8);
        ring.Feed(Constant(12,1),1);
        Check(ring.End==12 && ring.Dropped==4,"Bounded queue overflow");
        ring.Get(0,out float l,out float r);
        Check(l==1 && r==1,"Unread data overwritten");
        ring.Get(8,out l,out r); Check(l==0 && r==0,"Stale frame leaked into gap");
        ring.Release(12); ring.Feed(Constant(4,.5f),1);
        ring.Get(15,out l,out r); Check(l==.5f && r==.5f,"Ring wrap recovery");
    }

    static void Allocations()
    {
        var method=typeof(GC).GetMethod("GetAllocatedBytesForCurrentThread",Type.EmptyTypes);
        if(method==null) return;
        var allocated=(Func<long>)Delegate.CreateDelegate(typeof(Func<long>),method);
        var ring=new PcmCapture(2048);
        var data=new float[2048];
        ring.Feed(data,2); ring.Release(ring.End);
        long before=allocated();
        for(int i=0;i<1000;i++) { ring.Feed(data,2); ring.Release(ring.End); }
        Check(allocated()==before,"Audio callback allocated");
    }

    static void Main()
    {
        Directory.CreateDirectory(Root);
        try
        {
            Channels(); Sync(); Limits(); Allocations();
            Console.WriteLine("PASS: "+checks+" mixer queue, WAV and audio timeline checks");
        }
        finally { Directory.Delete(Root,true); }
    }
}
