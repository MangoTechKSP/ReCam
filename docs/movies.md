# Exporting replay video

ReCam encodes frames, timestamps and optional game audio into MP4. Export in game or keep the sequence and run the standalone tool after closing KSP. Preserve the original frames, `frames.tsv` and `audio.wav`. Older clips without audio can still export.

Under the KSP installation, videos live in `ReCam/take-…/`. Reshoots use `ReCam/Flights/flight-…/Renders/take-…/` with the original WAV in the flight folder. See [migration](replay.md). Each encode stages files in `.recam-…/` under the output directory and cleans up on completion or cancellation.

For slow motion, finish or discard any active camera move. Set preview speed to 0.25× and choose **Render in Dolby Vision** or the offline 4K120 Dolby Vision preset. Review disk use and export. Use the SDR full-resolution preset for ordinary 4K120.

The mod ZIP includes only `GameData/`. From the repository root, build the optional exporter with `dotnet build Tools/Video/ReCam.Export.csproj -c Release -p:Portable=true -o Video`. On Windows, Linux or macOS with .NET 10, run `dotnet Video/ReCam.Export.dll <take-folder> --fps 120 --4k`. Windows also supports the .NET Framework executable. In-game export works without .NET 10.

## Choosing an output

| Goal | Settings |
| --- | --- |
| A new camera pose for every 4K120 frame | Render the flight at 3840 × 2160 and 120 fps. Keep source size and rate, with interpolation off. Poses interpolate between physics samples. |
| Lower disk and rendering cost | Reshoot at 1080p and upscale. SDR can also render at 60 fps and export at 120 fps. |
| HDR10 | Enable HDR before rendering linear EXR frames. Keep source fps and encode HEVC Main 10. |
| Experimental Dolby Vision 8.1 | Enable HDR and choose automatic or matching external RPU metadata. This optional step runs during export. |

Upscaling cannot recover missing detail. One uncompressed 4K half-float RGBA frame uses about 63 MiB and 120 frames use about 7.4 GiB. Try a short clip first and check playback support.

## Audio and duration

