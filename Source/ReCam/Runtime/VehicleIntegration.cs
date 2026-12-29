using System;
using UnityEngine;

namespace ReCam
{
    public sealed partial class ReCamScene
    {
        static readonly Action<Exception> vehicleError=error=>
            Debug.LogWarning("[ReCam] Disabled the optional aircraft controls. "+error);
        ToolbarVehicles detectedVehicles,vehicles;
        bool vehicleCabin;

        bool BlocksVehicleInput()
        {
            if(!running || !isActiveAndEnabled) return false;
            if(studio.Viewing || replay.Playing || director.DroneActive) return true;
            if(hidden) return false;
            // The aircraft can query before our Update, so use the current pointer
            // instead of the previous frame's lock or hover state.
            var mouse=Input.mousePosition;
            var point=new Vector2(mouse.x,Screen.height-mouse.y);
            return (visible && (window.Contains(point) || editing!="")) || FocalSlider.Dragging ||
                top.Guide.Dragging || top.Pressed || top.Pointed(point,quickLens || quickView);
        }

        void UpdateVehicles()
        {
            var provider=ToolbarApi.Vehicles ?? detectedVehicles;
            bool cabinActive=false;
            bool available=provider!=null && (state.Scene==Flight || state.Scene==Internal) &&
                provider.Read(out cabinActive,vehicleError);
            bool show=available && !studio.Viewing && !replay.Playing;
            // A pending press must not become a different action when the active vessel changes.
            if(vehicles!=provider || top.ShowVehicles!=show || vehicleCabin!=cabinActive)
            {
                ResetTop();
                vehicles=provider;
                top.ShowVehicles=show;
                vehicleCabin=cabinActive;
                if(vehicleCabin)
                {
                    FocalSlider.Release();
                    director.Stop();
                    CameraApi.Clear(this);
                }
            }
        }
    }
}
