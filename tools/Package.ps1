# Run from a clean checkout. Only explicitly listed files are included in the portable ZIP.
[CmdletBinding()]
param()
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
Push-Location $root
try {
    & .\build.ps1 -Test
    $version = (Get-Item -LiteralPath out\TrayScope.exe).VersionInfo.FileVersion
    $tag = ([version]$version).ToString(3)
    $name = "TrayScope-v$tag-win-x64"
    New-Item -ItemType Directory -Force -Path artifacts | Out-Null
    $zip = Join-Path $root "artifacts\$name.zip"
    $assembly = (Resolve-Path out\TrayScope.exe).Path
    Add-Type -AssemblyName System.IO.Compression
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $archive = [IO.Compression.ZipFile]::Open($zip,[IO.Compression.ZipArchiveMode]::Create)
    try {
        $files = [ordered]@{
            'TrayScope.exe' = $assembly
            'LICENSE' = 'LICENSE'
            'Guide.md' = 'docs\guide.md'
            'CHANGELOG.md' = 'CHANGELOG.md'
        }
        foreach ($item in $files.GetEnumerator()) {
            $path = (Resolve-Path -LiteralPath $item.Value).Path
            [IO.Compression.ZipFileExtensions]::CreateEntryFromFile($archive,$path,$item.Key) | Out-Null
        }
    } finally { $archive.Dispose() }
    $digest = (Get-FileHash -LiteralPath $zip -Algorithm SHA256).Hash.ToLowerInvariant()
    "$digest  $name.zip" | Set-Content -LiteralPath "$zip.sha256" -Encoding ascii
    Write-Output "Created $zip"
    Write-Output "SHA-256 $digest"
} finally { Pop-Location }
