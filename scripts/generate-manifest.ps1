<#
.SYNOPSIS
    Generates update_manifest.json describing release packages, hashes, and metadata.
#>
param(
    [string]$Version = '2.1.0',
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

$installerPath = Join-Path $pkgPath "SwitchHandoverGenerator_UserSetup_v$Version.exe"
$installerHash = if (Test-Path $installerPath) { (Get-FileHash $installerPath -Algorithm SHA256).Hash } else { "" }
$installerBytes = if (Test-Path $installerPath) { (Get-Item $installerPath).Length } else { 0 }

$packagesList = @()

if (Test-Path $installerPath) {
    $packagesList += [ordered]@{
        platform = "win-x64"
        packageType = "installer"
        filename = "SwitchHandoverGenerator_UserSetup_v$Version.exe"
        sha256 = $installerHash
        bytes = $installerBytes
    }
}

$packagesList += [ordered]@{
    platform = "win-x64"
    packageType = "zip"
    filename = "SwitchHandoverGenerator-v$Version-win-x64.zip"
    sha256 = $zipHash
    bytes = $zipBytes
}

if (Test-Path $exePath) {
    $packagesList += [ordered]@{
        platform = "win-x64"
        packageType = "standalone"
        filename = "SwitchHandover.Desktop.exe"
        sha256 = $exeHash
        bytes = $exeBytes
    }
}

$repoUrl = "https://github.com/LazyAutomatar/Switch-Handover-Generator"
$primaryUrl = if (Test-Path $installerPath) { "$repoUrl/releases/download/v$Version/SwitchHandoverGenerator_UserSetup_v$Version.exe" } else { "$repoUrl/releases/download/v$Version/SwitchHandoverGenerator-v$Version-win-x64.zip" }
$primaryHash = if (Test-Path $installerPath) { $installerHash } else { $zipHash }
$primaryBytes = if (Test-Path $installerPath) { $installerBytes } else { $zipBytes }

$manifest = [ordered]@{
    product = "Switch Handover Generator"
    version = $Version
    title = "Switch Handover Generator v$Version"
    releaseNotes = "Single-window pill UI, Credential Vault, Draw.io topology export, Required Commands reference, and LazyAutomatar auto-updater."
    publishedAt = (Get-Date).ToUniversalTime().ToString("o")
    releaseDate = (Get-Date -Format 'yyyy-MM-dd')
    developer = "Yash Nalawde"
    repository = $repoUrl
    downloadUrl = $primaryUrl
    sha256 = $primaryHash
    fileSizeBytes = $primaryBytes
    packages = $packagesList
}

$manifestJson = $manifest | ConvertTo-Json -Depth 5
$manifestPath = Join-Path $pkgPath "update_manifest.json"
Set-Content -Path $manifestPath -Value $manifestJson -Encoding UTF8
Write-Host "Generated release manifest at $manifestPath" -ForegroundColor Green
