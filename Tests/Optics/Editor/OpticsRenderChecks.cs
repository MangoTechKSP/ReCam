using System;
using System.IO;
using UnityEngine;

namespace ReCam.EditorTools
{
    // Procedural dusk target with a high-frequency gantry for seeing tests.
    // Runs against the compiled bundle. No game or ReAtmo objects are needed.
    public static class OpticsRenderChecks
    {
        private const int W = 640, H = 360, Gap = 12, Label = 38;
        private const int SheetW = 3 * W + 4 * Gap, SheetH = 2 * (H + Label) + 3 * Gap;
        private static readonly Vector4 Star = new Vector4(0.71f, 0.67f, 0.013f, 1);

        public static void Run(Shader[] shaders, string root)
        {
            var shader = Array.Find(shaders, x => x.name == "Hidden/ReCam/Optics");
            if (shader == null) throw new Exception("Missing optics shader");
            var previous = RenderTexture.active;
            var material = new Material(shader);
            var source = new Texture2D(W, H, TextureFormat.RGBA32, false, true);
            var readback = new Texture2D(W, H, TextureFormat.RGBA32, false, true);
            var flow = new Texture2D(128, 128, TextureFormat.RGBA32, false, true);
            var target = RenderTexture.GetTemporary(W, H, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear);
            var sheet = new Texture2D(SheetW, SheetH, TextureFormat.RGBA32, false, true);
            try
            {
                var backdrop = new Color32[SheetW * SheetH];
                for (int i = 0; i < backdrop.Length; i++) backdrop[i] = new Color32(13, 20, 28, 255);
                sheet.SetPixels32(backdrop);
                var sky = TestScene(false);
                source.wrapMode = TextureWrapMode.Clamp;
                source.SetPixels32(sky);
                source.Apply();
                Color32[] Capture()
                {
                    Graphics.Blit(source, target, material, 0);
                    RenderTexture.active = target;
                    readback.ReadPixels(new Rect(0, 0, W, H), 0, 0, false);
                    RenderTexture.active = previous;
                    return readback.GetPixels32();
                }

                var camera = new CameraSettings();
                material.SetVector("_Lens", new Vector4(1, 0, 100, 0));
                Check(Difference(sky, Capture()) < 0.6, "neutral blit");
                material.EnableKeyword("RECAM_SUN");
                material.SetVector("_Sun", Star);
                Color32[] Image(float aperture, int lens)
                {
                    camera.Aperture = aperture;
                    camera.Lens = lens;
                    material.SetVector("_Lens", new Vector4(1, 0, 100, camera.IsReflector ? 1 : 0));
                    material.SetVector("_Iris", new Vector4(camera.SpikeCount, camera.SpikeGain * 0.76f,
                        camera.SpikeLengthScale * 0.29f, 12f * Mathf.Deg2Rad));
                    return Capture();
                }
                Color32[] open = Image(2, 1);
                Color32[] six = Image(5.6f, 1);
                Color32[] eight = Image(11, 1);
                Color32[] mirror = Image(5.6f, 2);
                int centre = (int)(Star.y * H) * W + (int)(Star.x * W);
                Check(open[centre].g > 240 && sky[centre].g < 211, "solar disc");
                int sixCount = CountArms(six, open), eightCount = CountArms(eight, open);
                int fourCount = CountArms(mirror, open);
                int ghost = (int)((0.5f - (Star.y - 0.5f) * 0.34f) * H) * W +
                    (int)((0.5f - (Star.x - 0.5f) * 0.34f) * W);
                int ghostDelta = open[ghost].g - mirror[ghost].g;
                Debug.Log("[ReCamTest] Optics GPU arms " + sixCount + "/" + eightCount + "/" + fourCount +
                          " ghost delta " + ghostDelta);
                Panel(sheet, open, 0, "50 MM    F2    /    OPEN");
                Panel(sheet, six, 1, "50 MM    F5.6    /    6 RAYS");
                Panel(sheet, eight, 2, "50 MM    F11    /    8 RAYS");
                Panel(sheet, mirror, 3, "MIRROR    /    4 RAYS");

                material.DisableKeyword("RECAM_SUN");
                source.SetPixels32(TestScene(true));
                source.Apply();
                var clean = Capture();
                var values = new Color32[128 * 128];
                var random = new System.Random(38);
                for (int i = 0; i < values.Length; i++)
                    values[i] = new Color32((byte)random.Next(256), (byte)random.Next(256),
                        (byte)random.Next(256), (byte)random.Next(256));
                flow.wrapMode = TextureWrapMode.Repeat;
                flow.filterMode = FilterMode.Bilinear;
                flow.SetPixels32(values);
                flow.Apply();
                material.EnableKeyword("RECAM_AIR");
                material.SetTexture("_FlowTex", flow);
                material.SetVector("_Air", new Vector4(4f, 1, 20, 0));
                var frameA = Capture();
                material.SetVector("_Air", new Vector4(4f, 1.25f, 20, 0));
                var frameB = Capture();
                float strength = Difference(clean, frameA), movement = Difference(frameA, frameB);
                Panel(sheet, clean, 4, "1000 MM    /    AIR OFF");
                Panel(sheet, frameA, 5, "1000 MM    /    AIR ON");
                sheet.Apply();
                File.WriteAllBytes(Path.Combine(root, "Optics.png"), sheet.EncodeToPNG());
                Debug.Log("[ReCamTest] Optics GPU air delta " + strength + " animation delta " + movement);
                Check(sixCount == 6 && eightCount == 8 && fourCount == 4, "diffraction arm counts");
                Check(ghostDelta >= 6 && ghostDelta <= 13, "Newtonian ghost suppression");
                Check(strength > 0.25f && movement > 0.2f, "moving thermal field");
                ToolbarRenderChecks.Run(root,six,shaders);
                if (Environment.GetEnvironmentVariable("RECAM_DEMO") == "1")
                {
                    string folder = Path.Combine(root, "PreviewFrames");
                    Directory.CreateDirectory(folder);
                    using (var writer = new StreamWriter(Path.Combine(folder, "frames.tsv")))
                    {
                        writer.WriteLine("30");
                        for (int j = 0; j < 150; j++)
                        {
                            float t = j / 30f;
                            if (j == 0)
                            {
                                source.SetPixels32(sky);
                                source.Apply();
                                material.EnableKeyword("RECAM_SUN");
                            }
                            if (j == 90)
                            {
                                source.SetPixels32(TestScene(true));
                                source.Apply();
                                material.DisableKeyword("RECAM_SUN");
                            }
                            material.SetVector("_Air", new Vector4(j < 90 ? .26f : Mathf.SmoothStep(0,4,(j-90)/30f),t,20,0));
                            material.SetVector("_Sun", new Vector4(.68f+t*.017f,.64f+t*.009f,.013f,1));
                            Image(Mathf.Lerp(2,12,t/2.6f),j>=90?2:1);
                            string file = j.ToString("D7")+".jpg";
                            File.WriteAllBytes(Path.Combine(folder,file),readback.EncodeToJPG(98));
                            writer.WriteLine(j+"\t"+t.ToString("R",System.Globalization.CultureInfo.InvariantCulture));
                        }
                    }
                }
            }
            finally
            {
                RenderTexture.active = previous;
                RenderTexture.ReleaseTemporary(target);
                UnityEngine.Object.DestroyImmediate(source);
                UnityEngine.Object.DestroyImmediate(readback);
                UnityEngine.Object.DestroyImmediate(flow);
                UnityEngine.Object.DestroyImmediate(sheet);
                UnityEngine.Object.DestroyImmediate(material);
            }
        }

