# Builds DeckIsland's traffic helper (one NativeAOT file) into artifacts/traffic-helper. DeckIsland.csproj embeds it from there, so the
# next build of DeckIsland can install it from Settings > Agent Speed > Network (one UAC prompt). Needs the VS C++ build tools.
[CmdletBinding()]
param([string]$Output = (Join-Path (Split-Path $PSScriptRoot -Parent) 'artifacts/traffic-helper'))
$ErrorActionPreference = 'Stop'
$project = Join-Path (Split-Path $PSScriptRoot -Parent) 'src/DeckIsland.TrafficHelper/DeckIsland.TrafficHelper.csproj'
# The NativeAOT link step looks for vswhere on PATH.
$env:PATH += ";${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer"
dotnet publish $project -c Release -r win-x64 -o $Output
if ($LASTEXITCODE -ne 0) { throw 'Traffic helper publish failed.' }
$exe = Join-Path $Output 'DeckIslandTrafficHelper.exe'
Write-Host "Traffic helper: $exe"
$exe
