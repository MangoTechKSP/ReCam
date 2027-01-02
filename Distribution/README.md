# Release and CKAN checks

The [ReCam indexing request](https://github.com/KSP-CKAN/NetKAN/pull/12120) declares [ReAtmo](https://github.com/KSP-CKAN/NetKAN/blob/master/NetKAN/ReAtmo.netkan) as its required dependency. The NetKAN metadata contribution is available under CC0 for inclusion in the CKAN index. ReCam itself uses AGPL-3.0-only.

Build on Windows with PowerShell 7, a Unity 2019.4.18f1 editor with desktop build support, and a KSP 1.12.5 installation containing ReAtmo. These checks use a separate Unity project. KSP stays closed.

```powershell
$Unity = Read-Host 'Path to Unity.exe'
$Ksp = Read-Host 'KSP installation folder'
.\Tests\Pause\RunUnity.ps1 -Unity $Unity
.\Tests\AudioUnity\Run.ps1 -Unity $Unity
.\Tools\Release.ps1 -PackageOnly -Unity $Unity -Ksp $Ksp
python .\Distribution\build-ckan.py .\ReCam-1.1.1.zip
```

The [metadata builder](build-ckan.py) needs Python 3 and PyYAML. It checks ZIP paths and contents, limits the CKAN install to `GameData/ReCam`, and records the package size and SHA-256 digest. Upload the ZIP and the resulting `.ckan` file under the matching `v1.1.1` GitHub release tag. Keep one ZIP asset per release so the [NetKAN recipe](ReCam.netkan) can identify it. Keep the [ReAtmo](https://github.com/MangoTechKSP/ReAtmo) dependency in both the recipe and the KSP assembly attributes.

The pause fixture runs Unity physics with simulated KSP events and checks shortcut routing, scene cleanup, UI rendering and standalone EasyPause detection. The audio fixture uses synthetic stereo samples and mutes its own player. Neither fixture measures in-game performance. The release checks also cover profile parsing, GPU rendering, camera moves, ordered frame compression, audio timing and video export.

For a hidden player with no backbuffer updates, run `.\Tests\Pause\RunUnity.ps1 -Unity $Unity -Offscreen`. This mode renders a camera into a texture and checks the supersized PNG color, dimensions and return to native resolution. It also checks handler replacement and restoration of external multipliers. Use the standard run on a machine with a working backbuffer to test UI previews and Unity's own `ScreenCapture` sampling.

The release ZIP has one top-level directory, `GameData/`. It contains the plugin, default profiles and three platform shader bundles. Documentation and the optional standalone exporter source are available in this repository. See the [video guide](../docs/movies.md) for external encoder requirements.
