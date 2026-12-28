# Release and CKAN checks

The [ReCam indexing request](https://github.com/KSP-CKAN/NetKAN/pull/12120) depends on [ReAtmo](https://github.com/KSP-CKAN/NetKAN/pull/12087). The NetKAN metadata contribution is available under CC0 for inclusion in the CKAN index. ReCam itself uses AGPL-3.0-only.

Build on Windows with PowerShell 7, a Unity 2019.4.18f1 editor with desktop build support, and a KSP 1.12.5 installation containing ReAtmo. These checks use a separate Unity project. KSP stays closed.

```powershell
$Unity = Read-Host 'Path to Unity.exe'
$Ksp = Read-Host 'KSP installation folder'
.\Tests\Pause\RunUnity.ps1 -Unity $Unity
.\Tests\AudioUnity\Run.ps1 -Unity $Unity
.\Tools\Release.ps1 -PackageOnly -Unity $Unity -Ksp $Ksp
python .\Distribution\build-ckan.py .\ReCam-1.0.6.zip
```

The [metadata builder](build-ckan.py) needs Python 3 and PyYAML. It checks ZIP paths and contents, limits the CKAN install to `GameData/ReCam`, and records the package size and SHA-256 digest. Upload the ZIP and the resulting `.ckan` file under the matching `v1.0.6` GitHub release tag. The [NetKAN recipe](ReCam.netkan) selects the ZIP asset and declares the [ReAtmo](https://github.com/MangoTechKSP/ReAtmo) dependency. Keep the same dependency in the KSP assembly attributes.

The pause fixture runs Unity physics with simulated KSP events and checks shortcut routing, scene cleanup, UI rendering and standalone EasyPause detection. The audio fixture uses synthetic stereo samples and mutes its own player. Neither fixture measures in-game performance. The release checks also cover profile parsing, GPU rendering, camera moves, ordered frame compression, audio timing and video export.

The standalone exporter and documentation live outside GameData. To use those files with a CKAN installation, download the matching ZIP from [Releases](https://github.com/MangoTechKSP/ReCam/releases). See the [video guide](../docs/movies.md) for external encoder requirements.
