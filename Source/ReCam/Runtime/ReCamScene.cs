using System;
using System.Collections.Generic;
using UnityEngine;

namespace ReCam
{
    [KSPAddon(KSPAddon.Startup.EveryScene,false)]
    [DefaultExecutionOrder(30000)]
    public sealed partial class ReCamScene : MonoBehaviour
    {
        const string Flight="FlightSceneProfile", SpaceCenter="SpaceCenterSceneProfile", Menu="MainMenuProfile",
            Editor="EditorSceneProfile", Map="MapSceneProfile", Internal="IVAProfile", Tracking="TrackingStationProfile";
        sealed class Slot
        {
            public Camera Camera;
            public FrameHook Hook;
            public bool HdrBefore,MsaaBefore,Configured,HdrWritten,MsaaWritten;
            public bool Galaxy;
            public bool Local;
            public void Configure(bool? hdr,bool msaaOff)
            {
                if (!Configured || Camera.allowHDR!=HdrWritten) HdrBefore=Camera.allowHDR;
                if (!Configured || Camera.allowMSAA!=MsaaWritten) MsaaBefore=Camera.allowMSAA;
                // An explicit LDR profile also overrides HDR left on the camera by TUFX.
                HdrWritten=hdr ?? HdrBefore;
                MsaaWritten=MsaaBefore && !msaaOff;
                if (Camera.allowHDR!=HdrWritten) Camera.allowHDR=HdrWritten;
                if (Camera.allowMSAA!=MsaaWritten) Camera.allowMSAA=MsaaWritten;
                Configured=true;
            }
            public void Clear()
            {
                if (Hook) { Hook.Release(); UnityEngine.Object.Destroy(Hook); Hook=null; }
                if (Camera && Configured)
                {
                    if (Camera.allowHDR==HdrWritten) Camera.allowHDR=HdrBefore;
                    if (Camera.allowMSAA==MsaaWritten) Camera.allowMSAA=MsaaBefore;
                }
                Configured=false;
            }
        }

        readonly List<Slot> slots=new List<Slot>(5);
        readonly List<Behaviour> paused=new List<Behaviour>();
        Camera[] buffer=new Camera[12];
        Camera primary;
        Type tufxType;
        bool reAtmo,failed,running;
        Library state;
        readonly StockScreenshots screenshots=new StockScreenshots();
        ReplayController replay;
        FlightStudio studio;
        ShotAssistant assistant;
        ShotDirector director;
        float effectiveFocal;
        bool mirror,weather;
        float nextScan;
        bool LensAllowed => state.Scene==Flight || state.Scene==SpaceCenter;
        bool LensActive => LensAllowed && state.Camera;
        bool Linked;
        bool Replacing => state.Filter || LensActive;
        bool Engaged => (Replacing || replay.NeedsFrame) && !failed;
        bool wasReplacing;

        static string CurrentScene()
        {
            switch(HighLogic.LoadedScene)
            {
                case GameScenes.MAINMENU: return Menu;
                case GameScenes.EDITOR: return Editor;
                case GameScenes.SPACECENTER: return SpaceCenter;
                case GameScenes.TRACKSTATION: return Tracking;
                case GameScenes.FLIGHT:
                    if (MapView.fetch!=null && MapView.MapIsEnabled) return Map;
                    if (CameraManager.Instance!=null)
                    {
                        var mode=CameraManager.Instance.currentCameraMode;
                        if (mode==CameraManager.CameraMode.IVA || mode==CameraManager.CameraMode.Internal) return Internal;
                    }
                    return Flight;
                default: return null;
            }
        }

        void Initialize(string scene)
        {
            foreach(var assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                string name=assembly.GetName().Name;
                if (name=="ReAtmo") reAtmo=true;
                if (name=="Waterfall") WaterfallSupport.Installed=true;
                if (name=="TUFX") tufxType=assembly.GetType("UnityEngine.Rendering.PostProcessing.PostProcessLayer");
            }
            state=new Library(tufxType!=null);
            RecordingPaths.PrepareOnce(KSPUtil.ApplicationRootPath,
                message=>Debug.LogWarning("[ReCam] Kept legacy recordings in place. "+message));
            replay=new ReplayController();
            studio=new FlightStudio(this);
            assistant=new ShotAssistant();
            director=new ShotDirector();
            state.Switch(scene);
            running=true;
            if(HighLogic.LoadedSceneIsFlight) PauseSupport.Flight.HandlePlaybackKey=HandlePlaybackKey;
            BindApi();
            InitUI();
            try { Assets.Init(); }
            catch(Exception e) { Fail(e); }
        }

        int lastPlaybackToggle=-1;
        bool HandlePlaybackKey()
        {
            if(!running || !studio.Viewing) return false;
            if(!studio.Exposing && !studio.Encoding && lastPlaybackToggle!=Time.frameCount)
            {
                lastPlaybackToggle=Time.frameCount;
                studio.TogglePlay();
            }
            return true;
        }

