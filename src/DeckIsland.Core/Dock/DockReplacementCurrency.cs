using System.Globalization;

namespace DeckIsland.Core;

// The Exchange rate widget (Step 31), after Crest's MarketFaces and rateText: one unit's rate over its pair, the pair DeckIsland's
// converter shows, with five significant figures so the face keeps its width.
public static class DockReplacementCurrency
{
    /// <summary>The converter's pair: what it chose, else the base and USD (EUR when the base is USD).</summary>
    public static (string From, string To) Pair(string from, string to, string baseCode) =>
        (from.Length > 0 ? from : baseCode, to.Length > 0 ? to : baseCode == "USD" ? "EUR" : "USD");

    /// <summary>"1.1835", "0.84493", "4.9771", "143.21", "12,345" (at most five significant figures; whole above that).</summary>
    public static string RateText(decimal rate, CultureInfo culture)
    {
        if (rate <= 0) return "–";
        int whole = rate >= 1 ? (int)Math.Floor(Math.Log10((double)rate)) + 1 : 0;
        int decimals = whole >= 5 ? 0 : whole > 0 ? 5 - whole : 5 + LeadingZeros(rate);
        return Math.Round(rate, decimals, MidpointRounding.AwayFromZero).ToString("N" + decimals, culture);
    }

    // The zeros after the point before the first figure: 0.0123 has one.
    private static int LeadingZeros(decimal rate)
    {
        int zeros = 0;
        while (rate < 0.1m && zeros < 20) { rate *= 10; zeros++; }
        return zeros;
    }

    /// <summary>The widest the rate can be in its figures, every digit an 8, so a new reading moves nothing.</summary>
    public static string Widest(string text) => new([.. text.Select(c => char.IsDigit(c) ? '8' : c)]);
}
