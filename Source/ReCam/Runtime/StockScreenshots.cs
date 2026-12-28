using System;
using UnityEngine;

namespace ReCam
{
    // KSP caches SCREENSHOT_SUPERSIZE in ScreenShot.Start, then passes this field
    // to Unity only when its own screenshot binding fires. Do not consume the key,
    // replace the capture, or depend on the ordering of the two Update methods.
    internal sealed class StockScreenshots
    {
        struct Binding
        {
            internal ScreenShot Target;
            internal int Original, Applied;
        }

        Binding[] bindings;
        float nextCheck, frameSeconds;
        int width, height;
        internal int Scale { get; private set; }

        internal static int ChooseScale(int w,int h,int maxTexture,int memoryMB,float frame)
        {
            if(w<=0 || h<=0 || maxTexture<=0) return 1;
            // Allow 8K UHD on an 8 GB card, less on smaller or unidentified GPUs.
            // The camera stack may hold several HDR surfaces alongside the PNG.
            long pixels=memoryMB>=8000 ? 8192L*4608 : memoryMB>=6000 ? 6144L*4096 :
                memoryMB>=4000 ? 4096L*4096 : 4096L*2304;
            int edge=Math.Min(8192,maxTexture);
            int limit=Math.Min(8,edge/Math.Max(w,h));
            for(int n=limit;n>=2;n--)
            {
                int samples=n*n;
                // Approximate GPU work from recent frame time. Allow a small margin
                // for integer rounding (e.g. 4x at 30 fps takes about 533 ms).
                if((long)w*h*samples<=pixels && frame*samples<=.55f) return n;
            }
            return 1;
        }

        internal void Tick()
        {
            float dt=Time.unscaledDeltaTime;
            // Ignore scene loads and the screenshot stall itself.
            if(dt>0 && dt<.25f) frameSeconds=frameSeconds>0 ? Mathf.Lerp(frameSeconds,dt,.06f) : dt;
            float now=Time.unscaledTime;
            if(now<nextCheck && width==Screen.width && height==Screen.height) return;
            nextCheck=now+.5f;
            width=Screen.width;
            height=Screen.height;
            if(bindings!=null)
            {
                // A scene can disable its old handler before destroying it.
                // Discover the replacement without scanning on every frame.
                bool active=false;
                for(int i=0;i<bindings.Length;i++)
                {
                    var target=bindings[i].Target;
                    if(!target) { active=false; break; }
                    active |= target.isActiveAndEnabled;
                }
                if(!active) Unbind();
            }
            if(bindings==null)
            {
                var targets=UnityEngine.Object.FindObjectsOfType<ScreenShot>();
                if(targets.Length==0) { nextCheck=now+2; return; }
                bindings=new Binding[targets.Length];
                for(int i=0;i<targets.Length;i++)
                    bindings[i]=new Binding { Target=targets[i], Original=targets[i].superSize, Applied=targets[i].superSize };
            }
            int factor=ChooseScale(width,height,SystemInfo.maxTextureSize,SystemInfo.graphicsMemorySize,frameSeconds);
            Scale=0;
            for(int i=0;i<bindings.Length;i++)
            {
                ref Binding entry=ref bindings[i];
                var shot=entry.Target;
                if(shot.superSize!=entry.Applied) entry.Original=shot.superSize;
                bool active=shot.isActiveAndEnabled;
                int desired=active && factor>1 ? Math.Max(factor,entry.Original) : entry.Original;
                if(shot.superSize!=desired) shot.superSize=desired;
                entry.Applied=desired;
                if(active) Scale=Math.Max(Scale,Math.Max(1,desired));
            }
            if(Scale==0) { bindings=null; nextCheck=now+2; }
        }

        void Unbind()
        {
            if(bindings!=null)
                foreach(var entry in bindings)
                    if(entry.Target && entry.Target.superSize==entry.Applied) entry.Target.superSize=entry.Original;
            bindings=null;
            Scale=0;
        }

        internal void Restore()
        {
            Unbind();
            nextCheck=frameSeconds=0;
        }
    }
}