        void MotionShortcuts()
        {
            if(failed || state.Scene!=Flight || !HighLogic.LoadedSceneIsFlight || replay.Playing ||
               studio.Exposing || studio.Encoding || (!studio.Viewing && FlightDriver.Pause)) return;
            var key=PauseSupport.Flight.MotionKey(LockName,FlightStudio.Lock);
            if(key==KeyCode.None || (!hidden && visible && (options || selecting || editing!=""))) return;
            if(studio.Viewing)
            {
                if(!FlightDriver.Pause || ShotDirector.CameraToolsActive) return;
                if(key==KeyCode.F6) ToggleCameraTake();
                else HandlePlaybackKey();
            }
            else if(key==KeyCode.F7) director.TogglePause();
            else if(director.Playing || (LensActive && !ShotDirector.CameraBusy)) director.ToggleMove(state.Lens);
        }

        void BindApi()
        {
            CameraApi.Attach(this,()=>state.Lens.FocalLength,SetFocalLength);
            Camera.onPreRender+=PublishView;
        }
        void OnEnable() { if(running) BindApi(); }
        bool SetFocalLength(float mm)
        {
            if(!running || failed || !LensActive || director.Playing || replay.Playing || studio.Viewing ||
               (state.Scene==Flight && ShotDirector.CameraBusy)) return false;
            if(state.Lens.FocalLength!=mm)
            {
                // A zoom animation must not invalidate the grade LUT or write config on each step.
                state.Lens.FocalLength=mm; state.Dirty=true; lastChange=Time.unscaledTime;
            }
            return true;
        }
        void PublishView(Camera camera)
        {
            if(camera==primary && !failed && LensActive && !studio.Viewing && !replay.Playing)
                CameraApi.Publish(this,camera,state.Lens.FocalLength,false,state.Scene==Flight && ShotDirector.CameraBusy,
                    state.Lens.SensorWidth);
        }

        void FixedUpdate() { if(running && studio.Recording) studio.Sample(); }

        void Fail(Exception error)
        {
            if (failed) return;
            failed=true;
            studio.Stop();
            CameraApi.Clear(this);
            replay.Stop();
            director.Stop();
            Debug.LogError("[ReCam] Disabled for this scene. "+error);
        }

        void Update()
        {
            if(!running) return;
            if(state.HighQualityScreenshots) screenshots.Tick();
            replay.Tick();
            // Handle finish before Tick can auto-save at the out point.
            MotionShortcuts();
            studio.Tick();
            if (replay.Playing && Input.GetKeyDown(KeyCode.Escape)) replay.Stop();
            UpdateUI();
            FilterTick();
            string scene=CurrentScene();
            if(scene!=null && scene!=state.Scene)
            {
                screenshots.Restore();
                studio.Stop();
                director.Stop();
                replay.Stop();
                Detach();
                state.Switch(scene);
                nextScan=0;
                ResetTop();
                ResetPage();
            }
        }

        void LateUpdate()
        {
            if(!running) return;
            if (failed || !LensActive || state.Scene!=Flight || replay.Playing || studio.Viewing) director.Stop();
            else director.Update(state.Lens);
            assistant.Tick(director);
            if(studio.Viewing)
            {
                // Avoid running a second ReCam post-processing chain under the full-screen preview.
                if(slots.Count!=0 || paused.Count!=0) { Detach(); nextScan=0; }
                studio.Render(state,reAtmo);
                return;
            }
            else if(!LensActive || replay.Playing) CameraApi.Clear(this);
            if(wasReplacing!=Replacing)
            {
                wasReplacing=Replacing;
                Detach(); nextScan=0;
            }
            if(!Engaged)
            {
                if(slots.Count!=0 || paused.Count!=0) Detach();
                return;
            }
            try
            {
                if(!primary || !primary.isActiveAndEnabled || Time.unscaledTime>=nextScan)
                {
                    Scan();
                    nextScan=Time.unscaledTime+.45f;
                }
                if(!primary) { if(!studio.Viewing) CameraApi.Clear(this); return; }
                foreach(var layer in paused) if(layer && layer.enabled) layer.enabled=false;
                var p=state.Profile;
                bool? hdr=state.Applying ? p.Hdr : (bool?)null;
                for(int i=0;i<slots.Count;i++)
                {
                    var slot=slots[i];
                    if (!slot.Camera || !slot.Camera.isActiveAndEnabled) continue;
                    bool second=slot.Camera!=primary;
                    slot.Configure(hdr,hdr==true && p.Get("Bloom")!=null);
                    if (second && (slot.Galaxy || !state.Applying || p.SecondaryAntialiasing=="None"))
                    {
                        if (slot.Hook) { slot.Hook.Release(); Destroy(slot.Hook); slot.Hook=null; }
                        continue;
                    }
                    if (!slot.Hook)
                    {
                        slot.Hook=slot.Camera.gameObject.AddComponent<FrameHook>();
                        slot.Hook.Failed=Fail;
                    }
                    slot.Hook.Bind(slot.Camera,state,second,!second && slot.Local && LensActive,reAtmo,replay,assistant);
                    slot.Hook.ToolbarSource=null;
                    if (!second)
                    {
                        if(glass!=null && slot.Hook.enabled)
                        {
                            // An existing image effect already has a resolved source.
                            // Do not enable a full-screen image effect just for the bar.
                            glassFromEffect=true;
                            slot.Hook.ToolbarSource=sampleGlass;
                        }
                        Linked=slot.Hook.Linked;
                        mirror=slot.Hook.Mirror;
                        weather=slot.Hook.WeatherLive;
                        effectiveFocal=slot.Hook.Focal;
                        if(LensActive && slot.Local) PublishView(primary);
                        else if(!studio.Viewing) CameraApi.Clear(this);
                    }
                }
            }
            catch(Exception e) { Fail(e); Detach(); }
        }

