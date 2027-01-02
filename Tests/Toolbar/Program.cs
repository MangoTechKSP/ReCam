using System;
using ReCam;

internal static class Program
{
    static int checks;
    static void Check(bool ok,string message)
    {
        checks++;
        if(!ok) throw new InvalidOperationException(message);
    }

    static void Main()
    {
        CheckVehicles();
        for(int i=0;i<=5;i++)
        {
            Check(ToolbarNavigation.Click(i,false,false,i,false,false)==ToolbarAction.Open,"open hidden page "+i);
            Check(ToolbarNavigation.Click(i,true,i==5,i,true,false)==ToolbarAction.Close,"repeat hides page "+i);
            Check(ToolbarNavigation.Click(i,true,false,(i+1)%5,false,false)==ToolbarAction.Open,"switch page "+i);
        }
        Check(ToolbarNavigation.Click(0,true,true,0,true,false)==ToolbarAction.Open,"gear does not hide the previous page");
        Check(ToolbarNavigation.Click(1,false,false,0,true,false)==ToolbarAction.ToggleQuickLens,"quick camera toggle");
        Check(ToolbarNavigation.Click(1,true,true,0,true,true)==ToolbarAction.Open,"more settings opens full camera");
        var guide=new ToolbarGuide();
        var bar=new ToolbarMotion();
        foreach(float dpi in new[]{1,1.25f,1.5f,1.7f})
        {
            guide.Reset();
            guide.Configure(1920,410,dpi,96);
            float x=guide.Center,y=guide.Y;
            Check(y==216,"Position remains independent of resolution");
            Check(!guide.Sample(x,400,true,.1f) && guide.Alpha==0,"Hidden away from top");
            guide.Reset();
            Check(!guide.Sample(x,21,true,.1f) && guide.Alpha==1,"Altimeter does not open toolbar");
            Check(!guide.Sample(x,70,true,.1f) && guide.Alpha==1,"Hover must only show the hint");
            Check(guide.Sample(x,y+guide.Depth,true,.01f),"Attached tip");
            Check(!guide.Sample(x+guide.HalfBase,y+guide.Depth,true,.01f),"Outside triangle");
            for(int i=-205;i<=205;i+=5) Check(guide.Sample(x+i,y,true,.016f),"Missing line hit");
            Check(!guide.Sample(x-207,y,true,.1f),"Outside line");
            Check(!guide.Sample(x-207,0,true,.01f),"Outside the line span");
            Check(!guide.Sample(x,350,false,.1f),"Drag");
            Check(!guide.Sample(x,0,true,.1f),"Releasing drag should not open the bar");
            Check(guide.Sample(x,y+16,true,.01f),"Downward sweep");
            Check(guide.Sample(x,0,true,.01f),"Upward sweep");
            Check(!guide.Sample(x,220,false,.2f) && guide.Alpha==0,"Hide and fade");
            guide.Reset();
            Check(!guide.Sample(x,0,true,.016f),"No stale pointer after UI hide");
            guide.Configure(1920,410,dpi,48,320);
            Check(!guide.Sample(x,341,true,.1f) && guide.Alpha==1,"Moving line clears old crossing");
            Check(guide.Sample(x,320,true,.1f),"Custom line stays reachable with shortest hint area");
            Check(guide.OnHandle(x,324) && !guide.OnHandle(x+50,320),"drag target at center only");
            guide.StartDrag(324);
            Check(guide.Dragging && guide.DragTo(324,900)==320,"no jump on grab");
            guide.Configure(1920,410,dpi,48,guide.DragTo(719,900));
            Check(guide.Y==715 && guide.DragTo(204,900)==200,"drag down and back above start");
            Check(guide.DragTo(-3,900)==32 && guide.DragTo(1900,900)==900,"drag bounds");
            guide.EndDrag();
            Check(!guide.Dragging && !guide.Sample(x,0,true,.1f),"no stale crossing after drag");
            guide.StartDrag(715); guide.Reset();
            Check(!guide.Dragging,"hide cancels handle drag");
        }

        bar.Tick(0,false,true,.36f);
        bar.Tick(2,false,true,.36f);
        Check(!bar.Visible,"Hovering an empty strip does not open it");
        bar.Tick(3,true,false,.36f);
        Check(bar.Visible && bar.Open && bar.Amount==0 && !bar.Interactive,"Instant trigger");
        bar.Tick(3.7f,false,true,.36f);
        Check(bar.Amount==1 && bar.Velocity==0 && bar.Interactive,"Fully open");
        bar.Tick(4,false,false,.36f);
        bar.Tick(4.37f,false,false,.36f);
        Check(bar.Open && bar.Amount==1,"Leave delay");
        bar.Tick(4.44f,false,false,.36f);
        Check(!bar.Open && !bar.Interactive && bar.Amount>0 && bar.Amount<1,"Reverse travel");
        float midpoint=bar.Amount,speed=bar.Velocity;
        bar.Tick(4.44f,false,true,.36f);
        Check(bar.Open && bar.Amount==midpoint && speed<0 && bar.Velocity==speed,"Continuous reversal");
        bar.Tick(4.441f,false,true,.36f);
        Check(bar.Amount<midpoint && bar.Velocity>speed,"Momentum survives retarget");
        bar.Tick(5.2f,false,true,.36f);
        Check(bar.Amount==1 && bar.Interactive,"Return");
        bar.Tick(5.3f,false,false,.36f);
        bar.Tick(6.5f,false,false,.36f);
        Check(!bar.Visible && !bar.Interactive && bar.Velocity==0,"Closed after long frame");
        bar.Tick(7,true,false,0);
        Check(bar.Amount==1 && bar.Interactive,"Immediate mode");
        bar.Tick(float.NaN,false,false,1);
        bar.Tick(0,false,false,1);
        Check(bar.Amount==1,"Clock reset and invalid time");
        bar.Tick(1,false,false,0);
        Check(bar.Amount==0 && !bar.Visible && !bar.Interactive,"Immediate close");
        bar.Tick(2,true,false,.36f);
        bar.Tick(2.06f,false,true,.36f);
        Check(bar.Velocity>0,"Spring running");
        bar.Reset();
        Check(!bar.Visible && !bar.Open && !bar.Interactive && bar.Amount==0 && bar.Velocity==0,"Hide");
        Dynamics();
        FrameRateCheck();
        FocalControl();
        AllocationCheck();
        Console.WriteLine("PASS: "+checks+" toolbar checks");
    }

