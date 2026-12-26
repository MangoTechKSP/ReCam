using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using Object=UnityEngine.Object;
using Point=ReCam.FlightData.Point;
using Attitude=ReCam.FlightData.Attitude;

namespace ReCam
{
    // The replay is a visual reconstruction only. No part prefab or Vessel
    // is instantiated, moved, rewound or connected to a physics scene.
    internal sealed class FlightTrack : IDisposable
    {
        private readonly FlightData data;
        private readonly List<ModuleEngines> engines=new List<ModuleEngines>();
        private readonly List<List<Geometry>> cache=new List<List<Geometry>>();
        private readonly ReplayOcclusion originals=new ReplayOcclusion();
        private ReplayPlumes flames;
        private BinaryWriter writer;
        private Vessel vessel, hiddenVessel;
        private float refreshOriginal;
        private Transform control,root;
        private int partCount=-1, stage=-1;
        private byte[] powers;
        private double start;
        private Vector3 offset;
        private bool show=true, drawPath, disposed;
        private GameObject ghost;
        private LineRenderer route;
        private Vector3[] points;
        private Material lineMaterial;
        private struct Geometry { internal Mesh Mesh; internal Material[] Materials; }

        public string Folder { get; private set; }
        public string BodyName => data.Body;
        public string VesselName => data.Ship;
        public string Warning { get; private set; }="";
        internal const string MissingMeshesSuffix=" meshes unavailable in the current installation.";
        internal string RequiredBodyMessage => "Replay requires "+BodyName+".";
        public double Duration => data.Duration;
        public int Count => data.Frames.Count;
        public Vector3 Center { get; private set; }
        public Vector3 Up { get; private set; }
        public Vector3 North { get; private set; }
        // +Z = control point up (nose), +Y = -control point forward.
        public Quaternion Rotation { get; private set; }
        public double Altitude { get; private set; }
        public double Speed { get; private set; }
        public float Radius { get; private set; }
        internal Vector3 JetStart,JetAxis;
        internal float JetThrust;

        private FlightTrack(string folder,FlightData data)
        {
            Folder=folder;
            this.data=data;
            if(data.Stages.Count>0) Radius=data.Stages[0].Radius;
            if(data.Recovered) Warning="Recovered complete samples from an interrupted recording.";
        }

        public static FlightTrack Record(string folder)
        {
            var ship=FlightGlobals.ActiveVessel;
            if(ship==null || ship.mainBody==null || !ship.loaded || ship.packed)
                throw new InvalidOperationException("Recording requires a loaded, unpacked vessel.");
            Directory.CreateDirectory(folder);
            var d=new FlightData {Body=ship.mainBody.bodyName, Ship=string.IsNullOrEmpty(ship.vesselName) ? "Vessel" : ship.vesselName};
            var track=new FlightTrack(folder,d) {vessel=ship};
            try
            {
                track.writer=new BinaryWriter(new FileStream(Path.Combine(folder,"flight.bin"),FileMode.CreateNew,
                    FileAccess.Write,FileShare.Read,32768,FileOptions.SequentialScan));
                d.Begin(track.writer);
                track.Sample();
                return track;
            }
            catch { track.Dispose(); throw; }
        }

        public static FlightTrack Load(string folder)
        {
            using(var reader=new BinaryReader(File.OpenRead(Path.Combine(folder,"flight.bin"))))
                return new FlightTrack(folder,FlightData.Read(reader));
        }

        private static Point Pack(Vector3 v) => new Point(v.x,v.y,v.z);
        private static Attitude Pack(Quaternion q) => new Attitude(q.x,q.y,q.z,q.w);
        private static Vector3 Unpack(Point p) => new Vector3((float)p.X,(float)p.Y,(float)p.Z);
        private static Quaternion Unpack(Attitude q) => new Quaternion(q.X,q.Y,q.Z,q.W);

