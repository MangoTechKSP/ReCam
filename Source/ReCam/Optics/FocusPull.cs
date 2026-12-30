using System;

namespace ReCam
{
    // Move the lens in optical power, so near and distant targets share the
    // same settling time without a sudden snap at the near end of the pull.
    internal struct FocusPull
    {
        double power;

        internal float Step(float metres, float seconds, float elapsed, bool continuous)
        {
            double target = 1.0 / metres;
            if (!continuous || power <= 0 || seconds <= 0)
            {
                power = target;
                return metres;
            }
            power = target + (power - target) * Math.Pow(.1, Math.Max(0, elapsed) / seconds);
            return (float)(1.0 / power);
        }
    }
}
