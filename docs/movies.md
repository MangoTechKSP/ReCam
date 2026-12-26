# 导出回放视频

ReCam 把帧序列与时间索引编码为无声 MP4。可以在游戏内发起，也可以保存序列后关闭游戏，使用 Windows x64 上的 `ReCam.Export.exe`。保留原始照片和 `frames.tsv` 就能重新编码。更换机位需要保留飞行轨迹并在游戏中重新渲染。

游戏内导出全程写在游戏根目录的 `Screenshots/ReCam` 下。轨迹重拍进入 `Flights/flight-…/Renders/take-…`，普通画面录像进入 `take-…`。编码器的临时文件也放在本次输出目录中，正常退出或取消后清理。单独使用命令行时可指定其他输出路径。

要从轨迹制作 4K120 慢动作，在「重拍预览」选择 0.25×，点「离线渲染 → 4K 120 · Dolby Vision 8.1」，确认预估时长和磁盘容量，再点「导出 MP4 / HEVC」。也可手动选择原生渲染，取消「仅保存序列」，开启 HDR10，选择不超过 3840 × 2160 和 120 fps 的规格后勾选自动 RPU。滤镜页的 HDR 开关只控制画面后处理。游戏内预览不会切换系统显示模式。

Windows、Linux 和 macOS 可使用 .NET 10 运行 `dotnet Video/ReCam.Export.dll <录像目录> --fps 120 --4k`。游戏内导出无须安装 .NET 10。Linux 和 macOS 使用系统原生可执行文件 `ffmpeg`、`ffprobe`、`dovi_tool` 和 `MP4Box`，可以放到 `GameData/ReCam/PluginData/Video`，或安装到 PATH 可访问的目录。需有执行权限。下文的 PowerShell 安装程序只适用于 Windows。

## 选择输出方式

| 目标 | 建议 |
| --- | --- |
| 每帧都有新视角的 4K120 | 从轨迹以 3840×2160、120 fps 离线重拍。编码时选择源尺寸和源帧率，跳过插帧。物理采样之间的姿态来自插值。 |
| 节省时间和空间 | 以 1920×1080 重拍，输出时选择 4K。SDR 还能以 60 fps 渲染、120 fps 导出。 |
| HDR10 | 重拍前开启 HDR，得到线性 EXR 序列。保持源帧率，使用 HEVC Main 10 编码。 |
| Dolby Vision 8.1 实验模式 | 先选 HDR，再选择自动生成或提供匹配的 RPU。默认关闭。该步骤仅在导出时执行。 |

4K120 是输出规格。低分辨率素材放大后无法还原没有记录的细节。原生 4K 半浮点 RGBA 在压缩前每帧约 63 MiB，120 帧约 7.4 GiB。建议先试短片段，留足磁盘空间并确认播放器支持 4K120 HEVC Main 10。

## 命令行

双击工具可交互输入录像文件夹、帧率及 4K 与插帧选项。也可以直接拖入含 `frames.tsv` 的文件夹。命令行能额外指定自定义尺寸和 Dolby Vision。下面几种用法分别针对 SDR 与 EXR 源。

从 0.2.3 起，独立导出工具的提示、导出摘要和 ReCam 诊断信息默认使用系统显示语言。可用 `--lang` 指定本次语言，或用 `RECAM_LANG` 为当前终端设置默认语言。优先顺序为命令行、环境变量、系统显示语言。选择 `auto` 会直接跟随系统。未识别的语言回退到英语。命令行选项、交互确认键 y 和 n、外部程序的原始错误及文件名保持原样。

支持的语言代码为 `zh-cn`、`en`、`zh-tw`、`ja`、`ru`、`de`、`es`、`fr`、`it`、`pt`、`ko`、`pl`。工具使用 UTF-8 输出。

```powershell
& .\ReCam.Export.exe --lang ko --help
$env:RECAM_LANG = 'zh-cn'
$take = 'D:\Games\Kerbal Space Program\Screenshots\ReCam\take-example'
& .\ReCam.Export.exe $take --fps 120 --4k
& .\ReCam.Export.exe $take --size 2560x1440 --fps 48 --no-interpolate --output "$take\preview.mp4"

$exr = 'D:\Renders\take-exr'
& .\ReCam.Export.exe $exr --hdr --fps 120 --4k
& .\ReCam.Export.exe $exr --hdr --dolby-rpu auto
& .\ReCam.Export.exe $exr --hdr --dolby-rpu 'D:\Renders\grade.bin'
```

| 参数 | 作用 |
| --- | --- |
| `--lang pl` 或 `--lang=pl` | 用波兰语显示本次导出信息。选项可放在录像目录前或后。 |
| `--fps 1` 至 `--fps 240` | 整数，默认取索引所写帧率。HDR 要求完整序列并保持源帧率。 |
| `--4k` 或 `--size 2560x1440` | 4K 对应 3840×2160。也可给宽高两个偶数，范围 64×64 至 4096×2304。保持原比例，必要时加黑边。不指定时保留 ReCam 录制尺寸。 |
| `--no-interpolate` | 按时间戳取样。适合运动估计在烟雾、喷焰和细小结构边缘产生扭曲的片段。 |
| `--hdr` | 强制要求线性 EXR 输入。工具自动识别 ReCam 的 EXR。JPEG、PNG 只能走 SDR 输出。 |
| `--dolby-rpu auto` 或 `--dolby-rpu 文件.bin` | 可选，需 HDR 和额外工具，目标最高 3840×2160、120 fps。 |
| `--output 文件.mp4` | 未指定时写入源目录，以时间命名。已有文件会保留并报错。 |
| `--ffmpeg 完整路径` | 指定本次使用的 FFmpeg。 |

