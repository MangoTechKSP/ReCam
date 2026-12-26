using System;
using System.Threading;

namespace ReCam
{
    // One mixer thread, one disk thread. A dropped frame keeps its place in time.
    // Absolute tags let the reader distinguish a gap from the ring's previous lap.
    internal sealed class PcmCapture
    {
        readonly float[] stereo;
        readonly long[] tags;
        readonly int mask;
        long head,tail,dropped;
        int writing;
        internal long End => Volatile.Read(ref tail);
        internal long Dropped => Volatile.Read(ref dropped);

        internal PcmCapture(int capacity=262144)
        {
            if(capacity<2 || (capacity & (capacity-1))!=0) throw new ArgumentOutOfRangeException(nameof(capacity));
            mask=capacity-1;
            stereo=new float[2*capacity];
            tags=new long[capacity];
        }

        // OnAudioFilterRead may still be in flight as KSP switches listeners.
        // Never block, allocate, call Unity or write back to the game's mix.
        internal void Feed(float[] data,int channels)
        {
            if(data==null || channels<=0 || data.Length<channels ||
                Interlocked.CompareExchange(ref writing,1,0)!=0) return;
            try
            {
                int frames=data.Length/channels;
                long start=tail;
                int count=(int)Math.Min(frames,Math.Max(0,tags.Length-(start-Volatile.Read(ref head))));
                for(int i=0,p=0;i<count;i++,p+=channels)
                {
                    float left=data[p],right=channels>1 ? data[p+1] : left;
                    if(channels>2)
                    {
                        // Unity speaker order: fronts, centre, LFE, surrounds. Quad omits centre/LFE.
                        if(channels==4)
                        {
                            left+=.7071f*data[p+2]; right+=.7071f*data[p+3];
                        }
                        else
                        {
                            float centre=.7071f*data[p+2];
                            if(channels>=6) centre+=.25f*data[p+3];
                            left+=centre; right+=centre;
                            int rear=channels==5 ? 3 : 4;
                            for(int k=rear;k+1<channels;k+=2)
                            {
                                left+=.7071f*data[p+k]; right+=.7071f*data[p+k+1];
                            }
                        }
                    }
                    int slot=(int)(start+i)&mask;
                    stereo[2*slot]=left;
                    stereo[2*slot+1]=right;
                    tags[slot]=start+i+1;
                }
                if(count<frames) Interlocked.Add(ref dropped,frames-count);
                Volatile.Write(ref tail,start+frames);
            }
            finally { Volatile.Write(ref writing,0); }
        }

        internal void Get(long frame,out float l,out float r)
        {
            int slot=(int)frame&mask;
            if(tags[slot]!=frame+1) { l=r=0; return; }
            l=stereo[slot*2]; r=stereo[slot*2+1];
        }

        internal void Release(long through) => Volatile.Write(ref head,through);
    }
}
