[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$project = Join-Path $root 'src\WinMemoryCPUTempWidget\WinMemoryCPUTempWidget.csproj'

[xml]$projectXml = Get-Content -LiteralPath $project -Raw
$versionNode = @($projectXml.Project.PropertyGroup | ForEach-Object { $_.Version } | Where-Object { $_ })
$version = if ($versionNode.Count -gt 0) { [string]$versionNode[0] } else { '1.0.0' }
$version = $version.Trim()
if ($version -notmatch '^[0-9A-Za-z][0-9A-Za-z.+-]*$') {
    throw "Invalid version '$version' in $project."
}

$name = "WinMemoryCPUTempWidget-$version-win-x64"
$buildDir = Join-Path $root 'build'
$stage = Join-Path $buildDir $name
$zip = Join-Path $buildDir "$name.zip"
$dist = Join-Path $root 'dist'

& (Join-Path $root 'build.ps1')
if (-not (Test-Path -LiteralPath (Join-Path $dist 'WinMemoryCPUTempWidget.exe') -PathType Leaf)) {
    throw "Publish output not found in '$dist'."
}

if (-not (Test-Path -LiteralPath $buildDir)) {
    New-Item -ItemType Directory -Path $buildDir -Force | Out-Null
}
if (Test-Path -LiteralPath $stage) {
    Remove-Item -LiteralPath $stage -Recurse -Force
}
if (Test-Path -LiteralPath $zip) {
    Remove-Item -LiteralPath $zip -Force
}

New-Item -ItemType Directory -Path $stage -Force | Out-Null
Copy-Item -LiteralPath $dist -Destination (Join-Path $stage 'dist') -Recurse -Force
New-Item -ItemType Directory -Path (Join-Path $stage 'scripts') -Force | Out-Null
Copy-Item -LiteralPath (Join-Path $root 'scripts\install.ps1') -Destination (Join-Path $stage 'scripts\install.ps1') -Force
Copy-Item -LiteralPath (Join-Path $root 'scripts\uninstall.ps1') -Destination (Join-Path $stage 'scripts\uninstall.ps1') -Force
Copy-Item -LiteralPath (Join-Path $root 'install-prebuilt.ps1') -Destination (Join-Path $stage 'install-prebuilt.ps1') -Force

Compress-Archive -LiteralPath $stage -DestinationPath $zip -CompressionLevel Optimal
$hash = (Get-FileHash -LiteralPath $zip -Algorithm SHA256).Hash.ToLowerInvariant()
Write-Host "packaged build/$name.zip"
Write-Host "sha256 $hash"