    static void FocalControl()
    {
        Check(FocalSlider.Position(8)==0 && FocalSlider.Position(2000)==1,"Focal stops");
        Check(FocalSlider.Position(-1)==0 && FocalSlider.Position(float.PositiveInfinity)==1,"Focal bounds");
        Check(FocalSlider.Position(float.NaN)==0 && FocalSlider.Millimetres(double.NaN)==8,"Invalid focal input");
        Check(FocalSlider.Millimetres(-2)==8 && FocalSlider.Millimetres(3)==2000,"Clamp beyond rail");
        Check(Math.Abs(FocalSlider.Millimetres(.5)-Math.Sqrt(8*2000))<.0001,"Logarithmic midpoint");
        float prior=0;
        for(int mm=8;mm<=2000;mm++)
        {
            float t=FocalSlider.Position(mm);
            Check(t>=0 && t<=1 && (mm==8 || t>prior),"Monotonic focal scale");
            Check(Math.Abs(FocalSlider.Millimetres(t)-mm)<.001f,"Focal round trip");
            prior=t;
        }
        foreach(float span in new[]{226f,356f,556f})
        {
            var grip=new FocalSlider.Grip();
            Check(!grip.Press(1,50,0,span,false,false) && grip.Owner==0,"Disabled slider");
            Check(!grip.Press(1,50,0,0,false,true) && grip.Owner==0,"Empty track");
            Check(!grip.Move(50,false),"No movement without a press");
            float press=FocalSlider.Position(50)*span+8;
            Check(grip.Press(1,50,press,span,false,true) && grip.Value==50,"Preserve thumb offset");
            Check(!grip.Press(2,200,0,span,false,true) && grip.Owner==1,"Single owner");
            Check(grip.Holds(1,true,true) && !grip.Holds(2,true,true),"Capture transfer");
            Check(!grip.Holds(1,false,true) && !grip.Holds(1,true,false),"Cancel on disable or focus loss");
            Check(!grip.Move(press,false) && grip.Value==50,"No jump on release");
            Check(grip.Move(press+10,false) && grip.Value>50,"Drag right");
            float normal=grip.Value;
            Check(grip.Move(press,false) && grip.Value==50,"Exact return to anchor");
            Check(grip.Move(press+10,true) && grip.Value>50 && grip.Value<normal,"Fine adjustment");
            float fine=grip.Value;
            Check(!grip.Move(press+10,false) && grip.Value==fine,"No jump at modifier change");
            Check(grip.Move(press+11,false) && grip.Value>fine && grip.Value<normal,"Resume normal speed");
            Check(grip.Move(-2*span,false) && grip.Value==8,"Drag past minimum");
            Check(!grip.Move(-3*span,false) && grip.Value==8,"No redundant edit at minimum");
            Check(grip.Move(3*span,false) && grip.Value==2000,"Drag past maximum");
            grip=default;
            Check(!grip.Move(0,false) && !grip.Holds(1,true,true),"Release clears capture");
            Check(grip.Press(2,8,span*.5f,span,false,true) && grip.Value==FocalSlider.Millimetres(.5),"Click rail");
            grip=default;
            Check(grip.Press(4,.5f,span*.5f,span,false,true,true) && grip.Value==.5f,"Unit thumb");
            Check(grip.Move(span*.75f,false) && Math.Abs(grip.Value-.75f)<1e-5,"Unit drag");
            Check(grip.Move(span,true) && Math.Abs(grip.Value-.775f)<1e-5,"Unit fine adjustment");
            Check(grip.Move(-span,false) && grip.Value==0,"Unit minimum");
            Check(grip.Move(2*span,false) && grip.Value==1,"Unit maximum");
            grip=default;
            Check(grip.Press(6,0,span*.8f,span,true,true,true) && Math.Abs(grip.Value-.8f)<1e-5,"Unit click");
        }
    }

