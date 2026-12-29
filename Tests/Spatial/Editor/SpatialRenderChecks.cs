using System;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ReCam.EditorTools
{
    /// <summary>Called only by the isolated Unity Editor build, with no KSP assemblies.</summary>
    public static class SpatialRenderChecks
    {
        private const int W = 128, H = 80;
        private const string Depth = "_CameraDepthTexture", Velocity = "_CameraMotionVectorsTexture";

        private static void Check(bool test, string message)
        {
            if (!test) throw new InvalidOperationException("[ReCamTest] Spatial: " + message);
        }

        public static void Run(Shader[] shaders)
        {
            Shader shader = Array.Find(shaders, s => s.name == "Hidden/ReCam/Spatial");
            Check(shader != null && shader.passCount == 12, "shader pass count");
            var oldRT = RenderTexture.active;
            var oldDepth = Shader.GetGlobalTexture(Depth);
            var oldVelocity = Shader.GetGlobalTexture(Velocity);
            var holder = new GameObject("ReCam Spatial Checks") { hideFlags = HideFlags.HideAndDontSave };
            var camera = holder.AddComponent<Camera>();
            camera.enabled = false;
            camera.nearClipPlane = 1;
            camera.farClipPlane = 128;
            camera.aspect = (float)W / H;
            camera.renderingPath = RenderingPath.Forward;
            camera.depthTextureMode = DepthTextureMode.DepthNormals;
            var scene = Buffer();
            var target = Buffer();
            var input = Image();
            var dep = Image();
            var motion = Image();
            var readback = Image();
            var direct = new Material(shader);
            var pipeline = new SpatialPipeline(name => name == shader.name ? shader : null);
            try
            {
                // Two shelves of opaque geometry, with a high-contrast diagonal crossing both.
                for (int y = 0; y < H; ++y)
                for (int x = 0; x < W; ++x)
                {
                    float v = (x * 3 + y * 7) % 163 < 90 ? .1f : .95f;
                    input.SetPixel(x, y, new Color(v, v * .8f, v * .6f, .75f));
                    float metres = x < W / 2 ? 3 : 5;
                    float z = (128f / metres - 1) / 127;
                    dep.SetPixel(x, y, new Color(SystemInfo.usesReversedZBuffer ? z : 1 - z, 0, 0, 1));
                    motion.SetPixel(x, y, new Color(.085f, 0, 0, 1));
                }
                input.Apply();
                dep.Apply();
                motion.Apply();
                Shader.SetGlobalTexture(Depth, dep);
                Shader.SetGlobalTexture(Velocity, motion);
                Graphics.Blit(input, scene);
                var original = Sample(scene, readback);
                CheckCockpit(camera, pipeline, scene, target, readback, original);
                pipeline.Configure(camera, null, false, true);
                Check(!pipeline.Active && HasDepth(camera), "optical depth only");
                pipeline.Configure(camera, null, false);
                Check(camera.depthTextureMode == DepthTextureMode.DepthNormals, "preserve unrelated depth flags");
                var profile = new CamProfile { Antialiasing = "FXAA", SecondaryAntialiasing = "SMAA" };
                pipeline.Configure(camera, profile, false);
                Check(pipeline.Active && !HasDepth(camera), "primary FXAA");
                pipeline.Render(scene, target);
                Compare(target, readback, original, "FXAA", true);
                profile.Ensure("DepthOfField").Set("FocalLength", 200);
                pipeline.Configure(camera, profile, true);
                Check(pipeline.Active && !HasDepth(camera), "secondary AA ignores lens");
                pipeline.Render(scene, target);
                Compare(target, readback, original, "SMAA", true);
                profile.Antialiasing = "None";
                pipeline.Configure(camera, profile, false);
                Check(HasDepth(camera), "lens depth");
                pipeline.Render(scene, target);
                Compare(target, readback, original, "DOF", true);
                var lens = profile.Get("DepthOfField");
                lens.Set("UseCameraFov", "True");
                lens.Set("FocalLength", 1);
                camera.fieldOfView = CameraFov(8);
                pipeline.Render(scene, target);
                Compare(target, readback, original, "tracked wide-angle", false);
                Check(Delta(Sample(target, readback), original) < 1e-5, "wide lens should remain in focus");
                camera.fieldOfView = CameraFov(1200);
                Matrix4x4 tele = camera.projectionMatrix;
                tele.m02 = .13f;
                camera.projectionMatrix = tele;
                pipeline.Render(scene, target);
                Compare(target, readback, original, "tracked telephoto", true);
                Check(camera.projectionMatrix == tele, "DOF changed physical projection");
                camera.ResetProjectionMatrix();
                camera.fieldOfView = 60;
                pipeline.Configure(camera, profile, false, true, true);
                Check(!pipeline.Active && HasDepth(camera), "only one physical defocus");
                profile.Get("DepthOfField").Enabled = false;
                profile.Ensure("AmbientOcclusion").Set("Radius", 4f);
                pipeline.Configure(camera, profile, false);
                pipeline.Render(scene, target);
                Compare(target, readback, original, "AO", true);
                var defaults = Sample(target, readback);
                var ao = profile.Get("AmbientOcclusion");
                ao.Set("Mode", "MultiScaleVolumetricObscurance");
                ao.Set("AmbientOnly", "True");
                ao.Set("NoiseFilterTolerance", 0);
                ao.Set("ZBias", 1e-7f);
                pipeline.Render(scene, target);
                Check(Delta(defaults, Sample(target, readback)) < 1e-5, "TUFX AO default equivalence");
                ao.Set("DirectLightingStrength", 1);
                pipeline.Render(scene, target);
                Check(Delta(defaults, Sample(target, readback)) > 1e-5, "AO direct light control");
                ao.Set("Mode", "ScalableAmbientObscurance");
                pipeline.Render(scene, target);
                Compare(target, readback, original, "scalable AO", true);
                ao.Set("Mode", "MultiScaleVolumetricObscurance");
                ao.Set("ZBias", 1);
                pipeline.Render(scene, target);
                Check(Delta(defaults, Sample(target, readback)) > 1e-5, "depth bias effect");
                ao.Set("ZBias", 1e-7f);
                profile.Ensure("ScreenSpaceReflections");
                profile.Ensure("MotionBlur");
                profile.Antialiasing = "TemporalAntialiasing";
                pipeline.Configure(camera, profile, false);
                pipeline.Render(scene, target);
                Compare(target, readback, original, "AO + SSR + TAA warmup", false);
                pipeline.Render(scene, target, true);
                Compare(target, readback, original, "screenshot AO + SSR without advancing TAA", false);
                camera.projectionMatrix = tele;
                profile.SecondaryAntialiasing = "TemporalAntialiasing";
                pipeline.Configure(camera, profile, true);
                pipeline.Render(scene, target);
                Check(camera.projectionMatrix == tele, "secondary AA changed optical projection");
                Compare(target, readback, original, "secondary TAA warmup", true);
                pipeline.Render(scene, target, true);
                Check(Delta(original, Sample(target,readback))<.001,"screenshot uses fresh projection without temporal smoothing");
                pipeline.Configure(camera, profile, false);
                pipeline.Render(scene, target);
                Check(camera.projectionMatrix == tele, "primary AA changed optical projection");
                camera.ResetProjectionMatrix();
                // Edit-mode builds run inside one editor frame. Exercise the later-frame
                // pixel programs independently using synthetic previous colour and motion.
                direct.SetTexture("_Scene", scene);
                direct.SetTexture("_History", scene);
                direct.SetVector("_View", new Vector4(1.6f, 1, 1, 128));
                direct.SetVector("_Temporal", new Vector4(.95f, .85f, .25f, .75f));
                direct.SetFloat("_Phase", 3);
                Graphics.Blit(scene, target, direct, 10);
                Compare(target, readback, original, "temporal resolve", true);
                direct.SetTexture("_History", Texture2D.blackTexture);
                direct.SetVector("_Temporal", new Vector4(.99f, .99f, 0, 0));
                Graphics.Blit(scene, target, direct, 10);
                // A newly lit rocket silhouette must not trail its black history.
                Color[] lit = Sample(target, readback);
                for (int i=0;i<lit.Length;i++)
                    if (original[i].r>.9f) Check(lit[i].r>.9f, "bright edge ghost");
                direct.SetVector("_Shutter", new Vector4(1, 12, 0, 0));
                Graphics.Blit(scene, target, direct, 5);
                Compare(target, readback, original, "shutter", true);
                direct.SetVector("_Shutter", new Vector4(0, 12, 0, 0));
                Graphics.Blit(scene, target, direct, 5);
                Check(Delta(original, Sample(target, readback)) < 1e-5, "zero shutter");
                direct.SetVector("_Shutter", new Vector4(1, 9, 0, 0));
                Graphics.Blit(scene, target, direct, 5);
                Compare(target, readback, original, "odd shutter taps", true);
                // Invalid vectors must discard history, even when a stationary
                // pixel at the same UV could have accepted the old colour.
                direct.SetTexture("_History", scene);
                direct.SetVector("_Temporal", new Vector4(.5f, .5f, 1, 1));
                foreach (float vx in new[] { 2f, -.75f / W })
                {
                    for (int y = 0; y < H; ++y)
                    for (int x = 0; x < W; ++x)
                        motion.SetPixel(x, y, new Color(vx, 0, 0, 1));
                    motion.Apply();
                    Graphics.Blit(scene, target, direct, 5);
                    Check(Delta(original, Sample(target, readback)) < 1e-5, "invalid or subpixel shutter");
                    if (vx > 1)
                    {
                        Graphics.Blit(scene, target, direct, 10);
                        Check(Delta(original, Sample(target, readback)) < 1e-5, "invalid TAA vector");
                    }
                }
                Debug.Log("[ReCamTest] Spatial TUFX defaults, primary/secondary TAA, CoC, bias, reactive mask, invalid vectors and shutter taps passed");
                pipeline.Dispose();
                Check(camera.depthTextureMode == DepthTextureMode.DepthNormals, "restore after disposal");
            }
            finally
            {
                pipeline.Dispose();
                Shader.SetGlobalTexture(Depth, oldDepth);
                Shader.SetGlobalTexture(Velocity, oldVelocity);
                RenderTexture.active = oldRT;
                Object.DestroyImmediate(holder);
                Object.DestroyImmediate(scene);
                Object.DestroyImmediate(target);
                Object.DestroyImmediate(input);
                Object.DestroyImmediate(dep);
                Object.DestroyImmediate(motion);
                Object.DestroyImmediate(readback);
                Object.DestroyImmediate(direct);
            }
        }

        private static void CheckCockpit(Camera cabin, SpatialPipeline pipeline, RenderTexture scene,
            RenderTexture target, Texture2D readback, Color[] original)
        {
            var exterior = new GameObject("Camera 00") { hideFlags = HideFlags.HideAndDontSave };
            var clone = new GameObject("InternalCamera") { hideFlags = HideFlags.HideAndDontSave };
            try
            {
                var world = exterior.AddComponent<Camera>();
                var feed = clone.AddComponent<Camera>();
                cabin.enabled = true;
                Check(CockpitView.Rank(cabin, cabin, world) == 12, "renamed internal camera");
                Check(CockpitView.Rank(feed, cabin, world) == 0, "duplicate cabin name");
                Check(CockpitView.Rank(feed, null, world) == 12, "stock fallback");
                feed.targetTexture = target;
                Check(CockpitView.Rank(feed, null, world) == 0, "instrument feed");
                feed.targetTexture = null;
                feed.rect = new Rect(.5f, .5f, .5f, .5f);
                Check(CockpitView.Rank(feed, null, world) == 0, "portrait viewport");
                // A stand-in Behaviour exercises the same pause/restore path without loading TUFX.
                var layer = exterior.AddComponent<Light>();
                var settings = new CameraOverrides(world);
                world.allowHDR = world.allowMSAA = true;
                settings.PauseLayer(typeof(Light));
                settings.Configure(false, true);
                Check(!layer.enabled && !world.allowHDR && !world.allowMSAA, "camera override");
                layer.enabled = true;
                settings.Configure(false, true);
                Check(!layer.enabled, "layer reactivated while filtering");
                settings.Restore();
                Check(layer.enabled && world.allowHDR && world.allowMSAA, "restore departing world layer");
                layer.enabled = false;
                settings.PauseLayer(typeof(Light));
                settings.Configure(true, false);
                world.allowHDR = false;
                settings.Restore();
                Check(!layer.enabled && !world.allowHDR, "respect disabled layer and later HDR changes");
                cabin.enabled = false;
                Check(CockpitView.Rank(cabin, cabin, world) == 0 && CockpitView.Rank(world, cabin, world) < 12,
                    "no exterior takeover between seats");
                Check(CockpitView.ChangesSeat("FlightSceneProfile", "IVAProfile") &&
                    CockpitView.ChangesSeat("IVAProfile", "FlightSceneProfile") &&
                    !CockpitView.ChangesSeat("IVAProfile", "MapSceneProfile") &&
                    !CockpitView.ChangesSeat("EditorSceneProfile", "IVAProfile"), "recording transitions");

                var profile = new CamProfile { Antialiasing = "SMAA" };
                pipeline.Configure(cabin, profile, false);
                pipeline.Render(scene, target);
                var reference = Sample(target, readback);
                Check(Delta(reference, original) > 1e-5, "reference SMAA");
                profile.Antialiasing = "TAA";
                profile.Ensure("DepthOfField");
                profile.Ensure("AmbientOcclusion");
                profile.Ensure("ScreenSpaceReflections");
                profile.Ensure("MotionBlur");
                var projection = cabin.projectionMatrix;
                for (int i = 0; i < 8; i++)
                {
                    pipeline.Configure(cabin, profile, false);
                    Check(HasDepth(cabin), "exterior depth returns");
                    pipeline.ConfigureCockpit(cabin, profile);
                    Check(pipeline.Active && cabin.depthTextureMode == DepthTextureMode.DepthNormals &&
                        cabin.commandBufferCount == 0, "preserve only foreign depth flags");
                }
                pipeline.Render(scene, target);
                Check(Delta(Sample(target, readback), reference) < 1e-5, "cockpit TAA fallback differs from SMAA");
                Check(cabin.projectionMatrix == projection && profile.Antialiasing == "TAA" &&
                    profile.Get("MotionBlur") != null, "preserve zoom and profile");
                profile.Antialiasing = "None";
                pipeline.ConfigureCockpit(cabin, profile);
                Check(!pipeline.Active, "no idle depth pass");
                Debug.Log("[ReCamTest] IVA camera selection, recording transitions, SMAA fallback and depth ownership passed");
            }
            finally
            {
                cabin.enabled = false;
                Object.DestroyImmediate(clone);
                Object.DestroyImmediate(exterior);
            }
        }

        private static bool HasDepth(Camera camera) => (camera.depthTextureMode & DepthTextureMode.Depth) != 0;
        private static float CameraFov(float mm) => 2 * Mathf.Atan(18f * H / (mm * W)) * Mathf.Rad2Deg;

        private static double Delta(Color[] a, Color[] b)
        {
            double result=0;
            for(int i=0;i<a.Length;i++) result+=Math.Abs(a[i].r-b[i].r);
            return result/a.Length;
        }

        private static RenderTexture Buffer()
        {
            var rt = new RenderTexture(W, H, 0, RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Linear)
                { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            rt.Create();
            return rt;
        }

        private static Texture2D Image() => new Texture2D(W, H, TextureFormat.RGBAFloat, false, true)
            { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };

        private static Color[] Sample(RenderTexture target, Texture2D buffer)
        {
            RenderTexture.active = target;
            buffer.ReadPixels(new Rect(0, 0, W, H), 0, 0, false);
            return buffer.GetPixels();
        }

        private static void Compare(RenderTexture target, Texture2D buffer, Color[] original, string label, bool mustChange)
        {
            Color[] pixels = Sample(target, buffer);
            double delta = 0, mean = 0;
            for (int j = 0; j < pixels.Length; ++j)
            {
                Color c = pixels[j];
                delta += Math.Abs(c.r - original[j].r);
                mean += c.r + c.g + c.b;
            }
            delta /= pixels.Length;
            mean /= pixels.Length * 3;
            Check(mean > .04 && mean < .95, label + " invalid RGB mean " + mean);
            Check(delta < .4 && (!mustChange || delta > 1e-5), label + " unexpected change " + delta);
            Debug.Log("[ReCamTest] Spatial " + label + " mean=" + mean.ToString("F5") + " deltaR=" + delta.ToString("F6"));
        }
    }
}
