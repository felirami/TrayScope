# Fetch once on the build machine only. All runtime dependencies go inside the executable.
[CmdletBinding()]
param([string]$PackageSource, [switch]$VerifyDriver)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$lock = Get-Content -LiteralPath (Join-Path $root 'sensors.lock.json') -Raw | ConvertFrom-Json
$cache = Join-Path $root 'out\packages'
$lib = Join-Path $root 'out\sensor-libs'
New-Item -ItemType Directory -Path $cache,$lib -Force | Out-Null
Add-Type -AssemblyName System.IO.Compression.FileSystem
[Net.ServicePointManager]::SecurityProtocol = [Net.ServicePointManager]::SecurityProtocol -bor [Net.SecurityProtocolType]::Tls12
function Test-Checksum([string]$path, [string]$digest) {
    return ((Test-Path -LiteralPath $path -PathType Leaf) -and (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash -eq $digest)
}
foreach ($item in $lock) {
    $name = $item.name
    $id = $name.ToLowerInvariant()
    $ver = $item.version
    $dll = Join-Path $lib "$name.dll"
    if (Test-Checksum $dll $item.assemblySha256) { continue }
    $pkg = Join-Path $cache "$id.$ver.nupkg"
    if (!(Test-Checksum $pkg $item.sha256)) {
        if ($PackageSource) {
            Copy-Item -LiteralPath (Join-Path $PackageSource "$id.$ver.nupkg") -Destination $pkg
        } else {
            Write-Host "Restoring $name $ver from NuGet"
            $uri = "https://api.nuget.org/v3-flatcontainer/$id/$ver/$id.$ver.nupkg"
            $client = New-Object System.Net.WebClient
            try { $client.DownloadFile($uri,$pkg) } finally { $client.Dispose() }
        }
    }
    if (!(Test-Checksum $pkg $item.sha256)) { throw "Package digest mismatch for $name $ver" }
    $archive = [IO.Compression.ZipFile]::OpenRead($pkg)
    try {
        $entry = $archive.GetEntry("lib/$($item.framework)/$name.dll")
        if (!$entry) { throw "Assembly missing from $name $ver" }
        [IO.Compression.ZipFileExtensions]::ExtractToFile($entry,$dll,$true)
    } finally { $archive.Dispose() }
    if (!(Test-Checksum $dll $item.assemblySha256)) { throw "Assembly digest mismatch for $name $ver" }
}
# Let MSBuild consume exactly the lock file entries, including on a fresh checkout.
$lock | ForEach-Object { "out\sensor-libs\$($_.name).dll" } |
    Set-Content -LiteralPath (Join-Path $lib 'assemblies.txt') -Encoding ascii
if ($VerifyDriver) {
    # Inspect the kernel driver embedded in the verified assembly without loading the driver.
    $driver = Join-Path $lib 'BlackSharp.Driver.dll'
    $assembly = [Reflection.Assembly]::Load([IO.File]::ReadAllBytes($driver))
    $resource = $assembly.GetManifestResourceStream('HAWK.sys.gz')
    $compressed = [IO.Compression.GZipStream]::new($resource, [IO.Compression.CompressionMode]::Decompress)
    $path = Join-Path $cache 'HAWK.sys'
    $target = [IO.File]::Create($path)
    try { $compressed.CopyTo($target) } finally { $target.Dispose(); $compressed.Dispose(); $resource.Dispose() }
    if (!(Test-Checksum $path '52BBB0DA719CA46D84D51B0C387B5FE71F3547F1C2482C408BD8F083142A77D0')) {
        throw 'Unexpected HAWK driver binary.'
    }
    $signature = Get-AuthenticodeSignature -LiteralPath $path
    if ($signature.Status -ne 'Valid' -or $signature.SignerCertificate.Subject -notlike 'CN=Microsoft Windows Hardware Compatibility Publisher,*') {
        throw "HAWK signature verification failed. Status $($signature.Status)"
    }
    Write-Host "HAWK driver signature verified. $($signature.SignerCertificate.Subject)"
}
