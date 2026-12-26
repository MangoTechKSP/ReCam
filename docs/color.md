# TUFX 调色与画面检查

ReCam 在导入时保留同一个配置中的三组调色参数。切换模式可以重新使用其他模式的参数。图像计算使用 ReCam 的材质和着色器，不要求安装 TUFX 运行时。

| GradingMode | 工作方式 |
| --- | --- |
| LowDefinitionRange | 首先在 sRGB 显示域按 `LdrLutContribution` 混合 `LdrLut`。然后处理亮度、对比度、颜色、通道和曲线，限制到显示范围。该模式忽略 HDR 后期曝光与色调映射 |
| HighDefinitionRange | 在场景线性域施加 `PostExposure`，使用指数域查找表保留高光。支持 None、Neutral、ACES、Custom。LDR 的亮度、查找表和混合参数在此模式下不参与计算 |
| External | 先应用 `PostExposure`，再转换为 ARRI Log C3 EI 1000 坐标，采样 `ExternalLut`。预期 LUT 输出场景线性 RGB。没有有效资源时保留经过曝光调整的画面 |

支持横向 N²×N、转置的 N×N² 条带和 N³ 的 Unity Texture3D，N 至少为 2。横向条带沿 X 放置蓝色切片，切片内 X 对应红色、Y 对应绿色。条带应保留原始颜色数值，避免有损压缩、自动缩放和重复色彩空间转换。外部 LUT 的创作色域要与输入匹配。

辉光的阈值和亮度上限按伽玛值读取，再在线性域进行高光提取。镜头污渍按原始宽高比居中裁切。遮罩暗角的不透明度为 0 时不施加暗角。更改镜头或其他滤镜参数时，只要调色参数和曲线保持不变，已烘焙的查找表会被复用。

## 检查方法

运行 `Tools/Render.ps1` 会在独立 Unity 工程中执行 [ColorRenderChecks](../Tests/Color/Editor/ColorRenderChecks.cs)。检查会向显卡发送已知颜色的输入、生成两种方向的条带和通道交换的三维查找表，并比对浮点像素。报告位于 `build/ColorChecks.tsv`，记录每项的实际值、预期值及绝对容差。方案还检查了 128 次无关设置变化期间的查找表缓存。

这些测试覆盖配置语义和部分颜色结果。色调映射、白平衡、采样、颗粒和辉光核使用 ReCam 自己的算法，成片可能与 TUFX 有可见差异。校验某套预设时仍需使用同一曝光、同一输入和相同纹理资源对照。

参考资料包括 Unity 的[调色模式](https://docs.unity3d.com/Packages/com.unity.postprocessing@2.3/manual/Color-Grading.html)和[辉光参数](https://docs.unity3d.com/Packages/com.unity.postprocessing@2.3/manual/Bloom.html)，外部查找表使用 [ARRI Log C 曲线说明第 9 页](https://www.arri.com/resource/blob/31918/66f56e6abb6e5b6553929edf9aa7483e/2017-03-alexa-logc-curve-in-vfx-data.pdf#page=9) 的场景曝光公式。
