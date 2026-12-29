# Depth, motion and antialiasing

`SpatialPipeline` runs before lens distortion, grading and final sharpening. Each camera owns its history and depth requests. Secondary cameras use only `SecondaryCameraAntialiasing` outside IVA.

## Cockpit and internal views

KSP draws the outside world and the cabin with different cameras. The cabin depth and motion buffers cannot describe the scenery through the windows. ReCam skips ambient occlusion, depth of field, screen-space reflections and motion blur in both internal views. It uses primary antialiasing once on the combined frame, with SMAA in place of TAA. This avoids a second AA pass, temporal history and additional depth or motion requests. Color grading, bloom and sharpening still follow the active filter settings. The saved preset stays unchanged.

ReCam follows the camera on KSP's `InternalCamera` component. When that reference is unavailable, a full-screen game camera named `InternalCamera` can serve as a fallback. Texture feeds and partial-screen portraits are excluded. During a camera change, ReCam waits for a valid cockpit view before filtering or capturing another frame. External lens controls and camera moves stay inactive inside the cabin.

## Settings and cost

| Effect | Processing | Cost and controls |
| --- | --- | --- |
| AmbientOcclusion | Reconstruct normals from depth and combine spiral samples by depth difference. Scalable uses a fixed world radius. MultiScale uses logarithmic rings. | Medium uses half width and height with 12 taps. Ultra uses full size with 24 taps. |
| DepthOfField | A thin lens and neighbouring depths limit silhouette bleed. A fixed lens uses a 24 mm vertical gate. `UseCameraFov` derives focal length from projection and active gate width. | Small through VeryLarge use 8, 12, 20 and 32 taps. In-focus pixels skip the loop. |
| MotionBlur | Shutter angle scales velocity. Depth suppresses unrelated surfaces. First frames, cuts and unsupported vectors skip blur. | Up to 96 pixels and 32 taps. Spans up to a pixel return immediately. Odd counts reuse the centre sample. |
| ScreenSpaceReflections | March in view space and refine crossings by bisection. Deferred captures smoothness at AfterGBuffer. Forward approximates it. | Medium uses half dimensions and 32 steps. Override `MaximumIterationCount` and `Resolution`. Rays stop at clip planes and ignore clear depth. |
| FastApproximateAntialiasing | Blend along luminance edges. `FastMode` and `KeepAlpha` control quality and transparency. | One pass, no depth or velocity. Full mode reuses the four contrast samples. |
| SubpixelMorphologicalAntialiasing | Detect edges, find endpoints and coverage, then blend along contours. Piecewise linear coverage replaces lookup tables. | Low, Medium and High search 4, 8 or 16 pixels per side. |
| TemporalAntialiasing | Reproject by velocity, clip history in luminance and chroma, then blend by motion. `JitterSpread` sets subpixel offsets. Invalid vectors discard history. | Two source-format history textures. Profile, size, camera or large view changes reset history. Without motion vectors, use morphological AA. |

[EffectCatalog](https://github.com/MangoTechKSP/ReCam/blob/main/Source/ReCam/Profiles/EffectCatalog.cs) defines names, limits and defaults. Sampling, color response and order may differ from TUFX.

## TUFX defaults and frame history

Checks against TUFX 1.1.0.0 use MultiScale AO, intensity 0.5, ambient only, noise tolerance 0 and normalized depth bias 0.0000001 converted to scene distance. Motion blur defaults to 270° and ten samples. Explicit settings take priority. See [ambient occlusion](https://github.com/KSPModStewards/TUFX/blob/main/Source/PostProcessing/Effects/AmbientOcclusion.cs) and [motion blur](https://github.com/KSPModStewards/TUFX/blob/main/Source/PostProcessing/Effects/MotionBlur.cs).

Telephoto shots tolerate smaller rotations before a reset. The first frame uses FXAA. Luminance changes reduce history weight on flashes and exhaust. Moving cameras use current-frame coverage where depth is missing. Standalone FXAA and SMAA skip transform and history checks.

## Using ReAtmo

- Spatial processing leaves projection, camera hierarchy and MSAA unchanged. Image-space jitter cannot recover geometry lost during rasterization.
- Optical depth of field takes precedence over a second profile blur.
- ReCam requests Depth and MotionVectors on demand and removes only flags it added. Unity cannot track shared ownership of a single flag, so both mods may reassert requirements in camera callbacks.
- Direct3D uses the original source's vertical texel sign to align depth and motion. Avoid resampling before this stage.
- AmbientOnly estimates indirect light from composite brightness. Translucent clouds and flames may lack depth and motion. Screen-space reflections cannot reconstruct obscured or off-screen objects.

## Verification

```powershell
dotnet build Tests/Spatial/SpatialTests.csproj -c Release
& .\Tests\Spatial\bin\Release\net472\SpatialTests.exe
& .\Tests\Spatial\CompileShader.ps1
```

The first two commands build against local Unity assemblies and test lens conversion, mode selection and depth flags. The third compiles 12 fragment entries with D3DCompiler and Unity 2019.4 headers. Override paths with `-p:KspRoot=...` and `-UnityIncludes ...`.

[SpatialRenderChecks](https://github.com/MangoTechKSP/ReCam/blob/main/Tests/Spatial/Editor/SpatialRenderChecks.cs) uses synthetic colors, depths and velocities to check implicit defaults, both AO modes, 8 mm and 1200 mm lenses, off-axis projections, contrast edges and shutter behaviour. Later-frame programs run directly within one editor frame. Continuous flight, transitions and hardware performance need in-game verification.

See Unity's [depth textures](https://docs.unity3d.com/2019.4/Documentation/Manual/SL-CameraDepthTexture.html), [platform differences](https://docs.unity3d.com/2019.4/Documentation/Manual/SL-PlatformDifferences.html), [antialiasing](https://docs.unity3d.com/Packages/com.unity.postprocessing@2.3/manual/Anti-aliasing.html) and [screen-space reflections](https://docs.unity3d.com/Packages/com.unity.postprocessing@2.3/manual/Screen-Space-Reflections.html).
