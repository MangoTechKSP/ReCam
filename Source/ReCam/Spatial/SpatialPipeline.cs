using System;
using UnityEngine;
using UnityEngine.Rendering;
using AA = ReCam.SpatialMath.AA;
using static ReCam.SpatialMath;

namespace ReCam
{
    /// <summary>One pipeline per camera, before optical and colour transforms.</summary>
    public sealed class SpatialPipeline : IDisposable
    {
        private const string ShaderName = "Hidden/ReCam/Spatial";
        private static class Id
        {
            internal static readonly int Scene = Shader.PropertyToID("_Scene");
            internal static readonly int View = Shader.PropertyToID("_View");
            internal static readonly int Principal = Shader.PropertyToID("_Principal");
            internal static readonly int Ortho = Shader.PropertyToID("_Ortho");
            internal static readonly int Shutter = Shader.PropertyToID("_Shutter");
            internal static readonly int Fast = Shader.PropertyToID("_Fast");
            internal static readonly int AO = Shader.PropertyToID("_AO");
            internal static readonly int AOShape = Shader.PropertyToID("_AOShape");
            internal static readonly int AOTint = Shader.PropertyToID("_AOTint");
            internal static readonly int AOTolerance = Shader.PropertyToID("_AOTolerance");
            internal static readonly int Mask = Shader.PropertyToID("_Mask");
            internal static readonly int MaskSize = Shader.PropertyToID("_MaskSize");
            internal static readonly int Ray = Shader.PropertyToID("_Ray");
            internal static readonly int Reflection = Shader.PropertyToID("_Reflection");
            internal static readonly int Smoothness = Shader.PropertyToID("_Smoothness");
            internal static readonly int Lens = Shader.PropertyToID("_Lens");
            internal static readonly int Morph = Shader.PropertyToID("_Morph");
            internal static readonly int History = Shader.PropertyToID("_History");
            internal static readonly int Temporal = Shader.PropertyToID("_Temporal");
            internal static readonly int Phase = Shader.PropertyToID("_Phase");
        }

        private enum Pass
        {
            Obscurance, ApplyObscurance, Reflection, ApplyReflection, Lens, Shutter,
            Fast, Edges, Weights, Neighbours, Temporal, Smoothness
        }

        private readonly Func<string, Shader> findShader;
        private Camera camera;
        private Material material;
        private CamProfile profile;
        private CamEffect ao, lens, shutter, reflection, aaSettings;
        private AA aa;
        private int ownedFlags, depthRequest;
        private int lastFrame = -1;
        private Vector4 lastProjection;
        private bool lastOrtho;
        private Quaternion lastRotation;
        private Vector3 lastOrigin;
        private CommandBuffer capture;
        private RenderTexture smoothness;
        private RenderTexture history, nextHistory;
        private RenderTexture source, scene, destination;
        private int pending;
        private bool attempted, wasSecondary;
        public bool Active { get; private set; }
        float gateScale=1;

        public SpatialPipeline(Func<string, Shader> findShader)
        {
            this.findShader = findShader ?? throw new ArgumentNullException(nameof(findShader));
        }

        public void Configure(Camera camera, CamProfile profile, bool secondary, bool opticsDepth = false,
            bool opticalDefocus = false, float gateWidth = 36)
        {
            Configure(camera, profile, secondary, opticsDepth, opticalDefocus, gateWidth, false);
        }

        // The cabin and the world behind its windows have different depth and motion spaces.
        // Filter the combined color image once without requesting either camera's buffers.
        internal void ConfigureCockpit(Camera camera, CamProfile profile)
        {
            Configure(camera, profile, false, false, false, 36, true);
        }

