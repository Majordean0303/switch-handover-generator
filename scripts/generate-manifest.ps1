<#
.SYNOPSIS
    Generates update_manifest.json describing release packages, hashes, and metadata.
#>
param(
    [string]$Version = '2.0.0',
    [string]$PackageDir = 'artifacts/packages'
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$pkgPath = Join-Path $root $PackageDir
$zipPath = Join-Path $pkgPath "SwitchHandoverGenerator-v$Version-win-x64.zip"
$exePath = Join-Path $pkgPath "win-x64/SwitchHandover.Desktop.exe"

if (-not (Test-Path $zipPath)) {
    throw "Package not found: $zipPath"
}

$zipHash = (Get-FileHash $zipPath -Algorithm SHA256).Hash
$exeHash = if (Test-Path $exePath) { (Get-FileHash $exePath -Algorithm SHA256).Hash } else { "" }
$zipBytes = (Get-Item $zipPath).Length
$exeBytes = if (Test-Path $exePath) { (Get-Item $exePath).Length } else { 0 }

$manifest = [ordered]@{
    product = "Switch Handover Generator"
    version = $Version
    releaseDate = (Get-Date -Format 'yyyy-MM-dd')
    developer = "Yash Nalawde"
    repository = "https://github.com/Majordean0303/switch-handover-generator"
    packages = @(
        [ordered]@{
            platform = "win-x64"
            packageType = "zip"
            filename = "SwitchHandoverGenerator-v$Version-win-x64.zip"
            sha256 = $zipHash
            bytes = $zipBytes
        },
        [ordered]@{
            platform = "win-x64"
            packageType = "exe"
            filename = "SwitchHandover.Desktop.exe"
            sha256 = $exeHash
            bytes = $exeBytes
        }
    )
}

$manifestJson = $manifest | ConvertTo-Json -Depth 5
$manifestPath = Join-Path $pkgPath "update_manifest.json"
Set-Content -Path $manifestPath -Value $manifestJson -Encoding UTF8
Write-Host "Generated release manifest at $manifestPath" -ForegroundColor Green
