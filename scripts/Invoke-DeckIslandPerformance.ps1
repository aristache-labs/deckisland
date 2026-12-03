# Run in an interactive, dedicated local Windows account. The profile marker gates all active probes.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$TestAccount,
    [Parameter(Mandatory)][ValidateSet('Configure', 'Startup', 'AppOff', 'Idle', 'Interaction', 'Settings', 'Clipboard')][string]$Action,
    [Parameter(Mandatory)][string]$OutputDirectory,
    [string]$Binary,
    [ValidateSet('Minimal', 'Representative')][string]$Profile = 'Representative',
    [ValidateSet('Saver', 'Balanced', 'Smooth')][string]$Mode = 'Balanced',
    [ValidateRange(1, 86400)][int]$DurationSeconds = 1200,
    [ValidateRange(1, 300)][int]$Cycles = 30,
    [ValidateRange(1, 2000)][int]$PauseMilliseconds = 350
)

$ErrorActionPreference = 'Stop'
if ($env:COMPUTERNAME -ne $env:USERDOMAIN -or $env:USERNAME -ne $TestAccount -or -not [Environment]::UserInteractive) {
    throw 'Sign in on a dedicated local Windows test account and specify its exact username.'
}
if ($Action -in 'Configure', 'Startup' -and (-not $Binary -or (Split-Path -Leaf $Binary) -ne 'DeckIsland.exe' -or -not (Test-Path -LiteralPath $Binary -PathType Leaf))) {
    throw 'Specify the DeckIsland.exe to benchmark with -Binary.'
}
$data = Join-Path ([Environment]::GetFolderPath('LocalApplicationData')) 'DeckIsland'
$settingsPath = Join-Path $data 'settings.json'
$profileMarker = Join-Path $data '.performance-test-profile'
$sessionId = (Get-Process -Id $PID).SessionId
$owner = [Security.Principal.WindowsIdentity]::GetCurrent().User.Value
$modes = @{ Saver = 0; Balanced = 1; Smooth = 2 }

if ($Action -eq 'Configure' -and -not (Test-Path -LiteralPath $data)) {
    $null = New-Item -ItemType Directory -Path $data
    [IO.File]::WriteAllText($profileMarker, $owner)
}
if (-not [IO.File]::Exists($profileMarker) -or [IO.File]::ReadAllText($profileMarker) -ne $owner) {
    throw 'The profile is unavailable for test data. Configure requires a fresh DeckIsland profile in the dedicated test account.'
}
$app = @(Get-Process -Name DeckIsland -ErrorAction SilentlyContinue | Where-Object SessionId -eq $sessionId)
$out = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutputDirectory)
$collector = Join-Path $PSScriptRoot 'Measure-DeckIsland.ps1'

if ($Action -eq 'Configure') {
    if ($app.Count) { throw 'Exit DeckIsland from the tray before writing the test fixture.' }
    $binaryPath = (Resolve-Path -LiteralPath $Binary).Path
    $version = [Diagnostics.FileVersionInfo]::GetVersionInfo($binaryPath).ProductVersion -split '\+', 2
    $enabled = $Profile -eq 'Representative'
    $fixture = [ordered]@{
        AppVersion = $version[0]; Language = 'en-US'; DockEnabled = $false; MemoryMode = $modes[$Mode]
        ShowTrayIcon = $true; LaunchAtStartup = $false; Style = 0; DefaultPage = 1
        UsagePage = $true; MusicPage = $enabled; MonitorPage = $enabled; ClipboardPage = $enabled
        Apps = @()
        WidgetsPage = $enabled; ScreenTimePage = $enabled; CapturePage = $enabled
        WeatherEnabled = $false; WeatherPage = $false; CalendarPage = $false; RemindersPage = $false
        DevicesPage = $false; CallsPage = $false; NotificationsPage = $false; VaultPage = $false
        ScratchpadPage = $false; ConverterPage = $false; TerminalPage = $false; ColourTool = $false
        NotchMusic = $enabled; NotchEqualizer = $enabled; NotchMonitor = $enabled; NotchSummary = $false
        CapsuleMusic = $false; CapsuleEqualizer = $false; CapsuleMonitor = $false; CapsuleSummary = $false
        MusicIndicatorProgress = $false; MonitorInterval = 1
        WeTypeClipboardSync = $false; DoubaoClipboardSync = $false; LanClipboardSync = $false; PhoneClipboardSync = $false
        ExpandHotkey = 'Ctrl+Shift+Alt+F8'; SettingsHotkey = 'Ctrl+Shift+Alt+F9'; Page3Hotkey = 'Ctrl+Shift+Alt+F10'
    }
    $null = [IO.Directory]::CreateDirectory($out)
    $json = [string]($fixture | ConvertTo-Json)
    [IO.File]::WriteAllText((Join-Path $out 'fixture.json'), $json)
    [IO.File]::WriteAllText($settingsPath, $json)
    return
}