        private void Configure(Camera camera, CamProfile profile, bool secondary, bool opticsDepth,
            bool opticalDefocus, float gateWidth, bool cockpit)
        {
            gateScale=gateWidth/36f;
            if (camera != this.camera || camera == null)
            {
                Detach();
                this.camera = camera;
            }

            if (this.profile != profile || wasSecondary != secondary)
            {
                ReleaseHistory();
                lastFrame = -1;
                this.profile = profile;
                wasSecondary = secondary;
            }

            CamProfile main = secondary || cockpit ? null : profile;
            ao = main?.Get("AmbientOcclusion");
            if (ao != null && ao.Float("Intensity", .5f) <= 0) ao = null;
            // Camera mode has its own focus tracking, aperture and reflector bokeh.
            lens = opticalDefocus ? null : main?.Get("DepthOfField");
            reflection = main?.Get("ScreenSpaceReflections");
            bool vectors = !cockpit && SystemInfo.supportsMotionVectors;
            shutter = vectors ? main?.Get("MotionBlur") : null;
            if (shutter != null && shutter.Float("ShutterAngle", DefaultShutter) <= 0) shutter = null;
            aaSettings = secondary ? profile?.SecondaryAA : profile?.PrimaryAA;
            aa = ResolveAA(secondary ? profile?.SecondaryAntialiasing : profile?.Antialiasing, vectors);
            Active = camera != null && (ao != null || lens != null || reflection != null || shutter != null || aa != AA.None);
            if (Active && !attempted)
            {
                Shader shader = findShader(ShaderName);
                if (shader != null && shader.isSupported)
                    material = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
                else
                    Debug.LogWarning("[ReCam] Spatial shader unavailable. Depth effects and AA disabled.");
                attempted = true;
            }
            Active &= material != null;
            if (!Active) lastFrame = -1;

            if (!Active || aa != AA.Temporal) ReleaseHistory();
            bool velocity = Active && (shutter != null || aa == AA.Temporal);
            bool depth = opticsDepth || opticalDefocus || velocity || (Active && (ao != null || lens != null || reflection != null));
            SetDepth((depth ? DepthTextureMode.Depth : 0) | (velocity ? DepthTextureMode.MotionVectors : 0));
            if (Active && reflection != null && camera.actualRenderingPath == RenderingPath.DeferredShading)
                SetupSmoothness();
            else
                ReleaseSmoothness();
        }

        private void SetDepth(DepthTextureMode requested)
        {
            int flags = camera == null ? 0 : (int)requested;
            if (depthRequest == 0 && flags != 0) Camera.onPreRender += EnsureDepth;
            if (depthRequest != 0 && flags == 0) Camera.onPreRender -= EnsureDepth;
            depthRequest = flags;
            if (camera != null) EnsureDepth(camera);
        }

        // Scaled-space depth may be released in OnPreCull as the map closes.
        private void EnsureDepth(Camera target)
        {
            if (target != camera) return;
            int before = (int)target.depthTextureMode;
            int after = UpdateFlags(before, depthRequest, ref ownedFlags);
            if (before != after) target.depthTextureMode = (DepthTextureMode)after;
        }

        // The deferred G-buffer is transient. Capture only smoothness before Unity reuses it.
        private void SetupSmoothness()
        {
            int w = Mathf.Max(camera.pixelWidth, 1), h = Mathf.Max(camera.pixelHeight, 1);
            if (smoothness != null && smoothness.IsCreated() && smoothness.width == w && smoothness.height == h) return;
            ReleaseSmoothness();
            var format = SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.R8)
                ? RenderTextureFormat.R8 : RenderTextureFormat.ARGB32;
            smoothness = NewTarget(w, h, format, RenderTextureReadWrite.Linear, "ReCam Deferred Smoothness");
            capture = new CommandBuffer { name = "ReCam SSR material capture" };
            capture.Blit(BuiltinRenderTextureType.GBuffer1, smoothness, material, (int)Pass.Smoothness);
            camera.AddCommandBuffer(CameraEvent.AfterGBuffer, capture);
        }

        private void ReleaseSmoothness()
        {
            if (capture == null) return;
            if (camera != null) camera.RemoveCommandBuffer(CameraEvent.AfterGBuffer, capture);
            capture.Release();
            capture = null;
            ReleaseTarget(ref smoothness);
        }

        private static RenderTexture NewTarget(int w, int h, RenderTextureFormat format, RenderTextureReadWrite rw, string name)
        {
            var target = new RenderTexture(w, h, 0, format, rw)
            {
                name = name, hideFlags = HideFlags.HideAndDontSave,
                filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp
            };
            target.Create();
            return target;
        }

        private static void ReleaseTarget(ref RenderTexture buffer)
        {
            if (buffer != null)
            {
                buffer.Release();
                DestroyOwned(buffer);
            }
            buffer = null;
        }

        private static void DestroyOwned(UnityEngine.Object value)
        {
            if (Application.isPlaying) UnityEngine.Object.Destroy(value);
            else UnityEngine.Object.DestroyImmediate(value);
        }

