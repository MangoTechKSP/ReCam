using UnityEngine;

namespace ReCam
{
    // Keep the sharp plane on the original texture. Wider discs sample a prefiltered
    // quarter-size surface so that sparse taps do not leave twelve copies of each edge.
    internal static class LensSampling
    {
        static readonly int Reduced=Shader.PropertyToID("_Reduced");
        static readonly int Wide=Shader.PropertyToID("_Wide");
        internal static void Blit(Texture source,RenderTexture output,Material material,bool wide)
        {
            RenderTexture soft=null;
            try
            {
                if(wide && source.width>=16 && source.height>=16)
                {
                    var frame=source as RenderTexture;
                    soft=RenderTexture.GetTemporary((source.width+3)/4,(source.height+3)/4,0,
                        frame?frame.format:RenderTextureFormat.ARGB32,
                        frame && frame.sRGB?RenderTextureReadWrite.sRGB:RenderTextureReadWrite.Linear);
                    soft.filterMode=FilterMode.Bilinear;
                    soft.wrapMode=TextureWrapMode.Clamp;
                    Graphics.Blit(source,soft,material,1);
                    material.SetTexture(Reduced,soft);
                }
                material.SetFloat(Wide,soft?1:0);
                Graphics.Blit(source,output,material,0);
            }
            finally
            {
                if(soft) { material.SetTexture(Reduced,null); RenderTexture.ReleaseTemporary(soft); }
            }
        }
    }
}
