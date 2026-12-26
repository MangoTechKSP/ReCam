# 深度、运动与抗锯齿

`SpatialPipeline` 在光学形变、调色及最终锐化之前处理相机图像。每个相机实例单独管理历史帧和深度标志。副相机只读取 `SecondaryCameraAntialiasing`，避免重复施加环境遮蔽、景深和运动模糊。

## 参数与开销

| 配置项 | ReCam 的处理方式 | 调整建议 |
| --- | --- | --- |
| AmbientOcclusion | 由深度重建法线，沿螺旋分布取样，按深度差加权合成。Scalable 使用固定空间半径，MultiScale 使用随距离变化的对数采样环。 | 默认半宽半高，Medium 每点 12 次采样。Ultra 使用原分辨率和 24 次采样。 |
| DepthOfField | 按薄透镜模型计算每像素散焦半径，利用邻域深度限制跨轮廓漏色。固定焦距使用 24 mm 纵向感光面。开启 UseCameraFov 后按实际投影矩阵与 36 mm 横向感光面反算焦距，和镜头接口保持一致。 | Small 至 VeryLarge 分别用 8、12、20、32 个采样点。对焦范围内的像素跳过采样循环。 |
| MotionBlur | 利用运动向量和快门角决定像素轨迹，依深度排除异物。镜头突变、首帧和不支持运动向量时跳过。 | 静止区域提前返回。轨迹上限 96 像素，采样上限 32 次。 |
| ScreenSpaceReflections | 在视空间沿反射射线推进，命中后再二分细化。延迟渲染会在 AfterGBuffer 捕获光滑度，前向渲染使用统一的近似光滑度。 | Medium 默认为半宽半高，每射线最多 32 步。可指定 MaximumIterationCount 和 Resolution。 |
| FastApproximateAntialiasing | 依据亮度梯度沿边缘方向混合邻近像素，支持 FastMode 和 KeepAlpha。 | 只需一次遍历，不申请深度或运动向量。 |
| SubpixelMorphologicalAntialiasing | 三次遍历分别检测边缘、搜索端点并计算覆盖率、按轮廓混合邻域。用分段线性估算代替查表。 | Low、Medium、High 的单侧搜索上限分别为 4、8、16 像素。 |
| TemporalAntialiasing | 运动向量重投影，在亮度与色差空间限制历史颜色，并按运动量混合。JitterSpread 控制图像空间的子像素采样。 | 保持两张与源图像同格式的历史纹理。切换配置、尺寸、相机或大幅改变视角时丢弃旧内容。无运动向量支持时切换至形态抗锯齿。 |

各参数的名称、范围与默认值由 [EffectCatalog](../Source/ReCam/Profiles/EffectCatalog.cs) 给出。实现独立，采样图案、色彩响应及效果顺序会与 TUFX 的后处理栈有差异。

## TUFX 参数回归

0.2.1 对照本机 TUFX 1.1.0.0 的参数定义。只声明 `AmbientOcclusion` 时，默认使用 MultiScale 模式、0.5 强度、仅环境光、0 降噪容差和 0.0000001 深度偏移。深度偏移按当前相机裁剪范围换算到场景距离。只声明 `MotionBlur` 时，快门角度默认为 270°，上限 10 个采样点。预设显式写入的数值优先。具体字段可参阅 [TUFX 环境光遮蔽设置](https://github.com/KSPModStewards/TUFX/blob/main/Source/PostProcessing/Effects/AmbientOcclusion.cs) 和 [TUFX 运动模糊设置](https://github.com/KSPModStewards/TUFX/blob/main/Source/PostProcessing/Effects/MotionBlur.cs)。

每台相机的历史帧独立存放。时域抗锯齿按视场判断转动是否过大，长焦镜头转过很小的角度也可能触发重置。重置后的首帧执行一次快速抗锯齿。拍摄高反差尾焰或闪光时，亮度突变会降低历史权重。移动相机时，深度缓冲中缺少有效几何体的区域只使用当前帧，减少远景与天空串影。独立使用 FXAA 或 SMAA 时跳过相机矩阵与历史帧检查。

## 与 ReAtmo 配合

- 空间处理阶段不改投影矩阵、相机层级或 MSAA 开关。TAA 在像素着色器内取子像素样本，因此无法恢复几何光栅化时已经丢失的细节。
- 模拟相机开启景深时，优先采用相机跟焦、焦距和光圈设置，跳过滤镜的第二次散焦。
- 按需申请 Depth 和 MotionVectors，记录自身新增的位。切换配置和释放时保留原有位及后来由其他模块添加的独立位。Unity 不提供同一位的多方所有权信息，ReAtmo 与本模块都可能在相机回调中重新请求所需位。
- Direct3D 下根据原始相机源纹理的纵向 texel 标志对齐深度和运动向量。后续处理应避免在本阶段之前重采样输入。
- AmbientOnly 通过最终图像亮度估算间接光占比，无法从已合成图像精确拆分照明通道。半透明云层、火焰及没有写入深度的材质可能没有可用的深度和运动信息。屏幕空间反射无法还原画面外或被遮挡的目标。

## 验证

在项目根目录使用 PowerShell 运行以下命令。

```powershell
dotnet build Tests/Spatial/SpatialTests.csproj -c Release
& .\Tests\Spatial\bin\Release\net472\SpatialTests.exe
& .\Tests\Spatial\CompileShader.ps1
```

第一项使用本地 KSP 的 Unity 引用程序集编译代码。第二项验证薄透镜换算、模式选择及所有三位深度标志组合的保存与恢复。第三项通过 Windows 的 D3DCompiler 和本地 Unity 2019.4 的头文件离线编译 12 个片元入口。可以用 `-p:KspRoot=...` 和 `-UnityIncludes ...` 指定不同路径。

独立 Unity 编辑器测试入口为 [SpatialRenderChecks](../Tests/Spatial/Editor/SpatialRenderChecks.cs)。它使用合成的颜色、深度和运动向量检查省略参数与显式默认值的等价性、两种遮蔽算法、8 mm 和 1200 mm 跟焦、主副相机偏轴投影保护、亮暗边界及零快门。由于编辑器在单帧内运行，连续帧时域解析和运动模糊通过单独调用着色器来验证。该测试不能代替游戏内的连续飞行、场景切换或性能测量。

参考 [Unity 2019.4 相机深度纹理](https://docs.unity3d.com/2019.4/Documentation/Manual/SL-CameraDepthTexture.html)、[平台纹理坐标差异](https://docs.unity3d.com/2019.4/Documentation/Manual/SL-PlatformDifferences.html)、[抗锯齿参数](https://docs.unity3d.com/Packages/com.unity.postprocessing@2.3/manual/Anti-aliasing.html) 与 [屏幕空间反射参数](https://docs.unity3d.com/Packages/com.unity.postprocessing@2.3/manual/Screen-Space-Reflections.html)。