        private void ReleaseHistory()
        {
            ReleaseTarget(ref history);
            ReleaseTarget(ref nextHistory);
        }

        private static RenderTexture Temporary(int w, int h, RenderTextureFormat format, bool linear)
        {
            var result = RenderTexture.GetTemporary(w, h, 0, format, linear ? RenderTextureReadWrite.Linear : RenderTextureReadWrite.Default);
            result.filterMode = FilterMode.Bilinear;
            result.wrapMode = TextureWrapMode.Clamp;
            return result;
        }

        private void FreeScene()
        {
            if (scene != null && scene != source && scene != history && scene != nextHistory && scene != destination)
                RenderTexture.ReleaseTemporary(scene);
            scene = null;
        }

        // _MainTex stays bound to the original source through every pass. Its texel sign encodes
        // how Unity resolved MSAA relative to the global camera depth and motion-vector textures.
        private void Draw(Pass pass, RenderTexture target)
        {
            material.SetTexture(Id.Scene, scene);
            Graphics.Blit(source, target, material, (int)pass);
        }

        private void Step(Pass pass)
        {
            bool final = --pending == 0;
            var target = final ? destination : Temporary(source.width, source.height, source.format, !source.sRGB);
            try
            {
                Draw(pass, target);
                FreeScene();
                scene = target;
            }
            catch
            {
                if (!final) RenderTexture.ReleaseTemporary(target);
                throw;
            }
        }

        public void Render(RenderTexture input, RenderTexture output, bool stillSample=false)
        {
            if (!Active || camera == null || material == null)
            {
                Graphics.Blit(input, output);
                return;
            }

            source = scene = input;
            destination = output;
            try
            {
                int width = input.width, height = input.height;
                if ((aa == AA.Fast || aa == AA.Morphological) && ao == null && lens == null &&
                    shutter == null && reflection == null)
                {
                    // Common case on secondary cameras. No transform, projection or frame history needed.
                    pending = 1;
                    SpatialAA(width, height);
                    lastFrame = -1;
                    return;
                }
                var projection = camera.projectionMatrix;
                material.SetVector(Id.View, new Vector4(2f / Mathf.Max(.0001f, Mathf.Abs(projection.m00)),
                    2f / Mathf.Max(.0001f, Mathf.Abs(projection.m11)), camera.nearClipPlane, camera.farClipPlane));
                bool ortho = camera.orthographic;
                material.SetFloat(Id.Ortho, ortho ? 1f : 0f);
                var view = new Vector4(projection.m00, projection.m11,
                    ortho ? projection.m03 : -projection.m02, ortho ? projection.m13 : -projection.m12);
                var tr = camera.transform;
                float rotation = Mathf.Abs(Quaternion.Dot(lastRotation, tr.rotation));
                bool continuous = lastFrame >= 0 && Time.frameCount == lastFrame + 1 && ortho == lastOrtho &&
                    SimilarScale(lastProjection.x, view.x) && SimilarScale(lastProjection.y, view.y) &&
                    Mathf.Abs(view.z - lastProjection.z) < .05f && Mathf.Abs(view.w - lastProjection.w) < .05f &&
                    SmallTurn(rotation, view.x, view.y) && (lastOrigin - tr.position).sqrMagnitude < 250000;
                // TAA must not assume that the previous camera in KSP's stack supplied
                // matching velocity vectors for the background of this camera.
                bool moving = rotation < .99999994f || (view - lastProjection).sqrMagnitude > 1e-8f ||
                    (lastOrigin - tr.position).sqrMagnitude > .0001f;
                material.SetVector(Id.Principal, new Vector4(view.z * .5f, view.w * .5f, moving ? 1f : 0f, 0));
                // A screenshot projection samples the current frame. Keep history
                // from the normal render for the next gameplay frame.
                bool blur = !stillSample && shutter != null && continuous;
                bool skipTemporal = stillSample && aa == AA.Temporal;
                pending = (ao != null ? 1 : 0) + (reflection != null ? 1 : 0) + (lens != null ? 1 : 0)
                    + (blur ? 1 : 0) + (aa != AA.None && !skipTemporal ? 1 : 0);
                if (pending == 0) Graphics.Blit(input, output);
                if (ao != null) Obscurance(width, height);
                if (reflection != null) Reflections(width, height);
                if (aa == AA.Temporal && !skipTemporal) Temporal(width, height, continuous);
                if (lens != null) Defocus(height, view, ortho);
                if (blur)
                {
                    material.SetVector(Id.Shutter, new Vector4(Mathf.Clamp01(shutter.Float("ShutterAngle", DefaultShutter) / 360f),
                        Mathf.Clamp(Mathf.RoundToInt(shutter.Float("SampleCount", 10)), 4, 32), 0, 0));
                    Step(Pass.Shutter);
                }
                SpatialAA(width, height);
                if (stillSample) return;
                lastFrame = Time.frameCount;
                lastProjection = view;
                lastOrtho = ortho;
                lastRotation = tr.rotation;
                lastOrigin = tr.position;
            }
            finally
            {
                FreeScene();
                source = destination = null;
            }
        }

