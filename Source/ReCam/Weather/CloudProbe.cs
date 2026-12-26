using System;
using System.Collections;
using System.Reflection;
using UnityEngine;

namespace ReCam
{
    // Read an already rendered local view. Never request a ReAtmo pass, a new weather
    // chart, texture readback, or a mutable reference to any of its settings.
    internal sealed class CloudProbe
    {
        private Binding api;
        private bool tried;
        private object chart;
        private Func<Vector3, bool> canSample;
        private Func<Vector3, Vector4> sample;

        // KSP has no dependency on a particular ReAtmo assembly or version.
        internal sealed class Binding
        {
            internal readonly FieldInfo Entries, Frame, Views, Units, Position, Radius, WorldToBody, Volumes, Weight;
            internal readonly FieldInfo Motion, Wind, Moisture, Lens, Weather, Storm, StormLayer, Frozen;
            internal readonly FieldInfo Bottom, Thickness, MinTop, Flat, Cirrus, Density, SampledLayer;
            internal readonly FieldInfo ChartCentre, ChartEast, ChartNorth;
            internal readonly float ChartExtent;
            internal readonly MethodInfo Sample, CanSample;

            private static FieldInfo Field(Type type, string name)
            {
                var field = type.GetField(name, BindingFlags.Static | BindingFlags.Instance |
                    BindingFlags.Public | BindingFlags.NonPublic);
                if (field == null) throw new MissingFieldException(type.FullName, name);
                return field;
            }

            internal Binding(Assembly assembly)
            {
                Type collector = assembly.GetType("ReAtmo.Rendering.PlanetCollector", true);
                Type entry = collector.GetNestedType("Entry", BindingFlags.NonPublic | BindingFlags.Public);
                Type view = assembly.GetType("ReAtmo.RenderCore.PlanetView", true);
                Type deck = assembly.GetType("ReAtmo.RenderCore.VolumeCloudLayer", true);
                Type flat = assembly.GetType("ReAtmo.RenderCore.FlatCloudLayer", true);
                Type storm = assembly.GetType("ReAtmo.RenderCore.StormField", true);
                Entries = Field(collector, "entries");
                Frame = Field(entry, "Frame");
                Views = Field(entry, "Views");
                Units = Field(view, "UnitsToKm");
                Position = Field(view, "CameraPosKm");
                Radius = Field(view, "RadiusKm");
                WorldToBody = Field(view, "WorldToBody");
                Volumes = Field(view, "Volumes");
                Weight = Field(view, "VolumeWeight");
                Motion = Field(view, "CamMotion");
                Wind = Field(view, "WaterAxis");
                Moisture = Field(view, "Moisture");
                Lens = Field(view, "Lens");
                Weather = Field(view, "Weather");
                Storm = Field(view, "Storm");
                StormLayer = Field(view, "StormLayer");
                Frozen = Field(view, "FreezeFraction");
                Bottom = Field(deck, "BottomKm");
                Thickness = Field(deck, "ThicknessKm");
                MinTop = Field(deck, "MinTop");
                Flat = Field(deck, "Flat");
                Cirrus = Field(flat, "Cirrus");
                Density = Field(deck, "Density");
                SampledLayer = Field(storm, "sampledLayer");
                ChartCentre = Field(storm, "sampleCentre");
                ChartEast = Field(storm, "sampleEast");
                ChartNorth = Field(storm, "sampleNorth");
                int side = (int)Field(storm, "Side").GetRawConstantValue();
                float span = (float)Field(storm, "Span").GetRawConstantValue();
                ChartExtent = .5f * span * (1f - 1f / side);
                Sample = storm.GetMethod("Sample", BindingFlags.Public | BindingFlags.Instance);
                CanSample = storm.GetMethod("CanSample", BindingFlags.NonPublic | BindingFlags.Instance);
                if (Sample == null || CanSample == null) throw new MissingMethodException(storm.FullName, "Sample / CanSample");
            }
        }

