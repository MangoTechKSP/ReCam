using System;
using UnityEngine;

namespace ReCam
{
    public static class ToolbarIcons
    {
        internal const int Resume=7;

        public static Texture2D Create(int index)
        {
            var ink = new Ink();
            switch (index)
            {
                case 0:
                    ink.Slider(10, 24);
                    ink.Slider(22, 16);
                    ink.Slider(14, 8);
                    break;
                case 1:
                    ink.Arc(16,16,12);
                    ink.Arc(16,16,7);
                    ink.Arc(16,16,3,55,160);
                    break;
                case ToolbarApi.PhotoId:
                    ink.Iris();
                    break;
                case ToolbarApi.ViewId:
                    ink.Line(6, 6, 26, 6);
                    ink.Arc(26, 9, 3, -90, 0);
                    ink.Line(29, 9, 29, 19);
                    ink.Arc(26, 19, 3, 0, 90);
                    ink.Line(26, 22, 22.5f, 22);
                    ink.Line(22.5f, 22, 20, 26);
                    ink.Line(20, 26, 12, 26);
                    ink.Line(12, 26, 9.5f, 22);
                    ink.Line(9.5f, 22, 6, 22);
                    ink.Arc(6, 19, 3, 90, 180);
                    ink.Line(3, 19, 3, 9);
                    ink.Arc(6, 9, 3, 180, 270);
                    ink.Arc(16, 14.7f, 5.5f);
                    ink.Line(24.8f, 18.3f, 25.1f, 18.3f);
                    break;
                case 2:
                    ink.Key(6.5f, 7);
                    ink.Curve(new Vector2(6.5f, 10), new Vector2(7, 30),
                              new Vector2(25, 2), new Vector2(25.5f, 22));
                    ink.Key(25.5f, 25);
                    break;
                case 3:
                    ink.Line(10,22,4,16);
                    ink.Line(4,16,10,10);
                    ink.Line(19,26,13,6);
                    ink.Line(22,22,28,16);
                    ink.Line(28,16,22,10);
                    break;
                case 4:
                    ink.Arc(16, 16, 11.5f, -139, 150);
                    ink.Line(6, 27.5f, 6, 21.75f);
                    ink.Line(6, 21.75f, 11.75f, 21.75f);
                    ink.Line(13, 11, 21, 16);
                    ink.Line(21, 16, 13, 21);
                    ink.Line(13, 21, 13, 11);
                    break;
                case 5:
                    for (int a = 30; a < 360; a += 60) ink.Tooth(a);
                    ink.Arc(16, 16, 4.2f);
                    break;
                case ToolbarApi.PauseId:
                    ink.Arc(16, 16, 12);
                    ink.Line(12.5f, 11, 12.5f, 21);
                    ink.Line(19.5f, 11, 19.5f, 21);
                    break;
                case Resume:
                    ink.Arc(16, 16, 12);
                    ink.Line(13, 10.5f, 21.5f, 16);
                    ink.Line(21.5f, 16, 13, 21.5f);
                    ink.Line(13, 21.5f, 13, 10.5f);
                    break;
                case ToolbarApi.AircraftId:
                    ink.Line(16, 29, 16, 4);
                    ink.Line(3, 12, 16, 20);
                    ink.Line(16, 20, 29, 12);
                    ink.Line(3, 12, 16, 15);
                    ink.Line(16, 15, 29, 12);
                    ink.Line(10, 4, 16, 8);
                    ink.Line(16, 8, 22, 4);
                    break;
                case ToolbarApi.TutorialId:
                    ink.Line(3, 7, 3, 26);
                    ink.Line(29, 7, 29, 26);
                    ink.Line(16, 4, 16, 23);
                    foreach(float y in new[]{7f,26f})
                    {
                        ink.Curve(new Vector2(3,y),new Vector2(8,y+1),new Vector2(12,y),new Vector2(16,y-3));
                        ink.Curve(new Vector2(16,y-3),new Vector2(20,y),new Vector2(24,y+1),new Vector2(29,y));
                    }
                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(index));
            }
            return ink.Texture(index);
        }

        // Layout uses a 32-unit canvas. Each round-ended segment contributes
        // its distance-based coverage, with no darkening at shared endpoints.
        private sealed class Ink
        {
            private const int Scale = 3, Size = 32 * Scale;
            private const float Radius = .98f * Scale;
            private readonly Color32[] pixels = new Color32[Size * Size];

            internal Ink()
            {
                // Keep even transparent texels white for clean tinted mipmaps.
                var clear = new Color32(255, 255, 255, 0);
                for (int i = 0; i < pixels.Length; i++) pixels[i] = clear;
            }

