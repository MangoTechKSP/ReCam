using System;
using UnityEngine;
using Object=UnityEngine.Object;

namespace ReCam.EditorTools
{
    public static class TransparentRenderChecks
    {
        const int W=480,H=270;
        static void Check(bool ok,string what) { if(!ok) throw new Exception("Transparent projection: "+what); }

        public static void Run()
        {
            var prior=RenderTexture.active;
            var oldWaterfall=WaterfallSupport.Installed;
            var cam=new GameObject("Camera 00").AddComponent<Camera>();
            var plane=GameObject.CreatePrimitive(PrimitiveType.Quad);
            var block=GameObject.CreatePrimitive(PrimitiveType.Cube);
            var alpha=new Material(Shader.Find("Unlit/Transparent"));
            var black=new Material(Shader.Find("Unlit/Color")) { color=Color.black };
            var target=new RenderTexture(W,H,24);
            var read=new Texture2D(W,H,TextureFormat.RGBA32,false,true);
            bool correct=false,hasDepth=false;
            Camera.CameraCallback observe=c=>{
                if(c!=cam) return;
                correct=c.useJitteredProjectionMatrixForTransparentRendering;
                hasDepth=(c.depthTextureMode & DepthTextureMode.Depth)!=0;
            };
            try
            {
                cam.enabled=false;
                cam.targetTexture=target; cam.aspect=(float)W/H;
                cam.cullingMask=1<<29; cam.clearFlags=CameraClearFlags.SolidColor;
                cam.backgroundColor=Color.black;
                cam.fieldOfView=60;
                var stale=cam.projectionMatrix;
                cam.nonJitteredProjectionMatrix=stale;
                cam.useJitteredProjectionMatrixForTransparentRendering=false;
                cam.depthTextureMode=DepthTextureMode.None;
                plane.layer=block.layer=29;
                plane.transform.position=Vector3.forward*12;
                block.transform.position=Vector3.forward*14;
                block.transform.localScale=new Vector3(4,4,.1f);
                plane.GetComponent<Renderer>().sharedMaterial=alpha;
                block.GetComponent<Renderer>().sharedMaterial=black;
                WaterfallSupport.Installed=true;
                using(var stack=new CameraStack())
                {
                    Camera.onPreRender+=observe;
                    int previous=0;
                    foreach(float mm in new[]{50f,100f})
                    {
                        stack.Set(cam,CameraSettings.VerticalFov(mm,cam.aspect));
                        var width=Measure(cam,read);
                        Check(correct && hasDepth,"stale projection and depth during render");
                        Check(!cam.useJitteredProjectionMatrixForTransparentRendering &&
                            cam.depthTextureMode==DepthTextureMode.None && cam.nonJitteredProjectionMatrix==stale,
                            "restored external state");
                        Check(Mathf.Abs(width-W*mm/36/12)<3,"incorrect alpha width "+width+" at "+mm);
                        if(previous>0) Check(Math.Abs(previous*2-width)<4,"50 to 100 mm");
                        previous=width;
                    }
                    block.transform.position=Vector3.forward*8;
                    Check(Measure(cam,read)==0,"front occluder");
                    var taa=cam.projectionMatrix;
                    taa.m02+=.001f;
                    cam.nonJitteredProjectionMatrix=taa;
                    cam.depthTextureMode=DepthTextureMode.Depth|DepthTextureMode.MotionVectors;
                    cam.Render();
                    Check(!correct && hasDepth && cam.nonJitteredProjectionMatrix==taa &&
                        cam.depthTextureMode==(DepthTextureMode.Depth|DepthTextureMode.MotionVectors),"real TAA and borrowed depth");
                    WaterfallSupport.Installed=false;
                    cam.depthTextureMode=DepthTextureMode.None;
                    cam.Render();
                    Check(!hasDepth,"no depth for missing plugin");
                }
                Debug.Log("[ReCamTest] Transparent projection: stale TAA, 50/100 mm, occlusion, jitter and depth ownership passed");
            }
            finally
            {
                Camera.onPreRender-=observe;
                WaterfallSupport.Installed=oldWaterfall;
                cam.targetTexture=null;
                RenderTexture.active=prior;
                Object.DestroyImmediate(cam.gameObject);
                Object.DestroyImmediate(plane); Object.DestroyImmediate(block);
                Object.DestroyImmediate(target); Object.DestroyImmediate(read);
                Object.DestroyImmediate(alpha); Object.DestroyImmediate(black);
            }
        }

        static int Measure(Camera camera,Texture2D pixels)
        {
            camera.Render();
            RenderTexture.active=camera.targetTexture;
            pixels.ReadPixels(new Rect(0,0,W,H),0,0);
            var data=pixels.GetPixels32();
            int width=0;
            for(int x=0;x<W;x++) if(data[W*H/2+x].r>64) ++width;
            return width;
        }
    }
}
