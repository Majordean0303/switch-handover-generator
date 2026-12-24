param(
    [ValidateSet("all", "win-linux", "win", "mac", "linux", "win-x64", "osx-arm64", "osx-x64", "linux-x64", "linux-arm64")]
    [string]$Target = "all",
    [string]$Configuration = "Release",
    [string]$Version = "",
    [string]$Repo = "LazyAutomatar/Switch-Handover-Generator",
    [string]$Notes = "",
    [string]$OutputDirectory = "",
    [switch]$AllowDevelopmentCertificate,
    [switch]$UnsignedWindows
)

$ErrorActionPreference = "Stop"
if ($UnsignedWindows -and $AllowDevelopmentCertificate) {
    throw "Choose unsigned packaging or development signing, not both."
}

$ScriptDir = Split-Path -Parent $MyInvocation.MyCommand.Path
$ProjectDir = Join-Path $ScriptDir "SwitchHandover.Desktop"
$DistDir = if ($OutputDirectory) {
    [IO.Path]::GetFullPath($OutputDirectory, $ScriptDir)
} else {
    Join-Path $ScriptDir "dist"
}

$userDotnet = Join-Path $env:LOCALAPPDATA 'Microsoft\dotnet'
if ((Test-Path (Join-Path $userDotnet 'dotnet.exe')) -and -not (dotnet --list-sdks 2>$null)) {
    $env:DOTNET_ROOT = $userDotnet
    $env:PATH = "$userDotnet;$env:PATH"
}

if (-not $Version) {
    $csprojText = Get-Content (Join-Path $ProjectDir "SwitchHandover.Desktop.csproj") -Raw
    $Version = if ($csprojText -match '<Version>([^<]+)</Version>') { $Matches[1].Trim() } else { throw "Could not read <Version> from SwitchHandover.Desktop.csproj" }
}
if ($Version -notmatch '^\d+\.\d+\.\d+(-[0-9A-Za-z.]+)?$') {
    throw "Invalid release version: $Version"
}
$NumericVersion = ($Version -split '-')[0]

if (-not (Test-Path $DistDir)) {
    New-Item -ItemType Directory -Force -Path $DistDir | Out-Null
}

