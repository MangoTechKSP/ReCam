# Builds and deploys only ReCam's files. Never launches KSP.
[CmdletBinding()]
param(
    [string]$Ksp='E:\SteamLibrary\steamapps\common\Kerbal Space Program',
    [string]$Unity='E:\MangoTech\unity\2019.4.18f1\Editor\Unity.exe',
    [string]$ExtraProfiles='E:\Kerbal Space Program',
    [switch]$PackageOnly
)
$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot -Parent
if (!$PSBoundParameters.ContainsKey('Unity') -and (Test-Path "$root\build\multiplatform\Editor\Unity.exe")) {
    $Unity="$root\build\multiplatform\Editor\Unity.exe"
}
if (Test-Path -LiteralPath 'D:\MangoTech-Backups\ReCam') { & "$PSScriptRoot\Backup.ps1" }
$build=Join-Path $root 'build'
$version=([xml](Get-Content -Raw "$root\Source\ReCam\ReCam.csproj")).Project.PropertyGroup.Version
if (([xml](Get-Content -Raw "$PSScriptRoot\Video\ReCam.Export.csproj")).Project.PropertyGroup.Version -ne $version) { throw 'Exporter and plugin versions differ' }
if (!(Select-String -SimpleMatch "ReCam    /    $version" -Quiet -LiteralPath "$root\Source\ReCam\Runtime\Panel.cs")) { throw 'Panel version differs' }
New-Item -ItemType Directory -Path $build -Force | Out-Null
if (!(Test-Path -LiteralPath "$Ksp\KSP_x64_Data\Managed\Assembly-CSharp.dll")) {throw 'Invalid KSP path.'}
function Build-ReCamTarget([string]$file) {
    & dotnet build $file -c Release "-p:KspRoot=$Ksp" --nologo -v:q
    if ($LASTEXITCODE -ne 0) { throw "Build failed for $file" }
}
function Invoke-ReCamTest([string]$folder, [string]$name, [string[]]$parameters) {
    Build-ReCamTarget "$root\Tests\$folder\$name.csproj"
    & "$root\Tests\$folder\bin\Release\net472\$name.exe" @parameters
    if ($LASTEXITCODE -ne 0) { throw "$name failed." }
}
$tools=Join-Path $build 'VideoTools'
$keys=[Collections.Generic.HashSet[string]]::new()
Get-ChildItem "$root\Source\ReCam\Language\*.tsv" | Get-Content -Encoding UTF8 | ForEach-Object {
    $cells=$_ -split "`t"
    if ($cells.Count -ne 12 -or $cells -contains '' -or !$keys.Add($cells[0].Trim())) {throw "Invalid language row: $_"}
}
if (!$keys.Count) {throw 'Missing language rows'}
"$($keys.Count) localized strings x 12 languages"
Invoke-ReCamTest 'Language' 'LanguageTests' @($root)
if (!(Test-Path -LiteralPath "$tools\ffmpeg.exe")) {
    & "$PSScriptRoot\Video\Install-FFmpeg.ps1" -Destination $tools
}
$profiles=@($Ksp)
if ($ExtraProfiles -and (Test-Path -LiteralPath "$ExtraProfiles\GameData\ModuleManager.ConfigCache")) { $profiles+=$ExtraProfiles }
$prev=$env:RECAM_PROFILE_FIXTURES
try {
    $env:RECAM_PROFILE_FIXTURES=Join-Path $build 'profiles.tsv'
    Invoke-ReCamTest 'Profiles' 'ProfileTests' $profiles
} finally { $env:RECAM_PROFILE_FIXTURES=$prev }
Invoke-ReCamTest 'Spatial' 'SpatialTests' @()
Invoke-ReCamTest 'Optics' 'OpticsTests' @($Ksp)
Invoke-ReCamTest 'Director' 'DirectorTests' @()
Invoke-ReCamTest 'Toolbar' 'ToolbarTests' @()
Invoke-ReCamTest 'Replay' 'ReplayTests' @()
Invoke-ReCamTest 'Audio' 'AudioTests' @()
Invoke-ReCamTest 'FlightReplay' 'FlightReplayTests' @()
Invoke-ReCamTest 'Movies' 'MovieTests' @("$tools\ffmpeg.exe")
if (Test-Path "$root\Tests\Weather\WeatherTests.csproj") {
    Invoke-ReCamTest 'Weather' 'WeatherTests' @($Ksp)
}
Build-ReCamTarget "$PSScriptRoot\Video\ReCam.Export.csproj"
& dotnet build "$PSScriptRoot\Video\ReCam.Export.csproj" -c Release -p:Portable=true --nologo -v:q
if ($LASTEXITCODE -ne 0) { throw 'Portable exporter build failed.' }
Build-ReCamTarget "$root\Source\ReCam\ReCam.csproj"
& "$PSScriptRoot\Render.ps1" -Unity $Unity -Ksp $Ksp
$rows=@(Get-Content -LiteralPath "$build\profiles.tsv" | Where-Object { $_ -match '^p\t' })
foreach($mark in @("[ReCamTest] Profile frames $($rows.Count),",'[ReCamTest] Toolbar connected guide, glass, simultaneous descent and spring passed','[ReCamTest] GPU checks complete','[ReCamTest] Bundle OK 7 shaders')) {
    if(!(Select-String -LiteralPath "$build\unity.log" -Pattern $mark -SimpleMatch -Quiet)) {throw "Missing GPU test: $mark"}
}
$sample=Get-Content -LiteralPath "$build\request-test.json" -Raw -Encoding UTF8 | ConvertFrom-Json
foreach ($mark in 'Panel switches','Transparent projection','Replay plumes','CameraApi projection 8-2000mm','Studio trim, keyed framing','Paused preview cache 600 requests','Studio shots share one trajectory','Offline gamma to linear EXR','Flight HUD SDR + HDR',
    'Free take','Preview audio','Ordered CPU frames','Full playback','Sync fallback PNG','Sync fallback linear EXR','ISO 25-12800 linear HDR gain, 20 exposures passed','Focus trim, depth-gated heat, shutter and vacuum passed','Manual focus with replay depth and air disabled passed',
    'Sensor gates at fixed 16 mm lens','Sensor GPU 8 formats, seed, alpha, HDR, sRGB and cooling passed','Sensor gate 144 projections',
    'Aperture manual and compensated light, noise and gamma passed',
    'IVA camera selection, recording transitions, SMAA fallback and depth ownership passed',
    'Aircraft panel, tutorial, pause and settings coexist',
    'Flight views, optional controls, drone tracking, orbit and free movement passed',
    'UHD HDR focus batch ms/frame','TextureSource RGB domain readback','TUFX color modes','Spatial TUFX defaults',"Filter report $($rows.Count) frames,") {
    if(!(Select-String -LiteralPath "$build\unity.log" -Pattern "[ReCamTest] $mark" -SimpleMatch -Quiet)) {throw "Missing render check $mark"}
}
if (!(Test-Path -LiteralPath "$build\FilterReport.html")) {throw 'Filter report missing'}
if ($sample.messages[1].content[1].image_url.url -ne 'data:image/jpeg;base64,AQID') {throw 'Chat protocol failed'}
$stage=Join-Path $build ('stage-'+[Guid]::NewGuid().ToString('N'))
$mod=Join-Path $stage 'GameData\ReCam'
$standalone=Join-Path $stage 'Video'
foreach ($dir in "$mod\Plugins","$mod\Shaders","$mod\Profiles",$standalone) {
    New-Item -ItemType Directory -Path $dir -Force | Out-Null
}
Copy-Item -LiteralPath "$root\GameData\ReCam\Profiles\ReCam.cfg" -Destination "$mod\Profiles"
Copy-Item -LiteralPath "$build\bin\Release\ReCam.dll" -Destination "$mod\Plugins"
foreach ($os in 'windows','linux','macos') {
    $name="recam-$os.bundle"
    if(!(Select-String -LiteralPath "$build\unity.log" -Pattern "[ReCamTest] Built $name" -SimpleMatch -Quiet)) {
        throw "Missing shader build for $os. Use -Unity with the matching Unity desktop build support installed."
    }
    Copy-Item -LiteralPath "$build\shaders\$name" -Destination "$mod\Shaders"
}
Copy-Item -LiteralPath "$PSScriptRoot\Video\bin\Release\net472\ReCam.Export.exe","$PSScriptRoot\Video\bin\Release\net472\ReCam.Export.exe.config","$PSScriptRoot\Video\Install-FFmpeg.ps1" -Destination $standalone
foreach($ext in 'dll','deps.json','runtimeconfig.json') {
    Copy-Item -LiteralPath "$PSScriptRoot\Video\bin\Release\net10.0\ReCam.Export.$ext" -Destination $standalone
}
& dotnet "$standalone\ReCam.Export.dll" --lang en --help
if ($LASTEXITCODE -ne 0) { throw 'Portable exporter smoke check failed.' }
Copy-Item -LiteralPath "$root\docs" -Destination $stage -Recurse
Copy-Item -LiteralPath "$root\Distribution" -Destination $stage -Recurse
Copy-Item -LiteralPath "$root\README.md","$root\README.en.md","$root\LICENSE" -Destination $stage
Copy-Item -LiteralPath "$build\Optics.png","$build\Toolbar.png","$build\ToolbarHint.png" -Destination "$stage\docs"
Copy-Item -LiteralPath "$build\StudioViews.png","$build\FlightHud.png","$build\FocusViews.png" -Destination "$stage\docs"
Copy-Item -LiteralPath "$build\SensorGates.png","$build\SensorViews.png" -Destination "$stage\docs"
$archive=Join-Path $root "ReCam-$version.zip"
$packed=Join-Path $build ("package-"+[Guid]::NewGuid().ToString('N')+".zip")
Compress-Archive -Path "$stage\*" -DestinationPath $packed
$readback=[IO.Compression.ZipFile]::OpenRead($packed)
try {
    foreach($entry in $readback.Entries) {
        if (!$entry.Name) { continue }
        $stream=$entry.Open()
        try {
            if ((Get-FileHash -InputStream $stream).Hash -ne (Get-FileHash -LiteralPath (Join-Path $stage $entry.FullName)).Hash) {
                throw "Invalid package entry $($entry.FullName)"
            }
        } finally { $stream.Dispose() }
    }
} finally { $readback.Dispose() }
[IO.File]::Move($packed,$archive,$true)
"Created $archive"
if (!$PackageOnly) {
    $target=[IO.Path]::GetFullPath((Join-Path $Ksp 'GameData\ReCam'))
    $rollback=Join-Path $build ('backups\'+(Get-Date -Format 'yyyyMMdd-HHmmss'))
    $video=Join-Path $mod 'PluginData\Video'
    New-Item -ItemType Directory -Path $video -Force | Out-Null
    Copy-Item -LiteralPath "$tools\ffmpeg.exe","$tools\FFmpeg-SOURCE.txt","$tools\FFmpeg-LICENSE.txt","$standalone\ReCam.Export.exe","$standalone\ReCam.Export.exe.config" -Destination $video
    foreach ($optional in 'ffprobe.exe','dovi_tool.exe','DOVI-SOURCE.txt','DOVI-LICENSE.txt') {
        $toolFile=Join-Path $tools $optional
        if(Test-Path -LiteralPath $toolFile) { Copy-Item -LiteralPath $toolFile -Destination $video }
    }
    $files=Get-ChildItem -LiteralPath $mod -File -Recurse
    foreach($item in $files) {
        $relative=$item.FullName.Substring($mod.Length+1)
        $path=Join-Path $target $relative
        $parent=Split-Path $path -Parent
        New-Item -ItemType Directory -Path $parent -Force | Out-Null
        if(Test-Path -LiteralPath $path) {
            if ((Get-FileHash -LiteralPath $path).Hash -eq (Get-FileHash -LiteralPath $item.FullName).Hash) {continue}
            $backup=Join-Path $rollback $relative
            New-Item -ItemType Directory -Force -Path (Split-Path $backup -Parent) | Out-Null
            Copy-Item -LiteralPath $path -Destination $backup
        }
        $temp=$path+"."+[Guid]::NewGuid().ToString('N')+".partial"
        Copy-Item -LiteralPath $item.FullName -Destination $temp
        $stream=[IO.File]::Open($temp,'Open','ReadWrite','None')
        try { $stream.Flush($true) } finally { $stream.Dispose() }
        if ((Get-FileHash -LiteralPath $temp).Hash -ne (Get-FileHash -LiteralPath $item.FullName).Hash) {throw "Mismatch $temp"}
        [IO.File]::Move($temp,$path,$true)
        if ((Get-FileHash -LiteralPath $path).Hash -ne (Get-FileHash -LiteralPath $item.FullName).Hash) {throw "Mismatch $path"}
    }
    "Deployed and verified $($files.Count) files in $target"
}
