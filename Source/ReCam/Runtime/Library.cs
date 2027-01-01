using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using UnityEngine;

namespace ReCam
{
    internal sealed class Library
    {
        internal static string ModDir => Files.ModDir;
        static string Data => Files.Data;
        static string PathName => Files.PathName;
        static class Files
        {
            internal static readonly string ModDir=Path.Combine(KSPUtil.ApplicationRootPath,"GameData","ReCam");
            internal static readonly string Data=Path.Combine(ModDir,"PluginData");
            internal static readonly string PathName=Path.Combine(Data,"ReCam.cfg");
        }
        internal CameraSettings Lens=new CameraSettings();
        internal readonly Dictionary<string,string> Scenes=new Dictionary<string,string>();
        internal List<CamProfile> Profiles;
        readonly Dictionary<string,CamProfile> edits=new Dictionary<string,CamProfile>();
        readonly Dictionary<string,CamProfile> originals=new Dictionary<string,CamProfile>();
        internal bool Filter,Camera,ExternalFlares;
        internal bool DroneFollow=true;
        internal float DroneSpeed=10;
        internal bool Compare=false;
        internal bool Applying => Filter && !Compare;
        internal bool Droplets=true;
        internal bool Clean;
        internal float MistUntil;
        internal float Water=1,Wind=1,Evaporate=12;
        internal int Language = 2; // English for new installs. Zero still means follow KSP.
        internal bool TopBar=true,RecordSound=true;
        internal bool HighQualityScreenshots;
        internal int CpuWorkers;
        internal int TopItems=31;
        internal float TopLineY=216,TopHintHeight=96,TopDuration=.36f,TopScale=1;
        internal float TopBounce=.32f;
        internal bool TopGlass=true;
        internal float GlassStrength=.8f;
        internal void Localize() => L.Set(Language,KSP.Localization.Localizer.CurrentLanguage,Path.Combine(Data,"Languages"));
        internal float Sharpen;
        internal int Revision,Index;
        internal string Scene;
        internal CamProfile Profile => Profiles[Index];
        internal CamProfile Original => originals[Profile.Name];
        internal string Notice;
        internal bool Dirty;

        public Library(bool tufx) : this(tufx,ProfileLoader.Load(),null)
        {
            L.Discover(Path.Combine(Data,"Languages"));
            try
            {
                if (File.Exists(PathName)) Load(ConfigNode.Load(PathName)?.GetNode("RECAM_STATE"));
            }
            catch(Exception e) { Debug.LogWarning("[ReCam] Settings load: "+e); }
            Localize();
            Debug.Log("[ReCam] Profiles "+Profiles.Count+"; TUFX runtime "+tufx);
        }

        internal Library(bool tufx,List<CamProfile> profiles,ConfigNode saved)
        {
            Filter=!tufx;
            Profiles=profiles;
            if (Profiles.Count==0) Profiles.Add(new CamProfile { Name="ReCam Clear" });
            foreach(var p in Profiles) originals[p.Name]=p.Clone();
            Load(saved);
        }

