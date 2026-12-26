using System;
using System.IO;
using UnityEngine;
using Object=UnityEngine.Object;

namespace ReCam.EditorTools
{
    public static class HudRenderChecks
    {
        public static void Run(string root)
        {
            var original=RenderTexture.active;
            using(var hud=new FlightHud())
            foreach(var format in new[]{RenderTextureFormat.ARGB32,RenderTextureFormat.ARGBHalf})
            {
                var rt=new RenderTexture(960,540,24,format);
                var read=new Texture2D(960,540,format==RenderTextureFormat.ARGBHalf ?
                    TextureFormat.RGBAHalf : TextureFormat.RGBA32,false,true);
                try
                {
                    RenderTexture.active=rt;
                    GL.Clear(true,true,new Color(.32f,.4f,format==RenderTextureFormat.ARGBHalf?2.5f:.6f,1));
                    RenderTexture.active=original;
                    hud.Draw(rt,127.38,-98.6,1254.9,2000f);
                    if(RenderTexture.active!=original) throw new Exception("HUD changed the active target");
                    RenderTexture.active=rt;
                    read.ReadPixels(new Rect(0,0,960,540),0,0);
                    read.Apply();
                    if(format==RenderTextureFormat.ARGBHalf && read.GetPixel(850,300).b<2)
                        throw new Exception("HUD clipped HDR highlights");
                    if(format==RenderTextureFormat.ARGB32)
                        File.WriteAllBytes(Path.Combine(root,"FlightHud.png"),read.EncodeToPNG());
                    int ink=0;
                    for(int y=10;y<85;y++)
                    for(int x=10;x<600;x++)
                        if(read.GetPixel(x,y).r>.8f) ink++;
                    if(ink<300 || read.GetPixel(30,40).r>.22f || read.GetPixel(30,500).r<.25f)
                        throw new Exception("HUD bar or labels missing: "+format+" count "+ink);
                }
                finally
                {
                    RenderTexture.active=original;
                    Object.DestroyImmediate(rt);
                    Object.DestroyImmediate(read);
                }
            }
            Debug.Log("[ReCamTest] Flight HUD SDR + HDR, position and untouched highlights passed");
        }
    }
}
