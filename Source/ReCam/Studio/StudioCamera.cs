using System;
using UnityEngine;

namespace ReCam
{
    // The same pose solver and camera projection are used for scrubbing and every exported sample.
    internal static class StudioCamera
    {
        internal static float Gate(bool simulation,float width) => simulation ? width : CameraApi.FullFrameWidth;

        internal static void Pose(Framing key,Vector3 center,Quaternion ship,Vector3 up,Vector3 north,
            Vector3 anchor,float radius,out Vector3 eye,out Quaternion rotation)
        {
            var local=Quaternion.LookRotation(north,up);
            var frame=key.Mode==Rig.Ship || key.Mode==Rig.Pov ? ship : local;
            var trim=Quaternion.Euler(-key.Tilt,key.Pan,-key.Roll);
            var move=new Vector3(key.East,key.Height,key.North);
            if(key.Mode==Rig.Drone)
            {
                eye=anchor+local*move;
                rotation=local*Quaternion.Euler(-key.Pitch,key.Yaw,-key.Roll);
                return;
            }
            if(key.Mode==Rig.Pov)
            {
                eye=center+ship*(move+Vector3.forward*(radius+.3f));
                rotation=ship*trim;
                return;
            }
            Quaternion orbit=frame*Quaternion.Euler(-key.Pitch,key.Yaw,0);
            eye=(key.Mode==Rig.FlyBy ? anchor : center)+frame*move+orbit*Vector3.forward*key.Range;
            Vector3 aim=center-eye;
            if(aim.sqrMagnitude<.00001f) aim=-(orbit*Vector3.forward);
            var vertical=frame*Vector3.up;
            if(Mathf.Abs(Vector3.Dot(aim.normalized,vertical))>.99999f) vertical=orbit*Vector3.up;
            rotation=Quaternion.LookRotation(aim,vertical)*trim;
        }

        internal static void Configure(Camera copy,Camera source,RenderTexture target,Vector3 eye,
            Quaternion rot,float focal,bool hdr,float sensorWidthMm=CameraApi.FullFrameWidth,bool sceneDepth=false)
        {
            copy.CopyFrom(source);
            copy.enabled=false;
            copy.targetTexture=target;
            copy.rect=new Rect(0,0,1,1);
            copy.transform.SetPositionAndRotation(eye,rot);
            copy.ResetWorldToCameraMatrix();
            copy.aspect=target.width/(float)target.height;
            copy.usePhysicalProperties=false;
            copy.orthographic=false;
            copy.fieldOfView=CameraSettings.VerticalFov(focal,copy.aspect,sensorWidthMm);
            copy.ResetProjectionMatrix();
            // CopyFrom also inherits the live camera's TAA history projection.
            // Replays have no jitter, so transparent and opaque draws share one lens.
            copy.nonJitteredProjectionMatrix=copy.projectionMatrix;
            copy.useJitteredProjectionMatrixForTransparentRendering=true;
            copy.ResetCullingMatrix();
            copy.allowHDR=hdr;
            copy.allowMSAA=false;
            copy.stereoTargetEye=StereoTargetEyeMask.None;
            // Volumetric plumes on other vessels sample this camera's opaque depth.
            copy.depthTextureMode=sceneDepth ? DepthTextureMode.Depth : DepthTextureMode.None;
        }
    }
}
