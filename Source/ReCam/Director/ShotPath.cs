using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace ReCam
{
    internal struct ShotKey
    {
        internal readonly double Time, Yaw, Pitch, Distance, Focal;

        internal ShotKey(double time, double yaw, double pitch, double distance, double focal)
        {
            Time = time;
            Yaw = yaw;
            Pitch = pitch;
            Distance = distance;
            Focal = focal;
        }

        public override string ToString() => string.Format(CultureInfo.InvariantCulture,
            "{0:R},{1:R},{2:R},{3:R},{4:R}", Time, Yaw, Pitch, Distance, Focal);
    }

    internal sealed class ShotPath
    {
        private readonly ShotKey[] keys;
        private readonly double[,] values, slope;
        internal double Duration => keys[keys.Length - 1].Time;
        internal int Count => keys.Length;
        internal ShotKey this[int index] => keys[index];

        private ShotPath(ShotKey[] keys)
        {
            this.keys = keys;
            values = new double[keys.Length, 4];
            slope = new double[keys.Length, 4];
            for (int i = 0; i < keys.Length; i++)
            {
                values[i, 0] = keys[i].Yaw;
                values[i, 1] = keys[i].Pitch;
                values[i, 2] = Math.Log(keys[i].Distance);
                values[i, 3] = Math.Log(keys[i].Focal);
            }
            // Monotone cubic Hermite interpolation, with stationary ends and
            // weighted harmonic derivatives for unevenly spaced interior keys.
            for (int i = 1; i + 1 < keys.Length; i++)
            {
                double a = keys[i].Time - keys[i - 1].Time;
                double b = keys[i + 1].Time - keys[i].Time;
                for (int j = 0; j < 4; j++)
                {
                    double left = (values[i, j] - values[i - 1, j]) / a;
                    double right = (values[i + 1, j] - values[i, j]) / b;
                    if (left * right > 0)
                        slope[i, j] = 3 * (a + b) / ((a + 2 * b) / left + (2 * a + b) / right);
                }
            }
        }

        internal string Retime(double seconds, out ShotPath result)
        {
            result = null;
            if (!(seconds >= .5 && seconds <= 300)) return "时长应为 0.5 到 300 秒。";
            if (seconds == Duration) { result = this; return null; }
            var scaled = new ShotKey[Count];
            for (int i = 0; i < Count; i++)
            {
                ShotKey key = keys[i];
                double t = i == Count - 1 ? seconds : key.Time / Duration * seconds;
                if (i > 0 && t <= scaled[i - 1].Time)
                    return "第 " + (i + 1) + " 行的时间必须晚于上一帧。";
                scaled[i] = new ShotKey(t, key.Yaw, key.Pitch, key.Distance, key.Focal);
            }
            // Rebuild time-dependent tangents without changing the camera or lens keys.
            result = new ShotPath(scaled);
            return null;
        }

        internal ShotKey Sample(double seconds)
        {
            if (seconds <= 0) return keys[0];
            if (seconds >= Duration) return keys[keys.Length - 1];
            int i = 0;
            while (seconds > keys[i + 1].Time) i++;
            double h = keys[i + 1].Time - keys[i].Time;
            double u = (seconds - keys[i].Time) / h;
            double weight = u * u * (3 - 2 * u);
            double tangent = h * u * (1 - u);
            double Value(int j) => values[i, j] * (1 - weight) + values[i + 1, j] * weight
                + tangent * ((1 - u) * slope[i, j] - u * slope[i + 1, j]);
            return new ShotKey(seconds, Value(0), Value(1), Math.Exp(Value(2)), Math.Exp(Value(3)));
        }

        internal static string Parse(string text, out ShotPath result)
        {
            result = null;
            if (string.IsNullOrWhiteSpace(text)) return "请提供至少两行关键帧。";
            if (text.Length > 8192) return "路径文本过长。最多支持 32 帧。";
            var keys = new List<ShotKey>();
            var numbers = new double[5];
            int line = 0;
            foreach (string input in text.Replace("\r\n", "\n").Replace('\r', '\n').Replace(';', '\n').Split('\n'))
            {
                line++;
                string row = input.Trim();
                if (row.Length == 0 || row == "```" || row == "```csv" || row == "```text") continue;
                if (keys.Count == 0 && string.Equals(row.Replace(" ", ""), "time,yaw,pitch,distance,focal",
                    StringComparison.OrdinalIgnoreCase)) continue;
                if (keys.Count == 32) return "关键帧不能超过 32 个。";
                string where = "第 " + line + " 行";
                var cells = row.Replace('，', ',').Split(',');
                if (cells.Length != 5) return where + "需要五个用逗号分隔的数字。";
                for (int j = 0; j < 5; j++)
                    if (!double.TryParse(cells[j], NumberStyles.Float, CultureInfo.InvariantCulture, out numbers[j])
                        || double.IsNaN(numbers[j]) || double.IsInfinity(numbers[j]))
                        return where + "的第 " + (j + 1) + " 列不是有效数字。";
                if (keys.Count == 0 && numbers[0] != 0) return "首帧时间应为 0 秒。";
                if (keys.Count > 0 && numbers[0] <= keys[keys.Count - 1].Time)
                    return where + "的时间必须晚于上一帧。";
                if (numbers[0] > 300) return "最长支持 300 秒。";
                if (Math.Abs(numbers[1]) > 3600) return where + "的环绕角应在 ±3600° 内。";
                if (Math.Abs(numbers[2]) > 89) return where + "的俯仰角应在 ±89° 内。";
                if (numbers[3] < 2 || numbers[3] > 60000) return where + "的距离应在 2 到 60000 米之间。";
                if (numbers[4] < 8 || numbers[4] > 2000) return where + "的焦距应在 8 到 2000 毫米之间。";
                keys.Add(new ShotKey(numbers[0], numbers[1], numbers[2], numbers[3], numbers[4]));
            }
            if (keys.Count < 2) return "至少需要两帧。";
            if (keys[keys.Count - 1].Time < 0.5) return "路径时长至少为 0.5 秒。";
            result = new ShotPath(keys.ToArray());
            return null;
        }

        public override string ToString()
        {
            var text = new StringBuilder();
            for (int i = 0; i < keys.Length; i++)
            {
                if (i > 0) text.Append('\n');
                text.Append(keys[i]);
            }
            return text.ToString();
        }
    }
}
