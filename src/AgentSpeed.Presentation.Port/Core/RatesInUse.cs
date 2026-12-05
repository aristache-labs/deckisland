using AgentSpeed.Core.Money;

namespace AgentSpeed.Core.Network;

// Port note: upstream's RatesInUse (ExchangeRateSync.cs) reduced to what the History view reads; DeckIsland keeps the rates itself.
/// <summary>The rates every displayed amount uses (METRICS 9.8): the last accepted rates, else the bundled fallback.</summary>
public sealed class RatesInUse(IReadOnlyDictionary<string, decimal> rates, long dateMs, string? provider = null)
{
    public RatesInUse(ExchangeRateSet? stored, FallbackRates fallback)
        : this(stored?.Rates ?? fallback.Rates, stored?.DateMs ?? 0, stored?.Provider) { }

    public IReadOnlyDictionary<string, decimal> Rates { get; } = rates;
    public long DateMs { get; } = dateMs;
    public string? Provider { get; } = provider;

    /// <summary>Units of <paramref name="code"/> per 1 USD (USD = 1).</summary>
    public decimal Rate(string code) => code == Currency.UsdCode ? 1 : Rates.TryGetValue(code, out var rate) ? rate : 1;
}
