using AgentSpeed.Core.Parsing;
using AgentSpeed.Core.Pricing;

namespace AgentSpeed.Core.Tests;

// What the live feed and the history share: one book, the day's bound table, fast prices and an unresolved price (METRICS 9.7).
public sealed class PriceBookParityTests
{
    private static readonly TokenCounts Tokens = new(Input: 1000, CachedInput: 900, Output: 400);

    [Fact]
    public void FastModeIsPricedAboveStandard()
    {
        var book = new PriceBook();
        var standard = book.Cost("claude-opus-5-5", null, Tokens, null, fast: false, "2026-11-30");
        var fast = book.Cost("claude-opus-5-5", null, Tokens, null, fast: true, "2026-11-30");
        Assert.NotNull(standard);
        Assert.True(fast > standard);
    }

    [Fact]
    public void AnUnknownModelHasNoPrice()
    {
        Assert.Null(new PriceBook().Cost("claude-made-up-9", null, Tokens, null, fast: false, "2026-11-30"));
    }

    [Fact]
    public void ADayKeepsTheTableItWasBoundTo()
    {
        var book = new PriceBook();
        var version = book.VersionForDay("2026-11-30");
        Assert.Equal(version, book.BoundVersion("2026-11-30"));
        Assert.Equal(book.Cost("claude-opus-5-5", null, Tokens, null, false, "2026-11-30"), book.Cost("claude-opus-5-5", null, Tokens, null, false, "2026-11-30"));
    }
}
