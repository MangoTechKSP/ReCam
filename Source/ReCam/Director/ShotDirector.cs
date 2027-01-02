using System;
using System.Reflection;
using UnityEngine;

namespace ReCam
{
    public sealed partial class ShotDirector : IDisposable
    {
        // Only touch rendered transforms between LateUpdate and the end of
        // the world-camera stack. Never disable or reparent FlightCamera.
        private struct Pose
        {
            private Transform transform, parent;
            private Vector3 initialPosition, writtenPosition;
            private Quaternion initialRotation, writtenRotation;

            internal void Apply(Transform target, Vector3 position, Quaternion rotation)
            {
                transform = target;
                parent = target.parent;
                initialPosition = target.localPosition;
                initialRotation = target.localRotation;
                target.SetPositionAndRotation(position, rotation);
                writtenPosition = target.localPosition;
                writtenRotation = target.localRotation;
            }

            internal void Restore()
            {
                if (transform != null && transform.parent == parent)
                {
                    if (transform.localPosition == writtenPosition) transform.localPosition = initialPosition;
                    if (transform.localRotation == writtenRotation) transform.localRotation = initialRotation;
                }
                transform = parent = null;
            }
        }

        private static readonly FieldInfo toolsInstance, toolsActive;
        private static int lastCheck = -1;
        private static bool occupied;

        static ShotDirector()
        {
            foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                if (assembly.GetName().Name != "CameraTools") continue;
                var type = assembly.GetType("CameraTools.CamTools");
                toolsInstance = type?.GetField("fetch", BindingFlags.Static | BindingFlags.Public);
                toolsActive = type?.GetField("cameraToolActive", BindingFlags.Instance | BindingFlags.Public);
                break;
            }
        }

        public static bool CameraToolsActive
        {
            get
            {
                if (toolsInstance == null || toolsActive?.FieldType != typeof(bool)) return false;
                if (Time.frameCount != lastCheck)
                {
                    lastCheck = Time.frameCount;
                    var tools = toolsInstance.GetValue(null) as UnityEngine.Object;
                    occupied = tools != null && (bool)toolsActive.GetValue(tools);
                }
                return occupied;
            }
        }

        public static bool CameraBusy => CameraToolsActive || FlightCamera.fetch == null ||
            !FlightCamera.fetch.isActiveAndEnabled || !FlightCamera.fetch.updateActive;

        private const string Example = "0,0,12,125,50\n15,90,20,160,65\n30,180,12,125,50";
        private ShotPath path;
        private string draft = Example;
        private FlightCamera rig;
        private Camera finalCamera;
        private Vessel subject;
        private CelestialBody body;
        private CameraSettings lens;
        private float originalFocal, lastFocal;
        private double elapsed;
        private bool first, paused, anchored, groundMode;
        private Vector3 up, bearing;
        private double latitude, longitude, altitude;
        private Pose local, scaled, stars;
        private float offsetX, offsetY, lead;

        public bool Playing { get; private set; }
        internal double CurrentTime => elapsed;
        public float Progress => Playing ? (float)(elapsed / path.Duration) : 0;
        public string Status { get; private set; } = "选择预设或编辑下面的关键帧。";
        public string Export() => path.ToString();

        public ShotDirector() { ShotPath.Parse(Example, out path); }

        public string Import(string raw)
        {
            string error = ShotPath.Parse(raw, out ShotPath imported);
            if (error != null) return error;
            SetPath(imported, false);
            return null;
        }

        private void SetPath(ShotPath imported, bool ground)
        {
            Stop();
            path = imported;
            ResetDraft();
            groundMode = ground;
            Status = "已载入 " + path.Count + " 帧，共 " + path.Duration.ToString("0.##") + " 秒。";
        }

        private static bool ExternalView => HighLogic.LoadedSceneIsFlight && FlightGlobals.ready &&
            CameraManager.Instance != null && CameraManager.Instance.currentCameraMode == CameraManager.CameraMode.Flight &&
            (MapView.fetch == null || !MapView.MapIsEnabled);

        public bool Play(CameraSettings settings)
        {
            Stop();
            if (settings == null) return Unavailable("请切到飞行外部视角并打开相机模式。");
            if (!PrepareRig()) return false;
            return StartPath(settings);
        }

        private bool PrepareRig()
        {
            if (!ExternalView || FlightGlobals.ActiveVessel == null)
                return Unavailable("请切到飞行外部视角并打开相机模式。");
            if (CameraToolsActive) return Unavailable("CameraTools 正在运镜，请先停止它的镜头。");
            if (CameraBusy) return Unavailable("当前相机由其他控制器接管。");
            rig = FlightCamera.fetch;
            finalCamera = rig.mainCamera;
            if (rig.cameras != null)
            {
                foreach (var c in rig.cameras)
                    if (c != null && c.isActiveAndEnabled && (finalCamera == null || c.depth > finalCamera.depth))
                        finalCamera = c;
            }
            subject = FlightGlobals.ActiveVessel;
            body = subject.mainBody;
            if (finalCamera == null || body == null || !subject.loaded)
                return Unavailable("飞船或相机还在加载。");
            return true;
        }

        private bool StartPath(CameraSettings settings)
        {
            lens = settings;
            originalFocal = lastFocal = lens.FocalLength;
            up = LocalUp(subject);
            bearing = Vector3.ProjectOnPlane(rig.transform.position - subject.CoM, up).normalized;
            if (bearing.sqrMagnitude < .5f) bearing = Vector3.ProjectOnPlane(rig.transform.up, up).normalized;
            if (bearing.sqrMagnitude < .5f) bearing = Vector3.Cross(up,
                Mathf.Abs(up.x) < .8f ? Vector3.right : Vector3.forward).normalized;
            elapsed = 0;
            anchored = paused = false;
            first = Playing = true;
            Camera.onPostRender += CameraFinished;
            Status = "拖动游戏镜头或按 Esc 可退出。";
            return true;
        }

