using System;
using System.IO;

namespace ReCam.EditorTools
{
    public static class FreeTakeRenderChecks
    {
        static string Root => Path.GetFullPath(Path.Combine(UnityEngine.Application.dataPath,"../../build"));

        static void Check(bool ok,string name)
        {
            if(!ok) throw new InvalidOperationException("Free take: "+name);
        }

        static EditTrack Reload(EditTrack track,double length)
        {
            string path=Path.Combine(Root,"ReCam-take-"+Guid.NewGuid().ToString("N")+".csv");
            try
            {
                track.Save(path);
                var loaded=EditTrack.Load(path,length);
                Check(loaded.Start==track.Start && loaded.End==track.End && loaded.Speed==track.Speed &&
                    loaded.Follow==track.Follow && loaded.Continuous==track.Continuous &&
                    loaded.Count==track.Count && loaded.Manual.Equals(track.Manual),"save and reload");
                for(int i=0;i<track.Count;i++)
                    Check(loaded[i].Time==track[i].Time && loaded[i].Equals(track[i]),"key persistence "+i);
                return loaded;
            }
            finally
            {
                if(File.Exists(path)) File.Delete(path);
                if(File.Exists(path+".tmp")) File.Delete(path+".tmp");
            }
        }

        static void Duration()
        {
            var edit=new EditTrack(12){Start=2,Speed=.25f};
            edit.SetOutputDuration(8,12);
            Check(edit.Start==2 && edit.End==4 && edit.OutputDuration==8 &&
                edit.OutputSeconds(1)==4,"slow motion duration and counter");
            var take=new FreeTake(edit,edit.Start);
            var saved=Reload(take.Finish(4),12);
            Check(saved.Start==2 && saved.End==4 && saved.OutputDuration==8,"timed take");
            edit.Speed=2;
            edit.SetOutputDuration(4.5f,12);
            Check(edit.Start==2 && edit.End==11 && edit.OutputDuration==4.5,"accelerated duration");
            foreach(float bad in new[]{0,-1,float.NaN,float.PositiveInfinity}) edit.SetOutputDuration(bad,12);
            Check(edit.End==11,"invalid duration leaves trim intact");
            edit.SetOutputDuration(20,12);
            Check(edit.Start==2 && edit.End==12 && edit.OutputDuration==5,"clamp to source");
            foreach(float speed in new[]{.05f,.1f,.7f,1f,5f})
            {
                edit.Speed=speed;
                edit.SetOutputDuration(1.1f,12);
                Check(new FramePlan(edit.Start,edit.End,60,speed).Count==66,"exact output frames at "+speed);
            }
        }

        static void Session()
        {
            string folder=Path.Combine(Root,"test-flight-"+Guid.NewGuid().ToString("N"));
            string main=Path.Combine(folder,"camera.csv");
            string takes=Path.Combine(folder,"CameraTakes");
            Directory.CreateDirectory(folder);
            try
            {
                var edit=new EditTrack(12){Start=2,End=8,Speed=.25f};
                edit.Save(main);
                string original=File.ReadAllText(main);
                var session=new TakeSession(folder,12,edit);
                session.Start();
                session.Edit.Manual.East=10;
                session.Sample(3);
                session.Discard();
                Check(!session.Recording && session.Edit==edit && edit.Manual.East==0 &&
                    !Directory.Exists(takes),"discard");
                session.Start();
                Check(!session.Finish(2) && session.Recording,"zero length recovery");
                session.Edit.Manual.Mm=150;
                session.Sample(4);
                Check(session.Finish(6) && session.CanRestore && session.Edit.Start==2 &&
                    session.Edit.End==6 && session.Edit.Speed==.25f,"session duration");
                string first=session.CurrentFile;
                session.Start();
                session.Edit.Manual.Mm=85;
                session.Sample(3);
                Check(session.Finish(5) && session.CurrentFile!=first,"independent files");
                session.Restore();
                Check(session.CurrentFile==first && session.Edit.Sample(4).Mm==150,"restore last take");
                session.Refresh();
                Check(session.Files.Length==2,"browse takes");
                session.Load(Array.IndexOf(session.Files,first));
                Check(session.Edit.Sample(4).Mm==150 && session.Edit.Follow &&
                    File.ReadAllText(main)==original,"load take without replacing camera.csv");
            }
            finally
            {
                if(Directory.Exists(takes))
                {
                    foreach(var path in Directory.GetFiles(takes,"camera-*.csv")) File.Delete(path);
                    Directory.Delete(takes);
                }
                if(File.Exists(main)) File.Delete(main);
                Directory.Delete(folder);
            }
        }

