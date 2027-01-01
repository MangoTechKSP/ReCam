using System;
using System.IO;
using System.Globalization;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ReCam.EditorTools
{
    public static class RenderTests
    {
        static void Check(bool ok,string why)
        {
            if (!ok) throw new InvalidOperationException("[ReCamTest] "+why);
        }
        const int W=256,H=144;
        static Texture2D Read(RenderTexture frame)
        {
            var image=new Texture2D(W,H,TextureFormat.RGBAFloat,false,true);
            RenderTexture.active=frame;
            image.ReadPixels(new Rect(0,0,W,H),0,0,false);
            return image;
        }
        static float Difference(Color[] a,Color[] b,bool grayscale=false)
        {
            double sum=0;
            for (int i=0;i<a.Length;i++)
            {
                float x=grayscale?a[i].g:b[i].r;
                sum+=Mathf.Abs(a[i].r-x);
            }
            return (float)(sum/a.Length);
        }
        static IEnumerable<KeyValuePair<string,CamProfile>> Profiles(string path)
        {
            if(!File.Exists(path)) yield break;
            CamProfile p=null;
            string origin="cache";
            CamEffect effect=null;
            foreach(string line in File.ReadLines(path))
            {
                string[] s=line.Split('\t');
                switch(s[0])
                {
                    case "p":
                        if(p!=null) yield return new KeyValuePair<string,CamProfile>(origin,p);
                        origin=s.Length>5?s[5]:"cache";
                        p=new CamProfile { Name=s[1],Antialiasing=s[2],SecondaryAntialiasing=s[3],Hdr=bool.Parse(s[4]) };
                        break;
                    case "e": effect=p.Ensure(s[1]); effect.Enabled=s.Length<3 || bool.Parse(s[2]); break;
                    case "c": effect.Curves[s[1]]=new CamCurve(s.Skip(5),float.Parse(s[2],CultureInfo.InvariantCulture),
                        bool.Parse(s[3]),float.Parse(s[4],CultureInfo.InvariantCulture)); break;
                    case "v": effect.Set(s[1],s[2]); break;
                    case "a": p.PrimaryAA.Set(s[1],s[2]); break;
                    case "b": p.SecondaryAA.Set(s[1],s[2]); break;
                }
            }
            if(p!=null) yield return new KeyValuePair<string,CamProfile>(origin,p);
        }

        public static void Run(Shader[] shaders,string root)
        {
            Func<string,Shader> find=name=>Array.Find(shaders,s=>s.name==name);
            var source=new RenderTexture(W,H,0,RenderTextureFormat.ARGBHalf);
            var target=new RenderTexture(W,H,0,RenderTextureFormat.ARGBHalf);
            var chart=new Texture2D(W,H,TextureFormat.RGBAFloat,false,true);
            var original=RenderTexture.active;
            var host=new GameObject("Render probe");
            var cam=host.AddComponent<Camera>();
            cam.enabled=false;
            for(int y=0;y<H;y++) for(int x=0;x<W;x++)
            {
                var c=new Color((x+.5f)/W,(y+.5f)/H,((x>>3)+(y>>3))%2==0?.9f:.25f,.75f);
                if (x>190 && x<210 && y>90 && y<111) c=new Color(2.3f,1.6f,1.1f,.75f);
                chart.SetPixel(x,y,c);
            }
            chart.Apply();
            Graphics.Blit(chart,source);
            var reference=Read(source);
            var baseline=reference.GetPixels();
            Object.DestroyImmediate(reference);
            int revision=0;
            try
            {
                int found=0;
                Texture Lookup(string url)
                {
                    string name=TextureSource.PathFor(url);
                    if(string.IsNullOrEmpty(name) || !name.StartsWith("TUFX/Textures/",StringComparison.OrdinalIgnoreCase)) return null;
                    if(name.Substring(14).Contains("/")) return null;
                    string asset="Assets/ReCam/Editor/RuntimeCopy/"+Path.GetFileName(name);
                    var t=UnityEditor.AssetDatabase.LoadAssetAtPath<Texture2D>(asset+".tga") ??
                        UnityEditor.AssetDatabase.LoadAssetAtPath<Texture2D>(asset+".png") ??
                        UnityEditor.AssetDatabase.LoadAssetAtPath<Texture2D>(asset+".dds") ??
                        UnityEditor.AssetDatabase.LoadAssetAtPath<Texture2D>(asset+".jpg");
                    if(t) found++;
                    return t;
                }
                using(var stage=new FinishPipeline(find,Lookup))
                {
                    Func<CamProfile,bool,Color[]> draw=(p,mirror)=>{
                        stage.Configure(p,++revision,mirror,false,0);
                        stage.Render(source,target);
                        var captured=Read(target);
                        var pixels=captured.GetPixels();
                        Object.DestroyImmediate(captured);
                        return pixels;
                    };
                    var test=new CamProfile();
                    var cg=test.Ensure("ColorGrading");
                    float neutral=Difference(draw(test,false),baseline);
                    Check(neutral<.009f,"neutral grade delta "+neutral);
                    cg.Set("Saturation",-100);
                    float gray=Difference(draw(test,false),null,true);
                    Check(gray<.001f,"grayscale delta "+gray);
                    cg.Set("Saturation",0);
                    cg.Curves["RedCurve"]=new CamCurve(new[]{"0,0,0,0","1,0,0,0"});
                    Check(Difference(draw(test,false),baseline)>.3f,"custom curve ignored");
                    test=new CamProfile();
                    test.Ensure("ChromaticAberration").Set("Intensity",1);
                    test.Ensure("ChromaticAberration").Set("SpectralLut","external");
                    Check(Difference(draw(test,false),baseline)>.0001f,"chromatic aberration missing");
                    Check(Difference(draw(test,true),baseline)<.001f,"mirror still shows chromatic aberration");
                    test=new CamProfile();
                    test.Ensure("LensDistortion").Set("Scale",2);
                    Check(Difference(draw(test,false),baseline)>.09f,"zoom ignored");
                    test=new CamProfile();
                    var beads=new DropletField();
                    for(int k=0;k<50;k++) beads.Step(.1f,1,Vector3.zero,2,12,16f/9);
                    Check(beads.Count>=20,"No droplets in cloud");
                    stage.Configure(test,++revision,false,false,0);
                    using(var wet=new DropletMap(find("Hidden/ReCam/Drops")))
                    {
                        stage.Render(source,target,water:wet.Render(beads,16f/9));
                        var frame=Read(target);
                        float difference=Difference(frame.GetPixels(),baseline);
                        Object.DestroyImmediate(frame);
                        Check(difference>0.00001f,"Water is invisible");
                        Debug.Log("[ReCamTest] Droplets="+beads.Count+" scene delta="+difference);
                    }
                    for(int k=0;k<6;k++) beads.Step(.1f,0,Vector3.right*170,2,12,16f/9);
                    Check(beads.Count==0,"Wind should dislodge all droplets");
                    for(int k=0;k<30;k++) beads.Step(.1f,1,Vector3.zero,1,8,16f/9);
                    Check(beads.Count>0,"No new drops");
                    for(int k=0;k<130;k++) beads.Step(.1f,0,Vector3.zero,1,8,16f/9);
                    Check(beads.Count==0,"Still wet after evaporation");
                    Debug.Log("[ReCamTest] Condensation, wind and evaporation passed");
                    test.Ensure("AutoExposure").Set("KeyValue",.25f);
                    test.Ensure("Bloom").Set("Intensity",3);
                    Check(Difference(draw(test,false),baseline)>.01f,"meter ignored");
                    Debug.Log("[ReCamTest] Grade, curve, mirror, zoom, exposure passed. Neutral delta="+neutral+" grayscale delta="+gray);
                }
                ReflectionRenderChecks.Run(shaders,root);
                StageDemoRenderChecks.Run(root);
                PanelRenderChecks.Run();
                PlumeRenderChecks.Run();
                TransparentRenderChecks.Run();
                FreeTakeRenderChecks.Run();
                PreviewAudioRenderChecks.Run();
                SlowRenderChecks.Run(root);
                FocusRenderChecks.Run(shaders,root);
                SensorRenderChecks.Run(shaders,root);
                TextureRenderChecks.Run(root);
                int profiles=FiltersRenderChecks.Run(Profiles(Path.Combine(root,"profiles.tsv")),root,cam,find,Lookup);
                Debug.Log("[ReCamTest] Profile frames "+profiles+", local texture references "+found);
                SpatialRenderChecks.Run(shaders);
                ColorRenderChecks.Run(shaders,root);
                OpticsRenderChecks.Run(shaders,root);
                Benchmark.Run(find,chart);
                ReplayRenderChecks.Run(root);
                HudRenderChecks.Run(root);
                ProjectionRenderChecks.Run(root);
                string note,csv;
                Check(ShotChat.Read("{\"choices\":[{\"message\":{\"content\":\"慢推\\n0,0,15,100,50\\n4,0,5,70,50\"}}]}",out note,out csv)==null && note=="慢推","AI reply");
                Check(ShotChat.Read("{\"choices\":[{\"message\":{\"content\":\"0,0,15,100,50\\n4,0,5,70,NaN\"}}]}",out note,out csv)!=null,"AI safety");
                File.WriteAllText(Path.Combine(root,"request-test.json"),ShotChat.Request("example",new List<ShotChat.Message>(), "向上\"推\n近",null,new List<byte[]>{new byte[]{1,2,3}}));
                Debug.Log("[ReCamTest] Offline chat JSON, keyframe validation passed");
                Debug.Log("[ReCamTest] GPU checks complete");
            }
            finally
            {
                RenderTexture.active=original;
                Object.DestroyImmediate(source); Object.DestroyImmediate(target);
                Object.DestroyImmediate(chart); Object.DestroyImmediate(host);
            }
        }
    }
}