            internal Texture2D Texture(int index)
            {
                var texture = new Texture2D(Size, Size, TextureFormat.RGBA32, true)
                {
                    name = "ReCam toolbar " + index,
                    hideFlags = HideFlags.HideAndDontSave,
                    wrapMode = TextureWrapMode.Clamp,
                    filterMode = FilterMode.Trilinear
                };
                texture.SetPixels32(pixels);
                texture.Apply(true, false);
                return texture;
            }

            internal void Line(float x0, float y0, float x1, float y1)
            {
                x0 *= Scale;
                y0 *= Scale;
                x1 *= Scale;
                y1 *= Scale;
                float dx = x1 - x0, dy = y1 - y0;
                float inv = 1f / Mathf.Max(.00001f, dx * dx + dy * dy);
                int left = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(x0, x1) - Radius - 1));
                int bottom = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(y0, y1) - Radius - 1));
                int right = Mathf.Min(Size - 1, Mathf.CeilToInt(Mathf.Max(x0, x1) + Radius));
                int top = Mathf.Min(Size - 1, Mathf.CeilToInt(Mathf.Max(y0, y1) + Radius));
                for (int y = bottom; y <= top; y++)
                for (int x = left; x <= right; x++)
                {
                    float px = x + .5f - x0, py = y + .5f - y0;
                    float t = Mathf.Clamp01((px * dx + py * dy) * inv);
                    px -= t * dx;
                    py -= t * dy;
                    float cover = Mathf.Clamp01(Radius + .5f - Mathf.Sqrt(px * px + py * py));
                    int slot = y * Size + x;
                    byte alpha = (byte)(cover * 255 + .5f);
                    if (alpha > pixels[slot].a) pixels[slot].a = alpha;
                }
            }

            private void Join(Vector2 a, Vector2 b) => Line(a.x, a.y, b.x, b.y);

            private static Vector2 Polar(float angle, float radius)
            {
                float rad = angle * Mathf.Deg2Rad;
                return new Vector2(Mathf.Cos(rad), Mathf.Sin(rad)) * radius;
            }

            internal void Arc(float x, float y, float radius, float from = 0, float to = 360)
            {
                int steps = Mathf.CeilToInt((to - from) / 6);
                var centre = new Vector2(x, y);
                Vector2 p = centre + Polar(from, radius);
                for (int i = 1; i <= steps; i++)
                {
                    Vector2 q = centre + Polar(Mathf.Lerp(from, to, i / (float)steps), radius);
                    Join(p, q);
                    p = q;
                }
            }

            internal void Iris()
            {
                // Each blade continues one side of the open hexagon to the rim.
                const float rim=12.5f, opening=5.5f;
                Arc(16,16,rim);
                var centre=new Vector2(16,16);
                float reach=.5f*(1+Mathf.Sqrt(4*rim*rim/(opening*opening)-3));
                Vector2 from=centre+Polar(0,opening);
                for(int i=1;i<=6;i++)
                {
                    Vector2 to=centre+Polar(i*60,opening);
                    Join(from,from+(to-from)*reach);
                    from=to;
                }
            }

            internal void Slider(float x, float y)
            {
                Line(4, y, x - 2.8f, y);
                Arc(x, y, 2.8f);
                Line(x + 2.8f, y, 28, y);
            }

            internal void Key(float x, float y)
            {
                Line(x - 3, y, x, y + 3);
                Line(x, y + 3, x + 3, y);
                Line(x + 3, y, x, y - 3);
                Line(x, y - 3, x - 3, y);
            }

            internal void Curve(Vector2 a, Vector2 b, Vector2 c, Vector2 d)
            {
                Vector2 p = a;
                for (int i = 1; i <= 32; i++)
                {
                    float t = i / 32f, u = 1 - t;
                    Vector2 q = a * (u * u * u) + b * (3 * u * u * t)
                        + c * (3 * u * t * t) + d * (t * t * t);
                    Join(p, q);
                    p = q;
                }
            }

            internal void Star(float x, float y, float width, float height)
            {
                var centre = new Vector2(x, y);
                for (int sx = -1; sx <= 1; sx += 2)
                for (int sy = -1; sy <= 1; sy += 2)
                {
                    var h = new Vector2(sx * width, 0);
                    var v = new Vector2(0, sy * height);
                    Curve(centre + h, centre + .24f * h + .16f * v,
                          centre + .16f * h + .24f * v, centre + v);
                }
            }

            internal void Tooth(float angle)
            {
                var centre = new Vector2(16, 16);
                Vector2 a = centre + Polar(angle - 11, 12.8f);
                Vector2 b = centre + Polar(angle + 11, 12.8f);
                Join(centre + Polar(angle - 18, 9.4f), a);
                Join(a, b);
                Join(b, centre + Polar(angle + 18, 9.4f));
                Arc(16, 16, 9.4f, angle + 18, angle + 42);
            }
        }
    }
}
