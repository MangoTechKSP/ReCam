using System;
using System.Collections.Generic;
using UnityEngine;

namespace ReCam
{
    internal sealed class AirPath
    {
        internal float Focus { get; private set; }
        internal Vector4 Air { get; private set; }
        internal Vector4 Jet { get; private set; }
        internal float PlumeRadius { get; private set; }
        internal Vector4 Heat { get; private set; }
        internal float TargetDepth { get; private set; }
        internal bool Visible => Air.x > 0.06f || Heat.x > 0.06f;

        private readonly List<ModuleEngines> engines = new List<ModuleEngines>(8);
        private Vessel owner;
        private int partCount;
        private float nextScan;
        private float seconds;
        private FocusPull pull;
        private Vessel focusSubject;
        private int focusFrame = -1;

        internal void Update(Camera camera, CameraSettings settings,bool replay=false,Vector3 target=default,
            double at=0,Vector3 nozzle=default,Vector3 axis=default,float thrust=0,bool maskPlume=false)
        {
            Air = Jet = Heat = Vector4.zero;
            PlumeRadius = 0;
            TargetDepth=0;
            var craft = HighLogic.LoadedSceneIsFlight && FlightGlobals.ready ? FlightGlobals.ActiveVessel : null;
            Vector3 eye = camera.transform.position;
            Vector3 forward = camera.transform.forward;
            Vector3 delta = replay ? target-eye : craft != null ? craft.CoM - eye : Vector3.zero;
            float z = Vector3.Dot(delta, forward);
            float autoFocus = z > 0.1f ? z : 1500f;
            TargetDepth=autoFocus;
            float minimum = settings.FocalLength * .0011f;
            Focus = Mathf.Max(minimum, settings.FocusDistance > 0 ? settings.FocusDistance : autoFocus);
            if (!replay && settings.DepthOfField && settings.FocusDistance <= 0 && craft != null)
            {
                int frame = Time.frameCount;
                bool continuous = focusSubject == craft && (frame == focusFrame || frame == focusFrame + 1);
                Focus = Mathf.Max(minimum, pull.Step(Focus, settings.FocusTime,
                    frame == focusFrame ? 0 : Time.unscaledDeltaTime, continuous));
                focusFrame = frame;
                focusSubject = craft;
            }
            else focusSubject = null;
            // A luminous exhaust remains visible in vacuum and with heat haze off.
            // Share the cached nozzle scan with atmospheric distortion.
            bool track = maskPlume && !replay && craft != null && craft.loaded && !craft.packed && z > 0;
            if (track) FindExhaust(camera, craft, settings);
            if (settings.Turbulence <= 0 || FlightGlobals.fetch == null) return;
            var body = craft != null ? craft.mainBody : FlightGlobals.GetHomeBody();
            if (body == null || !body.atmosphere || body.atmosphereDepth <= 0) return;
            if (z <= 0.1f) delta = forward * Focus;
            double h0 = body.GetAltitude(eye);
            double h1 = body.GetAltitude(eye + delta);
            if (Math.Min(h0, h1) >= body.atmosphereDepth) return;
            double pressure = Math.Min(3, Math.Max(0, body.atmospherePressureSeaLevel / 101.325));
            double layer = Math.Min(2400, body.atmosphereDepth / 32);
            double path = Seeing.Path(delta.magnitude, h0, h1, layer);
            float width = Seeing.FwhmPixels(path, pressure, settings.EquivalentFocalLength, camera.pixelWidth);
            float cap = camera.pixelHeight * 0.011f;
            if(replay) seconds=(float)(at*settings.FlowRate);
            else if (Time.timeScale > 0) seconds += settings.FlowRate * Mathf.Min(0.1f, Time.unscaledDeltaTime);
            float cells = Mathf.Clamp(45f * Mathf.Sqrt(200f / settings.EquivalentFocalLength), 13f, 72f);
            Air = new Vector4(Mathf.Min(cap, width * settings.Turbulence), seconds, cells, settings.Crosswind);

            if(settings.Exhaust<=0) return;
            if(replay)
            {
                if(thrust>.1f && h1<body.atmosphereDepth && z>0)
                    Project(camera,settings,nozzle,axis,thrust,(float)body.GetPressure(Math.Max(0,h1)));
                return;
            }
            if (!track && craft != null && craft.loaded && !craft.packed && h1 < body.atmosphereDepth && z > 0 &&
                craft.staticPressurekPa > 0.05)
                FindExhaust(camera, craft, settings);
        }

