using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Shapes;
using DeckIsland.Core;
using A = DeckIsland.Core.DockReplacementActivity;

namespace DeckIsland;

// The Day Timeline and Screen Time cards: the Card style of the Day timeline and Screen Time widgets.
internal sealed partial class DockReplacementBar
{
    private const double CardHeight = 38, DayCardWidth = 236, ScreenCardWidth = 164;
    private static readonly Brush CardFill = Frozen(Color.FromRgb(0x1C, 0x1C, 0x1E)), CardEdge = Frozen(Color.FromArgb(0x2E, 0xFF, 0xFF, 0xFF));
    private static readonly Brush CardGrey = Frozen(Color.FromRgb(0xA1, 0xA1, 0xA6)), CardDash = Frozen(Color.FromRgb(0x48, 0x48, 0x4A));
    private static readonly Brush CardBlue = Frozen(Color.FromRgb(0x0A, 0x84, 0xFF)), CardSky = Frozen(Color.FromRgb(0x64, 0xD2, 0xFF)), CardAmber = Frozen(Color.FromRgb(0xFF, 0x9F, 0x0A));
    // From the foot of an hour's stack up. Read on use: Green is another file's static, which may not be set yet when this one's are.
    private static (ScreenCategory Kind, Brush Fill)[] CardKinds =>
        [(ScreenCategory.Browser, CardBlue), (ScreenCategory.ChatMail, Green), (ScreenCategory.Docs, Purple), (ScreenCategory.Code, CardAmber), (ScreenCategory.Other, CardSky)];

    // The card is dark on any bar, so its ink is white; high contrast keeps the bar's own surface and ink.
    private Brush CardInk => _highContrast ? _ink : Brushes.White;
    private Brush CardTone(Brush brush) => _highContrast ? _ink : brush;

    private Border Card(double width, UIElement content)
    {
        // The card fills the bar less a small margin, whatever the widget scale asks for.
        double scale = Math.Min(K, (Height - 4) / CardHeight);
        return new Border
        {
            Width = width, Height = CardHeight, CornerRadius = new CornerRadius(9), Background = _highContrast ? null : CardFill,
            BorderBrush = CardTone(CardEdge), BorderThickness = new Thickness(1), Child = content,
            LayoutTransform = new ScaleTransform(scale, scale), VerticalAlignment = VerticalAlignment.Center,
        };
    }

    private static TextBlock CardText(string text, double size, Brush ink, FontWeight weight)
    {
        var block = new TextBlock { Text = text, FontSize = size, Foreground = ink, FontWeight = weight, TextWrapping = TextWrapping.NoWrap };
        block.Typography.NumeralAlignment = FontNumeralAlignment.Tabular;
        return block;
    }

    // ---- Screen Time ----

    private (FrameworkElement?, string?) ScreenCard()
    {
        var (apps, hours) = Today();
        string total = ScreenTime.Duration(ScreenTime.Total(apps));
        var canvas = new Canvas();
        var blue = CardTone(CardBlue);
        // The watch: its strap behind, the case, and the hands.
        canvas.Children.Add(Placed(new Rectangle { Width = 8, Height = 22, RadiusX = 2.5, RadiusY = 2.5, Fill = blue, Opacity = 0.6 }, 13, 7));
        canvas.Children.Add(Placed(new Rectangle { Width = 14, Height = 15, RadiusX = 4, RadiusY = 4, Fill = blue }, 10, 10.5));
        canvas.Children.Add(new Polyline
        {
            Points = [new Point(17, 14), new Point(17, 18), new Point(20, 19.5)], Stroke = _highContrast ? SystemColors.WindowBrush : CardFill, StrokeThickness = 1.4,
            StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round,
        });
        canvas.Children.Add(Placed(CardText(Loc.T("屏幕使用时间", "Screen Time"), 8.5, CardTone(CardGrey), FontWeights.SemiBold), 32, 4));
        canvas.Children.Add(Placed(CardText(total, 15, CardInk, FontWeights.Bold), 32, 14));
        // From the label's top to the total's foot, past room for "23h 59m". The busiest hour is full height, or half an hour on a quiet day.
        const double left = 99, foot = 30, tall = 23, step = 2.3;
        double full = Math.Max(1800, hours.DefaultIfEmpty().Max());
        for (int i = 0; i < 24; i++)
        {
            double h = i < hours.Count ? A.BarHeight(hours[i] * 3600 / full, tall) : 0;
            canvas.Children.Add(h == 0
                ? Placed(new Rectangle { Width = 1, Height = 1, Fill = CardTone(CardGrey), Opacity = 0.6 }, left + i * step, foot - 1)
                : Placed(new Rectangle { Width = 1.8, Height = h, Fill = blue }, left + i * step, foot - h));
        }
        return (Card(ScreenCardWidth, canvas), Loc.T($"今天的屏幕使用时间：{total}", $"Screen Time today: {total}"));
    }