function Get-RelativePathCompat([string]$BasePath, [string]$FullPath) {
    $normBase = $BasePath.TrimEnd('\', '/') + [IO.Path]::DirectorySeparatorChar
    if ($FullPath.StartsWith($normBase, [StringComparison]::OrdinalIgnoreCase)) {
        return $FullPath.Substring($normBase.Length)
    }
    $baseUri = [Uri]$normBase
    $fullUri = [Uri]$FullPath
    return [Uri]::UnescapeDataString($baseUri.MakeRelativeUri($fullUri).ToString()).Replace('/', [IO.Path]::DirectorySeparatorChar)
}

function Compress-UnixPackage([string]$Root, [string]$Tree, [string]$Archive) {
    $files = Get-ChildItem -LiteralPath $Tree -Recurse -File
    $zip = $Archive.EndsWith('.zip', [StringComparison]::OrdinalIgnoreCase)
    if ([Environment]::OSVersion.Platform -eq [PlatformID]::Win32NT) {
        $index = New-TemporaryFile
        try {
            $entries = @('#mtree') + @(foreach ($file in $files) {
                $relative = (Get-RelativePathCompat $Root $file.FullName).Replace('\', '/')
                $escaped = [regex]::Replace($relative, '[\s#=\\]', {
                    param($match)
                    '\' + [Convert]::ToString([int][char]$match.Value, 8).PadLeft(3, '0')
                })
                $mode = if ($file.Name -ceq 'SwitchHandover.Desktop' -or $file.Extension -eq '.sh') { '0755' } else { '0644' }
                $time = ([DateTimeOffset]$file.LastWriteTimeUtc).ToUnixTimeSeconds()
                "./$escaped type=file mode=$mode time=$time"
            })
            [IO.File]::WriteAllLines($index.FullName, [string[]]$entries, [Text.UTF8Encoding]::new($false))
            Push-Location -LiteralPath $Root
            try {
                if ($zip) { & tar.exe -cf $Archive --format zip "@$($index.FullName)" }
                else { & tar.exe -czf $Archive --format pax "@$($index.FullName)" }
                if ($LASTEXITCODE -ne 0) { throw "Could not package $Tree (exit $LASTEXITCODE)." }
            } finally { Pop-Location }
        } finally { Remove-Item -LiteralPath $index.FullName -Force }
    } else {
        foreach ($file in $files) {
            $mode = if ($file.Name -ceq 'SwitchHandover.Desktop' -or $file.Extension -eq '.sh') { '0755' } else { '0644' }
            & chmod $mode $file.FullName
            if ($LASTEXITCODE -ne 0) { throw "Could not set permissions for $($file.Name)." }
        }
        Push-Location -LiteralPath $Root
        try {
            $relative = Get-RelativePathCompat $Root $Tree
            if ($zip) { & zip -q -r $Archive $relative }
            else { & tar -czf $Archive $relative }
            if ($LASTEXITCODE -ne 0) { throw "Could not package $Tree (exit $LASTEXITCODE)." }
        } finally { Pop-Location }
    }
}

function Get-InnoCompiler {
    $possiblePaths = @(
        "${env:LOCALAPPDATA}\Programs\Inno Setup 6\ISCC.exe",
        "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe",
        "${env:ProgramFiles}\Inno Setup 6\ISCC.exe"
    )
    foreach ($p in $possiblePaths) {
        if (Test-Path $p) { return $p }
    }
    $innoCmd = Get-Command "iscc" -ErrorAction SilentlyContinue
    if ($innoCmd) { return $innoCmd.Source }
    return $null
}

function Assert-CleanDirectory([string]$Path) {
    $leaks = Get-ChildItem -LiteralPath $Path -Recurse -File | Where-Object {
        $_.Extension -in @('.cs', '.pdb', '.csproj', '.sln')
    }
    if ($leaks) {
        throw "Source/debug artifacts found in publish output: $($leaks.Name -join ', ')"
    }
}

Write-Host "=================================================================" -ForegroundColor Cyan
Write-Host " Switch Handover Generator - Multi-Platform Packager" -ForegroundColor Cyan
Write-Host " Target: $Target | Version: $Version | Repo: $Repo" -ForegroundColor Cyan
Write-Host "=================================================================" -ForegroundColor Cyan

$buildWin = $Target -in @("all", "win-linux", "win", "win-x64")
$buildMacArm = $Target -in @("all", "mac", "osx-arm64")
$buildMacX64 = $Target -in @("all", "mac", "osx-x64")
$buildLinuxX64 = $Target -in @("all", "win-linux", "linux", "linux-x64")
$buildLinuxArm64 = $Target -in @("all", "win-linux", "linux", "linux-arm64")

if ($buildWin -and -not $UnsignedWindows) {
    & (Join-Path $ScriptDir 'scripts/sign-windows-artifact.ps1') -CheckCertificateOnly -AllowDevelopmentCertificate:$AllowDevelopmentCertificate
}

$packages = [System.Collections.Generic.List[object]]::new()
$primaryDownloadUrl = ""
$primarySha256 = ""
$primarySizeBytes = 0L

function Publish-Target([string]$Rid, [string]$Category, [string]$DisplayName) {
    Write-Host "`n>>> [Building $DisplayName] RID: $Rid..." -ForegroundColor Yellow
    $tempRoot = (Resolve-Path -LiteralPath ([IO.Path]::GetTempPath())).Path
    $publishOut = Join-Path $tempRoot "SwitchHandoverStage-$([guid]::NewGuid().ToString('N'))"
    New-Item -ItemType Directory -Path $publishOut | Out-Null

    try {
        & dotnet publish (Join-Path $ProjectDir 'SwitchHandover.Desktop.csproj') `
            -c $Configuration -r $Rid --self-contained true -o $publishOut `
            "/p:Version=$Version" `
            "/p:AssemblyVersion=$NumericVersion.0" `
            "/p:FileVersion=$NumericVersion.0" `
            /p:PublishSingleFile=true `
            /p:IncludeNativeLibrariesForSelfExtract=true `
            /p:EnableCompressionInSingleFile=true `
            /p:SatelliteResourceLanguages=en `
            /p:DebugType=none `
            /p:DebugSymbols=false `
            /p:IncludeSourceRevisionId=false `
            /p:ContinuousIntegrationBuild=true `
            "/p:PathMap=$ScriptDir=/src"

        if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed for $Rid" }
        Assert-CleanDirectory $publishOut

        if ($Category -eq "windows") {
            $winDir = Join-Path $DistDir "win-x64"
            if (Test-Path $winDir) { Remove-Item -LiteralPath $winDir -Recurse -Force }
            New-Item -ItemType Directory -Path $winDir -Force | Out-Null
            Copy-Item -Path "$publishOut\*" -Destination $winDir -Recurse -Force

            $mainExe = Join-Path $winDir "SwitchHandover.Desktop.exe"
            if (-not $UnsignedWindows) {
                & (Join-Path $ScriptDir 'scripts/sign-windows-artifact.ps1') -FilePath $mainExe -CertificateOutputDirectory $DistDir -AllowDevelopmentCertificate:$AllowDevelopmentCertificate
            }

            $distExe = Join-Path $DistDir "SwitchHandover.Desktop.exe"
            Copy-Item -LiteralPath $mainExe -Destination $distExe -Force

            $winZip = Join-Path $DistDir "SwitchHandoverGenerator-win-x64.zip"
            if (Test-Path $winZip) { Remove-Item -LiteralPath $winZip -Force }
            Compress-Archive -Path "$winDir\*" -DestinationPath $winZip -CompressionLevel Optimal

            $zipHash = (Get-FileHash $winZip -Algorithm SHA256).Hash.ToLowerInvariant()
            $zipLen = (Get-Item $winZip).Length
            $exeHash = (Get-FileHash $distExe -Algorithm SHA256).Hash.ToLowerInvariant()
            $exeLen = (Get-Item $distExe).Length

            $packages.Add([ordered]@{ platform = "win-x64"; packageType = "zip"; filename = "SwitchHandoverGenerator-win-x64.zip"; sha256 = $zipHash; bytes = $zipLen })
            $packages.Add([ordered]@{ platform = "win-x64"; packageType = "standalone"; filename = "SwitchHandover.Desktop.exe"; sha256 = $exeHash; bytes = $exeLen })

            $iscc = Get-InnoCompiler
            $issPath = Join-Path $ScriptDir "installer.iss"
            if ($iscc -and (Test-Path $issPath)) {
                Write-Host ">>> Compiling Inno Setup Installer..." -ForegroundColor Yellow
                & $iscc "/DMyAppVersion=$Version" "/DMyAppNumericVersion=$NumericVersion" "/DMyAppSourceDir=$winDir" "/DMyAppOutputDir=$DistDir" "$issPath" /Q
                if ($LASTEXITCODE -ne 0) { throw "Inno Setup failed with exit code $LASTEXITCODE" }

                $setupVer = Join-Path $DistDir "SwitchHandoverGenerator_Setup_v$Version.exe"
                $setupLatest = Join-Path $DistDir "SwitchHandoverGenerator_Setup.exe"
                if (-not (Test-Path $setupVer)) { throw "Expected installer missing: $setupVer" }
                if (-not $UnsignedWindows) {
                    & (Join-Path $ScriptDir 'scripts/sign-windows-artifact.ps1') -FilePath $setupVer -CertificateOutputDirectory $DistDir -AllowDevelopmentCertificate:$AllowDevelopmentCertificate
                }
                Copy-Item -LiteralPath $setupVer -Destination $setupLatest -Force

                $setupHash = (Get-FileHash $setupVer -Algorithm SHA256).Hash.ToLowerInvariant()
                $setupLen = (Get-Item $setupVer).Length
                $packages.Insert(0, [ordered]@{ platform = "win-x64"; packageType = "installer"; filename = "SwitchHandoverGenerator_Setup_v$Version.exe"; sha256 = $setupHash; bytes = $setupLen })

                $script:primaryDownloadUrl = "https://github.com/$Repo/releases/download/v$Version/SwitchHandoverGenerator_Setup_v$Version.exe"
                $script:primarySha256 = $setupHash
                $script:primarySizeBytes = $setupLen
            } else {
                # The in-app updater only accepts a verified Windows installer, so no manifest is written without one.
                Write-Warning "Inno Setup (ISCC.exe) not found; skipping installer build and update_manifest.json."
            }
        }
        elseif ($Category -eq "macos") {
            $macRoot = Join-Path $DistDir $Rid
            if (Test-Path $macRoot) { Remove-Item -LiteralPath $macRoot -Recurse -Force }
            $appDir = Join-Path $macRoot "SwitchHandoverGenerator.app"
            $macosDir = Join-Path $appDir "Contents\MacOS"
            $resDir = Join-Path $appDir "Contents\Resources"
            New-Item -ItemType Directory -Path $macosDir, $resDir -Force | Out-Null

            Copy-Item (Join-Path $ProjectDir "Info.plist") (Join-Path $appDir "Contents\Info.plist") -Force
            Copy-Item -Path "$publishOut\*" -Destination $macosDir -Recurse -Force
            if (Test-Path (Join-Path $ProjectDir "Assets\app.png")) {
                Copy-Item (Join-Path $ProjectDir "Assets\app.png") (Join-Path $resDir "app.png") -Force
            }

            $macZip = Join-Path $DistDir "SwitchHandoverGenerator-$Rid.zip"
            if (Test-Path $macZip) { Remove-Item -LiteralPath $macZip -Force }
            Compress-UnixPackage -Root $macRoot -Tree $appDir -Archive $macZip
            $packages.Add([ordered]@{ platform = $Rid; packageType = "zip"; filename = "SwitchHandoverGenerator-$Rid.zip"; sha256 = (Get-FileHash $macZip -Algorithm SHA256).Hash.ToLowerInvariant(); bytes = (Get-Item $macZip).Length })
        }
        elseif ($Category -eq "linux") {
            $linuxRoot = Join-Path $DistDir $Rid
            if (Test-Path $linuxRoot) { Remove-Item -LiteralPath $linuxRoot -Recurse -Force }
            $stageDir = Join-Path $linuxRoot "SwitchHandoverGenerator-$Rid"
            New-Item -ItemType Directory -Path $stageDir -Force | Out-Null
            Copy-Item -Path "$publishOut\*" -Destination $stageDir -Recurse -Force

            foreach ($script in @("install.sh", "uninstall.sh")) {
                $source = Join-Path $ProjectDir "Assets\$script"
                if (Test-Path $source) {
                    $text = [IO.File]::ReadAllText($source).Replace("`r`n", "`n").Replace("`r", "`n")
                    [IO.File]::WriteAllText((Join-Path $stageDir $script), $text, [Text.UTF8Encoding]::new($false))
                }
            }
            $iconPath = Join-Path $ProjectDir "Assets\app.png"
            if (Test-Path $iconPath) {
                Copy-Item -LiteralPath $iconPath -Destination (Join-Path $stageDir "app.png") -Force
            }

            $linuxTar = Join-Path $DistDir "SwitchHandoverGenerator-$Rid.tar.gz"
            if (Test-Path $linuxTar) { Remove-Item -LiteralPath $linuxTar -Force }
            Compress-UnixPackage -Root $linuxRoot -Tree $stageDir -Archive $linuxTar
            $packages.Add([ordered]@{ platform = $Rid; packageType = "tar.gz"; filename = "SwitchHandoverGenerator-$Rid.tar.gz"; sha256 = (Get-FileHash $linuxTar -Algorithm SHA256).Hash.ToLowerInvariant(); bytes = (Get-Item $linuxTar).Length })
        }
    }
    finally {
        if (Test-Path $publishOut) { Remove-Item -LiteralPath $publishOut -Recurse -Force -ErrorAction SilentlyContinue }
    }
}

