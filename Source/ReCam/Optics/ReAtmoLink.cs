using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace ReCam
{
    // ReAtmo owns the solar disc, clouds, occultations, depth and command buffers.
    // Change the transient optics profiles only. Never set a persistent feature flag.
    internal sealed class ReAtmoLink : IDisposable
    {
        private const BindingFlags InstanceFields =
            BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        private readonly List<StyleLease> leases = new List<StyleLease>();
        private readonly object[] arguments = new object[1];
        private Func<bool> active, canRender;
        private Func<object> primary;
        private MethodInfo styleFor;
        private FieldInfo config, lampStyle;
        private PropertyInfo bodies, features;
        private Type flareFeature;
        private object lamps, lastPrimary;
        private bool unavailable;
        private float nextScan;
        private bool previousMirror;
        private int previousCount;
        private float previousAperture, previousGain,previousLength;

        internal bool Linked { get; private set; }
        internal bool AllowFallback { get; private set; } = true;

        internal ReAtmoLink()
        {
            foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                if (assembly.GetName().Name != "ReAtmo") continue;
                try
                {
                    Type scene = assembly.GetType("ReAtmo.ReAtmoScene", true);
                    Type styles = assembly.GetType("ReAtmo.Flares.SunFlareStyles", true);
                    active = (Func<bool>)Delegate.CreateDelegate(typeof(Func<bool>),
                        scene.GetProperty("Active").GetGetMethod());
                    primary = (Func<object>)Delegate.CreateDelegate(typeof(Func<object>), styles.GetMethod("Primary"));
                    styleFor = styles.GetMethod("For");
                    bodies = assembly.GetType("ReAtmo.BodyRegistry", true).GetProperty("All");
                    config = assembly.GetType("ReAtmo.BodyBinding", true).GetField("Config");
                    features = assembly.GetType("ReAtmo.Rendering.FeatureRegistry", true).GetProperty("All");
                    flareFeature = assembly.GetType("ReAtmo.Flares.SunFlareFeature", true);
                }
                catch (Exception e) { Incompatible(e); }
                return;
            }
        }

        private void FindFeature()
        {
            var all = (IList)features.GetValue(null, null);
            for (int i = 0; i < all.Count; i++)
            {
                object feature = all[i];
                if (!flareFeature.IsInstanceOfType(feature)) continue;
                PropertyInfo enabled = flareFeature.GetProperty("CanReplaceFlare", InstanceFields)
                    ?? flareFeature.GetProperty("IsRunning");
                canRender = (Func<bool>)Delegate.CreateDelegate(typeof(Func<bool>), feature,
                    enabled.GetGetMethod(true));

                // Optional. Earlier releases have no vessel-light ghosts.
                lamps = flareFeature.GetField("lamps", InstanceFields)?.GetValue(feature);
                lampStyle = lamps?.GetType().GetField("optics", InstanceFields);
                break;
            }
        }

        internal void Update(CameraSettings settings, float now)
        {
            if (unavailable || active == null) return;
            try
            {
                if (canRender == null) FindFeature();
                if (!active() || canRender == null || !canRender())
                {
                    AllowFallback = true;
                    Dispose();
                    return;
                }
                AllowFallback = false;
                object sun = primary();
                if (now >= nextScan || sun != lastPrimary)
                {
                    lastPrimary = sun;
                    nextScan = now + 1f;
                    Refresh(sun, settings);
                }
                if (previousMirror != settings.IsReflector || previousCount != settings.SpikeCount ||
                    previousLength!=settings.SpikeLength || previousAperture != settings.Aperture || previousGain != settings.FlareStrength)
                {
                    previousLength=settings.SpikeLength;
                    for (int i = 0; i < leases.Count; i++) leases[i].Apply(settings);
                    previousMirror = settings.IsReflector;
                    previousCount = settings.SpikeCount;
                    previousAperture = settings.Aperture;
                    previousGain = settings.FlareStrength;
                }
            }
            catch (Exception e) { Incompatible(e); }
        }

        private void Refresh(object sun, CameraSettings settings)
        {
            for (int i = 0; i < leases.Count; i++) leases[i].Present = false;
            Add(sun, settings);
            var all = (IList)bodies.GetValue(null, null);
            for (int i = 0; i < all.Count; i++)
            {
                arguments[0] = config.GetValue(all[i]);
                if (arguments[0] != null) Add(styleFor.Invoke(null, arguments), settings);
            }
            arguments[0] = null;
            Linked = false;
            for (int i = 0; i < leases.Count; i++) Linked |= leases[i].Present;
            Add(lampStyle?.GetValue(lamps), settings, vesselLight: true);
            for (int i = leases.Count - 1; i >= 0; i--)
            {
                if (leases[i].Present) continue;
                leases[i].Dispose();
                leases.RemoveAt(i);
            }
        }

        private void Add(object style, CameraSettings settings, bool vesselLight = false)
        {
            if (style == null) return;
            for (int i = 0; i < leases.Count; i++)
            {
                if (leases[i].Style != style) continue;
                leases[i].Present = true;
                return;
            }
            var lease = new StyleLease(style, vesselLight);
            leases.Add(lease);
            lease.Apply(settings);
        }

        private void Incompatible(Exception e)
        {
            unavailable = true;
            AllowFallback = false;
            Dispose();
            Debug.LogWarning("[ReCam] ReAtmo optics API unavailable. Leaving its flares in control. " + e.Message);
        }

        public void Dispose()
        {
            for (int i = 0; i < leases.Count; i++) leases[i].Dispose();
            leases.Clear();
            lastPrimary = null;
            nextScan = 0;
            Linked = false;
        }
    }

    // Track writes per property so another mod's later changes survive release.
    internal sealed class StyleLease : IDisposable
    {
        internal readonly object Style;
        private readonly bool vesselLight;
        internal bool Present = true;

        private static readonly string[] Names =
        {
            "Spikes", "Blades", "SpikeIntensity", "SpikeLength", "Glow", "Rays", "Ghosts", "Halo", "Streak"
        };
        private readonly FieldInfo[] fields = new FieldInfo[Names.Length];
        private readonly object[] original = new object[Names.Length], written = new object[Names.Length];

        internal StyleLease(object style, bool vesselLight = false)
        {
            Style = style;
            this.vesselLight = vesselLight;
            Type type = style.GetType();
            for (int i = 0; i < Names.Length; i++)
            {
                var field = type.GetField(Names[i]);
                if (field == null || field.IsInitOnly || field.FieldType != (i < 2 ? typeof(int) : typeof(float)))
                    throw new MissingFieldException(type.Name, Names[i]);
                fields[i] = field;
                original[i] = field.GetValue(style);
            }
        }

        internal void Apply(CameraSettings settings)
        {
            float gain = settings.FlareStrength;
            for (int i = 0; i < fields.Length; i++)
            {
                // External lamps keep their native glow and ghosts. Only mute
                // their rays while the live lens is active. Plumes never bind here.
                if (vesselLight && Names[i] != "Spikes" && Names[i] != "SpikeIntensity" && Names[i] != "Rays")
                    continue;
                object current = fields[i].GetValue(Style);
                if (written[i] != null && !Equals(current, written[i])) original[i] = current;
                object value;
                if (vesselLight) value = Names[i] == "Spikes" ? (object)0 : 0f;
                else if (i < 2) value = settings.SpikeCount;
                else
                {
                    float scale = gain;
                    if (i == 2) scale *= settings.SpikeGain;
                    if (i == 3) scale = settings.SpikeLengthScale;
                    if (i >= 6 && settings.IsReflector) scale = 0;
                    value = (float)original[i] * scale;
                }
                fields[i].SetValue(Style, value);
                written[i] = value;
            }
        }

        public void Dispose()
        {
            for (int i = 0; i < fields.Length; i++)
            {
                if (written[i] != null && Equals(fields[i].GetValue(Style), written[i]))
                    fields[i].SetValue(Style, original[i]);
                written[i] = null;
            }
        }
    }
}
