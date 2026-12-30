using System;
using UnityEngine;

namespace ReCam
{
    public sealed class OpticsController : IDisposable
    {
        private static readonly int Lens = Shader.PropertyToID("_Lens");
        private static readonly int FlowTex = Shader.PropertyToID("_FlowTex");
        private static readonly int Air = Shader.PropertyToID("_Air");
        private static readonly int Heat = Shader.PropertyToID("_Heat");
        private static readonly int Capture = Shader.PropertyToID("_Capture");
        private static readonly int FocusTrim = Shader.PropertyToID("_FocusTrim");
        private static readonly int ReplayDepth = Shader.PropertyToID("_ReplayDepth");
        private static readonly int ReplayClipId = Shader.PropertyToID("_ReplayClip");
        private static readonly int Jet = Shader.PropertyToID("_Jet");
        private static readonly int SunSource = Shader.PropertyToID("_Sun");
        private static readonly int Iris = Shader.PropertyToID("_Iris");
        private static readonly int ClipSun = Shader.PropertyToID("_ClipSun");
        private static readonly int FlareScale = Shader.PropertyToID("_FlareScale");

        private CameraStack stack;
        private readonly CameraSettings borrowedLens = new CameraSettings();
        private readonly ReAtmoLink link;
        private readonly StockSun sun = new StockSun();
        private readonly AirPath path = new AirPath();
        private Material material;
        private Texture2D flow;
        private CameraSettings settings;
        private float gain;
        private float diffraction;
        private int noiseSeed;
        private bool hadNoise;
        private Vector4 replayClip;
        internal float FocusMetres => path.Focus;
        private int mask = -1;

        public bool ReAtmoLinked => link.Linked;
        public bool IsReflector => settings != null && settings.IsReflector;
        internal int RayCount => settings?.SpikeCount??0;
        internal bool TrackGlintPlume { get; set; }
        internal Vector4 GlintPlume => path.Jet;
        internal float GlintPlumeRadius => path.PlumeRadius;
        public float EffectiveFocalLength => settings?.FocalLength ?? 0;
        public bool NeedsDepth => material != null && settings != null &&
            (settings.DepthOfField || sun.Visible || path.Heat.x>.1f || path.Air.x>.65f);
        public bool NeedsRender => material != null && settings != null &&
            (NeedsDepth || path.Visible || diffraction>0 || settings.Noisy || !Mathf.Approximately(gain, 1));

        public OpticsController(Func<string, Shader> findShader)
        {
            var shader = findShader("Hidden/ReCam/Optics");
            if (shader != null && shader.isSupported)
            {
                material = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
                material.SetFloat("_LensGamma",QualitySettings.activeColorSpace==ColorSpace.Gamma?1:0);
            }
            else Debug.LogWarning("[ReCam] Optical shader unavailable. Using FOV and ReAtmo integration only.");
            link = new ReAtmoLink();
        }

        public void Update(Camera camera, CameraSettings settings, bool passive = false)
        {
            replayClip=Vector4.zero;
            noiseSeed=Time.frameCount;
            if (passive)
            {
                stack?.Dispose();
                stack = null;
                float physical=Mathf.Abs(camera.projectionMatrix.m00)*settings.SensorWidth*.5f;
                settings=Borrow(settings,physical>0 && !float.IsInfinity(physical)?physical:
                    CameraSettings.FocalFromVerticalFov(camera.fieldOfView,camera.aspect,settings.SensorWidth));
            }
            else
            {
                settings.Clamp();
                if (stack == null) stack = new CameraStack();
                stack.Set(camera, settings.VerticalFov(camera.aspect));
            }
            this.settings = settings;
            link.Update(settings, Time.unscaledTime);
            if (material == null) return;
            Sensor(camera.pixelWidth);
            path.Update(camera, settings, maskPlume: TrackGlintPlume && settings.SpikeCount != 0);
            sun.Prepare(camera, link.AllowFallback);
            if (!NeedsRender) sun.Restore();
        }

        void Sensor(int pixels)
        {
            gain=settings.LinearGain;
            diffraction=settings.AiryRadius(pixels)*.44f;
            if(diffraction<.22f) diffraction=0;
        }
        CameraSettings Borrow(CameraSettings settings,float mm)
        {
                borrowedLens.CopySensor(settings);
                borrowedLens.FocalLength = mm;
                borrowedLens.Aperture = settings.Aperture;
                borrowedLens.ReflectorAt=settings.ReflectorAt;
                borrowedLens.SixAt=settings.SixAt;
                borrowedLens.EightAt=settings.EightAt;
                borrowedLens.SpikeLength=settings.SpikeLength;
                borrowedLens.FlowRate=settings.FlowRate;
                borrowedLens.Exhaust=settings.Exhaust;
                borrowedLens.Turbulence = settings.Turbulence;
                borrowedLens.FocusDistance = settings.FocusDistance;
                borrowedLens.FocusTime = settings.FocusTime;
                borrowedLens.Exposure = settings.Exposure;
                borrowedLens.Iso=settings.Iso;
                borrowedLens.ShutterSpeed=settings.ShutterSpeed;
                borrowedLens.Crosswind=settings.Crosswind;
                borrowedLens.Diffraction=settings.Diffraction;
                borrowedLens.FocusTrim=settings.FocusTrim;
                borrowedLens.FlareStrength = settings.FlareStrength;
                borrowedLens.Lens = settings.Lens;
                borrowedLens.Spikes = settings.Spikes;
                borrowedLens.AutoExposure = settings.AutoExposure;
                borrowedLens.DepthOfField = settings.DepthOfField;
                return borrowedLens;
        }

