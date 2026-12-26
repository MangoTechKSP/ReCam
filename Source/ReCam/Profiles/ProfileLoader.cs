using System;
using System.Collections.Generic;
using UnityEngine;

namespace ReCam
{
    // KSP boundary. Operate on the post-ModuleManager database, never the files of another mod.
    public static class ProfileLoader
    {
        private static readonly StringComparer IgnoreCase = StringComparer.OrdinalIgnoreCase;
        // Numeric enum values in imported files refer to TUFX order, independent of the editor layout.
        private static readonly string[] BuiltinNames =
        {
            "AmbientOcclusion", "AutoExposure", "Bloom", "ChromaticAberration", "ColorGrading",
            "DepthOfField", "Grain", "LensDistortion", "MotionBlur", "Scattering", "Vignette"
        };
        public static readonly Dictionary<string, string> SceneProfiles = new Dictionary<string, string>(IgnoreCase);
        private static readonly Dictionary<string, string[]> TextureLists = new Dictionary<string, string[]>(IgnoreCase);
        public static bool ShowToolbarButton { get; private set; } = true;

        public static string[] Textures(string effect, string property)
        {
            string[] names;
            return TextureLists.TryGetValue(effect + "/" + property, out names) ? names : Array.Empty<string>();
        }

        public static List<CamProfile> Load()
        {
            var db = GameDatabase.Instance;
            if (db == null) return new List<CamProfile>();
            return Load(db.GetConfigNodes, text => Debug.LogWarning("[ReCam] " + text));
        }

        internal static List<CamProfile> Load(Func<string, ConfigNode[]> fetch, Action<string> warn)
        {
            SceneProfiles.Clear();
            TextureLists.Clear();
            ShowToolbarButton = true;
            var textures = new Dictionary<string, List<string>>(IgnoreCase);
            var profiles = new List<CamProfile>();
            var seen = new HashSet<string>(IgnoreCase);
            foreach (var prefix in new[] { "TUFX_", "RECAM_" })
            {
                foreach (ConfigNode node in fetch(prefix + "CONFIGURATION") ?? Array.Empty<ConfigNode>())
                    ReadSettings(node);
                foreach (ConfigNode node in fetch(prefix + "TEXTURES") ?? Array.Empty<ConfigNode>())
                    ReadTextures(node, textures);
                foreach (ConfigNode node in fetch(prefix + "PROFILE") ?? Array.Empty<ConfigNode>())
                {
                    try
                    {
                        var profile = Parse(node);
                        if (profile == null)
                        {
                            warn("Skipped " + prefix + "PROFILE without a name.");
                            continue;
                        }
                        string original = profile.Name;
                        int suffix = 2;
                        while (!seen.Add(profile.Name))
                            profile.Name = original + " (" + (suffix++) + ")";
                        if (original != profile.Name)
                            warn("Renamed duplicate profile '" + original + "' to '" + profile.Name + "' in memory.");
                        profiles.Add(profile);
                    }
                    catch (Exception ex)
                    {
                        warn("Skipped invalid " + prefix + "PROFILE: " + ex.Message);
                    }
                }
            }
            foreach (var set in textures)
                TextureLists.Add(set.Key, set.Value.ToArray());
            return profiles;
        }

        private static void ReadSettings(ConfigNode node)
        {
            foreach (ConfigNode.Value entry in node.values)
            {
                string key = entry.name.Trim(), value = (entry.value ?? "").Trim();
                if (key.EndsWith("Profile", StringComparison.OrdinalIgnoreCase) && value.Length > 0)
                    SceneProfiles[key] = value;
                else if (IgnoreCase.Equals(key, "ShowToolbarButton"))
                    ShowToolbarButton = ProfileNumbers.Boolean(value, ShowToolbarButton);
            }
        }

        private static void ReadTextures(ConfigNode node, Dictionary<string, List<string>> textures)
        {
            foreach (ConfigNode child in node.nodes)
            {
                if (!IgnoreCase.Equals(child.name, "EFFECT")) continue;
                string effect = Value(child, "name");
                if (effect.Length == 0) continue;
                foreach (ConfigNode.Value entry in child.values)
                {
                    if (IgnoreCase.Equals(entry.name, "name")) continue;
                    string key = effect + "/" + entry.name;
                    string path = (entry.value ?? "").Trim().Replace('\\', '/');
                    if (path.Length == 0) continue;
                    List<string> list;
                    if (!textures.TryGetValue(key, out list)) textures.Add(key, list = new List<string>());
                    if (!list.Exists(other => IgnoreCase.Equals(other, path))) list.Add(path);
                }
            }
        }