The game mix is recorded by default. Changing the camera preserves the mix. Video capture scales frame intervals, final hold and audio together at 0.25×, 0.5×, 1× or 2×. Reshoots already contain retimed frames at 0.05× to 5×. FFmpeg reads the original WAV from the in point and chains [atempo](https://ffmpeg.org/ffmpeg-filters.html#atempo) filters. Extreme speeds and short transients can produce artifacts.

In-game export supplies the edit automatically. For a reshoot on the command line, specify the original WAV, in point and speed. `--audio-speed` changes audio only. `--fps` selects output rate. Neither changes the camera path.

## Command line

Double-click the Windows tool for interactive prompts or drag in a folder containing `frames.tsv`. Use the command line for custom dimensions and Dolby Vision. Output uses UTF-8. Explicit `--lang` takes precedence over `RECAM_LANG`. The default is English. Use `auto` for system language or any [supported language](languages.md).

```powershell
& .\ReCam.Export.exe --lang en --help
$env:RECAM_LANG = 'en'
$take = 'D:\Games\Kerbal Space Program\ReCam\take-example'
& .\ReCam.Export.exe $take --fps 120 --4k
& .\ReCam.Export.exe $take --size 2560x1440 --fps 48 --no-interpolate --no-audio --output "$take\preview.mp4"

$flight = 'D:\Games\Kerbal Space Program\ReCam\Flights\flight-example'
$exr = Join-Path $flight 'Renders\take-exr'
& .\ReCam.Export.exe $exr --hdr --fps 120 --4k
& .\ReCam.Export.exe $exr --hdr --dolby-rpu auto --audio "$flight\audio.wav" --audio-start 2.5 --audio-speed 0.5
& .\ReCam.Export.exe $exr --hdr --dolby-rpu 'D:\Renders\grade.bin'
```

| Option | Meaning |
| --- | --- |
| `--lang en` or `--lang=en` | Set language before or after the folder argument. |
| `--fps 1` through `--fps 240` | Integer, defaulting to indexed rate. HDR needs a complete sequence at the source rate. |
| `--4k` or `--size 2560x1440` | 3840 × 2160 or even dimensions from 64 × 64 to 4096 × 2304. Preserve aspect and pad when needed. Omit for original size. |
| `--no-interpolate` | Sample by timestamp to avoid warping near smoke, plumes and fine edges. |
| `--audio file.wav` | Use an existing recording. Otherwise look for `audio.wav` in the sequence folder only. |
| `--no-audio` | Silence the output. Do not combine with audio overrides. |
| `--audio-start 2.5` | Start at nonnegative seconds with a decimal point. |
| `--audio-speed 0.5` | Match reshoot speed, 0.05–5, default 1. |
| `--hdr` | Require linear EXR. ReCam EXR is detected automatically. JPEG and PNG use SDR. |
| `--dolby-rpu auto` or `--dolby-rpu file.bin` | Requires HDR and extra tools. Maximum 3840 × 2160 at 120 fps. |
| `--output file.mp4` | Defaults to a timestamped name in the source directory. Existing files are protected. |
| `--ffmpeg path` | Select the encoder for this run. |

Cancel in game or press Ctrl+C in the tool. The exporter checks frame counts and required metadata before moving the temporary output into place. Source frames remain available.

## Encoder tools

Recording and playback work without FFmpeg. SDR uses libx264 and optionally minterpolate. Audio requires AAC and audio filters. HDR needs half-float OpenEXR, zscale and 10-bit libx265. On Windows run the [installer](../Tools/Video/Install-FFmpeg.ps1) from the repository root.

```powershell
& .\Tools\Video\Install-FFmpeg.ps1
```

The script downloads from [FFmpeg-listed provider](https://ffmpeg.org/download.html) [Gyan](https://www.gyan.dev/ffmpeg/builds/) or its [GitHub release](https://github.com/GyanD/codexffmpeg/releases/tag/9.1) and verifies [SHA-256](https://www.gyan.dev/ffmpeg/builds/packages/ffmpeg-9.1-essentials_build.zip.sha256) before extracting executables and license. The CLI checks `--ffmpeg` and its own folder first. Both paths then check `RECAM_FFMPEG`, `GameData/ReCam/PluginData/Video`, user directories and PATH. Development builds also check `build/VideoTools`.

Dolby Vision requires [dovi_tool](https://github.com/quietvoid/dovi_tool/releases/tag/2.3.5), [GPAC MP4Box](https://gpac.io/downloads/) and ffprobe beside FFmpeg or on PATH. Keep GPAC's dependencies together. Previously tested Windows versions include dovi_tool 2.3.5, GPAC 2.2.1 and FFmpeg 9.1. If tools, RPU counts or mux checks fail, retain the source and retry as HDR10.

## Timing, color and performance

- Contiguous equal-rate frames starting at `0000000` use image2. Other sequences use a microsecond [concat](https://ffmpeg.org/ffmpeg-formats.html#concat) list. Duration is the final timestamp minus the first plus one capture period. SDR holds the previous frame across long gaps.
- SDR uses H.264 CRF 16, 8-bit YUV 4∶2∶0 and BT.709. Optional [minterpolate](https://ffmpeg.org/ffmpeg-filters.html#minterpolate) estimates bidirectional motion at source resolution before Lanczos scaling. Explicit sizing adds mild luminance sharpening.
- HDR maps linear Rec.709 white to 203 cd/m². [zscale](https://ffmpeg.org/ffmpeg-filters.html#zscale) converts to BT.2020, ST 2084 PQ and limited-range 10-bit with luminance capped near 1000 cd/m². [x265](https://x265.readthedocs.io/en/master/cli.html) records a virtual P3-D65 master at 0.0001–1000 cd/m² with MaxCLL and MaxFALL unknown (zero). Source values limit dynamic range. System display settings remain unchanged.
- Automatic metadata analyzes 128 × 72 PQ thumbnails in groups up to half a second, splitting at large brightness changes. The [RPU generator](https://github.com/quietvoid/dovi_tool/blob/main/docs/generator.md) uses estimated Level 1 averages and peaks. Tiny highlights may be underestimated. An external RPU must match the edit and grade. Structural checks cannot verify visual correspondence.
- dovi_tool injects RPU data and [MP4Box](https://wiki.gpac.io/MP4Box/mp4box-import-opts/) muxes by frame order with optional stereo AAC aligned for encoder delay. ffprobe checks Profile 8, HDR10 compatibility ID 1, base layer, first RPU, depth, rate, count and audio timing. Allow space for two HEVC streams, audio and MP4. This experimental feature lacks Dolby certification. Device support varies.
- Encoding processes use idle priority. Ordinary filters and main encoder pools use half the logical processors up to eight. HEVC adds frame threads. High-resolution export still needs substantial CPU, memory and disk bandwidth.

## Regression checks

```powershell
dotnet build Tools/Video/ReCam.Export.csproj -c Release
dotnet build Tests/Movies/MovieTests.csproj -c Release
& ./Tests/Movies/bin/Release/net472/MovieTests.exe ./build/VideoTools/ffmpeg.exe
```

These tests run without KSP or Unity and require ffprobe. They cover 4K120 motion markers, 48 fps PNG, missing frames, cancellation, malformed inputs and linear HDR highlight encoding.
