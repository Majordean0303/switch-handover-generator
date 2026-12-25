<#
.SYNOPSIS
    Creates a Windows ZIP. A ZIP has no licence page, so the terms are its first file.
#>
param(
    [Parameter(Mandatory = $true)][string[]]$Path,
    [Parameter(Mandatory = $true)][string]$Destination
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$temp = Join-Path ([IO.Path]::GetTempPath()) "SwitchHandoverTerms-$([guid]::NewGuid().ToString('N'))"
New-Item -ItemType Directory -Path $temp | Out-Null
try {
    $terms = Join-Path $temp '!READ-FIRST-TERMS.txt'
    Copy-Item -LiteralPath (Join-Path $root 'EULA.txt') -Destination $terms
    Compress-Archive -LiteralPath (@($terms) + $Path) -DestinationPath $Destination -CompressionLevel Optimal -Force
} finally {
    Remove-Item -LiteralPath $temp -Recurse -Force
}