        void Load(ConfigNode root)
        {
            if (root==null) return;
            var v=new CamEffect();
            foreach(ConfigNode.Value item in root.values) v.Set(item.name,item.value);
            Filter=v.Bool("filter",Filter);
            Camera=v.Bool("camera");
            DroneFollow=v.Bool("droneFollow",true);
            DroneSpeed=Mathf.Clamp(v.Float("droneSpeed",10),1,500);
            Language=L.Resolve((int)v.Float("language", Language),v.Text("languageCode"));
            TopBar=v.Bool("topBar",true);
            RecordSound=v.Bool("recordSound",true);
            HighQualityScreenshots=v.Bool("highQualityScreenshots");
            CpuWorkers=Mathf.Clamp((int)v.Float("cpuWorkers",0),0,4);
            TopItems=Mathf.Clamp((int)v.Float("topItems",31),0,31);
            // Preserve the requested position across resolution changes. The
            // live layout reserves room for the quick lens panel on each screen.
            TopLineY=Mathf.Clamp(v.Float("topLineY",216),32,16384);
            TopHintHeight=Mathf.Clamp(v.Float("topHintHeight",96),48,200);
            TopDuration=Mathf.Clamp(v.Float("topDuration",.36f),.12f,.85f);
            TopScale=Mathf.Clamp(v.Float("topScale",1),.75f,1.5f);
            TopBounce=Mathf.Clamp01(v.Float("topBounce",.32f));
            TopGlass=v.Bool("topGlass",true);
            GlassStrength=Mathf.Clamp01(v.Float("glassStrength",.8f));
            Droplets=v.Bool("droplets",true);
            Water=Mathf.Clamp(v.Float("water",1),.1f,3);
            Wind=Mathf.Clamp(v.Float("wind",1),0,3);
            Evaporate=Mathf.Clamp(v.Float("evaporate",12),1,60);
            Lens.ReflectorAt=v.Float("mirrorAt",100);
            Lens.SpikeLength=v.Float("spikeLength",1);
            Lens.SixAt=v.Float("sixAt",3.5f);
            Lens.EightAt=v.Float("eightAt",8);
            Lens.Exhaust=v.Float("exhaust",1);
            Lens.FlowRate=v.Float("flowRate",1);
            Sharpen=Mathf.Clamp(v.Float("sharpness"),0,1.5f);
            Lens.FocalLength=v.Float("mm",50);
            Lens.Aperture=v.Float("fStop",5.6f);
            Lens.Turbulence=v.Float("turbulence",1);
            Lens.FocusDistance=v.Float("focus");
            Lens.FocusTime=v.Float("focusTime",Lens.FocusTime);
            Lens.BrightTime=v.Float("brightTime",Lens.BrightTime);
            Lens.DarkTime=v.Float("darkTime",Lens.DarkTime);
            Lens.FocusTrim=v.Float("focusTrim");
            Lens.Exposure=v.Float("ev");
            Lens.ShutterSpeed=v.Float("shutterSpeed",500);
            Lens.Iso=v.Float("iso",100);
            Lens.Sensor=(int)v.Float("sensor");
            Lens.SensorNoise=v.Bool("sensorNoise");
            Lens.NoiseStrength=v.Float("noiseStrength",1);
            Lens.ChromaNoise=v.Float("chromaNoise",.3f);
            Lens.Cooling=v.Bool("cooling");
            Lens.Temperature=v.Float("temperature",-15);
            Lens.Integration=v.Float("integration");
            Lens.Crosswind=v.Float("crosswind",6);
            Lens.Diffraction=v.Bool("diffraction",true);
            Lens.FlareStrength=v.Float("flare",1);
            Lens.Streaks=v.Float("streaks",Lens.Streaks);
            Lens.Halos=v.Float("halos",Lens.Halos);
            Lens.Ghosts=v.Float("ghosts",Lens.Ghosts);
            Lens.FlareThreshold=v.Float("flareThreshold",Lens.FlareThreshold);
            Lens.StreakLength=v.Float("streakLength",Lens.StreakLength);
            Lens.Lens=(int)v.Float("lens");
            Lens.Spikes=(int)v.Float("spikes",-1);
            Lens.AutoExposure=v.Bool("compensate",true);
            Lens.DepthOfField=v.Bool("dof");
            Lens.Clamp();
            var scenes=root.GetNode("SCENES");
            if (scenes!=null) foreach(ConfigNode.Value item in scenes.values) Scenes[item.name]=item.value;
            foreach(ConfigNode child in root.GetNodes("EDIT"))
            {
                var p=ProfileLoader.Parse(child);
                if(p==null) continue;
                int i=Find(p.Name);
                if(i>=0) { Profiles[i]=p; edits[p.Name]=p; }
            }
        }
        int Find(string name)
        {
            for(int i=0;i<Profiles.Count;i++)
                if (string.Equals(Profiles[i].Name,name,StringComparison.OrdinalIgnoreCase)) return i;
            return -1;
        }
        public void Switch(string key)
        {
            Scene=key;
            string name;
            if (!Scenes.TryGetValue(key,out name)) ProfileLoader.SceneProfiles.TryGetValue(key,out name);
            Index=Find(name);
            if (Index<0) Index=Math.Max(0,Find("ReCam Daylight"));
            Revision++;
        }

        public void Select(int index)
        {
            Index=(index+Profiles.Count)%Profiles.Count;
            Scenes[Scene]=Profile.Name;
            Mark();
        }

        public void Mark(bool edit=false)
        {
            if (edit) edits[Profile.Name]=Profile;
            Dirty=true;
            Revision++;
        }

        public void Reset()
        {
            edits.Remove(Profile.Name);
            Profiles[Index]=originals[Profile.Name].Clone();
            Mark();
        }