        internal bool Sample(Camera cam, out float cloud, out Vector3 relativeWind)
        {
            cloud = 0;
            relativeWind = Vector3.zero;
            if (cam == null) return false;
            try
            {
                if (!tried)
                {
                    tried = true;
                    foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
                        if (string.Equals(assembly.GetName().Name, "ReAtmo", StringComparison.OrdinalIgnoreCase))
                        {
                            api = new Binding(assembly);
                            break;
                        }
                }
                if (api == null) return false;
                var entries = api.Entries.GetValue(null) as IDictionary;
                object entry = entries?[cam];
                if (entry == null || !Fresh(Time.frameCount, (int)api.Frame.GetValue(entry))) return false;
                var views = api.Views.GetValue(entry) as IList;
                if (views == null || views.Count != 1) return false;
                object view = views[0];
                if (view == null || Math.Abs((float)api.Units.GetValue(view) - .001f) > 1e-7f) return false;
                Vector3 pos = (Vector3)api.Position.GetValue(view);
                Matrix4x4 worldToBody = (Matrix4x4)api.WorldToBody.GetValue(view);
                float altitude = pos.magnitude - (float)api.Radius.GetValue(view);
                if (!Finite(altitude) || altitude < 0 || !Valid(pos)) return false;

                // WaterAxis contains the ambient air in world m/s. CamMotion is body-fixed
                // m/s, while SurfaceFlow belongs to the vessel even during a free camera shot.
                Vector3 air = (float)api.Moisture.GetValue(view) > 0 ? (Vector3)(Vector4)api.Wind.GetValue(view) : Vector3.zero;
                Vector3 motion = (Vector4)api.Motion.GetValue(view);
                Vector3 wind = air - worldToBody.transpose.MultiplyVector(motion);
                if (Valid(wind)) relativeWind = cam.transform.InverseTransformDirection(wind);

                object deck = api.StormLayer.GetValue(view);
                object storm = api.Storm.GetValue(view);
                if (storm == null || deck == null || !ReferenceEquals(api.SampledLayer.GetValue(storm), deck)) return false;
                if (!ReferenceEquals(chart, storm))
                {
                    sample = (Func<Vector3, Vector4>)Delegate.CreateDelegate(typeof(Func<Vector3, Vector4>), storm, api.Sample);
                    canSample = (Func<Vector3, bool>)Delegate.CreateDelegate(typeof(Func<Vector3, bool>), storm, api.CanSample);
                    chart = storm;
                }
                Vector3 bodyPoint = worldToBody.MultiplyVector(pos);
                if (!Valid(bodyPoint) || !canSample(bodyPoint)) return false;
                // CanSample tests chart age and hemisphere. The public sampler also returns zero
                // off the chart, which would otherwise report valid clear air after a camera cut.
                Vector3 offset = bodyPoint - (Vector3)api.ChartCentre.GetValue(storm);
                float east = Vector3.Dot(offset, (Vector3)api.ChartEast.GetValue(storm));
                float north = Vector3.Dot(offset, (Vector3)api.ChartNorth.GetValue(storm));
                if (!InBounds(east, north, api.ChartExtent)) return false;

                // Only the registered storm layer contributed to this optical depth chart.
                // Reject proxy shells, unrendered layers and upper ice clouds.
                var volumes = api.Volumes.GetValue(view) as IList;
                if (volumes == null || !volumes.Contains(deck) || !((float)api.Density.GetValue(deck) > 0)) return true;
                var shell = api.Flat.GetValue(deck);
                if (shell == null || (bool)api.Cirrus.GetValue(shell)) return true;
                float bottom = (float)api.Bottom.GetValue(deck);
                float thickness = (float)api.Thickness.GetValue(deck);
                if (!(altitude > bottom && altitude < bottom + thickness)) return true;

                Vector4 column = sample(bodyPoint);
                Vector4 lens = (Vector4)api.Lens.GetValue(view);
                Vector4 precipitation = (Vector4)api.Weather.GetValue(view);
                cloud = Contact(altitude, bottom, thickness, (float)api.MinTop.GetValue(deck), column.w,
                    (float)api.Weight.GetValue(view), (float)api.Frozen.GetValue(view),
                    lens.x > .5f ? lens.y + lens.z : 0, lens.x > .5f ? precipitation.x + precipitation.y : 0);
                return true;
            }
            catch (Exception e)
            {
                api = null;
                Debug.LogWarning("[ReCam] ReAtmo cloud sampling unavailable. " + e.Message);
                return false;
            }
        }

        internal static bool Fresh(int current, int rendered) => rendered >= 0 && (current == rendered || current - 1 == rendered);
        internal static bool InBounds(float x, float y, float extent) =>
            x >= -extent && x < extent && y >= -extent && y < extent;
        private static bool Valid(Vector3 v) => Finite(v.x) && Finite(v.y) && Finite(v.z);
        private static bool Finite(float f) => !float.IsNaN(f) && !float.IsInfinity(f);
        private static float Clamp(float x) => Math.Min(1, Math.Max(0, x));
        private static float Ramp(float x)
        {
            float t = Clamp(x);
            return t * t * (3 - 2 * t);
        }

        // ReAtmo stores a column integral, not the density at an individual voxel. Infer
        // a conservative vertical envelope from the local optical signal and deck limits.
        internal static float Contact(float altitude, float bottom, float thickness, float minTop,
            float optical, float volumeWeight, float frozen, float existingWater, float precipitation)
        {
            if (!(thickness > 0 && altitude > bottom && altitude < bottom + thickness && optical > .015f) ||
                !Finite(altitude) || !Finite(bottom) || !Finite(thickness) || !Finite(minTop) || !Finite(optical) ||
                !Finite(volumeWeight) || !Finite(frozen) || !Finite(existingWater) || !Finite(precipitation)) return 0;
            float h = (altitude - bottom) / thickness;
            float depth = Ramp((optical - .015f) / .48f);
            float top = Clamp(minTop) + (1 - Clamp(minTop)) * Ramp(optical / .72f);
            float envelope = Ramp(h / .095f) * Ramp((top - h) / .15f);
            float available = (1 - Ramp(existingWater / .36f)) * (1 - .8f * Clamp(precipitation));
            return Clamp(envelope * depth * Clamp(volumeWeight) * (1 - .75f * Clamp(frozen)) * available);
        }
    }
}
