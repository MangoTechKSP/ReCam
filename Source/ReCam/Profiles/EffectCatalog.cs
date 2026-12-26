using System;
using System.Collections.Generic;
using System.Globalization;

namespace ReCam
{
    // Slider bounds are UI hints only. Imported values are never clamped by the loader.
    public sealed class EffectField
    {
        public readonly string Key, Label, DefaultText;
        public readonly float Min, Max, Default;
        public readonly string[] Options;
        public readonly int Components;
        public readonly bool Integer;

        internal EffectField(string key, string label, float min, float max, float value,
            int components = 1, string text = null, string[] options = null, bool integer = false)
        {
            Key = key;
            Label = label;
            Min = min;
            Max = max;
            Default = value;
            Components = components;
            DefaultText = text ?? value.ToString("R", CultureInfo.InvariantCulture);
            Options = options;
            Integer = integer;
        }
    }

    public static class EffectCatalog
    {
        public static readonly string[] Names =
        {
            "ColorGrading", "Bloom", "AutoExposure", "LensDistortion", "ChromaticAberration",
            "Vignette", "Grain", "DepthOfField", "MotionBlur", "AmbientOcclusion",
            "ScreenSpaceReflections", "Scattering"
        };

        public static readonly string[] AntialiasingModes =
        {
            "None", "FastApproximateAntialiasing", "SubpixelMorphologicalAntialiasing", "TemporalAntialiasing"
        };
        public static readonly string[] CurveNames =
        {
            "MasterCurve", "RedCurve", "GreenCurve", "BlueCurve", "HueVsHueCurve",
            "HueVsSatCurve", "SatVsSatCurve", "LumVsSatCurve"
        };

        public static EffectField[] Fields(string effectName)
        {
            EffectField[] result;
            return effectName != null && ByEffect.TryGetValue(effectName, out result)
                ? result : Array.Empty<EffectField>();
        }

        private static EffectField Number(string key, string label, float min, float max, float value, bool integer = false)
        {
            return new EffectField(key, label, min, max, value, integer: integer);
        }

        private static EffectField Vector(string key, string label, float min, float max, string value)
        {
            return new EffectField(key, label, min, max, 0f, value.Split(',').Length, value);
        }

        private static EffectField Texture(string key, string label)
        {
            return new EffectField(key, label, 0, 0, 0, 0, "");
        }

        private static EffectField Choice(string key, string label, string value, params string[] options)
        {
            return new EffectField(key, label, 0, options.Length - 1, Array.IndexOf(options, value), 1, value, options);
        }

        private static EffectField Toggle(string key, string label, bool value = false)
        {
            return Choice(key, label, value ? "True" : "False", "False", "True");
        }

        private static EffectField[] Grading()
        {
            var fields = new List<EffectField>
            {
                Number("Saturation", "饱和度", -100, 100, 0),
                Number("Contrast", "对比度", -100, 100, 0),
                Number("PostExposure", "后期曝光 EV", -10, 10, 0),
                Number("Brightness", "亮度", -100, 100, 0),
                Number("Temperature", "色温", -100, 100, 0),
                Number("Tint", "色调", -100, 100, 0),
                Number("HueShift", "色相偏移", -180, 180, 0),
                Vector("ColorFilter", "颜色滤镜", 0, 2, "1,1,1,1"),
                Choice("GradingMode", "调色模式", "HighDefinitionRange",
                    "LowDefinitionRange", "HighDefinitionRange", "External"),
                Choice("Tonemapper", "色调映射", "None", "None", "Neutral", "ACES", "Custom"),
                Texture("ExternalLut", "外部 LUT"),
                Texture("LdrLut", "LDR LUT"),
                Number("LdrLutContribution", "LUT 混合", 0, 1, 1),
                Number("ToneCurveToeStrength", "暗部强度", 0, 1, 0),
                Number("ToneCurveToeLength", "暗部长度", 0, 1, .5f),
                Number("ToneCurveShoulderStrength", "高光强度", 0, 1, 0),
                Number("ToneCurveShoulderLength", "高光长度", 0, 5, .5f),
                Number("ToneCurveShoulderAngle", "高光角度", 0, 1, 0),
                Number("ToneCurveGamma", "曲线伽马", .01f, 4, 1),
                Vector("Lift", "阴影", -2, 2, "1,1,1,0"),
                Vector("Gamma", "中间调", -2, 2, "1,1,1,0"),
                Vector("Gain", "高光", -2, 2, "1,1,1,0")
            };
            string[] channels = { "Red", "Green", "Blue" };
            const string labels = "红绿蓝";
            for (int dst = 0; dst < 3; ++dst)
                for (int src = 0; src < 3; ++src)
                    fields.Add(Number("Mixer" + channels[dst] + "Out" + channels[src] + "In",
                        labels[src] + " → " + labels[dst] + " (%)", -200, 200, src == dst ? 100 : 0));
            return fields.ToArray();
        }

