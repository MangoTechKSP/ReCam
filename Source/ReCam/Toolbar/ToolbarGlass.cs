using System;
using UnityEngine;
using Object=UnityEngine.Object;

namespace ReCam
{
    // Only the moving hover highlight has a surface. Idle icons have no backing.
    // Neither camera color nor the graphics device ever has to be read back.
    public sealed class ToolbarGlass : IDisposable
    {
        static readonly int Surface=Shader.PropertyToID("_Surface");
        static readonly int Region=Shader.PropertyToID("_Region");
        static readonly int Contact=Shader.PropertyToID("_Contact");
        static readonly int Response=Shader.PropertyToID("_Response");
        Material material;
        public RenderTexture Image {get; private set;}
        public Rect Area {get; private set;}

        public ToolbarGlass(Shader shader)
        {
            material=new Material(shader) { hideFlags=HideFlags.HideAndDontSave };
        }

        public void Render(Texture scene,ToolbarLayout layout,float strength)
        {
            Rect row=layout.Row;
            float size=layout.Size;
            if(layout.Highlight<=0) return;
            int pad=Mathf.CeilToInt(size*.07f);
            int w=(int)size+2*pad,h=w;
            Area=new Rect(Mathf.Round(layout.HighlightX-w*.5f),row.y-pad,w,h);
            if(!Image || Image.width!=w || Image.height!=h)
            {
                DropTarget();
                Image=new RenderTexture(w,h,0,RenderTextureFormat.ARGB32)
                {
                    name="ReCam glass strip",hideFlags=HideFlags.HideAndDontSave,
                    wrapMode=TextureWrapMode.Clamp,filterMode=FilterMode.Bilinear,
                    useMipMap=false,autoGenerateMips=false
                };
                if(!Image.Create()) throw new InvalidOperationException("Glass render target unavailable.");
            }
            Vector2 view=layout.Viewport;
            Vector2 pointer=layout.Pointer-Area.center;
            float speed=Mathf.Clamp(layout.Motion.Velocity*.088f,-1,1);
            material.SetVector(Surface,new Vector4(w,h,size,size));
            material.SetVector(Region,new Vector4(Area.x,Area.y,1/view.x,1/view.y));
            material.SetVector(Contact,new Vector4(pointer.x,pointer.y,layout.HighlightX-Area.center.x,layout.Highlight));
            material.SetVector(Response,new Vector4(strength,Mathf.Clamp01(layout.Motion.Amount),speed,scene?1:0));
            var old=RenderTexture.active;
            try { Graphics.Blit(scene?scene:Texture2D.blackTexture,Image,material,0); }
            finally { RenderTexture.active=old; }
        }

        static void Free(Object value)
        {
            if(!value) return;
            if(Application.isPlaying) Object.Destroy(value);
            else Object.DestroyImmediate(value);
        }
        void DropTarget()
        {
            if(Image) { Image.Release(); Free(Image); Image=null; }
        }
        public void Dispose()
        {
            DropTarget(); Free(material); material=null;
        }
    }
}
