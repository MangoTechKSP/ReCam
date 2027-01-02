# Local, versioned source backups. Run with PowerShell 7 from any working directory.
[CmdletBinding()]
param([string]$Destination='D:\MangoTech-Backups\ReCam')
$ErrorActionPreference='Stop'
$root=Split-Path -Parent $PSScriptRoot
$files=@(& git -C $root -c core.quotePath=false ls-files --cached --others --exclude-standard -- '.gitignore' '.gitattributes' 'LICENSE' 'README.md' 'README.en.md' 'docs' 'Distribution' 'Tools' 'GameData/ReCam/Profiles' 'Tests' 'Source' 'UnityProject/Assets' 'UnityProject/Packages' 'UnityProject/ProjectSettings/ProjectVersion.txt' | Sort-Object -Unique)
if ($LASTEXITCODE -ne 0 -or !$files.Count) {throw 'No project file list'}
# The index still lists files removed from the working tree before a commit.
$deleted=@(& git -C $root -c core.quotePath=false ls-files --deleted)
if ($LASTEXITCODE -ne 0) {throw 'Could not list removed sources'}
if ($deleted.Count) { $files=@($files | Where-Object { $deleted -cnotcontains $_ }) }
foreach($path in 'Source/ReCam/Runtime/Library.cs','Source/ReCam/ReCam.csproj','Tools/Release.ps1','UnityProject/Assets/ReCam/Editor/ReCamBuild.cs') {
    if($files -notcontains $path) {throw "Missing project file $path"}
}
$null=[IO.Directory]::CreateDirectory($Destination)
$hash=[Security.Cryptography.SHA256]::Create()
function Get-BackupDigest([byte[]]$bytes) { [Convert]::ToHexString($hash.ComputeHash($bytes)) }
$state=[ordered]@{}
foreach($name in $files) {
    if($name -match '(^|/)(bin|obj|RuntimeCopy|PluginData|Library|\.git)/|(^|/)\.env' -or $name -match '\.(pfx|pem|key)$') { continue }
    $source=Join-Path $root $name
    $item=Get-Item -LiteralPath $source -Force
    if($item.LinkType -or $item.PSIsContainer -or ($item.Length -eq 0 -and $name -match '\.(cs|tsv|shader|csproj|ps1)$')) {throw "Check source file $name"}
    $state[$name]=Get-BackupDigest ([IO.File]::ReadAllBytes($source))
}
$manifest=($state.Keys | ForEach-Object { "$($state[$_])  $_" }) -join "`n"
$signature=(Get-BackupDigest ([Text.Encoding]::UTF8.GetBytes($manifest))).Substring(0,20)
$last=Get-ChildItem -LiteralPath $Destination -File -Filter 'ReCam-source-*.zip' | Sort-Object Name -Descending | Select-Object -First 1
$reuse=$last -and $last.Name.EndsWith("-$signature.zip")
if ($reuse) { $tmp=$last.FullName }
else {
    $tmp=Join-Path $Destination ("ReCam-"+[guid]::NewGuid().ToString('N')+".partial")
    $zip=[IO.Compression.ZipFile]::Open($tmp,'Create')
    try {
        foreach($name in $state.Keys) {
            $null=[IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip,(Join-Path $root $name),$name,'Optimal')
        }
        $writer=[IO.StreamWriter]::new($zip.CreateEntry('SHA256SUMS').Open())
        try {$writer.Write($manifest)} finally {$writer.Dispose()}
    } finally {$zip.Dispose()}
    $stream=[IO.File]::Open($tmp,'Open','ReadWrite','None')
    try {$stream.Flush($true)} finally {$stream.Dispose()}
}
$zip=[IO.Compression.ZipFile]::OpenRead($tmp)
try {
    if ($zip.Entries.Count -ne ($state.Count+1)) {throw 'Entry count mismatch'}
    foreach($name in $state.Keys) {
        $stream=$zip.GetEntry($name).Open()
        try {
            if([Convert]::ToHexString($hash.ComputeHash($stream)) -ne $state[$name]) {throw "Mismatch or source changed while backing up $name"}
        } finally {$stream.Dispose()}
    }
    $reader=[IO.StreamReader]::new($zip.GetEntry('SHA256SUMS').Open())
    try {if($reader.ReadToEnd() -cne $manifest) {throw 'Manifest mismatch'}} finally {$reader.Dispose()}
} finally { $zip.Dispose(); $hash.Dispose() }
if ($reuse) { "Unchanged. Verified $($state.Count) files in $tmp"; return }
$archive=Join-Path $Destination ("ReCam-source-"+(Get-Date -Format 'yyyyMMdd-HHmmss-fff')+"-$signature.zip")
[IO.File]::Move($tmp,$archive)
"Created and verified $($state.Count) files in $archive"
