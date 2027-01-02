using System;
using UnityEngine;

namespace ReCam
{
    public sealed partial class ShotDirector
    {
        internal const string DroneLock="MangoTech.ReCam.Drone";
        // Keep the launcher, view switching, pause and map controls available.
        internal const ControlTypes DroneInputs=ControlTypes.PITCH|ControlTypes.YAW|ControlTypes.ROLL|
            ControlTypes.THROTTLE|ControlTypes.THROTTLE_CUT_MAX|ControlTypes.LINEAR|ControlTypes.STAGING|
            ControlTypes.SAS|ControlTypes.RCS|ControlTypes.WHEEL_STEER|ControlTypes.WHEEL_THROTTLE|
            ControlTypes.GROUPS_ALL|ControlTypes.ACTIONS_ALL|ControlTypes.EVA_INPUT|ControlTypes.CAMERACONTROLS|
            ControlTypes.TWEAKABLES|ControlTypes.MISC;
        readonly DroneMotion drone=new DroneMotion();
        internal bool DroneActive { get; private set; }

        internal bool StartDrone(bool follow)
        {
            Stop();
            if(!PrepareRig()) return false;
            try
            {
                var eye=rig.transform.position;
                AnchorDrone(eye);
                drone.Begin(eye,rig.transform.rotation,subject.CoM,follow);
                DroneActive=true;
                InputLockManager.SetControlLock(DroneInputs,DroneLock);
                Camera.onPostRender+=CameraFinished;
                return true;
            }
            catch(Exception ex) { DroneFailed(ex); return false; }
        }

        void AnchorDrone(Vector3 eye)
        {
            latitude=body.GetLatitude(eye);
            longitude=body.GetLongitude(eye);
            altitude=body.GetAltitude(eye);
        }

        void DroneFailed(Exception ex)
        {
            Stop();
            Debug.LogWarning("[ReCam] Drone camera released. "+ex);
        }

        internal void FlyDrone(bool follow,float speed,bool allowInput, float roll=0, float sensitivity=1, bool photo=false)
        {
            if(!DroneActive) return;
            try
            {
                RestorePose();
                if(!ExternalView || CameraBusy || !rig || rig!=FlightCamera.fetch || !finalCamera ||
                    !finalCamera.isActiveAndEnabled || !subject || subject!=FlightGlobals.ActiveVessel ||
                    !subject.loaded || subject.mainBody!=body || !Application.isFocused ||
                    Input.GetKeyDown(KeyCode.Escape))
                {
                    Stop();
                    return;
                }
                Vector3 keys=Vector3.zero;
                Vector2 look=Vector2.zero;
                if(allowInput && !FlightDriver.Pause && (photo || !InputLockManager.IsAllLocked(ControlTypes.KEYBOARDINPUT)))
                {
                    float Axis(KeyCode plus,KeyCode minus)=>(Input.GetKey(plus)?1:0)-(Input.GetKey(minus)?1:0);
                    keys=new Vector3(Axis(KeyCode.D,KeyCode.A),Axis(KeyCode.E,KeyCode.Q),Axis(KeyCode.W,KeyCode.S));
                    if(Input.GetMouseButton(1) && !Input.GetMouseButtonDown(1))
                        look=new Vector2(Input.GetAxis("Mouse X"),Input.GetAxis("Mouse Y"))*(2*sensitivity);
                }
                Vector3 centre=subject.CoM;
                Vector3 normal=LocalUp(subject);
                Vector3 origin=drone.Tracking ? centre : (Vector3)body.GetWorldSurfacePosition(latitude,longitude,altitude);
                Vector3 eye=drone.Step(origin,centre,normal,follow,keys,look,speed,Time.unscaledDeltaTime);
                bool nearGround=subject.radarAltitude<(eye-centre).magnitude+50;
                if((follow && nearGround) || (!follow && (drone.Tracking || keys.sqrMagnitude>0)))
                {
                    AnchorDrone(eye);
                    if(nearGround && body.pqsController!=null)
                    {
                        double floor=body.TerrainAltitude(latitude,longitude,!body.ocean)+.5;
                        if(altitude<floor)
                        {
                            altitude=floor;
                            eye=(Vector3)body.GetWorldSurfacePosition(latitude,longitude,altitude);
                        }
                    }
                }
                drone.Commit(eye,centre,normal);
                ApplyPose(eye,roll==0 ? drone.Rotation : drone.Rotation*Quaternion.AngleAxis(roll,Vector3.forward));
            }
            catch(Exception ex) { DroneFailed(ex); }
        }
    }
}
