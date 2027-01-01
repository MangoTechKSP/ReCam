using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using UnityEngine;
using Object=UnityEngine.Object;

namespace ReCam.EditorTools
{
    // Run the ordinary spatial and finish stages, without optics, ReAtmo or additional sharpening.
    public static class FiltersRenderChecks
    {
        const int W=960,H=540;
        static readonly CultureInfo Inv=CultureInfo.InvariantCulture;
        static string Number(double value) => value.ToString("0.00",Inv);
        static string Escape(string value)
        {
            if(value.Contains(":/") || value.Contains(":\\") || value.Contains("\\\\") || value.StartsWith("/"))
                value=Path.GetFileName(value.Replace('\\','/'));
            return value.Replace("&","&amp;").Replace("<","&lt;").Replace(">","&gt;")
                .Replace("\"","&quot;").Replace("'","&#39;");
        }
        static string Kind(string key) => key=="test"?"Test case":key=="source"?"Source file":"Game cache";
        static string Mode(string aa) => aa=="TemporalAntialiasing"?"TAA":aa=="FastApproximateAntialiasing"?"FXAA":
            aa=="SubpixelMorphologicalAntialiasing"?"SMAA":aa=="None"?"AA off":aa;
        static Color[] Input(string root)
        {
            var pair=new Texture2D(2,2,TextureFormat.RGBA32,false,true);
            try
            {
                if(!pair.LoadImage(File.ReadAllBytes(Path.Combine(root,"StudioViews.png"))) || pair.width!=2*W || pair.height!=H)
                    throw new InvalidDataException("StudioViews dimension mismatch");
                var pixels=pair.GetPixels(0,0,W,H);
                // Keep the image aspect fixed. Overlay an exposure wedge and hue patches at the bottom.
                for(int x=0;x<W;x++)
                {
                    int cell=x/40;
                    float grey=cell<10?cell/10f:cell==10?1:2.2f;
                    Color patch=cell<12?new Color(grey,grey,grey,1):Color.HSVToRGB((cell-12)/12f,.74f,.87f);
                    for(int y=0;y<24;y++) pixels[y*W+x]=x%40==0 || y==23 ? Color.black : patch;
                }
                return pixels;
            }
            finally { Object.DestroyImmediate(pair); }
        }
        public static int Run(IEnumerable<KeyValuePair<string,CamProfile>> tests,string root,Camera cam,
            Func<string,Shader> find,Func<string,Texture> lookup)
        {
            var before=RenderTexture.active;
            var input=new Texture2D(W,H,TextureFormat.RGBAFloat,false,true);
            var read=new Texture2D(W,H,TextureFormat.RGBAFloat,false,true);
            var jpeg=new Texture2D(W,H,TextureFormat.RGB24,false,true);
            var src=new RenderTexture(W,H,0,RenderTextureFormat.ARGBHalf,RenderTextureReadWrite.Linear);
            var mid=new RenderTexture(W,H,0,RenderTextureFormat.ARGBHalf,RenderTextureReadWrite.Linear);
            var dst=new RenderTexture(W,H,0,RenderTextureFormat.ARGBHalf,RenderTextureReadWrite.Linear);
            try
            {
                var shots=new Dictionary<string,int>(StringComparer.Ordinal);
                int Save(Color[] pixels)
                {
                    jpeg.SetPixels(pixels); jpeg.Apply(false,false);
                    string data=Convert.ToBase64String(jpeg.EncodeToJPG(93));
                    if(!shots.TryGetValue(data,out var slot)) shots.Add(data,slot=shots.Count);
                    return slot;
                }
                Color[] Capture(RenderTexture rt)
                {
                    RenderTexture.active=rt;
                    read.ReadPixels(new Rect(0,0,W,H),0,0,false);
                    RenderTexture.active=before;
                    return read.GetPixels();
                }
                input.SetPixels(Input(root)); input.Apply(false,true);
                Graphics.Blit(input,src);
                Color[] reference=Capture(src);
                Save(reference);
                int count=0,alerts=0;
                var controls=new StringBuilder();
                var profiles=tests.ToList();
                using(var stage=new FinishPipeline(find,lookup))
                using(var spatial=new SpatialPipeline(find))
                foreach(var group in profiles.GroupBy(k=>k.Key).OrderBy(g=>g.Key,StringComparer.Ordinal))
                {
                    controls.Append("<section><h2>"+Kind(group.Key)+" <span>"+group.Count()+"</span></h2>");
                    foreach(var entry in group)
                    {
                        CamProfile p=entry.Value;
                        var issues=ProfileCheck.Inspect(p,lookup);
                        if(issues.Count>0) alerts++;
                        cam.allowHDR=p.Hdr;
                        spatial.Configure(cam,p,false);
                        if(spatial.Active) spatial.Render(src,mid);
                        stage.Configure(p,++count,false,false,0);
                        stage.Render(spatial.Active?mid:src,dst);
                        var rgb=Capture(dst);
                        if(entry.Key=="source" && p.Name=="ReCam Soft Gold")
                        {
                            // Read the centers of the neutral patches in the chart.
                            Color Patch(int n) => rgb[12*W+40*n+20];
                            Color shade=Patch(2), light=Patch(8);
                            if(issues.Count!=0 || !(shade.b>shade.g && shade.g>shade.r &&
                                light.r>light.g && light.g>light.b && Patch(11).r>Patch(10).r))
                                throw new InvalidDataException("Soft Gold shadow or highlight response");
                            Debug.Log("[ReCamTest] Soft Gold cool shadows, warm highlights and HDR separation passed");
                        }
                        double sum=0,diff=0;
                        for(int i=0;i<rgb.Length;i++)
                        {
                            Color a=rgb[i], b=reference[i];
                            if(!(Math.Abs(a.r)<=65504 && Math.Abs(a.g)<=65504 && Math.Abs(a.b)<=65504))
                                throw new InvalidDataException("Invalid RGB pixel "+p.Name+" at "+(i%W)+","+(i/W));
                            sum+=a.r+a.g+a.b;
                            diff+=Math.Abs(Mathf.Clamp01(a.r)-Mathf.Clamp01(b.r))+
                                Math.Abs(Mathf.Clamp01(a.g)-Mathf.Clamp01(b.g))+Math.Abs(Mathf.Clamp01(a.b)-Mathf.Clamp01(b.b));
                        }
                        double mean=sum/(rgb.Length*3);
                        if(!(mean>.001 && mean<20)) throw new InvalidDataException("Invalid profile output "+p.Name+" mean="+mean);
                        string issue=string.Join("  ·  ",issues.Select(Escape));
                        var effects=string.Join("   ·   ",p.Effects.Where(x=>x.Value.Enabled).Select(x=>Escape(x.Key)));
                        string delta=Number(100*diff/(rgb.Length*3));
                        controls.Append("<button class='pick' data-src='"+Save(rgb)+"' data-group='"+Kind(entry.Key)+
                            "' data-issue='"+issue+"' data-mode='"+(p.Hdr?"HDR":"SDR")+"  ·  "+Escape(Mode(p.Antialiasing))+
                            "' data-fx='"+effects+"' data-mean='"+Number(mean)+"' data-delta='"+delta+"'>"+
                            "<i>"+count.ToString("D3")+"</i><b>"+Escape(p.Name)+"</b><span>"+
                            (issues.Count>0?"⚠ ":"")+delta+"%</span></button>");
                    }
                    controls.Append("</section>");
                }
                using(var html=new StreamWriter(Path.Combine(root,"FilterReport.html"),false,new UTF8Encoding(false)))
                {
                    html.Write(Start.Replace("@count",count.ToString()).Replace("@alerts",alerts.ToString()));
                    html.Write(controls); html.Write(End);
                    foreach(var image in shots.OrderBy(s=>s.Value))
                        html.Write("<img id='p"+image.Value+"' alt='' src='data:image/jpeg;base64,"+image.Key+"'>");
                    html.Write(Script);
                }
                Debug.Log("[ReCamTest] Filter report "+count+" frames, "+alerts+" with diagnostics, "+
                    ((long)count*W*H)+" finite RGB pixels, "+shots.Count+" distinct images including baseline");
                return count;
            }
            finally
            {
                RenderTexture.active=before;
                Object.DestroyImmediate(input); Object.DestroyImmediate(read); Object.DestroyImmediate(jpeg);
                Object.DestroyImmediate(src); Object.DestroyImmediate(mid); Object.DestroyImmediate(dst);
            }
        }
        const string Start=@"<!doctype html>
<html lang='en'><head><meta charset='utf-8'><meta name='viewport' content='width=device-width,initial-scale=1'>
<title>ReCam • Filter comparison</title>
<style>
*{box-sizing:border-box}body{margin:0;background:#0c121b;color:#eaf1f6;font:14px/1.55 'Microsoft YaHei UI',system-ui,sans-serif}
button,input{font:inherit;color:inherit;border:1px solid #33404f;background:#172230;border-radius:8px;padding:9px 13px}button{cursor:pointer}button:hover{border-color:#77e1d6}button:focus-visible,input:focus-visible{outline:2px solid #77e1d6}
header,nav,.row,.facts,.pick{display:flex;align-items:center;gap:12px;flex-wrap:wrap}header{padding:18px 3vw;border-bottom:1px solid #283444;background:#0f1722}
header strong{font:700 21px system-ui;letter-spacing:-.03em;color:#76ead7}header span{margin-right:auto;font-size:17px;font-weight:bold}small,header div,footer,i{font-size:12px;color:#99adbf}header b{color:#f2f6fa;font-variant-numeric:tabular-nums}
main{display:grid;grid-template-columns:minmax(268px,24%) 1fr;max-width:1540px;margin:auto}
aside{padding:22px 14px;border-right:1px solid #283444}#choices{height:calc(100vh - 195px);min-height:290px;overflow:auto;scrollbar-color:#394b60 transparent}input{width:100%;margin-bottom:8px}#warn{width:100%;padding:6px 10px;font-size:12px;margin-bottom:9px}
h2{font-size:13px;color:#bad0e1;background:#0c121b;margin:0;padding:12px 9px;position:sticky;top:0}h2 span{float:right;color:#7acec1}
.pick{width:100%;border:1px solid transparent;text-align:left;background:none;padding:9px 8px;gap:10px;flex-wrap:nowrap}.pick b{font-size:13px;font-weight:500;overflow-wrap:anywhere}.pick i{font:12px monospace}.pick span{margin-left:auto;color:#a5bacb;font-size:12px;font-variant-numeric:tabular-nums}.pick.active,#warn.active{background:#173d40;color:#80f1dd;border-color:#27615f}.pick.active i,.pick.active span{color:#80f1dd}
article{min-width:0;padding:22px 3vw 28px}.row{justify-content:space-between}h1{font:600 clamp(20px,2.1vw,30px)/1.25 system-ui;margin:4px 0 14px;overflow-wrap:anywhere}
figure{position:relative;margin:0 auto 16px;background:#05080d;overflow:hidden;border-radius:12px;cursor:pointer;user-select:none;touch-action:pan-y}figure img{width:100%;display:block;aspect-ratio:16/9}figcaption{position:absolute;top:14px;left:14px;font-size:12px;padding:5px 10px;background:#060e19d9;border-radius:6px;color:white;pointer-events:none}
#hold{background:#78e6cf;color:#09221c;font-weight:bold;touch-action:none;user-select:none}nav{gap:7px}nav button{padding:8px 12px}button:disabled{opacity:.42;cursor:default}.facts{margin:16px 0 7px;color:#abc0d3;gap:24px}.facts b{color:white;font-size:18px;font-weight:600;font-variant-numeric:tabular-nums}#diagnostic{overflow-wrap:anywhere;color:#7ae5c8;font-size:13px}#diagnostic.bad{color:#ffd496}#fx{font:12px/1.8 system-ui;color:#b3c8da;overflow-wrap:anywhere}footer{border-top:1px solid #24303f;margin-top:13px;padding-top:12px}
[hidden]{display:none!important}@media(max-width:790px){main{display:flex;flex-direction:column-reverse}aside{padding:12px 4vw}article{padding:14px 4vw 4px}#choices{height:370px}header{padding:12px 4vw}.facts{gap:12px}.row{gap:8px}small{font-size:11px}nav{margin-left:auto}}
</style></head><body>
<header><strong>ReCam</strong><span>Filter comparison</span><div><b>@count</b> profiles <b>@alerts</b> with warnings · Standalone Unity checks</div></header>
<main><aside><input id='search' type='search' placeholder='Search presets, effects or sources' aria-label='Search presets'><button id='warn'>Warnings only @alerts</button><div id='choices'>";
        const string End=@"</div></aside>
<article><div class='row'><small id='meta'></small><small>960 × 540 / Standalone render</small></div>
<h1 id='name'></h1><figure id='view'><img id='scene' alt='Test scene and color chart' draggable='false'><figcaption id='tag'>Filtered</figcaption></figure>
<div class='row'><button id='hold'>Hold for original</button><small>Or hold Space to compare</small><nav><button id='prev'>← Previous</button><button id='next'>Next →</button></nav></div>
<div class='facts'><div>Mean change <b id='delta'></b></div><div>Mean RGB <b id='avg'></b></div><div>Pixel check <b>Passed</b></div></div>
<div id='diagnostic'></div><p id='fx'></p>
<footer>Mean change is the mean absolute RGB difference from the original, normalized to the display range. Higher values mean a larger change. Checks use floating-point pixels before preview compression.<br>
Sources count separately and may share names. Every render uses the same static scene and chart with extra sharpening, optics and ReAtmo off. Verify depth, motion vectors, temporal AA and mod interactions in flight.</footer>
</article></main><div hidden>";
        const string Script=@"</div><script>
const $=s=>document.getElementById(s), items=Array.from(document.querySelectorAll('.pick'));
let current,shown=[],original=false;
function showRaw(flag){
 original=flag;
 if(!current)return;
 $('scene').src=$('p'+(flag?'0':current.dataset.src)).src;
 $('tag').textContent=flag?'Original':'Filtered';
}
function select(el,scroll){
 if(!el)return;
 if(current)current.classList.remove('active');
 current=el;el.classList.add('active');
 if(scroll)el.scrollIntoView({block:'nearest'});
 const d=el.dataset;
 $('name').textContent=el.querySelector('b').textContent;
 $('meta').textContent=d.group+' / '+el.querySelector('i').textContent+' / '+d.mode;
 $('delta').textContent=d.delta+'%';$('avg').textContent=d.mean;
 $('fx').textContent=d.fx||'No individual effects enabled';
 $('diagnostic').textContent=d.issue?'Warnings '+d.issue:'Profile passed · No missing assets or unknown fields';
 $('diagnostic').classList.toggle('bad',!!d.issue);
 $('prev').disabled=shown.indexOf(el)<=0;$('next').disabled=shown.indexOf(el)>=shown.length-1;
 showRaw(original);
}
function filter(){
 const q=$('search').value.trim().toLowerCase(), issues=$('warn').classList.contains('active');
 shown=items.filter(e=>{
  e.hidden=(issues&&!e.dataset.issue)||!(e.textContent+' '+e.dataset.fx+' '+e.dataset.mode+' '+e.dataset.group).toLowerCase().includes(q);
  return !e.hidden;
 });
 document.querySelectorAll('section').forEach(s=>s.hidden=!s.querySelector('.pick:not([hidden])'));
 $('none').hidden=!!shown.length;
 if(shown.length)select(shown.includes(current)?current:shown[0],false);
 else $('prev').disabled=$('next').disabled=true;
}
const nothing=document.createElement('p');nothing.id='none';nothing.textContent='No matches';$('choices').appendChild(nothing);
items.forEach(e=>e.onclick=()=>select(e,false));
$('warn').disabled=!items.some(e=>e.dataset.issue);
$('warn').onclick=()=>{$('warn').classList.toggle('active');filter()};
$('search').oninput=filter;
$('prev').onclick=()=>select(shown[shown.indexOf(current)-1],true);
$('next').onclick=()=>select(shown[shown.indexOf(current)+1],true);
for(const id of ['hold','view']){
 $(id).onpointerdown=e=>{if(e.button===0){$(id).setPointerCapture(e.pointerId);showRaw(true)}};
 $(id).onlostpointercapture=()=>showRaw(false);
}
window.onpointerup=window.onpointercancel=window.onblur=()=>showRaw(false);
window.onkeydown=e=>{
 if(e.target===$('search'))return;
 if(e.code==='Space'){e.preventDefault();if(!e.repeat)showRaw(true)}
 if(e.key==='ArrowLeft')$('prev').click();
 if(e.key==='ArrowRight')$('next').click();
};
window.onkeyup=e=>{if(e.code==='Space')showRaw(false)};
filter();
</script></body></html>";
    }
}
