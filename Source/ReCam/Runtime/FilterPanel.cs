using System;
using System.Globalization;
using UnityEngine;

namespace ReCam
{
    public sealed partial class ReCamScene
    {
        void Filters()
        {
            var p=state.Profile;
            GUILayout.BeginHorizontal();
            if(GUILayout.Button("‹",GUILayout.Width(32))) { state.Select(state.Index-1); ResetPage(); }
            if(GUILayout.Button(p.Name+"   ▾")) { selecting=!selecting; scroll=Vector2.zero; }
            if(GUILayout.Button("›",GUILayout.Width(32))) { state.Select(state.Index+1); ResetPage(); }
            GUILayout.EndHorizontal();
            if(selecting)
            {
                search=GUILayout.TextField(search);
                for(int i=0;i<state.Profiles.Count;i++)
                {
                    var name=state.Profiles[i].Name;
                    if(name.IndexOf(search,StringComparison.OrdinalIgnoreCase)>=0 && GUILayout.Button(name))
                    { state.Select(i); ResetPage(); }
                }
                return;
            }
            GUILayout.Label(L.T("当前场景   ")+L.T(state.Scene)+"    "+(state.Index+1)+" / "+state.Profiles.Count,dim);
            if(state.Scene==Internal) GUILayout.Label(L.T("舱内仅对合成画面抗锯齿。TAA 改用 SMAA，暂停景深、环境光遮蔽、屏幕空间反射和运动模糊。"),caption);
            FilterChecks();
            if(state.Scene==Editor) GUILayout.Label(L.T("编辑器内已关闭 HDR，其他场景沿用预设。"),caption);
            else
            {
                bool hdr=GUILayout.Toggle(p.Hdr,L.T("HDR 高动态范围"));
                if (hdr!=p.Hdr) { p.Hdr=hdr; state.Mark(true); }
            }
            float s=Number(L.T("自适应锐化"),state.Sharpen,0,1.5f);
            if(s!=state.Sharpen) { state.Sharpen=s; state.Mark(); }
            GUILayout.BeginHorizontal();
            if (GUILayout.Button(secondAA?L.T("副相机"):L.T("主相机"),GUILayout.Width(77))) secondAA=!secondAA;
            string method=secondAA?p.SecondaryAntialiasing:p.Antialiasing;
            int mode=Math.Max(0,Array.IndexOf(EffectCatalog.AntialiasingModes,method));
            int next=GUILayout.Toolbar(mode,L.List(Modes));
            if(next!=mode)
            {
                if(secondAA) p.SecondaryAntialiasing=EffectCatalog.AntialiasingModes[next];
                else p.Antialiasing=EffectCatalog.AntialiasingModes[next];
                state.Mark(true);
            }
            if(GUILayout.Button(L.T("参数"),GUILayout.Width(52))) showAA=!showAA;
            GUILayout.EndHorizontal();
            if(showAA) Fields(secondAA?p.SecondaryAA:p.PrimaryAA,"Antialiasing",mode);
            GUILayout.Space(7);
            for(int i=0;i<EffectCatalog.Names.Length;i++)
            {
                string name=EffectCatalog.Names[i];
                var active=p.Get(name);
                GUILayout.BeginHorizontal();
                bool on=GUILayout.Toggle(active!=null,"",GUILayout.Width(36),GUILayout.Height(29));
                if(on!=(active!=null))
                {
                    if(on) { active=p.Ensure(name); effect=i; }
                    else { active.Enabled=false; active=null; }
                    state.Mark(true);
                }
                if(GUILayout.Button((effect==i?"−  ":"+  ")+L.T(Labels[i])+"    "+name))
                {
                    effect=effect==i?-1:i;
                    editing="";
                }
                GUILayout.EndHorizontal();
                if(effect!=i) continue;
                if(active==null) { GUILayout.Label(L.T("勾选左侧开关以启用此效果。"),dim); continue; }
                if(name=="Scattering" && reAtmo) GUILayout.Label(L.T("检测到 ReAtmo，跳过额外的天空散射。"),dim);
                if(name=="ChromaticAberration" && LensActive && state.Lens.IsReflector) GUILayout.Label(L.T("反射镜模式暂停色差。"),dim);
                Fields(active,name);
            }
            if(GUILayout.Button(L.T("还原当前预设"))) { state.Reset(); ResetPage(); }
        }

        void Fields(CamEffect e,string name,int mode=-1)
        {
            CamEffect original;
            if(name=="Antialiasing") original=secondAA?state.Original.SecondaryAA:state.Original.PrimaryAA;
            else state.Original.Effects.TryGetValue(name,out original);
            foreach(var f in EffectCatalog.Fields(name))
            {
                if(mode>=0 && (mode==0 || !f.Label.StartsWith(Modes[mode],StringComparison.Ordinal))) continue;
                string old=e.Text(f.Key,f.DefaultText);
                string value=old;
                if (f.Options!=null || f.Components==0)
                {
                    string[] list=f.Options??ProfileLoader.Textures(name,f.Key);
                    string display=L.T(old);
                    if(f.Components==0) display=old.Length==0?L.T("无"):old.Substring(old.LastIndexOf('/')+1);
                    GUILayout.BeginHorizontal();
                    GUILayout.Label(L.T(f.Label),caption,GUILayout.Width(149));
                    if(GUILayout.Button(display))
                    {
                        int n=Array.FindIndex(list,x=>string.Equals(old,x,StringComparison.OrdinalIgnoreCase))+1;
                        if(n>=list.Length) value=f.Components==0?"":list[0];
                        else value=list[n];
                    }
                    GUILayout.EndHorizontal();
                    if(f.Components==0) value=GUILayout.TextField(value,250);
                }
                else if(f.Components>1)
                {
                    string[] items=ProfileNumbers.Components(old);
                    var defaults=ProfileNumbers.Components(original?.Text(f.Key,f.DefaultText)??f.DefaultText);
                    if(defaults.Length!=f.Components) defaults=ProfileNumbers.Components(f.DefaultText);
                    if(items.Length!=f.Components) items=ProfileNumbers.Components(f.DefaultText);
                    bool changed=false;
                    for(int j=0;j<items.Length;j++)
                    {
                        float item;
                        if(!ProfileNumbers.TryFloat(items[j],out item)) item=0;
                        float reset;
                        if(!ProfileNumbers.TryFloat(defaults[j],out reset)) reset=f.Default;
                        float edited=Number(L.T(f.Label)+" / "+(items.Length==2?"XY":"RGBA")[j],item,f.Min,f.Max,reset:reset);
                        if(item!=edited) { items[j]=Library.Format(edited); changed=true; }
                    }
                    if(changed) value=string.Join(",",items);
                }
                else
                {
                    float item=e.Float(f.Key,f.Default);
                    float edited=Number(L.T(f.Label),item,f.Min,f.Max,f.Max>500,f.Integer,original?.Float(f.Key,f.Default)??f.Default);
                    if(item!=edited) value=Library.Format(edited);
                }
                if(old!=value) { e.Set(f.Key,value); state.Mark(true); }
            }
        }
    }
}