        public void Sample()
        {
            if(writer==null) return;
            if(vessel==null || FlightGlobals.ActiveVessel!=vessel || !vessel.loaded || vessel.packed ||
                vessel.mainBody==null || vessel.mainBody.bodyName!=BodyName ||
                vessel.rootPart==null || vessel.ReferenceTransform==null)
                throw new InvalidOperationException("Recording ended after vessel, physics or celestial body change.");
            double now=Planetarium.GetUniversalTime();
            if(Count==0) start=now;
            else if(now-start<Duration-.001) throw new InvalidOperationException("Game time moved backwards.");
            else if(now-start<=Duration) return;
            var body=vessel.mainBody;
            var reference=vessel.ReferenceTransform;
            var rotation=Quaternion.LookRotation(reference.up,-reference.forward);
            if(vessel.parts.Count!=partCount || control!=reference || root!=vessel.rootPart.transform)
            {
                partCount=vessel.parts.Count;
                control=reference;
                root=vessel.rootPart.transform;
                CaptureLayout(rotation);
            }
            var inverse=QuaternionD.Inverse(body.rotation);
            Vector3d fixedPosition=inverse*((Vector3d)root.position+rotation*offset-body.position);
            for(int i=0;i<engines.Count;i++)
            {
                var motor=engines[i];
                powers[i]=motor==null ? (byte)0 : (byte)Mathf.RoundToInt(255f*
                    Mathf.Clamp01(motor.finalThrust/Mathf.Max(.001f,motor.maxThrust)));
            }
            data.Append(new FlightData.Frame { Time=now-start, Position=new Point(fixedPosition.x,fixedPosition.y,fixedPosition.z),
                Rotation=Pack((Quaternion)inverse*rotation), Altitude=vessel.altitude, Speed=vessel.srf_velocity.magnitude },powers,writer);
        }

        private void CaptureLayout(Quaternion rotation)
        {
            var layout=new FlightData.Layout();
            var geometry=new List<Geometry>();
            engines.Clear();
            var inverse=Quaternion.Inverse(rotation);
            var center=vessel.CoM;
            offset=inverse*(center-root.position);
            layout.Radius=.5f;
            foreach(var part in vessel.parts)
            {
                if(part==null || part.partInfo==null) continue;
                var filters=part.FindModelComponents<MeshFilter>();
                List<MeshFilter> prefab=null;
                for(int i=0;i<filters.Count;i++)
                {
                    var filter=filters[i];
                    if(filter==null || filter.sharedMesh==null) continue;
                    var renderer=filter.GetComponent<MeshRenderer>();
                    if(renderer==null) continue;
                    var materials=renderer.sharedMaterials;
                    if(ReplayPlumes.IsEffect(materials))
                    {
                        // Runtime effects inserted among the model children can shift subsequent
                        // indices. Match the remaining meshes against the actual prefab on disk.
                        if(prefab==null && part.partInfo.partPrefab!=null)
                            prefab=part.partInfo.partPrefab.FindModelComponents<MeshFilter>();
                        continue;
                    }
                    if(!filter.gameObject.activeInHierarchy || !renderer.enabled || renderer.forceRenderingOff) continue;
                    var t=filter.transform;
                    var bounds=renderer.bounds;
                    layout.Radius=Mathf.Max(layout.Radius,(bounds.center-center).magnitude+bounds.extents.magnitude);
                    int id=i;
                    if(prefab!=null && (i>=prefab.Count || prefab[i]==null || prefab[i].sharedMesh!=filter.sharedMesh))
                        for(int k=Math.Min(i-1,prefab.Count-1);k>=0;k--)
                            if(prefab[k]!=null && prefab[k].sharedMesh==filter.sharedMesh) { id=k; break; }
                    layout.Meshes.Add(new FlightData.Mesh {Part=part.partInfo.name, Index=id, Layer=t.gameObject.layer,
                        Position=Pack(inverse*(t.position-center)), Rotation=Pack(inverse*t.rotation), Scale=Pack(t.lossyScale)});
                    geometry.Add(new Geometry {Mesh=filter.sharedMesh,Materials=materials});
                }
                foreach(var motor in part.FindModulesImplementing<ModuleEngines>())
                {
                    if(motor==null || motor.thrustTransforms==null || motor.thrustTransforms.Count==0) continue;
                    int index=engines.Count;
                    engines.Add(motor);
                    int count=motor.thrustTransforms.Count;
                    var weights=motor.thrustTransformMultipliers;
                    float sum=0;
                    if(weights!=null && weights.Count==count)
                        for(int k=0;k<count;k++) sum+=Mathf.Max(0,weights[k]);
                    for(int k=0;k<count;k++)
                    {
                        var nozzle=motor.thrustTransforms[k];
                        float share=sum>0 ? Mathf.Max(0,weights[k])/sum : 1f/count;
                        if(share<=0) continue;
                        float size=Mathf.Clamp(.12f*Mathf.Sqrt(Mathf.Max(0,motor.maxThrust)*share),.05f,20f);
                        if(nozzle!=null) layout.Nozzles.Add(new FlightData.Nozzle {Engine=index,Size=size,
                            Position=Pack(inverse*(nozzle.position-center)),Rotation=Pack(inverse*nozzle.rotation)});
                    }
                }
            }
            if(geometry.Count==0) throw new InvalidOperationException("No visible vessel meshes.");
            layout.Engines=engines.Count;
            Radius=layout.Radius;
            powers=new byte[engines.Count];
            data.AddLayout(layout,writer);
            cache.Add(geometry);
        }

