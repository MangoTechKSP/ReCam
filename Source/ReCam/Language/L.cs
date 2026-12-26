using System;
using System.IO;
using System.Globalization;
using System.Collections.Generic;
using System.Text;

namespace ReCam
{
    // Built-in translations use the source label as the stable lookup key. Custom languages
    // may map that key or the English value using a local two-column TSV file.
    public static class L
    {
        public static string[] Languages { get; private set; }=new[]{"Auto","简体中文","English","繁體中文","日本語","Русский","Deutsch","Español","Français","Italiano","Português","한국어","Polski"};
        static readonly string[] Codes={"zh-cn","en","zh-tw","ja","ru","de","es","fr","it","pt","ko","pl"};
        static readonly Dictionary<string,string[]> rows=new Dictionary<string,string[]>(StringComparer.Ordinal);
        static readonly Dictionary<string,string> map=new Dictionary<string,string>(StringComparer.Ordinal);
        static readonly Dictionary<string[],string[]> arrays=new Dictionary<string[],string[]>();
        static readonly Dictionary<char,List<string>> fragments=new Dictionary<char,List<string>>();
        static readonly Dictionary<string,string> formatted=new Dictionary<string,string>();
        static string[] extra=Array.Empty<string>();
        static CultureInfo culture=CultureInfo.InvariantCulture;
        public static int Revision { get; private set; }
        public static string GameLanguage { get; private set; }
        internal static IEnumerable<string> Keys => rows.Keys;
        public static int Choice { get; private set; }
        public static string Locale { get; private set; }="zh-cn";

        static L()
        {
            var assembly=typeof(L).Assembly;
            foreach(string name in assembly.GetManifestResourceNames())
            {
                if(!name.EndsWith(".tsv",StringComparison.OrdinalIgnoreCase)) continue;
                using(var file=new StreamReader(assembly.GetManifestResourceStream(name),Encoding.UTF8))
                {
                    string line;
                    while((line=file.ReadLine())!=null)
                    {
                        var values=line.Split('\t');
                        if(values.Length==Codes.Length && values[0].Length>0) rows[values[0].Trim()]=values;
                    }
                }
            }
        }

        static string Normalize(string tag) => (tag??"").Trim().Replace('_','-').ToLowerInvariant();

        // Append community languages without moving the numeric choices stored in older saves.
        public static void Discover(string directory)
        {
            var files=new SortedSet<string>(StringComparer.Ordinal);
            try
            {
                if(Directory.Exists(directory))
                    foreach(var file in Directory.GetFiles(directory,"*.tsv"))
                    {
                        var tag=Normalize(Path.GetFileNameWithoutExtension(file));
                        if(tag.Length>=2 && tag.Length<=35 && Array.IndexOf(Codes,tag)<0 &&
                            System.Text.RegularExpressions.Regex.IsMatch(tag,"^[a-z]{2,3}(-[a-z0-9]{2,8})*$"))
                            files.Add(tag);
                    }
            }
            catch(IOException) { }
            catch(UnauthorizedAccessException) { }
            extra=new string[files.Count]; files.CopyTo(extra);
            var names=new string[Codes.Length+1+extra.Length];
            Array.Copy(Languages,names,Codes.Length+1);
            for(int i=0;i<extra.Length;i++)
            {
                var tag=extra[i];
                try { names[Codes.Length+1+i]=CultureInfo.GetCultureInfo(tag).NativeName+" ("+tag+")"; }
                catch(ArgumentException) { names[Codes.Length+1+i]=tag; }
            }
            Languages=names;
        }

        internal static string CodeFor(int choice) => choice<=0 || choice>=Languages.Length ? "" :
            choice<=Codes.Length ? Codes[choice-1] : extra[choice-Codes.Length-1];

        internal static int Resolve(int oldIndex,string tag)
        {
            tag=Normalize(tag);
            if(tag=="") return oldIndex>=0 && oldIndex<=Codes.Length ? oldIndex : 0;
            for(int i=1;i<Languages.Length;i++) if(CodeFor(i)==tag) return i;
            return 0;
        }

        public static void Set(int choice,string gameLanguage,string langDirectory=null)
        {
            Choice=choice>=0 && choice<Languages.Length?choice:0;
            GameLanguage=gameLanguage;
            string code=Choice==0?Normalize(gameLanguage):CodeFor(Choice);
            if(code.Length==0) code="en";
            string shortCode=code.Split('-')[0];
            int n=shortCode=="zh" ? (code=="zh-tw" || code=="zh-hk" || code=="zh-mo" || code.Contains("hant") ? 2 : 0) :
                Array.IndexOf(Codes,shortCode);
            if(n<0) n=1;
            Locale=code;
            try { culture=CultureInfo.GetCultureInfo(code); }
            catch(ArgumentException) { culture=CultureInfo.InvariantCulture; }
            Revision++;
            map.Clear(); arrays.Clear(); fragments.Clear(); formatted.Clear();
            foreach(var row in rows)
                map[row.Key]=string.IsNullOrWhiteSpace(row.Value[n])?row.Value[1].Trim():row.Value[n].Trim();
            if(n==0)
            {
                string[] labels={"FlightSceneProfile=飞行","IVAProfile=舱内","MapSceneProfile=地图",
                    "MainMenuProfile=主菜单","EditorSceneProfile=编辑器","SpaceCenterSceneProfile=航天中心",
                    "TrackingStationProfile=追踪站","True=开","False=关","None=无","HighDefinitionRange=HDR",
                    "LowDefinitionRange=LDR","External=外部","Neutral=中性","Custom=自定义","Classic=经典",
                    "Masked=遮罩","Progressive=渐变","Fixed=固定","Low=低","Lowest=最低","Lower=很低",
                    "High=高","Medium=中等","Higher=很高","Ultra=超高","Overkill=极致","Small=小","Large=大",
                    "VeryLarge=极大","ScalableAmbientObscurance=可缩放 AO","MultiScaleVolumetricObscurance=多尺度 AO",
                    "FullSize=全尺寸","Downsampled=降采样","Supersampled=超采样"};
                foreach(var s in labels) { var p=s.Split('='); map[p[0]]=p[1]; }
            }
            if(!string.IsNullOrEmpty(langDirectory) && Directory.Exists(langDirectory))
            {
                try
                {
                    var files=Directory.GetFiles(langDirectory,"*.tsv");
                    var tags=new List<string>{shortCode};
                    if(shortCode=="zh" && code!=Codes[n]) tags.Add(Codes[n]);
                    if(code!=shortCode) tags.Add(code);
                    foreach(var tag in tags)
                        foreach(string file in files)
                            if(Normalize(Path.GetFileNameWithoutExtension(file))==tag) ApplyFile(file);
                }
                catch(IOException) { }
                catch(UnauthorizedAccessException) { }
            }
            Languages[0]=T("自动");
            foreach(string key in map.Keys)
            {
                foreach(char c in key)
                {
                    if(c<0x3400 || c>0x9fff) continue;
                    if(!fragments.TryGetValue(key[0],out var list)) fragments[key[0]]=list=new List<string>();
                    list.Add(key);
                    break;
                }
            }
            foreach(var list in fragments.Values) list.Sort((x,y)=>y.Length.CompareTo(x.Length));
        }