        public static CamProfile Parse(ConfigNode node)
        {
            if (node == null) return null;
            string name = Value(node, "name");
            if (name.Length == 0) return null;
            var profile = new CamProfile
            {
                Name = name,
                Hdr = ProfileNumbers.Boolean(Value(node, "hdr"), false),
                Antialiasing = Mode(Value(node, "antialiasing")),
                SecondaryAntialiasing = Mode(Value(node, "SecondaryCameraAntialiasing"))
            };
            foreach (ConfigNode.Value v in node.values)
            {
                if (!IgnoreCase.Equals(v.name, "name") && !IgnoreCase.Equals(v.name, "hdr") &&
                    !IgnoreCase.Equals(v.name, "Antialiasing") && !IgnoreCase.Equals(v.name, "SecondaryCameraAntialiasing"))
                    profile.Metadata.Set(v.name, v.value);
            }
            foreach (ConfigNode child in node.nodes)
            {
                if (IgnoreCase.Equals(child.name, "Antialiasing"))
                    profile.Antialiasing = ReadAA(child, profile.PrimaryAA, profile.Antialiasing);
                else if (IgnoreCase.Equals(child.name, "SecondaryCameraAntialiasing"))
                    profile.SecondaryAntialiasing = ReadAA(child, profile.SecondaryAA, profile.SecondaryAntialiasing);
                else if (IgnoreCase.Equals(child.name, "EFFECT"))
                    ReadEffect(child, profile);
                else profile.Metadata.Extra.Add(Snapshot(child));
            }
            return profile;
        }

        private static void ReadEffect(ConfigNode node, CamProfile profile)
        {
            string name = Value(node, "name");
            if (name.Length == 0) return;
            int ordinal;
            if (int.TryParse(name, out ordinal) && ordinal >= 0 && ordinal < BuiltinNames.Length)
                name = BuiltinNames[ordinal];
            name = CanonicalEffect(name);
            CamEffect effect;
            if (!profile.Effects.TryGetValue(name, out effect)) effect = profile.Ensure(name);
            foreach (ConfigNode.Value entry in node.values)
            {
                string key = entry.name.Trim(), value = (entry.value ?? "").Trim();
                if (IgnoreCase.Equals(key, "name")) continue;
                if (IgnoreCase.Equals(key, "enabled") || IgnoreCase.Equals(key, "active"))
                    effect.Enabled = ProfileNumbers.Boolean(value, effect.Enabled);
                else
                {
                    if (IgnoreCase.Equals(key, "EyeAdaptation")) key = "EyeAdaption";
                    SetField(effect, name, key, value);
                }
            }
            foreach (ConfigNode child in node.nodes)
            {
                if (IgnoreCase.Equals(child.name, "SPLINE"))
                {
                    string curve = Value(child, "name");
                    if (curve.Length == 0) { effect.Extra.Add(Snapshot(child)); continue; }
                    foreach (var known in EffectCatalog.CurveNames)
                        if (IgnoreCase.Equals(curve, known)) { curve = known; break; }
                    float zero, range;
                    if (!ProfileNumbers.TryFloat(Value(child, "zero"), out zero)) zero = 0;
                    if (!ProfileNumbers.TryFloat(Value(child, "range"), out range)) range = 1;
                    var keys = new List<string>();
                    foreach (ConfigNode.Value entry in child.values)
                        if (IgnoreCase.Equals(entry.name, "key")) keys.Add(entry.value);
                    effect.Curves[curve] = new CamCurve(keys, zero,
                        ProfileNumbers.Boolean(Value(child, "loop"), false), range, Snapshot(child));
                }
                else effect.Extra.Add(Snapshot(child));
            }
        }

        private static string CanonicalEffect(string name)
        {
            foreach (string canonical in EffectCatalog.Names)
                if (IgnoreCase.Equals(canonical, name)) return canonical;
            return name;
        }

