using System;
using System.Text;

namespace ReCam
{
    internal enum Move
    {
        Orbit, Push, Pull, Follow, DollyZoom, Launch, Recovery, Ground, Over, Reverse, Spiral
    }

    internal static class ShotTemplates
    {
        internal static string Build(Move move, double seconds, double yaw, double pitch,
            double distance, double focal, double size)
        {
            var result = new StringBuilder();
            double frame = Math.Max(12, size) * focal / 13;
            void Add(double at, double azimuth, double elevation, double metres, double mm)
            {
                if (result.Length > 0) result.Append('\n');
                result.Append(new ShotKey(Math.Round(at * seconds, 4), Math.Round(azimuth, 2),
                    Math.Round(Math.Max(-89, Math.Min(89, elevation)), 2),
                    Math.Round(Math.Max(2, Math.Min(60000, metres)), 2),
                    Math.Round(Math.Max(8, Math.Min(2000, mm)), 2)));
            }
            switch (move)
            {
                case Move.Launch:
                    Add(0, 0, 0, frame * 1.4, focal);
                    Add(.38, 13, -6, frame * 1.25, focal * 1.1);
                    Add(1, 47, -32, frame * 2.3, focal * 1.65);
                    break;
                case Move.Recovery:
                    Add(0, -72, 68, frame * 2.7, focal * 1.2);
                    Add(.52, 0, 32, frame * 1.55, focal);
                    Add(1, 68, 6, frame * 1.04, focal * .85);
                    break;
                case Move.Ground:
                    double far = Math.Max(1600, Math.Min(45000, size * 45));
                    double zoom = 12 * far / Math.Max(15, size);
                    Add(0, 0, 1, far, zoom * .8);
                    Add(1, 0, 1, far, zoom * 1.15);
                    break;
                case Move.Over:
                case Move.Reverse:
                    int sign = move == Move.Over ? 1 : -1;
                    Add(0, 0, 5, frame * 1.5, focal);
                    Add(.42, 12 * sign, 82, frame * 1.12, focal);
                    Add(.50, 90 * sign, 89, frame * 1.08, focal);
                    Add(.58, 168 * sign, 82, frame * 1.12, focal);
                    Add(1, 180 * sign, 5, frame * 1.5, focal);
                    break;
                case Move.Spiral:
                    Add(0, 0, 42, frame * 3, focal * 1.6);
                    Add(.50, 200, 23, frame * 1.9, focal * 1.3);
                    Add(1, 420, 4, frame, focal * .8);
                    break;
                case Move.DollyZoom:
                    // The distance and focal length curves share the same log
                    // derivative, keeping the projected target size constant.
                    double scale = focal <= 800 && distance <= 24000 ? 2.5 : .5;
                    if (distance * scale < 2 || focal * scale < 8)
                    {
                        distance = frame;
                        scale = focal > 800 ? .5 : 2;
                    }
                    Add(0, 0, pitch, distance, focal);
                    Add(1, 0, pitch, distance * scale, focal * scale);
                    break;
                default:
                    Add(0, 0, pitch, distance, focal);
                    double ratio = move == Move.Push ? .45 : move == Move.Pull ? 2.4 : 1;
                    Add(1, move == Move.Orbit ? yaw : 0, pitch, distance * ratio, focal);
                    break;
            }
            return result.ToString();
        }
    }
}
