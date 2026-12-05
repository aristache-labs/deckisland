# Builds agent-speed's traffic helper (one NativeAOT file) into artifacts/traffic-helper. DeckIsland.csproj embeds it from there, so the
# next build of DeckIsland can install it from Settings > Agent Speed > Network (one UAC prompt). Needs the VS C++ build tools.
[CmdletBinding()]
param([string]$AgentSpeed = 'C:\Personal\agent-speed', [string]$Output = (Join-Path (Split-Path $PSScriptRoot -Parent) 'artifacts/traffic-helper'))
$ErrorActionPreference = 'Stop'
$project = Join-Path $AgentSpeed 'windows/src/AgentSpeed.TrafficHelper/AgentSpeed.TrafficHelper.csproj'
if (!(Test-Path -LiteralPath $project)) { throw "agent-speed checkout not found: $project (pass -AgentSpeed)" }
# The NativeAOT link step looks for vswhere on PATH.
$env:PATH += ";${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer"
dotnet publish $project -c Release -r win-x64 -o $Output
if ($LASTEXITCODE -ne 0) { throw 'Traffic helper publish failed.' }
$exe = Join-Path $Output 'AgentSpeedTrafficHelper.exe'
Write-Host "Traffic helper: $exe"
$exe