        public void Finish()
        {
            if(writer==null) return;
            var output=writer;
            writer=null;
            vessel=null;
            control=root=null;
            engines.Clear();
            using(output) output.Write((byte)0);
            if(Count<2)
            {
                Warning="Recording requires two or more physics samples.";
                File.Move(Path.Combine(Folder,"flight.bin"),Path.Combine(Folder,"flight.incomplete"));
            }
        }

        public void ExportCsv(string file) => data.ExportCsv(file);
        public void ToggleView(bool showShip,bool path) { show=showShip; drawPath=path; }

        private CelestialBody Body()
        {
            if(disposed) throw new ObjectDisposedException(nameof(FlightTrack));
            var current=FlightGlobals.ActiveVessel;
            if(current==null || current.mainBody==null || current.mainBody.bodyName!=BodyName)
                throw new InvalidOperationException(RequiredBodyMessage);
            return current.mainBody;
        }

        private static Vector3 World(CelestialBody body,Point p) =>
            (Vector3)(body.position+body.rotation*new Vector3d(p.X,p.Y,p.Z));

        public Vector3 PositionAt(double seconds) =>
            World(Body(),data.Evaluate(seconds,out _,out _,out _));

        public void Show(double seconds)
        {
            if(writer!=null || Count<2) throw new InvalidOperationException("Finish recording at least two samples first.");
            try
            {
                var body=Body();
                Point p=data.Evaluate(seconds,out var a,out var b,out double u);
                Center=World(body,p);
                var radial=body.rotation*new Vector3d(p.X,p.Y,p.Z);
                Up=(Vector3)radial.normalized;
                var north=Vector3.ProjectOnPlane((Vector3)body.RotationAxis,Up);
                if(north.sqrMagnitude<1e-8f) north=Vector3.ProjectOnPlane((Quaternion)body.rotation*Vector3.right,Up);
                North=north.normalized;
                Rotation=(Quaternion)body.rotation*Quaternion.Slerp(Unpack(a.Rotation),Unpack(b.Rotation),(float)u);
                Speed=a.Speed+(b.Speed-a.Speed)*u;
                Altitude=a.Altitude+(b.Altitude-a.Altitude)*u;
                Radius=data.Stages[a.Stage].Radius;
                JetThrust=0;
                if(show)
                {
                    if(stage!=a.Stage || ghost==null) BuildGhost(a.Stage);
                    ghost.transform.SetPositionAndRotation(Center,Rotation);
                    DrawPlumes(a,b,(float)u);
                }
                if(drawPath) DrawRoute(body);
            }
            catch { Hide(); throw; }
        }