        // Offline rendering has its own camera and timebase. Never borrow the live flight stack.
        internal void Replay(Camera camera,CameraSettings lens,float mm,float focus,float trim,bool focusEnabled,
            Vector3 target,double seconds,Vector3 jet,Vector3 axis,float thrust)
        {
            settings=Borrow(lens,mm);
            noiseSeed=(int)Math.Round(seconds*6000%16777216);
            settings.DepthOfField=focusEnabled;
            settings.FocusDistance=focus;
            settings.FocusTrim=trim;
            Sensor(camera.pixelWidth);
            path.Update(camera,settings,true,target,seconds,jet,axis,thrust);
            float n=1/Mathf.Max(.0001f,camera.nearClipPlane),f=1/camera.farClipPlane;
            replayClip=SystemInfo.usesReversedZBuffer ? new Vector4(f,n-f,0,0) : new Vector4(n,f-n,0,0);
        }

        public void Render(RenderTexture source, RenderTexture destination)
        {
            try
            {
                if (!NeedsRender)
                {
                    Graphics.Blit(source, destination);
                    return;
                }
                bool air=path.Visible || diffraction>0;
                if(settings.Noisy || hadNoise)
                {
                    SensorNoiseModel.Bind(material,settings,noiseSeed,gain);
                    hadNoise=settings.Noisy;
                }
                int flags = (settings.DepthOfField ? 1 : 0) | (air ? 2 : 0) | (sun.Visible ? 4 : 0);
                if (mask != flags)
                {
                    Keyword("RECAM_DOF", settings.DepthOfField);
                    Keyword("RECAM_AIR", air);
                    Keyword("RECAM_SUN", sun.Visible);
                    mask = flags;
                }
                float coc=settings.DepthOfField?settings.DefocusRadius(path.Focus,source.width):0;
                float trim=settings.DepthOfField?settings.FocusOffsetPixels(source.width):0;
                material.SetVector(Lens, new Vector4(gain, coc,
                    path.Focus, settings.IsReflector ? 1 : 0));
                material.SetVector(FocusTrim,new Vector4(trim,settings.FocalLength*.001f,0,0));
                material.SetVector(ReplayClipId,replayClip);
                if(replayClip.x>0 && NeedsDepth) material.SetTexture(ReplayDepth,source,UnityEngine.Rendering.RenderTextureSubElement.Depth);
                if (air)
                {
                    if (flow == null && path.Visible)
                    {
                        flow = AirPath.CreateField();
                        material.SetTexture(FlowTex, flow);
                    }
                    material.SetVector(Air, path.Air);
                    material.SetVector(Jet, path.Jet);
                    material.SetVector(Heat, path.Heat);
                    float frozen=Seeing.FrozenFraction(path.Air.x,settings.EquivalentFocalLength,source.width,
                        settings.Crosswind,settings.ShutterSpeed);
                    material.SetVector(Capture,new Vector4(NeedsDepth?path.TargetDepth:0,frozen,diffraction,1));
                }
                if (sun.Visible)
                {
                    material.SetVector(SunSource, sun.Source);
                    material.SetFloat(FlareScale, settings.FlareStrength);
                    material.SetFloat(ClipSun, 1);
                    material.SetVector(Iris, new Vector4(settings.SpikeCount, settings.SpikeGain * 0.76f,
                        settings.SpikeLengthScale * 0.29f, 12f * Mathf.Deg2Rad));
                }
                bool wide=settings.DepthOfField && (Mathf.Abs(coc+trim)>3.5f ||
                    (path.TargetDepth>.1f && Mathf.Abs(coc*(1-path.Focus/path.TargetDepth)+trim*(1-settings.FocalLength*.001f/path.TargetDepth))>3.5f));
                LensSampling.Blit(source,destination,material,wide);
            }
            finally { sun.Restore(); }
        }

        private void Keyword(string name, bool enabled)
        {
            if (enabled) material.EnableKeyword(name);
            else material.DisableKeyword(name);
        }

        public void Dispose()
        {
            sun.Restore();
            stack?.Dispose();
            stack = null;
            link.Dispose();
            if (material != null) UnityEngine.Object.Destroy(material);
            if (flow != null) UnityEngine.Object.Destroy(flow);
            material = null;
            flow = null;
            settings = null;
        }
    }
}