可在游戏内取消，独立工具可按 Ctrl+C。导出先写临时文件，在帧数和必要的元数据检查通过后才发布目标文件。源序列保留。

## 编码工具

游戏回放与保存帧序列不依赖 FFmpeg。SDR 需要 `libx264` 和 `minterpolate`，HDR 还需要支持半浮点 OpenEXR、`zscale` 和 10 位 `libx265`。附带的安装脚本将 FFmpeg 9.1 和 ffprobe 装到当前用户的 `%LOCALAPPDATA%\ReCam\Video`，保留原有文件，不改 PATH 和游戏目录。

```powershell
& .\Install-FFmpeg.ps1
```

脚本使用 [FFmpeg 列出的构建供应商](https://ffmpeg.org/download.html) [Gyan](https://www.gyan.dev/ffmpeg/builds/) 或其 [GitHub 发布页](https://github.com/GyanD/codexffmpeg/releases/tag/9.1)，比对 [SHA-256](https://www.gyan.dev/ffmpeg/builds/packages/ffmpeg-9.1-essentials_build.zip.sha256) 后提取程序和许可。独立工具先看 `--ffmpeg` 和同目录的可执行文件，接着与游戏插件一样，按 `RECAM_FFMPEG`、`GameData/ReCam/PluginData/Video`、用户目录、PATH 的顺序查找。开发环境还查找 `build/VideoTools`。

使用 Dolby Vision 时，把 [dovi_tool](https://github.com/quietvoid/dovi_tool/releases/tag/2.3.5)、[GPAC 的 MP4Box](https://gpac.io/downloads/) 和 ffprobe 放在 FFmpeg 目录或 PATH。建议保留 GPAC 的安装目录和依赖库。实测 Windows x64 版本为 dovi_tool 2.3.5、GPAC 2.2.1 和 Gyan FFmpeg 9.1。关闭该功能时无需这些工具。缺少工具、RPU 帧数不符或封装检查不通过时会提示错误。可以保留源文件，关闭 Dolby Vision 后单独导出 HDR10。

## 时间、颜色和性能

- 连续等间隔、从 `0000000` 开始的同帧率序列直接交给 FFmpeg image2。其他素材使用带微秒时间的 [concat](https://ffmpeg.org/ffmpeg-formats.html#concat) 清单，时长按末帧时间减去首帧时间加一个录制周期计算。SDR 允许普通丢帧，较长停顿先保持上一画面。
- SDR 使用 H.264、CRF 16、8 位 YUV 4:2:0 和 BT.709。按需启用 [minterpolate](https://ffmpeg.org/ffmpeg-filters.html#minterpolate) 双向分块运动估计与自适应重叠补偿，在源分辨率插帧后用 Lanczos 缩放，指定尺寸时增加轻微亮度锐化。这是传统算法，无需联网或 AI 模型。
- HDR 使用线性 Rec.709 浮点数据，1.0 映射为 203 cd/m²。直接用 [zscale](https://ffmpeg.org/ffmpeg-filters.html#zscale) 转 BT.2020、ST 2084 PQ 和 10 位有限范围，保留超过参考白的高光。亮度通道限制在约 1000 cd/m²。[x265](https://x265.readthedocs.io/en/master/cli.html) 写入 P3-D65、0.0001–1000 cd/m² 的虚拟母版显示参数，MaxCLL/MaxFALL 留为未知值 0。实际动态范围受场景着色器和原始渲染数据限制。这条路径不调整系统显示器的 HDR 模式。
- 自动模式只在编码时旁路分析 128×72 的 PQ 亮度缩略图。以半秒为最长分组并检测大幅亮度变化，按组估计 Level 1 平均和峰值，交给 [dovi_tool 生成器](https://github.com/quietvoid/dovi_tool/blob/main/docs/generator.md) 生成 Profile 8.1 RPU。细小高光可能被低估。也可传入与该剪辑和调色完全一致的外部 RPU。程序检查帧数、Profile 8 和首帧的部分兼容性特征，无法判断内容是否匹配。
- 通过 dovi_tool 注入 RPU，再由 [MP4Box](https://wiki.gpac.io/MP4Box/mp4box-import-opts/) 根据帧顺序封装。ffprobe 检查 Profile 8、HDR10 兼容 ID 1、基础层、首帧 RPU、位深、帧率和帧数。流程需要临时空间容纳两份 HEVC 流和 MP4。此功能未经 Dolby 认证，也未验证电视、显示器或播放器的支持情况。
- 子进程使用空闲优先级，常规滤镜线程和主要编码线程池按逻辑处理器数量的一半分配，最多 8 个。HEVC 另有帧线程。高分辨率离线编码仍会消耗 CPU、内存和磁盘带宽。

## 回归验证

```powershell
dotnet build Tools/Video/ReCam.Export.csproj -c Release
dotnet build Tests/Movies/MovieTests.csproj -c Release
& ./Tests/Movies/bin/Release/net472/MovieTests.exe ./build/VideoTools/ffmpeg.exe
```

测试不启动游戏或 Unity。测试程序需要 FFmpeg 同目录的 ffprobe。它解码 4K120 的运动标记、验证 PNG 48 fps 序列、缺帧、取消和异常输入，还检查线性 HALF 中 1.0 和 4.0 的亮度在编码后分别接近 10 位 PQ 码值 573 与 703。存在可选工具时进一步检查测试短片每帧的 RPU，并验证无效外部 RPU 不会被改写。
