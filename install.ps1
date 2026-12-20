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

$identity = [Security.Principal.WindowsIdentity]::GetCurrent()
$principal = New-Object Security.Principal.WindowsPrincipal($identity)
if (-not $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
    throw 'Run this script from an elevated PowerShell (Run as administrator). The logon task runs with highest privileges so CPU temperature can be read.'
}

$arch = if ($env:PROCESSOR_ARCHITEW6432) { $env:PROCESSOR_ARCHITEW6432 } else { $env:PROCESSOR_ARCHITECTURE }
if ($arch -ne 'AMD64') {
    throw "WinMemoryCPUTempWidget requires 64-bit x64 Windows (detected: $arch)."
}

& (Join-Path $root 'build.ps1')
& (Join-Path $root 'scripts\install.ps1') -StartNow:(-not $NoStart)
