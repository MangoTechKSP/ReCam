using System;
using System.IO;
using UnityEngine;
using Object=UnityEngine.Object;

namespace ReCam.EditorTools
{
    public static class ProjectionRenderChecks
    {
        static void Check(bool ok,string issue) { if(!ok) throw new Exception("ReCam/Projection: "+issue); }
        public static void Run(string root)
        {
            Camera src=new GameObject("Camera 00").AddComponent<Camera>();
            Camera second=new GameObject("Camera ScaledSpace").AddComponent<Camera>();
            Camera copy=new GameObject("Replay camera").AddComponent<Camera>();
            var target=new RenderTexture(3840,2160,24,RenderTextureFormat.ARGBHalf);
            var saved=RenderTexture.active;
            object owner=new object();
            float requested=85;
            CameraApi.Attach(owner,()=>requested,mm=>{ requested=mm; return true; });
            try
            {
                copy.enabled=false;
                src.fieldOfView=58; second.fieldOfView=57;
                src.aspect=16f/9;
                Check(!CameraApi.IsActive && !CameraApi.TrySetFocalLength(float.NaN) &&
                    !CameraApi.TrySetFocalLength(2001) && !CameraApi.TrySetFocalLength(7),"input validation");
                using(var stack=new CameraStack())
                {
                    var lens=new CameraSettings();
                    int cases=0;
                    foreach(float aspect in new[]{16f/9,4f/3,21f/9})
                    for(int format=0;format<SensorFormat.Count;format++)
                    foreach(float mm in new[]{8f,24f,85f,200f,1000f,2000f})
                    {
                        Check(CameraApi.TrySetFocalLength(mm),"writer");
                        src.aspect=aspect;
                        lens.Sensor=format;
                        lens.FocalLength=mm;
                        float width=lens.SensorWidth;
                        float vertical=lens.VerticalFov(aspect);
                        if(width==36f) Check(vertical==CameraSettings.VerticalFov(mm,aspect),"legacy gate");
                        Check(Mathf.Abs(CameraSettings.FocalFromVerticalFov(vertical,aspect,width)/mm-1)<.0002f,
                            "millimetre round trip");
                        stack.Set(src,vertical);
                        Check(Mathf.Abs(src.fieldOfView-second.fieldOfView)<.001f,"scaled space angle");
                        CameraApi.Publish(owner,src,requested,false,false,width);
                        Check(CameraApi.TryGetView(out var v) && Mathf.Abs(v.FocalLengthMm/mm-1)<.0002f,
                            "reported "+v.FocalLengthMm+" expected "+mm);
                        Check(CameraApi.SensorWidthMm==width && Mathf.Abs(CameraApi.SensorHeightMm-width/aspect)<.001f &&
                            Mathf.Abs(CameraApi.CropFactor-36f/width)<.0001f &&
                            Mathf.Abs(v.EquivalentFocalLengthMm/(mm*36f/width)-1)<.0002f &&
                            CameraApi.EquivalentFocalLengthMm==v.EquivalentFocalLengthMm,"sensor metadata "+width);
                        Check(Mathf.Abs(v.PixelsPerRadian/(v.PixelWidth*mm/width)-1)<.0002f,"pixel density");
                        // Geometry displacement in viewport coordinates. No image scale or blit.
                        Vector3 pt=src.WorldToViewportPoint(new Vector3(1,0,1000));
                        Check(Mathf.Abs((pt.x-.5f)*width*1000-mm)<.015f,"geometric projection at "+mm);
                        ++cases;
                    }
                    Check(cases==144,"all sensor formats");
                    src.fieldOfView=71; stack.Set(src,10);
                }
                Check(Mathf.Abs(src.fieldOfView-71)<.001f && Mathf.Abs(second.fieldOfView-57)<.001f,"restore");
                CameraApi.Publish(owner,src,85,false,true);
                Check(CameraApi.IsPassive && CameraApi.FocalLengthMm!=85 && CameraApi.RequestedFocalLengthMm==2000,"passive");
                // Passive controllers may set an off-centre projection with an angle
                // different from Camera.fieldOfView. The API must report what will draw.
                var external=Matrix4x4.Perspective(CameraSettings.VerticalFov(100,2,24),2,.2f,5000);
                external.m02=.25f;
                src.projectionMatrix=external;
                CameraApi.Publish(owner,src,2000,false,true,24);
                Check(CameraApi.TryGetView(out var foreign) && foreign.IsPassive && !foreign.IsReplay &&
                    Mathf.Abs(foreign.FocalLengthMm-100)<.001f && Mathf.Abs(foreign.EquivalentFocalLengthMm-150)<.001f &&
                    Mathf.Abs(foreign.SensorHeightMm-12)<.001f && src.projectionMatrix==external,"passive custom gate");
                src.ResetProjectionMatrix();
                Check(target.Create(),"4K target");
                Vector3 eye=new Vector3(10,2,-35);
                var key=Framing.Default;
                key.Mode=Rig.Drone; key.East=10; key.Height=2; key.North=-35;
                StudioCamera.Pose(key,Vector3.zero,Quaternion.identity,Vector3.up,Vector3.forward,
                    Vector3.zero,4,out var position,out var angle);
                Check(eye==position,"XYZ");
                StudioCamera.Configure(copy,src,target,eye,angle,180,true);
                CameraApi.Publish(owner,copy,180,true,false);
                Check(CameraApi.TryGetView(out var view) && view.IsReplay && !CameraApi.TrySetFocalLength(10) &&
                    view.Position==eye && view.PixelWidth==3840 && view.PixelHeight==2160 &&
                    Mathf.Abs(view.PixelsPerMeter(100)-192)<.01f,"render view");
                foreach(bool enabled in new[]{true,false})
                {
                    float gate=StudioCamera.Gate(enabled,24);
                    StudioCamera.Configure(copy,src,target,eye,angle,180,true,gate);
                    CameraApi.Publish(owner,copy,180,true,false,gate);
                    Check(CameraApi.TryGetView(out var shot) && shot.IsReplay &&
                        Mathf.Abs(shot.FocalLengthMm-180)<.001f && shot.RequestedFocalLengthMm==180 &&
                        Mathf.Abs(shot.EquivalentFocalLengthMm-(enabled?270:180))<.001f &&
                        Mathf.Abs(shot.PixelsPerMeter(100)-(enabled?288:192))<.01f,"replay sensor override");
                }
                Debug.Log("[ReCamTest] Sensor gate 144 projections, passive matrix and replay crop fallback passed");
                copy.clearFlags=CameraClearFlags.SolidColor;
                copy.backgroundColor=new Color(.125f,1.5f,3f,1f);
                copy.cullingMask=0;
                copy.Render();
                Check(!copy.enabled && !src.targetTexture && src.transform.position==Vector3.zero,"source isolation");
                var tex=new Texture2D(1,1,TextureFormat.RGBAFloat,false,true);
                RenderTexture.active=target;
                tex.ReadPixels(new Rect(1622,1050,1,1),0,0);
                Check(tex.GetPixel(0,0).b>1.1f,"native 4K HDR highlight");
                Object.DestroyImmediate(tex);
                Debug.Log("[ReCamTest] CameraApi projection 8-2000mm x3 aspects, stack restore and native UHD HDR passed");
                Timeline(root);
            }
            finally
            {
                CameraApi.Clear(owner,true);
                RenderTexture.active=saved;
                Object.DestroyImmediate(src.gameObject);
                Object.DestroyImmediate(second.gameObject);
                Object.DestroyImmediate(copy.gameObject);
                Object.DestroyImmediate(target);
            }
            Check(!CameraApi.IsActive && !CameraApi.TrySetFocalLength(100) && CameraApi.SensorWidthMm==36 &&
                CameraApi.SensorHeightMm==0 && CameraApi.CropFactor==1 && CameraApi.EquivalentFocalLengthMm==0,"detached");
        }
        static void Timeline(string root)
        {
            string path=Path.Combine(root,"studio-edit-test.csv");
            var edit=new EditTrack(12){Start=1,End=11,Follow=true};
            Framing a=Framing.Default;
            a.Dof=true; a.Focus=10; a.Trim=-60;
            a.Yaw=-10; a.Range=10; a.Mm=25;
            edit.Put(1,a);
            a.Focus=30; a.Trim=90;
            a.Yaw=90; a.Range=160; a.Mm=400; a.East=13;
            edit.Put(11,a);
            var mid=edit.Sample(6);
            Check(mid.Dof && Math.Abs(mid.Focus-15)<.001 && mid.Trim==15,"focus pull");
            Check(Math.Abs(mid.Yaw-40)<.001 && Math.Abs(mid.Range-40)<.001 &&
                Math.Abs(mid.Mm-100)<.001 && Math.Abs(mid.East-6.5)<.001,"interpolation");
            a.Cut=true;
            edit.Put(11,a);
            Check(edit.Count==2 && edit.Sample(10.99).Yaw==-10 && edit.Sample(11).Yaw==90,"cut");
            edit.Save(path);
            edit=EditTrack.Load(path,12);
            Check(edit[1].Dof && edit[1].Focus==30 && edit[1].Trim==90 &&
                !Framing.Read("0,0,0,45,10,150,35,0,0,0,0,0,0",12).Dof,"focus key persistence and legacy CSV");
            Check(edit.Start==1 && edit.End==11 && edit.Follow && edit[1].Cut && edit[1].East==13,"save & reload");
            Check(edit.Speed==1,"legacy camera edit speed");
            edit.Speed=.25f;
            edit.Save(path);
            edit=EditTrack.Load(path,12);
            Check(edit.Speed==.25f && edit[1].Cut,"slow motion persistence");
            edit.Import("0,0,0,100,50\n4,180,35,200,75\n8,360,0,75,100");
            Check(edit.Count==3 && edit[1].Time==6 && edit.Sample(11).Yaw==360,"director import");
            edit.Delete(1);
            Check(edit.Count==2,"delete");
            var plan=new FramePlan(7.7,9.7,120);
            Check(plan.Count==240 && Math.Abs(plan.At(239)-(9.7-1d/120))<1e-8,"trim");
            for(int i=1;i<plan.Count;i++) Check(plan.At(i)>plan.At(i-1),"frame order");
            Debug.Log("[ReCamTest] Studio trim, keyed framing, cuts, persistence, director import and 120 fps plan passed");
            var slow=new FramePlan(7.7,8.7,120,.25f);
            Check(slow.Count==480 && Math.Abs(slow.At(479)-(8.7-1d/480))<1e-9,"slow motion cadence");
            Check(new FramePlan(0,7,120,.7f).Count==1200 && new FramePlan(0,7,240,5).Count==336,
                "fractional and accelerated speed");
            Check(PlaybackClock.Size(3840,3840,2160,true)==3840 && PlaybackClock.Size(2160,3840,2160,true)==2160 &&
                PlaybackClock.Size(3840,3840,2160,false)==1280,"UHD and proxy widths");
            var clock=new PlaybackClock();
            double time=slow.Start;
            for(int i=1;i<slow.Count;i++)
            {
                time=clock.Next(time,1d/24,slow);
                Check(Math.Abs(time-slow.At(i))<1e-9,"frame skipped under load");
            }
            clock.Reset();
            time=clock.Next(slow.Start,1d/240,slow);
            Check(time==slow.Start && clock.Next(time,1d/240,slow)==slow.At(1),"fast display pacing");
            Debug.Log("[ReCamTest] Full playback: 4K120, 1s at 0.25x gives 480 poses, no skips at 24 Hz");
            var stamp=new PreviewStamp { Width=1280, Height=720, Time=1.2, Pose=mid, Ship=true };
            PreviewStamp previous=default;
            int draws=0;
            for(int i=0;i<600;i++)
            {
                if(i==100) stamp.Pose.Mm=135;
                if(i==220) stamp.Pose.East+=10;
                if(i==325) stamp.Time+=.01;
                if(i==450) stamp.Hud=true;
                if(i==510) stamp.Revision++;
                if(previous.Matches(stamp)) continue;
                previous=stamp;
                draws++;
            }
            Check(draws==6,"cache invalidation");
            previous.SensorWidth=36;
            stamp.SensorWidth=23.5f;
            Check(!previous.Matches(stamp),"sensor invalidation");
            Debug.Log("[ReCamTest] Paused preview cache 600 requests, 6 draws needed including 5 changes");
        }
    }
}
