// A source row's live network readout on the Agent Speed page (agent-speed DESIGN 10, MIT, © 2026 zoefix; see THIRD-PARTY-NOTICES).
using AgentSpeed.Core;
using AgentSpeed.Core.Traffic;

namespace DeckIsland.Core.AgentSpeed;

public enum TrafficReadoutState { Off, Unavailable, Waiting, Measured }

public readonly record struct TrafficReadout(TrafficReadoutState State, string Text);

public static class SpeedTrafficReadout
{
    // Measuring off, the helper unavailable, no sample pair yet, or a measured rate (a measured zero included). Machine-wide traffic
    // is System Monitor's and never shows here.
    public static TrafficReadout For(TrafficSnapshot snapshot, SourceKind source, bool includeTools, bool bits)
    {
        if (!snapshot.Enabled || snapshot.ProcessState.Kind == ProcessTrafficKind.Off)
            return new(TrafficReadoutState.Off, Loc.T("网络未测量", "Network off"));
        if (snapshot.ProcessState.Kind == ProcessTrafficKind.Unavailable)
            return new(TrafficReadoutState.Unavailable, Loc.T("网络助手不可用", "Helper unavailable"));
        // A source without an entry is a measured zero once sampling has a pair (or stands by because no agent process runs).
        var rate = snapshot.Sources.TryGetValue(source, out var traffic) ? traffic.Live(includeTools)
            : snapshot.ProcessState.Kind == ProcessTrafficKind.Standby
              || (snapshot.ProcessState.Kind == ProcessTrafficKind.Running && snapshot.MachineLive is not null) ? TrafficRate.Zero : null;
        return rate is { } r
            ? new(TrafficReadoutState.Measured, "↓ " + TrafficFormat.Rate(r.Rx, bits) + "  ↑ " + TrafficFormat.Rate(r.Tx, bits))
            : new(TrafficReadoutState.Waiting, Loc.T("等待采样…", "Waiting for sample…"));
    }
}
