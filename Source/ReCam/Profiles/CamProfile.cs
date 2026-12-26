using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace ReCam
{
    // No KSP types: the same profile and effect lookups run in editor render tests.
    public sealed class CamProfile
    {
        public string Name;
        public bool Hdr;
        public string Antialiasing = "None", SecondaryAntialiasing = "None";
        public CamEffect PrimaryAA = new CamEffect("Antialiasing");
        public CamEffect SecondaryAA = new CamEffect("SecondaryCameraAntialiasing");
        public readonly Dictionary<string, CamEffect> Effects =
            new Dictionary<string, CamEffect>(StringComparer.OrdinalIgnoreCase);
        internal readonly CamEffect Metadata = new CamEffect();

        public CamEffect Get(string name)
        {
            CamEffect e;
            return Effects.TryGetValue(name, out e) && e.Enabled ? e : null;
        }

        public CamEffect Ensure(string name)
        {
            CamEffect e;
            if (!Effects.TryGetValue(name, out e))
                Effects.Add(name, e = new CamEffect(name));
            e.Enabled = true;
            return e;
        }

        public CamProfile Clone()
        {
            var copy = new CamProfile
            {
                Name = Name, Hdr = Hdr, Antialiasing = Antialiasing,
                SecondaryAntialiasing = SecondaryAntialiasing,
                PrimaryAA = PrimaryAA.Clone(), SecondaryAA = SecondaryAA.Clone()
            };
            foreach (var item in Effects)
                copy.Effects.Add(item.Key, item.Value.Clone());
            Metadata.CopyInto(copy.Metadata);
            return copy;
        }
    }

    public sealed class CamEffect
    {
        public string Name;
        public bool Enabled = true;
        public readonly Dictionary<string, string> Values =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        public readonly Dictionary<string, CamCurve> Curves =
            new Dictionary<string, CamCurve>(StringComparer.OrdinalIgnoreCase);

        // Extra nodes are immutable snapshots. Never keep a live GameDatabase ConfigNode.
        internal readonly List<ProfileBlock> Extra = new List<ProfileBlock>();
        private Dictionary<string, ParsedVector> vectors;
        private Dictionary<string, ParsedFloat> numbers;
        private struct ParsedVector { public string Source; public Vector4 Value; public int Count; }
        private struct ParsedFloat { public string Source; public float Value; public bool Valid; }

        public CamEffect() {}
        public CamEffect(string name) { Name = name; }

        public CamEffect Clone()
        {
            var copy = new CamEffect();
            CopyInto(copy);
            return copy;
        }

        internal void CopyInto(CamEffect copy)
        {
            copy.Name = Name;
            copy.Enabled = Enabled;
            foreach (var item in Values) copy.Values.Add(item.Key, item.Value);
            foreach (var item in Curves) copy.Curves.Add(item.Key, item.Value);
            copy.Extra.AddRange(Extra);
        }

        public string Text(string key, string fallback = "")
        {
            string s;
            if (Values.TryGetValue(key, out s)) return s ?? fallback;
            // TUFX uses the historical spelling "EyeAdaption".
            if (string.Equals(key, "EyeAdaptation", StringComparison.OrdinalIgnoreCase) &&
                Values.TryGetValue("EyeAdaption", out s)) return s ?? fallback;
            if (string.Equals(key, "EyeAdaption", StringComparison.OrdinalIgnoreCase) &&
                Values.TryGetValue("EyeAdaptation", out s)) return s ?? fallback;
            return fallback;
        }

        public void Set(string key, float value)
        {
            if (ProfileNumbers.Finite(value))
                Set(key, value.ToString("R", CultureInfo.InvariantCulture));
        }

        public void Set(string key, string value)
        {
            if (value == null) Values.Remove(key);
            else Values[key] = value;
        }

        public bool Bool(string key, bool fallback = false)
        {
            return ProfileNumbers.Boolean(Text(key), fallback);
        }

        // Use the source string as a cache tag so direct edits via Values remain visible.
        public float Float(string key, float fallback = 0f)
        {
            string s;
            if (!Values.TryGetValue(key, out s)) return fallback;
            if (numbers == null) numbers = new Dictionary<string, ParsedFloat>(StringComparer.OrdinalIgnoreCase);
            ParsedFloat p;
            if (!numbers.TryGetValue(key, out p) || p.Source != s)
            {
                p.Source = s;
                p.Valid = ProfileNumbers.TryFloat(s, out p.Value);
                numbers[key] = p;
            }
            return p.Valid ? p.Value : fallback;
        }

        public Vector4 Vector(string key, Vector4 fallback)
        {
            string s;
            if (!Values.TryGetValue(key, out s)) return fallback;
            if (vectors == null) vectors = new Dictionary<string, ParsedVector>(StringComparer.OrdinalIgnoreCase);
            ParsedVector p;
            if (!vectors.TryGetValue(key, out p) || p.Source != s)
            {
                p = new ParsedVector { Source = s };
                var parts = ProfileNumbers.Components(s);
                if (parts.Length >= 2 && parts.Length <= 4)
                {
                    p.Count = parts.Length;
                    for (int i = 0; i < p.Count; i++)
                    {
                        float v;
                        if (!ProfileNumbers.TryFloat(parts[i], out v)) { p.Count = 0; break; }
                        p.Value[i] = v;
                    }
                }
                vectors[key] = p;
            }
            for (int i = 0; i < p.Count; i++) fallback[i] = p.Value[i];
            return fallback;
        }
    }

    internal static class ProfileNumbers
    {
        private static readonly char[] Delimiters = { ',', ' ', '\t', ';' };
        internal static bool Finite(float f) { return !float.IsInfinity(f) && !float.IsNaN(f); }
        internal static bool TryFloat(string s, out float v)
        {
            return float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v) && Finite(v);
        }
        internal static bool Boolean(string s, bool fallback)
        {
            bool result;
            if (bool.TryParse(s, out result)) return result;
            if (s == "1" || string.Equals(s, "on", StringComparison.OrdinalIgnoreCase)) return true;
            if (s == "0" || string.Equals(s, "off", StringComparison.OrdinalIgnoreCase)) return false;
            return fallback;
        }
        internal static string[] Components(string source)
        {
            if (string.IsNullOrWhiteSpace(source)) return Array.Empty<string>();
            string value = source.Trim();
            if (value.StartsWith("RGBA(", StringComparison.OrdinalIgnoreCase)) value = value.Substring(4);
            return value.Trim('(', ')', '[', ']').Split(Delimiters, StringSplitOptions.RemoveEmptyEntries);
        }
    }

    internal sealed class ProfileBlock
    {
        internal readonly string Name;
        internal readonly List<KeyValuePair<string, string>> Values = new List<KeyValuePair<string, string>>();
        internal readonly List<ProfileBlock> Children = new List<ProfileBlock>();
        internal ProfileBlock(string name) { Name = name; }
    }
}
