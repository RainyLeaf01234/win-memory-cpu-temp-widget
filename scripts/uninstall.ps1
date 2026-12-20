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
    $installExe = Join-Path $installDir 'WinMemoryCPUTempWidget.exe'
    # Only stop processes running the installed executable; a widget started from dist\ or a
    # debug build is left alone.
    $runningInstalled = @(Get-CimInstance Win32_Process -Filter "Name='WinMemoryCPUTempWidget.exe'" -ErrorAction SilentlyContinue |
        Where-Object { $_.ExecutablePath -and ($_.ExecutablePath -ieq $installExe) })
    foreach ($proc in $runningInstalled) {
        try {
            Stop-Process -Id $proc.ProcessId -Force -ErrorAction Stop
            Write-Host "Stopped installed widget (PID $($proc.ProcessId))."
        } catch {
            Write-Warning "Could not stop process $($proc.ProcessId): $($_.Exception.Message)"
        }
    }
    if ($runningInstalled.Count -gt 0) {
        for ($i = 0; $i -lt 20; $i++) {
            $stillRunning = @(Get-CimInstance Win32_Process -Filter "Name='WinMemoryCPUTempWidget.exe'" -ErrorAction SilentlyContinue |
                Where-Object { $_.ExecutablePath -and ($_.ExecutablePath -ieq $installExe) })
            if ($stillRunning.Count -eq 0) { break }
            Start-Sleep -Milliseconds 150
        }
    }

    if (Test-Path -LiteralPath $installDir) {
        try {
            Remove-Item -LiteralPath $installDir -Recurse -Force -ErrorAction Stop
            Write-Host "Removed $installDir."
        } catch {
            Write-Warning "Could not remove '$installDir': $($_.Exception.Message). Quit the running widget and try again."
        }
    }
    # Clean up the extraction folder left by older self-extracting single-file builds.
    $legacyExtract = Join-Path $env:TEMP '.net\WinMemoryCPUTempWidget'
    if (Test-Path -LiteralPath $legacyExtract) {
        Remove-Item -LiteralPath $legacyExtract -Recurse -Force -ErrorAction SilentlyContinue
    }
    Write-Host 'A widget started from outside the install directory (for example dist\ or a debug build) is not touched.'
} else {
    Write-Host 'A running widget is not stopped; quit it from its right-click menu.'
}
