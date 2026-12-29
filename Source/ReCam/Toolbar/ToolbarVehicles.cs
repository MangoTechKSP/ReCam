using System;
using System.Reflection;

namespace ReCam
{
    // Cache the optional bridge once. Never enumerate parts, assemblies or methods in OnGUI.
    internal sealed class ToolbarVehicles
    {
        const BindingFlags PublicStatic=BindingFlags.Static|BindingFlags.Public|BindingFlags.DeclaredOnly;
        readonly Func<bool> available,cabinActive;
        readonly Action togglePanel,openTutorial;
        bool faulted;

        internal ToolbarVehicles(Func<bool> available,Func<bool> cabinActive,Action togglePanel,Action openTutorial)
        {
            this.available=available ?? throw new ArgumentNullException(nameof(available));
            this.cabinActive=cabinActive ?? throw new ArgumentNullException(nameof(cabinActive));
            this.togglePanel=togglePanel ?? throw new ArgumentNullException(nameof(togglePanel));
            this.openTutorial=openTutorial ?? throw new ArgumentNullException(nameof(openTutorial));
        }

        static Func<bool> Reader(Type type,string name)
        {
            var getter=type.GetProperty(name,PublicStatic)?.GetGetMethod();
            if(getter!=null) return (Func<bool>)getter.CreateDelegate(typeof(Func<bool>));
            var field=type.GetField(name,PublicStatic);
            if(field?.FieldType!=typeof(bool)) throw new MissingMemberException(type.Name,name);
            return ()=>(bool)field.GetValue(null);
        }

        static Action Command(Type type,string name)
        {
            var method=type.GetMethod(name,PublicStatic,null,Type.EmptyTypes,null);
            if(method==null) throw new MissingMethodException(type.Name,name);
            return (Action)method.CreateDelegate(typeof(Action));
        }

        internal static ToolbarVehicles Discover(Assembly assembly,Action<Exception> report)
        {
            try
            {
                var type=assembly.GetType("ReVehiclesBridge",false);
                if(type==null || !type.IsPublic) return null;
                return new ToolbarVehicles(Reader(type,"Available"),Reader(type,"CabinActive"),
                    Command(type,"TogglePanel"),Command(type,"OpenTutorial"));
            }
            catch(Exception error) { report(error); return null; }
        }

        internal bool Read(out bool cabin,Action<Exception> report)
        {
            cabin=false;
            if(faulted) return false;
            try
            {
                if(!available()) return false;
                cabin=cabinActive();
                return true;
            }
            catch(Exception error) { faulted=true; report(error); return false; }
        }

        internal void Invoke(int item,Action<Exception> report)
        {
            if(faulted) return;
            try
            {
                if(!available()) return;
                if(item==ToolbarApi.AircraftId) togglePanel();
                else if(item==ToolbarApi.TutorialId) openTutorial();
            }
            catch(Exception error) { faulted=true; report(error); }
        }
    }
}
