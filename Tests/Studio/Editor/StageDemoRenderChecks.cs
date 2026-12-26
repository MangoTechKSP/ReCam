using System;
using System.IO;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace ReCam.EditorTools
{
    // A deterministic, self-contained flight strip, independent of any KSP assets.
    // Both review stills sample the same world state. Only the replay camera moves.
    public static class StageDemoRenderChecks
    {
        const int W = 960, H = 540, Layer = 29;
        static readonly Vector3 X = Vector3.right, Y = Vector3.up, Z = Vector3.forward;
        static Color C(int hex) => new Color(((hex >> 16) & 255) / 255f, ((hex >> 8) & 255) / 255f, (hex & 255) / 255f);
        static Vector3 Radial(float degrees) => Quaternion.AngleAxis(degrees, Y) * Z;
        static Color Shade(Color c, float n) => new Color(c.r*n, c.g*n, c.b*n, 1);

        static void GateCaption(Texture2D sheet,int x,int y,int index,float gate,float focal)
        {
            const string letters="0123456789./SENORMLFV";
            string[] glyphs={"7CAA92AA7C","0042FE4000","C4A292928C","448292926C","302824FE20",
                "4E8A8A8A72","7C92929264","02E2120A06","6C9292926C","4C9292927C","00C0C00000",
                "8040201008","4C92929264","FE92929282","FE081020FE","7C8282827C","FE1232528C",
                "FE040804FE","FE80808080","FE12121202","1E6080601E"};
            var fov=2*Mathf.Atan(gate/(2*focal))*Mathf.Rad2Deg;
            string label=string.Format(CultureInfo.InvariantCulture,
                "0{0}   SENSOR  {1,4:0.0} MM     /     LENS  {2:0} MM     /     FOV  {3:0.0}",index+1,gate,focal,fov);
            for(int i=0;i<label.Length;i++)
            {
                int slot=letters.IndexOf(label[i]);
                if(slot<0) continue;
                var tint=C(i<2 ? 0xffab6b : i<20 ? 0xf6f8ff : 0xb9cce6);
                for(int column=0;column<5;column++)
                {
                    int bits=Convert.ToInt32(glyphs[slot].Substring(2*column,2),16);
                    for(int row=0;row<7;row++) if((bits&(2<<row))!=0)
                        for(int k=0;k<4;k++) sheet.SetPixel(x+14+i*15+column*2+k%2,y+30-row*2+k/2,tint);
                }
            }
        }

        sealed class Shapes
        {
            readonly List<Vector3> positions = new List<Vector3>();
            readonly List<Color> colors = new List<Color>();
            readonly Vector3 light = new Vector3(.88f,.48f,-.26f).normalized;
            internal void V(Vector3 p, Color c) { positions.Add(p); colors.Add(c); }
            internal void Tri(Vector3 a, Vector3 b, Vector3 c, Color tint)
            { V(a,tint); V(b,tint); V(c,tint); }
            internal void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color tint)
            { Tri(a,b,c,tint); Tri(c,d,a,tint); }
            Color Lit(Color c, Vector3 normal)
            {
                float t = Vector3.Dot(normal, light);
                Color shadow = new Color(.46f*c.r,.54f*c.g,.7f*c.b);
                Color sun = new Color(1.16f*c.r,1.05f*c.g,.94f*c.b);
                return Color.Lerp(shadow, sun, Mathf.Clamp01(t*.85f+.26f));
            }
            internal void Tube(Vector3 a, Vector3 b, float lower, float upper, int tint, int sides=16, bool luminous=false)
            {
                Vector3 axis = (b-a).normalized;
                Vector3 u = Vector3.Cross(axis, Mathf.Abs(axis.y)>.85f ? Z : Y).normalized;
                Vector3 v = Vector3.Cross(axis, u);
                Color coat = C(tint);
                for (int i=0; i<sides; ++i)
                {
                    float t0 = 6.2831853f*i/sides, t1 = 6.2831853f*(i+1)/sides;
                    Vector3 p = u*Mathf.Cos(t0) + v*Mathf.Sin(t0), q = u*Mathf.Cos(t1) + v*Mathf.Sin(t1);
                    Vector3 norm = ((p+q).normalized + axis * ((lower-upper)/(b-a).magnitude)).normalized;
                    Quad(a+p*lower,a+q*lower,b+q*upper,b+p*upper,luminous ? coat : Lit(coat,norm));
                    if (lower>0) Tri(a,a+p*lower,a+q*lower,luminous ? coat : Lit(coat,-axis));
                    if (upper>0) Tri(b,b+p*upper,b+q*upper,luminous ? coat : Lit(coat,axis));
                }
            }
            internal void Box(Vector3 p,float width,float height,float depth,int tint)
            {
                Color c=C(tint);
                void Face(Vector3 center,Vector3 a,Vector3 b,Vector3 normal) =>
                    Quad(center-a-b,center+a-b,center+a+b,center-a+b,Lit(c,normal));
                var x=X*(width*.5f); var y=Y*(height*.5f); var z=Z*(depth*.5f);
                Face(p+x,y,z,X); Face(p-x,y,z,-X);
                Face(p+y,x,z,Y); Face(p-y,x,z,-Y);
                Face(p+z,y,x,Z); Face(p-z,y,x,-Z);
            }
            internal void Glow(Vector3 p, float size, Color tint, Vector3 normal, float squash=1)
            {
                Vector3 x=Vector3.Cross(Y,normal).normalized*size;
                Vector3 y=Vector3.Cross(normal.normalized,x)*squash;
                Color edge=tint; edge.a=0;
                for(int i=0; i<48; i++)
                {
                    float a=6.2831853f*i/48, b=6.2831853f*(i+1)/48;
                    V(p,tint);
                    V(p+x*Mathf.Sin(a)+y*Mathf.Cos(a),edge);
                    V(p+x*Mathf.Sin(b)+y*Mathf.Cos(b),edge);
                }
            }
            internal Transform Build(string name,Transform parent,Material material,List<Object> owned)
            {
                var node=new GameObject(name){layer=Layer,hideFlags=HideFlags.HideAndDontSave};
                node.transform.SetParent(parent,false);
                var mesh = new Mesh { name=name, hideFlags=HideFlags.HideAndDontSave, indexFormat=IndexFormat.UInt32 };
                owned.Add(mesh);
                mesh.SetVertices(positions);
                mesh.SetColors(colors);
                int[] indices = new int[positions.Count];
                for(int i=0;i<indices.Length;i++) indices[i]=i;
                mesh.SetTriangles(indices,0);
                mesh.RecalculateBounds();
                node.AddComponent<MeshFilter>().sharedMesh=mesh;
                node.AddComponent<MeshRenderer>().sharedMaterial=material;
                return node.transform;
            }
        }

        static void Horizon(Shapes world, Shapes lights, System.Random rng)
        {
            float R() => (float)rng.NextDouble();
            Color Sky(float elevation)
            {
                if(elevation<-.08f) return C(0xff8475);
                if(elevation<.04f) return Color.Lerp(C(0xff8475),C(0xffc47d),(elevation+.08f)/.12f);
                if(elevation<.145f) return Color.Lerp(C(0xffc47d),C(0xee7970),(elevation-.04f)/.105f);
                if(elevation<.32f) return Color.Lerp(C(0xee7970),C(0x62578b),(elevation-.145f)/.175f);
                return Color.Lerp(C(0x62578b),C(0x16254c),(elevation-.32f)/.26f);
            }
            float[] levels={-1,-.08f,.04f,.145f,.32f,.58f,2};
            for (int i=-90;i<90;i+=2)
            for (int j=1;j<levels.Length;j++)
            {
                float low=levels[j-1], high=levels[j];
                Vector3 p=Radial(i)*1800, q=Radial(i+2)*1800;
                void Add(Vector3 v,float t) => world.V(v+Y*(1800*t),Sky(t));
                Add(p,low); Add(q,low); Add(q,high);
                Add(q,high); Add(p,high); Add(p,low);
            }
            Vector3 sun=Radial(7);
            Vector3 disk=sun*1250+Y*142;
            world.Tube(disk,disk+sun,42,42,0xfff6c4,72,true);
            lights.Glow(disk-sun*3,265,new Color(.97f,.42f,.10f,.5f),sun);
            lights.Glow(disk-sun*4,102,new Color(1,.73f,.40f,.67f),sun);
            // High streaks of cloud with a warm edge.
            for(int i=0;i<65;i++)
            {
                var center=Radial(-60+R()*138)*1000+Y*(110+R()*335);
                float w=18+R()*82;
                var side=Vector3.Cross(Y,center).normalized*w;
                var c=Color.Lerp(Sky(center.y/1000),C(0xffecb0),.18f);
                world.Tri(center-side, center+Y*(R()*5), center+side, c);
            }
            int[] rocks={0xc06b74,0x8d5371,0x543d61,0x323454};
            for(int layer=0;layer<4;layer++)
            {
                float distance=850-layer*185;
                Vector3 prev=Vector3.zero,prevFoot=Vector3.zero;
                for(int k=-150;k<=150;k++)
                {
                    float angle=k*.6f;
                    float h=distance*(.077f-.017f*layer+.023f*Mathf.Sin(k*.12f+layer*2.7f)+.013f*Mathf.Sin(k*.335f+layer*4.7f)+R()*.008f);
                    var ridge=Radial(angle)*distance+Y*Mathf.Max(.8f,h);
                    var foot=Radial(angle+.7f)*(distance-24)-2*Y;
                    if(k>-150)
                    {
                        Color c=C(rocks[layer]);
                        world.Tri(prev,ridge,foot,Shade(c,.9f+R()*.17f));
                        world.Tri(prev,foot,prevFoot,Shade(c,.78f+R()*.16f));
                    }
                    prev=ridge; prevFoot=foot;
                }
            }
            world.Quad(new Vector3(-580,-.8f,-200),new Vector3(580,-.8f,-200),new Vector3(580,-.8f,1050),new Vector3(-580,-.8f,1050), C(0x4f5872));
            for(int i=0;i<1700;i++)
            {
                float z=28+R()*300;
                float x=(R()-.5f)*(z*2+115);
                float glint=Mathf.Abs(x-.125f*z)/(z+45);
                Color wave=glint<.05f && R()>.24f ? C(0xffb370) : Color.Lerp(C(0x353b59),C(0x9890a2),R());
                var a = new Vector3(x,-.77f,z);
                world.Tri(a,a+X*(1+R()*6),a+Z*(.24f+R()*1.4f),wave);
            }
        }

        static void LaunchSite(Shapes world, Shapes lights, System.Random rng)
        {
            float R() => (float)rng.NextDouble();
            world.Box(-Y*.45f,115,.9f,72,0x44475b);
            world.Box(new Vector3(0,.03f,0),45,.08f,53,0x5d5c6a);
            world.Tube(Vector3.zero,Y*.36f,9,9,0x2e3141,20);
            world.Tube(Y*.35f,Y*.4f,8.4f,8.4f,0xffad53,20,true);
            world.Tube(Y*.4f,Y*.44f,8.1f,8.1f,0x252d43,20);
            for(int i=-13;i<=13;i++)
                world.Box(new Vector3(i*2.1f,.115f,-17),1.2f,.06f,.16f,0xffab6b);
            for(int i=0;i<12;i++)
            {
                Vector3 site = new Vector3(17+5*(i%4),0,10+5*(i/4));
                float h=5+R()*3;
                world.Tube(site,site+Y*h,1.9f,1.9f,0xd3cad0,12);
                world.Tube(site+Y*h,site+Y*(h+.75f),1.9f,.5f,0xe5906e,12);
                world.Tube(site+Y*3,site+Y*3.45f,1.92f,1.92f,0xe88752,12);
            }
            for(int i=0;i<18;i++)
            {
                var site=new Vector3(i*5-46,0,28+R()*6);
                float h=1.6f+R()*2.8f;
                world.Box(site+Y*(h*.5f),4.5f,h,7,0x717683);
                world.Box(site+Y*h,4.7f,.24f,7.2f,0xe8a171);
                for(int k=-1;k<=1;k++) world.Box(site+Y*1.25f+X*k-Z*3.54f,.77f,.46f,.1f,0xffb55e);
            }
            Vector3 tower=new Vector3(-9,0,3.5f);
            for(int i=0;i<7;i++)
            {
                int paint=i%2==0?0xf14e26:0xe6dcce;
                var deck=tower+Y*(3.2f*i);
                world.Box(deck,3.9f,.28f,3.9f,0x474958);
                world.Box(deck+Y*.23f,3.94f,.12f,3.94f,paint);
                for(int j=0;j<4;j++)
                {
                    Vector3 corner=Radial(45+j*90)*2.2f, edge=Radial(135+j*90)*2.2f;
                    world.Tube(deck+corner,deck+corner+Y*3.4f,.15f,.15f,paint,6);
                    world.Tube(deck+corner,deck+edge+Y*3.2f,.085f,.085f,0x6b5665,5);
                    world.Tube(deck+edge,deck+corner+Y*3.2f,.085f,.085f,0x6b5665,5);
                }
            }
            world.Box(tower+Y*22.55f,4.3f,.6f,4.3f,0xe6d8cf);
            world.Tube(tower+22.5f*Y,tower+28*Y,.16f,.046f,0x293344,8);
            world.Tube(tower+28*Y,tower+28.28f*Y,.13f,.13f,0xff9e65,8,true);
            lights.Glow(tower+Y*28.16f-Z*.18f,1.2f,new Color(1,.13f,.02f,.85f),Z);
            world.Box(tower+new Vector3(2.8f,15.8f,0),6,.9f,1.15f,0xe2d8c4);
            world.Box(tower+new Vector3(2.8f,15.55f,0),6.1f,.24f,1.25f,0xc14126);
            for(int i=0;i<48;i++)
            {
                float angle=i*7.5f;
                var p=Radial(angle)*(5+R()*7);
                float r=1+R()*2;
                world.Tube(p,p+Y*(r*.89f),r,r*.87f,0xd0a394,8);
                world.Tube(p+Y*r*.89f,p+Y*r*1.45f,r*.87f,.32f*r,0xf1c4a2,8);
            }
        }

        static void Rocket(Shapes body, Shapes jets, Shapes glow, System.Random rng)
        {
            const int porcelain=0xfdf3dc, coal=0x26304a, amber=0xff6e29;
            void Skin(float a, float b,float ra,float rb, int paint) =>
                body.Tube(Y*a,Y*b,ra,rb,paint,24);
            Skin(-6.8f,-6,.94f,.67f,coal);
            Skin(-6.2f,-5.7f,.93f,1.11f,0x8e8883);
            Skin(-5.7f,-5,1.1f,1.12f,coal);
            Skin(-5,2.9f,1.12f,1.12f,porcelain);
            Skin(-4.7f,-4.28f,1.14f,1.14f,amber);
            Skin(-3.84f,-3.72f,1.135f,1.135f,amber);
            Skin(.32f,.44f,1.14f,1.14f,coal);
            Skin(1.85f,2.9f,1.14f,1.14f,amber);
            Skin(2.9f,3.4f,1.13f,1.08f,coal);
            Skin(3.4f,5.1f,1.08f,.87f,porcelain);
            Skin(5.1f,6.15f,.87f,.55f,porcelain);
            Skin(6.15f,7.2f,.55f,0,amber);
            for(int i=0;i<4;i++)
            {
                Vector3 d=Radial(i*90+180);
                var side=Vector3.Cross(Y,d);
                body.Tube(d*.94f+Y*4.14f,d*1.115f+Y*4.14f,.47f,.47f,coal,14);
                body.Tube(d*1.115f+Y*4.14f,d*1.13f+Y*4.14f,.345f,.345f,0x64cced,14,true);
                body.Tube(d*1.13f+Y*4.14f,d*1.141f+Y*4.14f,.276f,.276f,0x1c3253,14);
                body.Tube(d*1.12f-Y*3.2f,d*1.12f-Y*.35f,.11f,.11f,coal,8);
                var axis=Radial(i*90+45);
                var wing=Vector3.Cross(Y,axis)*.09f;
                Vector3 a=axis-Y*2, b=axis*2.75f-Y*5.1f,c=axis*2.75f-Y*6.2f,f=axis-Y*5.6f;
                body.Quad(a+wing,b+wing,c+wing,f+wing,C(0xe64927));
                body.Quad(a-wing,b-wing,c-wing,f-wing,C(0xff7231));
                body.Quad(a+wing,a-wing,b-wing,b+wing,C(0xffc482));
                body.Quad(c+wing,c-wing,b-wing,b+wing,C(0x27243b));
            }
            for(int i=-1;i<=1;i+=2)
            {
                var d=i*X*1.54f;
                void Booster(float a,float b,float r,float s,int paint) => body.Tube(d+a*Y,d+b*Y,r,s,paint,12);
                Booster(-6.15f,-5.55f,.48f,.32f,coal);
                Booster(-5.55f,-4.98f,.52f,.52f,coal);
                Booster(-4.98f,-.45f,.52f,.52f,porcelain);
                Booster(-4.48f,-3.99f,.54f,.54f,amber);
                Booster(-.45f,.52f,.52f,0,amber);
            }
            for(int i=-1;i<=1;i++)
            {
                float size=i==0?1:.54f;
                Vector3 d=i*X*1.54f + Y*(i==0?0:.6f);
                Vector3 uv=d-Z*.1f;
                jets.Tube(uv-Y*size*6.3f,uv,.035f,.78f*size,0xff762d,14,true);
                jets.Tube(uv-Y*size*4.3f,uv,.035f,.8f*size,0xffd28a,14,true);
                jets.Tube(uv-Y*size*2.5f,uv,.02f,.82f*size,0xffffea,14,true);
                glow.Glow(uv-Z*.77f-Y*.7f,3.8f*size,new Color(1,.34f,.095f,.8f),Z,1.3f);
                glow.Glow(uv-Z*.84f-Y*.3f,1.8f*size,new Color(1,.79f,.32f,.94f),Z,2);
            }
            for(int i=0;i<125;i++)
            {
                float t=(float)rng.NextDouble(), angle=(float)rng.NextDouble()*360;
                var p=Radial(angle)*(t*1.6f+.72f)-Y*(1+t*7);
                jets.Tri(p,p+X*.047f,p+Y*(.16f+t*.28f),C(0xffbc62));
            }
        }

        public static void Run(string root)
        {
            string folder=Path.Combine(root,"StageDemo");
            Directory.CreateDirectory(folder);
            var rng=new System.Random(323);
            var objects=new List<Object>();
            var scene=new GameObject("ReCam synthetic range") { hideFlags=HideFlags.HideAndDontSave };
            var previous=RenderTexture.active;
            try
            {
                T Keep<T>(T item) where T:Object { objects.Add(item); return item; }
                Material Paint(bool additive)
                {
                    var m=Keep(new Material(Shader.Find("Hidden/Internal-Colored")) {hideFlags=HideFlags.HideAndDontSave});
                    m.SetInt("_ZTest",(int)CompareFunction.LessEqual);
                    m.SetInt("_ZWrite",additive?0:1);
                    m.SetInt("_Cull",(int)CullMode.Off);
                    m.SetInt("_SrcBlend",(int)(additive ? BlendMode.SrcAlpha : BlendMode.One));
                    m.SetInt("_DstBlend",(int)(additive ? BlendMode.One : BlendMode.Zero));
                    m.renderQueue=additive?3100:2000;
                    return m;
                }
                Camera CameraNode()
                {
                    var go=new GameObject("Optical rig"){hideFlags=HideFlags.HideAndDontSave};
                    go.transform.SetParent(scene.transform,false);
                    var cam=go.AddComponent<Camera>();
                    cam.enabled=false;
                    return cam;
                }
                var source=CameraNode(); var copy=CameraNode();
                source.transform.SetPositionAndRotation(new Vector3(12,8,-2),Quaternion.Euler(15,18,0));
                source.nearClipPlane=.3f; source.farClipPlane=5000; source.fieldOfView=52;
                source.clearFlags=CameraClearFlags.SolidColor;
                source.backgroundColor=C(0x232947);
                source.cullingMask=1<<Layer;
                source.useOcclusionCulling=false;
                Matrix4x4 original=source.worldToCameraMatrix;
                Material paint=Paint(false), glowPaint=Paint(true);
                var world=new Shapes(); var lights=new Shapes();
                var body=new Shapes(); var jets=new Shapes(); var glow=new Shapes();
                Horizon(world,lights,rng);
                LaunchSite(world,lights,rng);
                Rocket(body,jets,glow,rng);
                world.Build("Coast",scene.transform,paint,objects);
                lights.Build("Afterglow",scene.transform,glowPaint,objects);
                Transform craft=body.Build("Flight article",scene.transform,paint,objects);
                Transform engines=jets.Build("Engines",craft,paint,objects);
                glow.Build("Nozzle light",engines,glowPaint,objects);
                var ssaa=Keep(new RenderTexture(W*2,H*2,24,RenderTextureFormat.ARGB32){filterMode=FilterMode.Bilinear});
                var screen=Keep(new RenderTexture(W,H,0,RenderTextureFormat.ARGB32));
                var frame=Keep(new Texture2D(W,H,TextureFormat.RGB24,false));
                var pair=Keep(new Texture2D(W*2,H,TextureFormat.RGBA32,false));

                var edit=new EditTrack(1.5){Follow=true};
                edit.Put(0,new Framing {Yaw=159, Pitch=-7,Range=39,Mm=25});
                edit.Put(.75,new Framing {Yaw=171,Pitch=-2,Range=42,Mm=32});
                edit.Put(.79,new Framing {Yaw=212,Pitch=16,Range=64,Mm=46,Cut=true});
                edit.Put(1.5,new Framing {Yaw=233,Pitch=10,Range=69,Mm=52});
                var plan=new FramePlan(0,1.5,120);
                var index=new StringBuilder("120\n");
                void Render(Framing key,float gate=36f)
                {
                    StudioCamera.Pose(key,craft.position,craft.rotation,Y,Z,Vector3.zero,8,out var eye,out var look);
                    StudioCamera.Configure(copy,source,ssaa,eye,look,key.Mm,false,gate);
                    if(Mathf.Abs(copy.fieldOfView-CameraSettings.VerticalFov(key.Mm,W/(float)H,gate))>.01f ||
                        (copy.transform.position-eye).sqrMagnitude>.00001f)
                        throw new Exception("Replay projection or position mismatch");
                    copy.Render();
                    Graphics.Blit(ssaa,screen);
                    RenderTexture.active=screen;
                    frame.ReadPixels(new Rect(0,0,W,H),0,0,false);
                }

                for(int i=0;i<plan.Count;i++)
                {
                    double seconds=plan.At(i);
                    float t=(float)seconds;
                    craft.SetPositionAndRotation(new Vector3(1.7f*t*t,14.5f+8*t+2*t*t,0),
                        Quaternion.Euler(1,8*t,-2-6*t));
                    engines.localPosition=-Y*6.68f;
                    engines.localScale=new Vector3(1,.88f+.13f*Mathf.Sin(73*t)+.075f*Mathf.Sin(91*t),1);
                    Render(edit.Sample(seconds));
                    File.WriteAllBytes(Path.Combine(folder,i.ToString("D7",CultureInfo.InvariantCulture)+".png"),frame.EncodeToPNG());
                    index.Append(i.ToString(CultureInfo.InvariantCulture)).Append('\t')
                        .Append(seconds.ToString("R",CultureInfo.InvariantCulture)).Append('\n');

                    if(i==90)
                    {
                        Vector3 eyeA=copy.transform.position, center=craft.position;
                        var a=frame.GetPixels32();
                        pair.SetPixels32(0,0,W,H,a);
                        Render(edit.Sample(.79));
                        var b=frame.GetPixels32();
                        pair.SetPixels32(W,0,W,H,b);
                        int changed=0, bright=0, dark=0;
                        for(int p=0;p<a.Length;p++)
                        {
                            if(Math.Abs(a[p].r-b[p].r)+Math.Abs(a[p].g-b[p].g)+Math.Abs(a[p].b-b[p].b)>60) changed++;
                            if(a[p].r>200) bright++;
                            if(a[p].r<100) dark++;
                        }
                        File.WriteAllBytes(Path.Combine(root,"StudioViews.png"),pair.EncodeToPNG());
                        if(changed<a.Length/4 || bright<a.Length/20 || dark<a.Length/20 ||
                            craft.position!=center || Vector3.Distance(eyeA,copy.transform.position)<20)
                            throw new Exception("Replay views lack separation or contrast "+changed+"/"+bright+"/"+dark);

                        // Render the same geometry four times. No cropping or resampling of a previous image.
                        const int gap=14,caption=48;
                        var sheet=Keep(new Texture2D(W*2+gap*3,(H+caption)*2+gap*3,TextureFormat.RGBA32,false));
                        var bg=new Color32[sheet.width*sheet.height];
                        for(int q=0;q<bg.Length;q++) bg[q]=new Color32(12,20,33,255);
                        sheet.SetPixels32(bg);
                        var locked=edit.Sample(seconds);
                        locked.Mm=16;
                        float previousSpan=0;
                        for(int n=0;n<4;n++)
                        {
                            float gate=SensorFormat.Get(n).Width;
                            Render(locked,gate);
                            float span=Mathf.Abs(copy.WorldToViewportPoint(center+Y).y-copy.WorldToViewportPoint(center).y);
                            if(span<=previousSpan || copy.transform.position!=eyeA || craft.position!=center)
                                throw new Exception("Sensor framing changed the pose or did not change projected size");
                            previousSpan=span;
                            int x=gap+(n%2)*(W+gap),y=gap+(1-n/2)*(H+gap+caption);
                            sheet.SetPixels32(x,y+caption,W,H,frame.GetPixels32());
                            GateCaption(sheet,x,y,n,gate,locked.Mm);
                        }
                        File.WriteAllBytes(Path.Combine(root,"SensorGates.png"),sheet.EncodeToPNG());
                        Debug.Log("[ReCamTest] Sensor gates at fixed 16 mm lens, four native projections passed");
                    }
                }
                File.WriteAllText(Path.Combine(folder,"frames.tsv"),index.ToString(),new UTF8Encoding(false));
                if(plan.Count!=180 || source.worldToCameraMatrix!=original || Mathf.Abs(source.fieldOfView-52)>.001f || source.targetTexture!=null)
                    throw new Exception("Replay source camera or frame count changed");
                Debug.Log("[ReCamTest] Studio shots share one trajectory, two views, original camera intact, 180 PNG at 120 fps");
            }
            finally
            {
                RenderTexture.active=previous;
                Object.DestroyImmediate(scene);
                foreach(var item in objects) if(item) Object.DestroyImmediate(item);
            }
        }
    }
}
