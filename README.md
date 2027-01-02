# ReCam 1.1.2

[Releases](https://github.com/MangoTechKSP/ReCam/releases) · [Documentation](docs/) · [AGPL-3.0-only](LICENSE)

ReCam adds photographic controls, TUFX profiles and editable flight replays to **Kerbal Space Program 1.12.5**. The release includes Windows, Linux and macOS shader bundles. The Unity test suite targets Direct3D 11 on Windows. Native Linux and macOS testing is pending.

![Two camera angles at the same instant in a standalone Unity test scene](docs/StudioViews.png)

## Install

Install [ReAtmo](https://github.com/MangoTechKSP/ReAtmo/releases/latest) first. Check its [compatibility table](https://github.com/MangoTechKSP/ReAtmo#compatibility), especially if you use Scatterer or EVE. Copy the ReCam release ZIP’s `GameData/ReCam` folder into KSP’s `GameData`. Preserve `GameData/ReCam/PluginData` on updates. CKAN can resolve the required dependency once both mods are indexed. See the [metadata and verification steps](Distribution/README.md). Frame compression, interpolation and video encoding use the CPU. Devices without asynchronous GPU readback can use the slower synchronous fallback.

At the Space Center or in flight, click the blue aperture in KSP’s app launcher or press **Alt + F8**. English is the default. Use **Settings** to follow KSP’s language or select one of 12 languages, including Korean and Polish.

Hold **Shift** while dragging a numeric slider for one-tenth sensitivity. Click **↺** beside a slider to reset that setting. The reset beside the in and out points restores the entire flight range.

Add [community translations](docs/languages.md) in `GameData/ReCam/PluginData/Languages/<language-code>.tsv` (UTF-8). Each line contains a Chinese key or English label, a tab and its translation.

## Start shooting

Press **Alt + F8** to open ReCam. The **Home** tab has four shortcuts. Use **Settings** beside the version to change the interface language.

- **Photo mode** pauses external flight. Press **Alt + P** or choose the aperture icon on the top bar. Move with **WASD**, descend or climb with **Q/E**, right-drag to look around and scroll or drag the left scale to change the lens between 8 and 2000 mm. Use **Camera settings** for exposure and focus. **Space** saves a clean PNG at the rendered camera resolution under `ReCam/Photos/`. **Esc** restores the previous view and pause state.
- **Video capture** records the current angle. Select **Start recording**, then **Stop and export MP4**. **Play from start** reviews the take while live flight continues. Look in `ReCam/take-…/` for the video.
- **Reshoot flight** records the flight path so you can choose a new camera angle later. Record before the maneuver, stop and save, then select **Preview reshoot**. The [recording guide](docs/recording-quickstart.md) covers camera movement, slow motion and offline rendering at 4K and 120 fps.
- **Shot editor** opens a one-minute example. Press **Play and record** to film it, or [edit the blocks or script](docs/shot-program.md) first. The editor runs locally and replaces the previous chat panel. **Motion** also has a recording button and defaults to a 30-second move.

## Try a shot

- In **Filters**, try [ReCam Soft Gold](docs/profiles.md#recam-soft-gold) for a low sun, *ReCam Daylight* for midday or a TUFX profile. **Check all profiles** flags missing textures and unknown fields. **Hold for original** bypasses filters while preserving lens effects.
- In external flight view, enable **Camera simulation** and open **Lens**. Switch from 85 to 200 mm to change the game camera’s projection. Choose from eight [sensor formats](docs/sensors.md), adjust focus and aperture, and monitor light, linear gain and relative noise at 18% gray. New and reset lenses start with manual exposure and sensor noise enabled. Older configurations keep saved switches. At fixed ISO and shutter, opening from f/5.6 to f/2.8 quadruples light and linear brightness. Automatic compensation holds brightness while reduced light still increases relative noise. Cooling reduces dark current while preserving photon noise.

![Standalone Unity test crops comparing sensor formats and ISO above, cooling and dark current below](docs/SensorViews.png)

In flight and at the space center, an HDR camera can produce horizontal streaks, soft halos and colored lens reflections from compact light sources. Open **Alt + F8 → Lens → HDR lens flares** to tune them. Raise **Brightness threshold** to isolate the strongest lights. Set all three effect strengths to zero to skip this stage. Ordinary highlights do not produce starbursts. Solar rays and dedicated engine flares keep their own rendering paths. See [lens behavior and compatibility](docs/optics.md#hdr-lens-flares).

### Live camera response

Enable **Camera simulation** and open **Lens → Camera response (s)**. Each control sets the time to complete 90% of a change. Set any time to **0** for an immediate response. Use the reset button beside a slider to restore its default.

| Control | Default | Range | Effect |
| --- | --- | --- | --- |
| Autofocus | 0.20 s | 0–3 s | Follow the active vessel in optical power. Enable depth of field and set focus distance to 0. Manual distances take effect immediately. |
| Into bright light | 0.35 s | 0–5 s | Recover from a sudden increase in brightness, such as leaving a shadow. |
| Into darkness | 0.90 s | 0–5 s | Recover more gradually when entering shadow. |

The scene meter samples the image before lens gain and noise. A light change briefly compensates by up to 1.25 stops, then returns to your chosen exposure. The photo viewfinder can hold a correction on bright scenes when Auto exposure is enabled. SDR lens output rolls off intense highlights while preserving midtones, and HDR exports retain their range. Progressive auto-exposure profiles use the same times with their own exposure target. Fixed profiles retain their fixed response. The first frame starts settled. The controls apply to live camera simulation, including drone view. Offline reshoots keep their own focus and exposure settings.

![Lens controls for focal length, sensor size and focus](docs/LensControls.svg)

For detailed settings, see [optics](docs/optics.md), [color grading](docs/color.md), [depth and antialiasing](docs/spatial.md) and the [camera API](docs/camera-api.md).

## Flight camera

Open the **camera icon** on the flight toolbar to switch between **External**, **Cockpit** and **Drone**. The circular lens icon still opens the lens controls. The camera button works without ReCivil or ReVehicles, even with all optional tabs hidden. A new flight starts in external view. ReCam respects later camera changes made by KSP.

| View | Controls |
| --- | --- |
| External | Use KSP's standard flight camera and vehicle controls. |
| Cockpit | Enter the ReVehicles captain's seat when supported, or use stock IVA on a crewed craft with an available interior. |
| Drone | Move with WASD, descend with Q and climb with E. Drag with the right mouse button to look around. Move the pointer off the controls before flying. |

Set **Speed** from 1 to 500 m/s. **Follow craft** keeps the vessel centered and moves with it. Right-drag to orbit. Turn tracking off to hold a position relative to the surface. Changes to speed and tracking are saved. Drone mode itself is temporary.

**Flight continues in drone mode.** Manual vehicle inputs, action groups and staging are locked. ReCam does not fly the vessel for you. Press **Esc** or select **External** to release control. Changing vessels, switching to the map or IVA, losing focus or leaving flight also releases the drone. This live camera is independent of [reshoot cameras](docs/flight-data.md).

## Cockpit view

Enter IVA or the internal view and choose a preset under **Filters**. ReCam remembers the selection separately from external flight. KSP keeps control of cockpit zoom and head movement. The filter runs once on the cockpit and the scenery visible through its windows. TAA switches to SMAA in this view. [Depth and motion effects](docs/spatial.md) resume when you return to external flight.

You can switch between the cockpit and external flight during a video or flight recording. Start a flight recording in external view. You can stop and save it from either view. Video captures the view you saw, while a flight recording stores the vessel trajectory for external shots.

## ReVehicles shortcuts

When a compatible ReVehicles aircraft is active, the top bar adds a plane for **Aircraft controls** and a book for **Aircraft tutorial**, just before Settings. The buttons disappear in map view and during playback. You can still use the aircraft's own controls without ReCam.

The ReVehicles cabin uses its own camera. ReCam leaves its zoom, movement and instruments to ReVehicles and stops directed camera moves when you enter. Video capture records the underlying game camera and excludes the cabin overlay. See the [optional integration API](docs/vehicles.md).

## Camera move shortcuts

| Where | F6 | F7 |
| --- | --- | --- |
| External flight view | Play or stop the current [Motion path](docs/director.md) | Pause or resume the move |
| **Preview reshoot** | Start recording a camera move or finish and save it | Pause or resume playback, including during a take |

The shortcuts work with the interface hidden. Use the keys without modifiers. If you assigned either key to built-in EasyPause, that binding takes priority.

In **Motion**, enter **Duration s** (0.5–300 seconds) and choose **Apply path** or press **F6** to play. ReCam scales the timing of the current path, including imported keyframes, while preserving the framing and zoom.

## High-resolution screenshots

Open **Alt + F8 → Settings** or the toolbar gear and enable **High-resolution screenshots (default F1)**. This is off by default. The panel shows the estimated PNG size. Use KSP's screenshot binding, including any remap. Press F2 first for a clean view. KSP keeps its normal numbering in the game's `Screenshots` folder.

ReCam selects an integer multiplier from recent frame times, VRAM and texture limits. It targets about 0.5 seconds of rendering. PNG compression and disk writes take additional time. With enough headroom, 1080p at 4× or 1440p at 3× produces a 7680×4320 PNG. Existing higher multipliers take priority. Disabling the option restores the previous setting. Normal frames and video settings are unchanged. Capturing an existing flat video cannot recover extra scene detail.

## Record and reshoot

1. Before launch, choose **Replay → Reshoot flight → Record flight path**. After the maneuver, click **Stop and save**. **Video capture** saves only the original view, and flight continues during video playback.
2. **Preview reshoot** waits for KSP to pause live flight. Set the in and out points and **Playback and export speed**. Right-drag to orbit, scroll to change distance and use Shift + scroll for focal length. In **Drone**, hold the right mouse button outside the panel, fly with WASD and use Q to descend or E to climb. In Drone and forward views, scrolling alone changes focal length.
3. Set **Move duration (s)** in seconds of finished video. ReCam keeps the in point and adjusts the out point. At 0.25×, an 8-second move uses 2 seconds of flight. Press **F6** or select **Record camera move**. Use **F7** to pause and reframe. Reaching the out point, pressing **F6** again or pressing **Esc** saves the move in `CameraTakes/`. **Discard take** restores the previous camera. Open **Camera takes** to reuse a saved move. To animate manually, set keyframes with **Add or update**, enable **Follow keyframes** and click **Save camera setup** to write `camera.csv`.
4. Under **Offline render**, choose **4K 120 · Full resolution** to render SDR. For experimental Dolby Vision, click **Render in Dolby Vision** to select the 4K120 HDR preset, review the disk estimate, then click **Export MP4 / Dolby Vision 8.1**. Both presets enable **Full-quality playback**. Preview slows down under load to avoid skipping poses. At 120 fps, a one-second shot at 0.25× yields four seconds and 480 frames. Turn full-quality playback off for a lighter preview up to 720p.

The Lens panel, quick camera menu and reshoot panel all offer 8–2000 mm controls. Adjusting live focal length enables camera simulation when the camera is available. Outside camera recording, press Esc to leave the preview. Stay in flight until export finishes or cancel the export in the panel.

## Recordings and audio

Keep complete recording folders under **`ReCam/` in the KSP installation directory**. This folder is separate from the plugin in `GameData/ReCam/`.

| Contents | Location relative to KSP |
| --- | --- |
| Video capture, frame index and MP4 | `ReCam/take-…/` |
| Flight track, camera takes and edits | `ReCam/Flights/flight-…/` |
| Reshoot frames and finished video | `ReCam/Flights/flight-…/Renders/take-…/ReCam.mp4` |

On upgrade, ReCam moves recognized recordings from `Screenshots/ReCam/`, including flight folders under `Flights/`, if their destinations are free. Conflicting folders, unrecognized screenshots and folders skipped during migration stay in place. Back up the whole take, including its source frames or flight data.

**Replay → Record game audio** is on by default for both modes. ReCam saves the game mix in `audio.wav` beside `frames.tsv` or `flight.bin`. The microphone is never used. Older clips without a WAV remain silent. In-game playback changes pitch with speed. Export keeps the original pitch and trims or pads the audio to fit the video. A new camera angle reuses the recorded mix.

Under **Replay → CPU compression threads**, choose automatic or 1–4 workers. The frame buffer and logical processor count limit parallelism. A single writer saves frames and the index. This setting does not change FFmpeg's encoder threads.

MP4 export requires FFmpeg. Audio uses 48 kHz stereo AAC. [HDR10 and experimental Dolby Vision 8.1](docs/movies.md) are off by default. Dolby Vision also requires ffprobe, dovi_tool and MP4Box. On Linux and macOS, install native executables on PATH or in `GameData/ReCam/PluginData/Video`.

The release ZIP contains only the mod under `GameData/ReCam`. To build the optional standalone exporter from this repository with .NET 10, run `dotnet build Tools/Video/ReCam.Export.csproj -c Release -p:Portable=true -o Video`. The standalone exporter accepts a folder containing `frames.tsv` and looks for `audio.wav` there. Use `--no-audio` to mute it. For a reshoot sequence, supply the flight's WAV, source in point in seconds and playback speed (0.05–5). These options retime only the audio. The rendered frames already include the camera edit.

```sh
dotnet Video/ReCam.Export.dll "ReCam/take-example" --4k --fps 120
dotnet Video/ReCam.Export.dll "ReCam/Flights/flight-example/Renders/take-example" --audio "ReCam/Flights/flight-example/audio.wav" --audio-start 2.5 --audio-speed 0.5
```

These examples use .NET 10. On Windows, build `Video/ReCam.Export.exe` with `dotnet build Tools/Video/ReCam.Export.csproj -c Release -o Video`. In-game export does not require .NET 10. The CLI encodes an existing sequence and cannot reconstruct a new camera angle from `flight.bin`.

## Toolbar and EasyPause

Repeated editor loads keep a single toolbar at the selected height. Click a toolbar icon again to hide its panel. Open the gear or **Alt + F8 → Settings** and use **Line offset from top (px)** at the top of settings. Slide left to raise the guide or right to lower it. Hold Shift for fine adjustment or click ↺ to restore **216 pixels**. With settings open you can also drag the center triangle vertically. The guide starts at 32 pixels and stops where the quick camera controls still fit. The marker, hit area and buttons move together. Hint area height controls how early the guide appears.

![Toolbar position in a standalone Unity render](docs/Toolbar.png)

EasyPause is built in. In flight or flight map view, press **Pause / Break** to freeze physics and flight controls while keeping the camera and UI active. Press it again to resume. The leftmost **Ⅱ** and gold **▷** on the flight toolbar do the same. During a reshoot this button controls recorded playback while live flight stays paused. The built-in shortcut also controls playback there.

The round pause icon in KSP’s app launcher opens shortcut and language settings. Preferences are saved in `GameData/ReCam/PluginData/EasyPause.cfg`. If that file is missing, ReCam reads an existing `GameData/EasyPause/PluginData/Settings.cfg`. When the standalone EasyPause assembly is loaded, it handles shortcuts and settings instead. Use the toolbar to pause or resume a reshoot in that setup.

[Video playback and EasyPause controls](docs/replay.md) cover shortcuts, recording limits and migration.

## Compatibility and limits

| Component | What to expect |
| --- | --- |
| VAB and SPH | ReCam filters use SDR in both editors to avoid black outlines and hangar details showing through opaque parts. The saved HDR setting still applies in other scenes. |
| [TUFX profiles](docs/profiles.md) | Keep referenced textures and any required ModuleManager patches. ReCam reads profiles directly and suspends TUFX processing on affected cameras until both ReCam effects are off. |
| [ReAtmo](docs/weather.md) | Required for ReCam. Automatic lens droplets require accessible cloud data. |
| Camera Tools | ReCam yields live framing while Camera Tools is active. Stop its camera motion before reshooting. |
| KSP Replay and other replay mods | Use one pause or replay controller at a time. ReCam reads its own recordings only. |

[Reshoots](docs/flight-data.md) reconstruct motion from sampled poses and use the currently loaded scenery. Keep the original parts and celestial bodies installed. Plumes are approximate, and particles and weather can change.

## License

ReCam's original code, shaders and documentation are available under [GNU AGPL version 3 only](LICENSE) (`AGPL-3.0-only`). KSP, Unity, third-party mods, texture packs and external encoders retain their own licenses. [Source and build scripts](https://github.com/MangoTechKSP/ReCam) are available on GitHub.

## Build and verification

Use a .NET SDK, .NET Framework 4.7.2 reference assemblies, KSP 1.12.5 and Unity 2019.4.18f1. Full integration checks use ReAtmo and local TUFX samples.

```powershell
$KspRoot = Read-Host 'KSP installation folder'
$UnityExe = Read-Host 'Path to Unity.exe'
.\Tools\Release.ps1 -PackageOnly -Ksp $KspRoot -Unity $UnityExe
```

The script downloads FFmpeg if needed, runs tests and packages the mod. Omitting `-PackageOnly` also deploys to the specified KSP installation. Rendering and export tests use standalone Unity scenes and KSP assemblies without launching the game. Live performance, mod interactions and pixel-level TUFX parity remain unverified.
