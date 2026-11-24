# Scripted UI check of the real window (no UI automation needed):
#   - launches PatientVision --selftest on loopback-only ports (no firewall prompt),
#   - captures the window with PrintWindow at 2 s (monitor), 6 s (Main Setup open), 11 s (HR setup open),
#   - prints the app's frame log, which must keep advancing while the dialogs are open.
#   .\tools\selftest.ps1 [-NoBuild]
param([switch]$NoBuild)
$ErrorActionPreference = "Stop"
$RepoRoot = Split-Path -Parent $PSScriptRoot
Set-Location $RepoRoot
$out = Join-Path $RepoRoot "artifacts\selftest"
New-Item -ItemType Directory -Force $out | Out-Null

Get-Process -Name PatientVision -ErrorAction SilentlyContinue | Stop-Process -Force
Start-Sleep -Milliseconds 500
if (-not $NoBuild) {
    . (Join-Path $PSScriptRoot "dotnet-env.ps1")
    dotnet build src\PatientVision.App\PatientVision.App.csproj -c Debug -p:Platform=x64 -nologo -v:minimal
    if ($LASTEXITCODE -ne 0) { throw "build failed" }
}

Add-Type -AssemblyName System.Drawing
Add-Type @"
using System;
using System.Runtime.InteropServices;
public static class PvCapture {
    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport("user32.dll")] public static extern bool PrintWindow(IntPtr h, IntPtr hdc, uint flags);
    [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
}
"@
[PvCapture]::SetProcessDPIAware() | Out-Null

function Capture([System.Diagnostics.Process]$p, [string]$file) {
    $p.Refresh()
    $h = $p.MainWindowHandle
    $r = New-Object PvCapture+RECT
    [PvCapture]::GetWindowRect($h, [ref]$r) | Out-Null
    $bmp = New-Object System.Drawing.Bitmap ($r.Right - $r.Left), ($r.Bottom - $r.Top)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $hdc = $g.GetHdc()
    [PvCapture]::PrintWindow($h, $hdc, 2) | Out-Null   # PW_RENDERFULLCONTENT: includes DirectComposition content
    $g.ReleaseHdc($hdc); $g.Dispose()
    $bmp.Save($file, [System.Drawing.Imaging.ImageFormat]::Png); $bmp.Dispose()
}

$exe = Join-Path $RepoRoot "src\PatientVision.App\bin\x64\Debug\net8.0-windows10.0.19041.0\PatientVision.exe"
Get-Process -Name PatientVision -ErrorAction SilentlyContinue | Stop-Process -Force
$p = Start-Process $exe -ArgumentList "--selftest --bind 127.0.0.1 --port 15001 --port 15002" -PassThru
$start = Get-Date
function WaitUntil([double]$sec) { while (((Get-Date) - $start).TotalSeconds -lt $sec) { Start-Sleep -Milliseconds 100 } }

WaitUntil 2.5; Capture $p (Join-Path $out "1_monitor.png")
WaitUntil 6.5; Capture $p (Join-Path $out "2_main_setup.png")
WaitUntil 11.5; Capture $p (Join-Path $out "3_hr_setup.png")
WaitUntil 18
if (-not $p.HasExited) { Stop-Process -Id $p.Id -Force; Write-Warning "app did not exit by itself" }

Get-Content (Join-Path $env:LOCALAPPDATA "PatientVision\selftest.log")
Write-Host "Captures: $out"
