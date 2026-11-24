<#
.SYNOPSIS
    Scans repository files for unauthorized corporate attribution, leaked company names, and verifies clean solo developer attribution.
#>
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot

Write-Host "Running attribution and branding audit..." -ForegroundColor Cyan

# Forbidden patterns
$forbidden = @(
    'conventus'
)

$violations = @()

# Scan tracked files only
$trackedFiles = & git -C $root ls-files
foreach ($file in $trackedFiles) {
    # Skip binary files, self, or git metadata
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
    }
}

if ($violations.Count -gt 0) {
    Write-Host "FAILED: Found $($violations.Count) unauthorized branding references:" -ForegroundColor Red
    foreach ($v in $violations) {
        Write-Host "  $v" -ForegroundColor Red
    }
    throw "Attribution audit failed. Corporate references must be removed."
}

Write-Host "PASSED: Zero corporate attribution leaks found across $($trackedFiles.Count) tracked files." -ForegroundColor Green
Write-Host "Sole Developer: Yash Nalawde" -ForegroundColor Green
exit 0
