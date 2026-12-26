using System;
using System.IO;
using System.Threading;
using UnityEngine;
using Object=UnityEngine.Object;

namespace ReCam.EditorTools
{
    // Optional end-to-end fixture. The standard suite checks pacing independently.
    public static class SlowRenderChecks
    {
        public static void Run(string root)
        {
            if(Environment.GetEnvironmentVariable("RECAM_UHD_TEST")!="1") return;
            var saved=RenderTexture.active;
            var dir=Path.Combine(root,"ReplayChecks");
            var old=new EditTrack(1.05) { Start=1, Speed=.25f };
            old.Manual.Mode=Rig.Drone;
            old.Manual.North=-14; old.Manual.Pitch=old.Manual.Yaw=0;
            var flight=Path.Combine(dir,"flight-"+Guid.NewGuid().ToString("N"));
            var take=new TakeSession(flight,old.End,old);
            take.Start();
            take.Edit.Manual.Mm=60;
            take.Edit.Manual.East=.25f;
            take.Sample(1.025);
            take.Edit.Manual.Mm=75;
            take.Edit.Manual.East=.5f;
            if(!take.Finish(1.05)) throw new Exception("Free camera recording failed");
            take.Restore();
            take.Refresh(); take.Load(0);
            var edit=take.Edit;
            if(!edit.Follow || edit.Sample(1.025).Mm!=60) throw new Exception("Free camera reload failed");
            var plan=new FramePlan(edit.Start,edit.End,120,edit.Speed);
            var recorder=new ReplayRecorder(dir,3840,2160,0,plan.Rate,98,false,true,true,true,false);
            var target=new RenderTexture(3840,2160,24,RenderTextureFormat.ARGBHalf,RenderTextureReadWrite.Linear);
            var cam=new GameObject("Studio slow motion").AddComponent<Camera>();
            var source=new GameObject("Source camera").AddComponent<Camera>();
            var ship=GameObject.CreatePrimitive(PrimitiveType.Cube);
            var paint=new Material(Shader.Find("Unlit/Color")) { color=new Color(.35f,.6f,2.7f,1) };
            cam.enabled=source.enabled=false;
            source.clearFlags=CameraClearFlags.SolidColor;
            source.backgroundColor=new Color(.01f,.03f,.08f);
            ship.layer=29;
            source.cullingMask=1<<29;
            ship.GetComponent<Renderer>().sharedMaterial=paint;
            try
            {
                using(var jet=new ReplayPlumes(ship.transform,1,29))
                {
                    var clock=new PlaybackClock();
                    double at=plan.Start;
                    for(int i=0;i<plan.Count;i++)
                    {
                        if(i>0) at=clock.Next(at,1d/24,plan);
                        if(Math.Abs(at-plan.At(i))>1e-9) throw new Exception("Replay and export clocks diverged");
                        float dx=(float)((at-plan.Start)*70);
                        ship.transform.position=new Vector3(1.4f-dx,0,0);
                        jet.Set(0,Vector3.right*.5f,Quaternion.Euler(0,90,0),1.2f,1);
                        jet.Commit();
                        var key=edit.Sample(at);
                        StudioCamera.Pose(key,ship.transform.position,Quaternion.identity,Vector3.up,Vector3.forward,
                            Vector3.zero,1,out var eye,out var rotation);
                        StudioCamera.Configure(cam,source,target,eye,rotation,key.Mm,true,36,true);
                        cam.Render();
                        int tries=0;
                        while(!recorder.TryFrame(target,i))
                        {
                            if(recorder.Issue!=null || ++tries>3000) throw new Exception("UHD readback "+recorder.Issue);
                            recorder.DrainPendingForEditor();
                            Thread.Sleep(5);
                        }
                    }
                }
                recorder.Stop(); recorder.DrainForEditor();
                for(int i=0;i<3000 && !recorder.Finished;i++) Thread.Sleep(10);
                if(!recorder.Finished || recorder.Issue!=null || recorder.Skipped!=0 || recorder.Written!=24 ||
                   recorder.Clip.Fps!=120 || Math.Abs(recorder.Clip.Duration-.2)>1e-9)
                    throw new Exception("Invalid slow-motion fixture "+recorder.Issue);
                File.WriteAllText(Path.Combine(dir,"slow-uhd.txt"),recorder.Clip.Folder);
                Debug.Log("[ReCamTest] Slow UHD 24 unique poses at 0.25x / 3840x2160 / 120 fps / half EXR passed");
            }
            finally
            {
                recorder.Stop(); recorder.DrainForEditor();
                RenderTexture.active=saved; cam.targetTexture=null;
                Object.DestroyImmediate(target); Object.DestroyImmediate(ship); Object.DestroyImmediate(paint);
                Object.DestroyImmediate(source.gameObject); Object.DestroyImmediate(cam.gameObject);
            }
        }
    }
}
