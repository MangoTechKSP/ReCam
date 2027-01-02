using System;

namespace ReCam.PauseSupport
{
    // Keep an existing EasyPause freeze intact and never nest two modified
    // FixedUpdate loops. The fallback belongs solely to the viewfinder.
    internal sealed class PhotoPause
    {
        readonly PhysicsPause local=new PhysicsPause();
        Func<bool> read;
        Action toggle;
        bool original;
        internal bool Frozen => read!=null ? read() : local.Active;

        internal bool Enter()
        {
            read=ToolbarApi.IsPaused;
            toggle=ToolbarApi.TogglePause;
            original=Frozen;
            if(!original) Toggle();
            return Frozen;
        }

        internal void Toggle()
        {
            if(read!=null)
            {
                if(read==ToolbarApi.IsPaused) toggle?.Invoke();
            }
            else if(local.Active) local.Resume();
            else if(ToolbarApi.IsPaused?.Invoke()!=true) local.Freeze();
        }

        internal void Exit()
        {
            local.Resume();
            if(read!=null && read==ToolbarApi.IsPaused && read()!=original &&
                !Flight.RestorePhotoPause(toggle,original)) toggle?.Invoke();
            read=null;
            toggle=null;
        }
    }
}
