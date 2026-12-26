using System;
using System.IO;

namespace ReCam
{
    // Keep footage outside GameData so KSP won't import individual image frames as assets.
    internal static class RecordingPaths
    {
        internal static string Root(string install) => Path.GetFullPath(Path.Combine(install,"ReCam"));
        internal static string Flights(string install) => Path.Combine(Root(install),"Flights");
        static bool checkedLegacy;

        internal static void PrepareOnce(string install,Action<string> warn)
        {
            if(checkedLegacy) return;
            checkedLegacy=true;
            Import(install,warn);
        }

        // Only move complete ReCam directories on the same filesystem. Preserve colliding
        // folders and unrelated screenshots. A failed migration must never block flight.
        internal static void Import(string install,Action<string> warn)
        {
            var screenshots=Path.Combine(install,"Screenshots");
            var legacy=Path.Combine(screenshots,"ReCam");
            if(!Directory.Exists(legacy)) return;
            try
            {
                if(Linked(screenshots) || Linked(legacy) || Linked(Root(install))) return;
                Collect(legacy,Root(install),"take-*",ReplayClip.IndexName,warn);
                Collect(Path.Combine(legacy,"Flights"),Flights(install),"flight-*","flight.bin",warn);
            }
            catch(Exception e) when(e is IOException || e is UnauthorizedAccessException)
            {
                warn(e.Message);
            }
        }

        static bool Linked(string dir) => Directory.Exists(dir) &&
            (File.GetAttributes(dir)&FileAttributes.ReparsePoint)!=0;

        static void Collect(string from,string to,string pattern,string marker,Action<string> warn)
        {
            if(!Directory.Exists(from) || Linked(from) || Linked(to)) return;
            foreach(string path in Directory.GetDirectories(from,pattern))
            {
                try
                {
                    if(Linked(path) || !File.Exists(Path.Combine(path,marker))) continue;
                    var target=Path.Combine(to,Path.GetFileName(path));
                    if(Directory.Exists(target) || File.Exists(target)) continue;
                    if(Directory.GetDirectories(path,".recam-*").Length!=0) continue;
                    if(marker=="flight.bin")
                    {
                        var renders=Path.Combine(path,"Renders");
                        if(Linked(renders)) continue;
                        bool busy=false;
                        if(Directory.Exists(renders))
                            foreach(string take in Directory.GetDirectories(renders,"take-*"))
                                if(Linked(take) || Directory.GetDirectories(take,".recam-*").Length!=0)
                                { busy=true; break; }
                        if(busy) continue;
                    }
                    Directory.CreateDirectory(to);
                    Directory.Move(path,target);
                }
                catch(Exception e) when(e is IOException || e is UnauthorizedAccessException)
                {
                    warn(e.Message);
                }
            }
        }
    }
}