        static void PauseAndRestore()
        {
            var previous=new EditTrack(8){Start=1,Speed=.5f,Follow=true};
            var pose=Framing.Default;
            pose.Yaw=0; previous.Put(0,pose);
            pose.Yaw=90; previous.Put(4,pose);
            var original=previous.Sample(2);
            var take=new FreeTake(previous,2);
            var edit=take.Edit;
            Check(take.Previous==previous && edit!=previous && !edit.Follow && edit.Start==2 &&
                edit.End==8 && edit.Speed==.5f && edit.Manual.Equals(original),"independent working copy");
            Check(take.Finish(2)==null && take.Finish(double.NaN)==null,"empty or invalid take");
            for(int i=1;i<=200;i++) take.Sample(2+i*.01);
            for(int i=0;i<60;i++) { edit.Manual.Yaw=10+i; take.Sample(4); }
            Check(take.Count<=4,"paused edits replace the last sample");
            take.Sample(double.NaN); take.Sample(double.PositiveInfinity); take.Sample(3);
            Check(take.Finish(3)==null,"backwards time");
            edit.Manual.Mode=Rig.Drone;
            take.Sample(5);
            var result=take.Finish(6);
            Check(result!=null && result.Follow && result.Start==2 && result.End==6 &&
                result.Sample(3.98).Equals(original) && result.Sample(4).Yaw==69,"hold then last paused value");
            Check(result.Sample(4.99).Mode==Rig.Orbit && result.Sample(5).Mode==Rig.Drone,"rig cut");
            result.Delete(0);
            Check(previous.Start==1 && previous.End==8 && previous.Count==2 && previous.Follow &&
                previous.Sample(2).Equals(original) && previous.Sample(1).Yaw==14.0625f,"old track intact");
            var still=new FreeTake(previous,6);
            var hold=still.Finish(9);
            Check(hold.End==8 && hold.Count==2 && hold.Sample(7).Equals(previous.Sample(6)),"static camera and out point");
        }

        static Framing Move(double t)
        {
            float x=(float)t;
            return new Framing {Mode=Rig.Drone,East=2*x,North=4*x,Height=5-x,Pan=x,Tilt=-x,
                Yaw=35*x,Pitch=4*x,Roll=-3*x,Range=10+5*x,Mm=20+30*x,
                Dof=true,Focus=1/(.1f-.01f*x),Trim=15*x};
        }

        static int Slow()
        {
            var previous=new EditTrack(12){Manual=Move(0)};
            var take=new FreeTake(previous,3);
            take.Edit.Speed=.25f;
            for(int i=1;i<=96;i++)
            {
                double t=(i+(i%2==0?0:.3))/24;
                take.Edit.Manual=Move(t);
                take.Sample(3+t);
            }
            var edit=Reload(take.Finish(7),12);
            var plan=new FramePlan(edit.Start,edit.End,120,edit.Speed);
            Check(plan.Count==1920 && plan.Count/(double)plan.Rate==16 && previous.Speed==1,"slow duration");
            for(int i=0;i<plan.Count;i++)
            {
                double at=plan.At(i);
                var a=edit.Sample(at);
                var b=Move(at-3);
                Check(a.Dof && a.Mode==b.Mode && Math.Abs(a.Yaw-b.Yaw)<.0002f &&
                    Math.Abs(a.Pitch-b.Pitch)<.0002f && Math.Abs(a.Roll-b.Roll)<.0002f &&
                    Math.Abs(a.Pan-b.Pan)<.0002f && Math.Abs(a.Tilt-b.Tilt)<.0002f &&
                    Math.Abs(a.East-b.East)<.0002f && Math.Abs(a.North-b.North)<.0002f &&
                    Math.Abs(a.Height-b.Height)<.0002f && Math.Abs(a.Range-b.Range)<.0002f &&
                    Math.Abs(a.Mm-b.Mm)<.0002f && Math.Abs(a.Focus-b.Focus)<.0002f &&
                    Math.Abs(a.Trim-b.Trim)<.0002f,"continuous velocity and focus");
            }
            return plan.Count;
        }

        static float Sweep(double t) =>
            (float)(42*Math.Sin((t<100 ? t : t<160 ? 100 : t-60)*.125));

        static int Long()
        {
            var take=new FreeTake(new EditTrack(500),0);
            for(int i=0;i<=60000;i++)
            {
                double t=i/120d;
                take.Edit.Manual.Yaw=Sweep(t);
                take.Edit.Manual.Mm=(float)(50+t*.4);
                take.Sample(t);
                Check(take.Count<=2048,"sample cap");
            }
            var edit=Reload(take.Finish(500),500);
            Check(edit.Count<=2048 && edit[0].Time==0 && edit[edit.Count-1].Time==500,"preserve endpoints");
            for(int i=1;i<edit.Count;i++) Check(edit[i].Time>edit[i-1].Time,"ordered keys");
            double maxError=0;
            for(int i=0;i<=60000;i+=7)
            {
                double t=i/120d;
                var k=edit.Sample(t);
                Check(k.Mm>=50 && k.Mm<=250 && Math.Abs(k.Yaw)<=42,"no overshoot");
                maxError=Math.Max(maxError,Math.Abs(k.Yaw-Sweep(t)));
            }
            Check(maxError<.25,"long shot deviation "+maxError);
            return edit.Count;
        }

        public static void Run()
        {
            Duration();
            PauseAndRestore();
            Session();
            int frames=Slow(),keys=Long();
            UnityEngine.Debug.Log("[ReCamTest] Free take: duration, holds, pause, cuts, original, session, save/load, "+
                frames+" slow frames, 60001 samples -> "+keys+" keys passed");
        }
    }
}
