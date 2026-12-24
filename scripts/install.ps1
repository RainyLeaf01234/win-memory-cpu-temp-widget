[CmdletBinding()]
param(
    [string]$ExePath,
    [string]$TaskName = 'WinMemoryCPUTempWidget',
    [switch]$StartNow
)

$ErrorActionPreference = 'Stop'

$identity = [Security.Principal.WindowsIdentity]::GetCurrent()
$principal = New-Object Security.Principal.WindowsPrincipal($identity)
if (-not $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
    throw 'Run this script from an elevated PowerShell (Run as administrator). The logon task runs with highest privileges so CPU temperature can be read.'
}

if ([string]::IsNullOrWhiteSpace($TaskName) -or $TaskName -match '[\*\?\[\]]') {
    throw "Invalid task name '$TaskName': wildcard characters are not allowed."
}

if (-not $ExePath) {
    $candidate = Join-Path (Split-Path -Parent $PSScriptRoot) 'dist\WinMemoryCPUTempWidget.exe'
    if (Test-Path -LiteralPath $candidate) {
        $ExePath = $candidate
    } else {
        throw "Default executable not found ($candidate). Build/publish the app first or pass -ExePath."
    }
}
if (-not (Test-Path -LiteralPath $ExePath -PathType Leaf)) {
    throw "Executable not found: $ExePath"
}
$sourceExe = (Resolve-Path -LiteralPath $ExePath).Path
$sourceDir = Split-Path -Parent $sourceExe

# The logon task runs elevated, so the program must live where standard users cannot write.
# Copy the whole publish folder (executable plus the native runtime libraries beside it) into
# Program Files and lock its ACL to SYSTEM / Administrators / read-only Users.
$installDir = Join-Path $env:ProgramFiles 'WinMemoryCPUTempWidget'
$installExe = Join-Path $installDir ([System.IO.Path]::GetFileName($sourceExe))
if ($sourceDir -ieq $installDir) {
    throw "Pass the publish output folder (for example dist\WinMemoryCPUTempWidget.exe) as -ExePath, not the installed copy in '$installDir'."
}
if (-not (Test-Path -LiteralPath $installDir)) {
    New-Item -ItemType Directory -Path $installDir -Force | Out-Null
}

$runningInstalled = @(Get-CimInstance Win32_Process -Filter "Name='WinMemoryCPUTempWidget.exe'" -ErrorAction SilentlyContinue |
    Where-Object { $_.ExecutablePath -and ($_.ExecutablePath -ieq $installExe) })
if ($runningInstalled.Count -gt 0) {
    throw "The widget installed in '$installDir' is running (PID $($runningInstalled[0].ProcessId)). Quit it from its right-click menu first, then rerun this script."
}

function Set-InstallAcl {
    # Lock the directory itself; (OI)(CI) makes the ACEs inheritable for every child.
    & icacls.exe $installDir /inheritance:r '/grant:r' `
        '*S-1-5-18:(OI)(CI)F' '*S-1-5-32-544:(OI)(CI)F' '*S-1-5-32-545:(OI)(CI)RX' /Q | Out-Null
    if ($LASTEXITCODE -ne 0) {
        throw "Failed to restrict permissions on '$installDir' (icacls exit code $LASTEXITCODE)."
    }
    # Let existing children inherit the directory ACL (also repairs stale ACLs from older installs).
    if (@(Get-ChildItem -LiteralPath $installDir -Force -ErrorAction SilentlyContinue).Count -gt 0) {
        & icacls.exe (Join-Path $installDir '*') /reset /T /C /Q | Out-Null
        if ($LASTEXITCODE -ne 0) {
            throw "Failed to reset permissions on files in '$installDir' (icacls exit code $LASTEXITCODE)."
        }
    }
}

Set-InstallAcl
Copy-Item -Path (Join-Path $sourceDir '*') -Destination $installDir -Recurse -Force
Set-InstallAcl

$userId = $identity.Name
$action = New-ScheduledTaskAction -Execute $installExe -WorkingDirectory $installDir
$logonTrigger = New-ScheduledTaskTrigger -AtLogOn -User $userId
# Delayed backup logon trigger: RestartOnFailure does not retry a program that exits with an
# error code, so if the immediate logon launch dies while the session is still settling (for
# example right after resuming from sleep or hibernation), this second trigger starts the
# widget one minute later. IgnoreNew skips it while the widget is already running.
$retryTrigger = New-ScheduledTaskTrigger -AtLogOn -User $userId
$retryTrigger.Delay = 'PT1M'
$runAs = New-ScheduledTaskPrincipal -UserId $userId -LogonType Interactive -RunLevel Highest
$settings = New-ScheduledTaskSettingsSet `
    -AllowStartIfOnBatteries `
    -DontStopIfGoingOnBatteries `
    -ExecutionTimeLimit ([TimeSpan]::Zero) `
    -MultipleInstances IgnoreNew `
    -RestartCount 3 `
    -RestartInterval (New-TimeSpan -Minutes 1)
$task = New-ScheduledTask `
    -Action $action `
    -Trigger @($logonTrigger, $retryTrigger) `
    -Principal $runAs `
    -Settings $settings `
    -Description 'WinMemoryCPUTempWidget: memory / VRAM / CPU temperature widget'

Write-Host "Installed to $installDir (writable only by Administrators and SYSTEM)."
Write-Host "Registering the logon task for $userId (the elevated account running this script)."
Register-ScheduledTask -TaskName $TaskName -InputObject $task -Force | Out-Null
Write-Host "Registered logon task '$TaskName' -> $installExe (plus a one-minute delayed retry trigger)"

if ($StartNow) {
    Start-ScheduledTask -TaskName $TaskName
    Write-Host "Started '$TaskName'."
}

Write-Host "Remove it later with: powershell -ExecutionPolicy Bypass -File `"$(Join-Path $PSScriptRoot 'uninstall.ps1')`" -RemoveFiles"
Write-Host 'CPU temperature additionally needs the PawnIO driver, which this script does not install (see README).'
