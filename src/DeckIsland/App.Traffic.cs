using AgentSpeed.Core;
using AgentSpeed.Core.Traffic;
using AgentSpeed.Core.Traffic.Monitor;
using DeckIsland.Core.AgentSpeed;

namespace DeckIsland;

// Network traffic of the agents (METRICS 10): machine totals from the Windows counters, per-process ones from the helper service when the
// user installed it. Measuring starts only while the setting is on, and the history of it goes to the same store as the daily history.
public partial class App
{
    private TrafficMonitor? _speedTraffic;

    internal TrafficHub SpeedTrafficHub { get; } = new();

    internal TrafficSnapshot SpeedTrafficSnapshot => SpeedTrafficHub.Snapshot;

    // Starts or stops the measuring as the setting says; called when the page is used and when the settings change.
    internal void EnsureSpeedTraffic()
    {
        if (!Settings.SpeedTraffic || !OperatingSystem.IsWindows()) { StopSpeedTraffic(); return; }
        if (_speedTraffic is not null) return;
        try
        {
            var path = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DeckIsland", "agent-speed-history.sqlite");
            _speedTraffic = TrafficMonitor.CreateForWindows(SpeedTrafficHub, path, TrafficLog);
            _speedTraffic.Start(true);
            _speedTraffic.SetDetailDemand(true);
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.IO.IOException or PlatformNotSupportedException or UnauthorizedAccessException)
        {
            _speedTraffic = null;
        }
    }

    // Why the helper could not be used is written here, so "Helper unavailable" can be traced.
    private static void TrafficLog(string line)
    {
        try
        {
            System.IO.File.AppendAllText(System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DeckIsland", "traffic-helper.log"),
                DateTime.Now.ToString("HH:mm:ss ") + line + Environment.NewLine);
        }
        catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException) { }
    }

    // The agents the measuring attributes processes to (METRICS 10.6), refreshed with the history's peak timer.
    private void UpdateTrafficAgents(SpeedSnapshot snapshot)
    {
        if (_speedTraffic is null) return;
        _speedTraffic.UpdateAgents([.. snapshot.Rows.Select(a => new AgentStatus(a.Key, SpeedKind(a.Source) ?? SourceKind.ClaudeCode, a.Project, a.Model,
            a.Phase switch { SpeedPhase.Generating => AgentPhase.Generating, SpeedPhase.Tools => AgentPhase.Tools, _ => AgentPhase.Idle }, a.ParentKey is not null,
            DateTimeOffset.FromUnixTimeMilliseconds(Math.Max(0, snapshot.TodayPeakAtMs)), a.ParentKey))]);
    }

    private void StopSpeedTraffic() { _speedTraffic?.Flush(); _speedTraffic?.Dispose(); _speedTraffic = null; }
}
