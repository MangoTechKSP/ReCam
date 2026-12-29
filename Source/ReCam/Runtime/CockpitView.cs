using UnityEngine;

namespace ReCam
{
    internal static class CockpitView
    {
        internal const string Flight="FlightSceneProfile", Internal="IVAProfile";
        internal const int PrimaryRank=12;

        internal static bool ChangesSeat(string from,string to) =>
            (from==Flight && to==Internal) || (from==Internal && to==Flight);

        // Instrument feeds and crew portraits can be clones of a stock camera.
        internal static bool OnScreen(Camera camera)
        {
            if(!camera || !camera.isActiveAndEnabled || camera.orthographic || camera.targetTexture ||
               camera.cameraType!=CameraType.Game) return false;
            Rect rect=camera.rect;
            return Mathf.Approximately(rect.x,0) && Mathf.Approximately(rect.y,0) &&
                   Mathf.Approximately(rect.width,1) && Mathf.Approximately(rect.height,1);
        }

        // The flight camera still draws the view through the windows. It must never
        // become the final image effect while the internal camera is changing.
        internal static int Rank(Camera camera,Camera cabin,Camera world)
        {
            if(!OnScreen(camera)) return 0;
            if(camera==cabin) return PrimaryRank;
            if(camera.targetDisplay!=(cabin ? cabin.targetDisplay : world ? world.targetDisplay : 0)) return 0;
            if(camera==world) return 10;
            switch(camera.name)
            {
                case "InternalCamera": return cabin ? 0 : PrimaryRank;
                case "Camera 00": return 10;
                case "Camera 01": return 6;
                case "Camera ScaledSpace": return 3;
                case "GalaxyCamera": return 1;
                default: return 0;
            }
        }
    }
}
