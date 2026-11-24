# Build, test and optionally publish PatientVision (Win).
#   .\tools\build.ps1                      Debug build + tests
#   .\tools\build.ps1 -Configuration Release -Publish   self-contained publish to artifacts\publish
#   .\tools\build.ps1 -SkipTests -Clean
param(
    [string]$Configuration = "Debug",
    [string]$Platform = "x64",
    [switch]$SkipTests,
    [switch]$Publish,
    [switch]$Clean
)
$ErrorActionPreference = "Stop"
$RepoRoot = Split-Path -Parent $PSScriptRoot
Set-Location $RepoRoot
. (Join-Path $PSScriptRoot "dotnet-env.ps1")   # .NET 8 SDK: the one on PATH, else D:\VLN_Project\.tools\dotnet-8
$brand = ([regex]::Match((Get-Content -Raw (Join-Path $RepoRoot 'Directory.Build.props')), '<AppBrandFileName>\s*([^<]+?)\s*</AppBrandFileName>')).Groups[1].Value
function Exec { param([scriptblock]$ScriptBlock) & $ScriptBlock; if ($LASTEXITCODE -ne 0) { throw "Command failed with exit code $LASTEXITCODE" } }

$app = "src\PatientVision.App\PatientVision.App.csproj"
$tests = "tests\PatientVision.Core.Tests\PatientVision.Core.Tests.csproj"
$rid = "win-$Platform"

# A running instance locks the output DLLs.
Get-Process -Name $brand -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue

if ($Clean) {
    Get-ChildItem -Path src, tests -Include bin, obj -Recurse -Directory -ErrorAction SilentlyContinue | Remove-Item -Recurse -Force
    if (Test-Path artifacts\publish) { Remove-Item -Recurse -Force artifacts\publish }
}

if ($Publish) {
    Exec { dotnet restore $app -r $rid }
    # Self-contained so runtimeconfig.json matches the publish (otherwise "No frameworks were found").
    Exec { dotnet build $app -c $Configuration -r $rid --no-restore -p:Platform=$Platform -p:SelfContained=true -nologo -v:minimal }
}
else {
    Exec { dotnet build $app -c $Configuration -p:Platform=$Platform -nologo -v:minimal }
}

if (-not $SkipTests) {
    Exec { dotnet test $tests -c $Configuration -nologo -v:minimal }
}

if ($Publish) {
    $out = Join-Path $RepoRoot "artifacts\publish"
    Exec { dotnet publish $app -c $Configuration -r $rid --no-build -p:Platform=$Platform -p:PublishReadyToRun=false -p:PublishSingleFile=false -p:SelfContained=true --output $out -nologo -v:minimal }

    # WinUI 3 unpackaged publish fix: compiled XAML (*.xbf) and the .pri are not always published;
    # without them the app dies at startup in Microsoft.UI.Xaml.dll (0xC000027B).
    $bin = Join-Path $RepoRoot "src\PatientVision.App\bin\$Platform\$Configuration\net8.0-windows10.0.19041.0\$rid"
    Get-ChildItem $bin -Recurse -Filter *.xbf | ForEach-Object {
        $rel = $_.FullName.Substring($bin.Length).TrimStart('\')
        $dest = Join-Path $out $rel
        New-Item -ItemType Directory -Force (Split-Path $dest) | Out-Null
        Copy-Item $_.FullName $dest -Force
    }
    $pri = Join-Path $bin "$brand.pri"
    if (Test-Path $pri) { Copy-Item $pri $out -Force }

    $size = (Get-ChildItem $out -Recurse | Measure-Object Length -Sum).Sum / 1MB
    Write-Host ("Published: {0}\{1}.exe ({2:N0} MB)" -f $out, $brand, $size)
}
