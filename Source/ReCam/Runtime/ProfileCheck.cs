using System;
using System.Collections.Generic;
using UnityEngine;

namespace ReCam
{
    // Run on request only. Diagnostics never modify the profile that is being inspected.
    internal static class ProfileCheck
    {
        static readonly string[] Curves={"MasterCurve","RedCurve","GreenCurve","BlueCurve","HueVsHueCurve",
            "HueVsSatCurve","SatVsSatCurve","LumVsSatCurve"};
        internal static List<string> Inspect(CamProfile profile,Func<string,Texture> resolve)
        {
            var issues=new List<string>();
            void InspectEffect(CamEffect e,string name)
            {
                var fields=EffectCatalog.Fields(name);
                if(fields.Length==0) { issues.Add("? "+name); return; }
                foreach(var pair in e.Values)
                {
                    EffectField field=null;
                    foreach(var f in fields)
                        if(string.Equals(f.Key,pair.Key,StringComparison.OrdinalIgnoreCase)){ field=f; break; }
                    string tag=name+"."+pair.Key;
                    if(field==null) { issues.Add("? "+tag); continue; }
                    string raw=pair.Value;
                    if(field.Components==0)
                    {
                        if(string.IsNullOrWhiteSpace(raw)) continue;
                        Texture tex=resolve(raw);
                        if(!tex) issues.Add("× "+tag+"  /  "+raw);
                        else if((field.Key=="ExternalLut" || field.Key=="LdrLut") && !TextureSource.ValidLut(tex))
                            issues.Add("× "+tag+"  /  "+tex.width+"×"+tex.height);
                        else if(field.Key!="ExternalLut" && field.Key!="LdrLut" && !(tex is Texture2D)) issues.Add("× "+tag);
                    }
                    else if(field.Options!=null)
                    {
                        if(!Array.Exists(field.Options,x=>string.Equals(x,raw,StringComparison.OrdinalIgnoreCase)))
                            issues.Add("? "+tag+" = "+raw);
                    }
                    else
                    {
                        var parts=ProfileNumbers.Components(raw);
                        bool ok=parts.Length==field.Components || (parts.Length==3 && field.Components==4);
                        foreach(var part in parts) if(!ProfileNumbers.TryFloat(part,out _)) ok=false;
                        if(!ok) issues.Add("× "+tag+" = "+raw);
                    }
                }
                foreach(var pair in e.Curves)
                    if(name!="ColorGrading" || !Array.Exists(Curves,c=>string.Equals(c,pair.Key,StringComparison.OrdinalIgnoreCase)))
                        issues.Add("? "+name+"."+pair.Key);
                foreach(var node in e.Extra) issues.Add("? "+e.Name+"."+node.Name);
            }
            foreach(var mode in new[]{profile.Antialiasing,profile.SecondaryAntialiasing})
                if(Array.IndexOf(EffectCatalog.AntialiasingModes,mode)<0) issues.Add("? AA / "+mode);
            InspectEffect(profile.PrimaryAA,"Antialiasing");
            InspectEffect(profile.SecondaryAA,"Antialiasing");
            foreach(var effect in profile.Effects.Values) if(effect.Enabled) InspectEffect(effect,effect.Name);
            var cg=profile.Get("ColorGrading");
            if(cg!=null && string.Equals(cg.Text("GradingMode"),"External",StringComparison.OrdinalIgnoreCase) && string.IsNullOrWhiteSpace(cg.Text("ExternalLut")))
                issues.Add("× ColorGrading.ExternalLut");
            return issues;
        }
    }
}
