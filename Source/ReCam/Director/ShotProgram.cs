using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace ReCam
{
    internal enum ShotOp { Start, Orbit, Pitch, Dolly, Zoom, Hold, Move }

    // Start and Move describe an absolute pose. Single-axis commands carry
    // signed changes, so moving a block also changes its starting point.
    internal sealed class ShotBlock
    {
        internal ShotOp Op;
        internal double Seconds, Yaw, Pitch, Distance, Focal;

        internal ShotBlock(ShotOp op)
        {
            Op = op;
            Seconds = op == ShotOp.Start ? 0 : 6;
            switch (op)
            {
                case ShotOp.Start:
                case ShotOp.Move: Pitch = 12; Distance = 125; Focal = 50; break;
                case ShotOp.Orbit: Yaw = 45; break;
                case ShotOp.Pitch: Pitch = 5; break;
                case ShotOp.Dolly: Distance = 25; break;
                case ShotOp.Zoom: Focal = 15; break;
            }
        }

        internal ShotBlock Copy() => (ShotBlock)MemberwiseClone();
    }

    // A bounded, data-only language. Each instruction contributes one key
    // to the same smooth ShotPath used by presets and the CSV editor.
    internal static class ShotProgram
    {
        internal const string Example = "start 0 12 125 50\nhold 3\norbit 20 100\npitch 6 8\n" +
            "dolly 8 -45\nzoom 6 30\nmove 14 180 10 160 60\nhold 3";
        const int MaxKeys = 32;
        const string MissingStart = "首行必须用 start 设置起点。";
        const string DuplicateStart = "只能在首行设置起点。";
        const string Unknown = "未知的运镜指令。";
        const string InvalidNumber = "参数必须是有限数字。";
        static readonly string[] Names = { "start", "orbit", "pitch", "dolly", "zoom", "hold", "move" };
        static readonly Dictionary<string, ShotOp> Commands = new Dictionary<string, ShotOp>(StringComparer.OrdinalIgnoreCase)
        {
            ["起点"] = ShotOp.Start, ["起點"] = ShotOp.Start, ["环绕"] = ShotOp.Orbit, ["環繞"] = ShotOp.Orbit,
            ["俯仰"] = ShotOp.Pitch, ["推拉"] = ShotOp.Dolly, ["变焦"] = ShotOp.Zoom, ["變焦"] = ShotOp.Zoom,
            ["等待"] = ShotOp.Hold, ["等候"] = ShotOp.Hold, ["移动"] = ShotOp.Move, ["移動"] = ShotOp.Move,
            ["组合运动"] = ShotOp.Move, ["組合運動"] = ShotOp.Move
        };
        static readonly char[] Separators = { ' ', '\t', '　', ',' };

        static ShotProgram()
        {
            for (int i = 0; i < Names.Length; i++) Commands.Add(Names[i], (ShotOp)i);
        }

        // Syntax and structure are checked here. Numeric ranges that depend on
        // the order of blocks are checked only when compiling the whole shot.
        internal static bool TryParse(string source, out List<ShotBlock> blocks, out int errorLine, out string error)
            => Read(source, null, out blocks, out errorLine, out error);

        static bool Read(string source, List<int> lines, out List<ShotBlock> blocks, out int errorLine, out string error)
        {
            blocks = null;
            errorLine = 1;
            error = null;
            if (string.IsNullOrWhiteSpace(source)) { error = MissingStart; return false; }
            if (source.Length > 8192) { error = "路径文本过长。最多支持 32 帧。"; return false; }
            var result = new List<ShotBlock>();
            var values = new double[5];
            int line = 0;
            foreach (string raw in source.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n'))
            {
                line++;
                int end = raw.IndexOf('#');
                int slash = raw.IndexOf("//", StringComparison.Ordinal);
                if (slash >= 0 && (end < 0 || slash < end)) end = slash;
                string row = (end < 0 ? raw : raw.Substring(0, end)).Trim();
                if (row.Length == 0) continue;
                errorLine = line;
                if (result.Count == MaxKeys) { error = "关键帧不能超过 32 个。"; return false; }
                row = row.Replace('，', ',').Replace('．', '.').Replace('−', '-').Replace('－', '-').Replace('＋', '+');
                if (row.IndexOf(',') >= 0 && Array.Exists(row.Split(','), string.IsNullOrWhiteSpace))
                { error = InvalidNumber; return false; }
                var fields = row.Split(Separators, StringSplitOptions.RemoveEmptyEntries);
                if (fields.Length == 0 || !Commands.TryGetValue(fields[0], out ShotOp op))
                { error = Unknown; return false; }
                if ((op == ShotOp.Start) != (result.Count == 0))
                { error = result.Count == 0 ? MissingStart : DuplicateStart; return false; }
                int count = op == ShotOp.Start ? 4 : op == ShotOp.Move ? 5 : op == ShotOp.Hold ? 1 : 2;
                if (fields.Length != count + 1)
                {
                    error = op == ShotOp.Start ? "start 需要环绕角、俯仰角、距离和焦距。" :
                        op == ShotOp.Move ? "move 需要秒数、环绕角、俯仰角、距离和焦距。" :
                        op == ShotOp.Hold ? "hold 只需要持续秒数。" : "请输入持续秒数和变化量。";
                    return false;
                }
                for (int i = 0; i < count; i++)
                {
                    string token = fields[i + 1];
                    if (token.IndexOf('\0') >= 0 || !double.TryParse(token, NumberStyles.Float,
                        CultureInfo.InvariantCulture, out values[i]) || !Finite(values[i]))
                    { error = InvalidNumber; return false; }
                }
                var block = new ShotBlock(op);
                if (op != ShotOp.Start) block.Seconds = values[0];
                switch (op)
                {
                    case ShotOp.Start:
                    case ShotOp.Move:
                        int offset = count - 4;
                        block.Yaw = values[offset];
                        block.Pitch = values[offset + 1];
                        block.Distance = values[offset + 2];
                        block.Focal = values[offset + 3];
                        break;
                    case ShotOp.Orbit: block.Yaw = values[1]; break;
                    case ShotOp.Pitch: block.Pitch = values[1]; break;
                    case ShotOp.Dolly: block.Distance = values[1]; break;
                    case ShotOp.Zoom: block.Focal = values[1]; break;
                }
                result.Add(block);
                lines?.Add(line);
            }
            if (result.Count == 0) { error = MissingStart; return false; }
            blocks = result;
            errorLine = 0;
            return true;
        }

        internal static string Format(IList<ShotBlock> blocks)
        {
            var text = new StringBuilder();
            void Append(double value) => text.Append(' ').Append(value.ToString("R", CultureInfo.InvariantCulture));
            foreach (ShotBlock block in blocks)
            {
                if (text.Length != 0) text.Append('\n');
                text.Append(Names[(int)block.Op]);
                if (block.Op != ShotOp.Start) Append(block.Seconds);
                switch (block.Op)
                {
                    case ShotOp.Start:
                    case ShotOp.Move:
                        Append(block.Yaw); Append(block.Pitch); Append(block.Distance); Append(block.Focal);
                        break;
                    case ShotOp.Orbit: Append(block.Yaw); break;
                    case ShotOp.Pitch: Append(block.Pitch); break;
                    case ShotOp.Dolly: Append(block.Distance); break;
                    case ShotOp.Zoom: Append(block.Focal); break;
                }
            }
            return text.ToString();
        }

        internal static List<ShotBlock> FromPath(ShotPath path)
        {
            var blocks = new List<ShotBlock>(path.Count);
            for (int i = 0; i < path.Count; i++)
            {
                var key = path[i];
                blocks.Add(new ShotBlock(i == 0 ? ShotOp.Start : ShotOp.Move)
                {
                    Seconds = i == 0 ? 0 : key.Time - path[i - 1].Time,
                    Yaw = key.Yaw, Pitch = key.Pitch, Distance = key.Distance, Focal = key.Focal
                });
            }
            return blocks;
        }

        internal static bool TryCompile(string source, out string csv, out double duration, out int errorLine, out string error)
        {
            csv = null;
            duration = 0;
            var lines = new List<int>();
            if (!Read(source, lines, out var blocks, out errorLine, out error)) return false;
            if (TryCompile(blocks, out csv, out duration, out errorLine, out error)) return true;
            errorLine = lines[errorLine - 1];
            return false;
        }

        static bool Finite(double value) => !double.IsInfinity(value) && !double.IsNaN(value);

        internal static bool TryCompile(IList<ShotBlock> blocks, out string csv, out double duration,
            out int errorLine, out string error)
        {
            csv = null;
            duration = 0;
            errorLine = 1;
            error = null;
            if (blocks == null || blocks.Count == 0) { error = MissingStart; return false; }
            var text = new StringBuilder();
            double time = 0, rounding = 0, yaw = 0, pitch = 0, distance = 0, focal = 0;
            for (int i = 0; i < blocks.Count; i++)
            {
                errorLine = i + 1;
                if (i == MaxKeys) { error = "关键帧不能超过 32 个。"; return false; }
                ShotBlock b = blocks[i];
                if (b == null || (uint)b.Op >= Names.Length) { error = Unknown; return false; }
                if ((b.Op == ShotOp.Start) != (i == 0))
                { error = i == 0 ? MissingStart : DuplicateStart; return false; }
                if (i > 0)
                {
                    if (!Finite(b.Seconds)) { error = InvalidNumber; return false; }
                    // Compensate cumulative roundoff so ten 0.05 s steps reach
                    // the half-second boundary. Even a full -3600 to +3600
                    // degree turn needs a finite slope in ShotPath.
                    double step = b.Seconds - rounding;
                    double end = time + step;
                    if (b.Seconds <= 0 || end <= time || !Finite(7200 / b.Seconds))
                    { error = "每步的时长必须大于 0 秒。"; return false; }
                    rounding = (end - time) - step;
                    time = end;
                    if (time > 300) { error = "最长支持 300 秒。"; return false; }
                    text.Append('\n');
                }
                switch (b.Op)
                {
                    case ShotOp.Start:
                    case ShotOp.Move:
                        yaw = b.Yaw; pitch = b.Pitch; distance = b.Distance; focal = b.Focal;
                        break;
                    case ShotOp.Orbit: yaw += b.Yaw; break;
                    case ShotOp.Pitch: pitch += b.Pitch; break;
                    case ShotOp.Dolly: distance += b.Distance; break;
                    case ShotOp.Zoom: focal += b.Focal; break;
                }
                if (!Finite(yaw) || !Finite(pitch) || !Finite(distance) || !Finite(focal))
                { error = InvalidNumber; return false; }
                if (Math.Abs(yaw) > 3600) { error = "的环绕角应在 ±3600° 内。"; return false; }
                if (Math.Abs(pitch) > 89) { error = "的俯仰角应在 ±89° 内。"; return false; }
                if (distance < 2 || distance > 60000) { error = "的距离应在 2 到 60000 米之间。"; return false; }
                if (focal < 8 || focal > 2000) { error = "的焦距应在 8 到 2000 毫米之间。"; return false; }
                text.Append(new ShotKey(time, yaw, pitch, distance, focal));
            }
            if (blocks.Count < 2) { error = "至少需要两帧。"; return false; }
            if (time < .5) { error = "路径时长至少为 0.5 秒。"; return false; }
            csv = text.ToString();
            duration = time;
            errorLine = 0;
            return true;
        }
    }
}
