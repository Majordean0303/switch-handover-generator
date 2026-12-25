param(
    [Parameter(Mandatory = $true)]
    [ValidatePattern('^\d+\.\d+\.\d+-beta\.\d+$')]
    [string]$Version,
    [switch]$SkipTests,
    [switch]$KeepOlderBetas
)

# Local lab beta: builds artifacts/beta/<Version>/ only.
# Never touches dist/, dist/update_manifest.json, CHANGELOG.md or git tags, and uploads nothing.
# The installer uses the BetaBuild AppId, so it installs side by side with the stable release,
# and the LOCAL_BETA build turns the in-app updater off.

$ErrorActionPreference = "Stop"
$Root = Split-Path -Parent (Split-Path -Parent $MyInvocation.MyCommand.Path)
$ProjectFile = Join-Path $Root "SwitchHandover.Desktop\SwitchHandover.Desktop.csproj"
$TestProjects = @(
    (Join-Path $Root "SwitchHandover.Tests\SwitchHandover.Tests.csproj"),
    (Join-Path $Root "SwitchHandover.UiTests\SwitchHandover.UiTests.csproj")
)
$ExeName = "SwitchHandover.Desktop"
$SetupBase = "SwitchHandoverGenerator"
$BetaRoot = Join-Path $Root "artifacts\beta"
$Out = Join-Path $BetaRoot $Version
$AppDir = Join-Path $Out "app"

# 2.2.0-beta.1 -> 2.2.0.1 (Windows file versions must be numeric).
$m = [regex]::Match($Version, '^(\d+\.\d+\.\d+)-beta\.(\d+)$')
$BaseVersion = $m.Groups[1].Value
$NumericVersion = "$BaseVersion.$($m.Groups[2].Value)"
$AssemblyVersion = "$BaseVersion.0"

$Dotnet = "dotnet"
$localDotnet = Join-Path $env:LOCALAPPDATA "Microsoft\dotnet\dotnet.exe"
if ($env:DOTNET_EXE -and (Test-Path $env:DOTNET_EXE)) { $Dotnet = $env:DOTNET_EXE }
elseif (Test-Path $localDotnet) {
    $Dotnet = $localDotnet
    $env:DOTNET_ROOT = Split-Path -Parent $localDotnet
}

$iscc = @("${env:LOCALAPPDATA}\Programs\Inno Setup 6\ISCC.exe", "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe", "${env:ProgramFiles}\Inno Setup 6\ISCC.exe") |
    Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $iscc) { throw "Inno Setup 6 (ISCC.exe) not found." }

$branch = (git -C $Root rev-parse --abbrev-ref HEAD).Trim()
$commit = (git -C $Root rev-parse --short HEAD).Trim()
$dirty = [bool](git -C $Root status --porcelain)
Write-Host "Beta $Version from $branch@$commit$(if ($dirty) { ' (uncommitted changes!)' })" -ForegroundColor Cyan

if (-not $SkipTests) {
    foreach ($testProject in $TestProjects) {
        Write-Host "`n>>> Running tests: $(Split-Path -Leaf $testProject)" -ForegroundColor Yellow
        & $Dotnet test $testProject -c Release --nologo
        if ($LASTEXITCODE -ne 0) { throw "Tests failed; beta not built." }
    }
}

if (Test-Path $Out) { Remove-Item -Recurse -Force $Out }
New-Item -ItemType Directory -Force -Path $AppDir | Out-Null

