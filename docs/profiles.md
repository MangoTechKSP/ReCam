# ReCam 滤镜配置

## 使用现有预设

ReCam 从 KSP 的 `GameDatabase` 读取 `TUFX_PROFILE` 和 `RECAM_PROFILE`，不依赖 TUFX.dll。已有预设可以保留原名和目录。外部纹理需要保留原来的 GameData 相对路径，尤其是 `TUFX/Textures` 中的光谱、镜头污渍和调色 LUT。预设里的路径并不包含图像数据。

兼容目标为 [TUFX 1.1.0](https://github.com/KSPModStewards/TUFX/blob/1.1.0/Source/TUFXProfile.cs) 和 [1.1.1](https://github.com/KSPModStewards/TUFX/blob/1.1.1/Source/TUFXProfile.cs) 的配置约定。两版内置效果清单相同。测试用例独立列出了 11 个效果名、89 个属性、8 条调色曲线，以及主相机和副相机各 7 个抗锯齿参数。数值、光照环境、深度与运动向量可用性、外部贴图和后处理算法都会影响成片。配置成功读取不能保证与 TUFX 逐像素相同。

若配置使用 ModuleManager 补丁，ReCam 只能读取补丁执行后实际存在的节点。带有 `:NEEDS[TUFX]` 的补丁可能随安装环境改变而跳过。可以把自己的滤镜另存成独立的 `.cfg`，使用 `RECAM_PROFILE` 根节点。无需修改他人的预设。单独启用一套后期处理即可避免曝光、辉光、抗锯齿重复叠加。

下面的预设给画面轻微去饱和，叠加少量桶形或枕形畸变。修改 `Intensity` 的正负号即可改变方向，`Scale` 控制画面缩放。更多例子见 [随包预设](../GameData/ReCam/Profiles/ReCam.cfg)。

```cfg
RECAM_PROFILE
{
    name = Coastal morning
    hdr = True
    Antialiasing
    {
        Mode = FastApproximateAntialiasing
        FastApproximateAntialiasing
        {
            fastMode = False
            keepAlpha = True
        }
    }
    SecondaryCameraAntialiasing
    {
        Mode = None
    }
    EFFECT
    {
        name = ColorGrading
        Tonemapper = Neutral
        Temperature = -4
        Saturation = -12
    }
    EFFECT
    {
        name = LensDistortion
        Intensity = -8
        Scale = 1.03
    }
}
```

## 在滤镜页检查

点击「检查全部预设」，每帧检查一条，进度和需核对的条目会在面板中显示。× 表示资源缺失、尺寸或数值异常，? 表示未识别字段。完整提示会写入 KSP 日志。检查不改写预设，也不会自动切换画面。选好预设后按住对比按钮可临时跳过滤镜，放开恢复。HDR 重拍保留线性亮度并跳过显示调色，建议在实时或 SDR 预览比较滤镜。

除 GameDatabase 纹理外，也能引用 GameData 目录下的 RGB 三维 `.cube` 文件，例如 `ExternalLut = MyLook/Film.cube`。尺寸支持 2 到 65，最大 32 MiB，支持 DOMAIN_MIN 和 DOMAIN_MAX。单独给出文件名会在 TUFX/Textures 下查找。色域、条带排列与数值验证见[调色](color.md)。

运行 `Tools/Release.ps1 -PackageOnly` 会在独立 Unity 工程中生成本机 `build/FilterReport.html`。报告可以搜索来源和效果、按空格看原图、逐条浏览结果。画面差异只反映同一张测试图上的效果。时间抗锯齿、运动模糊等还需结合多帧场景判断。

## 读取规则

| 项目 | 规则 |
| --- | --- |
| 名称 | 省略 `name` 的预设会跳过。重名时第一个保留，后续显示为 `名称 (2)`、`名称 (3)`，原文件保持不变。 |
| HDR、抗锯齿 | 默认关闭。旧式 `antialiasing = ...` 仍然有效，嵌套 `Antialiasing` 的 `Mode` 优先。副相机独立读取 `SecondaryCameraAntialiasing`。 |
| 效果 | 每个 `EFFECT` 默认启用。重复的同名效果合并，后写的同名参数优先。ReCam 自有预设可用 `enabled = False` 暂停某项并保留参数。 |
| 数字 | 建议用英文句点写小数，支持科学计数法。已知单值数字字段也可读取小数逗号。向量和曲线仍以逗号分隔。无效数字或非有限值回退到调用方默认值。导入时不按界面滑块范围裁剪。 |
| 纹理 | `TUFX_TEXTURES` 与 `RECAM_TEXTURES` 中的同名属性可以重复，路径按出现顺序去重。支持保存 `BUILTIN:` 标识，实际可用性取决于能否找到对应资源。 |
| 场景 | `TUFX_CONFIGURATION` 与 `RECAM_CONFIGURATION` 中的 `*Profile` 字段按名称登记，后出现的值优先。导入时会读取 `ShowToolbarButton`。ReCam 始终独立注册到 KSP 原生应用栏，隐藏 TUFX 图标不会隐藏 ReCam。 |
| 扩展 | ReCam 自有设置保留未知效果和字段。向 TUFX 1.1.x 导出时仅写入已启用的 11 类标准效果，跳过屏幕空间反射和第三方扩展，避免旧版 TUFX 误识别。 |

抗锯齿接受 `None`、`FastApproximateAntialiasing`、`SubpixelMorphologicalAntialiasing`、`TemporalAntialiasing` 及对应的 FXAA、SMAA、TAA 缩写。主副相机各保留七项算法参数，切换模式时可以复用原值。

导出 TUFX 时会同时写入旧式 `antialiasing` 和新版嵌套字段，并保留算法子节点中的扩展信息。导入时将 `GradingMode` 的 LDR、HDR 缩写转换为正式名称。旧的 `mobileOptimized` 兼容 FXAA、辉光和色差的快速模式。缺省值已按 TUFX 调整，空的 Bloom 节点强度为零，自动曝光上下限均为 0 EV，运动模糊默认快门角为 270°，环境光遮蔽默认使用 MultiScaleVolumetricObscurance。

### 滤镜与参数

[EffectCatalog.cs](../Source/ReCam/Profiles/EffectCatalog.cs) 列出可编辑字段、中文标签、枚举与默认值。调色曲线单独从配置读取。

| 配置名 | 参数范围 |
| --- | --- |
| `ColorGrading` | 色温、色调、色相、饱和度、亮度、对比度、后期曝光、调色模式、色调映射、自定义曲线、LUT、三通道混合器、阴影与中间调及高光 |
| `Bloom` | 强度、阈值、柔和过渡、上限、扩散、变形、颜色、快速模式、污渍纹理与强度 |
| `AutoExposure` | 亮度分位、最大与最小亮度、补偿、明暗过渡速度，兼容 `EyeAdaption` 和 `EyeAdaptation` |
| `LensDistortion` | 畸变、水平和垂直强度、中心偏移、画面缩放 |
| `ChromaticAberration` | 强度、光谱 LUT、快速模式 |
| `Vignette` | 暗角模式、遮罩、颜色、中心、强度、平滑度、圆度、保持正圆、不透明度 |
| `Grain` | 强度、大小、亮度影响、彩色开关 |
| `DepthOfField` | 对焦距离、光圈、焦距、模糊范围、跟随视角 |
| `MotionBlur` | 快门角度、采样数 |
| `AmbientOcclusion` | 模式、强度、半径、颜色、质量、照明影响、滤波容差、厚度、深度偏移 |
| `Scattering` | 识别 TUFX 实验性散射效果名，ReCam 增加散射曝光与白平衡参数 |
| `ScreenSpaceReflections` | ReCam 扩展，包含质量预设、步数、分辨率、厚度、距离与边缘衰减 |

### 调色曲线

在 `ColorGrading` 的 `EFFECT` 中添加 `SPLINE` 节点。曲线名可以是 `MasterCurve`、`RedCurve`、`GreenCurve`、`BlueCurve`、`HueVsHueCurve`、`HueVsSatCurve`、`SatVsSatCurve` 或 `LumVsSatCurve`。每个 `key` 依次填写时间、数值、入切线、出切线、入权重、出权重。下例为恒等映射。

```cfg
SPLINE
{
    name = MasterCurve
    zero = 0
    loop = False
    key = 0,0,1,1,0,0
    key = 1,1,1,1,0,0
}
```

曲线保留 `range` 字段，按 TUFX 的配置读取约定在归一化的 0 到 1 区间取样。循环曲线跨越首尾插值。同一时间的多个关键帧以最后一个为准，空曲线使用 `zero`。导出 TUFX 时会补齐六个分量、排序并去除无效关键帧。曲线由 ReCam 自行求值，权重和循环边界的画面可能与其他实现有差异。

## 独立验证

在仓库根目录运行以下命令，按实际安装位置调整路径。测试调用 KSP 1.12.5 托管程序集自带的 `ConfigNode.Parse`，不会启动游戏或写入安装目录。第一条路径用于装载程序集。可以追加其他安装路径以验证多份已有的 ModuleManager 缓存。

```powershell
$ksp = 'E:\SteamLibrary\steamapps\common\Kerbal Space Program'
dotnet build Tests/Profiles/ProfileTests.csproj -c Release "-p:KspRoot=$ksp"
& ./Tests/Profiles/bin/Release/net472/ProfileTests.exe $ksp
```

测试覆盖随包预设、人工构造的边界案例及各个安装的 `GameData/ModuleManager.ConfigCache` 中已生效的根节点，并从缓存记录的来源路径读取原始 cfg。测试只读取游戏 GameData 内的相对路径。若缓存不存在会明确跳过该项，仍会尝试读取 TUFX 的默认预设、纹理表和场景设置。检查内容包括新旧格式、不同系统小数点设置、重复节点、无效数值、曲线、克隆及 TUFX 与 ReCam 两种格式导出后的重新读取。缓存代表上次生成时的配置，不能证明当前游戏中的渲染效果或性能。

需要在独立 Unity 测试中重放本机预设时，运行测试前可把环境变量 `RECAM_PROFILE_FIXTURES` 设置为临时文件路径，例如 `$env:RECAM_PROFILE_FIXTURES = "$PWD\build\profiles.tsv"`。行首的 `p` 标识预设，末列为来源组别（`cache` 补丁后、`source` 原始文件、`test` 人工样例）。`a` 和 `b` 分别记录主副抗锯齿参数，`e` 和 `v` 记录效果开关及属性，`c` 记录曲线参数和关键帧。原始和补丁后可能是同一套预设，统计合计数代表测试次数。图片和随包示例不写入此文件。临时文件仅供本地测试，请勿随发布包分发。

格式参考来自 TUFX 公开的 [默认预设](https://github.com/KSPModStewards/TUFX/blob/main/GameData/TUFX/Profiles/TUFX-Default.cfg)、[配置约定](https://github.com/KSPModStewards/TUFX/blob/main/Source/TUFXProfile.cs)、[贴图与曲线字段](https://github.com/KSPModStewards/TUFX/blob/main/Source/PostProcessing/PostProcessEffectSettings.cs) 和 [版本说明](https://github.com/KSPModStewards/TUFX/blob/main/CHANGELOG.md)。ReCam 独立实现读取、模型、缓存和曲线计算，无需分发 TUFX 源码、二进制或预设素材。
