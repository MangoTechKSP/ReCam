using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Object=UnityEngine.Object;

namespace ReCam
{
    // A single transparent mesh, with no font, bitmap, full-frame copy or Canvas.
    internal sealed class FlightHud : IDisposable
    {
        private static readonly Color32 Ink=new Color32(243,249,255,255), Cyan=new Color32(80,235,226,255);
        private readonly List<Vector3> vertices=new List<Vector3>(2048);
        private readonly List<Color32> colors=new List<Color32>(2048);
        private readonly List<int> indices=new List<int>(3072);
        private Material paint;
        private Mesh mesh;
        private float x,y,size;
        private Color32 color;

        private void Quad(float x0,float y0,float x1,float y1,float x2,float y2,float x3,float y3,Color32 c)
        {
            int n=vertices.Count;
            vertices.Add(new Vector3(x0,y0)); vertices.Add(new Vector3(x1,y1));
            vertices.Add(new Vector3(x2,y2)); vertices.Add(new Vector3(x3,y3));
            colors.Add(c); colors.Add(c); colors.Add(c); colors.Add(c);
            indices.Add(n); indices.Add(n+1); indices.Add(n+2);
            indices.Add(n); indices.Add(n+2); indices.Add(n+3);
        }

        private void Box(float l,float t,float r,float b,Color32 c) => Quad(l,t,r,t,r,b,l,b,c);

        // Consecutive pairs are stroke coordinates on a 5 by 7 grid.
        private static readonly string[] Digits={
            "011030414536160501", "012026/0646", "01103041423313040646", "004023334445361605",
            "3036/20030444", "400003334445361605", "40100105163645433303", "00404116",
            "011030414233130201/1304051636454433", "06364541301001021343"
        };

        private void Stroke(string path)
        {
            float half=size*.425f, px=0, py=0;
            bool down=false;
            for(int i=0;i<path.Length;)
            {
                if(path[i]=='/') {down=false; i++; continue;}
                float tx=x+(path[i++]-'0')*size, ty=y+(path[i++]-'0')*size;
                if(down)
                {
                    float dx=tx-px,dy=ty-py;
                    float k=half/Mathf.Max(.0001f,Mathf.Sqrt(dx*dx+dy*dy));
                    float u=dx*k,v=dy*k;
                    Quad(px-u-v,py-v+u,tx+u-v,ty+v+u,tx+u+v,ty+v-u,px-u+v,py-v-u,color);
                }
                px=tx; py=ty; down=true;
            }
            x+=size*6.5f;
        }

        private void Type(char c)
        {
            switch(c)
            {
                case 'A': Stroke("060110304146/0343"); break;
                case 'D': Stroke("00304145360600"); break;
                case 'E': Stroke("40000646/0333"); break;
                case 'I': Stroke("0040/2026/0646"); break;
                case 'L': Stroke("000646"); break;
                case 'M': Stroke("0600234046"); break;
                case 'N': Stroke("06004640"); break;
                case 'P': Stroke("06003041423303"); break;
                case 'S': Stroke("40100102133344453606"); break;
                case 'T': Stroke("0040/2026"); break;
                case '/': Stroke("0640"); break;
                case '-': Stroke("0343"); break;
                case '.': Dot(6); break;
                case ':': Dot(2); x-=3.2f*size; Dot(5); break;
                default: x+=size*4; break;
            }
        }

        private void Dot(float row)
        {
            float top=y+(row-.6f)*size;
            Box(x,top,x+size*1.1f,top+size*1.1f,color);
            x+=size*3.2f;
        }

        private void Label(float left,string title)
        {
            x=left; y=13; size=1.62f; color=Cyan;
            for(int i=0;i<title.Length;i++) Type(title[i]);
            x=left; y=34; size=2.95f; color=Ink;
        }

        private void Integer(long n,int min=1)
        {
            if(n>=10 || min>1) Integer(n/10,min-1);
            Stroke(Digits[n%10]);
        }

        private void Reading(double value)
        {
            if(!(Math.Abs(value)<999999999)) { Type('-'); Type('-'); return; }
            if(Math.Abs(value)>9999999) size=2.35f;
            if(value<-.05) Type('-');
            long units=(long)Math.Round(Math.Abs(value)*10);
            Integer(units/10);
            if(units<10000000) { Type('.'); Integer(units%10); }
        }

        private void Build(double seconds,double altitude,double speed,float mm)
        {
            vertices.Clear(); colors.Clear(); indices.Clear();
            Box(0,0,754,68,new Color32(8,18,30,201));
            Box(0,0,4,68,Cyan);
            for(int i=0;i<3;i++)
            {
                float line=237+i*185;
                Box(line,13,line+1,55,new Color32(180,209,234,95));
            }
            long ticks=seconds>0 ? (long)Math.Round(Math.Min(seconds,3599999.99)*100) : 0;
            Label(20,"TIME");
            Integer(ticks/360000,2); Type(':'); Integer(ticks/6000%60,2);
            Type(':'); Integer(ticks/100%60,2); Type('.'); Integer(ticks%100,2);
            Label(255,"ALT  M"); Reading(altitude);
            Label(440,"SPD  M/S"); Reading(speed);
            Label(625,"LENS  MM"); Reading(mm);
            mesh.Clear(false);
            mesh.SetVertices(vertices);
            mesh.SetColors(colors);
            mesh.SetTriangles(indices,0);
        }

        internal void Draw(RenderTexture output,double seconds,double altitude,double speed,float mm)
        {
            if(output==null) throw new ArgumentNullException(nameof(output));
            if(paint==null)
            {
                var shader=Shader.Find("Hidden/Internal-Colored");
                if(shader==null || !shader.isSupported) throw new InvalidOperationException("HUD shader unavailable.");
                paint=new Material(shader){hideFlags=HideFlags.HideAndDontSave};
                paint.SetInt("_SrcBlend",(int)BlendMode.SrcAlpha);
                paint.SetInt("_DstBlend",(int)BlendMode.OneMinusSrcAlpha);
                paint.SetInt("_Cull",(int)CullMode.Off);
                paint.SetInt("_ZTest",(int)CompareFunction.Always);
                paint.SetInt("_ZWrite",0);
                mesh=new Mesh {name="ReCam telemetry",hideFlags=HideFlags.HideAndDontSave};
                mesh.MarkDynamic();
            }
            Build(seconds,altitude,speed,mm);
            float scale=Mathf.Min(Mathf.Min(output.width/820f,output.height/260f),
                Mathf.Max(.72f,Mathf.Min(output.width/1920f,output.height/1080f)));
            var previous=RenderTexture.active;
            GL.PushMatrix();
            try
            {
                RenderTexture.active=output;
                GL.LoadPixelMatrix(0,output.width,output.height,0);
                if(!paint.SetPass(0)) throw new InvalidOperationException("Could not draw replay telemetry.");
                var origin=new Vector3(32*scale,output.height-100*scale,0);
                Graphics.DrawMeshNow(mesh,Matrix4x4.TRS(origin,Quaternion.identity,new Vector3(scale,scale,1)));
            }
            finally { GL.PopMatrix(); RenderTexture.active=previous; }
        }

        public void Dispose()
        {
            if(Application.isPlaying) { Object.Destroy(mesh); Object.Destroy(paint); }
            else { Object.DestroyImmediate(mesh); Object.DestroyImmediate(paint); }
            mesh=null; paint=null;
        }
    }
}
