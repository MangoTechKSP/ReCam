using System;
using UnityEngine;

namespace ReCam
{
    internal sealed class HighlightGlints : IDisposable
    {
        private const int Across = 32, Down = 18;
        private static readonly int Grid = Shader.PropertyToID("_Grid");
        private static readonly int Style = Shader.PropertyToID("_Style");
        private static readonly int Exclude = Shader.PropertyToID("_Exclude");
        private static readonly int Seeds = Shader.PropertyToID("_Seeds");
        private static readonly int Input = Shader.PropertyToID("_Input");
        private Material material;
        private RenderTexture points, light;
        private Vector4 projection;
        private int projectionFrame = -1;
        private Camera target;
        public Camera Target
        {
            get => target;
            set
            {
                target = value;
                // Cache before the director yields the stock transform at
                // OnPostRender, which can precede the final image effect.
                if (value == null) return;
                projection = SolarMask();
                projectionFrame = Time.frameCount;
            }
        }

        public HighlightGlints(Func<string, Shader> find)
        {
            if (!SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.ARGBHalf)) return;
            var shader = find("Hidden/ReCam/Glints");
            if (shader != null && shader.isSupported)
                material = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
        }

        public Texture Render(RenderTexture src, int spikes, float threshold, float gain)
        {
            if (src == null || material == null || spikes < 4 || gain <= 0) return Texture2D.blackTexture;
            int width = Mathf.Max(1, (src.width + 2) / 3);
            int height = Mathf.Max(1, (src.height + 2) / 3);
            if (light == null || !light.IsCreated() || light.width != width || light.height != height)
            {
                Release(ref light);
                light = Make(width, height, FilterMode.Bilinear, "ReCam point diffraction");
            }
            if (points == null || !points.IsCreated())
            {
                Release(ref points);
                points = Make(Across, Down, FilterMode.Point, "ReCam bright points");
            }
            bool hdr = src.format == RenderTextureFormat.ARGBHalf || src.format == RenderTextureFormat.ARGBFloat ||
                       src.format == RenderTextureFormat.RGB111110Float;
            float cutoff = Mathf.Clamp(threshold, 0.01f, 1000);
            if (!hdr) cutoff = Mathf.Min(.995f, 1 - .18f / (1 + cutoff));
            material.SetVector(Grid, new Vector4(Across, Down, width / (float)height, height));
            material.SetVector(Style, new Vector4(cutoff, Mathf.Clamp(gain, 0, 3), Mathf.Min(spikes, 12), hdr ? 1 : 0));
            material.SetVector(Exclude, projectionFrame == Time.frameCount ? projection : SolarMask());
            var prior = RenderTexture.active;
            try
            {
                Graphics.Blit(src, points, material, 0);
                material.SetTexture(Seeds, points);
                material.SetTexture(Input, src);
                RenderTexture.active = light;
                GL.Clear(false, true, Color.clear);
                if (!material.SetPass(1)) return Texture2D.blackTexture;
                Graphics.DrawProceduralNow(MeshTopology.Triangles, Across * Down * 6);
                return light;
            }
            finally { RenderTexture.active = prior; }
        }

        private Vector4 SolarMask()
        {
#if !UNITY_EDITOR
            Camera camera = Target != null ? Target : Camera.current;
            if (camera == null || Planetarium.fetch == null || Planetarium.fetch.Sun == null) return Vector4.zero;
            CelestialBody star = Planetarium.fetch.Sun;
            Vector3d offset = star.position - (Vector3d)camera.transform.position;
            double range = offset.magnitude;
            if (range <= star.Radius) return Vector4.zero;
            Vector3 view = camera.worldToCameraMatrix.MultiplyVector((Vector3)(offset / range));
            if (view.z >= -0.001f) return Vector4.zero;
            var projection = camera.projectionMatrix;
            Vector4 clip = projection * new Vector4(view.x, view.y, view.z, 0);
            if (clip.w <= 0) return Vector4.zero;
            float radius = (float)(star.Radius / range) * Mathf.Abs(projection.m11) / (-2 * view.z);
            return new Vector4(.5f + .5f * clip.x / clip.w, .5f + .5f * clip.y / clip.w,
                Mathf.Max(.015f, 1.5f * radius), 0);
#else
            return SolarTestMask;
#endif
        }

#if UNITY_EDITOR
        internal Vector4 SolarTestMask { get; set; }
#endif

        private static RenderTexture Make(int w, int h, FilterMode filter, string name)
        {
            var buffer = new RenderTexture(w, h, 0, RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Linear)
            {
                name = name, filterMode = filter, wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.HideAndDontSave
            };
            buffer.Create();
            return buffer;
        }

        private static void Drop(UnityEngine.Object value)
        {
            if (Application.isPlaying) UnityEngine.Object.Destroy(value);
            else UnityEngine.Object.DestroyImmediate(value);
        }
        private static void Release(ref RenderTexture buffer)
        {
            if (buffer == null) return;
            buffer.Release();
            Drop(buffer);
            buffer = null;
        }
        public void Dispose()
        {
            Release(ref points);
            Release(ref light);
            if (material != null) Drop(material);
            material = null;
            Target = null;
        }
    }
}
