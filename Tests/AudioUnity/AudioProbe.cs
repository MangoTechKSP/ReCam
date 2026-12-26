using System;
using System.IO;
using System.Reflection;
using ReCam;
using UnityEngine;

// This player tests only synthetic data. Its Unity master stays muted for the
// entire process. Verify the downstream silence filter before injecting a tone.
public sealed class ProbeSink : MonoBehaviour
{
    public volatile int callbacks;
    public volatile float peak;
    void OnAudioFilterRead(float[] data,int channels)
    {
        float p=peak;
        for(int i=0;i<data.Length;i++) { p=Math.Max(p,Math.Abs(data[i])); data[i]=0; }
        peak=p;
        callbacks++;
    }
}

public sealed class ProbeSignal : MonoBehaviour
{
    public volatile bool active;
    public int rate;
    int position;
    void OnAudioFilterRead(float[] data,int channels)
    {
        if(!active || channels<2) return;
        for(int i=0;i<data.Length;i+=channels)
        {
            data[i]=.16f*(float)Math.Sin(position*Math.PI*2*523/rate);
            data[i+1]=.09f*(float)Math.Sin(position*Math.PI*2*813/rate);
            position++;
        }
    }
}

public sealed class AudioProbe : MonoBehaviour
{
    GameAudio recorder;
    PreviewAudio preview;
    GameAudioTap tap;
    ProbeSignal signal;
    ProbeSink output,previewOutput;
    string path;
    int rate,step;
    double started;
    bool done;

    void Start()
    {
        try
        {
            AudioListener.volume=0;
            if(AudioListener.volume!=0) throw new Exception("Cannot silence test mix");
            Application.targetFrameRate=60;
            rate=AudioSettings.outputSampleRate;
            var folder=Path.Combine(Path.GetDirectoryName(Application.dataPath),"signal-"+Guid.NewGuid().ToString("N"));
            path=Path.Combine(folder,"audio.wav");
            gameObject.AddComponent<AudioListener>();
            signal=gameObject.AddComponent<ProbeSignal>();
            signal.rate=rate;
            recorder=new GameAudio(folder);
            tap=GetComponent<GameAudioTap>();
            if(!tap || tap.Capture==null) throw new Exception("No listener tap "+recorder.Issue);
            output=gameObject.AddComponent<ProbeSink>();
            started=Time.realtimeSinceStartup;
            Debug.Log("[AudioCheck] Muted mixer started at "+rate);
        }
        catch(Exception error) { Exit(error); }
    }

    void Update()
    {
        if(done) return;
        try
        {
            double elapsed=Time.realtimeSinceStartup-started;
            if(elapsed>4) throw new Exception("Timeout at step "+step+" callbacks "+output.callbacks);
            if(step==0)
            {
                if(output.callbacks<3 || tap.Capture.End<1) return;
                if(AudioListener.volume!=0 || output.peak!=0) throw new Exception("Mute check failed");
                signal.active=true;
                step=1;
            }
            if(step==1)
            {
                long frames=tap.Capture.End;
                recorder.Tick((double)frames/rate);
                if(frames<rate*1.5) return;
                signal.active=false;
                Debug.Log("[AudioCheck] Captured "+frames+" frames, pre-mute peak "+output.peak);
                recorder.Stop((double)frames/rate);
                step=2;
            }
            else if(step==2 && recorder.Finished && !tap)
            {
                if(recorder.Issue!=null) throw new Exception(recorder.Issue);
                var wav=File.ReadAllBytes(path);
                int frames=(wav.Length-44)/4;
                if(frames<rate*1.5 || BitConverter.ToInt32(wav,24)!=rate)
                    throw new Exception("Wrong WAV duration or rate");
                double l=0,r=0;
                for(int i=44;i<wav.Length;i+=4)
                {
                    double a=BitConverter.ToInt16(wav,i)/32768d,b=BitConverter.ToInt16(wav,i+2)/32768d;
                    l+=a*a; r+=b*b;
                }
                Debug.Log("[AudioCheck] WAV "+wav.Length+" bytes, stereo RMS "+Math.Sqrt(l/frames)+" / "+Math.Sqrt(r/frames));
                if(r/frames<.0002 || l<2*r || l>5*r) throw new Exception("Missing or invalid stereo mix");
                preview=new PreviewAudio(path);
                step=3;
                Time.timeScale=0;
                started=Time.realtimeSinceStartup;
            }
            else if(step==3)
            {
                preview.Sync(.12+elapsed,1,true);
                if(!previewOutput)
                {
                    var host=(GameObject)typeof(PreviewAudio).GetField("host",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(preview);
                    if(!host) return;
                    previewOutput=host.AddComponent<ProbeSink>();
                }
                if(elapsed<.8) return;
                Debug.Log("[AudioCheck] Paused preview callbacks "+previewOutput.callbacks+" peak "+previewOutput.peak);
                if(previewOutput.peak<.01) throw new Exception("Silent preview");
                Exit(null);
            }
        }
        catch(Exception error) { Exit(error); }
    }

    void Exit(Exception error)
    {
        done=true;
        if(signal) signal.active=false;
        recorder?.Dispose();
        preview?.Dispose();
        if(error!=null) Debug.LogError("[AudioCheck] "+error);
        else Debug.Log("[AudioCheck] PASS");
        Application.Quit(error==null ? 0 : 1);
    }
}
