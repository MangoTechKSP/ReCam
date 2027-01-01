using System;
using UnityEngine;

namespace ReCam
{
    // Keep the light field on the GPU. The last pass emits five small
    // rectangles per occupied window, regardless of the number of bright pixels.
    internal sealed class LensReflections : IDisposable
    {
        readonly Material material;

        public LensReflections(Shader shader)
        {
            material=new Material(shader) { hideFlags=HideFlags.HideAndDontSave };
        }

        static RenderTexture Field(int w,int h,RenderTextureFormat format)
        {
            var rt=RenderTexture.GetTemporary(w,h,0,format,RenderTextureReadWrite.Linear);
            rt.filterMode=FilterMode.Point;
            rt.wrapMode=TextureWrapMode.Clamp;
            return rt;
        }

        internal void Render(RenderTexture source,RenderTexture target,Texture exposure,CameraSettings lens,float captureGain)
        {
            int w=(source.width+15)/16, h=(source.height+15)/16;
            int columns=(w+3)/4+1, rows=(h+3)/4+1;
            float aspect=(float)source.width/source.height;
            float stop=Mathf.Clamp(Mathf.Sqrt(5.6f/lens.Aperture),.54f,1.65f);
            // Express integrated power relative to a 1080-line image.
            float pitch=67.5f/h;
            float gain=lens.FlareStrength;
            material.SetVector("_Grid",new Vector4(columns,rows,.006f*pitch*pitch*captureGain,aspect));
            material.SetVector("_Response",new Vector4(lens.Streaks*gain,lens.Halos*gain,lens.Ghosts*gain,lens.StreakLength));
            material.SetVector("_Iris",new Vector4(1f/w,1f/h,stop,Mathf.Max(.009f,2.6f/target.height)));
            material.SetFloat("_Threshold",lens.FlareThreshold);
            material.SetTexture("_Exposure",exposure);
            var previous=RenderTexture.active;
            RenderTexture lights=null, cells=null, emitters=null;
            try
            {
                lights=Field(w*4,h*4,RenderTextureFormat.ARGBHalf);
                Graphics.Blit(source,lights,material,0);
                cells=Field(w,h,RenderTextureFormat.ARGBFloat);
                Graphics.Blit(lights,cells,material,1);
                RenderTexture.ReleaseTemporary(lights);
                lights=null;
                emitters=Field(columns,rows,RenderTextureFormat.ARGBFloat);
                Graphics.Blit(cells,emitters,material,2);
                material.SetTexture("_Emitters",emitters);
                Graphics.SetRenderTarget(target);
                GL.Clear(false,true,Color.clear);
                if(material.SetPass(3))
                    Graphics.DrawProceduralNow(MeshTopology.Triangles,columns*rows*30);
            }
            finally
            {
                RenderTexture.active=previous;
                material.SetTexture("_Emitters",null);
                if(lights) RenderTexture.ReleaseTemporary(lights);
                if(cells) RenderTexture.ReleaseTemporary(cells);
                if(emitters) RenderTexture.ReleaseTemporary(emitters);
            }
        }

        public void Dispose() => GradeLut.Release(material);
    }
}
