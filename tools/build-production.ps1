<#
.SYNOPSIS
    Production build of PatientVision (Win): clean Release build + unit tests, self-contained publish,
    then mirror the result to the distribution folder.

.DESCRIPTION
    Same shape as the build-production.ps1 of CardioSimulator / NeoCryBaby. The build and publish itself is
    tools\build.ps1 (Release, x64, self-contained, with the WinUI .xbf/.pri publish fix) into
    artifacts\publish; this script adds the up-front safety checks, the delivery step and the developer docs
    (list in $deliveryDocs, copied to -DocsPath).

    The delivery is a robocopy mirror: files that did not change are not rewritten (so Google Drive does not
    re-upload them), stale files from an older build are removed. The output folder is only touched after the
    build and the tests have passed, so a failed run leaves the previous delivery intact.

    .\tools\build-production.ps1                              # -> <My Drive>\PatientVision\WinVersion\Full
    .\tools\build-production.ps1 -OutputPath D:\drop\PV       # somewhere else
    .\tools\build-production.ps1 -SkipTests

.PARAMETER OutputPath
    Delivery folder. Created if missing (its drive must be mounted). An existing non-empty folder that does
    not already hold the app is refused, because the mirror deletes whatever else is in it; pass -Force to
    override that.
    Default: PatientVision\WinVersion\Full in Google Drive's My Drive folder. Google Drive for desktop names
    that folder in the Windows display language ("My Drive", Russian "Moy disk", ...), so it is looked up on the
    drive labelled "Google Drive" (G: if none is): the top-level folder that already holds PatientVision\,
    else "My Drive".

.PARAMETER DocsPath
    Folder for the developer docs listed in $deliveryDocs. Plain copy, not a mirror: the folder is shared by every
    platform, so other files in it are left alone; unchanged docs are not rewritten.
    Default: PatientVision\docs in My Drive (next to WinVersion\ and AndroidVersion\), when -OutputPath is left
    out too. With a custom -OutputPath the docs are delivered only if -DocsPath is given.
#>
param(
    # Not allowed to be empty: an empty path would resolve relative to the repo root. Leaving it out
    # selects the Google Drive default (see above).
    [ValidateNotNullOrEmpty()]
    [string]$OutputPath,
    [ValidateNotNullOrEmpty()]
    [string]$DocsPath,
    [switch]$SkipTests,
    [switch]$Force
)

$ErrorActionPreference = "Stop"

# This script lives in tools\; the repo root (the Win folder) is its parent.
$RepoRoot = Split-Path -Parent $PSScriptRoot
Set-Location $RepoRoot