if (-not ('DeckIslandPerf.Desktop' -as [type])) {
    Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
using System.Text;

namespace DeckIslandPerf {
    public static class Desktop {
        private delegate bool WindowCallback(IntPtr window, IntPtr data);
        [DllImport("user32.dll")] private static extern bool EnumWindows(WindowCallback callback, IntPtr data);
        [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr window);
        [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr window, out int pid);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowText(IntPtr window, StringBuilder text, int limit);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr SendMessageTimeout(IntPtr window, uint message, IntPtr wParam, IntPtr lParam, uint flags, uint timeout, out IntPtr result);
        [DllImport("user32.dll")] private static extern IntPtr OpenInputDesktop(uint flags, bool inherit, uint access);
        [DllImport("user32.dll")] private static extern bool CloseDesktop(IntPtr desktop);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern bool GetUserObjectInformation(IntPtr handle, int index, StringBuilder name, uint size, out uint needed);
        [DllImport("kernel32.dll")] private static extern uint WTSGetActiveConsoleSessionId();
        [DllImport("wtsapi32.dll", CharSet = CharSet.Unicode)] private static extern bool WTSQuerySessionInformation(IntPtr server, int session, int field, out IntPtr value, out int bytes);
        [DllImport("wtsapi32.dll")] private static extern void WTSFreeMemory(IntPtr value);

        private static bool SessionValueMatches(int session, int field, string expected) {
            IntPtr value;
            int bytes;
            if (!WTSQuerySessionInformation(IntPtr.Zero, session, field, out value, out bytes)) return false;
            try { return string.Equals(Marshal.PtrToStringUni(value), expected, StringComparison.OrdinalIgnoreCase); }
            finally { WTSFreeMemory(value); }
        }

        public static bool Active(int sessionId) {
            if (WTSGetActiveConsoleSessionId() != (uint)sessionId || !SessionValueMatches(sessionId, 5, Environment.UserName) ||
                !SessionValueMatches(sessionId, 7, Environment.UserDomainName)) return false;
            var handle = OpenInputDesktop(0, false, 1);
            if (handle == IntPtr.Zero) return false;
            try {
                var name = new StringBuilder(128);
                uint size;
                return GetUserObjectInformation(handle, 2, name, 256, out size) &&
                    string.Equals(name.ToString(), "Default", StringComparison.OrdinalIgnoreCase);
            } finally { CloseDesktop(handle); }
        }

        public static IntPtr Find(int pid, string title) {
            var result = IntPtr.Zero;
            EnumWindows((window, data) => {
                int owner;
                GetWindowThreadProcessId(window, out owner);
                if (owner != pid || !IsWindowVisible(window)) return true;
                var text = new StringBuilder(120);
                GetWindowText(window, text, text.Capacity);
                if (!string.Equals(text.ToString(), title, StringComparison.Ordinal)) return true;
                result = window;
                return false;
            }, IntPtr.Zero);
            return result;
        }

        public static bool Responds(IntPtr window) {
            IntPtr result;
            return SendMessageTimeout(window, 0, IntPtr.Zero, IntPtr.Zero, 0x22, 50, out result) != IntPtr.Zero;
        }
    }
}
'@
}

function Assert-DockOff($process) {
    $saved = Get-Content -LiteralPath $settingsPath -Raw -Encoding UTF8 | ConvertFrom-Json
    if ($saved.DockEnabled -ne $false -or [DeckIslandPerf.Desktop]::Find($process.Id, 'DeckIsland Dock') -ne [IntPtr]::Zero) {
        throw 'Dock is enabled or a DeckIsland Dock window exists. Discard this round.'
    }
    if ($saved.MemoryMode -ne $modes[$Mode]) { throw "Configure the $Mode fixture before measuring this phase." }
}

if (-not [DeckIslandPerf.Desktop]::Active($sessionId)) { throw 'The dedicated Windows console must be active and unlocked.' }
$null = [IO.Directory]::CreateDirectory($out)
if ($Action -eq 'AppOff') {
    & $collector -TargetProcessId 0 -DurationSeconds $DurationSeconds -Scenario 'app-off' -OutputDirectory $out
    return
}
if ($Action -eq 'Startup') {
    if ($app.Count) { throw 'Exit DeckIsland from the tray before taking a startup measurement.' }
    if ((Get-Content -LiteralPath $settingsPath -Raw | ConvertFrom-Json).DockEnabled -ne $false) { throw 'Configure the Dock-off test fixture first.' }
    $path = (Resolve-Path -LiteralPath $Binary).Path
    $timer = [Diagnostics.Stopwatch]::StartNew()
    $started = Start-Process -FilePath $path -WorkingDirectory (Split-Path $path) -PassThru
    $windowMs = $null
    $responsiveMs = $null
    while ($timer.ElapsedMilliseconds -lt 10000 -and -not $started.HasExited) {
        $hwnd = [DeckIslandPerf.Desktop]::Find($started.Id, 'DeckIsland')
        if ($hwnd -ne [IntPtr]::Zero) {
            if ($null -eq $windowMs) { $windowMs = [Math]::Round($timer.Elapsed.TotalMilliseconds, 1) }
            if ([DeckIslandPerf.Desktop]::Responds($hwnd)) { $responsiveMs = [Math]::Round($timer.Elapsed.TotalMilliseconds, 1); break }
        }
        Start-Sleep -Milliseconds 15
    }
    $result = if ($null -eq $windowMs) { 'window_missing' } elseif ($null -eq $responsiveMs) { 'window_unresponsive' } else { 'window_ready' }
    [pscustomobject]@{ utc = [DateTime]::UtcNow.ToString('o'); pid = $started.Id; window_ms = $windowMs; dispatch_ms = $responsiveMs; result = $result } |
        Export-Csv -LiteralPath (Join-Path $out 'startup.csv') -Append -NoTypeInformation
    if ($result -ne 'window_ready') { throw "DeckIsland startup timed out: $result." }
    Assert-DockOff $started
    return
}

