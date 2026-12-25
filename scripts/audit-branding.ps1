<#
.SYNOPSIS
    Scans repository files for unauthorized corporate attribution, leaked company names,
    private repo leaks in public docs, and verifies clean solo developer attribution.
#>
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot

Write-Host "Running attribution and branding audit..." -ForegroundColor Cyan

$forbidden = @(
    'conventus',
    'LazyAutomator'
)

$publicDocFiles = @(
    'README.md',
    'CHANGELOG.md',
    'EULA.txt',
    'LICENSE.md',
    'THIRD-PARTY-NOTICES.txt',
    'installer.iss',
    'installer/SwitchHandover_UserSetup.iss',
    'publish-all.ps1',
    'scripts/generate-manifest.ps1'
)

$violations = @()

$trackedFiles = & git -C $root ls-files
foreach ($file in $trackedFiles) {
    if ($file -match '\.(png|jpg|jpeg|ico|dll|exe|pdb|zip|vsdx)$' -or $file -eq 'scripts/audit-branding.ps1') { continue }
    $fullPath = Join-Path $root $file
    if (-not (Test-Path $fullPath)) { continue }

    $lines = Get-Content $fullPath -ErrorAction SilentlyContinue
    $lineNum = 0
    foreach ($line in $lines) {
        $lineNum++
        foreach ($pattern in $forbidden) {
            if ($line -match "(?i)$pattern") {
                $violations += "$file`:$lineNum`: $line"
            }
        }
        if ($file -in $publicDocFiles -and $line -match '(?i)Majordean0303/(?:switch-handover-generator|Switch-Handover-Generator)') {
            $violations += "$file`:$lineNum`: Private repo URL leak: $line"
        }
    }
}

if ($violations.Count -gt 0) {
    Write-Host "FAILED: Found $($violations.Count) branding/leak violations:" -ForegroundColor Red
    foreach ($v in $violations) {
        Write-Host "  $v" -ForegroundColor Red
    }
    throw "Attribution audit failed."
}

Write-Host "PASSED: Zero corporate attribution or private-repo leaks found across $($trackedFiles.Count) tracked files." -ForegroundColor Green
Write-Host "Sole Developer: Yash Nalawde" -ForegroundColor Green
exit 0
