param([string]$Unity)
$ErrorActionPreference='Stop'
$root=(Resolve-Path "$PSScriptRoot\..\..").Path
$probe=Join-Path $root 'build\AudioCheck'
if(!$Unity) { $Unity=Join-Path $root 'build\multiplatform\Editor\Unity.exe' }
New-Item -ItemType Directory -Force -Path "$probe\Assets\Editor","$probe\Packages","$probe\ProjectSettings" | Out-Null
Set-Content "$probe\ProjectSettings\ProjectVersion.txt" 'm_EditorVersion: 2019.4.18f1c1' -Encoding Ascii
Set-Content "$probe\Packages\manifest.json" '{"dependencies":{"com.unity.modules.audio":"1.0.0"}}' -Encoding Ascii
Copy-Item "$root\Source\ReCam\Audio\*.cs","$root\Source\ReCam\Studio\PreviewAudio.cs","$PSScriptRoot\AudioProbe.cs" -Destination "$probe\Assets" -Force
Copy-Item "$PSScriptRoot\BuildAudioProbe.cs" -Destination "$probe\Assets\Editor" -Force
$editor=Start-Process -FilePath $Unity -WorkingDirectory $probe -WindowStyle Hidden -PassThru -ArgumentList @(
    '-batchmode','-nographics','-quit','-projectPath',('"{0}"' -f $probe),'-logFile',('"{0}\build.log"' -f $probe),'-executeMethod','BuildAudioProbe.Run')
$editor.WaitForExit()
if($editor.ExitCode) { throw "Build failed, see $probe\build.log" }
$player=Start-Process -FilePath "$probe\Player\AudioCheck.exe" -WorkingDirectory $probe -WindowStyle Hidden -PassThru -ArgumentList @(
    '-batchmode','-nographics','-logFile',('"{0}\probe.log"' -f $probe))
$player.WaitForExit()
Select-String -Path "$probe\probe.log" -Pattern '\[AudioCheck\]' | ForEach-Object Line
if($player.ExitCode -or !(Select-String -Path "$probe\probe.log" -SimpleMatch '[AudioCheck] PASS' -Quiet)) { throw 'Audio probe failed' }
