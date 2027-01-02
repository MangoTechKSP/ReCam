using System;
using UnityEngine;

namespace ReCam
{
    // Session-only controls. Never replace the live lens or mark the saved profile dirty.
    internal sealed class PhotoSettings
    {
        internal enum Dial { None, Aperture, Shutter, Iso, Exposure, Focus, Speed }
        internal CameraSettings Lens;
        readonly CameraSettings initial;
        readonly float initialSpeed;
        internal float Speed, Roll, FocusMetres;
        internal bool Grid=true, Expanded, Clean, Follow, Exit, TogglePause, Shoot, Pending;
        internal float RequestedAt, PreviewUntil, NoticeUntil;
        internal string Notice;
        internal Dial Selected;
        internal bool Dragging, Adjusting;
        internal PhotoSettings(CameraSettings current,float speed,float focal)
        {
            initial=current.Snapshot();
            initial.FocalLength=focal;
            if(!initial.DepthOfField) { initial.FocusDistance=0; initial.FocusTrim=0; }
            initial.DepthOfField=true;
            initial.Clamp();
            initialSpeed=Mathf.Clamp(speed,1,500);
            Reset();
        }

        internal void Reset()
        {
            Lens=initial.Snapshot();
            Roll=0;
            Speed=initialSpeed;
            Selected=Dial.None;
            Dragging=Adjusting=false;
        }

        internal float Scale => Mathf.Log(Lens.FocalLength/8f)/Mathf.Log(250);
        internal void SetScale(float amount)
        {
            float value=8*Mathf.Pow(250,Mathf.Clamp01(amount));
            Lens.FocalLength=Mathf.Clamp(Mathf.Round(value*10)/10,8,2000);
        }
        internal void Wheel(float delta,bool fine)
        {
            if(delta==0) return;
            float step=fine ? .012f : .12f;
            Lens.FocalLength=Mathf.Clamp(Lens.FocalLength*Mathf.Exp(Mathf.Clamp(delta,-6,6)*step),8,2000);
        }
        internal float ManualFocus => Lens.FocusDistance>0 ? Lens.FocusDistance : Mathf.Max(.1f,FocusMetres);
        internal bool Autofocus => Lens.DepthOfField && Lens.FocusDistance==0;
        internal void ToggleFocus()
        {
            Lens.FocusDistance=Autofocus ? ManualFocus : 0;
            Lens.FocusTrim=0;
            Lens.DepthOfField=true;
        }
        internal void ChangeFocus(float delta)
        {
            Lens.DepthOfField=true;
            Lens.FocusDistance=Mathf.Clamp(ManualFocus*Mathf.Exp(delta),.1f,100000f);
        }
        internal float Sensitivity => Mathf.Clamp(36/Lens.EquivalentFocalLength,.016f,1);
        internal void Adjust(Dial dial,float normal)
        {
            float t=Mathf.Clamp01(normal);
            float Geometric(float lo,float hi) => lo*Mathf.Pow(hi/lo,t);
            switch(dial)
            {
                case Dial.Aperture: Lens.Aperture=Geometric(1,32); break;
                case Dial.Shutter: Lens.ShutterSpeed=Mathf.Round(Geometric(15,8000)); break;
                case Dial.Iso: Lens.Iso=Mathf.Round(Geometric(25,12800)); break;
                case Dial.Exposure: Lens.Exposure=Mathf.Round((10*t-5)*10)*.1f; break;
                case Dial.Focus: Lens.DepthOfField=true; Lens.FocusDistance=Geometric(.1f,100000); break;
                case Dial.Speed: Speed=Geometric(1,500); break;
            }
        }

        internal float Normal(Dial dial)
        {
            float Position(float value,float lo,float hi) => Mathf.Clamp01(Mathf.Log(value/lo)/Mathf.Log(hi/lo));
            switch(dial)
            {
                case Dial.Aperture: return Position(Lens.Aperture,1,32);
                case Dial.Shutter: return Position(Lens.ShutterSpeed,15,8000);
                case Dial.Iso: return Position(Lens.Iso,25,12800);
                case Dial.Exposure: return (Lens.Exposure+5)/10;
                case Dial.Focus: return Position(ManualFocus,.1f,100000);
                case Dial.Speed: return Position(Speed,1,500);
                default: return 0;
            }
        }
        internal void ResetDial()
        {
            switch(Selected)
            {
                case Dial.Aperture: Lens.Aperture=initial.Aperture; break;
                case Dial.Shutter: Lens.ShutterSpeed=initial.ShutterSpeed; break;
                case Dial.Iso: Lens.Iso=initial.Iso; break;
                case Dial.Exposure: Lens.Exposure=initial.Exposure; break;
                case Dial.Focus: Lens.FocusDistance=initial.FocusDistance; Lens.FocusTrim=initial.FocusTrim; break;
                case Dial.Speed: Speed=initialSpeed; break;
            }
        }
    }
}
