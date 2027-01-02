using System;

namespace ReCam
{
    // Optional flight control. No dependency on EasyPause, and no slot in
    // saved tab masks. A stale scene's cleanup cannot detach its successor.
    public static class ToolbarApi
    {
        internal const int PauseId=6;
        internal const int AircraftId=8, TutorialId=9, ViewId=10, PhotoId=11;
        internal static ToolbarVehicles Vehicles { get; private set; }
        internal static Func<bool> VehicleInputGuard;

        /// <summary>Skip vehicle input for the current Update or GUI event while ReCam owns it.</summary>
        public static bool BlocksVehicleInput => VehicleInputGuard?.Invoke()==true;

        /// <summary>Optional explicit registration. ReVehiclesBridge is discovered automatically.</summary>
        public static Action AttachVehicles(Func<bool> available,Func<bool> cabinActive,Action togglePanel,Action openTutorial)
        {
            var registration=new ToolbarVehicles(available,cabinActive,togglePanel,openTutorial);
            Vehicles=registration;
            return ()=> { if(ReferenceEquals(Vehicles,registration)) Vehicles=null; };
        }

        internal static Action TogglePause {get; private set;}
        internal static Func<bool> IsPaused {get; private set;}
        internal static Func<string> PauseHint {get; private set;}

        public static Action AttachPause(Action toggle,Func<bool> paused,Func<string> hint)
        {
            if(toggle==null || paused==null || hint==null) throw new ArgumentNullException();
            TogglePause=toggle;
            IsPaused=paused;
            PauseHint=hint;
            return ()=>
            {
                if(TogglePause!=toggle) return;
                TogglePause=null;
                IsPaused=null;
                PauseHint=null;
            };
        }
    }
}
