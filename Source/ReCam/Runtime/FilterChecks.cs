using System.Collections.Generic;
using UnityEngine;

namespace ReCam
{
    public sealed partial class ReCamScene
    {
        readonly List<int> flagged=new List<int>();
        readonly List<string> details=new List<string>();
        int checkedCount,checkRevision=-1;
        bool checking,results;
        void FilterTick()
        {
            if(state.Compare && (!Application.isFocused || !Input.GetMouseButton(0) || !visible || hidden || options ||
                page!=0 || !state.Filter || selecting || studio.Exposing)) state.Compare=false;
            if(!checking || studio.Exposing) return;
            if(checkRevision!=state.Revision) { checking=results=false; return; }
            var p=state.Profiles[checkedCount];
            var issues=ProfileCheck.Inspect(p,Assets.Lookup);
            if(issues.Count>0)
            {
                string summary=string.Join("\n",issues);
                flagged.Add(checkedCount);
                details.Add(summary);
                Debug.LogWarning("[ReCam] "+p.Name+"\n"+summary);
            }
            if(++checkedCount>=state.Profiles.Count) checking=false;
        }
        void FilterChecks()
        {
            GUILayout.BeginHorizontal();
            if(!state.Filter)
            {
                if(GUILayout.Button(L.T("启用滤镜预览"))) { state.Filter=true; state.Mark(); }
            }
            else if(studio.Viewing && studio.Hdr) GUILayout.Label(L.T("HDR 重拍跳过调色"),dim);
            else
            {
                bool pressed=GUILayout.RepeatButton(L.T("按住对比原图"));
                if(Event.current.type==EventType.Repaint) state.Compare=pressed;
            }
            if(GUILayout.Button(L.T(results?"收起检查":"检查全部预设")))
            {
                if(results) checking=results=false;
                else
                {
                    flagged.Clear(); details.Clear();
                    checkedCount=0; checkRevision=state.Revision; checking=results=true;
                }
            }
            GUILayout.EndHorizontal();
            if(!results) return;
            GUILayout.Label(L.T("已检查")+"  "+checkedCount+" / "+state.Profiles.Count+"    "+
                L.T("需核对")+"  "+flagged.Count,caption);
            if(flagged.Count>0) GUILayout.Label(L.T("× 缺失或无效    ? 未识别"),dim);
            for(int i=0;i<flagged.Count;i++)
            {
                int n=flagged[i];
                if(GUILayout.Button(state.Profiles[n].Name))
                {
                    state.Select(n); ResetPage(); checking=results=false;
                }
                GUILayout.Label(details[i],dim);
            }
            if(!checking && checkRevision!=state.Revision) results=false;
        }
    }
}
