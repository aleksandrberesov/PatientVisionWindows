<#
.SYNOPSIS
    Make `dotnet` resolve to a .NET 8 SDK for this PowerShell session. Dot-sourced by every tools\ script
    that builds; also usable by hand before plain dotnet commands:  . .\tools\dotnet-env.ps1

.DESCRIPTION
    1. The dotnet on PATH, if it has an 8.0 SDK (a normal machine-wide install): nothing is changed.
    2. Otherwise the private VLN toolchain <VLN root>\.tools\dotnet-8 (D:\VLN_Project\.tools\dotnet-8, i.e.
       ..\..\.tools from the Win folder), set up the same way as .tools\build-virtualrobot.ps1: SDK, CLI home
       and NuGet caches all stay inside .tools.
    3. Otherwise whatever SDK the dotnet on PATH has, with a warning. No SDK at all is an error.
    In case 2 the variables stay set for the rest of the PowerShell session that ran the script.
#>

function Get-PvDotnetSdkVersions([string]$DotnetExe) {
    if (-not $DotnetExe -or -not (Test-Path -LiteralPath $DotnetExe)) { return @() }
    # Windows PowerShell turns native stderr into terminating errors under "Stop"; a host without any SDK
    # is an expected answer here, not a failure.
    $ErrorActionPreference = 'Continue'
    $versions = @(& $DotnetExe --list-sdks 2>$null | ForEach-Object { ("$_" -split ' ')[0] } | Where-Object { $_ })
    $global:LASTEXITCODE = 0
    return $versions
}

function Use-PvDotnetSdk {
    $pathDotnet = (Get-Command dotnet -CommandType Application -ErrorAction SilentlyContinue | Select-Object -First 1).Source
    $pathSdks = Get-PvDotnetSdkVersions $pathDotnet
    if ($pathSdks | Where-Object { $_ -like '8.0.*' }) { return }

    $tools = [System.IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..\..\.tools'))
    $private = Join-Path $tools 'dotnet-8'
    $privateSdk = Get-PvDotnetSdkVersions (Join-Path $private 'dotnet.exe') | Where-Object { $_ -like '8.0.*' } | Select-Object -Last 1
    if ($privateSdk) {
        $env:DOTNET_ROOT = $private
        if (($env:PATH -split ';') -notcontains $private) { $env:PATH = "$private;$env:PATH" }
        $env:DOTNET_CLI_HOME = Join-Path $tools 'cli-home'
        $env:NUGET_PACKAGES = Join-Path $tools 'nuget\packages'
        $env:NUGET_HTTP_CACHE_PATH = Join-Path $tools 'nuget\http-cache'
        $env:NUGET_PLUGINS_CACHE_PATH = Join-Path $tools 'nuget\plugins-cache'
        $env:DOTNET_NOLOGO = '1'
        $env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
        Write-Host "Using the private .NET SDK $privateSdk from $private" -ForegroundColor DarkGray
        return
    }

    if ($pathSdks) {
        Write-Warning "No .NET 8 SDK found (looked on PATH and in $private); building with SDK $($pathSdks[-1]) from $pathDotnet."
        return
    }
    $where = if ($pathDotnet) { "$pathDotnet has no SDK" } else { "no dotnet on PATH" }
    throw "No .NET SDK found: $where, and $private holds no 8.0 SDK. Install the .NET 8 SDK (8.0.4xx) or unpack it into $private."
}

Use-PvDotnetSdk
