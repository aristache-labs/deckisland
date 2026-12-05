// Feeds SpeedEngine from the ported agent-speed parsers (AgentSpeed.Port, MIT, © 2026 zoefix; see THIRD-PARTY-NOTICES).
using AgentSpeed.Core.Monitoring;

namespace DeckIsland.Core.AgentSpeed;

public sealed class SpeedFeed : IDisposable
{
    private readonly SpeedEngine _engine;
    private readonly PortMonitor _monitor;
    private readonly Dictionary<string, SpeedActions> _actions = [];

    // custom: the folders chosen in settings for a family (its lower-case name: codex, claude, gemini, antigravity, kimi, grokbuild),
    // or null for its default folders; asked again at every scan.
    public SpeedFeed(SpeedEngine engine, Func<string, IReadOnlyList<string>?> custom, global::AgentSpeed.Core.Pricing.PriceBook? pricing = null, global::AgentSpeed.Core.Quota.Estimate.QuotaEstimator? estimator = null)
    {
        _engine = engine;
        _monitor = new PortMonitor(family => custom(Key(family)) ?? PortMonitor.DefaultRoots(family), engine.Enabled, pricing, estimator);
        _monitor.Response += OnResponse;
        _monitor.Agent += OnAgent;
        _monitor.AgentRemoved += OnRemoved;
    }

    public static string Key(PortFamily family) => family.ToString().ToLowerInvariant();

    // What the Codex rollouts say about the account's rate limits; the quota monitor reads it.
    public global::AgentSpeed.Core.Quota.CodexQuotaCollector CodexQuota => _monitor.CodexQuota;

    public int FoundSource(string sourceId, PortFamily family) => _monitor.FoundSource(sourceId, family);

    public int Found(PortFamily family) => _monitor.Found(family);
    public int FilesWatched => Enum.GetValues<PortFamily>().Sum(_monitor.Found);

    private void OnResponse(PortResponse r, bool completion, bool seeded) =>
        _engine.Upsert(new SpeedResponse(r.Key, r.Source, r.AgentId, r.Model ?? "", r.StartMs, r.EndMs, r.Input, r.CacheRead, r.CacheWrite, r.CacheWrite1h, r.Output, r.Final)
        { FirstMs = r.FirstMs, Reasoning = r.Reasoning, Requests = r.Requests, CostMicroUsd = r.CostMicroUsd });

    private void OnAgent(PortAgent a)
    {
        var phase = a.Phase switch { "Generating" => SpeedPhase.Generating, "Tools" => SpeedPhase.Tools, _ => SpeedPhase.Idle };
        _engine.SetAgent(new SpeedAgent(a.Id, a.Source, a.Project ?? "", a.Model ?? "", phase, 0, a.InFlightStartMs, a.LastLineMs ?? 0) { Effort = a.Effort, EffortConfigured = a.EffortConfigured, Speed = a.Speed });
        if (!_actions.TryGetValue(a.Id, out var actions)) { _actions[a.Id] = actions = new SpeedActions(); _engine.SetActions(a.Id, actions); }
        actions.Replace(a.Actions.Select((x, i) => new SpeedAction(a.Id + "#" + (x.AtMs + i), x.AtMs, x.ResultMs, x.Failed) { Tool = x.Tool, Digest = x.Digest, Seeded = x.Seeded }));
    }

    private void OnRemoved(string id) { _actions.Remove(id); _engine.RemoveAgent(id); }

    public void Dispose() => _monitor.Dispose();
}
