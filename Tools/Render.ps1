param([string]$Unity = 'E:\MangoTech\unity\2019.4.18f1\Editor\Unity.exe',
      [string]$Ksp = 'E:\SteamLibrary\steamapps\common\Kerbal Space Program')
$ErrorActionPreference='Stop'
$root = Split-Path -Parent $PSScriptRoot
$project = Join-Path $root 'UnityProject'
$log = Join-Path $root 'build\unity.log'
$copy = Join-Path $project 'Assets\ReCam\Editor\RuntimeCopy'
New-Item -ItemType Directory -Force -Path $copy,(Join-Path $root 'build') | Out-Null
# Retire generated copies from workspaces that built older releases.
foreach ($old in 'HighlightGlints.cs','GlintRenderChecks.cs','ShotChat.cs') {
    foreach ($name in $old,"$old.meta") {
        $file=Join-Path $copy $name
        if (Test-Path -LiteralPath $file) { Remove-Item -LiteralPath $file }
    }
}
foreach ($part in 'Profiles','Color','Spatial','Toolbar') {
    Get-ChildItem -Path "$root\Source\ReCam\$part\*.cs" -Exclude 'ProfileLoader.cs' | Copy-Item -Destination $copy -Force
}
Copy-Item -LiteralPath "$root\Source\ReCam\Optics\CameraSettings.cs" -Destination $copy -Force
Copy-Item -LiteralPath "$root\Source\ReCam\Runtime\CockpitView.cs" -Destination $copy -Force
Copy-Item -LiteralPath "$root\Source\ReCam\Runtime\CameraOverrides.cs" -Destination $copy -Force
Copy-Item -LiteralPath "$root\Source\ReCam\Director\DroneMotion.cs" -Destination $copy -Force
Copy-Item -LiteralPath "$root\Source\ReCam\Optics\LensSampling.cs" -Destination $copy -Force
Copy-Item -LiteralPath "$root\Source\ReCam\Optics\SensorNoiseModel.cs" -Destination $copy -Force
foreach ($file in 'Runtime\CameraApi.cs','Runtime\ProfileCheck.cs','Runtime\TextureSource.cs','Optics\CameraStack.cs','Optics\WaterfallSupport.cs','Studio\EditTrack.cs','Studio\TakeSession.cs','Studio\PreviewAudio.cs','Studio\StudioCamera.cs','FlightReplay\FlightHud.cs','FlightReplay\ReplayPlumes.cs') {
    Copy-Item -LiteralPath "$root\Source\ReCam\$file" -Destination $copy -Force
}
Get-ChildItem -Path "$root\Tests\*\Editor\*RenderChecks.cs" | Copy-Item -Destination $copy -Force
foreach ($file in 'Replay\ReplayClip.cs','Replay\ReplayRecorder.cs','Runtime\PhotoCapture.cs','Director\ShotPath.cs','Weather\DropletField.cs') {
    Copy-Item -LiteralPath "$root\Source\ReCam\$file" -Destination $copy -Force
}
Copy-Item -LiteralPath "$root\Tests\Replay\ReplayRenderChecks.cs" -Destination $copy -Force
if(Test-Path -LiteralPath "$Ksp\GameData\TUFX\Textures") {
    Get-ChildItem -LiteralPath "$Ksp\GameData\TUFX\Textures" -File | Where-Object {
        $_.Extension -in '.tga','.png','.dds','.jpg'
    } | Copy-Item -Destination $copy -Force
}
$argsForEditor = @('-batchmode','-quit','-force-d3d11','-projectPath',('"{0}"' -f $project),'-logFile',('"{0}"' -f $log),'-executeMethod','ReCam.EditorTools.ReCamBuild.Run')
$p = Start-Process -FilePath $Unity -ArgumentList $argsForEditor -PassThru -WindowStyle Hidden
$p.WaitForExit()
Select-String -LiteralPath $log -Pattern '\[ReCamTest\]|error CS|Shader (error|warning)|Exception:|Batchmode quit' | ForEach-Object Line
if ($p.ExitCode -ne 0 -or !(Select-String -LiteralPath $log -Pattern '\[ReCamTest\] Bundle OK' -Quiet) -or (Select-String -LiteralPath $log -Pattern 'Shader error|error CS\d+' -Quiet)) {
    throw "Unity build or test failed. Inspect $log"
}
