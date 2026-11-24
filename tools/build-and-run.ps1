# Debug build and launch PatientVision.
#   .\tools\build-and-run.ps1 [-FullScreen] [-NoBuild] [-- extra app args]
param(
    [switch]$FullScreen,
    [switch]$NoBuild,
    [Parameter(ValueFromRemainingArguments = $true)][string[]]$AppArgs
)
$ErrorActionPreference = "Stop"
$RepoRoot = Split-Path -Parent $PSScriptRoot
Set-Location $RepoRoot

Get-Process -Name PatientVision -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
if (-not $NoBuild) {
    . (Join-Path $PSScriptRoot "dotnet-env.ps1")
    dotnet build src\PatientVision.App\PatientVision.App.csproj -c Debug -p:Platform=x64 -nologo -v:minimal
    if ($LASTEXITCODE -ne 0) { throw "build failed" }
}

$exe = Join-Path $RepoRoot "src\PatientVision.App\bin\x64\Debug\net8.0-windows10.0.19041.0\PatientVision.exe"
$argsList = @()
if ($FullScreen) { $argsList += "--fullscreen" }
if ($AppArgs) { $argsList += $AppArgs }
$p = if ($argsList.Count) { Start-Process -FilePath $exe -ArgumentList $argsList -PassThru } else { Start-Process -FilePath $exe -PassThru }
Start-Sleep -Seconds 3
if ($p.HasExited) {
    $log = Join-Path $env:LOCALAPPDATA "PatientVision\crash.log"
    if (Test-Path $log) { Get-Content $log -Tail 40 }
    throw "PatientVision terminated immediately (exit $($p.ExitCode))"
}
Write-Host "PatientVision running (pid $($p.Id))"