        internal ConfigNode Snapshot()
        {
            var root=new ConfigNode();
            var n=root.AddNode("RECAM_STATE");
            n.AddValue("filter",Filter); n.AddValue("camera",Camera);
            n.AddValue("droneFollow",DroneFollow); n.AddValue("droneSpeed",Format(DroneSpeed));
            n.AddValue("language",Language);
            if(Language!=0) n.AddValue("languageCode",L.CodeFor(Language));
            n.AddValue("recordSound",RecordSound); n.AddValue("cpuWorkers",CpuWorkers);
            n.AddValue("highQualityScreenshots",HighQualityScreenshots);
            n.AddValue("topBar",TopBar); n.AddValue("topItems",TopItems);
            n.AddValue("topLineY",Format(TopLineY));
            n.AddValue("topHintHeight",Format(TopHintHeight)); n.AddValue("topDuration",Format(TopDuration));
            n.AddValue("topScale",Format(TopScale));
            n.AddValue("topBounce",Format(TopBounce));
            n.AddValue("topGlass",TopGlass);
            n.AddValue("glassStrength",Format(GlassStrength));
            n.AddValue("droplets",Droplets); n.AddValue("water",Format(Water));
            n.AddValue("wind",Format(Wind)); n.AddValue("evaporate",Format(Evaporate));
            n.AddValue("mirrorAt",Format(Lens.ReflectorAt)); n.AddValue("spikeLength",Format(Lens.SpikeLength));
            n.AddValue("sixAt",Format(Lens.SixAt)); n.AddValue("eightAt",Format(Lens.EightAt));
            n.AddValue("exhaust",Format(Lens.Exhaust)); n.AddValue("flowRate",Format(Lens.FlowRate));
            n.AddValue("sharpness",Format(Sharpen)); n.AddValue("mm",Format(Lens.FocalLength));
            n.AddValue("fStop",Format(Lens.Aperture)); n.AddValue("turbulence",Format(Lens.Turbulence));
            n.AddValue("focus",Format(Lens.FocusDistance)); n.AddValue("ev",Format(Lens.Exposure));
            n.AddValue("focusTime",Format(Lens.FocusTime));
            n.AddValue("brightTime",Format(Lens.BrightTime));
            n.AddValue("darkTime",Format(Lens.DarkTime));
            n.AddValue("focusTrim",Format(Lens.FocusTrim));
            n.AddValue("shutterSpeed",Format(Lens.ShutterSpeed)); n.AddValue("iso",Format(Lens.Iso));
            n.AddValue("sensor",Lens.Sensor); n.AddValue("sensorNoise",Lens.SensorNoise);
            n.AddValue("noiseStrength",Format(Lens.NoiseStrength)); n.AddValue("chromaNoise",Format(Lens.ChromaNoise));
            n.AddValue("cooling",Lens.Cooling); n.AddValue("temperature",Format(Lens.Temperature));
            n.AddValue("integration",Format(Lens.Integration));
            n.AddValue("crosswind",Format(Lens.Crosswind)); n.AddValue("diffraction",Lens.Diffraction);
            n.AddValue("flare",Format(Lens.FlareStrength)); n.AddValue("lens",Lens.Lens);
            n.AddValue("streaks",Format(Lens.Streaks));
            n.AddValue("halos",Format(Lens.Halos));
            n.AddValue("ghosts",Format(Lens.Ghosts));
            n.AddValue("flareThreshold",Format(Lens.FlareThreshold));
            n.AddValue("streakLength",Format(Lens.StreakLength));
            n.AddValue("spikes",Lens.Spikes); n.AddValue("compensate",Lens.AutoExposure);
            n.AddValue("dof",Lens.DepthOfField);
            var scenes=n.AddNode("SCENES");
            foreach(var pair in Scenes) scenes.AddValue(pair.Key,pair.Value);
            foreach(var edit in edits.Values) n.AddNode(edit.ToNode("EDIT"));
            return root;
        }

        internal void Save()
        {
            try
            {
                var root=Snapshot();
                Directory.CreateDirectory(Data);
                string tmp=PathName+".tmp";
                root.Save(tmp);
                if (File.Exists(PathName)) File.Replace(tmp,PathName,null);
                else File.Move(tmp,PathName);
                Dirty=false;
                Notice="已保存至 ReCam / PluginData";
            }
            catch(Exception e) { Notice="保存失败，请查看 KSP.log"; Debug.LogError("[ReCam] Save: "+e); }
        }

        internal void Export()
        {
            try
            {
                Directory.CreateDirectory(Data);
                var root=new ConfigNode();
                root.AddNode(Profile.ToNode());
                var name="TUFX-"+DateTime.Now.ToString("yyyyMMdd-HHmmss-fff",CultureInfo.InvariantCulture)+".cfg";
                root.Save(Path.Combine(Data,name));
                Notice="已导出 PluginData / "+name;
            }
            catch(Exception e) { Notice="导出失败，请查看 KSP.log"; Debug.LogError("[ReCam] Export: "+e); }
        }
        internal static string Format(float f)=>f.ToString("R",CultureInfo.InvariantCulture);
    }
}