        private static Vector3 LocalUp(Vessel vessel)
        {
            var normal = (Vector3)vessel.upAxis;
            return normal.sqrMagnitude > 1e-6f ? normal.normalized : Vector3.up;
        }

        private bool Unavailable(string reason)
        {
            Stop();
            Status = reason;
            return false;
        }

        public void Update(CameraSettings settings)
        {
            if (!Playing) return;
            RestorePose();
            if (!ExternalView || CameraBusy || rig == null || rig != FlightCamera.fetch || finalCamera == null ||
                subject == null || !subject.loaded || subject != FlightGlobals.ActiveVessel || subject.mainBody != body ||
                lens != settings || Input.GetKeyDown(KeyCode.Escape) ||
                (InputLockManager.IsUnlocked(ControlTypes.CAMERACONTROLS) && KSPCameraUtil.AnyCameraInputDown()))
            {
                Stop();
                return;
            }
            if (elapsed >= path.Duration && !paused)
            {
                Stop();
                Status = "播放完毕，已恢复镜头。";
                return;
            }
            if (!first && !paused && !FlightDriver.Pause && Time.timeScale > 0)
                elapsed = Math.Min(path.Duration, elapsed + Time.unscaledDeltaTime);
            first = false;
            try { Apply(path.Sample(elapsed)); }
            catch (Exception e)
            {
                Stop();
                Status = "镜头已恢复。请查看 KSP 日志。";
                Debug.LogWarning("[ReCam] Director stopped. " + e);
            }
        }

        private void Apply(ShotKey key)
        {
            Vector3 newUp = LocalUp(subject);
            bearing = Vector3.ProjectOnPlane(Quaternion.FromToRotation(up, newUp) * bearing, newUp).normalized;
            up = newUp;
            float pitch = (float)key.Pitch * Mathf.Deg2Rad;
            Vector3 radial = Quaternion.AngleAxis((float)key.Yaw, up) * bearing;
            Vector3 delta = radial * Mathf.Cos(pitch) + up * Mathf.Sin(pitch);
            Vector3 centre = subject.CoM;
            Vector3 eye = centre + delta * (float)key.Distance;
            if (groundMode && anchored)
                eye = (Vector3)body.GetWorldSurfacePosition(latitude, longitude, altitude);
            else if (groundMode || subject.radarAltitude < key.Distance + 50)
            {
                latitude = body.GetLatitude(eye);
                longitude = body.GetLongitude(eye);
                altitude = body.GetAltitude(eye);
                double floor = body.pqsController != null
                    ? body.TerrainAltitude(latitude, longitude, !body.ocean) : 0;
                if (altitude < floor + 2)
                {
                    altitude = floor + 2;
                    eye = (Vector3)body.GetWorldSurfacePosition(latitude, longitude, altitude);
                }
                anchored = true;
            }
            Vector3 target = centre - eye;
            float gate = target.magnitude * lens.SensorWidth / (float)key.Focal;
            if (lead > 0) target += Vector3.ClampMagnitude((Vector3)subject.srf_velocity * lead, gate * .28f);
            if (target.sqrMagnitude < .0001f) target = -radial;
            Vector3 guide = Vector3.ProjectOnPlane(up, target);
            if (guide.sqrMagnitude < .0001f) guide = radial;
            Quaternion rotation = Quaternion.LookRotation(target, guide);
            target += rotation * new Vector3(offsetX * gate, offsetY * gate / Mathf.Max(.1f, finalCamera.aspect), 0);
            rotation = Quaternion.LookRotation(target, rotation * Vector3.up);
            ApplyPose(eye,rotation);
            lens.FocalLength = lastFocal = (float)key.Focal;
        }

        private void ApplyPose(Vector3 eye,Quaternion rotation)
        {
            local.Apply(rig.transform, eye, rotation);
            var space = ScaledCamera.Instance;
            if (space != null && ScaledSpace.Instance != null)
            {
                // ScaledCamera's own LateUpdate may already have run this frame.
                var aim = space.tgtRef != null ? space.tgtRef : rig.transform;
                var parent = space.transform.parent;
                var orientation = parent == null ? aim.rotation : parent.rotation * aim.rotation;
                scaled.Apply(space.transform, (Vector3)ScaledSpace.LocalToScaledSpace(aim.position), orientation);
                if (space.galaxyCamera != null && !space.galaxyCamera.transform.IsChildOf(space.transform))
                {
                    Transform galaxy = space.galaxyCamera.transform;
                    stars.Apply(galaxy, galaxy.position, orientation);
                }
            }
        }

        private void CameraFinished(Camera camera)
        {
            if (camera == finalCamera) RestorePose();
        }

        private void RestorePose()
        {
            stars.Restore();
            scaled.Restore();
            local.Restore();
        }

        public void Stop()
        {
            if (Playing || DroneActive)
            {
                if (DroneActive)
                {
                    DroneActive=false;
                    InputLockManager.RemoveControlLock(DroneLock);
                }
                Camera.onPostRender -= CameraFinished;
                RestorePose();
                if (lens != null && Mathf.Approximately(lens.FocalLength, lastFocal)) lens.FocalLength = originalFocal;
                Status = "已停止并恢复镜头。";
            }
            Playing = paused = false;
            elapsed = 0;
            lens = null;
            rig = null;
            finalCamera = null;
            subject = null;
            body = null;
        }

        public void Dispose() { Stop(); }
    }
}