        static void ApplyFile(string file)
        {
            var custom=new Dictionary<string,string>(StringComparer.Ordinal);
            foreach(var line in File.ReadLines(file,Encoding.UTF8))
            {
                var pair=line.Split('\t');
                if(pair.Length==2 && !string.IsNullOrWhiteSpace(pair[1])) custom[pair[0].Trim()]=pair[1].Trim();
            }
            foreach(var row in rows)
            {
                if(!custom.TryGetValue(row.Key,out var replacement) && !custom.TryGetValue(row.Value[1].Trim(),out replacement)) continue;
                if(row.Key.Contains("{") || replacement.Contains("{") || replacement.Contains("}"))
                {
                    if(!ValidTemplate(row.Key,replacement)) continue;
                }
                map[row.Key]=replacement;
            }
        }

        internal static bool ValidTemplate(string original,string translated)
        {
            string Slots(string text)
            {
                var slots=new List<string>();
                foreach(System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(text,@"\{(\d+)(?::[^{}]+)?\}"))
                    slots.Add(m.Groups[1].Value);
                slots.Sort(StringComparer.Ordinal);
                return string.Join(",",slots);
            }
            if(Slots(original)!=Slots(translated)) return false;
            try { string.Format(CultureInfo.InvariantCulture,translated,1,2,3,4,5,6,7,8); return true; }
            catch(FormatException) { return false; }
        }

        public static string Format(string key,params object[] values)
        {
            try { return string.Format(culture,T(key),values); }
            catch(FormatException) { return string.Format(CultureInfo.InvariantCulture,key,values); }
        }

        public static string T(string key)
        {
            if(string.IsNullOrEmpty(key)) return key;
            string translated;
            if(map.TryGetValue(key,out translated)) return translated;
            string core=key.Trim();
            if(core.Length==0 || core.Length==key.Length || !map.TryGetValue(core,out translated)) return key;
            int at=key.IndexOf(core,StringComparison.Ordinal);
            return key.Substring(0,at)+translated+key.Substring(at+core.Length);
        }

        public static string[] List(string[] input)
        {
            string[] found;
            if(arrays.TryGetValue(input,out found)) return found;
            found=Array.ConvertAll(input,T);
            arrays[input]=found;
            return found;
        }

        public static string Message(string input)
        {
            if(string.IsNullOrEmpty(input)) return input;
            string exact;
            if(map.TryGetValue(input,out exact)) return exact;
            if(formatted.TryGetValue(input,out exact)) return exact;
            if(input.StartsWith("已载入 ",StringComparison.Ordinal) || input.StartsWith("第 ",StringComparison.Ordinal))
            {
                var m=System.Text.RegularExpressions.Regex.Match(input,@"^已载入 (\d+) 帧，共 (.+) 秒。$");
                if(m.Success) exact=Format("已载入 {0} 帧，共 {1} 秒。",m.Groups[1].Value,m.Groups[2].Value);
                else
                {
                    m=System.Text.RegularExpressions.Regex.Match(input,@"^第 (\d+) 行的第 (\d+) 列不是有效数字。$");
                    if(m.Success) exact=Format("第 {0} 行的第 {1} 列不是有效数字。",m.Groups[1].Value,m.Groups[2].Value);
                }
                if(exact!=null)
                {
                    if(formatted.Count>=64) formatted.Clear();
                    return formatted[input]=exact;
                }
            }
            StringBuilder b=null;
            for(int i=0;i<input.Length;)
            {
                string match=null;
                if(fragments.TryGetValue(input[i],out var candidates)) foreach(var k in candidates)
                    if(i+k.Length<=input.Length && input[i]==k[0] && string.CompareOrdinal(input,i,k,0,k.Length)==0)
                    { match=k; break; }
                if(match==null) { if(b!=null) b.Append(input[i]); i++; continue; }
                if(b==null) b=new StringBuilder(input.Substring(0,i));
                b.Append(map[match]);
                i+=match.Length;
            }
            string output=b?.ToString()??input;
            if(input.Length<=256)
            {
                if(formatted.Count>=64) formatted.Clear();
                formatted[input]=output;
            }
            return output;
        }
    }
}
