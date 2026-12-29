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
        Func<bool,bool> switchCabin;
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
                var controls=new ToolbarVehicles(Reader(type,"Available"),Reader(type,"CabinActive"),
                    Command(type,"TogglePanel"),Command(type,"OpenTutorial"));
                try { controls.switchCabin=BindCabin(type); }
                catch(Exception) { /* The optional seat API may differ across aircraft releases. */ }
                return controls;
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

        static Func<bool,bool> BindCabin(Type type)
        {
            var command=type.GetMethod("SetCabinActive",PublicStatic,null,new[]{typeof(bool)},null);
            if(command?.ReturnType==typeof(bool))
                return (Func<bool,bool>)command.CreateDelegate(typeof(Func<bool,bool>));

            // ReVehicles 0.0.1 exposes the panel but has no public seat command.
            // Use the same Show/Close operations as its captain and exit buttons.
            const BindingFlags instance=BindingFlags.NonPublic|BindingFlags.Instance;
            var jet=type.Assembly.GetType("RVJet",false);
            var active=jet?.GetProperty("ActiveAircraft",BindingFlags.NonPublic|BindingFlags.Static);
            var model=jet?.GetProperty("ModelRoot",instance);
            var walk=jet?.GetField("walk",instance);
            if(active==null || model==null || walk==null) return null;
            var show=walk.FieldType.GetMethod("Show",instance,null,new[]{model.PropertyType,typeof(int)},null);
            var close=walk.FieldType.GetMethod("Close",instance,null,new[]{typeof(bool)},null);
            if(show==null || close==null) return null;
            return enter=>
            {
                var aircraft=active.GetValue(null);
                if(aircraft==null) return false;
                var view=walk.GetValue(aircraft);
                if(view==null) return false;
                if(enter) show.Invoke(view,new object[]{model.GetValue(aircraft),0});
                else close.Invoke(view,new object[]{true});
                return true;
            };
        }

        internal bool SetCabin(bool enter,Action<Exception> report)
        {
            if(faulted || switchCabin==null) return false;
            try { return available() && switchCabin(enter) && cabinActive()==enter; }
            catch(Exception error) { switchCabin=null; report(error); return false; }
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
