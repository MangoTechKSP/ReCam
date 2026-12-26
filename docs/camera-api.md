# ReCam 镜头接口 v1

从 ReCam 0.2.0 开始，其他模组可读取 `ReCam.CameraApi`。仿真相机在 Unity 剔除场景物体前设置透视投影，游戏自行绘制新视野内的物体。滤镜中的缩放、畸变和后期裁切不影响这里的数据。飞行或航天中心打开仿真相机后即可读取。轨迹重拍期间自动切换到重拍相机。

0.2.2 继续使用 API v1 并支持不同尺寸的感光面。输入和保存的焦距始终为镜头的物理焦距。横向成像宽度由相机设置给出，默认 36 mm。有效高度依据投影和当前画幅比例计算。以 16∶9 为例，36 mm 宽的成像区域高 20.25 mm。这里的等效焦距依据相同水平视角计算。

轨迹重拍时开启仿真相机会使用当前传感器宽度，关闭后回到 36 mm。切换画幅会使暂停预览重新渲染，已有的机位和焦距关键帧保持原数值。Camera Tools 接管期间，ReCam 依据对方实际投影和当前传感器宽度反推物理焦距，保留用户原来设定的焦距。

## ReCity 与其他可选调用方

只在 Unity 主线程上调用。若不想为 ReCity 添加 ReCam 安装依赖，可在加载程序集后绑定一次公开 getter。不要每帧遍历程序集或读取私有字段。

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

`center`、相机位置和直径使用同一套 KSP 近景世界坐标和米制单位。浮动原点变更后要重新获取位置。示例估算一个与成像面平行物体的投影直径，仍要进行视锥和遮挡判断。建议根据像素大小切换楼体细节，切换阈值加滞回，镜头无效时退回游戏相机。

ReCity 的细节预算可直接使用 `PixelsPerRadian`，这样即使机位、传感器和输出分辨率一起变化也不需要自行换算。以 3840 像素宽的画面为例，目标位于相机前方 1000 m，正面宽度为 10 m。

| 传感器宽度 | 物理焦距 | 等效焦距 | 目标宽度 |
| --- | --- | --- | --- |
| 36 mm | 180 mm | 180 mm | 192 px |
| 24 mm | 180 mm | 270 mm | 288 px |
| 24 mm | 120 mm | 180 mm | 192 px |

兼容旧版本时，可用上方的 `Read<float>(api, "EquivalentFocalLengthMm")` 探测新增属性。若 getter 为空，0.2.0 和 0.2.1 的固定画幅下可直接使用 `FocalLengthMm`。

## 直接引用 ReCam.dll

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

| 公开成员 | 语义 |
| --- | --- |
| `ApiVersion` | 版本 1 |
| `SensorWidthMm`、`SensorHeightMm` | 实际水平成像宽度和有效高度。无有效视图时静态属性分别回退到 36 和 0 |
| `CropFactor` | 36 mm / SensorWidthMm，按水平视场计算 |
| `IsActive`、`TryGetView(out CameraView)` | 有效视图才返回真。场景切换、关闭镜头或播放平面录像后可能无效 |
| `FocalLengthMm` | 从 Unity 已接受的投影矩阵读取物理焦距，等于 SensorWidthMm × abs(m00) / 2 |
| `EquivalentFocalLengthMm` | 36 mm 水平画幅等效焦距，等于 18 × abs(m00)，数值可超出用户输入的物理焦距范围 |
| `RequestedFocalLengthMm` | 用户或当前镜头路径要求的数值。Camera Tools 控制时可与实际值不同 |
| `VerticalFovDegrees`、`HorizontalFovDegrees` | 垂直、水平视场角，单位为度 |
| `PixelWidth`、`PixelHeight` | 实际渲染尺寸。半分辨率重拍时返回源尺寸，后续放大到 4K 不会虚增 LOD 预算 |
| `PixelsPerRadian` | 画面中心的像素角密度，等于 PixelWidth × FocalLengthMm / SensorWidthMm |
| `Position`、`Rotation` | 本地世界空间下的 Unity 位置和四元数。镜头正前方向为 Rotation × Vector3.forward |
| `IsPassive`、`IsRenderingReplay` | 外部接管状态和轨迹预览／离线渲染状态。快照中的回放标记名为 `IsReplay` |
| `MinimumFocalLengthMm`、`MaximumFocalLengthMm` | 8 与 2000 mm |
| `TrySetFocalLength(float mm)` | 仅在手动仿真镜头可写时接受有限范围内的值。返回真表示已接受，在下次更新投影后生效。不会打开开关、抢占 Camera Tools 或改写正在播放的镜头路径 |

ReCam 在 LateUpdate 更新投影，在主相机渲染前再次核对。快照是值类型，`Frame` 是最近提交视图时的 Unity 帧号。比 ReCam 更早运行的调用方可能读到上一帧。在重拍暂停且内容未变化时沿用最后一帧。想在同一次剔除前得到新值，可在相机回调里读公开属性。接口不会替其他模组执行地形射线、加载地标或切换 LOD。
