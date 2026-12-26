using System;
using UnityEngine;

namespace ReCam
{
    /// <summary>Immutable, local-space snapshot taken after positioning the camera, before drawing.</summary>
    public readonly struct CameraView
    {
        public readonly int Frame, PixelWidth, PixelHeight;
        public readonly Vector3 Position;
        public readonly Quaternion Rotation;
        public readonly float FocalLengthMm, RequestedFocalLengthMm, HorizontalFovDegrees, VerticalFovDegrees, PixelsPerRadian;
        public readonly float SensorWidthMm, SensorHeightMm, EquivalentFocalLengthMm;
        public float CropFactor => SensorWidthMm > 0 ? CameraApi.FullFrameWidth / SensorWidthMm : 1;
        public readonly bool IsReplay, IsPassive;
        internal CameraView(Camera camera, float requested, bool replay, bool passive, float width)
        {
            Frame = Time.frameCount;
            Position = camera.transform.position;
            Rotation = camera.transform.rotation;
            PixelWidth = camera.pixelWidth;
            PixelHeight = camera.pixelHeight;
            // Use the projection the renderer accepted (including external lens control).
            Matrix4x4 projection = camera.projectionMatrix;
            float x = Mathf.Abs(projection.m00), y = Mathf.Abs(projection.m11);
            // The horizontal gate stays fixed when the viewport changes. Derive its
            // active height from the accepted projection, even with Camera Tools in control.
            SensorWidthMm = width > 0 && !float.IsInfinity(width) ? width : CameraApi.FullFrameWidth;
            SensorHeightMm = y > 0 ? SensorWidthMm * (x / y) : 0;
            FocalLengthMm = x * (SensorWidthMm * .5f);
            EquivalentFocalLengthMm = x * (CameraApi.FullFrameWidth * .5f);
            HorizontalFovDegrees = 2 * Mathf.Atan2(1, x) * Mathf.Rad2Deg;
            VerticalFovDegrees = 2 * Mathf.Atan2(1, y) * Mathf.Rad2Deg;
            PixelsPerRadian = x * PixelWidth * .5f;
            RequestedFocalLengthMm = requested;
            IsReplay = replay;
            IsPassive = passive;
        }
        public float PixelsPerMeter(float axialDistance) => axialDistance > 0 ? PixelsPerRadian / axialDistance : 0;
    }

    /// <summary>ReCam API v1. Use from the Unity main thread. No assembly dependency on ReCity.</summary>
    public static class CameraApi
    {
        public static int ApiVersion => 1;
        internal const float FullFrameWidth = 36f;
        public static float SensorWidthMm => view.SensorWidthMm > 0 ? view.SensorWidthMm : FullFrameWidth;
        public static float SensorHeightMm => view.SensorHeightMm;
        public static float CropFactor => view.CropFactor;
        public static float EquivalentFocalLengthMm => view.EquivalentFocalLengthMm;
        public static float MinimumFocalLengthMm => 8;
        public static float MaximumFocalLengthMm => 2000;
        private static object owner;
        private static CameraView view;
        private static Func<float,bool> set;
        private static Func<float> requested;
        public static bool IsActive => view.PixelWidth > 0 && view.PixelHeight > 0 &&
            view.FocalLengthMm > 0 && view.FocalLengthMm < float.PositiveInfinity &&
            view.SensorHeightMm > 0 && view.SensorHeightMm < float.PositiveInfinity;
        public static bool IsPassive => view.IsPassive;
        public static bool IsRenderingReplay => view.IsReplay;
        public static float FocalLengthMm => view.FocalLengthMm;
        public static float RequestedFocalLengthMm => view.IsReplay ? view.RequestedFocalLengthMm : requested?.Invoke() ?? 0;
        public static float HorizontalFovDegrees => view.HorizontalFovDegrees;
        public static float VerticalFovDegrees => view.VerticalFovDegrees;
        public static float PixelsPerRadian => view.PixelsPerRadian;
        public static int PixelWidth => view.PixelWidth;
        public static int PixelHeight => view.PixelHeight;
        public static Vector3 Position => view.Position;
        public static Quaternion Rotation => view.Rotation;
        public static bool TryGetView(out CameraView result) { result = view; return IsActive; }
        public static bool TrySetFocalLength(float mm) =>
            mm >= MinimumFocalLengthMm && mm <= MaximumFocalLengthMm && !view.IsReplay && set != null && set(mm);

        internal static void Attach(object scene, Func<float> getter, Func<float,bool> setter)
        {
            owner = scene; view = default; requested = getter; set = setter;
        }
        internal static void Publish(object scene, Camera camera, float mm, bool replay, bool passive,
            float sensorWidthMm=FullFrameWidth)
        {
            if (ReferenceEquals(owner,scene) && camera && !camera.orthographic)
                view = new CameraView(camera,mm,replay,passive,sensorWidthMm);
        }
        internal static void Clear(object scene, bool detach = false)
        {
            if (!ReferenceEquals(owner,scene)) return;
            view = default;
            if (detach) { owner = null; requested = null; set = null; }
        }
    }
}
