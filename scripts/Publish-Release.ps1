[CmdletBinding()]
param(
    [ValidatePattern('^\d+\.\d+\.\d+(-(alpha|beta)\.\d+)?$')][string]$Version = ((Get-Content -Raw -Encoding utf8 -LiteralPath (Join-Path (Split-Path $PSScriptRoot -Parent) 'package.json') | ConvertFrom-Json).version),
    [string]$ReleaseNotes,
    [string]$OutputDirectory = 'artifacts/releases'
)
$ErrorActionPreference = 'Stop'
# A default from package.json is not checked by ValidatePattern.
if ($Version -notmatch '^\d+\.\d+\.\d+(-(alpha|beta)\.\d+)?$') { throw "Version '$Version' is not x.y.z (or x.y.z-alpha.n / -beta.n)." }
$projectRoot = Split-Path $PSScriptRoot -Parent
. (Join-Path $PSScriptRoot 'ReleaseNotes.ps1')
. (Join-Path $PSScriptRoot 'PortablePackage.ps1')
Push-Location $projectRoot
try {
    if (!$ReleaseNotes) { $ReleaseNotes = "releases/$Version.md" }
    $notesPath = (Resolve-Path -LiteralPath $ReleaseNotes).Path
    $outputPath = [IO.Path]::GetFullPath($(if ([IO.Path]::IsPathRooted($OutputDirectory)) { $OutputDirectory } else { Join-Path $projectRoot $OutputDirectory }))
    $publishPath = Join-Path $projectRoot ".artifacts/release-build/$Version-$([Guid]::NewGuid().ToString('N'))"
    New-Item -ItemType Directory -Force -Path $publishPath, $outputPath | Out-Null
    # Each version gets a clean output folder, so files of an earlier release never end up in this one.
    Get-ChildItem -LiteralPath $outputPath -File | Remove-Item
    # The sensor service is not in the installer: DeckIsland downloads it from this release when the user turns enhanced sensors on,
    # and accepts it only if it matches the SHA-256 written into DeckIsland here (Native.SensorSetup).
    $sensorsPath = "$publishPath-sensors"
    dotnet publish src/DeckIsland.Sensors/DeckIsland.Sensors.csproj -c Release -r win-x64 --self-contained true -p:Version=$Version -p:PublishSingleFile=true -p:PublishTrimmed=true -p:EnableCompressionInSingleFile=true -o $sensorsPath
    if ($LASTEXITCODE -ne 0) { throw 'Sensor service publish failed.' }
    $sensors = Copy-Item -LiteralPath (Join-Path $sensorsPath 'DeckIsland.Sensors.exe') -Destination $outputPath -PassThru
    $sensorsSha256 = (Get-FileHash -LiteralPath $sensors.FullName -Algorithm SHA256).Hash.ToLowerInvariant()
    # The traffic helper (agent-speed's NativeAOT service) is embedded in DeckIsland and installed only on the user's click.
    $trafficHelper = & (Join-Path $PSScriptRoot 'Build-TrafficHelper.ps1') | Select-Object -Last 1
    # brim-notify and brim.exe (DeckIsland's command line) share the application's self-contained runtime: published first into
    # the same folder, so the application's own publish lays its runtime over them.
    dotnet publish src/DeckIsland.Notify/DeckIsland.Notify.csproj -c Release -r win-x64 --self-contained true -p:Version=$Version -o $publishPath
    if ($LASTEXITCODE -ne 0) { throw 'brim-notify publish failed.' }
    dotnet publish src/DeckIsland.Cli/DeckIsland.Cli.csproj -c Release -r win-x64 --self-contained true -p:Version=$Version -o $publishPath
    if ($LASTEXITCODE -ne 0) { throw 'brim publish failed.' }
    dotnet publish src/DeckIsland/DeckIsland.csproj -c Release -r win-x64 --self-contained true -p:Version=$Version -p:PublishSingleFile=false -p:SensorsSha256=$sensorsSha256 -p:TrafficHelperExe=$trafficHelper -o $publishPath
    if ($LASTEXITCODE -ne 0) { throw 'Application publish failed.' }

    foreach ($required in @(
        'DeckIsland.InputMethods.Native.dll',
        'mods/timers/module.json',
        'mods/timers/DeckIsland.Timers.dll',
        'mods/timers/DeckIsland.Timers.Core.dll'
    )) {
        if (!(Test-Path -LiteralPath (Join-Path $publishPath $required) -PathType Leaf)) {
            throw "Application publish omitted a required release file: $required"
        }
    }
    $iscc = & (Join-Path $PSScriptRoot 'Get-InnoSetup.ps1')
    & $iscc -qp "-dAppVersion=$Version" "-dSourceDir=$publishPath" "-o$outputPath" installer/DeckIsland.iss
    if ($LASTEXITCODE -ne 0) { throw 'Installer compilation failed.' }
    $installer = Get-Item -LiteralPath (Join-Path $outputPath "DeckIsland-$Version-Setup.exe")
    $portable = New-PortablePackage -SourceDir $publishPath -Destination (Join-Path $outputPath "DeckIsland-$Version-Portable-x64.zip")
    # The app reads update.json from the latest release and verifies the package against it before using it. file, size and
    # sha256 describe the installer, as every installed version expects; portable describes the zip for portable copies.
    $manifest = [ordered]@{
        version = $Version
        notes = Read-ReleaseNotes $notesPath
        file = $installer.Name
        size = $installer.Length
        sha256 = (Get-FileHash -LiteralPath $installer.FullName -Algorithm SHA256).Hash.ToLowerInvariant()
        portable = [ordered]@{
            file = $portable.Name
            size = $portable.Length
            sha256 = (Get-FileHash -LiteralPath $portable.FullName -Algorithm SHA256).Hash.ToLowerInvariant()
        }
    }
    [IO.File]::WriteAllText((Join-Path $outputPath 'update.json'), ($manifest | ConvertTo-Json -Depth 5), [Text.UTF8Encoding]::new($false))
    Get-ChildItem -LiteralPath $outputPath -File | Where-Object Name -ne 'SHA256SUMS.txt' | ForEach-Object {
        '{0}  {1}' -f (Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash.ToLowerInvariant(), $_.Name
    } | Set-Content -LiteralPath (Join-Path $outputPath 'SHA256SUMS.txt') -Encoding utf8
    Write-Output "Release artifacts: $outputPath"
    Write-Output "Published application for validation: $publishPath"
}
finally { Pop-Location }
