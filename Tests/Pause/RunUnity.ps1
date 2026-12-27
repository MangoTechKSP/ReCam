param([string]$Unity=$env:UNITY_EDITOR,[string]$PreviewVersion)
$ErrorActionPreference='Stop'
if (!$Unity -or !(Test-Path -LiteralPath $Unity -PathType Leaf)) { throw 'Specify -Unity with the Unity 2019.4.18f1 editor executable.' }
$root=(Resolve-Path -LiteralPath "$PSScriptRoot\..\..").Path
$output=Join-Path $root 'build\PauseTests'
$project=Join-Path $output 'UnityProject'
New-Item -ItemType Directory -Force -Path "$output\Standalone" | Out-Null
Set-Content -LiteralPath "$output\Standalone\Fixture.cs" -Value 'namespace EasyPause { public sealed class Flight { } }' -Encoding ascii
& "$env:WINDIR\Microsoft.NET\Framework\v4.0.30319\csc.exe" /nologo /target:library "/out:$output\Standalone\EasyPause.dll" "$output\Standalone\Fixture.cs"
if ($LASTEXITCODE) { throw 'Standalone fixture build failed.' }
New-Item -ItemType Directory -Force -Path "$project\Assets\Toolbar","$project\Packages","$project\ProjectSettings" | Out-Null
Set-Content -LiteralPath "$project\ProjectSettings\ProjectVersion.txt" -Value 'm_EditorVersion: 2019.4.18f1' -Encoding ascii
Set-Content -LiteralPath "$project\Packages\manifest.json" -Value '{"dependencies":{"com.unity.ugui":"1.0.0","com.unity.modules.physics":"1.0.0","com.unity.modules.imgui":"1.0.0","com.unity.modules.imageconversion":"1.0.0","com.unity.modules.screencapture":"1.0.0"}}' -Encoding ascii
Copy-Item -Path "$root\Source\ReCam\Pause\*.cs","$PSScriptRoot\UnityCheck.cs","$PSScriptRoot\FlightStubs.cs" -Destination "$project\Assets" -Force
Copy-Item -LiteralPath "$root\Source\ReCam\Runtime\StockScreenshots.cs","$PSScriptRoot\ScreenShot.cs" -Destination "$project\Assets" -Force
Copy-Item -LiteralPath "$root\Source\ReCam\Runtime\SceneLifetime.cs","$PSScriptRoot\ReCamScene.cs" -Destination "$project\Assets" -Force
Set-Content -LiteralPath "$project\Assets\Toolbar\ReCam.asmdef" -Value '{"name":"ReCam"}' -Encoding ascii
Copy-Item -Path "$root\Source\ReCam\Toolbar\Toolbar*.cs","$PSScriptRoot\ToolbarProbe.cs" -Destination "$project\Assets\Toolbar" -Force
$hasPanel=Test-Path -LiteralPath "$root\Source\ReCam\Runtime\RoundedSkin.cs"
if ($hasPanel) {
    Copy-Item -LiteralPath "$root\Source\ReCam\Runtime\RoundedSkin.cs","$root\Source\ReCam\Toolbar\PanelStyles.cs","$root\Source\ReCam\Toolbar\FocalSlider.cs" -Destination "$project\Assets" -Force
    $fixture=Get-Content -LiteralPath "$PSScriptRoot\UnityCheck.cs" -Raw -Encoding utf8
    if (!$PreviewVersion) { $PreviewVersion=([xml](Get-Content -LiteralPath "$root\Source\ReCam\ReCam.csproj" -Raw)).Project.PropertyGroup.Version }
    if ($PreviewVersion -notmatch '^[0-9]+(\.[0-9]+){2,3}([-+][A-Za-z0-9.-]+)?$') { throw 'Invalid preview version.' }
    $fixture=$fixture.Replace('__RECAM_VERSION__',$PreviewVersion)
    Set-Content -LiteralPath "$project\Assets\UnityCheck.cs" -Value ("#define RECAM_PANEL_TEST"+[Environment]::NewLine+$fixture) -Encoding utf8
}

$log=Join-Path $output 'unity.log'
$options=@('-batchmode','-quit','-force-d3d11','-projectPath',('"{0}"' -f $project),'-logFile',('"{0}"' -f $log),'-executeMethod','ReCam.PauseSupport.UnityCheck.Build')
$process=Start-Process -FilePath $Unity -ArgumentList $options -PassThru -WindowStyle Hidden
if (!$process.WaitForExit(180000)) { $process.Kill(); throw "Unity timed out. Inspect $log" }
Select-String -LiteralPath $log -Pattern 'error CS|Exception:|Batchmode quit' | ForEach-Object Line
if ($process.ExitCode -ne 0 -or (Select-String -LiteralPath $log -Pattern 'error CS\d+' -Quiet)) { throw "Unity build failed. Inspect $log" }

$log=Join-Path $output 'player.log'
$options=@('-force-d3d11','-screen-width','690','-screen-height','510','-screen-fullscreen','0','-logFile',('"{0}"' -f $log))
$start=Get-Date
$process=Start-Process -FilePath "$output\Check\UnityCheck.exe" -ArgumentList $options -PassThru -WindowStyle Hidden
if (!$process.WaitForExit(45000)) { $process.Kill(); throw "Test player timed out. Inspect $log" }
Select-String -LiteralPath $log -Pattern '\[PauseTest\]|Exception:|Error:' | ForEach-Object Line
if ($process.ExitCode -ne 0 -or !(Select-String -LiteralPath $log -SimpleMatch '[PauseTest] PASS' -Quiet) -or
    !(Select-String -LiteralPath $log -SimpleMatch '[PauseTest] Single toolbar' -Quiet) -or
    (Select-String -LiteralPath $log -Pattern 'Exception:|Error:|Failed to capture' -Quiet)) { throw "Pause test failed. Inspect $log" }
$previews=@('Running','Paused','HighQuality')
if ($hasPanel) { $previews+='Panel' }
foreach ($state in $previews) {
    if ((Get-Item -LiteralPath "$output\Check\$state.png").LastWriteTime -lt $start) { throw "Missing $state preview" }
}
