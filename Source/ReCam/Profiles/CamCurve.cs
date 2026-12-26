using System;
using System.Collections.Generic;
using System.Globalization;

namespace ReCam
{
    // Managed evaluator lets headless config validation and LUT generation share one path.
    public sealed class CamCurve
    {
        private struct Point
        {
            public float Time, Value, InSlope, OutSlope, InWeight, OutWeight;
        }
        private readonly Point[] points;
        internal readonly ProfileBlock Source;
        public readonly float Zero;
        public readonly bool Loop;
        // TUFX serializes this value but evaluates its color curves in the unit interval.
        public readonly float Range;
        public int Count { get { return points.Length; } }

        public CamCurve(IEnumerable<string> keys, float zero = 0f, bool loop = false)
            : this(keys, zero, loop, 1, null) {}

        public CamCurve(IEnumerable<string> keys, float zero, bool loop, float range)
            : this(keys, zero, loop, range, null) {}

        internal CamCurve(IEnumerable<string> keys, float zero, bool loop, float range, ProfileBlock source)
        {
            Zero = ProfileNumbers.Finite(zero) ? zero : 0f;
            Range = ProfileNumbers.Finite(range) && range > 0 ? range : 1;
            Loop = loop;
            Source = source ?? new ProfileBlock("SPLINE");
            if (source == null)
            {
                Source.Values.Add(new KeyValuePair<string, string>("zero", Zero.ToString("R", CultureInfo.InvariantCulture)));
                Source.Values.Add(new KeyValuePair<string, string>("loop", Loop.ToString()));
                Source.Values.Add(new KeyValuePair<string, string>("range", Range.ToString("R", CultureInfo.InvariantCulture)));
            }
            var sorted = new SortedDictionary<float, Point>();
            foreach (var key in keys)
            {
                var parts = ProfileNumbers.Components(key);
                if (parts.Length < 2) continue;
                var point = new Point();
                if (!ProfileNumbers.TryFloat(parts[0], out point.Time) ||
                    !ProfileNumbers.TryFloat(parts[1], out point.Value)) continue;
                point.InSlope = Tangent(parts, 2);
                point.OutSlope = Tangent(parts, 3);
                point.InWeight = Weight(parts, 4);
                point.OutWeight = Weight(parts, 5);
                sorted[point.Time] = point;
            }
            points = new Point[sorted.Count];
            sorted.Values.CopyTo(points, 0);
            if (source == null)
                for(int i=0;i<points.Length;i++)
                    Source.Values.Add(new KeyValuePair<string, string>("key", Key(i)));
        }

        // TUFX's six-component reader cannot safely accept abbreviated or invalid input.
        public string Key(int index)
        {
            var point=points[index];
            return string.Format(CultureInfo.InvariantCulture,
                "{0:R},{1:R},{2:R},{3:R},{4:R},{5:R}",point.Time,point.Value,
                point.InSlope,point.OutSlope,point.InWeight,point.OutWeight);
        }

        private static float Tangent(string[] parts, int index)
        {
            if (index >= parts.Length) return 0f;
            if (string.Equals(parts[index],"Infinity",StringComparison.OrdinalIgnoreCase) ||
                string.Equals(parts[index],"-Infinity",StringComparison.OrdinalIgnoreCase)) return float.PositiveInfinity;
            float slope;
            return ProfileNumbers.TryFloat(parts[index], out slope) ? slope : 0f;
        }

        private static float Weight(string[] parts, int index)
        {
            float weight;
            return index < parts.Length && ProfileNumbers.TryFloat(parts[index], out weight) && weight > 0 && weight <= 1
                ? weight : 1f / 3f;
        }

        public float Evaluate(float x)
        {
            if (points.Length == 0 || !ProfileNumbers.Finite(x)) return Zero;
            if (points.Length == 1) return points[0].Value;
            if (Loop && (x < 0 || x > 1)) x -= (float)Math.Floor(x);

            int lo = 0, hi = points.Length - 1;
            Point a = points[lo], b = points[hi];
            if (x < a.Time || x > b.Time)
            {
                if (!Loop) return x < a.Time ? a.Value : b.Value;
                // Bridge the hue seam across the normalized domain.
                if (x < a.Time) b.Time -= 1f;
                else a.Time += 1f;
                return Segment(b, a, x);
            }
            while (hi - lo > 1)
            {
                int mid = lo + ((hi - lo) >> 1);
                if (x < points[mid].Time) hi = mid;
                else lo = mid;
            }
            return Segment(points[lo], points[hi], x);
        }

        private static float Segment(Point a, Point b, float x)
        {
            if (x <= a.Time) return a.Value;
            if (x >= b.Time) return b.Value;
            if (float.IsInfinity(a.OutSlope) || float.IsInfinity(b.InSlope)) return a.Value;
            float span = b.Time - a.Time;
            float t = (x - a.Time) / span;
            // Weighted handles parameterize time nonlinearly. Unweighted keys take the fast path.
            if (a.OutWeight != 1f / 3f || b.InWeight != 1f / 3f)
            {
                float min = 0, max = 1;
                for (int i = 0; i < 18; i++)
                {
                    float mid = (min + max) * .5f;
                    if (Cubic(0f, a.OutWeight, 1f - b.InWeight, 1f, mid) < t) min = mid;
                    else max = mid;
                }
                t = (min + max) * .5f;
            }
            float value = Cubic(a.Value, a.Value + span * a.OutSlope * a.OutWeight,
                                b.Value - span * b.InSlope * b.InWeight, b.Value, t);
            return ProfileNumbers.Finite(value) ? value : a.Value;
        }

        private static float Cubic(float a, float b, float c, float d, float t)
        {
            float u = 1f - t;
            return u * u * (u * a + 3f * t * b) + t * t * (3f * u * c + t * d);
        }
    }
}
