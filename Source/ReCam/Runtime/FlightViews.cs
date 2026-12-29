using System;
using UnityEngine;

namespace ReCam
{
    public sealed partial class ReCamScene
    {
        static readonly string[] ViewModes={"外景","驾驶舱","无人机"};
        int requestedView=-1;
        bool quickView;
        string viewWarning;
        float warningUntil;
        int ViewMode => director.DroneActive ? 2 : vehicleCabin || state.Scene==Internal ? 1 : 0;

        void ViewWarning(string message)
        {
            viewWarning=message;
            warningUntil=Time.unscaledTime+4;
            ScreenMessages.PostScreenMessage(L.T(message),4,ScreenMessageStyle.UPPER_CENTER);
        }

        void SwitchView(int mode)
        {
            if(mode==ViewMode || !HighLogic.LoadedSceneIsFlight || !FlightGlobals.ready ||
               replay.Playing || studio.Viewing || FlightDriver.Pause) return;
            var manager=CameraManager.Instance;
            var vessel=FlightGlobals.ActiveVessel;
            if(!manager || !vessel || !vessel.loaded) return;
            viewWarning=null;
            director.Stop();
            try
            {
                if(mode==1)
                {
                    if(!vessel.packed && vehicles!=null && vehicles.SetCabin(true,vehicleError))
                    {
                        UpdateVehicles();
                        return;
                    }
                    if(vessel.GetCrewCount()==0 || !manager.SetCameraIVA()) ViewWarning("当前载具没有可用的驾驶舱。");
                    return;
                }
                if(vehicleCabin)
                {
                    if(vehicles==null || !vehicles.SetCabin(false,vehicleError))
                    {
                        ViewWarning("请先退出当前座舱。");
                        return;
                    }
                    UpdateVehicles();
                }
                if(state.Scene==Internal)
                {
                    manager.SetCameraFlight();
                    SyncView();
                }
                if(mode==2)
                {
                    if(failed || state.Scene!=Flight || !director.StartDrone(state.DroneFollow))
                        ViewWarning("当前相机不可用，请切回外景后重试。");
                    else ScreenMessages.PostScreenMessage(L.T("载具操纵已锁定 · Esc 退出无人机"),3,ScreenMessageStyle.UPPER_CENTER);
                }
            }
            catch(Exception error)
            {
                director.Stop();
                ViewWarning("当前相机不可用，请切回外景后重试。");
                Debug.LogWarning("[ReCam] Camera switch failed. "+error);
            }
        }

        void DrawViewModes(Rect box)
        {
            Backing(box);
            float x=box.x+10,y=box.y+7,w=box.width-20;
            int mode=ViewMode;
            int next=GUI.Toolbar(new Rect(x,y,w,34),mode,L.List(ViewModes));
            if(next!=mode) requestedView=next;
            bool follow=GUI.Toggle(new Rect(x,y+40,w*.53f,27),state.DroneFollow,L.T("跟随飞船"));
            GUI.Label(new Rect(x+w*.53f,y+40,w*.47f,27),
                L.T("移动速度")+"  "+state.DroneSpeed.ToString("0.#")+" m/s",topLabel);
            float current=Mathf.Log(state.DroneSpeed);
            float value=GUI.HorizontalSlider(new Rect(x+2,y+72,w-4,20),current,0,Mathf.Log(500));
            if(follow!=state.DroneFollow || value!=current)
            {
                state.DroneFollow=follow;
                if(value!=current) state.DroneSpeed=Mathf.Clamp(Mathf.Round(Mathf.Exp(value)*10)*.1f,1,500);
                state.Dirty=true;
                lastChange=Time.unscaledTime;
            }
            ViewLabel(new Rect(x,y+92,w,23),L.T("WASD 移动 · Q/E 降升 · 右键拖动视角"));
            string status=viewWarning!=null && Time.unscaledTime<warningUntil ? L.T(viewWarning) :
                mode==2 ? L.T("载具操纵已锁定 · Esc 退出无人机") : L.T("飞行视角")+" · "+L.T(ViewModes[mode]);
            ViewLabel(new Rect(x,y+116,w,24),status);
        }

        void ViewLabel(Rect area,string text)
        {
            int size=topLabel.fontSize;
            var label=new GUIContent(text);
            float width=topLabel.CalcSize(label).x;
            try
            {
                if(width>area.width) topLabel.fontSize=Mathf.Max(10,Mathf.FloorToInt(size*area.width/width));
                GUI.Label(area,label,topLabel);
            }
            finally { topLabel.fontSize=size; }
        }
    }
}
