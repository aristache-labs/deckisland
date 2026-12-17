using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using DeckIsland.Core;
using H = DeckIsland.Core.DockReplacementHardware;

namespace DeckIsland;

// The AI usage panel the taskbar widget opens over the bar: the island's usage page in the bar's panel, one column per enabled app with
// its quotas (the used share, the time to reset, a bar) and the tokens and cost of today and the week.
internal sealed partial class DockReplacementBar
{
    private const double UsageColumn = 250, UsageHeight = 300;

    public void ToggleUsage(FrameworkElement button)
    {
        var apps = Application.Current is App app ? app.DataSettings().EnabledApps : [];
        int columns = Math.Clamp(apps.Count, 1, 3);
        double chrome = 2 * DockReplacementPanels.Pad + 2;
        Panel.Toggle("usage", button, (columns * UsageColumn + chrome, UsageHeight + chrome), () => UsageView(columns), focus: button.IsKeyboardFocused);
    }

    private FrameworkElement UsageView(int columns)
    {
        var grid = new Grid { Height = UsageHeight };
        if (Application.Current is not App { Deck: { } deck } app) return grid;
        var apps = app.DataSettings().EnabledApps.Take(columns).ToList();
        if (apps.Count == 0)
        {
            grid.Children.Add(Small(Loc.T("未选择应用", "No apps selected"), 13, _ink));
            return grid;
        }
        for (int i = 0; i < apps.Count; i++)
        {
            grid.ColumnDefinitions.Add(new ColumnDefinition());
            var column = UsageColumnView(app, apps[i], DashboardUsage.Quota(apps[i], deck.Snapshots), i > 0);
            Grid.SetColumn(column, i);
            grid.Children.Add(column);
        }
        return grid;
    }

    private FrameworkElement UsageColumnView(App app, AppEntry entry, ProviderSnapshot snapshot, bool separator)
    {
        var dock = new DockPanel { LastChildFill = false };
        var head = Row(8);
        head.Children.Add(Small(entry.Name, 15, _ink, FontWeights.Bold));
        if (snapshot.Plan.Length > 0) head.Children.Add(UsageDim(Small(DeckIsland.UI.DisplayPlan(snapshot.Plan), 10.5, _ink)));
        head.Margin = new Thickness(0, 0, 0, 10);
        DockPanel.SetDock(head, Dock.Top);
        dock.Children.Add(head);

        var footer = new StackPanel { Margin = new Thickness(0, 8, 0, 0) };
        footer.Children.Add(new Border { Height = 1, Background = _ink, Opacity = 0.15, Margin = new Thickness(0, 0, 0, 6) });
        footer.Children.Add(TotalLine(app, snapshot, Loc.T("今日", "Today"), 1));
        footer.Children.Add(TotalLine(app, snapshot, Loc.T("七日", "Week"), 7));
        DockPanel.SetDock(footer, Dock.Bottom);
        dock.Children.Add(footer);

        var quotas = new StackPanel();
        foreach (var metric in QuotaRing.Choices(snapshot).Where(m => QuotaRing.Used(m, entry) is not null).Take(2))
            quotas.Children.Add(UsageQuota(metric, QuotaRing.Used(metric, entry)!.Value));
        dock.Children.Add(quotas);
        if (snapshot.LastSeenAt is not null) quotas.Opacity = 0.5;
        return new Border { Child = dock, Padding = new Thickness(separator ? 14 : 0, 0, 0, 0), Margin = new Thickness(separator ? 0 : 0, 0, 14, 0),
            BorderBrush = _ink, BorderThickness = new Thickness(0) };
    }

    private FrameworkElement UsageQuota(UsageMetric metric, double used)
    {
        var ink = Level(H.OfShare(used));
        var stack = new StackPanel { Margin = new Thickness(0, 0, 0, 14) };
        stack.Children.Add(UsageDim(Small(metric.Kind == MetricKind.Text ? metric.Label : Loc.Label(metric.Label), 12, _ink)));
        var figure = new Grid { Margin = new Thickness(0, 2, 0, 6) };
        var number = Row(4);
        number.Children.Add(Small($"{used:0.#}%", 24, ink, FontWeights.SemiBold));
        number.Children.Add(UsageDim(Small(Loc.T("已用", "used"), 11, _ink)));
        figure.Children.Add(number);
        if (ResetIn(metric.ResetAt) is { Length: > 0 } reset)
        {
            var right = UsageDim(Small(reset, 11, _ink));
            right.HorizontalAlignment = HorizontalAlignment.Right; right.VerticalAlignment = VerticalAlignment.Bottom;
            figure.Children.Add(right);
        }
        stack.Children.Add(figure);
        var track = new Grid { Height = 5 };
        track.Children.Add(new Border { Background = _ink, Opacity = 0.2, CornerRadius = new CornerRadius(2.5) });
        var fill = new Border { Background = ink, HorizontalAlignment = HorizontalAlignment.Left, CornerRadius = new CornerRadius(2.5) };
        // Filled in proportion to the track's width once it is laid out.
        track.SizeChanged += (_, e) => fill.Width = Math.Max(5, e.NewSize.Width * Math.Clamp(used, 0, 100) / 100);
        track.Children.Add(fill);
        stack.Children.Add(track);
        return stack;
    }

    private FrameworkElement TotalLine(App app, ProviderSnapshot snapshot, string label, int days)
    {
        var start = DateTime.Now.Date.AddDays(1 - days);
        var entries = snapshot.Entries.Where(x => x.Time.LocalDateTime >= start).ToList();
        var row = new Grid { Height = 20 };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(48) });
        row.ColumnDefinitions.Add(new ColumnDefinition());
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.Children.Add(UsageDim(Small(label, 11.5, _ink)));
        var tokens = Small(snapshot.UsageAvailable ? DeckIsland.UI.Number(entries.Sum(x => x.Total)) : "—", 11.5, _ink);
        Grid.SetColumn(tokens, 1);
        var price = Small(snapshot.UsageAvailable ? DeckIsland.UI.Amount(app.Prices.Summarize(entries)) : "—", 11.5, _ink, FontWeights.SemiBold);
        Grid.SetColumn(price, 2);
        row.Children.Add(tokens); row.Children.Add(price);
        return row;
    }

    private static T UsageDim<T>(T element) where T : UIElement { element.Opacity = 0.6; return element; }

    // "in 1h 50m", "in 6d 20h".
    private static string ResetIn(DateTimeOffset? at)
    {
        if (at is not { } reset || reset <= DateTimeOffset.Now) return "";
        var left = reset - DateTimeOffset.Now;
        string text = left.TotalDays >= 1 ? $"{(int)left.TotalDays}d {left.Hours}h" : left.TotalHours >= 1 ? $"{(int)left.TotalHours}h {left.Minutes}m" : $"{Math.Max(1, left.Minutes)}m";
        return Loc.T("", "in ") + text;
    }
}
