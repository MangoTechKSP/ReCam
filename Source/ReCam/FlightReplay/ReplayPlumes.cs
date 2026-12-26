using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Object=UnityEngine.Object;

namespace ReCam
{
    // All nozzles share one draw. Vertex coordinates are in ship-local metres.
    // Nested emitting shells give the jet an end-on cross section as well as a side profile.
    internal sealed class ReplayPlumes : IDisposable
    {
        const int Sides=12, Rings=5, Shells=2, Stride=Sides*Rings*Shells;
        static readonly float[] z={0,.14f,.39f,.70f,1};
        static readonly float[] radius={.19f,.25f,.21f,.125f,0};
        static readonly Color32[] tint={
            new Color32(166,201,255,250),new Color32(255,235,199,236),
            new Color32(255,175,99,166),new Color32(250,113,43,80),new Color32(195,65,10,0)
        };
        static readonly Vector2[] circle=Circle();
        static Vector2[] Circle()
        {
            var p=new Vector2[Sides];
            for(int i=0;i<Sides;i++)
            {
                float angle=2*Mathf.PI*i/Sides;
                p[i]=new Vector2(Mathf.Cos(angle),Mathf.Sin(angle));
            }
            return p;
        }

        readonly Mesh mesh;
        readonly Material material;
        readonly MeshRenderer renderer;
        readonly Vector3[] vertices;
        readonly Color32[] colors;
        readonly float[] levels;
        int lit;
        bool dirty;

        internal ReplayPlumes(Transform parent,int count,int layer)
        {
            var shader=Shader.Find("Hidden/Internal-Colored");
            if(shader==null || !shader.isSupported) return;
            material=new Material(shader) {hideFlags=HideFlags.HideAndDontSave, renderQueue=(int)RenderQueue.Transparent};
            material.SetInt("_SrcBlend",(int)BlendMode.SrcAlpha);
            material.SetInt("_DstBlend",(int)BlendMode.One);
            material.SetInt("_Cull",(int)CullMode.Back);
            material.SetInt("_ZTest",(int)CompareFunction.LessEqual);
            material.SetInt("_ZWrite",0);
            levels=new float[count];
            vertices=new Vector3[count*Stride];
            colors=new Color32[vertices.Length];
            var triangles=new int[count*Shells*Sides*(Rings-1)*6];
            int k=0;
            for(int shell=0;shell<count*Shells;shell++)
            for(int ring=0;ring<Rings-1;ring++)
            for(int j=0;j<Sides;j++)
            {
                int first=(shell*Rings+ring)*Sides;
                int a=first+j,b=first+(j+1)%Sides;
                triangles[k++]=a; triangles[k++]=b; triangles[k++]=a+Sides;
                triangles[k++]=a+Sides; triangles[k++]=b; triangles[k++]=b+Sides;
            }
            mesh=new Mesh {name="ReCam exhaust",hideFlags=HideFlags.HideAndDontSave,
                indexFormat=vertices.Length>65535 ? IndexFormat.UInt32 : IndexFormat.UInt16};
            mesh.MarkDynamic();
            mesh.vertices=vertices;
            mesh.SetTriangles(triangles,0,false);
            var go=new GameObject("ReCam exhaust") {hideFlags=HideFlags.HideAndDontSave,layer=layer};
            go.transform.SetParent(parent,false);
            go.AddComponent<MeshFilter>().sharedMesh=mesh;
            renderer=go.AddComponent<MeshRenderer>();
            renderer.enabled=false;
            renderer.shadowCastingMode=ShadowCastingMode.Off;
            renderer.receiveShadows=false;
            renderer.lightProbeUsage=LightProbeUsage.Off;
            renderer.reflectionProbeUsage=ReflectionProbeUsage.Off;
            renderer.sharedMaterial=material;
        }