        private static readonly Dictionary<string, EffectField[]> ByEffect =
            new Dictionary<string, EffectField[]>(StringComparer.OrdinalIgnoreCase)
        {
            ["Antialiasing"] = new[]
            {
                Number("jitterSpread", "TAA 抖动", .1f, 1, .75f),
                Number("sharpness", "TAA 锐度", 0, 3, .25f),
                Number("stationaryBlending", "TAA 静态混合", 0, .99f, .95f),
                Number("motionBlending", "TAA 运动混合", 0, .99f, .85f),
                Choice("quality", "SMAA 质量", "High", "Low", "Medium", "High"),
                Toggle("fastMode", "FXAA 快速模式"),
                Toggle("keepAlpha", "FXAA 保留透明度")
            },
            ["ColorGrading"] = Grading(),
            ["Bloom"] = new[]
            {
                Number("Intensity", "强度", 0, 20, 0),
                Number("Threshold", "阈值", 0, 5, 1),
                Number("SoftKnee", "柔和过渡", 0, 1, .5f),
                Number("Clamp", "亮度上限", 0, 65472, 65472),
                Number("Diffusion", "扩散", 1, 20, 7),
                Number("AnamorphicRatio", "变形比", -1, 1, 0),
                Vector("Color", "颜色", 0, 2, "1,1,1,1"),
                Toggle("FastMode", "快速模式"),
                Texture("DirtTexture", "镜头污渍"),
                Number("DirtIntensity", "污渍强度", 0, 20, 0)
            },
            ["AutoExposure"] = new[]
            {
                Vector("Filtering", "亮度分位 (%)", 0, 100, "50,95"),
                Number("MinLuminance", "最低亮度 EV", -16, 16, 0),
                Number("MaxLuminance", "最高亮度 EV", -16, 16, 0),
                Number("KeyValue", "曝光补偿", 0, 5, 1),
                Choice("EyeAdaption", "曝光适应", "Progressive", "Progressive", "Fixed"),
                Number("SpeedUp", "变亮速度", 0, 100, 2),
                Number("SpeedDown", "变暗速度", 0, 100, 1)
            },
            ["LensDistortion"] = new[]
            {
                Number("Intensity", "畸变强度", -100, 100, 0),
                Number("Scale", "画面缩放", .01f, 5, 1),
                Number("IntensityX", "水平强度", 0, 1, 1),
                Number("IntensityY", "垂直强度", 0, 1, 1),
                Number("CenterX", "中心水平偏移", -1, 1, 0),
                Number("CenterY", "中心垂直偏移", -1, 1, 0)
            },
            ["ChromaticAberration"] = new[]
            {
                Number("Intensity", "色差强度", 0, 1, 0),
                Texture("SpectralLut", "光谱 LUT"),
                Toggle("FastMode", "快速模式")
            },
            ["Vignette"] = new[]
            {
                Choice("Mode", "暗角模式", "Classic", "Classic", "Masked"),
                Number("Intensity", "强度", 0, 1, 0),
                Number("Smoothness", "平滑度", .01f, 1, .2f),
                Number("Roundness", "圆度", 0, 1, 1),
                Toggle("Rounded", "保持正圆"),
                Vector("Color", "颜色", 0, 1, "0,0,0,1"),
                Vector("Center", "中心位置", 0, 1, ".5,.5"),
                Texture("Mask", "遮罩"),
                Number("Opacity", "不透明度", 0, 1, 1)
            },
            ["Grain"] = new[]
            {
                Number("Intensity", "颗粒强度", 0, 1, 0),
                Number("Size", "颗粒大小", .3f, 3, 1),
                Number("LumContrib", "亮度影响", 0, 1, .8f),
                Toggle("Colored", "彩色颗粒", true)
            },
            ["DepthOfField"] = new[]
            {
                Number("FocusDistance", "对焦距离 m", .1f, 100000, 10),
                Number("Aperture", "光圈 f/", .05f, 32, 5.6f),
                Number("FocalLength", "焦距 mm", 1, 300, 50),
                Choice("KernelSize", "模糊范围", "Medium", "Small", "Medium", "Large", "VeryLarge"),
                Toggle("UseCameraFov", "跟随相机视角")
            },
            ["MotionBlur"] = new[]
            {
                Number("ShutterAngle", "快门角度", 0, 360, 270),
                Number("SampleCount", "采样数", 4, 32, 10, true)
            },
            ["AmbientOcclusion"] = new[]
            {
                Choice("Mode", "算法", "MultiScaleVolumetricObscurance",
                    "ScalableAmbientObscurance", "MultiScaleVolumetricObscurance"),
                Number("Intensity", "强度", 0, 4, .5f),
                Number("Radius", "半径", .01f, 5, .25f),
                Choice("Quality", "质量", "Medium", "Lowest", "Low", "Medium", "High", "Ultra"),
                Vector("Color", "颜色", 0, 1, "0,0,0,1"),
                Toggle("AmbientOnly", "仅环境光", true),
                Number("NoiseFilterTolerance", "降噪容差", -8, 0, 0),
                Number("BlurTolerance", "模糊容差", -8, -1, -4.6f),
                Number("UpsampleTolerance", "上采样容差", -12, -1, -12),
                Number("ThicknessModifier", "厚度修正", 1, 10, 1),
                Number("ZBias", "深度偏移", 0, 1, 1e-7f),
                Number("DirectLightingStrength", "直射光强度", 0, 1, 0)
            },
            ["ScreenSpaceReflections"] = new[]
            {
                Choice("Preset", "预设", "Medium", "Lower", "Low", "Medium", "High", "Higher", "Ultra", "Overkill", "Custom"),
                Number("MaximumIterationCount", "最大迭代数", 8, 256, 32, true),
                Choice("Resolution", "分辨率", "Downsampled", "Downsampled", "FullSize", "Supersampled"),
                Number("Thickness", "厚度", 1, 64, 8),
                Number("MaximumMarchDistance", "最远追踪距离", .1f, 1000, 100),
                Number("DistanceFade", "距离衰减", 0, 1, .5f),
                Number("Vignette", "边缘衰减", 0, 1, .5f)
            },
            ["Scattering"] = new[]
            {
                Number("Exposure", "散射曝光", 0, 10, 1),
                Toggle("DoWhiteBalance", "白平衡", true)
            }
        };
    }
}