if ($app.Count -ne 1) { throw 'Start exactly one DeckIsland build in the dedicated session.' }
$target = $app[0]
Assert-DockOff $target
if ($Action -eq 'Idle') {
    & $collector -TargetProcessId $target.Id -DurationSeconds $DurationSeconds -Scenario "$Profile-$Mode-idle" -OutputDirectory $out
    Assert-DockOff $target
    return
}

if ([Threading.Thread]::CurrentThread.GetApartmentState() -ne 'STA') { throw 'Start PowerShell with -STA for interactive probes.' }
Add-Type -AssemblyName System.Windows.Forms, System.Drawing
if ($Action -eq 'Clipboard') {
    for ($index = 1; $index -le 130; $index++) {
        if (-not [DeckIslandPerf.Desktop]::Active($sessionId) -or $target.HasExited) { throw "Clipboard stopped after $($index - 1) inputs." }
        if ($index -le 100) { [Windows.Forms.Clipboard]::SetText(('DeckIsland performance fixture {0:D3}' -f $index)) }
        else {
            $bitmap = [Drawing.Bitmap]::new(1920, 1080)
            $graphics = [Drawing.Graphics]::FromImage($bitmap)
            try {
                $graphics.Clear([Drawing.Color]::FromArgb(50, $index, 190))
                [Windows.Forms.Clipboard]::SetImage($bitmap)
            } finally { $graphics.Dispose(); $bitmap.Dispose() }
        }
        Start-Sleep -Milliseconds $PauseMilliseconds
    }
    Assert-DockOff $target
    return
}

$settingsTest = $Action -eq 'Settings'
if (-not $settingsTest) {
    Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes, WindowsBase
    $uia = [Windows.Automation.AutomationElement]
    $panelCondition = [Windows.Automation.PropertyCondition]::new($uia::AutomationIdProperty, 'SettingsButton')
}
$interactionPath = Join-Path $out 'interactions.csv'
for ($index = 1; $index -le $Cycles; $index++) {
    $chord = if ($settingsTest) { '^+%{F9}' } elseif ($Profile -eq 'Representative' -and $index % 2 -eq 0) { '^+%{F10}' } else { '^+%{F8}' }
    foreach ($open in @($true, $false)) {
        if (-not [DeckIslandPerf.Desktop]::Active($sessionId) -or $target.HasExited) { throw "Interaction stopped at cycle $index." }
        $hwnd = [DeckIslandPerf.Desktop]::Find($target.Id, 'DeckIsland')
        if ($hwnd -eq [IntPtr]::Zero) { throw 'DeckIsland window disappeared.' }
        $timer = [Diagnostics.Stopwatch]::StartNew()
        [Windows.Forms.SendKeys]::SendWait($chord)
        $visible = $null
        do {
            if ([DeckIslandPerf.Desktop]::Responds($hwnd)) {
                if ($settingsTest) { $visible = [DeckIslandPerf.Desktop]::Find($target.Id, 'DeckIsland Settings') -ne [IntPtr]::Zero }
                else {
                    $element = $uia::FromHandle($hwnd).FindFirst([Windows.Automation.TreeScope]::Descendants, $panelCondition)
                    $visible = $null -ne $element -and -not $element.Current.IsOffscreen -and $element.Current.IsEnabled
                }
            }
            if ($visible -eq $open) { break }
            Start-Sleep -Milliseconds 30
        } while ($timer.ElapsedMilliseconds -lt 2000)
        $observed = $visible -eq $open -and $timer.ElapsedMilliseconds -lt 2000
        [pscustomobject]@{ utc = [DateTime]::UtcNow.ToString('o'); cycle = $index; expanded = $open;
            control_ms = [Math]::Round($timer.Elapsed.TotalMilliseconds, 1); observed = $observed } |
            Export-Csv -LiteralPath $interactionPath -Append -NoTypeInformation
        if (-not $observed) { throw "$Action failed to transition at cycle $index." }
        Start-Sleep -Milliseconds $PauseMilliseconds
    }
    if ($index % 10 -eq 0) { Assert-DockOff $target }
}
Assert-DockOff $target
