using System;
using static ReCam.SpatialMath;

internal static class Program
{
    private static int checks;
    private static void Expect(bool passed, string name)
    {
        if (!passed) throw new Exception(name);
        checks++;
    }

    private static void Main()
    {
        Expect(ResolveAA("tAa", true) == AA.Temporal, "abbreviation");
        Expect(ResolveAA("TemporalAntialiasing", false) == AA.Morphological, "TAA fallback");
        Expect(ResolveAA("SubpixelMorphologicalAntialiasing", true) == AA.Morphological, "morphological");
        Expect(ResolveAA("FastApproximateAntiAliasing", false) == AA.Fast, "FXAA");
        Expect(ResolveAA(null, true) == AA.None, "empty AA");
        Expect(AoSamples("Ultra") > AoSamples("Medium"), "AO quality");
        Expect(LensSamples("VeryLarge") > LensSamples("Medium"), "DOF quality");
        Expect(RaySteps("Lower") < RaySteps("Low") && RaySteps("Overkill") > RaySteps("Ultra"), "SSR quality");
        Expect(DefaultShutter == 270f && DefaultZBias == 1e-7f, "TUFX defaults");
        Expect(MultiScale("") && MultiScale("1") && MultiScale("MultiScaleVolumetricObscurance") &&
            !MultiScale("ScalableAmbientObscurance") && !MultiScale("0"), "ambient occlusion mode");
        Expect(ResolveAA("1", true) == AA.Fast && ResolveAA("2", true) == AA.Morphological &&
            ResolveAA("3", true) == AA.Temporal, "AA enum order");
        foreach (float aspect in new[] {4f/3,1.5f,16f/9,21f/9})
        foreach (float focal in new[] {8f,24f,50f,135f,300f,2000f})
        {
            float x = focal / 18f, y = x * aspect;
            float sensor = SensorHeight(x,y);
            Expect(Math.Abs(FocalFromProjection(x) - focal) < .001f,"real focal length");
            Expect(Math.Abs(sensor * aspect - 36) < .001f,"36mm gate");
            float widthRadius = CircleScale(focal,2.8f, 30, 1080, sensor);
            double expected = 1080 * aspect * focal * focal / (72.0 * 2.8 * (30000 - focal));
            Expect(Math.Abs(widthRadius - expected) < expected*.00001,"projection-consistent CoC");
        }
        float turn = (float)Math.Cos(.4 * Math.PI / 360);
        Expect(SmallTurn(turn, 1, 2) && !SmallTurn(turn, 110, 195), "telephoto history rejection");
        Expect(SmallTurn(-1,110,195) && !SmallTurn(.6f,1,2), "camera cut");
        Expect(SimilarScale(2,2.05f) && !SimilarScale(2,1.4f) && !SimilarScale(2,-2),"zoom cut");
        float scale = CircleScale(50, 2.8f, 10, 1080);
        Expect(Math.Abs(scale - 2.0190) < .002, "50mm, 2.8, 10m defocus");
        Expect(Math.Abs(scale - CircleScale(50, 5.6f, 10, 2160)) < .001, "resolution and aperture");
        Expect(!float.IsInfinity(CircleScale(100, 0, .1f, 1080)), "macro singularity");
        for (int initial = 0; initial < 8; ++initial)
        for (int request = 0; request < 8; ++request)
        for (int next = 0; next < 8; ++next)
        {
            int owned = 0, flags = UpdateFlags(initial, request, ref owned);
            Expect(flags == (initial | request), "initial request");
            flags = UpdateFlags(flags | 8, next, ref owned);
            Expect(flags == (initial | next | 8), "other mod additions");
            flags = UpdateFlags(flags, 0, ref owned);
            Expect(flags == (initial | 8) && owned == 0, "restore");
        }
        Console.WriteLine("Spatial tests passed: " + checks);
    }
}
