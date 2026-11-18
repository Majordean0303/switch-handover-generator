param([ValidateSet('Debug','Release')][string]$Configuration='Release')
$ErrorActionPreference='Stop'
if($env:LOCALAPPDATA -and (Test-Path (Join-Path $env:LOCALAPPDATA 'Microsoft\dotnet\sdk'))){$env:DOTNET_ROOT=Join-Path $env:LOCALAPPDATA 'Microsoft\dotnet';$env:PATH="$env:DOTNET_ROOT;$env:PATH"}
$root=Split-Path -Parent $PSScriptRoot
& (Join-Path $PSScriptRoot 'test-core.ps1') -Configuration $Configuration
if($LASTEXITCODE -ne 0){exit $LASTEXITCODE}
foreach($project in @('SwitchHandover.Cli','SwitchHandover.Desktop')){
 $log=Join-Path $root "artifacts/$project-build.log"
 & dotnet build (Join-Path $root "$project/$project.csproj") -c $Configuration -m:1 --nologo *> $log
 if($LASTEXITCODE -ne 0){Write-Host "Build FAILED: $project. Log: $log";exit 1}
 Write-Host "Build PASSED: $project"
}

& (Join-Path $PSScriptRoot 'test-ui.ps1') -Configuration $Configuration
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