        private static void SetField(CamEffect target, string effect, string key, string value)
        {
            if (IgnoreCase.Equals(key,"mobileOptimized") &&
                (effect=="Antialiasing" || effect=="Bloom" || effect=="ChromaticAberration")) key="FastMode";
            foreach (var f in EffectCatalog.Fields(effect))
            {
                if (!IgnoreCase.Equals(f.Key, key)) continue;
                key = f.Key;
                if (f.Options == null)
                {
                    if (f.Components == 1 && value.Contains(",") &&
                        ProfileNumbers.TryFloat(value.Replace(',','.'),out var scalar))
                        value=scalar.ToString("R",System.Globalization.CultureInfo.InvariantCulture);
                    break;
                }
                if (key=="GradingMode")
                {
                    if(IgnoreCase.Equals(value,"HDR")) value="HighDefinitionRange";
                    if(IgnoreCase.Equals(value,"LDR")) value="LowDefinitionRange";
                }
                if (f.Options.Length==2 && f.Options[0]=="False" &&
                    (IgnoreCase.Equals(value,"on") || IgnoreCase.Equals(value,"off")))
                    value=ProfileNumbers.Boolean(value,false).ToString();
                int ordinal;
                if (int.TryParse(value, out ordinal) && ordinal >= 0 && ordinal < f.Options.Length)
                    value = f.Options[ordinal];
                else
                    foreach (var choice in f.Options)
                        if (IgnoreCase.Equals(choice, value)) { value = choice; break; }
                break;
            }
            target.Set(key, value);
        }

        private static string Mode(string token)
        {
            string[] modes = EffectCatalog.AntialiasingModes;
            foreach (string name in modes) if (IgnoreCase.Equals(token, name)) return name;
            if (token == "0") return modes[0];
            if (IgnoreCase.Equals(token, "FXAA") || token == "1") return modes[1];
            if (IgnoreCase.Equals(token, "SMAA") || token == "2") return modes[2];
            if (IgnoreCase.Equals(token, "TAA") || token == "3") return modes[3];
            return token.Length == 0 ? modes[0] : token;
        }

        private static string ReadAA(ConfigNode node, CamEffect target, string fallback)
        {
            string mode = Value(node, "Mode");
            foreach (ConfigNode.Value v in node.values)
                if (!IgnoreCase.Equals(v.name, "Mode")) SetField(target, "Antialiasing", v.name, (v.value ?? "").Trim());
            foreach (ConfigNode child in node.nodes)
            {
                string method = Mode(child.name);
                if (Array.IndexOf(EffectCatalog.AntialiasingModes, method) <= 0)
                {
                    target.Extra.Add(Snapshot(child));
                    continue;
                }
                ProfileBlock nested = null;
                foreach (ConfigNode.Value v in child.values)
                {
                    bool recognized = IgnoreCase.Equals(v.name,"mobileOptimized");
                    foreach(var field in EffectCatalog.Fields("Antialiasing"))
                        if(IgnoreCase.Equals(field.Key,v.name)) { recognized=true; break; }
                    if(recognized) SetField(target,"Antialiasing",v.name,(v.value ?? "").Trim());
                    else
                    {
                        if(nested==null) nested=new ProfileBlock(method);
                        nested.Values.Add(new KeyValuePair<string,string>(v.name,v.value));
                    }
                }
                foreach(ConfigNode grandchild in child.nodes)
                {
                    if(nested==null) nested=new ProfileBlock(method);
                    nested.Children.Add(Snapshot(grandchild));
                }
                if(nested!=null) target.Extra.Add(nested);
            }
            return mode.Length == 0 ? fallback : Mode(mode);
        }

        private static string Value(ConfigNode node, string key)
        {
            for (int i = node.values.Count - 1; i >= 0; --i)
            {
                var value = node.values[i];
                if (IgnoreCase.Equals(value.name, key)) return (value.value ?? "").Trim();
            }
            return "";
        }

        private static ProfileBlock Snapshot(ConfigNode node)
        {
            var block = new ProfileBlock(node.name);
            foreach (ConfigNode.Value entry in node.values)
                block.Values.Add(new KeyValuePair<string, string>(entry.name, entry.value));
            foreach (ConfigNode child in node.nodes) block.Children.Add(Snapshot(child));
            return block;
        }

