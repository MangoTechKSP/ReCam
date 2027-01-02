using System;
using System.IO;
using UnityEngine;
using KSP.UI;

namespace ReCam
{
    public sealed partial class ReCamScene
    {
        const string PhotoLock="MangoTech.ReCam.Photo";
        readonly PauseSupport.PhotoPause photoPause=new PauseSupport.PhotoPause();
        readonly PhotoOverlay photoOverlay=new PhotoOverlay();
        PhotoSettings photo;
        PhotoCapture photos;
        Action<RenderTexture> capturePhoto;
        bool restoreHud,borrowDrone,photoKeys;
        bool PhotoAvailable => running && !failed && photo==null && state.Scene==Flight &&
            !vehicleCabin && !replay.NeedsFrame && !studio.Busy && !director.Playing &&
            HighLogic.LoadedSceneIsFlight && !FlightDriver.Pause && !ShotDirector.CameraToolsActive;

        void RequestPhotoMode()
        {
            if(!PhotoAvailable || !FlightGlobals.ready || Time.timeScale<=0 || ShotDirector.CameraBusy)
            {
                ViewWarning("请先切回飞行外景并停止录像、回放或运镜。");
                return;
            }
            try
            {
                var rig=FlightCamera.fetch;
                var cam=rig.mainCamera;
                float mm=state.Lens.FocalLength;
                if(!LensActive && cam) mm=CameraSettings.FocalFromVerticalFov(cam.fieldOfView,cam.aspect,state.Lens.SensorWidth);
                if(photos==null)
                {
                    photos=new PhotoCapture(Path.Combine(RecordingPaths.Root(KSPUtil.ApplicationRootPath),"Photos"));
                    capturePhoto=ExposePhoto;
                }
                borrowDrone=director.DroneActive;
                photo=new PhotoSettings(state.Lens,state.DroneSpeed,mm) { Follow=borrowDrone && state.DroneFollow };
                if((!borrowDrone && !director.StartDrone(false)) || !photoPause.Enter())
                {
                    ExitPhoto();
                    ViewWarning("无法暂停飞行，请检查相机或暂停设置。");
                    return;
                }
                // The shutter shares Space with staging. Keep staging and ESC
                // locked until their release, even across a rapid exit.
                InputLockManager.SetControlLock(ControlTypes.STAGING|ControlTypes.PAUSE|ControlTypes.CAMERAMODES|
                    ControlTypes.MAP_TOGGLE|ControlTypes.TIMEWARP|ControlTypes.VESSEL_SWITCHING|
                    ControlTypes.QUICKLOAD|ControlTypes.QUICKSAVE|ControlTypes.TARGETING,PhotoLock);
                photoKeys=true;
                state.Compare=false;
                if(visible) Toggle();
                ResetTop();
                Unlock();
                restoreHud=!hidden && UIMasterController.Instance!=null && UIMasterController.Instance.IsUIShowing;
                if(restoreHud) GameEvents.onHideUI.Fire();
                nextScan=0;
            }
            catch(Exception e)
            {
                ExitPhoto();
                Debug.LogWarning("[ReCam] Photo mode could not start. "+e);
                ViewWarning("无法暂停飞行，请检查相机或暂停设置。");
            }
        }

        void PhotoDeparture(GameScenes scene)
        {
            ExitPhoto();
            ReleasePhotoKeys();
        }

        void ReleasePhotoKeys()
        {
            if(!photoKeys) return;
            photoKeys=false;
            InputLockManager.RemoveControlLock(PhotoLock);
        }

        void ExitPhoto()
        {
            if(photo==null) return;
            photo=null;
            try
            {
                if(!borrowDrone) director.Stop();
                borrowDrone=false;
                photoPause.Exit();
            }
            finally
            {
                bool show=restoreHud;
                restoreHud=false;
                nextScan=0;
                if(!Input.GetKey(KeyCode.Escape) && !Input.GetKey(KeyCode.Space)) ReleasePhotoKeys();
                if(show && hidden) GameEvents.onShowUI.Fire();
            }
        }

        void PhotoNotice(string key)
        {
            if(photo==null) return;
            photo.Notice=key;
            photo.NoticeUntil=Time.unscaledTime+3;
        }

        void ExposePhoto(RenderTexture frame)
        {
            if(photo==null || !photo.Pending) return;
            photo.Pending=false;
            photos.Capture(frame);
            if(photos.Error!=null) ReportPhotoError();
        }

