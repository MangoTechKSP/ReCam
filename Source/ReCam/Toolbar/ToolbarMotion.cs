using System;

namespace ReCam
{
    internal enum ToolbarAction { Open, Close, ToggleQuickLens }

    internal static class ToolbarNavigation
    {
        internal const int Options=5;
        internal static ToolbarAction Click(int item,bool visible,bool settings,int page,bool quickAllowed,bool more)
        {
            if(more) return ToolbarAction.Open;
            if(visible && item==(settings?Options:page)) return ToolbarAction.Close;
            return item==1 && quickAllowed ? ToolbarAction.ToggleQuickLens : ToolbarAction.Open;
        }
    }

    // The guide remains passive until the pointer touches the line or its filled tip.
    public sealed class ToolbarGuide
    {
        float previousX,previousY;
        bool tracking;
        int screenWidth;
        public int Width {get; private set;}
        public float Center => screenWidth*.5f;
        public int Y {get; private set;}
        public int Stroke {get; private set;}
        public int Depth {get; private set;}
        public int HalfBase {get; private set;}
        public float Alpha {get; private set;}
        public bool Dragging {get; private set;}
        float grabY;
        float band;

        public void Configure(int screen,int width,float dpi,float height,int lineY=216)
        {
            if(screenWidth!=screen || Width!=width || Y!=lineY) tracking=false;
            screenWidth=screen;
            Width=width;
            Y=lineY;
            Stroke=(int)Math.Round(dpi);
            HalfBase=(int)Math.Round(9*dpi);
            Depth=(int)Math.Round(7*dpi);
            band=height*dpi;
        }

        // Distance below the bottom edge of the stroke. Both drawing and hit
        // testing use the same triangle, including its base along the line.
        public float Tip(float offset) => Depth*Math.Max(0,1-Math.Abs(offset)/HalfBase);

        public bool OnHandle(float x,float y) =>
            Math.Abs(x-Center)<=HalfBase+6 && Math.Abs(y-Y)<=Depth+4;

        public void StartDrag(float y)
        {
            grabY=y-Y;
            Dragging=true;
            tracking=false;
        }

        public int DragTo(float y,int limit) =>
            Math.Min(limit,Math.Max(32,(int)Math.Round(y-grabY)));

        public void EndDrag() { Dragging=tracking=false; }

        public bool Sample(float x,float y,bool allowed,float dt)
        {
            bool valid=allowed && x>=0 && x<screenWidth && y>=0;
            // Keep the top edge discovery gesture. The approach to the relocated
            // handle also shows the line, without claiming clicks over the altimeter.
            float relative=x-Center;
            bool near=valid && (y<=band || (Math.Abs(relative)<=Width*.5f+band*.5f &&
                y<=Y+band*.5f));
            Alpha=Math.Min(1,Math.Max(0,Alpha+(near?14:-9)*Math.Max(0,dt)));
            bool touch=false;
            if(near)
            {
                float pad=Stroke+2;
                touch=Math.Abs(relative)<=Width*.5f && y>=Y-pad && y<=Y+pad+Tip(relative);
                // A fast mouse can cross a two-pixel stroke between frames.
                if(!touch && tracking && (previousY-Y)*(y-Y)<=0 && y!=previousY)
                {
                    float hit=previousX+(x-previousX)*(Y-previousY)/(y-previousY);
                    touch=Math.Abs(hit-Center)<=Width*.5f;
                }
            }
            previousX=x; previousY=y; tracking=valid;
            return touch;
        }

        public void Reset() { EndDrag(); Alpha=0; }
    }

    // Every tile rides the same spring. Retargeting changes only the equilibrium,
    // so neither the position nor the velocity jumps when the mouse returns.
    public sealed class ToolbarMotion
    {
        const float LeaveDelay=.38f;
        bool initialized,leaving;
        float previous,leaveStart;
        double position,velocity;
        public bool Visible => Open || position>0;
        public bool Open {get; private set;}
        public bool Interactive {get; private set;}
        public float Amount => (float)position;
        public float Velocity => (float)velocity;

        public void Reset()
        {
            Open=Interactive=initialized=leaving=false;
            position=velocity=0;
            previous=leaveStart=0;
        }

        public void Tick(float now,bool trigger,bool overBar,float duration,float bounce=.32f)
        {
            if(float.IsNaN(now) || float.IsInfinity(now)) return;
            if(float.IsNaN(duration) || float.IsInfinity(duration)) duration=.36f;
            if(float.IsNaN(bounce) || float.IsInfinity(bounce)) bounce=.32f;
            if(!initialized || now<previous)
            {
                initialized=true;
                leaving=false;
                previous=now;
            }
            float from=previous;
            previous=now;
            if(Open && leaving && now>=leaveStart+LeaveDelay)
            {
                float deadline=leaveStart+LeaveDelay;
                Advance(deadline-from,duration,bounce);
                Open=Interactive=leaving=false;
                from=deadline;
            }
            if(Visible) Advance(now-from,duration,bounce);
            if(trigger || (Visible && overBar))
            {
                Open=true;
                leaving=false;
                if(duration<=0) { position=1; velocity=0; }
            }
            else if(Open && !leaving)
            {
                leaveStart=now;
                leaving=true;
            }
            // Latch once per opening. A small rebound cannot revoke a click.
            if(Open && position>=.94) Interactive=true;
        }

        void Advance(double elapsed,double duration,double bounce)
        {
            double target=Open?1:0;
            if(position==target && velocity==0) return;
            if(duration<=0 || elapsed>=6*duration) { position=target; velocity=0; return; }
            if(elapsed<=0) return;

            // Solve x''+2a*x'+w²*(x-target)=0 analytically for this frame.
            // Closing is critically damped to keep the strip behind the guide.
            double w=(Open?7:10)/duration;
            double a=w,cos=1,sinc=elapsed;
            if(Open && bounce>0)
            {
                // For a unit step, first overshoot = exp(-pi*a/wd).
                double decay=-Math.Log(.17*Math.Sqrt(Math.Min(1,bounce)));
                double scale=w/Math.Sqrt(decay*decay+Math.PI*Math.PI);
                a=scale*decay;
                double wd=scale*Math.PI;
                cos=Math.Cos(wd*elapsed);
                sinc=Math.Sin(wd*elapsed)/wd;
            }
            double offset=position-target;
            double envelope=Math.Exp(-a*elapsed);
            position=target+envelope*(offset*cos+(velocity+a*offset)*sinc);
            velocity=envelope*(velocity*cos-(w*w*offset+a*velocity)*sinc);
            // Stop below a tenth of a pixel at the nominal travel distance.
            if(position<0 || (Math.Abs(position-target)<.0012 && Math.Abs(velocity)*duration<.004))
            {
                position=position<0?0:target;
                velocity=0;
            }
        }
    }
}
