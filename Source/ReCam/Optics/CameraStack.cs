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
        }

        private readonly List<View> views = new List<View>(4);
        private Camera[] scratch = new Camera[8];
        private Camera primary;
        private float angle, refresh;

        internal CameraStack() { Camera.onPreCull += BeforeCamera; }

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
            views.Add(new View { Camera = camera, Original = camera.fieldOfView, Written = camera.fieldOfView });
        }

        private void BeforeCamera(Camera camera)
        {
            for (int i = 0; i < views.Count; i++)
                if (views[i].Camera == camera) SetAngle(views[i]);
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
                if (v.Camera != null && Mathf.Approximately(v.Camera.fieldOfView, v.Written))
                    v.Camera.fieldOfView = v.Original;
            }
            views.Clear();
        }

        public void Dispose()
        {
            Camera.onPreCull -= BeforeCamera;
            Release();
        }
    }
}
