# Filter profiles

## ReCam Soft Gold

Open **Alt + F8 → Filters** and select **ReCam Soft Gold**. The choice applies to the current scene. Daylight remains the default.

Soft Gold gives sunlit surfaces a pale honey tint and keeps shadows blue-gray. It softens the contrast between bright clouds and a shaded vehicle, with gentle bloom around the strongest lights. The color curves leave black at zero. No external textures are needed.

| ReCam Daylight | ReCam Soft Gold |
| --- | --- |
| ![Daylight in a standalone Unity airport scene](ReCamDaylight.jpg) | ![Soft Gold on the same wing and sky](ReCamSoftGold.jpg) |

These previews use the same synthetic HDR scene in Unity. In KSP, try a low sun just above the horizon and frame a wing or fuselage against the sky. The preset grades the existing light. Time of day, cloud cover and atmospheric scattering still determine the scene.

## Using existing presets

ReCam reads `TUFX_PROFILE` and `RECAM_PROFILE` from KSP's `GameDatabase` without TUFX.dll. Retain original names and GameData-relative texture paths, especially spectral, dirt and grading assets in `TUFX/Textures`. A path does not embed the image.

[TUFX 1.1.0](https://github.com/KSPModStewards/TUFX/blob/1.1.0/Source/TUFXProfile.cs) and [1.1.1](https://github.com/KSPModStewards/TUFX/blob/1.1.1/Source/TUFXProfile.cs) share the same standard effects. Independent tests cover 11 names, 89 properties, eight curves and seven AA settings per camera. Lighting, depth, motion, external textures and processing algorithms can make the output differ from TUFX.

ReCam sees only nodes that survive ModuleManager patches. `:NEEDS[TUFX]` may exclude a patch. Save a separate `RECAM_PROFILE` in your own `.cfg` to avoid editing other presets. Use one post-processing stack at a time to avoid duplicate effects.

This example reduces saturation and adds distortion. Reverse the sign of `Intensity` for the opposite direction. `Scale` controls zoom. See [bundled presets](../GameData/ReCam/Profiles/ReCam.cfg).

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

## Checking profiles

**Check all profiles** inspects one entry per frame without changing the view or source files. A cross marks missing assets, invalid dimensions or values. A question mark indicates an unknown field. Details go to the KSP log. Hold the comparison button to bypass filters temporarily. Check grading live or in SDR because HDR reshoots preserve linear values and skip display grading.

Reference GameDatabase textures or RGB 3D files such as `ExternalLut = MyLook/Film.cube` under GameData. Supported sizes are 2–65, up to 32 MiB, including DOMAIN_MIN and DOMAIN_MAX. Bare names resolve under TUFX/Textures. See [color grading](color.md).

`Tools/Release.ps1 -PackageOnly` generates `build/FilterReport.html` in standalone Unity. Search by source or effect and hold Space for the original. The report compares stills. Temporal AA and motion blur also need moving scenes.

## Import rules

| Item | Behaviour |
| --- | --- |
| Names | Skip unnamed profiles. Repeated names receive suffixes such as (2) in memory only. |
| HDR and AA | Both default off. Nested `Antialiasing.Mode` takes precedence over legacy `antialiasing`. Secondary cameras read `SecondaryCameraAntialiasing` independently. |
| Effects | Each `EFFECT` defaults on. Repeated effects merge with later values taking priority. `enabled = False` retains inactive settings in native profiles. |
| Numbers | Use decimal points or scientific notation. Known scalar fields also accept decimal commas. Vectors and curves remain comma-separated. Invalid or nonfinite numbers use defaults. Import preserves values beyond slider ranges. |
| Textures | `TUFX_TEXTURES` and `RECAM_TEXTURES` accept repeated keys and deduplicate paths in order. `BUILTIN:` still needs a resolvable asset. |
| Scenes | Later `*Profile` fields in `TUFX_CONFIGURATION` and `RECAM_CONFIGURATION` take priority. `ShowToolbarButton` is read independently of ReCam's KSP launcher icon. |
| Extensions | Native settings retain unknown effects and fields. TUFX 1.1.x export writes only enabled standard effects, omitting reflections and third-party extensions. |

AA accepts None, FastApproximateAntialiasing, SubpixelMorphologicalAntialiasing, TemporalAntialiasing and the FXAA, SMAA and TAA aliases. Each camera retains seven parameters across mode switches. TUFX export writes both legacy and nested forms and retains algorithm extensions. Grading normalizes LDR and HDR aliases. Legacy `mobileOptimized` maps to fast FXAA, bloom and chromatic aberration. Bloom defaults to zero intensity, exposure bounds to 0 EV, shutter to 270° and AO to MultiScaleVolumetricObscurance.

### Effects and controls

[EffectCatalog.cs](https://github.com/MangoTechKSP/ReCam/blob/main/Source/ReCam/Profiles/EffectCatalog.cs) defines editable fields, labels, options and defaults. Curves load separately.

| Effect | Controls |
| --- | --- |
| ColorGrading | Temperature, tint, hue, saturation, brightness, contrast, exposure, mode, tone mapping, custom curve, LUT, mixer, lift, gamma and gain |
| Bloom | Intensity, threshold, knee, clamp, diffusion, anamorphic ratio, color, speed and dirt |
| AutoExposure | Percentiles, limits, compensation and transition speeds. Both `EyeAdaption` and `EyeAdaptation` are accepted. |
| LensDistortion | Strength, axes, centre and scale |
| ChromaticAberration | Strength, spectral LUT and fast mode |
| Vignette | Mode, mask, tint, centre, strength, smoothness, roundness, circular lock and opacity |
| Grain | Amount, size, luminance contribution and color |
| DepthOfField | Focus, aperture, focal length, kernel and field-of-view tracking |
| MotionBlur | Shutter angle and sample count |
| AmbientOcclusion | Mode, intensity, radius, color, quality, lighting, tolerances, thickness and depth bias |
| Scattering | Experimental TUFX name plus ReCam exposure and white balance |
| ScreenSpaceReflections | ReCam presets, steps, resolution, thickness, distance and edge fade |

### Grading curves

Add a `SPLINE` inside the ColorGrading effect. Names are MasterCurve, RedCurve, GreenCurve, BlueCurve, HueVsHueCurve, HueVsSatCurve, SatVsSatCurve and LumVsSatCurve. A key stores time, value, incoming and outgoing tangents, then incoming and outgoing weights. This example is an identity curve.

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

ReCam preserves `range` and samples normalized 0–1 coordinates. Loops interpolate across the boundary, duplicate times keep the last key and empty curves use `zero`. TUFX export fills six components, sorts keys and drops invalid entries. Weighting and loop boundaries may differ from other evaluators.

## Standalone checks

Run from the repository root. The first directory supplies KSP 1.12.5 assemblies for `ConfigNode.Parse`. Append other installation paths for additional caches. Tests leave game files unchanged and never launch KSP.

```powershell
$ksp = 'E:\SteamLibrary\steamapps\common\Kerbal Space Program'
dotnet build Tests/Profiles/ProfileTests.csproj -c Release "-p:KspRoot=$ksp"
& ./Tests/Profiles/bin/Release/net472/ProfileTests.exe $ksp
```

Tests cover bundled and synthetic presets, available ModuleManager cache nodes and source paths under GameData. Missing or unpopulated caches are optional. The suite checks legacy and nested formats, locale differences, duplicates, invalid values, curves, cloning and round trips through both formats. Cache data reflects the last patch run.

Set `RECAM_PROFILE_FIXTURES` to a local file such as `build/profiles.tsv` to replay fixtures in Unity. A `p` row identifies the profile and its source (cache, source or test). Rows `a` and `b` store AA, `e` and `v` store effects and values, and `c` stores curves. Counts include repeated sources. Keep fixtures local. They contain no texture data.

See TUFX [defaults](https://github.com/KSPModStewards/TUFX/blob/main/GameData/TUFX/Profiles/TUFX-Default.cfg), [profile format](https://github.com/KSPModStewards/TUFX/blob/main/Source/TUFXProfile.cs), [textures and curves](https://github.com/KSPModStewards/TUFX/blob/main/Source/PostProcessing/PostProcessEffectSettings.cs) and [release notes](https://github.com/KSPModStewards/TUFX/blob/main/CHANGELOG.md). ReCam implements parsing, caching and curve evaluation independently.
