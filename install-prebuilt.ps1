[CmdletBinding()]
param(
    [Parameter(Position = 0)]
    [string]$Action = 'install',
    [switch]$NoStart
)

$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot

if ($Action -ieq 'uninstall') {
    & (Join-Path $root 'scripts\uninstall.ps1') -RemoveFiles
    exit 0
}
if ($Action -ine 'install') {
    throw "Unknown action '$Action'. Use 'install' or 'uninstall'."
}

$arch = if ($env:PROCESSOR_ARCHITEW6432) { $env:PROCESSOR_ARCHITEW6432 } else { $env:PROCESSOR_ARCHITECTURE }
if ($arch -ne 'AMD64') {
    throw "WinMemoryCPUTempWidget requires 64-bit x64 Windows (detected: $arch)."
}
if ([Environment]::OSVersion.Version.Major -lt 10) {
    throw 'WinMemoryCPUTempWidget requires Windows 10 or 11 (x64).'
}

$exe = Join-Path $root 'dist\WinMemoryCPUTempWidget.exe'
if (-not (Test-Path -LiteralPath $exe -PathType Leaf)) {
    throw "Cannot find $exe. Run this script from the extracted release folder (or from the repository root after running build.ps1)."
}

& (Join-Path $root 'scripts\install.ps1') -StartNow:(-not $NoStart)