        private void SpatialAA(int width, int height)
        {
            if (aa == AA.Fast)
            {
                material.SetVector(Id.Fast, new Vector4(aaSettings.Bool("FastMode") ? 1 : 0,
                    aaSettings.Bool("KeepAlpha") ? 1 : 0, 0, 0));
                Step(Pass.Fast);
            }
            else if (aa == AA.Morphological) Morphological(width, height);
        }

        private void Obscurance(int width, int height)
        {
            string mode = ao.Text("Mode");
            bool multi = MultiScale(mode);
            int taps = AoSamples(ao.Text("Quality"));
            material.SetVector(Id.AO, new Vector4(Mathf.Clamp(ao.Float("Radius", .25f), .001f, 100f),
                Mathf.Clamp(ao.Float("Intensity", .5f), 0, 4), taps, multi ? 1 : 0));
            material.SetVector(Id.AOShape, new Vector4(Mathf.Clamp(ao.Float("ThicknessModifier", 1), .1f, 10),
                Mathf.Clamp01(ao.Float("ZBias", DefaultZBias)), ao.Bool("AmbientOnly", true) ? 1 : 0,
                Mathf.Clamp01(ao.Float("DirectLightingStrength"))));
            material.SetVector(Id.AOTint, ao.Vector("Color", new Vector4(0, 0, 0, 1)));
            material.SetVector(Id.AOTolerance, new Vector4(Mathf.Clamp01(-ao.Float("NoiseFilterTolerance", 0) / 8),
                Mathf.Clamp01(-ao.Float("BlurTolerance", -4.6f) / 8), Mathf.Clamp01(-ao.Float("UpsampleTolerance", -12) / 12), 0));
            int scale = taps >= 24 ? 1 : 2;
            int w = (width + scale - 1) / scale, h = (height + scale - 1) / scale;
            var format = SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.RGHalf)
                ? RenderTextureFormat.RGHalf : RenderTextureFormat.ARGBHalf;
            var mask = Temporary(w, h, format, true);
            try
            {
                mask.filterMode = FilterMode.Point;
                Draw(Pass.Obscurance, mask);
                material.SetTexture(Id.Mask, mask);
                material.SetVector(Id.MaskSize, new Vector4(w, h, 1f / w, 1f / h));
                Step(Pass.ApplyObscurance);
            }
            finally { RenderTexture.ReleaseTemporary(mask); }
        }

        private void Reflections(int width, int height)
        {
            int preset = RaySteps(reflection.Text("Preset"));
            string resolution = reflection.Text("Resolution", preset < 48 ? "Downsampled" : "Deferred");
            int steps = Mathf.Clamp(Mathf.RoundToInt(reflection.Float("MaximumIterationCount", preset)), 8, 256);
            material.SetVector(Id.Ray, new Vector4(steps, Mathf.Clamp(reflection.Float("Thickness", 8), .1f, 64),
                Mathf.Clamp(reflection.Float("MaximumMarchDistance", 100), .01f, 100000),
                Mathf.Clamp01(reflection.Float("DistanceFade", .5f))));
            material.SetVector(Id.Reflection, new Vector4(Mathf.Clamp01(reflection.Float("Vignette", .5f)), smoothness != null ? 1 : 0, 0, 0));
            material.SetTexture(Id.Smoothness, smoothness != null ? (Texture)smoothness : Texture2D.whiteTexture);
            float scale = Is(resolution, "Downsampled") || resolution == "0" ? .5f
                : Is(resolution, "Supersampled") || resolution == "2" ? 1.414214f : 1f;
            int max = SystemInfo.maxTextureSize;
            int w = Mathf.Min(max, Mathf.CeilToInt(width * scale)), h = Mathf.Min(max, Mathf.CeilToInt(height * scale));
            var mask = Temporary(w, h, RenderTextureFormat.ARGBHalf, true);
            try
            {
                Draw(Pass.Reflection, mask);
                material.SetTexture(Id.Mask, mask);
                Step(Pass.ApplyReflection);
            }
            finally { RenderTexture.ReleaseTemporary(mask); }
        }

        private void Defocus(int height, Vector4 projection, bool ortho)
        {
            bool track = !ortho && lens.Bool("UseCameraFov");
            float f = track ? FocalFromProjection(projection.x)*gateScale : Mathf.Clamp(lens.Float("FocalLength", 50), 1, 10000);
            float sensor = track ? SensorHeight(projection.x, projection.y)*gateScale : 24f;
            float focus = Mathf.Max(f * .001f + .001f, lens.Float("FocusDistance", 10));
            float aperture = Mathf.Clamp(lens.Float("Aperture", 5.6f), .05f, 128);
            int taps = LensSamples(lens.Text("KernelSize"));
            float radius = Mathf.Clamp(taps * height / 1600f, 2, 40);
            material.SetVector(Id.Lens, new Vector4(focus, CircleScale(f, aperture, focus, height, sensor), taps, radius));
            Step(Pass.Lens);
        }

        private void Morphological(int width, int height)
        {
            string quality = aaSettings.Text("Quality", "High");
            int reach = Is(quality, "Low") || quality == "0" ? 4 : Is(quality, "Medium") || quality == "1" ? 8 : 16;
            material.SetVector(Id.Morph, new Vector4(reach, reach == 4 ? .12f : reach == 8 ? .09f : .06f, 0, 0));
            var format = SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.RG16)
                ? RenderTextureFormat.RG16 : RenderTextureFormat.ARGB32;
            var edges = Temporary(width, height, format, true);
            RenderTexture weights = null;
            try
            {
                edges.filterMode = FilterMode.Point;
                Draw(Pass.Edges, edges);
                material.SetTexture(Id.Mask, edges);
                weights = Temporary(width, height, RenderTextureFormat.ARGB32, true);
                Draw(Pass.Weights, weights);
                material.SetTexture(Id.Mask, weights);
                Step(Pass.Neighbours);
            }
            finally
            {
                RenderTexture.ReleaseTemporary(edges);
                if (weights != null) RenderTexture.ReleaseTemporary(weights);
            }
        }

        private void Temporal(int width, int height, bool continuous)
        {
            if (history == null || !history.IsCreated() || nextHistory == null || !nextHistory.IsCreated() ||
                history.width != width || history.height != height || history.format != source.format || history.sRGB != source.sRGB)
            {
                ReleaseHistory();
                var rw = source.sRGB ? RenderTextureReadWrite.sRGB : RenderTextureReadWrite.Linear;
                history = NewTarget(width, height, source.format, rw, "ReCam TAA A");
                nextHistory = NewTarget(width, height, source.format, rw, "ReCam TAA B");
                continuous = false;
            }
            if (continuous)
            {
                material.SetTexture(Id.History, history);
                material.SetVector(Id.Temporal, new Vector4(Mathf.Clamp(aaSettings.Float("StationaryBlending", .95f), 0, .99f),
                    Mathf.Clamp(aaSettings.Float("MotionBlending", .85f), 0, .99f), Mathf.Clamp(aaSettings.Float("Sharpness", .25f), 0, 3),
                    Mathf.Clamp01(aaSettings.Float("JitterSpread", .75f))));
                material.SetFloat(Id.Phase, Time.frameCount & 7);
                Draw(Pass.Temporal, nextHistory);
            }
            else
            {
                material.SetVector(Id.Fast, new Vector4(0, 1, 0, 0));
                Draw(Pass.Fast, nextHistory);
            }
            FreeScene();
            RenderTexture old = history;
            history = nextHistory;
            nextHistory = old;
            scene = history;
            if (--pending == 0) Graphics.Blit(scene, destination);
        }

        private void Detach()
        {
            SetDepth(DepthTextureMode.None);
            ownedFlags = 0;
            ReleaseSmoothness();
            ReleaseHistory();
            camera = null;
            Active = false;
            lastFrame = -1;
        }

        public void Dispose()
        {
            Detach();
            if (material != null) DestroyOwned(material);
            material = null;
            attempted = false;
        }
    }
}
