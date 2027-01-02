using System;
using System.Collections.Generic;
using UnityEngine;

namespace ReCam
{
    [KSPAddon(KSPAddon.Startup.EveryScene,false)]
    [DefaultExecutionOrder(30000)]
    public sealed partial class ReCamScene : MonoBehaviour
    {
        const string Flight=CockpitView.Flight, SpaceCenter="SpaceCenterSceneProfile", Menu="MainMenuProfile",
            Editor="EditorSceneProfile", Map="MapSceneProfile", Internal=CockpitView.Internal, Tracking="TrackingStationProfile";
        sealed class Slot : CameraOverrides
        {
            public FrameHook Hook;
            public readonly bool Galaxy, Local;
            public bool Seen;
            public Slot(Camera camera) : base(camera)
            {
                string name=camera.name;
                Galaxy=name=="GalaxyCamera";
                Local=name=="Camera 00" || name=="Camera 01";
            }
            public void Clear()
            {
                if (Hook) { Hook.Release(); UnityEngine.Object.Destroy(Hook); Hook=null; }
                Restore();
            }
        }

        readonly List<Slot> slots=new List<Slot>(5);
        Camera[] buffer=new Camera[12];
        int[] ranks=new int[12];
        Camera primary;
        InternalCamera cabinOwner;
        Camera cabin;
        Type tufxType;
        bool reAtmo,failed,running;
        Library state;
        readonly StockScreenshots screenshots=new StockScreenshots();
        ReplayController replay;
        FlightStudio studio;
        ShotDirector director;
        float effectiveFocal;
        bool mirror,weather;
        float nextScan;
        bool LensAllowed => !vehicleCabin && (state.Scene==Flight || state.Scene==SpaceCenter);
        bool LensActive => LensAllowed && (state.Camera || photo!=null || director.Playing);
        bool hdrLensSupported;
        CameraSettings ActiveLens => photo?.Lens ?? state.Lens;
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
            bool externalFlares=false;
            foreach(var assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                string name=assembly.GetName().Name;
                if (name=="ProceduralLensFlares") externalFlares=true;
                if (name=="ReAtmo") reAtmo=true;
                if (name=="Waterfall") WaterfallSupport.Installed=true;
                if (name=="TUFX") tufxType=assembly.GetType("UnityEngine.Rendering.PostProcessing.PostProcessLayer");
                if(HighLogic.LoadedSceneIsFlight && detectedVehicles==null)
                    detectedVehicles=ToolbarVehicles.Discover(assembly,vehicleError);
            }
            state=new Library(tufxType!=null);
            state.ExternalFlares=externalFlares;
            RecordingPaths.PrepareOnce(KSPUtil.ApplicationRootPath,
                message=>Debug.LogWarning("[ReCam] Kept legacy recordings in place. "+message));
            replay=new ReplayController();
            studio=new FlightStudio(this);
            director=new ShotDirector();
            hdrLensSupported=SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.ARGBHalf);
            state.Switch(scene);
            running=true;
            if(HighLogic.LoadedSceneIsFlight) PauseSupport.Flight.HandlePlaybackKey=HandlePlaybackKey;
            if(HighLogic.LoadedSceneIsFlight) GameEvents.onGameSceneLoadRequested.Add(PhotoDeparture);
            BindApi();
            InitUI();
            try { Assets.Init(); }
            catch(Exception e) { Fail(e); }
        }

        int lastPlaybackToggle=-1;
        bool HandlePlaybackKey()
        {
            if(photo!=null) { photo.TogglePause=true; return true; }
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
            if(failed || director.DroneActive || vehicleCabin || state.Scene!=Flight || !HighLogic.LoadedSceneIsFlight || replay.Playing ||
               studio.Exposing || studio.Encoding || (!studio.Viewing && FlightDriver.Pause)) return;
            var key=PauseSupport.Flight.MotionKey(LockName,FlightStudio.Lock);
            if(key==KeyCode.None || (!hidden && visible && (options || selecting || editing!="" || (page==3 && editingScript)))) return;
            if(studio.Viewing)
            {
                if(!FlightDriver.Pause || ShotDirector.CameraToolsActive) return;
                if(key==KeyCode.F6) ToggleCameraTake();
                else HandlePlaybackKey();
            }
            else if(key==KeyCode.F7) director.TogglePause();
            else if(director.Playing || !ShotDirector.CameraBusy) director.ToggleMove(state.Lens);
        }

        void BindApi()
        {
            if(HighLogic.LoadedSceneIsFlight) ToolbarApi.VehicleInputGuard=BlocksVehicleInput;
            CameraApi.Attach(this,()=>ActiveLens.FocalLength,SetFocalLength);
            Camera.onPreRender+=PublishView;
        }
        void OnEnable() { if(running) BindApi(); }
        bool SetFocalLength(float mm)
        {
            if(!running || failed || !LensActive || director.Playing || replay.Playing || studio.Viewing ||
               (state.Scene==Flight && ShotDirector.CameraBusy)) return false;
            if(photo!=null) { photo.Lens.FocalLength=mm; return true; }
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
                CameraApi.Publish(this,camera,ActiveLens.FocalLength,false,state.Scene==Flight && ShotDirector.CameraBusy,
                    ActiveLens.SensorWidth);
        }

        void FixedUpdate() { if(running && studio.Recording) studio.Sample(); }

        void Fail(Exception error)
        {
            if (failed) return;
            failed=true;
            ExitPhoto();
            studio.Stop();
            CameraApi.Clear(this);
            replay.Stop();
            director.Stop();
            Debug.LogError("[ReCam] Disabled for this scene. "+error);
        }

        void Update()
        {
            if(!running) return;
            SyncView();
            UpdateVehicles();
            PhotoTick();
            if(photo!=null) return;
            if(state.HighQualityScreenshots) screenshots.Tick();
            replay.Tick();
            StartQueuedMove();
            // Handle finish before Tick can auto-save at the out point.
            MotionShortcuts();
            studio.Tick();
            if (replay.Playing && Input.GetKeyDown(KeyCode.Escape)) replay.Stop();
            UpdateUI();
            FilterTick();
        }

        void SyncView()
        {
            string scene=CurrentScene();
            if(scene!=null && scene!=state.Scene)
            {
                bool seatChange=CockpitView.ChangesSeat(state.Scene,scene);
                ExitPhoto();
                EndDirectedMove();
                screenshots.Restore();
                if(!seatChange || studio.Viewing) studio.Stop();
                director.Stop();
                if(!seatChange || replay.Playing) replay.Stop();
                CameraApi.Clear(this);
                Detach();
                cabinOwner=null;
                cabin=null;
                state.Compare=false;
                state.Switch(scene);
                nextScan=0;
                ResetTop();
                ResetPage();
            }
        }

        void LateUpdate()
        {
            if(!running) return;
            // Other camera controllers can switch seats after our Update.
            SyncView();
            if(failed || vehicleCabin || state.Scene!=Flight || replay.Playing || studio.Viewing) director.Stop();
            else if(photo!=null) FlyPhoto();
            else if(director.DroneActive)
                director.FlyDrone(state.DroneFollow,state.DroneSpeed,!locked && (!visible || editing=="") &&
                    !PauseSupport.Flight.Typing());
            else if(!LensActive) director.Stop();
            else director.Update(state.Lens);
            if(photo!=null && !director.DroneActive) ExitPhoto();
            if(directedRecording && (!director.Playing || !replay.IsRecording)) EndDirectedMove();
            if(studio.Viewing)
            {
                // Avoid running a second ReCam post-processing chain under the full-screen preview.
                if(slots.Count!=0) { Detach(); nextScan=0; }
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
                if(slots.Count!=0) Detach();
                return;
            }
            try
            {
                bool cockpit=state.Scene==Internal;
                bool refresh=cockpit ? CockpitChanged() : !primary || !primary.isActiveAndEnabled;
                if(refresh || Time.unscaledTime>=nextScan)
                {
                    Scan(cockpit);
                    nextScan=Time.unscaledTime+(cockpit && !primary ? .1f : .45f);
                }
                if(!primary) { if(!studio.Viewing) CameraApi.Clear(this); return; }
                var p=state.Profile;
                bool? hdr=CameraOverrides.ResolveHdr(state.Applying,state.Scene==Editor,p?.Hdr ?? false);
                if (!hdr.HasValue && LensActive && hdrLensSupported) hdr=true;
                bool msaaOff=state.Applying && hdr==true && p.Get("Bloom")!=null;
                for(int i=0;i<slots.Count;i++)
                {
                    var slot=slots[i];
                    if (!slot.Camera || !slot.Camera.isActiveAndEnabled) continue;
                    bool second=slot.Camera!=primary;
                    slot.Configure(hdr,msaaOff);
                    if (second && (cockpit || slot.Galaxy || !state.Applying || p.SecondaryAntialiasing=="None"))
                    {
                        if (slot.Hook) { slot.Hook.Release(); Destroy(slot.Hook); slot.Hook=null; }
                        continue;
                    }
                    if (!slot.Hook)
                    {
                        slot.Hook=slot.Camera.gameObject.AddComponent<FrameHook>();
                        slot.Hook.Failed=Fail;
                    }
                    slot.Hook.Bind(slot.Camera,state,second,!second && slot.Local && LensActive,reAtmo,replay,
                        photo?.Lens,photo!=null && photo.Pending ? capturePhoto : null,
                        !second && LensAllowed && !state.ExternalFlares);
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
                        if(photo!=null) photo.FocusMetres=slot.Hook.FocusMetres;
                        if(LensActive && slot.Local) PublishView(primary);
                        else if(!studio.Viewing) CameraApi.Clear(this);
                    }
                }
            }
            catch(Exception e) { Fail(e); Detach(); }
        }

        bool ResolveCabin()
        {
            var owner=InternalCamera.Instance;
            bool changed=owner!=cabinOwner;
            if(changed || (owner && !cabin))
            {
                cabinOwner=owner;
                cabin=owner ? owner.GetComponent<Camera>() : null;
            }
            return changed;
        }

        bool CockpitChanged()
        {
            if(ResolveCabin() || (cabin && cabin!=primary && CockpitView.OnScreen(cabin))) return true;
            if(!primary) return slots.Count!=0;
            int display=primary.targetDisplay;
            for(int i=0;i<slots.Count;i++)
                if(!CockpitView.OnScreen(slots[i].Camera) || slots[i].Camera.targetDisplay!=display)
                    return true;
            return false;
        }

        int CollectCameras()
        {
            int count=Camera.allCamerasCount;
            if (count>buffer.Length)
            {
                buffer=new Camera[Mathf.NextPowerOfTwo(count)];
                ranks=new int[buffer.Length];
            }
            return Camera.GetAllCameras(buffer);
        }

        void Scan(bool cockpit)
        {
            int count=CollectCameras();
            Camera best=null;
            Camera world=cockpit && FlightCamera.fetch ? FlightCamera.fetch.mainCamera : null;
            int score=cockpit ? CockpitView.PrimaryRank-1 : 1;
            for(int i=0;i<count;i++)
            {
                Camera c=buffer[i];
                int rank=ranks[i]=cockpit ? CockpitView.Rank(c,cabin,world) : Rank(c);
                if (rank>score) { score=rank; best=c; }
            }
            if (best!=primary || !best)
            {
                Detach();
                if(!best) { Array.Clear(buffer,0,count); return; }
                primary=best;
                Debug.Log("[ReCam] "+state.Scene+" on "+best.name);
            }
            foreach(var slot in slots) slot.Seen=false;
            for(int i=0;i<count;i++)
            {
                var c=buffer[i]; buffer[i]=null;
                if (ranks[i]==0) continue;
                Slot slot=null;
                for(int j=0;j<slots.Count;j++) if(slots[j].Camera==c) { slot=slots[j]; break; }
                if (slot==null)
                {
                    slot=new Slot(c);
                    slots.Add(slot);
                }
                slot.Seen=true;
                // Scope the pause to post-process layers defined by TUFX.dll on these world cameras.
                if(Replacing) slot.PauseLayer(tufxType);
            }
            for(int i=slots.Count-1;i>=0;i--)
            {
                if(slots[i].Seen) continue;
                slots[i].Clear();
                slots.RemoveAt(i);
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
            if(n=="Camera 00") return 10;
            if(n=="Camera 01") return 6;
            if(n=="Camera ScaledSpace") return 3;
            return n=="GalaxyCamera"?1:0;
        }

        void Detach()
        {
            foreach(var slot in slots) slot.Clear();
            slots.Clear();
            primary=null; Linked=false;
        }

        void OnDisable()
        {
            if (!running) return;
            ExitPhoto();
            ReleasePhotoKeys();
            EndDirectedMove();
            if(ToolbarApi.VehicleInputGuard==BlocksVehicleInput) ToolbarApi.VehicleInputGuard=null;
            screenshots.Restore();
            FocalSlider.Release();
            Camera.onPreRender-=PublishView;
            studio.Stop(); CameraApi.Clear(this,true);
            director.Stop(); replay.Stop(); Detach(); ResetTop(); Unlock();
        }

        void Shutdown()
        {
            if (!running) return;
            ExitPhoto();
            ReleasePhotoKeys();
            photos?.Dispose();
            GameEvents.onGameSceneLoadRequested.Remove(PhotoDeparture);
            running=false;
            if(ToolbarApi.VehicleInputGuard==BlocksVehicleInput) ToolbarApi.VehicleInputGuard=null;
            if(PauseSupport.Flight.HandlePlaybackKey==HandlePlaybackKey) PauseSupport.Flight.HandlePlaybackKey=null;
            Camera.onPreRender-=PublishView;
            studio.Dispose(); CameraApi.Clear(this,true);
            director.Dispose(); replay.Dispose();
            Detach(); CloseUI(); Assets.DropTextures();
            if (state.Dirty) state.Save();
        }
    }
}
