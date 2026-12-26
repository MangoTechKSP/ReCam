using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Collections.Generic;
using ReCam;

static class Program
{
    static int checks;
    static void Check(bool ok,string why)
    {
        if(!ok) throw new InvalidDataException(why);
        ++checks;
    }

    static int Main(string[] args)
    {
        try { Run(args); return 0; }
        catch(Exception error)
        {
            Console.Error.WriteLine(error.GetBaseException().Message);
            return 1;
        }
    }

    static void Run(string[] args)
    {
        string root=args.Length==0 ? Directory.GetCurrentDirectory() : args[0];
        var keys=new HashSet<string>(L.Keys,StringComparer.Ordinal);
        string[] codes={"zh-cn","en","zh-tw","ja","ru","de","es","fr","it","pt","ko","pl"};
        Check(keys.Count>=526 && L.Languages.Length==codes.Length+1,"missing resources");
        var choices=new[]{"滤镜","镜头","回放"};
        string[] previous=null;
        for(int i=0;i<codes.Length;i++)
        {
            string tag=codes[i];
            L.Set(i+1,"fr");
            Check(L.Locale==tag && L.Resolve(0,tag)==i+1,"index "+tag);
            string[] next=L.List(choices);
            Check(previous!=next && next==L.List(choices) && next[1]==L.T("镜头"),"cached toolbar "+tag);
            previous=next;
            foreach(var key in keys)
            {
                string text=L.T(key);
                Check(!string.IsNullOrWhiteSpace(text),tag+" empty "+key);
                if(i!=0 && i!=2 && i!=3) Check(!Regex.IsMatch(text,@"[\u3400-\u9fff]"),tag+" CJK in "+key);
                if(key.Contains("{")) Check(L.ValidTemplate(key,text),tag+" placeholder in "+key);
            }
            Check(L.T("  镜头 ")=="  "+L.T("镜头")+" ","layout spacing");
            Check(L.T("EXR-unknown")=="EXR-unknown","unknown passthrough");
            string message=L.Message("第 3 行的第 4 列不是有效数字。");
            Check(message.Contains("3") && message.Contains("4") && (i==0 || i==2 || i==3 || !message.Contains("第")),tag+" keyframe");
        }
        foreach(var name in EffectCatalog.Names.Concat(new[]{"Antialiasing"}))
            foreach(var field in EffectCatalog.Fields(name))
            {
                Check(keys.Contains(field.Label),"missing field "+field.Label);
                foreach(var option in field.Options??Array.Empty<string>())
                    Check(keys.Contains(option),"missing choice "+option);
            }
        foreach(string folder in new[]{"Source/ReCam","Tools/Video"})
        foreach(string file in Directory.GetFiles(Path.Combine(root,folder),"*.cs",SearchOption.AllDirectories))
        {
            if(Path.GetFileName(file)=="L.cs" || file.Contains(Path.DirectorySeparatorChar+"obj"+Path.DirectorySeparatorChar)) continue;
            foreach(Match m in Regex.Matches(File.ReadAllText(file),"\\bL\\.(?:T|Format)\\(\\s*\"([^\"\\\\]+)\""))
            {
                string key=m.Groups[1].Value.Trim();
                if(Regex.IsMatch(key,@"[\u3400-\u9fff]")) Check(keys.Contains(key),Path.GetFileName(file)+" missing "+key);
            }
        }
        L.Set(0,"zh_Hant_TW"); Check(L.T("镜头")=="鏡頭","traditional");
        L.Set(0,"ko-KR"); Check(L.T("镜头")=="렌즈","Korean");
        L.Set(0,"pl-PL"); Check(L.T("滤镜")=="Filtry","Polish");
        L.Set(0,"xx"); Check(L.T("镜头")=="Lens","unknown fallback");
        L.Set(0,"pt_BR"); Check(L.T("镜头")=="Lente","short locale");
        var dir=Directory.CreateDirectory(Path.Combine(Path.GetTempPath(),"ReCam-locales-"+Guid.NewGuid().ToString("N")));
        try
        {
            File.WriteAllText(Path.Combine(dir.FullName,"nl.tsv"),"Lens\tObjectief\n滤镜\tFilters NL\n已载入 {0} 帧，共 {1} 秒。\tBroken {2}\n");
            File.WriteAllText(Path.Combine(dir.FullName,"nl_NL.tsv"),"滤镜\tRegio\n");
            L.Discover(dir.FullName);
            int slot=L.Resolve(0,"nl-nl");
            Check(slot>12,"discover");
            L.Set(slot,"en",dir.FullName);
            Check(L.T("镜头")=="Objectief" && L.T("滤镜")=="Regio","custom fallback");
            Check(L.Message("已载入 4 帧，共 1.5 秒。")=="Loaded 4 keyframes over 1.5 s.","invalid override");
            File.WriteAllText(Path.Combine(dir.FullName,"nl_NL.tsv"),"镜头\tNieuw\n");
            L.Set(slot,"en",dir.FullName);
            Check(L.List(choices)[1]=="Nieuw" && L.T("滤镜")=="Filters NL","reload");
        }
        finally
        {
            foreach(var file in dir.GetFiles()) file.Delete();
            dir.Delete();
            L.Discover(null);
        }
        Check(L.Resolve(13,"nl")==0 && L.Resolve(4,"")==4,"removed and legacy");
        Console.WriteLine("PASS {0} localization checks, {1} keys x 12 languages",checks,keys.Count);
    }
}