    static void Dynamics()
    {
        foreach(float bounce in new[]{0f,.32f,1f})
        {
            var bar=new ToolbarMotion();
            float peak=0,peakTime=0,settled=0,low=1;
            bool clickable=false;
            bar.Tick(0,true,false,.36f,bounce);
            for(int n=1;n<=1000;n++)
            {
                float now=n*.001f,prior=bar.Amount;
                bar.Tick(now,false,true,.36f,bounce);
                if(bar.Amount>peak) { peak=bar.Amount; peakTime=now; }
                if(peak>1 && bar.Amount<low) low=bar.Amount;
                if(bar.Amount==1 && bar.Velocity==0 && settled==0) settled=now;
                if(bounce==0) Check(bar.Amount>=prior && bar.Amount<=1,"No bounce when disabled");
                Check(!clickable || bar.Interactive,"Rebound cannot flicker input");
                clickable=bar.Interactive;
            }
            Check(clickable && settled>0 && settled<.95f,"Settled spring");
            if(bounce==.32f)
            {
                Check(peakTime>=.18f && peakTime<=.24f && peak>=1.08f && peak<=1.11f,"Default peak");
                Check(low<.999f && settled>=.5f && settled<=.65f,"Rebound then settle");
                Console.WriteLine("Default peak {0:F5} at {1:F3}s; settled {2:F3}s",peak,peakTime,settled);
            }
            if(bounce==1) Check(peak>1.169f && peak<=1.1701f,"Max bounce");
            bar.Tick(1,false,false,.36f,bounce);
            for(int n=1;n<=180;n++)
            {
                float previous=bar.Amount;
                bar.Tick(1+n*.005f,false,false,.36f,bounce);
                Check(bar.Amount>=0 && bar.Amount<=previous,"Close without a second appearance");
            }
            Check(!bar.Visible && !bar.Interactive && bar.Amount==0 && bar.Velocity==0,"Idle after close");
        }
    }

    static void FrameRateCheck()
    {
        foreach(float duration in new[]{.12f,.36f,.85f})
        foreach(float bounce in new[]{0f,.32f,1f})
        {
            var steps=new ToolbarMotion();
            var jump=new ToolbarMotion();
            steps.Tick(0,true,false,duration,bounce);
            jump.Tick(0,true,false,duration,bounce);
            for(int n=1;n<=9;n++)
            {
                for(int step=1;step<=20;step++)
                    steps.Tick(duration*(20*(n-1)+step)/200f,false,true,duration,bounce);
                jump.Tick(duration*20*n/200f,false,true,duration,bounce);
                Check(Math.Abs(steps.Amount-jump.Amount)<.00001f,"Frame independent travel");
                Check(Math.Abs(steps.Velocity-jump.Velocity)<.0001f,"Frame independent velocity");
            }
        }
    }