        // KSP effects may live outside the part's model subtree. Cache the part
        // hierarchies and explicitly owned particle systems, never the whole scene.
        internal void BeginRender()
        {
            var active=FlightGlobals.ActiveVessel;
            if(active==null) throw new InvalidOperationException(RequiredBodyMessage);
            if(hiddenVessel!=active || Time.unscaledTime>=refreshOriginal)
            {
                originals.Clear();
                foreach(var part in active.parts)
                {
                    if(part==null) continue;
                    originals.Add(part.transform);
                    if(part.fxGroups==null) continue;
                    foreach(var group in part.fxGroups)
                    {
                        if(group==null || group.fxEmittersNewSystem==null) continue;
                        foreach(var emitter in group.fxEmittersNewSystem)
                            if(emitter!=null && !emitter.transform.IsChildOf(part.transform)) originals.Add(emitter.transform);
                    }
                }
                hiddenVessel=active;
                refreshOriginal=Time.unscaledTime+.5f;
            }
            originals.Hide();
        }

        internal void Present(Camera localCamera,Camera nextLocal)
        {
            bool local=localCamera!=null;
            if(ghost!=null && ghost.activeSelf!=(local && show)) ghost.SetActive(local && show);
            if(local && show) flames?.SelectPass(localCamera,nextLocal);
            if(route!=null) route.enabled=local && drawPath;
        }

        internal void EndRender()
        {
            try { Present(null,null); }
            finally { originals.Restore(); }
        }

        private static GameObject Visual(string name,Transform parent,int layer)
        {
            var go=new GameObject(name) {hideFlags=HideFlags.HideAndDontSave,layer=layer};
            if(parent!=null) go.transform.SetParent(parent,false);
            return go;
        }

        private static Geometry Resolve(FlightData.Mesh m,Dictionary<string,List<MeshFilter>> prefabs)
        {
            if(!prefabs.TryGetValue(m.Part,out var filters))
            {
                var info=PartLoader.getPartInfoByName(m.Part);
                if(info!=null && info.partPrefab!=null) filters=info.partPrefab.FindModelComponents<MeshFilter>();
                prefabs.Add(m.Part,filters);
            }
            if(filters==null || m.Index>=filters.Count || filters[m.Index]==null) return default(Geometry);
            var filter=filters[m.Index];
            var renderer=filter.GetComponent<MeshRenderer>();
            if(renderer==null) return default(Geometry);
            return new Geometry {Mesh=filter.sharedMesh,Materials=renderer.sharedMaterials};
        }

        private void BuildGhost(int index)
        {
            if(ghost!=null) { ghost.SetActive(false); Object.Destroy(ghost); }
            stage=-1;
            flames?.Dispose();
            flames=null;
            ghost=Visual("ReCam visual replay",null,0);
            ghost.SetActive(false);
            var layout=data.Stages[index];
            var prefabs=new Dictionary<string,List<MeshFilter>>();
            int missing=0,layer=-1;
            for(int i=0;i<layout.Meshes.Count;i++)
            {
                var m=layout.Meshes[i];
                Geometry g=index<cache.Count ? cache[index][i] : default(Geometry);
                if(g.Mesh==null || g.Materials==null || (g.Materials.Length>0 && g.Materials[0]==null))
                    g=Resolve(m,prefabs);
                if(g.Mesh==null) { missing++; continue; }
                if(ReplayPlumes.IsEffect(g.Materials)) continue;
                if(layer<0) layer=m.Layer;
                var obj=Visual(m.Part,ghost.transform,m.Layer);
                obj.transform.localPosition=Unpack(m.Position);
                obj.transform.localRotation=Unpack(m.Rotation);
                obj.transform.localScale=Unpack(m.Scale);
                obj.AddComponent<MeshFilter>().sharedMesh=g.Mesh;
                obj.AddComponent<MeshRenderer>().sharedMaterials=g.Materials;
            }
            if(layer<0) throw new InvalidOperationException("No compatible part meshes for this replay.");
            if(missing>0) Warning=missing+MissingMeshesSuffix;
            if(layout.Nozzles.Count>0) flames=new ReplayPlumes(ghost.transform,layout.Nozzles.Count,layer);
            stage=index;
        }

