using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace ReCam
{
    // Orbit around local north, orbit relative to the ship, fixed fly-by, free drone, nose view.
    internal enum Rig { Orbit, Ship, FlyBy, Drone, Pov }
    internal struct Framing : IEquatable<Framing>
    {
        internal Rig Mode;
        internal bool Cut;
        internal float Yaw, Pitch, Range, Mm, Roll, Pan, Tilt, East, Height, North;
        internal float Focus,Trim;
        internal bool Dof;
        internal double Time;
        public bool Equals(Framing b) => Mode==b.Mode && Cut==b.Cut && Yaw==b.Yaw && Pitch==b.Pitch &&
            Range==b.Range && Mm==b.Mm && Roll==b.Roll && Pan==b.Pan && Tilt==b.Tilt &&
            East==b.East && Height==b.Height && North==b.North && Dof==b.Dof && Focus==b.Focus && Trim==b.Trim;
        internal static Framing Default => new Framing { Yaw=125,Pitch=12,Range=120,Mm=50 };
        internal static Framing Blend(Framing a, Framing b, double t)
        {
            if (t>=b.Time) return b;
            if (a.Mode!=b.Mode || b.Cut || t<=a.Time) return a;
            double f=(t-a.Time)/(b.Time-a.Time);
            f=f*f*(3-2*f);
            float Mix(float x,float y) => (float)(x+(y-x)*f);
            float Scale(float x,float y) => (float)(x*Math.Pow(y/x,f));
            a.Yaw=Mix(a.Yaw,b.Yaw); a.Pitch=Mix(a.Pitch,b.Pitch); a.Roll=Mix(a.Roll,b.Roll);
            // Pull focus in dioptres. Two autofocus keys keep following the subject.
            if(a.Focus>0 || b.Focus>0)
                a.Focus=1/Mix(1/(a.Focus>0?a.Focus:a.Range),1/(b.Focus>0?b.Focus:b.Range));
            a.Trim=Mix(a.Trim,b.Trim);
            a.Range=Scale(a.Range,b.Range); a.Mm=Scale(a.Mm,b.Mm);
            a.Pan=Mix(a.Pan,b.Pan); a.Tilt=Mix(a.Tilt,b.Tilt);
            a.East=Mix(a.East,b.East); a.Height=Mix(a.Height,b.Height); a.North=Mix(a.North,b.North);
            return a;
        }

        // Free camera samples carry a velocity across key boundaries. Limit the
        // tangent to avoid overshooting a reversal, a parked camera or lens limits.
        static double Slope(double left,double right,double dt0,double dt1)
        {
            if(left*right<=0) return 0;
            double w0=2*dt1+dt0,w1=dt1+2*dt0;
            return (w0+w1)/(w0/left+w1/right);
        }
        internal static Framing Motion(Framing p,Framing a,Framing b,Framing n,double time)
        {
            if(time>=b.Time) return b;
            if(time<=a.Time || b.Cut || b.Mode!=a.Mode) return a;
            double left=a.Cut || p.Mode!=a.Mode ? 0 : a.Time-p.Time;
            double right=n.Cut || n.Mode!=b.Mode ? 0 : n.Time-b.Time;
            double span=b.Time-a.Time,t=(time-a.Time)/span,v=1-t;
            float Curve(double prior,double from,double to,double next)
            {
                if(from==to) return (float)from;
                double slope=(to-from)/span;
                double enter=left>0 ? Slope((from-prior)/left,slope,left,span) : slope;
                double exit=right>0 ? Slope(slope,(next-to)/right,span,right) : slope;
                return (float)(from+t*((to-from)*t*(3-2*t)+span*v*(v*enter-t*exit)));
            }
            double Dioptres(Framing key) => 1d/(key.Focus>0 ? key.Focus : key.Range);
            if(a.Focus!=b.Focus)
                a.Focus=Math.Min(100000f,1f/Curve(Dioptres(p),Dioptres(a),Dioptres(b),Dioptres(n)));
            a.Trim=Curve(p.Trim,a.Trim,b.Trim,n.Trim);
            a.Yaw=Curve(p.Yaw,a.Yaw,b.Yaw,n.Yaw);
            a.Pitch=Curve(p.Pitch,a.Pitch,b.Pitch,n.Pitch);
            a.Roll=Curve(p.Roll,a.Roll,b.Roll,n.Roll);
            a.Pan=Curve(p.Pan,a.Pan,b.Pan,n.Pan);
            a.Tilt=Curve(p.Tilt,a.Tilt,b.Tilt,n.Tilt);
            a.East=Curve(p.East,a.East,b.East,n.East);
            a.Height=Curve(p.Height,a.Height,b.Height,n.Height);
            a.North=Curve(p.North,a.North,b.North,n.North);
            a.Range=Curve(p.Range,a.Range,b.Range,n.Range);
            a.Mm=Curve(p.Mm,a.Mm,b.Mm,n.Mm);
            return a;
        }
        internal string Serialize() => FormattableString.Invariant(
            $"{Time:R},{(int)Mode},{(Cut?1:0)},{Yaw:R},{Pitch:R},{Range:R},{Mm:R},{Roll:R},{Pan:R},{Tilt:R},{East:R},{Height:R},{North:R},{(Dof?1:0)},{Focus:R},{Trim:R}");
        internal static Framing Read(string line,double length)
        {
            var c=line.Split(',');
            if(c.Length!=13 && c.Length!=16) throw new InvalidDataException("Invalid ReCam camera key.");
            double Read(int i,double min,double max)
            {
                double v=double.Parse(c[i],NumberStyles.Float,CultureInfo.InvariantCulture);
                if(!(v>=min && v<=max)) throw new InvalidDataException("Camera key out of range.");
                return v;
            }
            return new Framing { Time=Read(0,0,length), Mode=(Rig)(int)Read(1,0,4), Cut=Read(2,0,1)>0,
                Yaw=(float)Read(3,-3600,3600),Pitch=(float)Read(4,-89,89),Range=(float)Read(5,.1,60000),
                Mm=(float)Read(6,8,2000),Roll=(float)Read(7,-180,180),Pan=(float)Read(8,-180,180),
                Tilt=(float)Read(9,-89,89),East=(float)Read(10,-60000,60000),Height=(float)Read(11,-60000,60000),
                North=(float)Read(12,-60000,60000),Dof=c.Length==16 && Read(13,0,1)>0,
                Focus=c.Length==16?(float)Read(14,0,100000):0,Trim=c.Length==16?(float)Read(15,-300,300):0 };
        }
    }

    // While the KSP simulation is paused the preview remains valid until its inputs change.
    // Actual exports always issue a draw, even for a camera that hasn't moved.
    internal struct PreviewStamp
    {
        internal Framing Pose;
        internal double Time, Anchor;
        internal int Width, Height, Revision, Lens;
        internal bool Ship, Route, Hud, Hdr, Filter,Camera;
        internal float MirrorAt, FlyRange, SensorWidth;
        internal bool Matches(PreviewStamp b) => Time==b.Time && Width==b.Width && Height==b.Height &&
            Anchor==b.Anchor && Ship==b.Ship && Route==b.Route && Hud==b.Hud && Hdr==b.Hdr &&
            Camera==b.Camera && Filter==b.Filter && Revision==b.Revision && Lens==b.Lens && MirrorAt==b.MirrorAt &&
            FlyRange==b.FlyRange && SensorWidth==b.SensorWidth && Pose.Equals(b.Pose);
    }

    internal sealed class EditTrack
    {
        internal const int MaxKeys=2048;
        readonly List<Framing> keys=new List<Framing>();
        internal int Count => keys.Count;
        internal Framing this[int i] => keys[i];
        internal double Start, End;
        internal float Speed=1;
        internal Framing Manual=Framing.Default;
        internal bool Follow;
        internal bool Continuous;
        internal EditTrack(double length) { End=length; }

        // Match FramePlan's decimal conversion so a speed such as 0.1x does not
        // add an extra output frame when the requested duration is exact.
        internal double OutputSeconds(double sourceSeconds) => sourceSeconds/(double)(decimal)Speed;
        internal double OutputDuration => OutputSeconds(End-Start);
        internal void SetOutputDuration(float seconds,double length)
        {
            if(!(seconds>0) || float.IsInfinity(seconds) || !(length>Start)) return;
            double end=seconds>=(float)OutputSeconds(length-Start)
                ? length : Math.Min(length,Start+(double)((decimal)seconds*(decimal)Speed));
            if(end>Start) End=end;
        }

        internal int Index(double seconds)
        {
            int lo=0,hi=keys.Count;
            double lower=seconds-(Continuous ? 1e-9 : .0001);
            while(lo<hi)
            {
                int m=(lo+hi)/2;
                if(keys[m].Time<lower) lo=m+1;
                else hi=m;
            }
            return lo;
        }
        internal bool At(double time,int i) => i<Count && Math.Abs(keys[i].Time-time)<(Continuous ? 1.1e-9 : .00011);
        internal void Put(double time,Framing pose)
        {
            int i=Index(time);
            pose.Time=time;
            if(At(time,i)) keys[i]=pose;
            else if(Count<MaxKeys) keys.Insert(i,pose);
            else throw new InvalidOperationException("2048 keys");
        }
        internal void Delete(int index) { keys.RemoveAt(index); if(Count==0) Follow=Continuous=false; }
        internal Framing Sample(double time)
        {
            if(!Follow || Count==0) return Manual;
            int i=Index(time);
            if(i==0 || At(time,i)) return keys[i];
            if(i==Count) return keys[i-1];
            if(Continuous) return Framing.Motion(keys[Math.Max(0,i-2)],keys[i-1],keys[i],keys[Math.Min(i+1,Count-1)],time);
            return Framing.Blend(keys[i-1],keys[i],time);
        }
        internal void Import(string text)
        {
            string issue=ShotPath.Parse(text,out var path);
            if(issue!=null) throw new InvalidDataException(issue);
            keys.Clear();
            Continuous=false;
            for(int i=0;i<path.Count;i++)
            {
                var k=path[i];
                Put(Start+(End-Start)*k.Time/path.Duration,new Framing { Yaw=(float)k.Yaw,Pitch=(float)k.Pitch,
                    Range=(float)k.Distance,Mm=(float)k.Focal });
            }
            Follow=true;
        }

        internal void Save(string path)
        {
            string temp=path+".tmp";
            using(var w=new StreamWriter(temp,false,new UTF8Encoding(false)))
            {
                if(Continuous) w.WriteLine(FormattableString.Invariant($"ReCam3,{Start:R},{End:R},{(Follow?1:0)},{Speed:R}"));
                else w.WriteLine(Speed==1 ? FormattableString.Invariant($"ReCam1,{Start:R},{End:R},{(Follow?1:0)}") :
                    FormattableString.Invariant($"ReCam2,{Start:R},{End:R},{(Follow?1:0)},{Speed:R}"));
                w.WriteLine(Manual.Serialize());
                foreach(var key in keys) w.WriteLine(key.Serialize());
            }
            if(File.Exists(path)) File.Replace(temp,path,null);
            else File.Move(temp,path);
        }
        internal static EditTrack Load(string path,double length)
        {
            if(new FileInfo(path).Length>1024*1024) throw new InvalidDataException("Camera file too large.");
            using(var r=new StreamReader(path))
            {
                var fields=(r.ReadLine()??"").Split(',');
                bool timed=fields.Length==5 && (fields[0]=="ReCam2" || fields[0]=="ReCam3");
                if(!timed && (fields.Length!=4 || fields[0]!="ReCam1")) throw new InvalidDataException("Unknown camera format");
                var edit=new EditTrack(length) { Start=double.Parse(fields[1],CultureInfo.InvariantCulture),
                    End=double.Parse(fields[2],CultureInfo.InvariantCulture), Follow=fields[3]=="1", Continuous=fields[0]=="ReCam3" };
                if(!(edit.Start>=0 && edit.Start<edit.End && edit.End<=length)) throw new InvalidDataException("Invalid IN/OUT");
                if(timed)
                {
                    edit.Speed=float.Parse(fields[4],CultureInfo.InvariantCulture);
                    if(!(edit.Speed>=.05f && edit.Speed<=5)) throw new InvalidDataException("Invalid speed");
                }
                edit.Manual=Framing.Read(r.ReadLine()??"",length);
                string line;
                while((line=r.ReadLine())!=null)
                {
                    var k=Framing.Read(line,length);
                    edit.Put(k.Time,k);
                }
                return edit;
            }
        }
    }

    // Capture in source time. Slowing down playback must not stretch the keys
    // twice, and cancelling a take must leave the original edit untouched.
    internal sealed class FreeTake
    {
        const int Limit=EditTrack.MaxKeys;
        const double Epsilon=1e-8;
        readonly double start,limit;
        readonly Framing[] keys=new Framing[Limit];
        double[] costs;
        int[] order;
        bool[] removed;
        internal int Count { get; private set; }
        internal EditTrack Previous { get; }
        internal EditTrack Edit { get; }

        internal FreeTake(EditTrack previous,double start)
        {
            Previous=previous ?? throw new ArgumentNullException(nameof(previous));
            limit=previous.End;
            this.start=start;
            Edit=new EditTrack(limit) { Start=start,Speed=previous.Speed,Manual=previous.Sample(start) };
            Sample(start);
        }

        internal void Sample(double sourceTime)
        {
            if(!(start>=0 && start<limit && sourceTime>=start) || double.IsInfinity(sourceTime)) return;
            double t=Math.Min(sourceTime,limit);
            var pose=Edit.Manual;
            pose.Time=t;
            pose.Cut=false; // Never propagate the previous track's cut to every sample.
            if(Count>0)
            {
                double delta=t-keys[Count-1].Time;
                if(delta < -Epsilon) return;
                if(delta<=Epsilon)
                {
                    pose.Time=keys[Count-1].Time;
                    keys[Count-1]=pose;
                    return;
                }
            }
            // Keep the beginning of a hold and its last two timestamps. Editing
            // the paused final sample then leaves the preceding hold intact.
            if(Count>=3 && keys[Count-1].Equals(pose) && keys[Count-2].Equals(pose) && keys[Count-3].Equals(pose))
            {
                keys[Count-2]=keys[Count-1];
                keys[Count-1]=pose;
                return;
            }
            if(Count==Limit) Reduce();
            keys[Count++]=pose;
        }

        // Estimate the error of skipping one key, weighted by the time it
        // affects. View changes, hold boundaries and focus switches take priority.
        static double Cost(Framing prior,Framing a,Framing b,Framing c,Framing next)
        {
            double dt=c.Time-a.Time;
            if(a.Mode!=b.Mode || b.Mode!=c.Mode || a.Dof!=b.Dof || b.Dof!=c.Dof ||
               (a.Focus>0)!=(b.Focus>0) || (b.Focus>0)!=(c.Focus>0)) return 1e15+dt;
            if(a.Equals(b)!=b.Equals(c)) return 1e12+dt;
            var estimate=Framing.Motion(prior,a,c,next,b.Time);
            double angle=Math.Abs(b.Yaw-estimate.Yaw)+Math.Abs(b.Pitch-estimate.Pitch)+
                Math.Abs(b.Roll-estimate.Roll)+Math.Abs(b.Pan-estimate.Pan)+Math.Abs(b.Tilt-estimate.Tilt);
            double move=Math.Abs(b.East-estimate.East)+Math.Abs(b.Height-estimate.Height)+
                Math.Abs(b.North-estimate.North)+Math.Abs(b.Range-estimate.Range);
            double lens=Math.Abs(b.Mm-estimate.Mm)/Math.Max(8,b.Mm)+Math.Abs(b.Focus-estimate.Focus)/Math.Max(1,b.Focus);
            return dt*(.0001+angle+57*(move/Math.Max(.1,b.Range)+lens)+.01*Math.Abs(b.Trim-estimate.Trim));
        }

        // Remove only non-adjacent samples in each batch. This bounds both
        // memory and sort frequency without progressively starving the first
        // seconds of a long take or shifting the time of either endpoint.
        void Reduce()
        {
            if(costs==null)
            {
                costs=new double[Limit-3];
                order=new int[costs.Length];
                removed=new bool[Limit];
            }
            else Array.Clear(removed,0,Limit);
            for(int i=0;i<order.Length;i++)
            {
                order[i]=i+1;
                costs[i]=Cost(keys[Math.Max(0,i-1)],keys[i],keys[i+1],keys[i+2],keys[i+3]);
            }
            Array.Sort(costs,order);
            int left=Limit/4;
            foreach(int i in order)
            {
                if(removed[i-1] || removed[i+1]) continue;
                removed[i]=true;
                if(--left==0) break;
            }
            int written=0;
            for(int i=0;i<Count;i++) if(!removed[i]) keys[written++]=keys[i];
            Count=written;
        }

        internal EditTrack Finish(double end)
        {
            if(Count==0 || !(end>start+Epsilon) || double.IsInfinity(end) ||
                end<keys[Count-1].Time-Epsilon || !(Edit.Speed>=.05f && Edit.Speed<=5)) return null;
            Sample(end);
            if(Count<2) return null;
            var last=keys[Count-1];
            var result=new EditTrack(last.Time) { Start=start,Speed=Edit.Speed,Manual=last,Follow=true,Continuous=true };
            for(int i=0;i<Count;i++)
            {
                if(i>0 && i+1<Count && keys[i-1].Equals(keys[i]) && keys[i].Equals(keys[i+1])) continue;
                result.Put(keys[i].Time,keys[i]);
            }
            return result;
        }
    }

    internal readonly struct FramePlan
    {
        internal readonly double Start,Step;
        internal readonly int Rate,Count;
        internal FramePlan(double start,double end,int rate,float speed=1)
        {
            if(rate<1 || rate>240 || !(end>start && start>=0) || !(speed>=.05f && speed<=5))
                throw new ArgumentOutOfRangeException();
            Start=start; Rate=rate;
            // Separate flight time from output time. Round-trip UI decimals such
            // as 0.7 before counting frames to avoid an extra endpoint sample.
            Step=(double)(decimal)speed/rate;
            Count=Math.Max(1,checked((int)Math.Ceiling((end-start)/Step-1e-7)));
        }
        internal double At(int i) => i>=0 && i<Count ? Start+i*Step : throw new ArgumentOutOfRangeException();
    }

    internal struct PlaybackClock
    {
        double elapsed,origin;
        int index;
        double previousStep;
        internal void Reset() { this=default; }

        // At most one new pose per display update. Under load playback slows
        // down instead of losing frames. Never accumulate catch-up work.
        internal double Next(double current,double delta,FramePlan plan)
        {
            if(previousStep!=plan.Step || current!=origin+index*plan.Step)
            {
                origin=current; previousStep=plan.Step;
                elapsed=0; index=0;
            }
            elapsed+=Math.Min(1,Math.Max(0,delta)*plan.Rate);
            if(elapsed+1e-8<1) return current;
            elapsed=Math.Max(0,elapsed-1);
            return origin+(++index)*plan.Step;
        }

        internal static int Size(int dimension,int width,int height,bool full)
        {
            if(full) return dimension;
            return Math.Max(2,(int)Math.Round(dimension*Math.Min(1,Math.Min(1280.0/width,720.0/height))));
        }
    }
}
