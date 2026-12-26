[CmdletBinding()]
param(
    [string]$Destination = (Join-Path $env:LOCALAPPDATA 'ReCam\Video')
)

$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
$target = [System.IO.Path]::GetFullPath($Destination)
$package = 'ffmpeg-9.1-essentials_build.zip'
# https://www.gyan.dev/ffmpeg/builds/packages/ffmpeg-9.1-essentials_build.zip.sha256
$checksum = 'b9bbbb3acece000cbeec994f856649354e52c773807841e78908374b24d658fd'
$urls = @(
    "https://www.gyan.dev/ffmpeg/builds/packages/$package",
    "https://github.com/GyanD/codexffmpeg/releases/download/9.1/$package"
)
$null = [System.IO.Directory]::CreateDirectory($target)
$archivePath = Join-Path $target ([Guid]::NewGuid().ToString('N') + '.zip')
foreach ($name in 'ffmpeg.exe','ffprobe.exe','FFmpeg-LICENSE.txt','FFmpeg-SOURCE.txt') {
    if (Test-Path -LiteralPath (Join-Path $target $name)) {
        throw "Destination already contains $name. Existing tools were left intact."
    }
}

Add-Type -AssemblyName System.IO.Compression.FileSystem
try {
    foreach ($url in $urls) {
        try {
            Write-Output "Downloading $url"
            Invoke-WebRequest -Uri $url -OutFile $archivePath -UseBasicParsing -TimeoutSec 240
            if ((Get-FileHash -LiteralPath $archivePath -Algorithm SHA256).Hash -ne $checksum) {
                throw "The SHA256 checksum for $package did not match."
            }
            break
        }
        catch {
            if ($url -eq $urls[-1]) { throw }
            Write-Warning $_.Exception.Message
        }
    }
    $archive = [System.IO.Compression.ZipFile]::OpenRead($archivePath)
    try {
        $entries = @{
            'bin/ffmpeg.exe' = 'ffmpeg.exe'
            'bin/ffprobe.exe' = 'ffprobe.exe'
            'LICENSE' = 'FFmpeg-LICENSE.txt'
        }
        foreach ($key in $entries.Keys) {
            $item = $archive.GetEntry("ffmpeg-9.1-essentials_build/$key")
            if ($null -eq $item) { throw "Missing archive entry $key" }
            [System.IO.Compression.ZipFileExtensions]::ExtractToFile($item, (Join-Path $target $entries[$key]))
        }
    }
    finally { $archive.Dispose() }
    @("Gyan Windows FFmpeg 9.1 essentials build",$url,"SHA256 $checksum",
      'https://www.gyan.dev/ffmpeg/builds/', 'https://ffmpeg.org/download.html') |
        Set-Content -LiteralPath (Join-Path $target 'FFmpeg-SOURCE.txt') -Encoding UTF8
    Write-Output "Installed FFmpeg and ffprobe in $target"
}
finally {
    if (Test-Path -LiteralPath $archivePath) { Remove-Item -LiteralPath $archivePath }
}