        private void DrawPlumes(FlightData.Frame a,FlightData.Frame b,float t)
        {
            var nozzles=data.Stages[stage].Nozzles;
            Vector3 axis=Vector3.zero,point=Vector3.zero;
            for(int i=0;i<nozzles.Count;i++)
            {
                var nozzle=nozzles[i];
                float thrust=data.Throttles[a.ThrottleIndex+nozzle.Engine];
                if(t>0) thrust=Mathf.Lerp(thrust,data.Throttles[b.ThrottleIndex+nozzle.Engine],t);
                thrust/=255f;
                if(thrust>0)
                {
                    // Invert the recorded nozzle size estimate. Sum in local space for precision.
                    float kn=thrust*nozzle.Size*nozzle.Size/.0144f;
                    axis+=Unpack(nozzle.Rotation)*Vector3.forward*kn;
                    point+=Unpack(nozzle.Position)*kn;
                    JetThrust+=kn;
                }
                flames?.Set(i,Unpack(nozzle.Position),Unpack(nozzle.Rotation),nozzle.Size,thrust);
            }
            flames?.Commit();
            if(JetThrust>0)
            {
                JetStart=Center+Rotation*(point/JetThrust);
                JetAxis=Rotation*axis;
            }
        }

        private bool LineReady()
        {
            if(lineMaterial!=null) return true;
            var shader=Shader.Find("Sprites/Default");
            if(shader==null) { Warning="Line shader unavailable."; return false; }
            lineMaterial=new Material(shader) {hideFlags=HideFlags.HideAndDontSave};
            return true;
        }

        private LineRenderer Line(string name,Transform parent)
        {
            var line=Visual(name,parent,0).AddComponent<LineRenderer>();
            line.sharedMaterial=lineMaterial;
            line.useWorldSpace=false;
            line.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
            line.receiveShadows=false;
            return line;
        }

        private void DrawRoute(CelestialBody body)
        {
            if(route==null)
            {
                if(!LineReady()) return;
                route=Line("ReCam track",null);
                route.useWorldSpace=true;
                route.startColor=route.endColor=new Color(.1f,.8f,1,.78f);
                points=new Vector3[Math.Min(Count,512)];
                route.positionCount=points.Length;
            }
            route.enabled=false;
            route.startWidth=route.endWidth=Mathf.Clamp(Radius*.015f,.05f,5);
            // Take one KSP origin snapshot for the whole polyline.
            Vector3d origin=body.position;
            QuaternionD rotation=body.rotation;
            for(int i=0;i<points.Length;i++)
            {
                int frame=(int)((long)i*(Count-1)/(points.Length-1));
                var p=data.Frames[frame].Position;
                points[i]=(Vector3)(origin+rotation*new Vector3d(p.X,p.Y,p.Z));
            }
            route.SetPositions(points);
        }

        public void Hide()
        {
            EndRender();
            originals.Clear();
            hiddenVessel=null;
        }

        public void Dispose()
        {
            if(disposed) return;
            disposed=true;
            try { Finish(); }
            finally
            {
                Hide();
                if(ghost!=null) Object.Destroy(ghost);
                if(route!=null) Object.Destroy(route.gameObject);
                if(lineMaterial!=null) Object.Destroy(lineMaterial);
                cache.Clear();
                flames?.Dispose();
                flames=null;
            }
        }
    }
}
