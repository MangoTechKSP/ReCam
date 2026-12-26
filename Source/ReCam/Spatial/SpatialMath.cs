using System;

namespace ReCam
{
    internal static class SpatialMath
    {
        internal enum AA { None, Fast, Morphological, Temporal }

        internal static bool Is(string value, string name)
            => string.Equals(value, name, StringComparison.OrdinalIgnoreCase);

        internal static AA ResolveAA(string mode, bool vectors)
        {
            if (Is(mode, "FastApproximateAntialiasing") || Is(mode, "FXAA") || mode == "1")
                return AA.Fast;
            if (Is(mode, "SubpixelMorphologicalAntialiasing") || Is(mode, "SMAA") || mode == "2")
                return AA.Morphological;
            if (Is(mode, "TemporalAntialiasing") || Is(mode, "TAA") || mode == "3")
                return vectors ? AA.Temporal : AA.Morphological;
            return AA.None;
        }

        // Fixed profile lenses use a 24 mm vertical gate. Tracking uses ReCam's actual
        // 36 mm horizontal gate, including off-centre and anamorphic projections.
        internal static float FocalFromProjection(float m00) => Math.Max(.01f, Math.Abs(m00) * 18f);
        internal static float SensorHeight(float m00, float m11) =>
            36f * Math.Max(.0001f, Math.Abs(m00)) / Math.Max(.0001f, Math.Abs(m11));

        // Signed radius at a given depth is this scale times (1 - focusDistance / depth).
        internal static float CircleScale(float lensMm, float fStop, float focusMetres, int imageHeight, float sensorHeightMm = 24)
        {
            double f = lensMm * .001;
            return (float)(imageHeight * f * f / (.002 * Math.Max(.01, sensorHeightMm) *
                Math.Max(.05, fStop) * Math.Max(.001, focusMetres - f)));
        }

        // Same angular displacement can be a few pixels at 8 mm and an entire frame
        // at 2000 mm. Test quaternion half-angle against the narrower projection axis.
        internal static bool SmallTurn(float dot, float m00, float m11)
            => 1f - dot * dot < Math.Min(.0591f, .16f / (1f + Math.Max(m00 * m00, m11 * m11)));

        internal static bool SimilarScale(float before, float after)
            => Math.Abs(after - before) <= Math.Abs(before) * .10f;

        internal const float DefaultShutter = 270f;
        internal const float DefaultZBias = 1e-7f;
        internal static bool MultiScale(string mode)
            => string.IsNullOrEmpty(mode) || Is(mode, "MultiScaleVolumetricObscurance") || mode == "1";

        internal static int AoSamples(string quality)
        {
            if (Is(quality, "Lowest") || quality == "0") return 6;
            if (Is(quality, "Low") || quality == "1") return 8;
            if (Is(quality, "High") || quality == "3") return 16;
            if (Is(quality, "Ultra") || Is(quality, "Highest") || quality == "4") return 24;
            return 12;
        }

        internal static int LensSamples(string kernel)
        {
            if (Is(kernel, "Small") || kernel == "0") return 8;
            if (Is(kernel, "Large") || kernel == "2") return 20;
            if (Is(kernel, "VeryLarge") || kernel == "3") return 32;
            return 12;
        }

        internal static int RaySteps(string preset)
        {
            if (Is(preset, "Lower")) return 12;
            if (Is(preset, "Low")) return 20;
            if (Is(preset, "High")) return 48;
            if (Is(preset, "Higher")) return 64;
            if (Is(preset, "Ultra")) return 96;
            if (Is(preset, "Overkill")) return 128;
            return 32;
        }

        // Track just the flags newly acquired by this effect. Keep later, independent camera flags.
        internal static int UpdateFlags(int existing, int requested, ref int owned)
        {
            int result = (existing & ~owned) | requested;
            owned = (owned | ~existing) & requested;
            return result;
        }
    }
}
