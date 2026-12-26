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
        readonly List<Framing> keys=new List<Framing>();
        internal int Count => keys.Count;
        internal Framing this[int i] => keys[i];
        internal double Start, End;
        internal float Speed=1;
        internal Framing Manual=Framing.Default;
        internal bool Follow;
        internal EditTrack(double length) { End=length; }

        internal int Index(double seconds)
        {
            int lo=0,hi=keys.Count;
            while(lo<hi)
            {
                int m=(lo+hi)/2;
                if(keys[m].Time<seconds-.0001) lo=m+1;
                else hi=m;
            }
            return lo;
        }
        internal bool At(double time,int i) => i<Count && Math.Abs(keys[i].Time-time)<.00011;
        internal void Put(double time,Framing pose)
        {
            int i=Index(time);
            pose.Time=time;
            if(At(time,i)) keys[i]=pose;
            else if(Count<2048) keys.Insert(i,pose);
            else throw new InvalidOperationException("2048 keys");
        }
        internal void Delete(int index) { keys.RemoveAt(index); if(Count==0) Follow=false; }
        internal Framing Sample(double time)
        {
            if(!Follow || Count==0) return Manual;
            int i=Index(time);
            if(i==0 || At(time,i)) return keys[i];
            if(i==Count) return keys[i-1];
            return Framing.Blend(keys[i-1],keys[i],time);
        }
        internal void Import(string text)
        {
            string issue=ShotPath.Parse(text,out var path);
            if(issue!=null) throw new InvalidDataException(issue);
            keys.Clear();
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
                w.WriteLine(Speed==1 ? FormattableString.Invariant($"ReCam1,{Start:R},{End:R},{(Follow?1:0)}") :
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
                bool timed=fields.Length==5 && fields[0]=="ReCam2";
                if(!timed && (fields.Length!=4 || fields[0]!="ReCam1")) throw new InvalidDataException("Unknown camera format");
                var edit=new EditTrack(length) { Start=double.Parse(fields[1],CultureInfo.InvariantCulture),
                    End=double.Parse(fields[2],CultureInfo.InvariantCulture), Follow=fields[3]=="1" };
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
