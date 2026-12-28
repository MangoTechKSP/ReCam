using System;
using UnityEngine;

namespace ReCam.EditorTools
{
    public static class GlintRenderChecks
    {
        private const int Width = 960, Height = 540;
        private static void Check(bool ok, string label)
        {
            if (!ok) throw new InvalidOperationException("Glints GPU check failed " + label);
        }

        public static void Run(Shader[] shaders, string root)
        {
            Shader shader = Array.Find(shaders, s => s.name == "Hidden/ReCam/Glints");
            Check(shader != null && shader.passCount == 2, "compiled shader");
            var before = RenderTexture.active;
            var src = RenderTexture.GetTemporary(Width, Height, 0, RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Linear);
            var data = new Texture2D(Width, Height, TextureFormat.RGBAHalf, false, true);
            var read = new Texture2D(Width / 3, Height / 3, TextureFormat.RGBAFloat, false, true);
            var fx = new HighlightGlints(name => name == shader.name ? shader : null);
            try
            {
                // Small intense emitter above the midline and dimmer detail
                // below it. The offset distinguishes a flipped output.
                for (int y = 0; y < Height; y++) for (int x = 0; x < Width; x++)
                {
                    int dx = x - 376, dy = y - 346;
                    float energy = Mathf.Max(.04f, 9 - (dx * dx + dy * dy) * .45f);
                    if (x > 760 && y < 150) energy = 4;
                    data.SetPixel(x, y, new Color(energy, energy * .8f, energy * .5f, 1));
                }
                data.Apply();
                Graphics.Blit(data, src);
                int frame = 0;
                Vector4 plume = Vector4.zero;
                float radius = 0;
                Color[] Capture(int spikes, float gain = 1, float threshold = 1.5f, bool still = false, bool repeat = false)
                {
                    if (!still && !repeat) frame++;
                    var image = fx.Render(src, spikes, threshold, gain, frame, plume, radius, still) as RenderTexture;
                    Check(image != null && image.width == Width / 3 && image.height == Height / 3, "resolution");
                    Check(RenderTexture.active == before, "restore active target");
                    RenderTexture.active = image;
                    read.ReadPixels(new Rect(0, 0, image.width, image.height), 0, 0, false);
                    RenderTexture.active = before;
                    return read.GetPixels();
                }
                float Sum(Color[] pixels)
                {
                    float total = 0;
                    for (int i = 0; i < pixels.Length; i++) total += pixels[i].r;
                    return total;
                }
                RenderTexture.active = before;
                Check(fx.Render(src, 0, 1.5f, 1, 0) == Texture2D.blackTexture, "disable");
                Check(Sum(Capture(6)) < .005f, "unconfirmed highlight");
                Check(Sum(Capture(6, repeat:true)) < .005f, "same frame cannot confirm itself");
                Color[] six = Capture(6);
                Check(Sum(Capture(6, repeat:true)) > .1f, "same frame retains confirmed light");
                float totalSix = Sum(six), totalEight = Sum(Capture(8));
                float centre = 0, other = 0;
                for (int i = 0; i < six.Length; i++)
                {
                    int x = i % (Width / 3), y = i / (Width / 3);
                    if (Math.Abs(x - 125) < 16 && Math.Abs(y - 115) < 16) centre += six[i].r;
                    else other += six[i].r;
                }
                Debug.Log("[ReCamTest] Glints GPU six=" + totalSix + " eight=" + totalEight +
                          " target=" + centre + " background=" + other);
                Check(centre > .1f && other < .005f, "bright point only, no bright surface");
                Check(totalEight > totalSix, "iris response");
                Check(Math.Abs(Sum(Capture(6, .5f)) - totalSix * .5f) < totalSix * .01f, "linear gain");
                Check(Sum(Capture(6, still:true)) > .1f, "independent screenshot sample");
                Check(Sum(Capture(6)) > .1f, "screenshot preserves live history");
                frame++;
                Check(Sum(Capture(6)) < .005f && Sum(Capture(6)) > .1f, "reset after missing frame");
                Check(Sum(Capture(6, 1, 100)) < .005f, "threshold rejection");
                Check(Sum(Capture(6)) < .005f && Sum(Capture(6)) > .1f, "threshold invalidates history");
                fx.SolarTestMask = new Vector4(376f / Width, 346f / Height, .025f, 0);
                Check(Sum(Capture(6)) < .005f && Sum(Capture(6)) < .005f, "solar exclusion");
                fx.SolarTestMask = Vector4.zero;

                var dark = new Color[Width * Height];
                void Patch(int rx, int ry, float intensity, bool lamp = false)
                {
                    data.SetPixels(dark);
                    for (int y = -ry; y <= ry; y++) for (int x = -rx; x <= rx; x++)
                        data.SetPixel(376 + x, 346 + y, Color.white * intensity);
                    if (lamp)
                        for (int y = -3; y <= 3; y++) for (int x = -3; x <= 3; x++)
                            data.SetPixel(586 + x, 346 + y, Color.white * 7);
                    data.Apply();
                    Graphics.Blit(data, src);
                    RenderTexture.active = before;
                }
                Patch(3,3,7);
                float transient = Sum(Capture(6));
                Patch(3,3,0);
                Check(transient < .005f && Sum(Capture(6)) < .005f, "one-frame flash and afterimage");
                Patch(0,0,25);
                Capture(6);
                Check(Sum(Capture(6)) < .005f, "single hot pixel");
                Patch(38,2,7);
                Capture(6);
                float streak = Sum(Capture(6));
                Check(streak < .005f, "elongated emission");
                Patch(3,3,7);
                Capture(6);
                float steady = Sum(Capture(6));
                Check(steady > .1f, "steady lamp");
                plume = new Vector4(340f / Width,346f / Height,80f / Width,0);
                radius = .017f;
                Check(Sum(Capture(6)) < .005f && Sum(Capture(6)) < .005f, "projected exhaust");
                Patch(3,3,7,true);
                Capture(6);
                Check(Math.Abs(Sum(Capture(6)) - steady) < steady * .05f, "lamp outside exhaust");
                plume = new Vector4(376f / Width,346f / Height,0,0);
                Check(Math.Abs(Sum(Capture(6)) - steady) < steady * .05f, "end-on exhaust");
                radius = 0;
                Capture(6);
                Check(Sum(Capture(6)) > steady * 1.8f, "second steady lamp after shutdown");
                var hdr = src;
                src = RenderTexture.GetTemporary(Width, Height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear);
                try
                {
                    Patch(3,3,1);
                    Check(Sum(Capture(6)) < .005f, "LDR cannot inherit an HDR confirmation");
                    Check(Sum(Capture(6)) > .1f, "sustained white lamp in LDR");
                    Patch(3,3,.5f);
                    Check(Sum(Capture(6)) < .005f, "LDR threshold and immediate removal");
                    Patch(3,3,1);
                    Check(Sum(Capture(6)) < .005f, "LDR single-frame flash");
                }
                finally
                {
                    RenderTexture.active = before;
                    RenderTexture.ReleaseTemporary(src);
                    src = hdr;
                }
                Patch(3,3,7);
                Check(Sum(Capture(6)) < .005f && Sum(Capture(6)) > .1f, "resume HDR after LDR");
                Patch(3,3,0);
                Check(Sum(Capture(6)) < .005f, "no stale light after shutdown");
                Debug.Log("[ReCamTest] Glint stability passed, flash=" + transient + " streak=" + streak + " lamp=" + steady);
            }
            finally
            {
                RenderTexture.active = before;
                fx.Dispose();
                RenderTexture.ReleaseTemporary(src);
                UnityEngine.Object.DestroyImmediate(read);
                UnityEngine.Object.DestroyImmediate(data);
            }
        }
    }
}