        internal void Set(int index,Vector3 start,Quaternion rotation,float size,float throttle)
        {
            if(levels==null || levels[index]==throttle) return;
            if(levels[index]>0) lit--;
            levels[index]=throttle;
            dirty=true;
            int at=index*Stride;
            if(throttle<=0)
            {
                Array.Clear(colors,at,Stride);
                return;
            }
            lit++;
            float gain=Mathf.Sqrt(throttle);
            var right=rotation*Vector3.right;
            var up=rotation*Vector3.up;
            var axis=rotation*Vector3.forward;
            for(int shell=0;shell<Shells;shell++)
            {
                bool core=shell==0;
                float width=size*(core ? .53f : 1f)*(.74f+.26f*gain);
                float length=size*(core ? 1.8f : 2.6f)*gain;
                for(int r=0;r<Rings;r++)
                {
                    var center=start+axis*(z[r]*length);
                    var color=tint[r];
                    color.a=(byte)Mathf.RoundToInt(color.a*gain*(core ? .90f : .28f));
                    for(int i=0;i<Sides;i++,at++)
                    {
                        var p=circle[i];
                        vertices[at]=center+(right*p.x+up*p.y)*(width*radius[r]);
                        colors[at]=color;
                    }
                }
            }
        }

        internal void Commit()
        {
            if(!dirty) return;
            dirty=false;
            renderer.enabled=lit>0;
            if(lit==0) return;
            mesh.vertices=vertices;
            mesh.colors32=colors;
            mesh.RecalculateBounds();
        }

        // Some camera stacks overlap their local near/far passes. An additive
        // jet entirely covered by the next pass must contribute only once.
        internal void SelectPass(Camera view,Camera next)
        {
            if(!renderer || lit==0) return;
            bool covered=false;
            if(next && (next.cullingMask & (1<<renderer.gameObject.layer))!=0)
            {
                var box=renderer.bounds;
                var axis=view.transform.forward;
                float distance=Vector3.Dot(box.center-view.transform.position,axis);
                float radius=Vector3.Dot(box.extents,new Vector3(Mathf.Abs(axis.x),Mathf.Abs(axis.y),Mathf.Abs(axis.z)));
                covered=distance-radius>=next.nearClipPlane && distance+radius<=next.farClipPlane;
            }
            renderer.forceRenderingOff=covered;
        }

        // A Waterfall model is an animated effect, never a rigid part of the ship.
        internal static bool IsEffect(Material[] materials)
        {
            if(materials==null) return false;
            foreach(var material in materials)
            {
                if(!material || !material.shader) continue;
                if(IsEffectShader(material.shader.name)) return true;
            }
            return false;
        }
        internal static bool IsEffectShader(string name) =>
            name.StartsWith("Waterfall/",StringComparison.OrdinalIgnoreCase) ||
            name.StartsWith("Particles/",StringComparison.OrdinalIgnoreCase) ||
            name.StartsWith("Legacy Shaders/Particles/",StringComparison.OrdinalIgnoreCase) ||
            name.StartsWith("KSP/Particles/",StringComparison.OrdinalIgnoreCase);

        public void Dispose()
        {
            if(renderer) renderer.enabled=false;
            if(Application.isPlaying) { Object.Destroy(mesh); Object.Destroy(material); }
            else { Object.DestroyImmediate(mesh); Object.DestroyImmediate(material); }
        }
    }

    // Cache only the active vessel's renderer references. Recheck each previous
    // visibility flag at draw time so a pre-hidden renderer is never re-enabled.
    internal sealed class ReplayOcclusion
    {
        readonly List<Renderer> sources=new List<Renderer>();
        readonly List<Renderer> children=new List<Renderer>();
        readonly List<Renderer> changed=new List<Renderer>();
        readonly HashSet<Renderer> seen=new HashSet<Renderer>();

        internal void Clear()
        {
            Restore();
            sources.Clear();
            seen.Clear();
        }

        internal void Add(Transform root)
        {
            root.GetComponentsInChildren<Renderer>(true,children);
            foreach(var renderer in children)
                if(renderer!=null && seen.Add(renderer)) sources.Add(renderer);
            children.Clear();
        }

        internal void Hide()
        {
            foreach(var renderer in sources)
            {
                if(renderer==null || renderer.forceRenderingOff) continue;
                changed.Add(renderer);
                renderer.forceRenderingOff=true;
            }
        }

        internal void Restore()
        {
            foreach(var renderer in changed)
                if(renderer!=null) renderer.forceRenderingOff=false;
            changed.Clear();
        }
    }
}
