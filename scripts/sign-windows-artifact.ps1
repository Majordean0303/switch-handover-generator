param(
    [string]$FilePath,
    [string]$CertificateOutputDirectory,
    [switch]$AllowDevelopmentCertificate,
    [switch]$CheckCertificateOnly,
    [string]$TimestampServer = 'http://timestamp.digicert.com'
)

$ErrorActionPreference = 'Stop'
$runningOnWindows = if (Test-Path Variable:IsWindows) { $IsWindows } else { [System.Environment]::OSVersion.Platform -match 'Win' }
if (-not $runningOnWindows) { throw 'Authenticode signing requires Windows.' }

$developmentSubject = 'CN=Yash Nalawde, O=Switch Handover Generator'
if ($env:CERT_PATH) {
    if (-not (Test-Path -LiteralPath $env:CERT_PATH -PathType Leaf)) { throw 'CERT_PATH does not identify a certificate file.' }
    $password = if ($env:CERT_PASS) { ConvertTo-SecureString $env:CERT_PASS -AsPlainText -Force } else { [securestring]::new() }
    $cert = [System.Security.Cryptography.X509Certificates.X509Certificate2]::new($env:CERT_PATH, $password)
} elseif ($env:SIGNING_CERT_THUMBPRINT) {
    $thumbprint = $env:SIGNING_CERT_THUMBPRINT -replace '\s', ''
    $cert = Get-Item -LiteralPath "Cert:\CurrentUser\My\$thumbprint" -ErrorAction Stop
} elseif ($AllowDevelopmentCertificate) {
    $cert = Get-ChildItem Cert:\CurrentUser\My -CodeSigningCert |
        Where-Object { $_.Subject -eq $developmentSubject -and $_.HasPrivateKey -and $_.NotAfter -gt (Get-Date) } |
        Sort-Object NotAfter -Descending | Select-Object -First 1
    if (-not $cert) {
        $cert = New-SelfSignedCertificate -Type CodeSigningCert -Subject $developmentSubject `
            -CertStoreLocation Cert:\CurrentUser\My -HashAlgorithm SHA256 -KeyAlgorithm RSA -KeyLength 3072 `
            -NotAfter (Get-Date).AddYears(3) -FriendlyName 'Switch Handover Generator Development Signing'
    }
} else {
    throw 'Public signing requires CERT_PATH/CERT_PASS or SIGNING_CERT_THUMBPRINT, or pass -AllowDevelopmentCertificate.'
}

if (-not $cert.HasPrivateKey -or $cert.NotBefore -gt (Get-Date) -or $cert.NotAfter -le (Get-Date)) {
    throw 'Signing certificate is expired, not yet valid, or has no private key.'
}

$selfSigned = $cert.Subject -eq $cert.Issuer
if (-not $AllowDevelopmentCertificate -and ($selfSigned -or -not $cert.Verify())) {
    throw 'Public signing requires a trusted certificate chain.'
}

if ($CheckCertificateOnly) {
    Write-Host "Signing identity ready; development certificate: $selfSigned"
    return
}

if (-not $FilePath -or -not (Test-Path -LiteralPath $FilePath -PathType Leaf)) {
    throw 'Signing target does not exist.'
}

$resolved = (Resolve-Path -LiteralPath $FilePath).Path
try {
    Set-AuthenticodeSignature -LiteralPath $resolved -Certificate $cert -HashAlgorithm SHA256 -TimestampServer $TimestampServer -ErrorAction Stop | Out-Null
} catch {
    if (-not ($AllowDevelopmentCertificate -and $selfSigned)) { throw }
    Write-Warning 'Timestamp unavailable for development signing; this artifact is for local testing only.'
    Set-AuthenticodeSignature -LiteralPath $resolved -Certificate $cert -HashAlgorithm SHA256 -ErrorAction Stop | Out-Null
}

$signature = Get-AuthenticodeSignature -LiteralPath $resolved
if ($signature.SignerCertificate.Thumbprint -ne $cert.Thumbprint) {
    throw 'Signature signer does not match the configured certificate.'
}

if ($CertificateOutputDirectory) {
    New-Item -ItemType Directory -Path $CertificateOutputDirectory -Force | Out-Null
    Export-Certificate -Cert $cert -FilePath (Join-Path $CertificateOutputDirectory 'SwitchHandoverGenerator_CodeSigning.cer') -Force | Out-Null
}

Write-Host "Signed $([IO.Path]::GetFileName($resolved)): $($signature.Status); timestamp: $($null -ne $signature.TimeStamperCertificate)"
