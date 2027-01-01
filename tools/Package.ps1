# Run from a clean checkout. Only explicitly listed files are included in the portable ZIP.
[CmdletBinding()]
param([string]$PackageSource)
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
Push-Location $root
try {
    & .\tools\RestoreSensors.ps1 -VerifyDriver -PackageSource $PackageSource
    & .\build.ps1 -Test -PackageSource $PackageSource
    $version = (Get-Item -LiteralPath out\TrayScope.exe).VersionInfo.FileVersion
    $tag = ([version]$version).ToString(3)
    $name = "TrayScope-v$tag-win-x64"
    New-Item -ItemType Directory -Force -Path artifacts | Out-Null
    $zip = Join-Path $root "artifacts\$name.zip"
    $assembly = (Resolve-Path out\TrayScope.exe).Path
    # Verify the actual embedded resources before distributing the EXE on its own.
    $exe = [Reflection.Assembly]::Load([IO.File]::ReadAllBytes($assembly))
    $packages = Get-Content -LiteralPath sensors.lock.json -Raw | ConvertFrom-Json
    $resources = @($exe.GetManifestResourceNames() | Where-Object { $_ -like 'TrayScope.Lib.*.dll' })
    if ($resources.Count -ne $packages.Count) { throw 'Unexpected embedded library count' }
    foreach ($item in $packages) {
        $content = $exe.GetManifestResourceStream("TrayScope.Lib.$($item.name).dll")
        if (!$content) { throw "Missing $($item.name)" }
        try {
            $actual = (Get-FileHash -InputStream $content -Algorithm SHA256).Hash
            if ($actual -ne $item.assemblySha256) { throw "Unexpected $($item.name) in executable" }
        } finally { $content.Dispose() }
    }
    foreach ($notice in 'TrayScope.Notices','TrayScope.License') {
        if ($exe.GetManifestResourceNames() -notcontains $notice) { throw "Missing $notice" }
    }
    Write-Host "Verified $($resources.Count) embedded libraries and both license resources."
    Add-Type -AssemblyName System.IO.Compression
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $archive = [IO.Compression.ZipFile]::Open($zip,[IO.Compression.ZipArchiveMode]::Create)
    try {
        $files = [ordered]@{
            'TrayScope.exe' = $assembly
            'LICENSE' = 'LICENSE'
            'THIRD-PARTY-NOTICES.txt' = 'THIRD-PARTY-NOTICES.txt'
            'Guide.md' = 'docs\guide.md'
            'CHANGELOG.md' = 'CHANGELOG.md'
        }
        foreach ($item in $files.GetEnumerator()) {
            $path = (Resolve-Path -LiteralPath $item.Value).Path
            [IO.Compression.ZipFileExtensions]::CreateEntryFromFile($archive,$path,$item.Key) | Out-Null
        }
    } finally { $archive.Dispose() }
    $standalone = Join-Path $root 'artifacts\TrayScope.exe'
    Copy-Item -LiteralPath $assembly -Destination $standalone
    foreach ($file in $standalone, $zip) {
        $digest = (Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash.ToLowerInvariant()
        "$digest  $(Split-Path -Leaf $file)" | Set-Content -LiteralPath "$file.sha256" -Encoding ascii
        Write-Output "Created $file"
        Write-Output "SHA-256 $digest"
    }
} finally { Pop-Location }
