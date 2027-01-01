using System;
using UnityEngine;

namespace ReCam
{
    // An individual world camera can leave the stack while the primary stays active.
    internal class CameraOverrides
    {
        internal readonly Camera Camera;
        bool hdrBefore, msaaBefore, configured, hdrWritten, msaaWritten;
        Behaviour paused;

        internal CameraOverrides(Camera camera) { Camera=camera; }

        internal void PauseLayer(Type layerType)
        {
            if(layerType==null || paused) return;
            var layer=Camera.GetComponent(layerType) as Behaviour;
            if(!layer || !layer.enabled) return;
            paused=layer;
            layer.enabled=false;
        }

        // HDR can leave dark silhouettes and show hangar struts through opaque parts in the VAB and SPH.
        internal static bool? ResolveHdr(bool applying, bool editor, bool profileHdr)
        {
            if (!applying) return null;
            return !editor && profileHdr;
        }

        internal void Configure(bool? hdr,bool msaaOff)
        {
            if(paused && paused.enabled) paused.enabled=false;
            bool currentHdr=Camera.allowHDR, currentMsaa=Camera.allowMSAA;
            if(!configured || currentHdr!=hdrWritten) hdrBefore=currentHdr;
            if(!configured || currentMsaa!=msaaWritten) msaaBefore=currentMsaa;
            // An explicit LDR profile also overrides HDR left on the camera by TUFX.
            hdrWritten=hdr ?? hdrBefore;
            msaaWritten=msaaBefore && !msaaOff;
            if(currentHdr!=hdrWritten) Camera.allowHDR=hdrWritten;
            if(currentMsaa!=msaaWritten) Camera.allowMSAA=msaaWritten;
            configured=true;
        }

        internal void Restore()
        {
            if(Camera && configured)
            {
                if(Camera.allowHDR==hdrWritten) Camera.allowHDR=hdrBefore;
                if(Camera.allowMSAA==msaaWritten) Camera.allowMSAA=msaaBefore;
            }
            configured=false;
            if(paused) paused.enabled=true;
            paused=null;
        }
    }
}