function Find-PvDriveDelivery {
    $sub = "PatientVision\WinVersion\Full"
    $drives = @(Get-PSDrive -PSProvider FileSystem | Where-Object { $_.Description -eq 'Google Drive' } | ForEach-Object { $_.Root })
    if (-not $drives) { $drives = @('G:\') }
    foreach ($d in $drives) {
        if (-not (Test-Path -LiteralPath $d)) { continue }
        # Skip Google Drive's hidden service folders (.shortcut-targets-by-id, $RECYCLE.BIN, ...).
        $top = @(Get-ChildItem -LiteralPath $d -Directory -Force -ErrorAction SilentlyContinue | Where-Object { $_.Name -notmatch '^[.$]' })
        $hit = $top | Where-Object { Test-Path -LiteralPath (Join-Path $_.FullName 'PatientVision') } | Select-Object -First 1
        if (-not $hit) { $hit = $top | Where-Object { $_.Name -eq 'My Drive' } | Select-Object -First 1 }
        if ($hit) { return (Join-Path $hit.FullName $sub) }
    }
    throw "Could not find Google Drive's My Drive folder (looked on $($drives -join ', '); is Google Drive running?). Pass -OutputPath."
}
if (-not $PSBoundParameters.ContainsKey('OutputPath')) {
    $OutputPath = Find-PvDriveDelivery
    # <My Drive>\PatientVision\WinVersion\Full -> <My Drive>\PatientVision\docs
    if (-not $PSBoundParameters.ContainsKey('DocsPath')) { $DocsPath = Join-Path (Split-Path -Parent (Split-Path -Parent $OutputPath)) 'docs' }
}

# Developer and user docs (Russian), relative to the PatientVision root (the parent of Win).
$deliveryDocs = @(
    'docs\protocol\network-overview-ru.pdf',
    'docs\user-guide-ru.md',
    'docs\protocol\controller-protocol-ru.md',
    'docs\spec\functional-requirements.md',
    'docs\spec\parameters-reference.md',
    'docs\spec\parameters-table.md',
    'docs\spec\alarm-rules.md',
    'docs\testing\flaui-automation-id-map.md',
    'docs\releases\2026-12-07_build_changelog_and_known_limitations.md'
)

# The shipped file name is defined once in Directory.Build.props (<AppBrandFileName>).
$brand = ([regex]::Match((Get-Content -Raw (Join-Path $RepoRoot 'Directory.Build.props')), '<AppBrandFileName>\s*([^<]+?)\s*</AppBrandFileName>')).Groups[1].Value
if (-not $brand) { throw "Could not read <AppBrandFileName> from Directory.Build.props" }

$staging = Join-Path $RepoRoot "artifacts\publish"

# --- Validate the target before the (multi-minute) build -------------------------------------------------
# GetUnresolvedProviderPathFromPSPath rather than Resolve-Path: the folder usually does not exist yet.
$target = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutputPath).TrimEnd('\')
$root = [System.IO.Path]::GetPathRoot($target)
$fullRoot = $RepoRoot.TrimEnd('\')

if ($target.Length -le $root.TrimEnd('\').Length) { throw "Refusing to deliver into a drive root: '$target'" }
if (-not (Test-Path -LiteralPath $root)) { throw "Drive '$root' is not available (is Google Drive running?), cannot deliver to '$target'" }
foreach ($p in @($fullRoot, $staging)) {
    if ($target -ieq $p -or $target.StartsWith($p + '\', [StringComparison]::OrdinalIgnoreCase) -or $p.StartsWith($target + '\', [StringComparison]::OrdinalIgnoreCase)) {
        throw "Delivery folder '$target' overlaps the repository / build output '$p'."
    }
}
if ((Test-Path -LiteralPath $target) -and -not $Force) {
    $existing = Get-ChildItem -LiteralPath $target -Force | Where-Object { $_.Name -ne 'desktop.ini' }
    if ($existing -and -not (Test-Path -LiteralPath (Join-Path $target "$brand.exe"))) {
        throw "'$target' is not empty and holds no $brand.exe. The mirror would delete its contents; pass -Force if that is intended."
    }
}

$docsTarget = $null
if ($DocsPath) {
    $docsTarget = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($DocsPath).TrimEnd('\')
    # Inside the mirrored delivery the docs would be deleted by the next build; inside the repo they would be committed.
    foreach ($p in @($target, $fullRoot, $staging)) {
        if ($docsTarget -ieq $p -or $docsTarget.StartsWith($p + '\', [StringComparison]::OrdinalIgnoreCase)) {
            throw "Docs folder '$docsTarget' is inside '$p'; pick a folder outside the delivery and the repository."
        }
    }
    foreach ($doc in $deliveryDocs) {
        $src = Join-Path (Split-Path -Parent $RepoRoot) $doc
        if (-not (Test-Path -LiteralPath $src)) { throw "Delivery doc missing: $src" }
    }
}

Write-Host "=== $brand Production Build (Release / x64, self-contained) ===" -ForegroundColor Cyan
try {
    $commit = (& git -C $RepoRoot rev-parse --short HEAD 2>$null)
    $dirty = (& git -C $RepoRoot status --porcelain 2>$null)
    if ($commit) { Write-Host "Source: commit $commit$(if ($dirty) { ' + uncommitted changes' })" -ForegroundColor Yellow }
    if ($dirty) { Write-Host "Warning: working tree has uncommitted changes; this build is not reproducible from git." -ForegroundColor Yellow }
} catch { }

# --- Build, test, publish --------------------------------------------------------------------------------
# -Clean: production never reuses stale bin\obj or an old publish folder.
$buildArgs = @{ Configuration = "Release"; Platform = "x64"; Publish = $true; Clean = $true }
if ($SkipTests) { $buildArgs.SkipTests = $true }
& (Join-Path $PSScriptRoot "build.ps1") @buildArgs

# --- Check the publish output before it replaces the delivery --------------------------------------------
if (-not (Test-Path -LiteralPath (Join-Path $staging "$brand.exe"))) { throw "$brand.exe missing from $staging" }
if (-not (Test-Path -LiteralPath (Join-Path $staging "$brand.pri"))) { throw "$brand.pri missing from $staging (the app would crash at startup)" }
if (-not (Get-ChildItem -LiteralPath $staging -Recurse -Filter *.xbf | Select-Object -First 1)) { throw "No compiled XAML (*.xbf) in $staging (the app would crash at startup)" }

# --- Deliver ---------------------------------------------------------------------------------------------
Write-Host "Delivering to $target ..." -ForegroundColor Green
New-Item -ItemType Directory -Path $target -Force | Out-Null
# /MIR mirrors (adds, updates, removes stale); desktop.ini is Google Drive's own and is left alone.
robocopy $staging $target /MIR /XF desktop.ini /R:3 /W:2 /NFL /NDL /NP /NJH
if ($LASTEXITCODE -ge 8) { throw "robocopy failed with exit code $LASTEXITCODE" }
$global:LASTEXITCODE = 0

# --- Developer docs (plain copy; unchanged files are skipped so Google Drive does not re-upload them) -----
if ($docsTarget) {
    New-Item -ItemType Directory -Path $docsTarget -Force | Out-Null
    foreach ($doc in $deliveryDocs) {
        $src = Join-Path (Split-Path -Parent $RepoRoot) $doc
        $dest = Join-Path $docsTarget (Split-Path -Leaf $src)
        if ((Test-Path -LiteralPath $dest) -and (Get-FileHash -LiteralPath $dest).Hash -eq (Get-FileHash -LiteralPath $src).Hash) { continue }
        Copy-Item -LiteralPath $src -Destination $dest -Force
        Write-Host "Doc: $dest"
    }
}

$size = (Get-ChildItem -LiteralPath $target -Recurse -File | Measure-Object Length -Sum).Sum / 1MB
Write-Host ""
Write-Host "=== Production build completed successfully! ===" -ForegroundColor Cyan
Write-Host ("Full: {0}\{1}.exe ({2:N0} MB)" -f $target, $brand, $size) -ForegroundColor Cyan
if ($docsTarget) { Write-Host "Docs: $docsTarget" -ForegroundColor Cyan }
