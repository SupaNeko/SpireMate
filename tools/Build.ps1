[CmdletBinding()]
param(
    [string]$GameDir = 'D:\steam\steamapps\common\Slay the Spire 2',
    [switch]$Lab,
    [switch]$Package
)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$game = (Resolve-Path -LiteralPath $GameDir).ProviderPath
$assembly = Join-Path $game 'data_sts2_windows_x86_64\sts2.dll'
if ((Get-FileHash -LiteralPath $assembly -Algorithm SHA256).Hash -ne '3FB1FA1BF0249087B706A5D0F062A60579E2F5B08DF4EE477DDD6F2607F654D5') {
    throw 'Expected Slay the Spire 2 Windows v0.111.1 (cc1f9462). Port and test the private API bindings before changing the game version.'
}
if ($Lab -and $Package) { throw 'Integration builds cannot be shipped.' }
Push-Location $root
try {
    $env:DOTNET_CLI_HOME = Join-Path $root '.work\cli'
    $env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
    $env:DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE = 'true'
    $env:DOTNET_NOLOGO = '1'
    New-Item -ItemType Directory -Force -Path '.work\refs' | Out-Null
    dotnet build tools/Publicizer/Publicizer.csproj -c Release -p:UseSharedCompilation=false
    if ($LASTEXITCODE) { throw 'Reference tool compilation failed.' }
    dotnet tools/Publicizer/bin/Release/net9.0/Publicizer.dll "$assembly" .work/refs/sts2.dll
    if ($LASTEXITCODE) { throw 'Could not build the local reference.' }
    dotnet build SpireMate.csproj -c Release "-p:GameDir=$game" -p:UseSharedCompilation=false
    if ($LASTEXITCODE) { throw 'Mod compilation failed.' }
    if ($Lab) {
        dotnet tools/Publicizer/bin/Release/net9.0/Publicizer.dll bin/Release/net9.0/SpireMate.dll .work/refs/SpireMate.dll
        if ($LASTEXITCODE) { throw 'Could not prepare mod reference.' }
        dotnet build tests/Driver/SpireMateHarness.csproj -c Release "-p:GameDir=$game" -p:UseSharedCompilation=false
        if ($LASTEXITCODE) { throw 'Could not build isolated driver.' }
    }
    if ($Package) {
        python tools/Package.py
        if ($LASTEXITCODE) { throw 'Packaging failed.' }
        python tests/smoke.py
        if ($LASTEXITCODE) { throw 'Package verification failed.' }
    }
} finally {
    Pop-Location
}
