using System;

namespace ReCam
{
    // Representative capture formats, not calibrations of specific commercial cameras.
    internal struct SensorFormat
    {
        internal readonly float Width,Height,Pitch,Well,Read,Dark;
        SensorFormat(float w,float h,float pitch,float well,float read,float dark)
        {
            Width=w; Height=h; Pitch=pitch; Well=well; Read=read; Dark=dark;
        }
        static readonly SensorFormat[] formats={
            // mm, mm, micrometres, electrons per pixel, RMS electrons, electrons/sec at 25 C
            new SensorFormat(36,24,6,65000,2,.12f),
            new SensorFormat(23.5f,15.7f,3.9f,34000,2,.24f),
            new SensorFormat(17.3f,13,3.34f,24500,1.9f,.28f),
            new SensorFormat(13.2f,8.8f,2.4f,14500,1.7f,.32f),
            new SensorFormat(9.6f,7.2f,1.2f,5400,1.45f,.4f),
            new SensorFormat(5.64f,4.23f,1.4f,4200,1.8f,.56f),
            new SensorFormat(43.8f,32.9f,5.3f,72000,2,.10f),
            new SensorFormat(23.5f,15.7f,3.76f,50000,1.3f,.04f)
        };
        internal static SensorFormat Get(int index) => formats[(uint)index<formats.Length?index:0];
        internal static int Count => formats.Length;
    }

    public sealed class CameraSettings
    {
        internal CameraSettings Snapshot() => (CameraSettings)MemberwiseClone();
        public int Sensor;
        public bool SensorNoise=true, Cooling;
        public float NoiseStrength=1, ChromaNoise=.3f, Temperature=-15, Integration;
        internal SensorFormat Format => SensorFormat.Get(Sensor);
        public float SensorWidth => Format.Width;
        public float EquivalentFocalLength => FocalLength*36f/SensorWidth;
        internal bool Noisy => SensorNoise && NoiseStrength>0;
        internal float DarkSeconds => Integration>0 ? Integration : 1f/Math.Max(.001f,ShutterSpeed);
        internal float DarkElectrons => Format.Dark*DarkSeconds*
            (float)Math.Pow(2,((Cooling || Sensor==7?Temperature:25)-25)/6.0);
        internal void CopySensor(CameraSettings other)
        {
            Sensor=other.Sensor; SensorNoise=other.SensorNoise; NoiseStrength=other.NoiseStrength;
            ChromaNoise=other.ChromaNoise; Cooling=other.Cooling; Temperature=other.Temperature;
            Integration=other.Integration;
        }
        public float FocalLength = 50f;
        public float Aperture = 5.6f;
        public float Turbulence = 1f;
        public float FocusDistance;
        // Seconds to close 90% of a focus or light change. Zero is instantaneous.
        public float FocusTime = .2f;
        public float BrightTime = .35f;
        public float DarkTime = .9f;
        internal bool LightResponse => BrightTime > 0 || DarkTime > 0;
        public float FocusTrim;
        public float Exposure;
        public float ShutterSpeed=500, Iso=100, Crosswind=6;
        public bool Diffraction=true;
        public float FlareStrength = 1f;
        public float Streaks=1, Halos=1, Ghosts=1, FlareThreshold=1.65f, StreakLength=1;
        internal bool Reflections => FlareStrength>0 && (Streaks>0 || Halos>0 || Ghosts>0);
        public float ReflectorAt=100, SpikeLength=1, FlowRate=1, Exhaust=1;
        public float SixAt=3.5f, EightAt=8;
        public int Lens;
        public int Spikes = -1;
        public bool AutoExposure;
        public bool DepthOfField;

        public bool IsReflector => Lens == 2 || (Lens == 0 && FocalLength > ReflectorAt);
        public int SpikeCount => Spikes >= 0 ? Spikes :
            IsReflector ? 4 : Aperture < SixAt ? 0 : Aperture < EightAt ? 6 : 8;

        internal float SpikeGain => SpikeCount == 0 ? 0f :
            IsReflector ? 0.92f : Math.Min(1.65f, 0.26f + Aperture * 0.085f);
        internal float SpikeLengthScale => SpikeLength*Math.Min(1.5f, 0.7f + Aperture * 0.04f);

        public void Clamp()
        {
            if((uint)Sensor>=SensorFormat.Count) Sensor=0;
            NoiseStrength=Safe(NoiseStrength,0,3,1);
            ChromaNoise=Safe(ChromaNoise,0,1,.3f);
            Temperature=Safe(Temperature,-40,15,-15);
            Integration=Safe(Integration,0,300,0);
            FocalLength = Safe(FocalLength, 8, 2000, 50);
            Aperture = Safe(Aperture, 1, 32, 5.6f);
            Turbulence = Safe(Turbulence, 0, 4, 1);
            FocusDistance = Safe(FocusDistance, 0, 100000, 0);
            FocusTime = Safe(FocusTime, 0, 3, .2f);
            BrightTime = Safe(BrightTime, 0, 5, .35f);
            DarkTime = Safe(DarkTime, 0, 5, .9f);
            FocusTrim=Safe(FocusTrim,-300,300,0);
            Exposure = Safe(Exposure, -5, 5, 0);
            ShutterSpeed=Safe(ShutterSpeed,15,8000,500);
            Iso=Safe(Iso,25,12800,100);
            Crosswind=Safe(Crosswind,-40,40,6);
            FlareStrength = Safe(FlareStrength, 0, 3, 1);
            Streaks=Safe(Streaks,0,3,1);
            Halos=Safe(Halos,0,3,1);
            Ghosts=Safe(Ghosts,0,3,1);
            FlareThreshold=Safe(FlareThreshold,1,8,1.65f);
            StreakLength=Safe(StreakLength,.2f,2,1);
            ReflectorAt=Safe(ReflectorAt,8,2000,100);
            SpikeLength=Safe(SpikeLength,.1f,2,1);
            FlowRate=Safe(FlowRate,0,4,1);
            Exhaust=Safe(Exhaust,0,4,1);
            SixAt=Safe(SixAt,1,31,3.5f);
            EightAt=Safe(EightAt,SixAt+.1f,32,8);
            if (Lens < 0 || Lens > 2) Lens = 0;
            if (Spikes != 0 && (Spikes < 4 || Spikes > 12 || Spikes % 2 != 0)) Spikes = -1;
        }

