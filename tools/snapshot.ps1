# Build (optional) and render a headless snapshot of the monitor, then compare it with the concept.
#   .\tools\snapshot.ps1                 -> artifacts\snapshot\snapshot.png + comparison files
#   .\tools\snapshot.ps1 -NoBuild -Seconds 12
param(
    [switch]$NoBuild,
    [double]$Seconds = 30,
    [string]$Out = ""
)
$ErrorActionPreference = "Stop"
$RepoRoot = Split-Path -Parent $PSScriptRoot
Set-Location $RepoRoot
if (-not $Out) { $Out = Join-Path $RepoRoot "artifacts\snapshot" }
New-Item -ItemType Directory -Force $Out | Out-Null

if (-not $NoBuild) {
    . (Join-Path $PSScriptRoot "dotnet-env.ps1")
    dotnet build src\PatientVision.App\PatientVision.App.csproj -c Debug -p:Platform=x64 -nologo -v:minimal
    if ($LASTEXITCODE -ne 0) { throw "build failed" }
}

$exe = Join-Path $RepoRoot "src\PatientVision.App\bin\x64\Debug\net8.0-windows10.0.19041.0\PatientVision.exe"
$png = Join-Path $Out "snapshot.png"
if (Test-Path $png) { Remove-Item $png }
$p = Start-Process -FilePath $exe -ArgumentList @("--snapshot", "`"$png`"", "--snapshot-seconds", "$Seconds") -PassThru -Wait
if ($p.ExitCode -ne 0 -or -not (Test-Path $png)) {
    $log = Join-Path $env:LOCALAPPDATA "PatientVision\snapshot-error.log"
    if (Test-Path $log) { Get-Content $log }
    throw "snapshot failed (exit $($p.ExitCode))"
}
python (Join-Path $PSScriptRoot "compare_concept.py") $png $Out
Write-Host "Snapshot: $png"
