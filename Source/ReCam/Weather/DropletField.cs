using UnityEngine;

namespace ReCam
{
    // Coordinates are expressed in image heights so the lenses stay round on wide displays.
    internal sealed class DropletField
    {
        internal const int Capacity=64;
        internal readonly Vector4[] Drops=new Vector4[Capacity];
        readonly Vector2[] drift=new Vector2[Capacity];
        readonly float[] sizes=new float[Capacity], age=new float[Capacity];
        readonly System.Random rng=new System.Random(371);
        float carry;
        internal int Count { get; private set; }
        float Rand()=> (float)rng.NextDouble();

        internal void Reset()
        {
            Count=0; carry=0;
        }

        internal void Step(float dt,float cloud,Vector3 wind,float amount,float drySeconds,float aspect)
        {
            if (dt<=0) return;
            float speed=Mathf.Min(350,wind.magnitude);
            float slip=Mathf.SmoothStep(0,1,Mathf.InverseLerp(6,90,speed));
            float shed=Mathf.Clamp01(speed/145);
            var side=Vector2.ClampMagnitude(new Vector2(wind.x,wind.y)/80,1);
            // Gravity dominates while parked. Large droplets break free first as the slipstream builds.
            for(int i=Count-1;i>=0;i--)
            {
                Vector4 d=Drops[i];
                float size=sizes[i];
                age[i]+=dt;
                var radial=new Vector2(d.x-.5f*aspect,d.y-.5f);
                var drag=side+radial*Mathf.Clamp01(Mathf.Abs(wind.z)*.016f);
                float mass=Mathf.Clamp01(size*55);
                float free=slip*(.12f+.88f*mass);
                Vector2 target=drag*(free*3.6f)+Vector2.down*Mathf.Pow(mass,3)*.074f;
                drift[i]=Vector2.Lerp(drift[i],target,1-Mathf.Exp(-dt*(4+12*slip)));
                d.x+=drift[i].x*dt;
                d.y+=drift[i].y*dt;
                // Approximate the evaporation d^2 law, with extra loss in strong airflow.
                d.w-=dt*(1/Mathf.Max(.5f,drySeconds*(.36f+mass))+shed*shed*(2+mass*3));
                d.z=Mathf.Sqrt(Mathf.Max(0,d.w))*size*Mathf.Min(1,age[i]*11);
                if (d.w<=0 || d.y<-.03f || d.x<-.03f || d.y>1.03f || d.x>aspect+.03f)
                {
                    int end=--Count;
                    Drops[i]=Drops[end]; drift[i]=drift[end]; sizes[i]=sizes[end]; age[i]=age[end];
                    continue;
                }
                Drops[i]=d;
            }
            if (cloud<=.005f) { carry=0; return; }
            carry+=dt*(4+Mathf.Min(24,speed*.36f))*amount*cloud;
            int count=Mathf.FloorToInt(carry);
            carry-=count;
            while(count-->0 && Count<Capacity)
            {
                int i=Count++;
                float f=Rand();
                sizes[i]=.0036f+.014f*f*f;
                float x=Rand(), y=Rand();
                if(Mathf.Abs(x-.5f)<.17f && Mathf.Abs(y-.5f)<.16f) x=x<.5f?x*.6f:1-(1-x)*.6f;
                Drops[i]=new Vector4(x*aspect,y,.001f,1);
                drift[i]=Vector2.zero; age[i]=0;
            }
        }
    }

    internal sealed class DropletMap : System.IDisposable
    {
        readonly Material draw;
        RenderTexture map;
        internal DropletMap(Shader shader) { draw=new Material(shader) { hideFlags=HideFlags.HideAndDontSave }; }

        internal Texture Render(DropletField field,float aspect)
        {
            int w=Mathf.Clamp(Mathf.RoundToInt(720*aspect),256,2560);
            if (!map || !map.IsCreated() || map.width!=w)
            {
                Clear();
                map=new RenderTexture(w,720,0,RenderTextureFormat.ARGB32,RenderTextureReadWrite.Linear)
                    { filterMode=FilterMode.Bilinear,wrapMode=TextureWrapMode.Clamp,hideFlags=HideFlags.HideAndDontSave };
                map.Create();
            }
            var old=RenderTexture.active;
            try
            {
                RenderTexture.active=map;
                GL.Clear(false,true,new Color(.5f,.5f,0,0));
                draw.SetFloat("_Aspect",aspect);
                draw.SetVectorArray("_Drops",field.Drops);
                if(draw.SetPass(0)) Graphics.DrawProceduralNow(MeshTopology.Triangles,field.Count*6);
                return map;
            }
            finally { RenderTexture.active=old; }
        }
        void Clear() { if(map) { map.Release(); GradeLut.Release(map); map=null; } }
        public void Dispose() { Clear(); GradeLut.Release(draw); }
    }
}