    // ---- Day Timeline ----

    // What the day card draws, invented for Settings' sample.
    private sealed record CardDay(DateTime Now, int Total, IReadOnlyDictionary<ScreenCategory, int[]> Kinds, IReadOnlyList<CalendarEvent> Events,
        IReadOnlyList<DateTime> Done, IReadOnlyList<ActivityRound> Rounds);

    private CardDay ReadCardDay()
    {
        if (_sample) return SampleCardDay();
        var now = DateTime.Now;
        var (apps, hours) = Today();
        var kinds = ScreenTimeExtras.ByCategory(Host.Settings.ScreenTimeDetails.GetValueOrDefault(ScreenTime.DayKey(now)), hours, apps);
        IReadOnlyList<DateTime> done = Host.Agenda.Ready
            ? [.. Host.Agenda.Book.Todos.Where(t => t.Done && t.DoneAt?.Date == now.Date).Select(t => t.DoneAt!.Value)] : [];
        var rounds = (TimerState()?.Rounds ?? []).Where(r => r.End.Date == now.Date).ToList();
        return new(now, ScreenTime.Total(apps), kinds, [.. EventsNow.Where(e => !e.AllDay && e.Start.Date == now.Date)], done, rounds);
    }

    private static CardDay SampleCardDay()
    {
        var day = DateTime.Today;
        int[] Hours(params int[] minutes) => [.. new int[8], .. minutes.Select(m => m * 60), .. new int[16 - minutes.Length]];
        CalendarEvent Event(double hour) => new("sample", Guid.Empty, "", day.AddHours(hour), day.AddHours(hour + 1), false, "", null);
        ActivityRound Round(double hour) => new(day.AddHours(hour), day.AddHours(hour + 0.4));
        return new(day.AddHours(15.7), 21900, new Dictionary<ScreenCategory, int[]>
        {
            [ScreenCategory.Browser] = Hours(25, 35, 20, 30, 10, 0, 35, 25), [ScreenCategory.ChatMail] = Hours(10, 0, 20, 10, 0, 5, 10, 0),
            [ScreenCategory.Docs] = Hours(0, 0, 0, 0, 20, 0, 0, 0), [ScreenCategory.Code] = Hours(10, 15, 10, 10, 0, 0, 10, 10), [ScreenCategory.Other] = Hours(0, 0, 5, 0, 5, 10, 0, 0),
        }, [Event(10), Event(16.2), Event(18.3)], [day.AddHours(13)], [Round(9.1), Round(9.7), Round(11.3), Round(14.2)]);
    }