        private static void Check(bool ok, string text)
        {
            if (!ok) throw new Exception("Optics GPU check failed " + text);
        }

        private static float Difference(Color32[] first, Color32[] second)
        {
            long total = 0;
            for (int i = 0; i < first.Length; i++)
                total += Math.Abs(first[i].g - second[i].g);
            return total / (float)first.Length;
        }

        // Count contiguous bright angular sectors on a thin annulus outside
        // the photosphere. The open frame removes sky and the common glare.
        private static int CountArms(Color32[] frame, Color32[] open)
        {
            int arms = 0;
            bool previous = false;
            for (int a = 0; a <= 360; a++)
            {
                float dx = Mathf.Cos(a * Mathf.Deg2Rad), dy = Mathf.Sin(a * Mathf.Deg2Rad);
                float sum = 0;
                for (int r = 23; r <= 43; r++)
                {
                    int x = (int)(Star.x * W + r * dx), y = (int)(Star.y * H + r * dy);
                    int i = y * W + x;
                    sum += frame[i].g - open[i].g;
                }
                bool current = sum > 21 * 6;
                if (current && !previous && a > 0) arms++;
                previous = current;
            }
            return arms;
        }

        private static void Panel(Texture2D sheet, Color32[] frame, int index, string title)
        {
            int x = Gap + index % 3 * (W + Gap), y = Gap + (1 - index / 3) * (H + Label + Gap);
            sheet.SetPixels32(x, y + Label, W, H, frame);
            string line = "0" + (index + 1) + "   " + title;
            const string letters = "0123456789./AEFIMNOPRSY";
            string[] glyphs = { "7CAA92AA7C", "0042FE4000", "C4A292928C", "448292926C", "302824FE20",
                "4E8A8A8A72", "7C92929264", "02E2120A06", "6C9292926C", "4C9292927C", "00C0C00000",
                "8040201008", "FC121212FC", "FE92929282", "FE12121202", "0082FE8200", "FE040804FE",
                "FE081020FE", "7C8282827C", "FE1212120C", "FE1232528C", "4C92929264", "0608F00806" };
            for (int n = 0; n < line.Length; n++)
            {
                int slot = letters.IndexOf(line[n]);
                if (slot < 0) continue;
                var color = n < 2 ? new Color32(255, 177, 91, 255) : new Color32(205, 225, 240, 255);
                for (int col = 0; col < 5; col++)
                {
                    int bits = Convert.ToInt32(glyphs[slot].Substring(2 * col, 2), 16);
                    for (int row = 0; row < 7; row++)
                        if ((bits & (2 << row)) != 0)
                            for (int k = 0; k < 4; k++)
                                sheet.SetPixel(x + 5 + n * 14 + col * 2 + k % 2, y + 24 - row * 2 + k / 2, color);
                }
            }
        }

