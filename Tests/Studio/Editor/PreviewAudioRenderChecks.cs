using System;
using System.IO;
using System.Threading;

namespace ReCam.EditorTools
{
    // The same mixer used by OnAudioFilterRead is driven entirely in memory.
    // Never create a listener, source, output clip or recording device here.
    public static class PreviewAudioRenderChecks
    {
        const int Hz=8000, Frames=Hz*8;
        static short Left(int frame) => (short)(frame%16384-8192);
        static short Right(int frame) => (short)(16384-frame%8192);
        static void Check(bool ok,string message)
        {
            if(!ok) throw new InvalidOperationException("Preview audio: "+message);
        }
        static MemoryStream Wave()
        {
            var data=new MemoryStream();
            using(var w=new BinaryWriter(data,System.Text.Encoding.ASCII,true))
            {
                w.Write(0x46464952); w.Write(Frames*4+36); w.Write(0x45564157);
                w.Write(0x20746d66); w.Write(16); w.Write((short)1); w.Write((short)2);
                w.Write(Hz); w.Write(Hz*4); w.Write((short)4); w.Write((short)16);
                w.Write(0x61746164); w.Write(Frames*4);
                for(int i=0;i<Frames;i++) { w.Write(Left(i)); w.Write(Right(i)); }
            }
            data.Position=0;
            return data;
        }
        static void Ready(PreviewStream stream)
        {
            Check(SpinWait.SpinUntil(()=>stream.Buffered,3000),"read timeout");
        }
        static void Silent(float[] block,int start=0)
        {
            for(int i=start;i<block.Length;i++) Check(block[i]==0,"unexpected output");
        }
        static void Stereo(float[] block,int at,double frame)
        {
            int i=(int)frame;
            double f=frame-i;
            double left=Left(i)+(Left(i+1)-Left(i))*f;
            double right=Right(i)+(Right(i+1)-Right(i))*f;
            Check(Math.Abs(block[at*2]*32768-left)<.005 &&
                  Math.Abs(block[at*2+1]*32768-right)<.005,"PCM position "+frame);
        }
        static void Invalid(MemoryStream stream)
        {
            bool rejected=false;
            try { using(var test=new PreviewStream(stream)) { } }
            catch(InvalidDataException) { rejected=true; }
            catch(EndOfStreamException) { rejected=true; }
            Check(rejected && !stream.CanRead,"invalid WAV");
        }

        public static void Run()
        {
            using(var missing=new PreviewAudio(null)) missing.Sync(0,1,true);
            Invalid(new MemoryStream(new byte[3]));
            var mono=Wave(); mono.GetBuffer()[22]=1; Invalid(mono);
            var partial=Wave(); partial.SetLength(partial.Length-2); Invalid(partial);
            var data=Wave();
            var block=new float[128];
            var stream=new PreviewStream(data);
            try
            {
                Check(stream.Rate==Hz && stream.Frames==Frames && stream.BufferBytes==Hz*18,"bounded windows");
                Check(!stream.Sync(.625,1,false,Hz,0),"paused preload");
                Ready(stream);
                stream.Mix(block,2); Silent(block);
                Check(stream.Position==.625,"pause");
                Check(stream.Sync(.625,1,true,Hz,1),"resume");
                stream.Mix(block,2);
                Stereo(block,0,5000); Stereo(block,63,5063);
                Check(Math.Abs(stream.Position-.633)<1e-8,"normal playback");
                stream.Sync(6.5,5,true,Hz,1.01);
                Ready(stream); stream.Mix(block,2);
                Stereo(block,0,52000); Stereo(block,63,52315);
                Check(Math.Abs(stream.Position-6.54)<1e-8,"forward seek and fast playback");
                stream.Sync(.5,.05f,true,Hz,1.03);
                Ready(stream); stream.Mix(block,2);
                Stereo(block,0,4000); Stereo(block,61,4003.05);
                stream.Sync(.75,1,true,2*Hz,1.1);
                Ready(stream); stream.Mix(block,2);
                Stereo(block,63,6031.5);
                stream.Sync(2,1,false,Hz,1.2);
                stream.Mix(block,2); Silent(block);
                Check(stream.Position==2,"seek while paused");
                stream.Sync(8-2d/Hz,1,true,Hz,1.3);
                Ready(stream); stream.Mix(block,2);
                Stereo(block,0,Frames-2); Stereo(block,1,Frames-1); Silent(block,4);
                Check(!stream.Sync(8,1,true,Hz,1.4) && !stream.Sync(double.NaN,1,true,Hz,1.5),"end and invalid time");
                stream.Mix(block,2); Silent(block);
                stream.Sync(1,1,true,Hz,2);
                Ready(stream);
                stream.Sync(1.125,1,true,Hz,2.25);
                stream.Mix(block,2);
                Stereo(block,0,9000); Stereo(block,63,9031.5);
            }
            finally { stream.Dispose(); }
            Check(SpinWait.SpinUntil(()=>!data.CanRead,3000),"reader release");
            stream.Dispose();
            Check(!stream.Sync(1,1,true,Hz,2),"disposed stream");
            UnityEngine.Debug.Log("[ReCamTest] Preview audio: bounded stereo PCM, pause, bidirectional seeks, "+
                "0.05x to 5x, output resampling, EOF and cleanup passed without an audio device");
        }
    }
}
