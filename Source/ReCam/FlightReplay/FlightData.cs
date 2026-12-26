using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace ReCam
{
    // All positions and rotations are body-fixed. New layouts are event records,
    // so a typical tick only adds 65 bytes plus one byte per engine module.
    internal sealed class FlightData
    {
        internal struct Point
        {
            internal double X, Y, Z;
            internal Point(double x, double y, double z) { X=x; Y=y; Z=z; }
        }

        internal struct Attitude
        {
            internal float X,Y,Z,W;
            internal Attitude(float x, float y, float z, float w) { X=x; Y=y; Z=z; W=w; }
        }

        internal struct Mesh
        {
            internal string Part;
            internal int Index, Layer;
            internal Point Position, Scale;
            internal Attitude Rotation;
        }

        internal struct Nozzle
        {
            internal int Engine;
            internal float Size;
            internal Point Position;
            internal Attitude Rotation;
        }

        internal sealed class Layout
        {
            internal float Radius;
            internal int Engines;
            internal readonly List<Mesh> Meshes = new List<Mesh>();
            internal readonly List<Nozzle> Nozzles = new List<Nozzle>();
        }

        internal struct Frame
        {
            internal double Time, Altitude, Speed;
            internal int Stage, ThrottleIndex;
            internal Point Position;
            internal Attitude Rotation;
        }

        private const uint Signature=0x31544652; // RFT1
        private const int MaxFrames=1000000, MaxMeshes=65536, MaxEngines=1024;
        private int meshCount, nozzleCount;
        internal readonly List<Layout> Stages=new List<Layout>();
        internal readonly List<Frame> Frames=new List<Frame>(1024);
        internal readonly List<byte> Throttles=new List<byte>();
        internal string Body, Ship;
        internal bool Recovered;
        internal double Duration => Frames.Count==0 ? 0 : Frames[Frames.Count-1].Time;

        private static void Check(bool ok)
        {
            if (!ok) throw new InvalidDataException("Invalid or oversized ReCam flight data.");
        }

        private static void WriteString(BinaryWriter w, string value)
        {
            var bytes=Encoding.UTF8.GetBytes(value);
            Check(bytes.Length>0 && bytes.Length<=4096);
            w.Write((ushort)bytes.Length);
            w.Write(bytes);
        }

        private static string ReadString(BinaryReader r)
        {
            int size=r.ReadUInt16();
            Check(size>0 && size<=4096);
            var bytes=r.ReadBytes(size);
            if(bytes.Length!=size) throw new EndOfStreamException();
            return Encoding.UTF8.GetString(bytes);
        }

        private static void WriteLocal(BinaryWriter w,Point v)
        {
            w.Write((float)v.X); w.Write((float)v.Y); w.Write((float)v.Z);
        }

        private static Point Local(BinaryReader r)
        {
            var p=new Point(r.ReadSingle(),r.ReadSingle(),r.ReadSingle());
            Check(Math.Abs(p.X)+Math.Abs(p.Y)+Math.Abs(p.Z)<1e6);
            return p;
        }

        private static void Write(BinaryWriter w,Attitude q)
        {
            w.Write(q.X); w.Write(q.Y); w.Write(q.Z); w.Write(q.W);
        }

        private static Attitude ReadAttitude(BinaryReader r)
        {
            var q=new Attitude(r.ReadSingle(),r.ReadSingle(),r.ReadSingle(),r.ReadSingle());
            float len=q.X*q.X+q.Y*q.Y+q.Z*q.Z+q.W*q.W;
            Check(Math.Abs(len-1)<.02f);
            return q;
        }

        internal void Begin(BinaryWriter w)
        {
            w.Write(Signature);
            WriteString(w,Body);
            WriteString(w,Ship);
        }

        internal void AddLayout(Layout layout, BinaryWriter w)
        {
            int n=layout.Meshes.Count;
            Check(Stages.Count<2048 && n>0 && meshCount+n<=MaxMeshes &&
                  layout.Engines>=0 && layout.Engines<=MaxEngines &&
                  layout.Nozzles.Count<=4096 && nozzleCount+layout.Nozzles.Count<=MaxMeshes &&
                  layout.Radius>0 && layout.Radius<1e6);
            meshCount+=n;
            nozzleCount+=layout.Nozzles.Count;
            Stages.Add(layout);
            if(w==null) return;
            w.Write((byte)1); w.Write(layout.Radius); w.Write(layout.Engines);
            w.Write(n);
            foreach(var mesh in layout.Meshes)
            {
                WriteString(w,mesh.Part);
                w.Write(mesh.Index); w.Write(mesh.Layer);
                WriteLocal(w,mesh.Position); Write(w,mesh.Rotation); WriteLocal(w,mesh.Scale);
            }
            w.Write(layout.Nozzles.Count);
            foreach(var nozzle in layout.Nozzles)
            {
                w.Write(nozzle.Engine); w.Write(nozzle.Size);
                WriteLocal(w,nozzle.Position); Write(w,nozzle.Rotation);
            }
        }

        private void ReadLayout(BinaryReader r)
        {
            var layout=new Layout { Radius=r.ReadSingle(), Engines=r.ReadInt32() };
            int n=r.ReadInt32();
            Check(n>0 && n<=MaxMeshes-meshCount);
            for(int i=0;i<n;i++)
            {
                var mesh=new Mesh { Part=ReadString(r),Index=r.ReadInt32(),Layer=r.ReadInt32(),
                    Position=Local(r),Rotation=ReadAttitude(r),Scale=Local(r) };
                Check(mesh.Index>=0 && mesh.Index<=MaxMeshes && mesh.Layer>=0 && mesh.Layer<32);
                layout.Meshes.Add(mesh);
            }
            n=r.ReadInt32();
            Check(n>=0 && n<=4096 && n<=MaxMeshes-nozzleCount);
            for(int i=0;i<n;i++)
            {
                var nozzle=new Nozzle { Engine=r.ReadInt32(),Size=r.ReadSingle(),
                    Position=Local(r),Rotation=ReadAttitude(r) };
                Check(nozzle.Engine>=0 && nozzle.Engine<layout.Engines && nozzle.Size>0 && nozzle.Size<=1000);
                layout.Nozzles.Add(nozzle);
            }
            AddLayout(layout,null);
        }

        internal void Append(Frame f, byte[] powers, BinaryWriter w)
        {
            Check(Frames.Count<MaxFrames && (Frames.Count==0 ? f.Time==0 : f.Time>Duration) &&
                f.Time<1e10 && Math.Abs(f.Altitude)<1e16 && f.Speed>=0 && f.Speed<1e10 &&
                Math.Abs(f.Position.X)+Math.Abs(f.Position.Y)+Math.Abs(f.Position.Z)<1e16 &&
                Stages.Count>0 && powers.Length==Stages[Stages.Count-1].Engines && Throttles.Count<67108864);
            f.Stage=Stages.Count-1;
            f.ThrottleIndex=Throttles.Count;
            for(int i=0;i<powers.Length;i++) Throttles.Add(powers[i]);
            Frames.Add(f);
            if(w==null) return;
            w.Write((byte)2);
            w.Write(f.Time); w.Write(f.Position.X); w.Write(f.Position.Y); w.Write(f.Position.Z);
            Write(w,f.Rotation); w.Write(f.Altitude); w.Write(f.Speed);
            if(powers.Length>0) w.Write(powers);
            if(Frames.Count%100==0) w.Flush();
        }

        internal static FlightData Read(BinaryReader r)
        {
            Check(r.ReadUInt32()==Signature);
            var d=new FlightData {Body=ReadString(r), Ship=ReadString(r)};
            byte[] powers=null;
            try
            {
                while(true)
                {
                    int type=r.ReadByte();
                    if(type==0) break;
                    if(type==1)
                    {
                        d.ReadLayout(r);
                        powers=new byte[d.Stages[d.Stages.Count-1].Engines];
                        continue;
                    }
                    Check(type==2 && powers!=null);
                    var f=new Frame {Time=r.ReadDouble(),Position=new Point(r.ReadDouble(),r.ReadDouble(),r.ReadDouble()),
                        Rotation=ReadAttitude(r),Altitude=r.ReadDouble(),Speed=r.ReadDouble()};
                    for(int i=0;i<powers.Length;i++) powers[i]=r.ReadByte();
                    d.Append(f,powers,null);
                }
            }
            catch(EndOfStreamException) { d.Recovered=true; } // e.g. power loss
            Check(d.Frames.Count>=2);
            return d;
        }

        // Shape-preserving cubic Hermite interpolation, with one-sided
        // secants at clip and layout boundaries. Avoids overshoot at stops
        // and the velocity discontinuities of a straight linear resample.
        private static double Tangent(double previous,double current,double dt0,double dt1)
        {
            if(previous*current<=0) return 0;
            double a=2*dt1+dt0,b=dt1+2*dt0;
            return (a+b)/(a/previous+b/current);
        }

        private static double Interpolate(double p,double a,double b,double n,
            double dt0,double dt,double dt1,double u)
        {
            double velocity=(b-a)/dt;
            double left=dt0<=0 ? velocity : Tangent((a-p)/dt0,velocity,dt0,dt);
            double right=dt1<=0 ? velocity : Tangent(velocity,(n-b)/dt1,dt,dt1);
            double v=1-u;
            return a+((b-a)*(3-2*u)*u+dt*v*(left*v-right*u))*u;
        }

        // A staging event is a discontinuity. Keep the old geometry until
        // the first tick in the new layout to avoid morphing the rocket.
        internal Point Evaluate(double t,out Frame a,out Frame b,out double u)
        {
            Check(!double.IsNaN(t) && Frames.Count>0);
            int low=0, high=Frames.Count;
            while(high-low>1)
            {
                int mid=(high+low)/2;
                if(Frames[mid].Time<=t) low=mid; else high=mid;
            }
            a=Frames[low];
            b=high>=Frames.Count ? a : Frames[high];
            u=a.Stage!=b.Stage || a.Time==b.Time ? 0 : Math.Max(0,(t-a.Time)/(b.Time-a.Time));
            if(u==0) return a.Position;
            Frame p=low>0 && Frames[low-1].Stage==a.Stage ? Frames[low-1] : a;
            Frame n=high+1<Frames.Count && Frames[high+1].Stage==b.Stage ? Frames[high+1] : b;
            double dt0=a.Time-p.Time, dt=b.Time-a.Time, dt1=n.Time-b.Time;
            return new Point(Interpolate(p.Position.X,a.Position.X,b.Position.X,n.Position.X,dt0,dt,dt1,u),
                Interpolate(p.Position.Y,a.Position.Y,b.Position.Y,n.Position.Y,dt0,dt,dt1,u),
                Interpolate(p.Position.Z,a.Position.Z,b.Position.Z,n.Position.Z,dt0,dt,dt1,u));
        }

        internal void ExportCsv(string path)
        {
            using(var writer=new StreamWriter(path,false,new UTF8Encoding(false)))
            {
                writer.WriteLine("time_s,stage,body_x_m,body_y_m,body_z_m,qx,qy,qz,qw,altitude_m,surface_speed_ms,engine_power_percent");
                foreach(var f in Frames)
                {
                    writer.Write(string.Format(CultureInfo.InvariantCulture,
                        "{0:R},{1},{2:R},{3:R},{4:R},{5:R},{6:R},{7:R},{8:R},{9:R},{10:R},",
                        f.Time,f.Stage,f.Position.X,f.Position.Y,f.Position.Z,f.Rotation.X,f.Rotation.Y,
                        f.Rotation.Z,f.Rotation.W,f.Altitude,f.Speed));
                    for(int i=0;i<Stages[f.Stage].Engines;i++)
                    {
                        if(i!=0) writer.Write('|');
                        writer.Write((Throttles[f.ThrottleIndex+i]*100.0/255).ToString("0.##",CultureInfo.InvariantCulture));
                    }
                    writer.WriteLine();
                }
            }
        }
    }
}
