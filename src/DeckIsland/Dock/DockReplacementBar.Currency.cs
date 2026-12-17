using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using DeckIsland.Core;
using C = DeckIsland.Core.DockReplacementCurrency;

namespace DeckIsland;

// The Exchange rate widget (Step 31), after Crest's CurrencyFace: one unit's rate over its pair, the pair the island's Converter shows,
// from DeckIsland's own rates (App.Rates, read once a day). A click opens the Converter. The face is shared with the Widgets page's
// version card, which draws it with a sample.
internal sealed partial class DockReplacementBar
{
    private FrameworkElement CurrencyItem() => TimeItem("currency", CurrencyFace, present: on =>
    {
        if (on) Host.Rates.Changed += Redraw; else Host.Rates.Changed -= Redraw;
    });

    private (FrameworkElement?, string?) CurrencyFace()
    {
        var s = Host.Settings;
        var rates = Host.Rates;
        if (rates.IsStale(s.ConverterBaseCurrency))
        {
            string baseCode = s.ConverterBaseCurrency;
            _ = Task.Run(async () =>
            {
                try { await rates.RefreshAsync(baseCode, cancellation: Host.Lifetime.Token).ConfigureAwait(false); }
                catch (OperationCanceledException) { }
            });
        }
        var (from, to) = C.Pair(s.ConverterCurrencyFrom, s.ConverterCurrencyTo, s.ConverterBaseCurrency);
        if (rates.Convert(1, from, to) is not { } rate) return (null, rates.LastError is null ? null : Loc.T("汇率不可用", "Rates unavailable"));
        string text = C.RateText(rate, CultureInfo.CurrentCulture);
        return (DockCurrencyFace.Build(text, from, to, _ink, K), $"1 {from} = {text} {to}");
    }

    /// <summary>The island's Converter, where the pair is chosen.</summary>
    public void CurrencyClick() => Host.Deck?.OpenFromHotkey(DeckPage.Converter, byKey: false);
}

internal static class DockCurrencyFace
{
    /// <summary>The rate over "FROM/TO", centred, as wide as the rate with every digit an 8.</summary>
    internal static FrameworkElement Build(string rate, string from, string to, Brush ink, double k)
    {
        TextBlock Line(string text, double size, double opacity, FontWeight weight)
        {
            var t = new TextBlock { Text = text, FontSize = size * k, FontWeight = weight, Foreground = ink, Opacity = opacity, HorizontalAlignment = HorizontalAlignment.Center, TextAlignment = TextAlignment.Center };
            t.Typography.NumeralAlignment = FontNumeralAlignment.Tabular;
            return t;
        }
        var top = Line(rate, 12.5, 1, FontWeights.SemiBold);
        var widest = new FormattedText(C.Widest(rate), CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
            new Typeface(top.FontFamily, top.FontStyle, top.FontWeight, top.FontStretch), top.FontSize, ink, 1).WidthIncludingTrailingWhitespace;
        return new StackPanel
        {
            VerticalAlignment = VerticalAlignment.Center, MinWidth = Math.Ceiling(widest),
            Children = { top, Line($"{from}/{to}", 10.5, 0.6, FontWeights.Medium) },
        };
    }
}
