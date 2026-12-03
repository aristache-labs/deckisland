# Use a separate output directory per run. Optional marker file: replace its first line to label the phase.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$OutputDirectory,
    [int]$TargetProcessId = -1,
    [ValidateRange(1, 86400)][int]$DurationSeconds = 1200,
    [ValidateRange(1, 60)][int]$IntervalSeconds = 1,
    [string]$Scenario = 'idle',
    [string]$MarkerFile,
    [switch]$Gpu
)

$ErrorActionPreference = 'Stop'
if (-not ('DeckIslandPerf.Native' -as [type])) {
    Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;

namespace DeckIslandPerf {
    [StructLayout(LayoutKind.Sequential)]
    public struct IoCounters {
        public ulong ReadOperations, WriteOperations, OtherOperations, ReadBytes, WriteBytes, OtherBytes;
    }

    public static class Native {
        [StructLayout(LayoutKind.Sequential)]
        private struct LastInputInfo { public uint Size, Tick; }

        [DllImport("user32.dll")] private static extern bool GetLastInputInfo(ref LastInputInfo info);
        [DllImport("user32.dll", SetLastError = true)] public static extern uint GetGuiResources(IntPtr process, uint type);
        [DllImport("kernel32.dll")] public static extern bool GetProcessIoCounters(IntPtr process, out IoCounters counters);

        public static long InputIdleMilliseconds() {
            var info = new LastInputInfo { Size = (uint)Marshal.SizeOf(typeof(LastInputInfo)) };
            return GetLastInputInfo(ref info) ? (long)unchecked((uint)Environment.TickCount - info.Tick) : -1;
        }
    }
}
'@
}

$observer = [Diagnostics.Process]::GetCurrentProcess()
$sessionId = $observer.SessionId
$totalCores = [Environment]::ProcessorCount
$target = $null
if ($TargetProcessId -lt 0) {
    $running = @(Get-Process DeckIsland -ErrorAction SilentlyContinue | Where-Object SessionId -eq $sessionId)
    if ($running.Count -ne 1) { throw 'Expected one DeckIsland process in this session. Supply -TargetProcessId, or 0 for an app-off baseline.' }
    $target = $running[0]
}
if ($TargetProcessId -gt 0) {
    $target = Get-Process -Id $TargetProcessId
    if ($target.ProcessName -ne 'DeckIsland' -or $target.SessionId -ne $sessionId) { throw 'The target must be DeckIsland in this Windows session.' }
}
if ($TargetProcessId -eq 0 -and @(Get-Process DeckIsland -ErrorAction SilentlyContinue | Where-Object SessionId -eq $sessionId).Count) {
    throw 'Close DeckIsland in this Windows session before taking an app-off baseline.'
}

$directory = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutputDirectory)
$null = [IO.Directory]::CreateDirectory($directory)
$samplesPath = Join-Path $directory 'samples.csv'
$stream = [IO.File]::Open($samplesPath, [IO.FileMode]::CreateNew, [IO.FileAccess]::Write, [IO.FileShare]::Read)
$writer = [IO.StreamWriter]::new($stream, [Text.UTF8Encoding]::new($false))
$metadata = [ordered]@{
    start_utc = [DateTime]::UtcNow.ToString('o')
    scenario = $Scenario
    duration_seconds = $DurationSeconds
    interval_seconds = $IntervalSeconds
    session_id = $sessionId
    collector_pid = $observer.Id
    logical_processors = $totalCores
    target_pid = $(if ($target) { $target.Id } else { 0 })
    target_path = $(if ($target) { $target.Path })
    target_version = $(if ($target -and $target.Path) { [Diagnostics.FileVersionInfo]::GetVersionInfo($target.Path).ProductVersion })
    target_started_utc = $(if ($target) { $target.StartTime.ToUniversalTime().ToString('o') })
    gpu_requested = $Gpu.IsPresent
    status = 'running'
}
$settingsPath = Join-Path ([Environment]::GetFolderPath('LocalApplicationData')) 'DeckIsland\settings.json'
$gpuCounterPath = '\GPU Engine(*)\Utilization Percentage'
$gpuFailure = $null
$written = 0
$lastTime = $null
$lastAppCpu = $null
$lastObserverCpu = $null
$lastSharedCpu = @{}
$sharedNames = [ordered]@{
    dwm = 'dwm_cpu_core'; WmiPrvSE = 'wmiprvse_cpu_core'
    audiodg = 'audiodg_cpu_core'; 'DeckIsland.Sensors' = 'deckisland_sensors_cpu_core'
}
$watchedNames = @($sharedNames.Keys)
if (-not $target) { $watchedNames += 'DeckIsland' }
$settingsVersion = $null
$savedSettings = $null
$columns = $null
$clock = [Diagnostics.Stopwatch]::StartNew()
$nextSample = 0

