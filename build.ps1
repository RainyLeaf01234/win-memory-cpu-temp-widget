[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$project = Join-Path $root 'src\WinMemoryCPUTempWidget\WinMemoryCPUTempWidget.csproj'
$outDir = Join-Path $root 'dist'

if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) {
    throw 'dotnet was not found. Install the .NET 10 SDK (x64) and try again.'
}

Push-Location $root
try {
    & dotnet publish $project -c Release -r win-x64 `
        --self-contained true `
        -p:PublishSingleFile=true `
        -p:PublishTrimmed=false `
        -p:IncludeNativeLibrariesForSelfExtract=false `
        -p:DebugType=None `
        -p:DebugSymbols=false `
        -o $outDir
    if ($LASTEXITCODE -ne 0) {
        throw "dotnet publish failed (exit code $LASTEXITCODE)."
    }
} finally {
    Pop-Location
}

Write-Host "built $(Join-Path $outDir 'WinMemoryCPUTempWidget.exe')"
