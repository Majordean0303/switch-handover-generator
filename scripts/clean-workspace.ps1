<#
.SYNOPSIS
    Cleans temporary build outputs, bin/obj folders, and test artifacts.
.PARAMETER IncludeArtifacts
    Purges temporary test results in artifacts/ (preserves artifacts/packages).
.PARAMETER IncludePackages
    Purges all packages and distribution archives in artifacts/packages.
#>
param(
    [switch]$IncludeArtifacts,
    [switch]$IncludePackages
)

$ErrorActionPreference = 'SilentlyContinue'
$root = Split-Path -Parent $PSScriptRoot

Write-Host "Cleaning bin and obj directories..."
Get-ChildItem -Path $root -Recurse -Directory -Include 'bin', 'obj' | ForEach-Object {
    Remove-Item -Path $_.FullName -Recurse -Force
}

$staleDist = Join-Path $root 'dist-csharp'
if (Test-Path $staleDist) {
    Write-Host "Removing stale dist-csharp directory..."
    Remove-Item -Path $staleDist -Recurse -Force
}

$artifactsPath = Join-Path $root 'artifacts'
if ($IncludeArtifacts -and (Test-Path $artifactsPath)) {
    Write-Host "Removing intermediate test results and logs..."
    Remove-Item -Path (Join-Path $artifactsPath 'core-tests') -Recurse -Force
    Remove-Item -Path (Join-Path $artifactsPath 'ui-tests') -Recurse -Force
    Get-ChildItem -Path $artifactsPath -File -Filter '*.log' | Remove-Item -Force
}

if ($IncludePackages -and (Test-Path (Join-Path $artifactsPath 'packages'))) {
    Write-Host "Removing packaged builds..."
    Remove-Item -Path (Join-Path $artifactsPath 'packages') -Recurse -Force
}

Write-Host "Workspace clean complete."