        private static void Restore(ProfileBlock block, ConfigNode parent)
        {
            var node = parent.AddNode(block.Name);
            foreach (var entry in block.Values) node.AddValue(entry.Key, entry.Value);
            foreach (var child in block.Children) Restore(child, node);
        }

        public static ConfigNode ToNode(this CamProfile profile, string nodeName = "TUFX_PROFILE")
        {
            bool tufx = IgnoreCase.Equals(nodeName, "TUFX_PROFILE");
            var root = new ConfigNode(nodeName);
            root.AddValue("name", profile.Name);
            root.AddValue("hdr", profile.Hdr.ToString());
            if (tufx) root.AddValue("antialiasing", Mode(profile.Antialiasing ?? ""));
            WriteFields(profile.Metadata, root, tufx);
            WriteAA(root.AddNode("Antialiasing"), profile.Antialiasing, profile.PrimaryAA);
            WriteAA(root.AddNode("SecondaryCameraAntialiasing"), profile.SecondaryAntialiasing, profile.SecondaryAA);
            foreach (var effect in profile.Effects.Values)
            {
                // TUFX enables every node and can interpret an unknown name as ambient occlusion.
                // ReCam's own EDIT and RECAM_PROFILE nodes keep all effects for later editing.
                string name = CanonicalEffect(effect.Name);
                if (tufx &&
                    (!effect.Enabled || Array.IndexOf(BuiltinNames, name) < 0)) continue;
                var child = root.AddNode("EFFECT");
                child.AddValue("name", name);
                if (!effect.Enabled) child.AddValue("enabled", "False");
                WriteFields(effect, child, tufx);
            }
            return root;
        }

        private static void WriteFields(CamEffect effect, ConfigNode node, bool tufx)
        {
            foreach (var entry in effect.Values) node.AddValue(entry.Key, entry.Value);
            foreach (var entry in effect.Curves)
            {
                var source = entry.Value.Source;
                var child = node.AddNode("SPLINE");
                child.AddValue("name", entry.Key);
                if(tufx)
                {
                    var curve=entry.Value;
                    child.AddValue("zero",curve.Zero.ToString("R",System.Globalization.CultureInfo.InvariantCulture));
                    child.AddValue("range",curve.Range.ToString("R",System.Globalization.CultureInfo.InvariantCulture));
                    child.AddValue("loop",curve.Loop.ToString());
                    for(int i=0;i<curve.Count;i++) child.AddValue("key",curve.Key(i));
                }
                foreach (var value in source.Values)
                    if (!IgnoreCase.Equals(value.Key, "name") && (!tufx || !(IgnoreCase.Equals(value.Key,"key") ||
                        IgnoreCase.Equals(value.Key,"zero") || IgnoreCase.Equals(value.Key,"range") ||
                        IgnoreCase.Equals(value.Key,"loop")))) child.AddValue(value.Key,value.Value);
                foreach (var block in source.Children) Restore(block, child);
            }
            foreach (var child in effect.Extra) Restore(child, node);
        }

        private static void WriteAA(ConfigNode node, string mode, CamEffect aa)
        {
            node.AddValue("Mode", Mode(mode ?? ""));
            foreach (var entry in aa.Values)
            {
                string parent;
                switch (entry.Key.ToLowerInvariant())
                {
                    case "jitterspread": case "sharpness": case "stationaryblending": case "motionblending":
                        parent = "TemporalAntialiasing";
                        break;
                    case "quality":
                        parent = "SubpixelMorphologicalAntialiasing";
                        break;
                    case "fastmode": case "keepalpha":
                        parent = "FastApproximateAntialiasing";
                        break;
                    case "mode": continue;
                    default: node.AddValue(entry.Key, entry.Value); continue;
                }
                var child = node.GetNode(parent) ?? node.AddNode(parent);
                child.AddValue(entry.Key, entry.Value);
            }
            foreach (var block in aa.Extra)
            {
                if(Array.IndexOf(EffectCatalog.AntialiasingModes,block.Name)<=0) { Restore(block,node); continue; }
                var nested=node.GetNode(block.Name) ?? node.AddNode(block.Name);
                foreach(var value in block.Values) nested.AddValue(value.Key,value.Value);
                foreach(var child in block.Children) Restore(child,nested);
            }
        }
    }
}