try {
    $metadata | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $directory 'run.json') -Encoding UTF8
    while ($nextSample -lt $DurationSeconds) {
        $wait = $nextSample - $clock.Elapsed.TotalSeconds
        if ($wait -gt 0) { Start-Sleep -Milliseconds ([int][Math]::Ceiling($wait * 1000)) }
        $elapsed = $clock.Elapsed.TotalSeconds
        if ($elapsed -ge $DurationSeconds) { break }
        $step = if ($null -ne $lastTime) { $elapsed - $lastTime }
        $lastTime = $elapsed
        $nextSample = [Math]::Max($nextSample + $IntervalSeconds, ([Math]::Floor($elapsed / $IntervalSeconds) + 1) * $IntervalSeconds)

        $mark = $Scenario
        if ($MarkerFile -and [IO.File]::Exists($MarkerFile)) {
            try { $mark = Get-Content -LiteralPath $MarkerFile -Encoding UTF8 -TotalCount 1 } catch [IO.IOException] { }
        }
        $idle = [DeckIslandPerf.Native]::InputIdleMilliseconds()
        $changed = [IO.File]::GetLastWriteTimeUtc($settingsPath)
        if ($changed -ne $settingsVersion) {
            try {
                $savedSettings = if ([IO.File]::Exists($settingsPath)) {
                    Get-Content -LiteralPath $settingsPath -Raw -Encoding UTF8 | ConvertFrom-Json |
                        Select-Object DockEnabled, MemoryMode
                }
                $settingsVersion = $changed
            } catch { $savedSettings = $null }
        }
        $row = [ordered]@{
            utc = [DateTime]::UtcNow.ToString('o')
            elapsed_s = [Math]::Round($elapsed, 4)
            interval_s = $(if ($null -ne $step) { [Math]::Round($step, 4) })
            phase = $mark
            input_idle_s = $(if ($idle -ge 0) { [Math]::Round($idle / 1000, 3) })
            dock_enabled_saved = $(if ($savedSettings) { $savedSettings.DockEnabled })
            memory_mode_saved = $(if ($savedSettings) { $savedSettings.MemoryMode })
            app_pid = $null; app_cpu_core = $null; app_cpu_host_pct = $null
            app_working_bytes = $null; app_private_bytes = $null
            app_threads = $null; app_handles = $null; app_gdi = $null; app_user = $null
            app_read_bytes_total = $null; app_write_bytes_total = $null
            app_read_ops_total = $null; app_write_ops_total = $null
            app_gpu_engines_json = $null
        }
        if ($target) {
            $target.Refresh()
            if ($target.HasExited) { $metadata.status = 'target_exited'; break }
            $appCpu = $target.TotalProcessorTime.TotalSeconds
            if ($null -ne $step) {
                $row.app_cpu_core = [Math]::Round(($appCpu - $lastAppCpu) / $step, 5)
                $row.app_cpu_host_pct = [Math]::Round($row.app_cpu_core * 100 / $totalCores, 5)
            }
            $lastAppCpu = $appCpu
            $row.app_pid = $target.Id
            $row.app_working_bytes = $target.WorkingSet64
            $row.app_private_bytes = $target.PrivateMemorySize64
            $row.app_threads = $target.Threads.Count
            $row.app_handles = $target.HandleCount
            $row.app_gdi = [DeckIslandPerf.Native]::GetGuiResources($target.Handle, 0)
            $row.app_user = [DeckIslandPerf.Native]::GetGuiResources($target.Handle, 1)
            $io = [DeckIslandPerf.IoCounters]::new()
            if ([DeckIslandPerf.Native]::GetProcessIoCounters($target.Handle, [ref]$io)) {
                $row.app_read_bytes_total = $io.ReadBytes
                $row.app_write_bytes_total = $io.WriteBytes
                $row.app_read_ops_total = $io.ReadOperations
                $row.app_write_ops_total = $io.WriteOperations
            }
        }

        $observer.Refresh()
        $observerCpu = $observer.TotalProcessorTime.TotalSeconds
        $row.observer_cpu_core = if ($null -ne $step) { [Math]::Round(($observerCpu - $lastObserverCpu) / $step, 5) }
        $lastObserverCpu = $observerCpu
        $sharedCpu = @{}
        $deltas = @{}
        $appStarted = $false
        foreach ($process in @(Get-Process -Name $watchedNames -ErrorAction SilentlyContinue)) {
            try {
                $name = $process.ProcessName
                if ($name -eq 'DeckIsland') { $appStarted = $appStarted -or ($process.SessionId -eq $sessionId); continue }
                if ($name -eq 'dwm' -and $process.SessionId -ne $sessionId) { continue }
                $key = "$($process.Id):$($process.StartTime.Ticks)"
                $total = $process.TotalProcessorTime.TotalSeconds
                $sharedCpu[$key] = $total
                if ($lastSharedCpu.ContainsKey($key)) { $deltas[$name] += $total - $lastSharedCpu[$key] }
            } catch [System.Management.Automation.GetValueInvocationException] { } finally { $process.Dispose() }
        }
        if ($appStarted) { $metadata.status = 'target_started'; break }
        foreach ($name in $sharedNames.Keys) {
            $row[$sharedNames[$name]] = if ($deltas.ContainsKey($name)) { [Math]::Round($deltas[$name] / $step, 5) }
        }
        $lastSharedCpu = $sharedCpu

        if ($Gpu -and $target -and -not $gpuFailure) {
            try {
                $enginePattern = '^pid_' + $target.Id + '_'
                $samples = (Get-Counter -Counter $gpuCounterPath).CounterSamples | Where-Object InstanceName -Match $enginePattern
                $engines = [ordered]@{}
                foreach ($entry in $samples) { $engines[$entry.InstanceName] = [Math]::Round($entry.CookedValue, 4) }
                $row.app_gpu_engines_json = ConvertTo-Json -InputObject $engines -Compress
            } catch { $gpuFailure = $_.Exception.Message }
        }
        $csv = [pscustomobject]$row | ConvertTo-Csv -NoTypeInformation
        if (-not $columns) { $columns = $csv[0]; $writer.WriteLine($columns) }
        $writer.WriteLine($csv[1])
        $written++
        if ($written % 5 -eq 0 -or $written -eq 1) { $writer.Flush() }
    }
    if ($metadata.status -eq 'running') { $metadata.status = 'completed' }
} catch {
    $metadata.status = 'failed'
    $metadata.error = $_.Exception.Message
    throw
} finally {
    $writer.Dispose()
    $metadata.stop_utc = [DateTime]::UtcNow.ToString('o')
    $metadata.samples = $written
    $metadata.gpu_error = $gpuFailure
    $metadata | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $directory 'run.json') -Encoding UTF8
    if ($target) { $target.Dispose() }
    $observer.Dispose()
}
