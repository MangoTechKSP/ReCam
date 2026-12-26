using System;
using System.Collections.Generic;
using UnityEngine;

namespace ReCam
{
    // Only borrow projection angles. KSP retains input, zoom state, camera
    // transforms, map preferences and the right to replace its camera stack.
    internal sealed class CameraStack : IDisposable
    {
        private sealed class View
        {
            internal Camera Camera;
            internal float Original, Written;
            internal bool Local, ChangedProjection, AddedDepth;

            internal void Prepare()
            {
                if (!Local || !Camera) return;
                // A deactivated TAA layer can leave transparents on its last lens.
                // A legitimate jitter moves the centre (m02/m12), not the scale.
                if (!Camera.useJitteredProjectionMatrixForTransparentRendering)
                {
                    var opaque=Camera.projectionMatrix;
                    var alpha=Camera.nonJitteredProjectionMatrix;
                    if (!Mathf.Approximately(opaque.m00,alpha.m00) ||
                        !Mathf.Approximately(opaque.m11,alpha.m11))
                    {
                        Camera.useJitteredProjectionMatrixForTransparentRendering=true;
                        ChangedProjection=true;
                    }
                }
                if (WaterfallSupport.Installed && (Camera.depthTextureMode & DepthTextureMode.Depth)==0)
                {
                    Camera.depthTextureMode|=DepthTextureMode.Depth;
                    AddedDepth=true;
                }
            }

            internal void Restore()
            {
                if (Camera)
                {
                    if (ChangedProjection && Camera.useJitteredProjectionMatrixForTransparentRendering)
                        Camera.useJitteredProjectionMatrixForTransparentRendering=false;
                    if (AddedDepth) Camera.depthTextureMode&=~DepthTextureMode.Depth;
                }
                ChangedProjection=AddedDepth=false;
            }
        }

        private readonly List<View> views = new List<View>(4);
        private Camera[] scratch = new Camera[8];
        private Camera primary;
        private float angle, refresh;

        internal CameraStack()
        {
            Camera.onPreCull += BeforeCamera;
            Camera.onPreRender += PrepareCamera;
            Camera.onPostRender += AfterCamera;
        }

        internal void Set(Camera camera, float fov)
        {
            if (primary != camera)
            {
                Release();
                primary = camera;
                refresh = 0;
            }
            angle = fov;
            if (Time.unscaledTime >= refresh)
            {
                refresh = Time.unscaledTime + 0.5f;
                Add(camera);
                int count = Camera.allCamerasCount;
                if (scratch.Length < count) scratch = new Camera[Mathf.NextPowerOfTwo(count)];
                count = Camera.GetAllCameras(scratch);
                for (int i = 0; i < count; i++)
                {
                    Camera c = scratch[i];
                    scratch[i] = null;
                    if (c == null || c.orthographic || c.targetTexture != null) continue;
                    switch (c.name)
                    {
                        case "Camera 00":
                        case "Camera 01":
                        case "Camera ScaledSpace":
                        case "GalaxyCamera":
                            Add(c);
                            break;
                    }
                }
            }
            for (int i = views.Count - 1; i >= 0; i--)
            {
                View v = views[i];
                if (v.Camera == null) views.RemoveAt(i);
                else SetAngle(v);
            }
        }

        private void Add(Camera camera)
        {
            for (int i = 0; i < views.Count; i++)
                if (views[i].Camera == camera) return;
            var name=camera.name;
            views.Add(new View { Camera = camera, Original = camera.fieldOfView, Written = camera.fieldOfView,
                Local = name=="Camera 00" || name=="Camera 01" });
        }

        private void BeforeCamera(Camera camera)
        {
            for (int i = 0; i < views.Count; i++)
                if (views[i].Camera == camera)
                {
                    SetAngle(views[i]);
                    views[i].Prepare();
                    break;
                }
        }

        private void PrepareCamera(Camera camera)
        {
            for (int i=0;i<views.Count;i++)
                if (views[i].Camera==camera) { views[i].Prepare(); break; }
        }

        private void AfterCamera(Camera camera)
        {
            for (int i=0;i<views.Count;i++)
                if (views[i].Camera==camera) { views[i].Restore(); break; }
        }

        private void SetAngle(View view)
        {
            float current = view.Camera.fieldOfView;
            if (!Mathf.Approximately(current, view.Written)) view.Original = current;
            if (!Mathf.Approximately(current, angle)) view.Camera.fieldOfView = angle;
            view.Written = view.Camera.fieldOfView;
        }

        private void Release()
        {
            for (int i = 0; i < views.Count; i++)
            {
                View v = views[i];
                v.Restore();
                if (v.Camera != null && Mathf.Approximately(v.Camera.fieldOfView, v.Written))
                    v.Camera.fieldOfView = v.Original;
            }
            views.Clear();
        }

        public void Dispose()
        {
            Camera.onPreCull -= BeforeCamera;
            Camera.onPreRender -= PrepareCamera;
            Camera.onPostRender -= AfterCamera;
            Release();
        }
    }
}
