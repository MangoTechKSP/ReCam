using System;

namespace ReCam
{
    // Optional flight control. No dependency on EasyPause, and no slot in
    // saved tab masks. A stale scene's cleanup cannot detach its successor.
    public static class ToolbarApi
    {
        internal const int PauseId=6;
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
