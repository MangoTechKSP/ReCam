using System;
using UnityEngine;

namespace ReCam
{
    // Independent fallback for the stock primary star. While ReAtmo renders
    // its own solar disc this class neither draws nor modifies any stock lens.
    internal sealed class StockSun
    {
        internal Vector4 Source { get; private set; }
        internal bool Visible => Source.w > 0;
        private global::SunFlare[] flares;
        private LensFlare[] borrowed;
        private float refresh;

        internal void Prepare(Camera camera, bool replace)
        {
            Restore();
            Source = Vector4.zero;
            if (!replace || Planetarium.fetch == null || FlightGlobals.fetch == null) return;
            CelestialBody star = Planetarium.fetch.Sun;
            if (star == null) return;

            if (flares == null || refresh <= Time.unscaledTime)
            {
                refresh = Time.unscaledTime + 2;
                flares = UnityEngine.Object.FindObjectsOfType<global::SunFlare>();
                borrowed = new LensFlare[flares.Length];
            }
            for (int i = 0; i < flares.Length; i++)
            {
                var flare = flares[i];
                if (flare == null || flare.sun != star || flare.sunFlare == null || !flare.sunFlare.enabled) continue;
                borrowed[i] = flare.sunFlare;
                borrowed[i].enabled = false;
            }

            Vector3d origin = camera.transform.position;
            Vector3d ray = star.position - origin;
            double distance = ray.magnitude;
            if (distance <= star.Radius) return;
            ray /= distance;
            Vector3 view = camera.worldToCameraMatrix.MultiplyVector((Vector3)ray);
            if (view.z >= -0.001f) return;
            Matrix4x4 projection = camera.projectionMatrix;
            Vector4 clip = projection * new Vector4(view.x, view.y, view.z, 0);
            if (clip.w <= 0) return;
            float u = 0.5f + 0.5f * clip.x / clip.w;
            float v = 0.5f + 0.5f * clip.y / clip.w;
            double angle = Math.Asin(star.Radius / distance);
            float radius = Mathf.Max(0.72f / Mathf.Max(1, camera.pixelHeight),
                (float)Math.Tan(angle) * Mathf.Abs(projection.m11) / (-2 * view.z));
            float margin = Mathf.Min(Mathf.Min(u, 1 - u) * camera.aspect, Mathf.Min(v, 1 - v));
            if (margin < -radius) return;
            float visibility = Mathf.Clamp01(1 + margin / radius);
            var bodies = FlightGlobals.Bodies;
            for (int i = 0; i < bodies.Count; i++)
            {
                CelestialBody other = bodies[i];
                if (other == null || other == star) continue;
                Vector3d position = other.position - origin;
                double d = position.magnitude;
                if (d >= distance || d <= 0) continue;
                double alignment = Vector3d.Dot(position, ray) / d;
                double sep = Math.Acos(Math.Min(1, Math.Max(-1, alignment)));
                double limb = Math.Asin(Math.Min(1, other.Radius / d));
                if (sep >= angle + limb) continue;
                if (limb >= angle + sep) return;
                // A locally straight limb across the disc. Limit very small
                // transiting bodies to their actual projected area.
                double x = Math.Min(1, Math.Max(-1, (sep - limb) / angle));
                double fraction = (Math.Acos(x) - x * Math.Sqrt(1 - x * x)) / Math.PI;
                visibility *= 1 - (float)Math.Min(fraction, limb * limb / (angle * angle));
            }
            Source = new Vector4(u, v, radius, visibility);
        }

        internal void Restore()
        {
            if (borrowed == null) return;
            for (int i = 0; i < borrowed.Length; i++)
            {
                if (borrowed[i] != null) borrowed[i].enabled = true;
                borrowed[i] = null;
            }
        }
    }
}
