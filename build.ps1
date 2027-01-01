# Windows x64, inbox .NET Framework compiler. Dependency hashes live in sensors.lock.json.
[CmdletBinding()]
param([switch]$Test, [switch]$Render, [string]$PackageSource)
$ErrorActionPreference = 'Stop'
Set-Location -LiteralPath $PSScriptRoot
$fx = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$csc = Join-Path $fx 'csc.exe'
if (!(Test-Path -LiteralPath $csc)) { throw 'Install .NET Framework 4.8 for Windows x64.' }
New-Item -ItemType Directory -Force -Path out | Out-Null
$flags = @('/nologo','/platform:x64','/optimize+','/warn:4','/warnaserror+','/codepage:65001',
    '/r:System.dll','/r:System.Core.dll','/r:System.Drawing.dll','/r:System.Management.dll',
    '/r:System.Windows.Forms.dll','/r:System.Xml.dll','/r:System.Xaml.dll',
    "/r:$fx\WPF\WindowsBase.dll","/r:$fx\WPF\PresentationCore.dll","/r:$fx\WPF\PresentationFramework.dll")
& .\tools\RestoreSensors.ps1 -PackageSource $PackageSource
$lock = Get-Content -LiteralPath sensors.lock.json -Raw | ConvertFrom-Json
foreach ($package in $lock) {
    $name = $package.name + '.dll'
    $flags += "/r:out\sensor-libs\$name"
    $flags += "/resource:out\sensor-libs\$name,TrayScope.Lib.$name"
}
$flags += '/resource:THIRD-PARTY-NOTICES.txt,TrayScope.Notices'
$flags += '/resource:LICENSE,TrayScope.License'
$sources = @(Get-ChildItem -LiteralPath src -Filter *.cs -File -Recurse | Sort-Object FullName | ForEach-Object { $_.FullName })
& $csc @flags /target:winexe /main:TrayScope.Program /win32manifest:src\TrayScope.manifest /win32icon:assets\TrayScope.ico /out:out\TrayScope.exe @sources
if ($LASTEXITCODE) { throw 'Compilation failed' }
if ($Test -or $Render) {
    & $csc @flags /target:exe /main:TrayScope.Tests /out:out\Checks.exe @sources tests\Checks.cs
    if ($LASTEXITCODE) { throw 'Test compilation failed' }
    & .\out\Checks.exe
    if ($LASTEXITCODE) { throw 'Checks failed' }
    if ($Render) {
        & .\out\Checks.exe --render
        if ($LASTEXITCODE) { throw 'Rendering failed' }
    }
}
Write-Output "Built $PSScriptRoot\out\TrayScope.exe"
