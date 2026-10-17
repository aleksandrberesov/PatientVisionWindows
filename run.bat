@echo off
rem Launch the last published build, or the Debug build if nothing was published.
set "PUB=%~dp0artifacts\publish\PatientVision.exe"
set "DBG=%~dp0src\PatientVision.App\bin\x64\Debug\net8.0-windows10.0.19041.0\PatientVision.exe"
if exist "%PUB%" (
    start "" "%PUB%" %*
) else if exist "%DBG%" (
    start "" "%DBG%" %*
) else (
    echo No build found. Run: powershell -ExecutionPolicy Bypass -File tools\build.ps1
    exit /b 1
)