        void Scan()
        {
            int count=Camera.allCamerasCount;
            if (count>buffer.Length) buffer=new Camera[Mathf.NextPowerOfTwo(count)];
            count=Camera.GetAllCameras(buffer);
            Camera best=null;
            int score=1;
            for(int i=0;i<count;i++)
            {
                Camera c=buffer[i];
                int rank=Rank(c);
                if (rank>score) { score=rank; best=c; }
            }
            if (best!=primary || !best)
            {
                Detach();
                if(!best) return;
                primary=best;
                Debug.Log("[ReCam] "+state.Scene+" on "+best.name);
            }
            for(int i=slots.Count-1;i>=0;i--)
            {
                var c=slots[i].Camera;
                if(c && c.isActiveAndEnabled && Rank(c)!=0) continue;
                slots[i].Clear();
                slots.RemoveAt(i);
            }
            for(int i=0;i<count;i++)
            {
                var c=buffer[i]; buffer[i]=null;
                if (Rank(c)==0) continue;
                bool known=false;
                for(int j=0;j<slots.Count;j++) if(slots[j].Camera==c) { known=true; break; }
                if (!known) slots.Add(new Slot { Camera=c, Galaxy=c.name=="GalaxyCamera",
                    Local=c.name=="Camera 00" || c.name=="Camera 01" });
                // Scope the pause to post-process layers defined by TUFX.dll on these world cameras.
                if(Replacing && tufxType!=null && c.GetComponent(tufxType) is Behaviour fx && fx.enabled && !paused.Contains(fx))
                {
                    paused.Add(fx);
                    fx.enabled=false;
                }
            }
        }

        int Rank(Camera c)
        {
            if (!c || !c.isActiveAndEnabled || c.orthographic || c.targetTexture) return 0;
            string n=c.name;
            if (state.Scene==Menu) return n=="Landscape Camera"?10:n=="Main Camera"?5:0;
            if (state.Scene==Editor)
            {
                if(EditorCamera.Instance!=null && c==EditorCamera.Instance.cam) return 10;
                return n=="Camera 00" || n=="Editor Camera"?7:n=="Camera 01"?2:0;
            }
            if (state.Scene==Map || state.Scene==Tracking) return n=="Camera ScaledSpace"?10:n=="GalaxyCamera"?1:0;
            if (state.Scene==Internal && n=="InternalCamera") return 12;
            if(n=="Camera 00") return 10;
            if(n=="Camera 01") return 6;
            if(n=="Camera ScaledSpace") return 3;
            return n=="GalaxyCamera"?1:0;
        }

        void Detach()
        {
            foreach(var slot in slots) slot.Clear();
            slots.Clear();
            foreach(var layer in paused) if (layer) layer.enabled=true;
            paused.Clear();
            primary=null; Linked=false;
        }

        void OnDisable()
        {
            if (!running) return;
            screenshots.Restore();
            FocalSlider.Release();
            Camera.onPreRender-=PublishView;
            studio.Stop(); CameraApi.Clear(this,true);
            director.Stop(); replay.Stop(); Detach(); ResetTop(); Unlock();
        }

        void Shutdown()
        {
            if (!running) return;
            running=false;
            if(PauseSupport.Flight.HandlePlaybackKey==HandlePlaybackKey) PauseSupport.Flight.HandlePlaybackKey=null;
            Camera.onPreRender-=PublishView;
            studio.Dispose(); CameraApi.Clear(this,true);
            director.Dispose(); assistant.Dispose(); replay.Dispose();
            Detach(); CloseUI(); Assets.DropTextures();
            if (state.Dirty) state.Save();
        }
    }
}
