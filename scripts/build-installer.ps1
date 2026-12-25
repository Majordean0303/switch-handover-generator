<#
.SYNOPSIS
    Builds the non-admin Windows User Setup installer using Inno Setup 6.
#>
param(
    [string]$Version = '2.2.1',
    [switch]$SkipDotnetPublish
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot

# Locate Inno Setup ISCC.exe
$isccCandidates = @(
    "${env:LOCALAPPDATA}\Programs\Inno Setup 6\ISCC.exe",
    "C:\Program Files (x86)\Inno Setup 6\ISCC.exe",
    "C:\Program Files\Inno Setup 6\ISCC.exe"
)
$iscc = $isccCandidates | Where-Object { Test-Path $_ } | Select-Object -First 1

if (-not $iscc) {
    $cmd = Get-Command iscc.exe -ErrorAction SilentlyContinue
    if ($cmd) { $iscc = $cmd.Source }
}

if (-not $iscc) {
    throw "Inno Setup compiler (ISCC.exe) not found. Please install Inno Setup 6."
}

Write-Host "Using Inno Setup Compiler: $iscc" -ForegroundColor Cyan

# Publish standalone executable if needed
$exePath = Join-Path $root "artifacts/packages/win-x64/SwitchHandover.Desktop.exe"
if (-not $SkipDotnetPublish -or -not (Test-Path $exePath)) {
    Write-Host "Publishing standalone win-x64 binary..." -ForegroundColor Cyan
    & powershell -ExecutionPolicy Bypass -File (Join-Path $root 'scripts/package.ps1') -Runtime win-x64
}

# Compile Inno Setup Script
$issPath = Join-Path $root "installer/SwitchHandover_UserSetup.iss"
$outDir = Join-Path $root "artifacts/packages"

Write-Host "Compiling Windows User Setup Installer (non-admin)..." -ForegroundColor Cyan
& $iscc "/O$outDir" "/DMyAppVersion=$Version" $issPath

if ($LASTEXITCODE -ne 0) {
    throw "Inno Setup compilation failed."
}

$versionedSetup = Join-Path $outDir "SwitchHandoverGenerator_UserSetup_v$Version.exe"
$unversionedSetup = Join-Path $outDir "SwitchHandoverGenerator_UserSetup.exe"
if (Test-Path $versionedSetup) {
    Copy-Item $versionedSetup $unversionedSetup -Force
}

$zipArchive = Join-Path $outDir "SwitchHandoverGenerator-v$Version-win-x64.zip"
if (Test-Path $exePath) {
    Write-Host "Creating portable ZIP archive..." -ForegroundColor Cyan
    $files = @($exePath) + @('EULA.txt', 'THIRD-PARTY-NOTICES.txt' | ForEach-Object { Join-Path $root $_ })
    & (Join-Path $PSScriptRoot 'zip-windows.ps1') -Path $files -Destination $zipArchive
}

# Update manifest
Write-Host "Updating release manifest..." -ForegroundColor Cyan
& powershell -ExecutionPolicy Bypass -File (Join-Path $root 'scripts/generate-manifest.ps1') -Version $Version

Write-Host "Installer build complete:" -ForegroundColor Green
Write-Host "  - $versionedSetup" -ForegroundColor Green
Write-Host "  - $unversionedSetup" -ForegroundColor Green
