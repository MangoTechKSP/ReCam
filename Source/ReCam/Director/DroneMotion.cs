using UnityEngine;

namespace ReCam
{
    // The host supplies a body-fixed position each frame so a floating-origin
    // shift cannot drag a free camera along with the active vessel.
    internal sealed class DroneMotion
    {
        Vector3 offset;
        internal Quaternion Rotation { get; private set; }
        internal bool Tracking { get; private set; }

        internal void Begin(Vector3 eye,Quaternion rotation,Vector3 target,bool follow)
        {
            offset=eye-target;
            Rotation=rotation;
            Tracking=follow;
        }

        internal Vector3 Step(Vector3 anchored,Vector3 target,Vector3 up,bool follow,Vector3 keys,
            Vector2 look,float speed,float dt)
        {
            Vector3 eye=Tracking ? target+offset : anchored;
            Vector3 forward=follow ? target-eye : Rotation*Vector3.forward;
            if(forward.sqrMagnitude<.0001f) forward=Rotation*Vector3.forward;
            forward.Normalize();
            var heading=Vector3.ProjectOnPlane(forward,up);
            if(heading.sqrMagnitude<.00001f) heading=Vector3.Cross(Rotation*Vector3.right,up);
            if(heading.sqrMagnitude<.00001f)
                heading=Vector3.Cross(Mathf.Abs(up.y)<.9f?Vector3.up:Vector3.forward,up);
            heading=Quaternion.AngleAxis(look.x,up)*heading.normalized;
            var right=Vector3.Cross(up,heading).normalized;
            float pitch=Mathf.Asin(Mathf.Clamp(Vector3.Dot(forward,up),-1,1))*Mathf.Rad2Deg;
            forward=Quaternion.AngleAxis(-Mathf.Clamp(pitch+look.y,-89.8f,89.8f),right)*heading;
            if(follow && look.sqrMagnitude>0) eye=target-forward*Mathf.Max(1,(target-eye).magnitude);
            var move=Vector3.ClampMagnitude(keys,1)*Mathf.Clamp(speed,1,500)*Mathf.Clamp(dt,0,.1f);
            // A fast approach must not cross the target and flip the view every frame.
            if(follow && move.z>0) move.z=Mathf.Min(move.z,Mathf.Max(0,Vector3.Dot(target-eye,heading)-1));
            eye+=right*move.x+up*move.y+heading*move.z;
            if(follow && (eye-target).sqrMagnitude<1) eye=target-forward;
            Rotation=Quaternion.LookRotation(forward,up);
            Tracking=follow;
            return eye;
        }

        internal void Commit(Vector3 eye,Vector3 target,Vector3 up)
        {
            offset=eye-target;
            if(!Tracking || offset.sqrMagnitude<.0001f) return;
            var aim=-offset.normalized;
            var guide=Vector3.ProjectOnPlane(up,aim);
            if(guide.sqrMagnitude<.00001f) guide=Vector3.ProjectOnPlane(Rotation*Vector3.up,aim);
            Rotation=Quaternion.LookRotation(aim,guide.normalized);
        }
    }
}