Write-Host "`n>>> Publishing win-x64 (LocalBeta)" -ForegroundColor Yellow
$publishOut = Join-Path ([IO.Path]::GetTempPath()) "SwitchHandoverBeta-$([guid]::NewGuid().ToString('N'))"
try {
    & $Dotnet publish $ProjectFile -c Release -r win-x64 --self-contained true -o $publishOut `
        /p:PublishSingleFile=true /p:IncludeNativeLibrariesForSelfExtract=true /p:EnableCompressionInSingleFile=true `
        /p:SatelliteResourceLanguages=en /p:DebugType=none /p:DebugSymbols=false /p:IncludeSourceRevisionId=false `
        /p:LocalBeta=true "/p:Version=$Version" "/p:AssemblyVersion=$AssemblyVersion" "/p:FileVersion=$NumericVersion"
    if ($LASTEXITCODE -ne 0) { throw "Publish failed." }
    Get-ChildItem $publishOut | ForEach-Object { Copy-Item $_.FullName -Destination $AppDir -Recurse -Force }
} finally {
    if (Test-Path $publishOut) { Remove-Item -Recurse -Force $publishOut -ErrorAction SilentlyContinue }
}
Get-ChildItem $AppDir -Recurse -Include *.pdb, *.cs, *.csproj, *.sln | Remove-Item -Force
if (-not (Test-Path (Join-Path $AppDir "$ExeName.exe"))) { throw "Published executable missing." }

Write-Host "`n>>> Building side-by-side beta installer" -ForegroundColor Yellow
Push-Location $Root
try {
    & $iscc /DBetaBuild "/DMyAppVersion=$Version" "/DMyAppNumericVersion=$BaseVersion" "/DMyAppFileVersion=$NumericVersion" `
        "/DMyAppSourceDir=$AppDir" "/DMyAppOutputDir=$Out" "installer.iss" /Q
    if ($LASTEXITCODE -ne 0) { throw "Inno Setup compilation failed." }
} finally { Pop-Location }
$setup = Join-Path $Out "${SetupBase}_Setup_v$Version.exe"
if (-not (Test-Path $setup)) { throw "Beta installer missing: $setup" }

$zip = Join-Path $Out "$SetupBase-$Version-win-x64.zip"
& (Join-Path $PSScriptRoot 'zip-windows.ps1') -Path (Get-ChildItem -LiteralPath $AppDir).FullName -Destination $zip

@"
Switch Handover Generator $Version (local lab beta)
Built from $branch@$commit on $(Get-Date -Format 'yyyy-MM-dd HH:mm')$(if ($dirty) { ' WITH UNCOMMITTED CHANGES' })

Install: run ${SetupBase}_Setup_v$Version.exe. It installs per user as "Switch Handover Generator (Local Beta)"
next to the stable app and does not replace it. Uninstall it from Windows Settings > Apps.
Portable: unzip $SetupBase-$Version-win-x64.zip and run $ExeName.exe.
The in-app updater is turned off in this build.
Shared with the stable app: the credential vault, live captures and settings.json under %LOCALAPPDATA%\SwitchHandover.
Unsigned: Windows SmartScreen will warn; choose More info > Run anyway.
Verify downloads against SHA256SUMS.txt.
"@ | Set-Content -Encoding utf8 (Join-Path $Out "BETA-TEST.txt")

Get-ChildItem $Out -File | Where-Object Name -ne "SHA256SUMS.txt" | Sort-Object Name | ForEach-Object {
    "$((Get-FileHash $_.FullName -Algorithm SHA256).Hash.ToLowerInvariant())  $($_.Name)"
} | Set-Content -Encoding ascii (Join-Path $Out "SHA256SUMS.txt")

if (-not $KeepOlderBetas) {
    Get-ChildItem $BetaRoot -Directory | Where-Object Name -ne $Version | Remove-Item -Recurse -Force
}

$info = [Diagnostics.FileVersionInfo]::GetVersionInfo((Join-Path $AppDir "$ExeName.exe"))
Write-Host "`nBeta ready in $Out (nothing uploaded; dist/ and update manifest untouched)" -ForegroundColor Green
Write-Host "  ProductVersion: $($info.ProductVersion)   FileVersion: $($info.FileVersion)"
Get-ChildItem $Out -File | Format-Table Name, @{ n = "MB"; e = { [math]::Round($_.Length / 1MB, 2) } } -AutoSize
