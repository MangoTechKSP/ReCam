# TUFX color grading and image checks

ReCam retains all three sets of grading parameters when switching modes. Its own materials and shaders work without the TUFX runtime.

| GradingMode | Processing |
| --- | --- |
| LowDefinitionRange | Blend `LdrLut` by `LdrLutContribution` in display sRGB, then adjust brightness, contrast, color, channels and curves. Clamp to display range. HDR exposure and tone mapping are inactive. |
| HighDefinitionRange | Apply `PostExposure` in scene-linear space. An exponential LUT preserves highlights. Tone mapping supports None, Neutral, ACES and Custom. LDR brightness and LUT settings are inactive. |
| External | Apply `PostExposure`, convert to ARRI Log C3 EI 1000 coordinates and sample `ExternalLut` for scene-linear RGB. An invalid LUT leaves the exposed image intact. |

Use horizontal N² × N strips, transposed N × N² strips or Unity N³ Texture3D assets with N ≥ 2. Horizontal strips stack blue slices along X with red across each slice and green up it. Preserve raw values, avoid lossy compression, resizing and duplicate color conversions, and match the LUT input gamut.

ReCam samples its baked color lookup table at level zero and interpolates between two adjacent blue slices. This prevents forced anisotropic filtering from pulling red values from neighboring slices at sharp edges, such as a planet against dark sky. You can leave anisotropic filtering enabled for terrain. ReCam keeps the game's texture settings and imported LUTs unchanged.

Bloom reads gamma threshold and clamp values and extracts highlights in linear space. Lens dirt uses a centered crop at its original aspect ratio. A masked vignette with zero opacity has no effect. Unrelated edits reuse the baked LUT while grading values and curves stay unchanged.

Bloom blends each smaller image back into the next larger one. A five-level pyramid such as the Daylight preset uses five temporary render targets instead of nine. Profiles containing only neutral lens distortion, zero-strength effects or an invisible vignette skip the finish pass. Glints and wet-lens effects still work with the filters off.

If a chromatic aberration `SpectralLut` has no weight for a channel, ReCam keeps that channel from the original pixel. Samples at the edge of the frame stay on the same side even when the source texture repeats.

Equal `MinLuminance` and `MaxLuminance` values give auto exposure a constant target. ReCam skips the histogram in this case and preserves progressive adaptation when the target changes. With different limits, **Fixed** still meters the scene each frame and applies the result immediately. Additional samples of a single high-resolution screenshot share the initial exposure.

## Verification

`Tools/Render.ps1` runs [ColorRenderChecks](https://github.com/MangoTechKSP/ReCam/blob/main/Tests/Color/Editor/ColorRenderChecks.cs) with known colors, both strip orientations and a channel-swapping 3D LUT. `build/ColorChecks.tsv` records actual and expected floating-point values and absolute tolerances. The suite checks LUT reuse across 128 unrelated edits, sparse spectra, texture edges, exposure transitions and screenshot samples. ReCam's tone mapping, white balance, sampling, grain and bloom may differ from TUFX. Compare with identical exposure, inputs and textures.

See Unity's [color grading](https://docs.unity3d.com/Packages/com.unity.postprocessing@2.3/manual/Color-Grading.html) and [bloom](https://docs.unity3d.com/Packages/com.unity.postprocessing@2.3/manual/Bloom.html) guides and the scene exposure equation on [page 9 of the ARRI Log C guide](https://www.arri.com/resource/blob/31918/66f56e6abb6e5b6553929edf9aa7483e/2017-03-alexa-logc-curve-in-vfx-data.pdf#page=9).
