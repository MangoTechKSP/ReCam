# ReCam 0.2.4

[简体中文](README.md) · [Releases](https://github.com/MangoTechKSP/ReCam/releases) · [Documentation](docs/) · [AGPL-3.0-only](LICENSE)

ReCam adds photographic controls, TUFX profiles and editable flight replays to **Kerbal Space Program 1.12.5**. The release includes Windows, Linux and macOS shader bundles. The standalone Unity tests ran on Windows x64 with Direct3D 11. Native Linux and macOS testing is pending.

![Two camera angles at the same instant in a standalone Unity test scene](docs/StudioViews.png)

## Install

Copy the release ZIP’s `GameData/ReCam` folder into KSP’s `GameData`. Preserve `ReCam/PluginData` on updates. No other mods are required. Frame compression, interpolation and video encoding use the CPU. Devices without asynchronous GPU readback can use the slower synchronous fallback.

At the Space Center or in flight, click the blue aperture in KSP’s app launcher or press **Alt + F8**. Use **A / 文** to follow KSP’s language or select one of 12 languages, including Korean and Polish.

Add [community translations](docs/languages.md) in `GameData/ReCam/PluginData/Languages/<language-code>.tsv` (UTF-8). Each line contains a Chinese key or English label, a tab and its translation.

## Try a shot

- In **Filters**, try *ReCam Daylight* or a TUFX profile. **Check all profiles** flags missing textures and unknown fields. **Hold for original** bypasses filters while preserving lens effects.
- In external flight view, enable **Camera simulation** and open **Lens**. Switch from 85 to 200 mm to change the game camera’s projection. Choose from eight [sensor formats](docs/sensors.md), adjust focus and aperture, or enable sensor noise. Cooling reduces dark current while preserving photon noise.

![Standalone Unity test crops comparing sensor formats and ISO above, cooling and dark current below](docs/SensorViews.png)

## Record and reshoot

1. Before launch, choose **Replay → Reshoot flight → Record flight path**. After the maneuver, click **Stop and save**. **Video capture** saves only the original view, and flight continues during video playback.
2. **Preview reshoot** requests a game pause. Scrub the timeline, right-drag to orbit and scroll to change distance. Left Shift + scroll changes focal length. Set keyframes with **Add or update**, then enable **Follow keyframes**.
3. Drag the 8–2000 mm slider in Lens, the quick camera menu or the reshoot panel. Hold Shift for fine adjustment. Changing the live focal length enables the simulation when the camera is available.
4. Set IN, OUT and **Playback and export speed**. Under **Offline render**, choose **4K 120 · Full resolution** or the experimental **4K 120 · Dolby Vision 8.1** preset. Both enable **Full-quality playback**. Each frame is drawn at the target resolution, with slower playback under load to avoid skipping poses. A one-second shot at 0.25× gives a four-second, 480-frame video. For lower power use, disable full-quality playback and use the 720p preview.

Keep the files under `Screenshots/ReCam` for future edits. Silent MP4 export needs FFmpeg. [HDR10 and experimental Dolby Vision 8.1](docs/movies.md) are off by default. The latter requires ffprobe, dovi_tool and MP4Box.

Reshoots save to `Screenshots/ReCam/Flights/flight-…/Renders/take-…/ReCam.mp4` under the game root. On Linux and macOS put executable tools on PATH or in `GameData/ReCam/PluginData/Video`. The optional standalone exporter runs with `dotnet Video/ReCam.Export.dll <take-folder>` using .NET 10. In-game export does not require .NET 10.

## Compatibility and limits

| Component | What to expect |
| --- | --- |
| [TUFX profiles](docs/profiles.md) | Keep referenced textures and any required ModuleManager patches. ReCam reads profiles directly and suspends TUFX processing on affected cameras until both ReCam effects are off. |
| [ReAtmo](docs/weather.md) | Optional sun flare integration. Automatic lens droplets require accessible cloud data. |
| Camera Tools | ReCam yields live framing while Camera Tools is active. Stop its camera motion before reshooting. |
| KSP Replay and other replay mods | Use one pause or replay controller at a time. ReCam reads its own recordings only. |

[Reshoots](docs/flight-data.md) reconstruct motion from sampled poses and use the currently loaded scenery. Keep the original parts and celestial bodies installed. Plumes are approximate, and particles and weather can change.

## Optional AI direction

[Manual camera paths](docs/director.md), interpolation and upscaling run locally. For AI suggestions, set `RECAM_AI_KEY` and optionally `RECAM_AI_URL` and `RECAM_AI_MODEL`. Only the default OpenAI endpoint can fall back to `OPENAI_API_KEY`.

Sending a request shares your text, reference keyframes and up to six prior exchanges with the selected provider. Previews stay local unless attached for that message. API charges may apply. ReCam validates numeric keyframes and never runs generated code.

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