        // Group firing nozzles into a single projected, widening thermal plume.
        // Rescan parts only on staging, vessel changes or a slow refresh.
        private void FindExhaust(Camera camera, Vessel craft, CameraSettings settings)
        {
            if (owner != craft || partCount != craft.parts.Count || nextScan <= Time.unscaledTime)
            {
                owner = craft;
                partCount = craft.parts.Count;
                nextScan = Time.unscaledTime + 2f;
                engines.Clear();
                for (int i = 0; i < partCount; i++)
                {
                    Part part = craft.parts[i];
                    if (part == null) continue;
                    var modules = part.Modules;
                    for (int k = 0; k < modules.Count; k++)
                        if (modules[k] is ModuleEngines engine) engines.Add(engine);
                }
            }
            float thrust = 0;
            Vector3 point = Vector3.zero, axis = Vector3.zero;
            for (int i = 0; i < engines.Count; i++)
            {
                var engine = engines[i];
                if (engine == null || !engine.EngineIgnited || engine.flameout || engine.finalThrust <= 0.1f ||
                    engine.thrustTransforms == null || engine.thrustTransforms.Count == 0) continue;
                float weight = engine.finalThrust / engine.thrustTransforms.Count;
                for (int j = 0; j < engine.thrustTransforms.Count; j++)
                {
                    Transform nozzle = engine.thrustTransforms[j];
                    if (nozzle == null) continue;
                    point += nozzle.position * weight;
                    axis += nozzle.forward * weight;
                    thrust += weight;
                }
            }
            if (thrust < 0.1f) return;
            point /= thrust;
            Project(camera,settings,point,axis,thrust,(float)craft.staticPressurekPa);
        }
        private void Project(Camera camera,CameraSettings settings,Vector3 point,Vector3 axis,float thrust,float pressure)
        {
            if(axis.sqrMagnitude<1e-8f) return;
            float length = Mathf.Clamp(0.56f * Mathf.Sqrt(thrust), 2, 145);
            Vector3 start = camera.WorldToViewportPoint(point);
            Vector3 end = camera.WorldToViewportPoint(point + axis.normalized * length);
            if (start.z <= 0 || end.z <= 0) return;
            float size = length * settings.FocalLength * camera.aspect / (settings.SensorWidth * start.z);
            float radius = Mathf.Clamp(size * 0.13f, 0.001f, 0.18f);
            if (Mathf.Min(start.x, end.x) > 1 + radius * 3 || Mathf.Max(start.x, end.x) < -radius * 3 ||
                Mathf.Min(start.y, end.y) > 1 + radius * 3 || Mathf.Max(start.y, end.y) < -radius * 3) return;
            Jet = new Vector4(start.x, start.y, end.x - start.x, end.y - start.y);
            PlumeRadius = Mathf.Min(radius, .04f);
            if(pressure<=.05f || settings.Turbulence<=0 || settings.Exhaust<=0) return;
            float density = Mathf.Sqrt(Mathf.Clamp01(pressure / 101.325f));
            float gain = settings.Exhaust * settings.Turbulence * density * Mathf.Clamp01(size * 24f);
            Heat = new Vector4(camera.pixelHeight * Mathf.Min(0.009f, 0.0036f * gain), radius,start.z,end.z);
        }

        internal static Texture2D CreateField()
        {
            var noise = new Texture2D(128, 128, TextureFormat.RGBA32, false, true)
            {
                name = "ReCam Air",
                wrapMode = TextureWrapMode.Repeat,
                filterMode = FilterMode.Bilinear,
                hideFlags = HideFlags.HideAndDontSave
            };
            var pixels = new Color32[128 * 128];
            uint seed = 0x36f19d7;
            for (int i = 0; i < pixels.Length; i++)
            {
                seed ^= seed << 13;
                seed ^= seed >> 17;
                seed ^= seed << 5;
                pixels[i] = new Color32((byte)seed, (byte)(seed >> 8), (byte)(seed >> 16), (byte)(seed >> 24));
            }
            noise.SetPixels32(pixels);
            noise.Apply(false, true);
            return noise;
        }
    }
}
