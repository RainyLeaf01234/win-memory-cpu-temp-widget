[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$project = Join-Path $root 'tests\WinMemoryCPUTempWidget.Tests\WinMemoryCPUTempWidget.Tests.csproj'

if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) {
    throw 'dotnet was not found. Install the .NET 10 SDK (x64) and try again.'
}

Push-Location $root
try {
    & dotnet test $project -c Release --nologo
    if ($LASTEXITCODE -ne 0) {
        throw "dotnet test failed (exit code $LASTEXITCODE)."
    }
} finally {
    Pop-Location
}