    private (FrameworkElement?, string?) DayCard()
    {
        var day = ReadCardDay();
        var now = day.Now;
        const double side = 10, foot = 31, tall = 11;
        double width = DayCardWidth - 2 * side - 2;
        int first = A.CardStart(Enumerable.Range(0, 24).Where(h => day.Kinds.Values.Any(k => k[h] > 0))
            .Concat(day.Events.Select(e => e.Start.Hour)).Concat(day.Done.Select(d => d.Hour)).Concat(day.Rounds.Select(r => r.Start.Hour)));
        DateTime from = now.Date.AddHours(first), to = now.Date.AddDays(1);
        double X(DateTime t) => side + Math.Clamp(A.XOf(t, from, to, width), 0, width);
        double step = width / (24 - first);

        var canvas = new Canvas();
        var kinds = CardKinds;
        for (int hour = first; hour < 24; hour++)
        {
            double x = side + (hour - first) * step;
            canvas.Children.Add(Placed(new Rectangle { Width = step - 1.5, Height = 1, Fill = CardTone(CardDash) }, x, foot));
            foreach (var (i, y, h) in A.Stack([.. kinds.Select(k => day.Kinds.TryGetValue(k.Kind, out var used) ? used[hour] : 0)], tall))
                canvas.Children.Add(Placed(new Rectangle { Width = step - 1.5, Height = h, Fill = CardTone(kinds[i].Fill) }, x, foot - y - h));
        }
        foreach (var (x, w) in A.Blocks(day.Rounds.Select(r => (r.Start, r.End)), from, to, width, min: 3))
            canvas.Children.Add(Placed(new Rectangle { Width = w, Height = 1.5, RadiusX = 0.75, RadiusY = 0.75, Fill = CardTone(Red) }, side + x, foot + 2.5));

        // Above the bars: a dot for an event in its calendar's colour, a ring while it is still to come, a white square for a finished to-do.
        var sources = _sample ? null : Host.Settings.CalendarSources.ToDictionary(s => s.Id);
        foreach (var e in day.Events)
        {
            var colour = CardTone(Hex(sources?.TryGetValue(e.Source, out var source) == true ? source.Color : CalendarFeed.Palette[0]));
            var dot = new Ellipse { Width = 3.5, Height = 3.5 };
            if (e.Start > now) { dot.Stroke = colour; dot.StrokeThickness = 1; } else dot.Fill = colour;
            canvas.Children.Add(Placed(dot, X(e.Start) - 1.75, 15.5));
        }
        foreach (var at in day.Done)
            canvas.Children.Add(Placed(new Rectangle { Width = 3.5, Height = 3.5, RadiusX = 1, RadiusY = 1, Fill = CardInk }, X(at) - 1.75, 15.5));

        double line = X(now);
        canvas.Children.Add(Placed(new Rectangle { Width = 1, Height = 15, Fill = CardTone(CardBlue) }, line - 0.5, foot - 13));
        canvas.Children.Add(Placed(new Ellipse { Width = 3, Height = 3, Fill = CardTone(CardBlue) }, line - 1.5, foot + 1));

        string date = now.ToString(Loc.T("M月d日 ddd", "ddd d MMM"), Loc.IsEnglish ? CultureInfo.GetCultureInfo("en-GB") : CultureInfo.GetCultureInfo("zh-CN"));
        string used = ScreenTime.Duration(day.Total);
        string rounds = day.Rounds.Count == 0 ? "" : Loc.T($"{day.Rounds.Count} 轮", day.Rounds.Count == 1 ? "1 round" : $"{day.Rounds.Count} rounds");
        var heading = CardText(date, 8.5, CardInk, FontWeights.Bold);
        var figures = CardText("", 8, CardTone(CardGrey), FontWeights.Medium);
        figures.HorizontalAlignment = HorizontalAlignment.Right;
        figures.Inlines.Add(new Run(Loc.T($"使用电脑 {used}", $"{used} on the PC")));
        if (rounds.Length > 0) figures.Inlines.Add(new Run(" · " + rounds) { Foreground = CardTone(Red) });
        var top = new Grid { Margin = new Thickness(side, 3.5, side, 0), VerticalAlignment = VerticalAlignment.Top, Children = { heading, figures } };

        string said = string.Join(", ", new[] { date, Loc.T($"使用电脑 {used}", $"{used} on the PC"), rounds }.Where(s => s.Length > 0)
            .Concat(day.Events.Select(e => $"{Short(e.Start)} {e.Title}")));
        return (Card(DayCardWidth, new Grid { Children = { canvas, top } }), said);
    }
}
