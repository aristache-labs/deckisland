using DeckIsland.Core;
using DeckIsland.Core.AgentSpeed;

namespace DeckIsland;

// Agent Speed: one engine fed by the transcript watcher, started the first time a speed orb is built.
public partial class App
{
    private SpeedEngine? _speed;
    private SpeedFeed? _speedWatcher;

    internal SpeedEngine Speed => _speed ??= new SpeedEngine(SpeedPrice) { Enabled = id => !Settings.SpeedDisabled.Contains(id) };
    internal int SpeedFound(AgentSpeed.Core.Monitoring.PortFamily family) => _speedWatcher?.Found(family) ?? 0;
    internal int SpeedFilesWatched => _speedWatcher?.FilesWatched ?? 0;

    internal bool WantsSpeed => ShownSettings.Any(settings => settings.ShowsAgentSpeed(CompactStyle.Notch) || settings.ShowsAgentSpeed(CompactStyle.Capsule));

    internal void EnsureSpeedWatcher() => _speedWatcher ??= new SpeedFeed(Speed, family => Settings.SpeedFolders.TryGetValue(family, out var folders) ? folders : null);

    internal void PreviewSpeed() { foreach (var deck in Decks) deck.StartSpeedDemo(); }

    private void StopSpeed() { _speedWatcher?.Dispose(); _speedWatcher = null; }

    // The record's cost in USD, or null for a model without a price. A SpeedResponse counts every input token together; the
    // price table wants the categories apart.
    private decimal? SpeedPrice(SpeedResponse r)
    {
        var uncached = Math.Max(0, r.Input - r.CacheRead - r.CacheWrite);
        var entry = new TokenEntry(r.Key, DateTimeOffset.FromUnixTimeMilliseconds(r.EndMs), r.Model, uncached, r.CacheRead, r.CacheWrite - r.CacheWrite1h, r.CacheWrite1h, r.Output);
        return Prices?.Estimate(entry);
    }

    // Money per second in the Converter's base currency; USD with a "$" when no rate is known.
    internal (decimal Amount, string Symbol) SpeedMoney(double usd, string baseCode)
    {
        if (baseCode != "USD" && Rates?.Convert((decimal)usd, "USD", baseCode) is { } converted) return (converted, SpeedSymbol(baseCode));
        return ((decimal)usd, "$");
    }

    internal static string SpeedSymbol(string code) => code switch { "EUR" => "€", "USD" => "$", "GBP" => "£", "JPY" or "CNY" => "¥", "RON" => "lei", _ => code };
}
