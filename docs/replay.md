# Recording and playing back video

Video capture saves the processed main camera image without KSP's interface. Game audio is enabled by default. **Live flight continues while you watch, pause or scrub a video.** Physics, controls and live sound can continue. For new camera angles or focal lengths, start [flight recording](flight-data.md) before the maneuver.

Video capture continues in the same take when switching between external flight and the cockpit. Frames resume as soon as the new camera is ready. Switching to map view ends the take. A video being played back stops when you change views.

## Capture and playback

1. Open **Replay → Video capture**. Choose game audio, CPU compression workers, size, sample rate and quality. Start with 720p, 30 fps and JPEG 88. Use original size and JPEG 98 for finer detail.
2. Monitor written frames, average throughput, skips and disk usage. Stop and save or replay the last ten seconds. Scene changes stop capture.
3. Play from the beginning or last ten seconds. Scrubbing pauses playback. Available speeds are 0.25×, 0.5×, 1× and 2×. After restarting, load the latest recording from disk.
4. Select speed and 24, 30, 60 or 120 fps for export. Optionally enable 4K and motion interpolation. Quarter speed quadruples duration.

## Game audio

Video and flight recording share the audio option. Disable it before capture for a silent take. ReCam records the current game listener mix, including any effects, music and interface sounds in that mix. It excludes the microphone and other applications. New shots reuse the original mix.

`audio.wav` stores stereo 16-bit PCM at the game output rate, about 11 MiB per minute at 48 kHz. WAV has a separate limit around 4 GiB. Wait for audio saving to finish before changing scenes. Preview pitch follows speed and seeking may briefly interrupt sound. Export tries to preserve pitch and trims or pads to duration. Very slow speeds can introduce artifacts. See [audio export](movies.md).

## Locations and migration

Paths are relative to KSP. Keep complete takes together. Plugin files and preferences live separately under `GameData/ReCam/`.

| Directory | Contents |
| --- | --- |
| `ReCam/take-…/` | JPEG frames, `frames.tsv`, optional `audio.wav` and MP4 |
| `ReCam/Flights/flight-…/` | `flight.bin`, optional audio, edits, takes and renders |
| `ReCam/Flights/flight-…/Renders/take-…/` | Offline frames, index and optional `ReCam.mp4`. Audio stays in the flight folder. |

Since 1.0.0, setup checks `Screenshots/ReCam/` for `take-*` directories with `frames.tsv` and `Flights/flight-*` directories with `flight.bin`. Only recognized recordings with free destinations move. Conflicts, skipped recordings and unrelated screenshots remain in place.

## EasyPause and reshoots

In flight or map view, press **Pause / Break** or the leftmost toolbar pause button to freeze physics and flight controls while keeping camera and interface access. Press again or click the gold play button to resume.

Open the round pause launcher icon to change the shortcut. Ctrl, Alt and Shift can be combined. Esc cancels and Reset restores Pause. F2, F5 and F9 are reserved. The shortcut works with the interface hidden.

Settings live in `GameData/ReCam/PluginData/EasyPause.cfg` with fallback to `GameData/EasyPause/PluginData/Settings.cfg`. Standalone EasyPause takes over shortcuts and settings when present. During a [reshoot](flight-data.md), KSP pauses live flight and the toolbar controls recorded playback. The integrated shortcut controls playback too. With standalone EasyPause, use the toolbar.

## Limits and performance

- Target 15, 24, 30, 60 or 120 fps. Capture uses monotonic elapsed time and takes at most one sample per render. Rendering, readback, compression and disk throughput limit the actual rate.
- 720p and 1080p preserve aspect by height. Original size supports 3840 × 2160 and 4096 × 2160. Wide or supersampled sources use even dimensions capped around 9.44 megapixels. Upscaling cannot recover unseen detail.
- JPEG stores lossy 8-bit display colors. Motion interpolation can ghost at flames, occlusion and cuts. Disable it to hold or repeat frames by timestamp.
- Automatic compression uses half the logical processors rounded down, at least one. Manual selection allows 1–4. Buffer slots, processor count and a four-worker limit cap both modes. One writer preserves frame order.
- Asynchronous readback uses 2–4 reusable slots and skips live samples when full. Synchronous fallback can stall the main thread. Playback reads files in the background and decodes JPEG on the main thread.
- Capture stops at 8 GiB, 180000 frames, 24 hours or around 1 GiB free. The index begins with target fps, then tab-separated frame numbers and elapsed seconds. It updates per frame. Loading sorts valid entries by time.

## Offline sequences

Frame `i` has timestamp `i / source fps` and samples the track at `in point + i × speed / source fps`. SDR interpolation allows lower source rates. Offline rendering waits for free queue slots.

- SDR uses JPEG or lossless PNG. HDR uses ZIP-compressed half-float OpenEXR. Each sequence has one extension. Video playback skips EXR. Reopen the flight for new camera edits.
- Gamma projects use a half-float lookup table to convert RGB to linear using sRGB below white and Unity's 2.2 power extension above white. Linear projects preserve source values.
- The offline limit is one million frames or 24 hours. The live 8 GiB cap does not apply. Reserve 1 GiB plus a conservative frame estimate and additional space for encoding. A 4K half-float RGBA frame uses about 63 MiB before compression.
- Wait for readback and writing to finish and verify the index count before encoding. After disk or readback failure, written frames remain and you can render again from the track.

## Verification

```powershell
dotnet build Tests/Replay/ReplayTests.csproj -c Release
& .\Tests\Replay\bin\Release\net472\ReplayTests.exe
```

These tests check sampling clocks, gaps, size limits, malformed indexes and seeking. [ReplayRenderChecks](https://github.com/MangoTechKSP/ReCam/blob/main/Tests/Replay/ReplayRenderChecks.cs) covers synthetic frame orientation, timing, compression, JPEG decoding, 4K output, queue retries and offline formats.

See Unity's [AsyncGPUReadback.Request](https://docs.unity3d.com/2019.4/Documentation/ScriptReference/Rendering.AsyncGPUReadback.Request.html), [JPEG](https://docs.unity3d.com/2019.4/Documentation/ScriptReference/ImageConversion.EncodeArrayToJPG.html), [PNG](https://docs.unity3d.com/2019.4/Documentation/ScriptReference/ImageConversion.EncodeArrayToPNG.html) and [EXR](https://docs.unity3d.com/2019.4/Documentation/ScriptReference/ImageConversion.EncodeArrayToEXR.html) APIs.
