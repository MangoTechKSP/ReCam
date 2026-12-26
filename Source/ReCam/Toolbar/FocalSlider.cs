using System;
#if !RECAM_TOOLBAR_TESTS
using UnityEngine;
#endif

namespace ReCam
{
    internal static class FocalSlider
    {
        const float Min=8,Max=2000,Radius=10;
        static readonly double LogSpan=Math.Log(Max/Min);

        internal static float Position(float mm) =>
            !(mm>Min) ? 0 : mm>=Max ? 1 : (float)(Math.Log((double)mm/Min)/LogSpan);

        internal static float Millimetres(double position) =>
            !(position>0) ? Min : position>=1 ? Max : (float)(Min*Math.Exp(position*LogSpan));

        // Pointer coordinates are relative to the left stop. Preserve the grab offset and
        // use a fixed anchor so repeated drag events never accumulate rounding errors.
        internal struct Grip
        {
            internal int Owner { get; private set; }
            internal float Value { get; private set; }
            float anchor,previous,start,span;
            bool precision;

            internal bool Press(int id,float mm,float x,float length,bool fine,bool enabled)
            {
                if(!enabled || id==0 || Owner!=0 || !(length>0) || float.IsNaN(x)) return false;
                Owner=id;
                span=length;
                anchor=previous=x;
                precision=fine;
                bool onGrip=mm>=Min && mm<=Max && Math.Abs(x-Position(mm)*span)<=Radius;
                start=Value=onGrip ? mm : Millimetres((double)x/span);
                return true;
            }

            internal bool Move(float x,bool fine)
            {
                if(Owner==0 || x==previous || float.IsNaN(x)) return false;
                if(precision!=fine)
                {
                    precision=fine;
                    start=Value;
                    anchor=previous;
                }
                previous=x;
                float next=x==anchor ? start : Millimetres(Math.Log((double)start/Min)/LogSpan+
                    ((double)x-anchor)/(precision ? 10d*span : span));
                if(next==Value) return false;
                Value=next;
                return true;
            }

            internal bool Holds(int hot,bool enabled,bool focused) =>
                Owner!=0 && Owner==hot && enabled && focused;
        }

#if !RECAM_TOOLBAR_TESTS
        static readonly float[] Stops={Position(24),Position(35),Position(50),Position(85),
                                      Position(100),Position(200),Position(500),Position(1000)};
        static Grip grip;
        static int pending;
        internal static bool Dragging => grip.Owner!=0;

        internal static void Release()
        {
            if(!Dragging) return;
            pending=grip.Owner;
            grip=default;
            if(Event.current!=null) ClearCapture();
        }

        static void ClearCapture()
        {
            if(GUIUtility.hotControl==pending) GUIUtility.hotControl=0;
            pending=0;
        }

        internal static float Draw(Rect area,float mm)
        {
            var e=Event.current;
            int id=GUIUtility.GetControlID(0x52434653,FocusType.Passive,area);
            if(pending!=0) ClearCapture();
            bool enabled=GUI.enabled && Application.isFocused;
            float span=area.width-2*(Radius+2);
            float x=e.mousePosition.x-area.x-Radius-2;
            float value=mm;
            if(grip.Owner==id && (!grip.Holds(GUIUtility.hotControl,GUI.enabled,Application.isFocused) ||
                e.rawType==EventType.Ignore || (e.type==EventType.KeyDown && e.keyCode==KeyCode.Escape)))
            {
                Release();
            }
            else if(e.type==EventType.MouseDown && e.button==0 && GUIUtility.hotControl==0 &&
                    area.Contains(e.mousePosition) && grip.Press(id,mm,x,span,e.shift,enabled))
            {
                GUIUtility.hotControl=id;
                GUIUtility.keyboardControl=0;
                value=grip.Value;
                e.Use();
            }
            else if(grip.Owner==id && e.button==0 &&
                    (e.type==EventType.MouseDrag || e.rawType==EventType.MouseUp))
            {
                if(e.type!=EventType.Used && grip.Move(x,e.shift)) value=grip.Value;
                if(e.rawType==EventType.MouseUp) Release();
                if(e.type!=EventType.Used) e.Use();
            }
            if(!mm.Equals(value)) GUI.changed=true;
            if(e.type==EventType.Repaint && span>0)
                Paint(area,span,value,enabled,grip.Owner==id,area.Contains(e.mousePosition));
            return value;
        }

        static void Box(float x,float y,float w,float h,Color color,float radius)
        {
            GUI.DrawTexture(new Rect(x,y,w,h),Texture2D.whiteTexture,ScaleMode.StretchToFill,true,0,
                            color*GUI.color,0,radius);
        }

        static void Paint(Rect area,float span,float mm,bool enabled,bool active,bool hover)
        {
            float left=area.x+Radius+2, y=Mathf.Round(area.center.y)-1;
            float fill=Position(mm)*span, x=left+fill;
            float a=enabled ? 1 : .42f;
            var cyan=new Color(.16f,.83f,.94f,a);
            var edge=new Color(.40f,.54f,.62f,a);
            var dark=new Color(.035f,.069f,.098f,a);
            Box(left-4,y-5,span+8,10,edge,5);
            Box(left-3,y-4,span+6,8,dark,4);
            Box(left-3,y-3,fill+3,6,cyan,3);
            for(int i=0;i<Stops.Length;i++)
            {
                float tick=Stops[i]*span;
                Box(Mathf.Round(left+tick)-1,y+7,2,5,tick<=fill ? cyan : edge,1);
            }
            Box(x-12,y-12,24,24,dark,12);
            Box(x-11,y-11,22,22,cyan,11);
            if(!active)
                Box(x-9,y-9,18,18,hover && enabled ? new Color(1,1,1,a) : new Color(.83f,.94f,.97f,a),9);
            Box(x-3,y-4,2,8,dark,1);
            Box(x+1,y-4,2,8,dark,1);
        }
#endif
    }
}
