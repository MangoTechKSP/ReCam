#if UNITY_EDITOR
using System;
using UnityEngine;
using Object=UnityEngine.Object;

namespace ReCam.EditorTools
{
    public static class PlumeRenderChecks
    {
        const int Width=480, Height=288, Layer=29;
        struct Signal { internal int Length,Width,Count; }
        static void Check(bool ok,string name)
        {
            if(!ok) throw new InvalidOperationException("Replay plumes: "+name);
        }

        static Signal Measure(Camera src,Camera cam,RenderTexture rt,Texture2D read,
            Vector3 eye,Quaternion rot,float focal,bool depth=true)
        {
            StudioCamera.Configure(cam,src,rt,eye,rot,focal,false,36,depth);
            Check(cam.depthTextureMode==(depth ? DepthTextureMode.Depth : DepthTextureMode.None),"depth ownership");
            Check(cam.useJitteredProjectionMatrixForTransparentRendering &&
                cam.nonJitteredProjectionMatrix==cam.projectionMatrix,"transparent projection");
            cam.Render();
            RenderTexture.active=rt;
            read.ReadPixels(new Rect(0,0,Width,Height),0,0);
            read.Apply();
            var pixels=read.GetPixels32();
            int left=Width,bottom=Height,right=-1,top=-1,n=0;
            for(int y=0;y<Height;y++) for(int x=0;x<Width;x++)
            {
                if(pixels[y*Width+x].r<6) continue;
                left=Math.Min(x,left); right=Math.Max(x,right);
                bottom=Math.Min(y,bottom); top=Math.Max(y,top);
                n++;
            }
            return new Signal {Length=right-left+1,Width=top-bottom+1,Count=n};
        }

        public static void Run()
        {
            Check(ReplayPlumes.IsEffectShader("Waterfall/Additive (Volumetric)") &&
                ReplayPlumes.IsEffectShader("Waterfall/Distortion (Dynamic)") &&
                !ReplayPlumes.IsEffectShader("KSP/Emissive/Diffuse"),"dynamic mesh exclusion");
            var old=RenderTexture.active;
            var rt=new RenderTexture(Width,Height,24,RenderTextureFormat.ARGB32);
            var pixels=new Texture2D(Width,Height,TextureFormat.RGBA32,false,true);
            var src=new GameObject("Live camera").AddComponent<Camera>();
            var cam=new GameObject("Replay camera").AddComponent<Camera>();
            var ship=new GameObject("Ghost");
            var wall=GameObject.CreatePrimitive(PrimitiveType.Cube);
            var black=new Material(Shader.Find("Unlit/Color")) {color=Color.black};
            var visible=wall.GetComponent<Renderer>();
            var preHidden=new GameObject("Particle effect");
            preHidden.transform.SetParent(wall.transform,false);
            var emitter=preHidden.AddComponent<MeshRenderer>();
            emitter.forceRenderingOff=true;
            var originals=new ReplayOcclusion();
            var side=Vector3.back*16;
            var forward=Quaternion.identity;
            var nozzle=Vector3.left*1.95f;
            var direction=Quaternion.Euler(0,90,0);
            src.enabled=cam.enabled=false;
            src.cullingMask=1<<Layer;
            src.clearFlags=CameraClearFlags.SolidColor;
            src.backgroundColor=Color.black;
            src.nonJitteredProjectionMatrix=Matrix4x4.Perspective(70,1,.2f,400);
            src.useJitteredProjectionMatrixForTransparentRendering=false;
            wall.layer=Layer;
            wall.transform.position=Vector3.forward*2;
            wall.transform.localScale=new Vector3(9,4,.3f);
            visible.sharedMaterial=black;
            try
            {
                using(var plume=new ReplayPlumes(ship.transform,1,Layer))
                {
                    plume.Set(0,nozzle,direction,1.5f,1);
                    plume.Commit();
                    var a=Measure(src,cam,rt,pixels,side,forward,50,false);
                    var b=Measure(src,cam,rt,pixels,side,forward,100);
                    Check(a.Count>200 && a.Length>100 && a.Width>10,"side view");
                    Check(Math.Abs(b.Length-2*a.Length)<10 && Math.Abs(b.Width-2*a.Width)<6,
                        "50/100 mm projection ("+a.Length+" x "+a.Width+" vs "+b.Length+" x "+b.Width+")");
                    var far=Measure(src,cam,rt,pixels,side*2,forward,100);
                    Check(Math.Abs(far.Length-a.Length)<6,"camera distance");
                    plume.SelectPass(cam,src);
                    Check(Measure(src,cam,rt,pixels,side,forward,50).Count==0,"overlapping far pass");
                    plume.SelectPass(cam,null);
                    Check(Measure(src,cam,rt,pixels,side,forward,50).Count==a.Count,"near pass restored");
                    wall.transform.position=Vector3.back*2;
                    var behind=Measure(src,cam,rt,pixels,side,forward,50);
                    Check(behind.Count==0,"opaque object in front");
                    originals.Add(wall.transform);
                    originals.Add(preHidden.transform);
                    try
                    {
                        originals.Hide();
                        var solo=Measure(src,cam,rt,pixels,side,forward,50);
                        Check(solo.Count==a.Count && visible.forceRenderingOff,"ship hidden for replay");
                    }
                    finally { originals.Restore(); }
                    Check(!visible.forceRenderingOff && emitter.forceRenderingOff,"preserve pre-hidden effects");
                    var end=Measure(src,cam,rt,pixels,Vector3.right*16,Quaternion.LookRotation(Vector3.left),100);
                    Check(end.Count>100 && Math.Abs(end.Length-end.Width)<6,"axial view");
                    wall.transform.position=Vector3.forward*2;
                    plume.Set(0,nozzle,direction,1.5f,0);
                    plume.Commit();
                    Check(Measure(src,cam,rt,pixels,side,forward,50).Count==0,"shutdown");
                    Check(!src.useJitteredProjectionMatrixForTransparentRendering &&
                        src.depthTextureMode==DepthTextureMode.None,"source camera unchanged");
                    Debug.Log("[ReCamTest] Replay plumes: 50/100 mm "+a.Length+"/"+b.Length+
                        " px, axial "+end.Count+" px, occluded "+behind.Count+" px, restoration OK");
                }
            }
            finally
            {
                originals.Clear();
                RenderTexture.active=old;
                cam.targetTexture=null;
                Object.DestroyImmediate(src.gameObject); Object.DestroyImmediate(cam.gameObject);
                Object.DestroyImmediate(ship); Object.DestroyImmediate(wall);
                Object.DestroyImmediate(black); Object.DestroyImmediate(pixels);
                rt.Release(); Object.DestroyImmediate(rt);
            }
        }
    }
}
#endif
