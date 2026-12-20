[CmdletBinding()]
param(
    [string]$TaskName = 'WinMemoryCPUTempWidget',
    [switch]$RemoveFiles
)

$ErrorActionPreference = 'Stop'

$identity = [Security.Principal.WindowsIdentity]::GetCurrent()
$principal = New-Object Security.Principal.WindowsPrincipal($identity)
if (-not $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
    throw 'Run this script from an elevated PowerShell (Run as administrator).'
}

if ([string]::IsNullOrWhiteSpace($TaskName) -or $TaskName -match '[\*\?\[\]]') {
    throw "Invalid task name '$TaskName': wildcard characters are not allowed."
}

$existing = @(Get-ScheduledTask -TaskName $TaskName -ErrorAction SilentlyContinue |
    Where-Object { $_.TaskName -eq $TaskName })
if ($existing.Count -eq 0) {
    Write-Host "Scheduled task '$TaskName' is not registered."
} else {
    Unregister-ScheduledTask -TaskName $TaskName -Confirm:$false
    Write-Host "Removed scheduled task '$TaskName'."
}

if ($RemoveFiles) {
    $installDir = Join-Path $env:ProgramFiles 'WinMemoryCPUTempWidget'
    if (Test-Path -LiteralPath $installDir) {
        try {
            Remove-Item -LiteralPath $installDir -Recurse -Force -ErrorAction Stop
            Write-Host "Removed $installDir."
        } catch {
            Write-Warning "Could not remove '$installDir': $($_.Exception.Message). Quit the running widget from its right-click menu and try again."
        }
    }
    # Clean up the extraction folder left by older self-extracting single-file builds.
    $legacyExtract = Join-Path $env:TEMP '.net\WinMemoryCPUTempWidget'
    if (Test-Path -LiteralPath $legacyExtract) {
        Remove-Item -LiteralPath $legacyExtract -Recurse -Force -ErrorAction SilentlyContinue
    }
}

Write-Host 'A running widget is not stopped; quit it from its right-click menu.'
