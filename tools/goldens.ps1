# Render the golden snapshots (one per scenario) into ..\docs\spec\golden\ — the reference images the
# Android port is compared against (docs\plans\android\prompts\09_parity_verification.md).
#   .\tools\goldens.ps1 [-NoBuild] [-Out <dir>]
param([switch]$NoBuild, [string]$Out = "")
$ErrorActionPreference = "Stop"
$RepoRoot = Split-Path -Parent $PSScriptRoot
Set-Location $RepoRoot
if (-not $Out) { $Out = Join-Path (Split-Path -Parent $RepoRoot) "docs\spec\golden" }
New-Item -ItemType Directory -Force $Out | Out-Null

Get-Process -Name PatientVision -ErrorAction SilentlyContinue | Stop-Process -Force
if (-not $NoBuild) {
    . (Join-Path $PSScriptRoot "dotnet-env.ps1")
    dotnet build src\PatientVision.App\PatientVision.App.csproj -c Debug -p:Platform=x64 -nologo -v:minimal
    if ($LASTEXITCODE -ne 0) { throw "build failed" }
}

$exe = Join-Path $RepoRoot "src\PatientVision.App\bin\x64\Debug\net8.0-windows10.0.19041.0\PatientVision.exe"
$scenarios = "default", "vtach", "hypoxia", "leads_off", "nbp_measuring", "audio_paused", "privacy", "standby", "frozen", "ru"
foreach ($s in $scenarios) {
    $png = Join-Path $Out "$s.png"
    $p = Start-Process -FilePath $exe -ArgumentList @("--snapshot", "`"$png`"", "--snapshot-seconds", "30", "--snapshot-scenario", $s) -PassThru -Wait
    if ($p.ExitCode -ne 0) {
        Get-Content (Join-Path $env:LOCALAPPDATA "PatientVision\snapshot-error.log") -ErrorAction SilentlyContinue
        throw "snapshot '$s' failed"
    }
    Write-Host "golden: $png"
}