if ($buildWin) { Publish-Target "win-x64" "windows" "Windows x64" }
if ($buildMacArm) { Publish-Target "osx-arm64" "macos" "macOS Apple Silicon" }
if ($buildMacX64) { Publish-Target "osx-x64" "macos" "macOS Intel x64" }
if ($buildLinuxX64) { Publish-Target "linux-x64" "linux" "Linux x64" }
if ($buildLinuxArm64) { Publish-Target "linux-arm64" "linux" "Linux ARM64" }

if ([string]::IsNullOrWhiteSpace($Notes)) {
    $changelogPath = Join-Path $ScriptDir "CHANGELOG.md"
    if (Test-Path $changelogPath) {
        $changelog = Get-Content $changelogPath -Raw
        $pattern = '(?ms)^## \[' + [regex]::Escape($Version) + '\][^\r\n]*\r?\n(.*?)(?=^## \[|\z)'
        $m = [regex]::Match($changelog, $pattern)
        if ($m.Success) { $Notes = $m.Groups[1].Value.Trim() }
    }
    if ([string]::IsNullOrWhiteSpace($Notes)) {
        $Notes = "Switch Handover Generator v$Version"
    }
}

if ($primaryDownloadUrl) {
    $manifest = [ordered]@{
        product = "Switch Handover Generator"
        version = $Version
        tag = "v$Version"
        title = "Switch Handover Generator v$Version"
        releaseUrl = "https://github.com/$Repo/releases/tag/v$Version"
        downloadUrl = $primaryDownloadUrl
        assetName = [IO.Path]::GetFileName($primaryDownloadUrl)
        sha256 = $primarySha256
        fileSizeBytes = $primarySizeBytes
        publishedAt = (Get-Date).ToUniversalTime().ToString("o")
        releaseNotes = $Notes
        developer = "Yash Nalawde"
        repository = "https://github.com/$Repo"
        packages = $packages
    }
    $manifestPath = Join-Path $DistDir "update_manifest.json"
    [IO.File]::WriteAllText($manifestPath, ($manifest | ConvertTo-Json -Depth 6), [Text.UTF8Encoding]::new($false))
    Write-Host "`nGenerated manifest: $manifestPath" -ForegroundColor Green
}

Write-Host "Packaging complete in $DistDir. No public release published." -ForegroundColor Green