        private static float Safe(float value, float min, float max, float fallback) =>
            float.IsNaN(value) || float.IsInfinity(value) ? fallback : Math.Max(min, Math.Min(value, max));

        // Keep the selected gate width. Aspect controls the active vertical extent.
        public float VerticalFov(float aspect) => VerticalFov(FocalLength,aspect,SensorWidth);
        internal static float VerticalFov(float mm,float aspect) => VerticalFov(mm,aspect,36f);
        internal static float VerticalFov(float mm,float aspect,float width) =>
            (float)(360.0 / Math.PI * Math.Atan(.5*width / (mm * Math.Max(0.1f, aspect))));

        internal static float FocalFromVerticalFov(float degrees,float aspect) => FocalFromVerticalFov(degrees,aspect,36f);
        internal static float FocalFromVerticalFov(float degrees,float aspect,float width)
        {
            double angle = Math.Max(0.01, Math.Min(179, degrees)) * Math.PI / 360;
            return (float)(.5*width / (Math.Max(0.1f, aspect) * Math.Tan(angle)));
        }

        // Reference exposure: f/5.6, 1/500 s. ISO and EV never create photoelectrons.
        internal float RelativeLight
        {
            get
            {
                float ratio=5.6f/Aperture;
                return ratio*ratio*(500f/ShutterSpeed);
            }
        }
        internal float LinearGain => (float)(Math.Pow(2.0,Exposure)*(Iso/100.0)*(AutoExposure?1f:RelativeLight));
        internal float ReadVariance => Format.Read*Format.Read+DarkElectrons;
        internal float OutputPerElectron(float linearGain) => linearGain/(Format.Well*RelativeLight);
        // RMS noise divided by the mean signal of an unclipped 18% gray patch.
        internal float GrayNoise
        {
            get
            {
                if(!Noisy) return 0;
                float electrons=.18f*Format.Well*RelativeLight;
                return NoiseStrength*(float)Math.Sqrt(electrons+ReadVariance)/electrons;
            }
        }

        // First minimum of the Airy pattern at 550 nm.
        internal float AiryRadius(int width) => Diffraction ? 1.22f*.00055f*Aperture*width/SensorWidth : 0;

        // Sensor displacement in micrometres. Its sign offsets the thin-lens focus plane.
        internal float FocusOffsetPixels(int width) => FocusTrim*.001f*width/(2*SensorWidth*Aperture);

        // Thin-lens blur radius = coefficient * abs(1 - focus / z).
        internal float DefocusRadius(float focusMetres, int width)
        {
            float f = FocalLength;
            return (0.5f * width / SensorWidth) * f * f /
                (Aperture * Math.Max(1f, focusMetres * 1000f - f));
        }
    }

    internal static class Seeing
    {
        // Integrate an exponentially stratified Cn² profile along a slant path.
        // The limiting form keeps horizontal rays stable near equal elevations.
        internal static double Path(double metres, double eyeHeight, double targetHeight, double layerHeight)
        {
            if (metres <= 0 || layerHeight <= 0) return 0;
            double a = Math.Max(0, eyeHeight) / layerHeight;
            double b = Math.Max(0, targetHeight) / layerHeight;
            double delta = Math.Abs(a - b);
            double weight = Math.Exp(-Math.Min(a, b));
            return metres * weight * (delta < 1e-5 ? 1 : (1 - Math.Exp(-delta)) / delta);
        }

        // Short shutters freeze moving cells. Longer exposures trade displacement for blur.
        internal static float FrozenFraction(float fwhm,float focalLength,int pixels,float wind,float reciprocalSeconds)
        {
            if(fwhm<=0 || pixels<=0 || focalLength<=0 || reciprocalSeconds<=0) return 1;
            double r0=.98*550e-9*focalLength*pixels/(36*fwhm);
            double ratio=Math.Max(0.5,Math.Abs(wind))/(.314*r0*reciprocalSeconds);
            return (float)(1/Math.Sqrt(1+ratio));
        }

        internal static float FwhmPixels(double path, double pressureRatio, float focalLength, int width)
        {
            if (!(path > 0) || !(pressureRatio > 0)) return 0;
            const double wavelength = 550e-9;
            const double waveNumber = 2 * Math.PI / wavelength;
            // Daytime near-ground reference strength, in m^(-2/3).
            double integral = 2e-14 * path * pressureRatio * pressureRatio;
            double angle = 0.98 * wavelength * Math.Pow(0.423 * waveNumber * waveNumber * integral, 0.6);
            return (float)(width * focalLength / 36.0 * angle);
        }
    }
}