        void ReportPhotoError()
        {
            Debug.LogWarning("[ReCam] Photo capture: "+photos.Error);
            PhotoNotice("照片保存失败");
        }

        void PhotoTick()
        {
            if(photos!=null && photos.Busy)
            {
                photos.Tick();
                if(!photos.Busy)
                {
                    if(photos.Error!=null) ReportPhotoError();
                    else if(photo!=null)
                    {
                        photo.PreviewUntil=Time.unscaledTime+4;
                        PhotoNotice("照片已保存");
                    }
                }
            }
            bool shortcut=Input.GetKeyDown(KeyCode.P) && PauseSupport.Settings.Held()==EventModifiers.Alt;
            if(photo==null)
            {
                if(photoKeys && !Input.GetKey(KeyCode.Escape) && !Input.GetKeyUp(KeyCode.Escape) &&
                    !Input.GetKey(KeyCode.Space) && !Input.GetKeyUp(KeyCode.Space)) ReleasePhotoKeys();
                if(shortcut && !photoKeys && Application.isFocused && !PauseSupport.Flight.Typing() &&
                    (!visible || (editing=="" && !selecting && !(page==3 && editingScript))) &&
                    (!InputLockManager.IsAllLocked(ControlTypes.KEYBOARDINPUT) || locked))
                    RequestPhotoMode();
                return;
            }
            if(photo.Exit || shortcut || Input.GetKeyDown(KeyCode.Escape) || !director.DroneActive ||
                state.Scene!=Flight || !HighLogic.LoadedSceneIsFlight || FlightDriver.Pause ||
                !Application.isFocused || vehicleCabin || ShotDirector.CameraBusy)
            {
                ExitPhoto();
                return;
            }
            if(photo.Pending && Time.unscaledTime-photo.RequestedAt>2)
            {
                photo.Pending=false;
                PhotoNotice("相机没有返回画面，请重试。");
            }
            if(PauseSupport.Flight.Typing()) return;
            if(Input.GetKeyDown(KeyCode.H)) photo.Clean=!photo.Clean;
            if(Input.GetKeyDown(KeyCode.C)) photo.Grid=!photo.Grid;
            if(Input.GetKeyDown(KeyCode.V)) photo.Follow=!photo.Follow;
            if(Input.GetKeyDown(KeyCode.P) || photo.TogglePause)
            {
                photo.TogglePause=false;
                photoPause.Toggle();
            }
            bool fine=Input.GetKey(KeyCode.LeftShift)||Input.GetKey(KeyCode.RightShift);
            float dt=Mathf.Clamp(Time.unscaledDeltaTime,0,.1f)*(fine?.15f:1);
            float Axis(KeyCode positive,KeyCode negative)=>(Input.GetKey(positive)?1:0)-(Input.GetKey(negative)?1:0);
            photo.Wheel(Input.mouseScrollDelta.y,fine);
            float focus=Axis(KeyCode.R,KeyCode.F);
            if(focus!=0) { photo.ChangeFocus(focus*dt*1.25f); photo.Expanded=true; }
            float ev=Axis(KeyCode.T,KeyCode.G);
            if(ev!=0) { photo.Lens.Exposure=Mathf.Clamp(photo.Lens.Exposure+ev*dt*2,-5,5); photo.Expanded=true; }
            photo.Roll=Mathf.DeltaAngle(0,photo.Roll+Axis(KeyCode.Z,KeyCode.X)*dt*48);
            if(Input.GetMouseButtonDown(2)) photo.Roll=0;
            if(Input.GetKeyDown(KeyCode.Space) || photo.Shoot)
            {
                photo.Shoot=false;
                if(!photo.Pending && !photos.Busy)
                {
                    photo.Pending=true;
                    photo.RequestedAt=Time.unscaledTime;
                    photo.PreviewUntil=photo.NoticeUntil=0;
                }
            }
        }

        void FlyPhoto()
        {
            bool fine=Input.GetKey(KeyCode.LeftShift)||Input.GetKey(KeyCode.RightShift);
            director.FlyDrone(photo.Follow,photo.Speed*(fine?.15f:1),
                !photo.Dragging && !photo.Adjusting && !PauseSupport.Flight.Typing(),
                photo.Roll,photo.Sensitivity*(fine?.25f:1),true);
        }

        void DrawPhoto()
        {
            photoOverlay.Draw(photo,unicode,photoPause.Frozen,photos.Busy,photos.Preview);
        }
    }
}
