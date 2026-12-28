# ReCam camera API v1

Since 0.2.0, mods can query `ReCam.CameraApi` in flight or at the Space Center with camera simulation enabled. ReCam sets the perspective projection before Unity culls objects. Filter zoom, distortion and cropping have no effect on the reported view. Reshoots automatically use their own camera.

API v1 gained sensor sizes in 0.2.2. Focal length is always physical. The horizontal gate defaults to 36 mm. Projection and aspect determine effective height, so a 16∶9 image uses 36 × 20.25 mm. Equivalent focal length matches horizontal field of view. Reshoots use the selected gate with simulation on and 36 mm otherwise. Changing formats refreshes paused previews without changing saved keyframes. When Camera Tools takes over, ReCam infers focal length from its projection and preserves the requested setting.

## Optional integration with ReCity and other mods

Call on the Unity main thread. To avoid a hard dependency, bind public getters once after assemblies load. Avoid reflection and assembly scans per frame.

```csharp
using System;
using UnityEngine;

internal sealed class LensLink
{
    readonly Func<bool> active;
    readonly Func<float> focal, density;
    readonly Func<Vector3> position;
    readonly Func<Quaternion> rotation;
    static Func<T> Read<T>(Type api, string name)
    {
        var getter = api.GetProperty(name)?.GetGetMethod();
        if (getter == null || !getter.IsStatic || getter.ReturnType != typeof(T)) return null;
        return (Func<T>)Delegate.CreateDelegate(typeof(Func<T>), getter);
    }
    public LensLink()
    {
        foreach (var a in AssemblyLoader.loadedAssemblies)
        {
            if (a.name != "ReCam") continue;
            var api = a.assembly.GetType("ReCam.CameraApi");
            if (api == null || Read<int>(api, "ApiVersion")?.Invoke() != 1) return;
            active = Read<bool>(api, "IsActive");
            focal = Read<float>(api, "FocalLengthMm");
            density = Read<float>(api, "PixelsPerRadian");
            position = Read<Vector3>(api, "Position");
            rotation = Read<Quaternion>(api, "Rotation");
            break;
        }
    }
    public bool Project(Vector3 center, float diameter, out float mm, out float pixels)
    {
        mm = pixels = 0;
        if (active == null || !active() || focal == null || density == null ||
            position == null || rotation == null) return false;
        mm = focal();
        float z = Vector3.Dot(center - position(), rotation() * Vector3.forward);
        pixels = z > 0 ? diameter * density() / z : 0;
        return true;
    }
}
```

Use metres and KSP local world coordinates for the camera, centre and diameter. Refresh positions after floating-origin shifts. The example estimates the projected size of a face parallel to the sensor. Check frustum visibility and occlusion separately. Add hysteresis to detail thresholds and fall back to the game camera when the view is invalid.

`PixelsPerRadian` accounts for position-independent angular scale, sensor size and source resolution. For a 3840-pixel image and a 10 m object 1000 m ahead, the projected widths are as follows.

| Sensor width | Physical lens | Equivalent lens | Object width |
| --- | --- | --- | --- |
| 36 mm | 180 mm | 180 mm | 192 px |
| 24 mm | 180 mm | 270 mm | 288 px |
| 24 mm | 120 mm | 180 mm | 192 px |

Probe `Read<float>(api, "EquivalentFocalLengthMm")` for older releases. If absent, use `FocalLengthMm` on the fixed gate in 0.2.0 and 0.2.1.

## Referencing ReCam.dll directly

```csharp
if (ReCam.CameraApi.TryGetView(out ReCam.CameraView v))
{
    float mm = v.FocalLengthMm;
    float equivalent = v.EquivalentFocalLengthMm;
    float gateWidth = v.SensorWidthMm;
    float pxPerMeter = v.PixelsPerMeter(1000f);
    bool exportingOrPreviewing = v.IsReplay;
}
```

| Member | Meaning |
| --- | --- |
| `ApiVersion` | 1 |
| `SensorWidthMm`, `SensorHeightMm` | Active gate width and effective height. Static defaults are 36 and 0 without a view. |
| `CropFactor` | 36 / SensorWidthMm |
| `IsActive`, `TryGetView(out CameraView)` | False without a valid view, including during scene changes, disabled optics or flat video playback. |
| `FocalLengthMm` | SensorWidthMm × abs(m00) / 2 from Unity's accepted projection |
| `EquivalentFocalLengthMm` | 18 × abs(m00). May exceed the input range. |
| `RequestedFocalLengthMm` | User or path request. May differ during external control. |
| `VerticalFovDegrees`, `HorizontalFovDegrees` | View angles in degrees |
| `PixelWidth`, `PixelHeight` | Render dimensions before upscaling. A half-resolution reshoot keeps its original detail budget. |
| `PixelsPerRadian` | PixelWidth × FocalLengthMm / SensorWidthMm at image centre |
| `Position`, `Rotation` | Local world position and quaternion. Forward is Rotation × Vector3.forward. |
| `IsPassive`, `IsRenderingReplay` | External control and reshoot preview or export. The snapshot flag is `IsReplay`. |
| `MinimumFocalLengthMm`, `MaximumFocalLengthMm` | 8 and 2000 mm |
| `TrySetFocalLength(float mm)` | Accepts finite in-range values when the manual lens is writable. Changes apply at the next projection update. Leaves disabled cameras, Camera Tools and playing paths alone. |

ReCam updates in LateUpdate and checks again before the main camera renders. The value-type snapshot's `Frame` records the last submitted Unity frame. Early callers may see the previous frame. Paused previews reuse unchanged frames. Read from a camera callback for the latest pre-cull values. Callers handle terrain queries, landmark loading and detail changes.