        private static Color32[] TestScene(bool detail)
        {
            var pixels = new Color32[W * H];
            Color night = new Color(0.078f, 0.157f, 0.257f);
            Color glow = new Color(0.98f, 0.56f, 0.32f);
            Color metal = new Color(0.065f, 0.087f, 0.129f);
            for (int x = 0; x < W; x++)
            {
                float u = x / (float)W;
                float ridge = 32 + 22 * Mathf.PerlinNoise(5 * u, 2) + 6 * Mathf.PerlinNoise(42 * u, 8);
                for (int y = 0; y < H; y++)
                {
                    float v = (float)y / H;
                    float mist = Mathf.PerlinNoise(u * 3, v * 15) * .6f + Mathf.PerlinNoise(u * 9, v * 48) * .4f;
                    Color color = Color.Lerp(glow, night, Mathf.SmoothStep(0, 1, v));
                    color += new Color(.14f, .11f, .07f) * (mist + .45f - Mathf.Abs(u - .71f));
                    color += new Color(.1f, .056f, .044f) * Mathf.Clamp01((mist - .55f) * 5);
                    if (y < ridge) color = Color.Lerp(metal, glow, .34f);
                    if (y < 28 + 11 * Mathf.PerlinNoise(u * 11, 3)) color = Color.Lerp(metal, glow, .1f);
                    if (y < 24) color = metal * .61f;
                    pixels[y * W + x] = color;
                }
            }
            void Line(float x0, float y0, float x1, float y1, float radius, Color tint)
            {
                float dx = x1 - x0, dy = y1 - y0;
                float inv = 1 / Mathf.Max(.001f, dx * dx + dy * dy);
                int lowX = Mathf.Max(0, (int)(Mathf.Min(x0, x1) - radius - 1));
                int highX = Mathf.Min(W - 1, (int)(Mathf.Max(x0, x1) + radius + 1));
                int lowY = Mathf.Max(0, (int)(Mathf.Min(y0, y1) - radius - 1));
                int highY = Mathf.Min(H - 1, (int)(Mathf.Max(y0, y1) + radius + 1));
                for (int y = lowY; y <= highY; y++) for (int x = lowX; x <= highX; x++)
                {
                    float t = Mathf.Clamp01(((x - x0) * dx + (y - y0) * dy) * inv);
                    float a = x - x0 - t * dx, b = y - y0 - t * dy;
                    float weight = Mathf.Clamp01(radius + 0.5f - Mathf.Sqrt(a * a + b * b));
                    int index = y * W + x;
                    pixels[index] = Color.Lerp(pixels[index], tint, weight);
                }
            }
            int left = detail ? 95 : 133, width = detail ? 71 : 26;
            int height = detail ? 395 : 240;
            for (int y = 22; y < height; y += width)
            {
                Line(left, y, left + width, y + width, 1, metal);
                Line(left + width, y, left, y + width, 1, metal);
                Line(left, y, left + width, y, 2, metal);
            }
            Line(left, 22, left, height, 3, metal);
            Line(left + width, 22, left + width, height, 3, metal);
            Line(left + width + 4, 22, left + width + 4, height - 5, .7f, glow);
            Line(left - 6, 22, left - 6, height - 6, 1, metal);
            Line(left + 4, height - 6, left + 4, height + 58, 1, metal);
            Line(left + 4, height + 58, left + 4, height + 58, 1.5f, Color.red);
            Line(left - 5, height - 18, left + width * 2, height - 18, 4, metal);
            Line(left, height + 12, left + width * 2, height - 18, .7f, metal);
            Line(left + width * 2, height - 18, left + width * 2, height - 45, .6f, metal);
            int centre = detail ? 353 : 218, top = detail ? 327 : 289, bottom = detail ? -350 : 37;
            int body = detail ? 38 : 12;
            for (int y = Mathf.Max(0, bottom); y < top; y++)
            {
                float t = Mathf.Clamp01(1 - (top - y) / (3.7f * body));
                float radius = body * (1 - t * t);
                for (int x = -body; x <= body; x++)
                {
                    if (Mathf.Abs(x) > radius) continue;
                    float side = (x / Mathf.Max(.1f, radius) + 1) * .5f;
                    Color c = Color.Lerp(metal * .74f, new Color(.73f, .56f, .44f), side * side);
                    if (side < .35f) c = metal * .72f;
                    if (side > .87f) c = Color.Lerp(glow, Color.white, .38f);
                    if ((top - y) % (detail ? 17 : 7) == 0) c *= .72f;
                    if (Math.Abs(top - y - 7 * body) < .42f * body) c = metal;
                    pixels[y * W + centre + x] = c;
                }
            }
            Line(centre - body + 2, top - 3 * body, centre - body * 1.4f, top - 4 * body, body * .17f, metal);
            Line(centre - body, top - 4 * body, centre - body * 1.4f, top - 4 * body, body * .19f, metal);
            Line(centre + body, top - 3 * body, centre + body * 1.37f, top - 4 * body, body * .14f, glow);
            if (!detail)
            {
                Line(centre - 25, 34, centre + 25, 34, 4, metal);
                Line(centre - 20, 22, centre - 20, 34, 4, metal);
                Line(centre + 20, 22, centre + 20, 34, 4, metal);
            }
            return pixels;
        }
    }
}
