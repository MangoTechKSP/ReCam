using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace ReCam
{
    internal static class Assets
    {
        static AssetBundle bundle;
        static readonly Dictionary<string,Shader> shaders=new Dictionary<string,Shader>();
        static readonly Dictionary<string,Texture> textures=new Dictionary<string,Texture>(StringComparer.OrdinalIgnoreCase);
        static readonly Dictionary<string,Texture> builtin=new Dictionary<string,Texture>(StringComparer.OrdinalIgnoreCase);
        static readonly List<Texture> owned=new List<Texture>();
        internal static void DropTextures()
        {
            foreach(var t in owned) if(t) UnityEngine.Object.Destroy(t);
            owned.Clear(); textures.Clear(); builtin.Clear();
        }
        internal static Shader Find(string name) => shaders[name];
        internal static bool GlintsAvailable { get; private set; }
        internal static bool DropsAvailable { get; private set; }
        internal static bool GlassAvailable { get; private set; }
        static string ShaderBundle(RuntimePlatform platform)
        {
            switch(platform)
            {
                case RuntimePlatform.WindowsPlayer:
                case RuntimePlatform.WindowsEditor: return "recam-windows.bundle";
                case RuntimePlatform.LinuxPlayer:
                case RuntimePlatform.LinuxEditor: return "recam-linux.bundle";
                case RuntimePlatform.OSXPlayer:
                case RuntimePlatform.OSXEditor: return "recam-macos.bundle";
                default: throw new PlatformNotSupportedException("ReCam shaders on "+platform);
            }
        }
        internal static void Init()
        {
            if (bundle) return;
            string file=Path.Combine(Library.ModDir,"Shaders",ShaderBundle(Application.platform));
            bundle=AssetBundle.LoadFromFile(file);
            if (!bundle) throw new IOException("Missing or incompatible ReCam shader bundle "+file);
            try
            {
                foreach(var shader in bundle.LoadAllAssets<Shader>())
                {
                    if (!shader.isSupported)
                    {
                        if (shader.name=="Hidden/ReCam/Glints" || shader.name=="Hidden/ReCam/Drops" || shader.name=="Hidden/ReCam/Glass")
                        {
                            Debug.LogWarning("[ReCam] Unsupported optional shader "+shader.name+" on "+SystemInfo.graphicsDeviceType);
                            continue;
                        }
                        throw new NotSupportedException(shader.name+" on "+SystemInfo.graphicsDeviceType);
                    }
                    shader.hideFlags=HideFlags.DontUnloadUnusedAsset;
                    shaders[shader.name]=shader;
                }
                foreach(string part in new[] { "Grade","Finish","Spatial","Optics" }) Find("Hidden/ReCam/"+part);
                GlintsAvailable=shaders.ContainsKey("Hidden/ReCam/Glints");
                DropsAvailable=shaders.ContainsKey("Hidden/ReCam/Drops");
                GlassAvailable=shaders.ContainsKey("Hidden/ReCam/Glass");
            }
            catch
            {
                shaders.Clear();
                bundle.Unload(true);
                bundle=null;
                throw;
            }
        }

        internal static Texture Lookup(string url)
        {
            if (string.IsNullOrWhiteSpace(url)) return null;
            Texture result;
            if (textures.TryGetValue(url,out result) && (result || ReferenceEquals(result,null))) return result;
            string path=TextureSource.PathFor(url);
            if (path==null) return null;
            try
            {
                if(path.EndsWith(".cube",StringComparison.OrdinalIgnoreCase))
                {
                    result=TextureSource.ReadCube(Path.Combine(KSPUtil.ApplicationRootPath,"GameData"),path);
                    if(result) owned.Add(result);
                }
                else result=GameDatabase.Instance.GetTexture(path,false);
                if(!result && url.TrimStart().StartsWith("BUILTIN:",StringComparison.OrdinalIgnoreCase))
                {
                    if(builtin.Count==0)
                    {
                        foreach(var item in Resources.FindObjectsOfTypeAll<Texture2D>()) if(item) builtin[item.name]=item;
                        foreach(var item in Resources.FindObjectsOfTypeAll<Texture3D>()) if(item) builtin[item.name]=item;
                    }
                    if(!builtin.TryGetValue(url.Trim().Substring(8).Trim(),out result))
                        builtin.TryGetValue(Path.GetFileName(path),out result);
                }
                if (!result) Debug.LogWarning("[ReCam] Texture unavailable: "+url);
            }
            catch(Exception error) { Debug.LogWarning("[ReCam] "+url+" / "+error.Message); result=null; }
            return textures[url]=result;
        }
    }

    // All pass chains are evaluated before KSP draws UI cameras. A secondary only receives AA.
    [DefaultExecutionOrder(30000)]
    public sealed class FrameHook : MonoBehaviour
    {
        SpatialPipeline spatial;
        FinishPipeline finish;
        OpticsController optics;
        Camera cam;
        ReplayController replay;
        ShotAssistant assistant;
        HighlightGlints glints;
        DropletField drops;
        DropletMap moisture;
        CloudProbe probe;
        Vector3 breeze;
        float cloud,nextWeather;
        internal bool WeatherLive { get; private set; }
        void Weather(Library state,bool lens)
        {
            if (!lens || !Assets.DropsAvailable || !state.Droplets || state.Clean)
            {
                drops?.Reset(); state.Clean=false;
                WeatherLive=false;
            }
            else
            {
                if (drops==null) drops=new DropletField();
                if (Time.unscaledTime>=nextWeather)
                {
                    if (probe==null) probe=new CloudProbe();
                    WeatherLive=probe.Sample(cam,out cloud,out breeze);
                    nextWeather=Time.unscaledTime+.12f;
                }
                bool demo=state.MistUntil>Time.unscaledTime;
                float dt=Time.timeScale>0?Mathf.Min(.1f,Time.unscaledDeltaTime):0;
                drops.Step(dt,demo?1:cloud,breeze*state.Wind,state.Water,state.Evaporate,cam.aspect);
            }
            if(drops==null) return;
            if(drops.Count==0 && moisture!=null) { moisture.Dispose(); moisture=null; }
            if(drops.Count>0 && moisture==null) moisture=new DropletMap(Assets.Find("Hidden/ReCam/Drops"));
        }
        int spikes;
        float gain,threshold;
        internal bool Linked => optics!=null && optics.ReAtmoLinked;
        internal bool Mirror => optics!=null && optics.IsReflector;
        internal float Focal => optics?.EffectiveFocalLength??0;
        internal Action<Exception> Failed;
        internal Action<RenderTexture> ToolbarSource;
        bool highQualityShots;
        int renderedFrame=-1;
        static bool GlintScene => HighLogic.LoadedSceneIsFlight || HighLogic.LoadedScene==GameScenes.SPACECENTER;

        internal void Bind(Camera camera,Library state,bool secondary,bool lens,bool atmo,ReplayController recorder,ShotAssistant ai)
        {
            cam=camera;
            highQualityShots=state.HighQualityScreenshots;
            replay=secondary?null:recorder;
            assistant=secondary?null:ai;
            CamProfile profile=state.Applying?state.Profile:null;
            bool highlights=lens && !secondary && GlintScene && Assets.GlintsAvailable && state.Glints && state.GlintGain>0;
            if (lens)
            {
                if (optics==null) optics=new OpticsController(Assets.Find);
                optics.TrackGlintPlume=highlights;
                optics.Update(cam,state.Lens,HighLogic.LoadedSceneIsFlight && ShotDirector.CameraBusy);
            }
            else if (optics!=null) { optics.Dispose(); optics=null; }
            if(!secondary) Weather(state,lens);
            if (spatial==null) spatial=new SpatialPipeline(Assets.Find);
            if(state.Scene==CockpitView.Internal) spatial.ConfigureCockpit(cam,profile);
            else spatial.Configure(cam,profile,secondary,optics!=null && optics.NeedsDepth,lens && state.Lens.DepthOfField,
                lens?state.Lens.SensorWidth:36f);
            spikes=0;
            if (highlights)
            {
                spikes=optics.RayCount;
                gain=state.GlintGain; threshold=state.Threshold;
            }
            if (spikes!=0 && glints==null) glints=new HighlightGlints(Assets.Find);
            if (spikes==0 && glints!=null) { glints.Dispose(); glints=null; }
            if (glints!=null) glints.Target=cam;
            if (!secondary && (profile!=null || spikes!=0 || moisture!=null || (lens && state.Lens.LightResponse)))
            {
                if (finish==null) finish=new FinishPipeline(Assets.Find,Assets.Lookup);
                finish.Configure(profile,state.Revision,Mirror,atmo,state.Applying?state.Sharpen:0,lens?state.Lens:null);
            }
            else if (finish!=null) { finish.Dispose(); finish=null; }
            enabled=spatial.Active || (optics!=null && optics.NeedsRender) || (finish!=null && finish.Active) ||
                glints!=null || moisture!=null || (replay!=null && replay.NeedsFrame) || (assistant!=null && assistant.NeedsFrame);
        }

        void OnRenderImage(RenderTexture source,RenderTexture destination)
        {
            // Unity renders N² additional projections for one supersized screenshot.
            // Those are samples of the same instant, not new video or metering frames.
            bool sample=highQualityShots && renderedFrame==Time.frameCount;
            if(highQualityShots) renderedFrame=Time.frameCount;
            bool sp=spatial!=null && spatial.Active, op=optics!=null && optics.NeedsRender, co=finish!=null && (finish.Active || glints!=null || moisture!=null);
            bool save=replay!=null && replay.NeedsFrame && (!sample || replay.Playing);
            bool preview=!sample && assistant!=null && assistant.NeedsFrame;
            RenderTexture a=null,b=null,frame=source,copy=null;
            try
            {
                RenderTexture output=destination;
                if((preview || save) && (sp || op || co)) output=copy=Make(source);
                if (sp)
                {
                    if (op || co) a=Make(source);
                    spatial.Render(source,a?a:output,sample);
                    frame=a;
                }
                if (op)
                {
                    if (co) b=Make(source);
                    optics.Render(frame,b?b:output);
                    frame=b;
                }
                if(!sample) ToolbarSource?.Invoke(frame?frame:source);
                if (co)
                {
                    Texture stars=glints!=null && GlintScene ? glints.Render(frame,spikes,threshold,gain,
                        Time.frameCount,optics.GlintPlume,optics.GlintPlumeRadius,sample) : null;
                    finish.Render(frame,output,stars,moisture?.Render(drops,cam.aspect),sample,source);
                }
                if (preview) assistant.Capture(copy?copy:source);
                if (save) replay.Render(copy?copy:source,destination);
                else if (copy || (!co && !op && !sp)) Graphics.Blit(copy?copy:source,destination);
            }
            catch(Exception e)
            {
                Graphics.Blit(source,destination);
                Failed?.Invoke(e);
            }
            finally
            {
                if (copy) RenderTexture.ReleaseTemporary(copy);
                if (b) RenderTexture.ReleaseTemporary(b);
                if (a) RenderTexture.ReleaseTemporary(a);
            }
        }

        static RenderTexture Make(RenderTexture src)
        {
            var rt=RenderTexture.GetTemporary(src.width,src.height,0,src.format,
                src.sRGB?RenderTextureReadWrite.sRGB:RenderTextureReadWrite.Linear);
            rt.filterMode=FilterMode.Bilinear;
            rt.wrapMode=TextureWrapMode.Clamp;
            return rt;
        }

        internal void Release()
        {
            enabled=false;
            Failed=null;
            ToolbarSource=null;
            optics?.Dispose(); optics=null;
            spatial?.Dispose(); spatial=null;
            finish?.Dispose(); finish=null;
            glints?.Dispose(); glints=null;
            moisture?.Dispose(); moisture=null;
            assistant=null; replay=null;
        }
        void OnDestroy() { Release(); }
    }
}
