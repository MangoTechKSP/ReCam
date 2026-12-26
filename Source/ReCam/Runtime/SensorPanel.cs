using UnityEngine;

namespace ReCam
{
    public sealed partial class ReCamScene
    {
        bool editFormat, keepGate;
        int sensorRevision;
        string[] formats;

        void FormatControls(CameraSettings c,ref float mm,float aspect,bool passive=false,bool driven=false)
        {
            if(formats==null || L.Revision!=sensorRevision)
            {
                sensorRevision=L.Revision;
                formats=new[]{L.T("全画幅"),"APS-C","M4/3","1″",L.T("手机")+"  1/1.3″",
                    L.T("手机")+"  1/2.55″",L.T("中画幅"),L.T("制冷天文")+"  APS-C"};
            }
            var f=c.Format;
            if(GUILayout.Button(L.T("传感器")+"    "+formats[c.Sensor]+"    "+f.Width.ToString("0.##")+" × "+
                f.Height.ToString("0.##")+" mm    "+(editFormat?"▴":"▾"))) editFormat=!editFormat;
            if(editFormat)
            {
                if(!passive && !driven) keepGate=GUILayout.Toggle(keepGate,L.T("保持视场切换")+"    8–2000 mm");
                int next=GUILayout.SelectionGrid(c.Sensor,formats,2);
                if(next!=c.Sensor && next>=0)
                {
                    float old=c.SensorWidth;
                    c.Sensor=next;
                    if(keepGate && !passive && !driven)
                        mm=Mathf.Clamp(mm*c.SensorWidth/old,8,2000);
                    f=c.Format;
                    editing=""; GUI.FocusControl(null); GUI.changed=true;
                }
                GUILayout.Label(L.T("像元")+"  "+f.Pitch.ToString("0.##")+" μm     ·     "+
                    L.T("读取噪声")+"  "+f.Read.ToString("0.##")+" e⁻",dim);
            }
            float focal=passive && effectiveFocal>0?effectiveFocal:mm;
            GateInfo(focal,aspect,c.SensorWidth);
            c.SensorNoise=GUILayout.Toggle(c.SensorNoise,L.T("传感器噪点"));
            if(!c.SensorNoise) return;
            c.NoiseStrength=Number(L.T("噪点强度"),c.NoiseStrength,0,3,reset:DefaultLens.NoiseStrength);
            c.ChromaNoise=Number(L.T("彩噪比例"),c.ChromaNoise,0,1,reset:DefaultLens.ChromaNoise);
            if(c.Sensor!=7) c.Cooling=GUILayout.Toggle(c.Cooling,L.T("传感器制冷"));
            if(c.Cooling || c.Sensor==7) c.Temperature=Number(L.T("目标温度 °C"),c.Temperature,-40,15,false,true,reset:DefaultLens.Temperature);
            c.Integration=Number(L.T("暗电流计时 s"),c.Integration,0,300,true,reset:DefaultLens.Integration);
            GUILayout.Label(L.T("0 跟随快门，仅估计热噪声")+"    σ ≈ "+Mathf.Sqrt(c.DarkElectrons).ToString("0.###")+" e⁻",dim);
        }

        void GateInfo(float focal,float aspect,float width)
        {
            GUILayout.Label(L.T("水平等效")+"  "+(focal*36/width).ToString("0.##")+" mm    ·    "+
                L.T("垂直视场")+"  "+CameraSettings.VerticalFov(focal,aspect,width).ToString("F2")+"°",dim);
        }
    }
}
