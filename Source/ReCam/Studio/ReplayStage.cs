using System;
using System.Collections.Generic;
using UnityEngine;
using Object=UnityEngine.Object;

namespace ReCam
{
    // Only copy camera settings, never instantiate the scripts or attach anything to KSP's cameras.
    internal sealed class ReplayStage : IDisposable
    {
        readonly List<Camera> sources=new List<Camera>(4);
        readonly Camera camera;
        RenderTexture scene,processed,optical;
        FinishPipeline finish;
        OpticsController lens;
        readonly CameraSettings focusOnly=new CameraSettings { Turbulence=0,Diffraction=false,AutoExposure=true,SensorNoise=false };
        FlightHud telemetry;
        internal RenderTexture Output { get; private set; }

        internal ReplayStage()
        {
            bool local=false;
            foreach(var c in Camera.allCameras)
            {
                if(!c || c.orthographic || c.targetTexture || !c.isActiveAndEnabled) continue;
                if(c.name=="Camera 00" || c.name=="Camera 01") local=true;
                else if(c.name!="Camera ScaledSpace" && c.name!="GalaxyCamera") continue;
                sources.Add(c);
            }
            if(!local) throw new InvalidOperationException("飞船或相机还在加载。");
            sources.Sort((a,b)=>a.depth.CompareTo(b.depth));
            var go=new GameObject("ReCam • Replay"){ hideFlags=HideFlags.HideAndDontSave };
            camera=go.AddComponent<Camera>();
            camera.enabled=false;
        }
        static RenderTexture Create(int w,int h,bool depth,bool half)
        {
            var rt=new RenderTexture(w,h,depth?24:0,half?RenderTextureFormat.ARGBHalf:RenderTextureFormat.ARGB32,
                half ? RenderTextureReadWrite.Linear : RenderTextureReadWrite.Default)
                { hideFlags=HideFlags.HideAndDontSave,wrapMode=TextureWrapMode.Clamp };
            if(rt.Create()) return rt;
            Object.Destroy(rt);
            throw new InvalidOperationException("Replay RenderTexture "+w+" × "+h);
        }
        static void Release(ref RenderTexture target)
        {
            if(!target) return;
            target.Release(); Object.Destroy(target); target=null;
        }

        internal void Draw(object owner,Library state,bool atmo,FlightTrack track,Framing key,Vector3 anchor,
            int width,int height,bool hdr,bool hud,double seconds)
        {
            bool grade=state.Applying && !hdr;
            float gate=StudioCamera.Gate(state.Camera,state.Lens.SensorWidth);
            bool supportsHalf=SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.ARGBHalf);
            // The requested output or profile selects the scene's rendering
            // path. Lens gain only changes the post-processing buffer format.
            bool half=hdr || (grade && state.Profile.Hdr);
            if(!scene || scene.width!=width || scene.height!=height || half!=(scene.format==RenderTextureFormat.ARGBHalf))
            {
                Output=null; camera.targetTexture=null;
                Release(ref scene); Release(ref processed); Release(ref optical);
                if(half && !supportsHalf)
                    throw new NotSupportedException("ARGBHalf");
                scene=Create(width,height,true,half);
            }
            StudioCamera.Pose(key,track.Center,track.Rotation,track.Up,track.North,anchor,track.Radius,out var eye,out var rotation);
            var before=RenderTexture.active;
            try
            {
                RenderTexture.active=scene;
                GL.Clear(true,true,Color.black);
                try
                {
                    track.BeginRender();
                    for(int i=0;i<sources.Count;i++)
                    {
                        Camera c=sources[i];
                        if(!c || !c.isActiveAndEnabled) throw new InvalidOperationException("飞船或相机还在加载。");
                        bool stars=c.name=="GalaxyCamera", scaled=c.name=="Camera ScaledSpace";
                        bool local=!stars && !scaled;
                        Vector3 position=stars ? c.transform.position : scaled ? (Vector3)ScaledSpace.LocalToScaledSpace(eye) : eye;
                        var space=ScaledCamera.Instance;
                        Quaternion orientation=(scaled || stars) && space && space.transform.parent ?
                            space.transform.parent.rotation*rotation : rotation;
                        StudioCamera.Configure(camera,c,scene,position,orientation,key.Mm,half,gate,local && WaterfallSupport.Installed);
                        Camera next=local && i+1<sources.Count ? sources[i+1] : null;
                        if(next)
                        {
                            string name=next.name;
                            if(name!="Camera 00" && name!="Camera 01") next=null;
                        }
                        track.Present(local ? camera : null,next);
                        if(local) CameraApi.Publish(owner,camera,key.Mm,true,false,gate);
                        camera.Render();
                    }
                }
                finally { track.EndRender(); }
                Output=scene;
                if(state.Camera || key.Dof)
                {
                    if(lens==null) lens=new OpticsController(Assets.Find);
                    focusOnly.Aperture=state.Lens.Aperture;
                    lens.Replay(camera,state.Camera?state.Lens:focusOnly,key.Mm,key.Focus,key.Trim,key.Dof,track.Center,seconds,
                        track.JetStart,track.JetAxis,track.JetThrust);
                    if(lens.NeedsRender)
                    {
                        bool opticalHalf=half || (state.Camera && supportsHalf);
                        if(optical && opticalHalf!=(optical.format==RenderTextureFormat.ARGBHalf))
                            Release(ref optical);
                        if(!optical) optical=Create(width,height,false,opticalHalf);
                        lens.Render(scene,optical); Output=optical;
                    }
                }
                if(!hdr && (grade || state.Camera))
                {
                    if(finish==null) finish=new FinishPipeline(Assets.Find,Assets.Lookup);
                    bool mirror=state.Lens.Lens==2 || (state.Lens.Lens==0 && key.Mm>state.Lens.ReflectorAt);
                    finish.Configure(grade?state.Profile:null,state.Revision,mirror,atmo,grade?state.Sharpen:0,
                        lensSettings:state.Camera?state.Lens:null,
                        reflections:grade && half && !state.ExternalFlares && !mirror && state.Lens.Reflections ? state.Lens : null,
                        sdrHighlights:state.Camera || half);
                    if(!processed) processed=Create(width,height,false,false);
                    finish.Render(Output,processed,scene:scene);
                    Output=processed;
                }
                if(hud)
                {
                    if(telemetry==null) telemetry=new FlightHud();
                    telemetry.Draw(Output,seconds,track.Altitude,track.Speed,key.Mm);
                }
            }
            finally { RenderTexture.active=before; }
        }
        public void Dispose()
        {
            Output=null;
            if(camera) { camera.targetTexture=null; Object.Destroy(camera.gameObject); }
            Release(ref scene); Release(ref processed); Release(ref optical);
            finish?.Dispose(); telemetry?.Dispose(); lens?.Dispose();
        }
    }
}