    static void AllocationCheck()
    {
        var method=typeof(GC).GetMethod("GetAllocatedBytesForCurrentThread",Type.EmptyTypes);
        if(method==null) return;
        var allocated=(Func<long>)Delegate.CreateDelegate(typeof(Func<long>),method);
        var bar=new ToolbarMotion();
        var guide=new ToolbarGuide();
        Step(bar,guide,1000);
        long before=allocated();
        Step(bar,guide,100000);
        long bytes=allocated()-before;
        Console.WriteLine("100000 pointer and motion ticks allocated "+bytes+" bytes");
        Check(bytes==0,"Per-frame allocations");
    }
    static void CheckVehicles()
    {
        int errors=0;
        Action<Exception> report=error=>errors++;
        Check(ToolbarVehicles.Discover(typeof(string).Assembly,report)==null && errors==0,"optional bridge absent");
        var bridge=ToolbarVehicles.Discover(typeof(ReVehiclesBridge).Assembly,report);
        Check(bridge!=null && !bridge.Read(out _,report),"inactive aircraft");
        ReVehiclesBridge.Available=true;
        Check(bridge.Read(out bool cabin,report) && !cabin,"aircraft available");
        Check(bridge.SetCabin(true,report) && ReVehiclesBridge.CabinActive && RVJet.ActiveAircraft.Seat==0,
            "ReVehicles 0.0.1 captain seat");
        Check(bridge.SetCabin(false,report) && !ReVehiclesBridge.CabinActive && RVJet.ActiveAircraft.Released,
            "release walkthrough controls");
        ReVehiclesBridge.CabinActive=true;
        Check(bridge.Read(out cabin,report) && cabin,"walkthrough active");
        bridge.Invoke(ToolbarApi.AircraftId,report);
        bridge.Invoke(ToolbarApi.TutorialId,report);
        bridge.Invoke(ToolbarApi.PauseId,report);
        bridge.Invoke(ToolbarApi.PhotoId,report);
        Check(ReVehiclesBridge.Panel==1 && ReVehiclesBridge.Tutorial==1,"photo action is independent of aircraft controls");
        ReVehiclesBridge.Available=false;
        bridge.Invoke(ToolbarApi.AircraftId,report);
        Check(ReVehiclesBridge.Panel==1 && ReVehiclesBridge.Tutorial==1 && errors==0,"exactly one valid callback");
        Check(!bridge.Read(out cabin,report) && !cabin,"ignore stale cabin");
        var first=ToolbarApi.AttachVehicles(()=>true,()=>false,()=>{},()=>{});
        var last=ToolbarApi.AttachVehicles(()=>true,()=>true,()=>{throw new InvalidOperationException();},()=>{});
        first();
        Check(ToolbarApi.Vehicles.Read(out cabin,report) && cabin,"old detach cannot remove new owner");
        ToolbarApi.Vehicles.Invoke(ToolbarApi.AircraftId,report);
        ToolbarApi.Vehicles.Invoke(ToolbarApi.AircraftId,report);
        Check(!ToolbarApi.Vehicles.Read(out cabin,report) && !cabin && errors==1,"isolate failing command");
        last(); last();
        Check(ToolbarApi.Vehicles==null,"idempotent detach");
        var broken=new ToolbarVehicles(()=>throw new InvalidOperationException(),()=>true,()=>{},()=>{});
        Check(!broken.Read(out cabin,report) && !broken.Read(out cabin,report) && errors==2,"isolate failing getter");
        ToolbarApi.VehicleInputGuard=()=>true;
        Check(ToolbarApi.BlocksVehicleInput,"input capture");
        ToolbarApi.VehicleInputGuard=null;
        Check(!ToolbarApi.BlocksVehicleInput,"release input");
    }

    static void Step(ToolbarMotion bar,ToolbarGuide guide,int frames)
    {
        for(int i=0;i<frames;i++)
        {
            guide.Configure(1920,410,1,96);
            float y=i%120<4?216:i%120<55?250:330;
            bar.Tick(i/60f,guide.Sample(940,y,true,1/60f),y<280,.36f);
            if(bar.Amount<0 || bar.Amount>1.11f) throw new InvalidOperationException("Amount");
        }
    }
}

// Same public surface as the optional plugin, in a separate test executable.
public static class ReVehiclesBridge
{
    public static bool Available { get; set; }
    public static bool CabinActive { get; set; }
    public static int Panel,Tutorial;
    public static void TogglePanel() => Panel++;
    public static void OpenTutorial() => Tutorial++;
}

internal sealed class RVJet
{
    internal static RVJet ActiveAircraft { get; }=new RVJet();
    internal object ModelRoot { get; }=new object();
    readonly CabinView walk=new CabinView();
    internal int Seat=>walk.Seat;
    internal bool Released=>walk.Released;
    sealed class CabinView
    {
        internal int Seat=-1;
        internal bool Released;
        internal void Show(object model,int seat)
        {
            if(model==null) throw new ArgumentNullException();
            Seat=seat;
            ReVehiclesBridge.CabinActive=true;
        }
        internal void Close(bool release)
        {
            Released=release;
            ReVehiclesBridge.CabinActive=false;
        }
    }
}
