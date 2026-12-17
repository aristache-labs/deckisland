using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using DeckIsland.Core;

namespace DeckIsland;

// The AI usage panel the taskbar widget opens over the bar: the island's usage page (UsagePanel.cs, its Default tier) in the bar's
// panel, one column per enabled app, so the island can be hidden. Same rows, type sizes and colors: the plan chip, each quota's label,
// share, countdown, track and pace line, and the tokens and cost of today and the week.
internal sealed partial class DockReplacementBar
{
    // The island's Default tier, in DIPs.
    private const double UsageColumnWidth = 270, UsageHeight = 244, UName = 15, UNumber = 20, ULabel = 12, UReset = 11, UFoot = 12, UPlan = 10.5,
        UHead = 24, ULabelRow = 16, URowGap = 4, UTrack = 4, UQuotaGap = 10, UPad = 14, UForecast = 15;

    public void ToggleUsage(FrameworkElement from)
    {
        var apps = Application.Current is App app ? app.DataSettings().EnabledApps : [];
        int columns = Math.Clamp(apps.Count, 1, 3);
        double chrome = 2 * DockReplacementPanels.Pad + 2;
        Panel.Toggle("usage", from, (columns * UsageColumnWidth + chrome, UsageHeight + chrome), () => UsageView(columns), focus: from.IsKeyboardFocused);
    }

    private FrameworkElement UsageView(int columns)
    {
        var grid = new Grid { Height = UsageHeight };
        if (Application.Current is not App { Deck: { } deck } app) return grid;
        var look = PanelTheme.Main;
        var apps = app.DataSettings().EnabledApps.Take(columns).ToList();
        if (apps.Count == 0)
        {
            grid.Children.Add(UI.Centered(Loc.T("未选择应用", "No apps selected"), 14, look.Secondary));
            return grid;
        }
        for (int i = 0; i < apps.Count; i++)
        {
            grid.ColumnDefinitions.Add(new ColumnDefinition());
            var column = UsageColumnView(app, look, apps[i], DashboardUsage.Quota(apps[i], deck.Snapshots), i > 0);
            Grid.SetColumn(column, i);
            grid.Children.Add(column);
        }
        return grid;
    }

    private static FrameworkElement UsageColumnView(App app, PanelLook look, AppEntry entry, ProviderSnapshot snapshot, bool separator)
    {
        var column = new Grid();
        column.RowDefinitions.Add(new RowDefinition { Height = new GridLength(UHead) });
        column.RowDefinitions.Add(new RowDefinition());
        column.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var head = new StackPanel { Orientation = Orientation.Horizontal };
        head.Children.Add(UI.Centered(entry.Name, UName, look.Primary, FontWeights.SemiBold));
        if (snapshot.Plan.Length > 0)
        {
            var chip = new Border
            {
                Child = UI.Centered(UI.DisplayPlan(snapshot.Plan), UPlan, look.Tertiary), BorderBrush = UI.Brush(look.Outline), BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(look.Corner(4)), Padding = new Thickness(4, 0, 4, 0), Margin = new Thickness(6, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center,
            };
            head.Children.Add(chip);
        }
        column.Children.Add(head);

        var quotas = new StackPanel { VerticalAlignment = VerticalAlignment.Top };
        int slot = 0;
        foreach (var metric in QuotaRing.Choices(snapshot).Where(m => QuotaRing.Used(m, entry) is not null).Take(2))
        {
            var block = UsageQuota(look, entry, metric, QuotaRing.Used(metric, entry)!.Value, slot++);
            if (slot > 1) block.Margin = new Thickness(0, UQuotaGap, 0, 0);
            quotas.Children.Add(block);
        }
        if (snapshot.LastSeenAt is not null) quotas.Opacity = UsageLastSeen.Dimmed;
        Grid.SetRow(quotas, 1); column.Children.Add(quotas);

        var footer = new StackPanel();
        footer.Children.Add(new Border { Height = 1, Background = UI.Brush(look.Hairline), Margin = new Thickness(0, 8, 0, 7) });
        footer.Children.Add(UsageTotal(app, look, snapshot, Loc.T("今日", "Today"), 1));
        footer.Children.Add(UsageTotal(app, look, snapshot, Loc.T("七日", "Week"), 7));
        Grid.SetRow(footer, 2); column.Children.Add(footer);

        return new Border
        {
            Child = column, Padding = new Thickness(UPad, 2, UPad, 0), BorderThickness = new Thickness(separator ? 1 : 0, 0, 0, 0), BorderBrush = UI.Brush(look.Hairline),
        };
    }

    // QuotaBlock's rows: label, the share with its countdown at the right, the track, and the pace line.
    private static Grid UsageQuota(PanelLook look, AppEntry entry, UsageMetric metric, double used, int slot)
    {
        used = Math.Clamp(used, 0, 100);
        string color = look.QuotaColor(entry, used);
        int level = AppPresets.Level(used);
        var block = new Grid();
        foreach (double height in new[] { ULabelRow, URowGap, Math.Ceiling(UNumber * 1.2), URowGap, UTrack, URowGap, UForecast })
            block.RowDefinitions.Add(new RowDefinition { Height = new GridLength(height) });

        string label = metric.Kind == MetricKind.Text ? metric.Label : UI.QuotaLabel(new Quota(metric.Label, 0, null, metric.Window));
        var name = UI.Fixed(label, ULabel, ULabelRow, look.Secondary);
        name.HorizontalAlignment = HorizontalAlignment.Left;
        block.Children.Add(name);

        var numbers = new Grid();
        numbers.ColumnDefinitions.Add(new ColumnDefinition());
        numbers.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Grid.SetRow(numbers, 2);
        var number = new TextBlock
        {
            FontFamily = UI.DisplayFont, LineHeight = Math.Ceiling(UNumber * 1.2), LineStackingStrategy = LineStackingStrategy.BlockLineHeight, Height = Math.Ceiling(UNumber * 1.2),
            TextWrapping = TextWrapping.NoWrap, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Left,
        };
        number.Inlines.Add(new System.Windows.Documents.Run(metric.ValueText) { FontSize = UNumber, FontWeight = FontWeights.SemiBold, Foreground = UI.Brush(level > 0 ? color : look.Primary) });
        number.Inlines.Add(new System.Windows.Documents.Run(" " + metric.ValueSuffix) { FontSize = 11, FontFamily = UI.PanelFont, Foreground = UI.Brush(look.Tertiary) });
        numbers.Children.Add(number);
        if (UI.ShortReset(metric.ResetAt) is { Length: > 0 } reset)
        {
            var right = UI.Line(reset, UReset, look.Tertiary);
            right.FontFamily = UI.PanelFont; right.VerticalAlignment = VerticalAlignment.Bottom; right.HorizontalAlignment = HorizontalAlignment.Right; right.Margin = new Thickness(6, 0, 0, 1);
            Grid.SetColumn(right, 1); numbers.Children.Add(right);
        }
        block.Children.Add(numbers);

        var track = new QuotaBar($"dock:{entry.InstanceId:N}:{slot}", used / 100, color, true);
        Grid.SetRow(track, 4); block.Children.Add(track);

        if (metric.Kind == MetricKind.Percent && metric.UsedPercent is { } share && metric.ResetAt is { } resetAt && QuotaPace.WindowOf(metric.Label) is { } window
            && QuotaPace.Forecast(share, resetAt, window, DateTimeOffset.Now) is { } pace)
        {
            bool over = pace.LimitAt is not null;
            string when = pace.LimitAt is { } at ? at.LocalDateTime.ToString("ddd HH:mm", Loc.Culture) : "";
            var forecast = UI.Fixed(over ? Loc.T($"按此速度约在 {when} 达到上限", $"At this pace you reach the limit around {when}")
                : Loc.T($"按此速度重置时约用 {Math.Min(100, pace.Projected):0}%", $"On pace for {Math.Min(100, pace.Projected):0}% at reset"),
                UReset, UForecast, over ? look.WarningDefault : look.Tertiary);
            forecast.HorizontalAlignment = HorizontalAlignment.Left; forecast.TextTrimming = TextTrimming.CharacterEllipsis;
            Grid.SetRow(forecast, 6); block.Children.Add(forecast);
        }
        return block;
    }

    // TotalRow: the caption, the tokens, and the cost at the right.
    private static Grid UsageTotal(App app, PanelLook look, ProviderSnapshot snapshot, string label, int days)
    {
        var start = DateTime.Now.Date.AddDays(1 - days);
        var entries = snapshot.Entries.Where(x => x.Time.LocalDateTime >= start).ToList();
        var row = new Grid { Height = Math.Ceiling(UFoot * 1.5) };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Ceiling(UFoot * (Loc.IsEnglish ? 3.7 : 2.7))) });
        row.ColumnDefinitions.Add(new ColumnDefinition());
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var caption = UI.Centered(label, UFoot, look.Tertiary); caption.HorizontalAlignment = HorizontalAlignment.Left;
        var tokens = UI.Centered(snapshot.UsageAvailable ? UI.Number(entries.Sum(x => x.Total)) : "—", UFoot, look.Secondary); tokens.HorizontalAlignment = HorizontalAlignment.Left;
        var price = UI.Centered(snapshot.UsageAvailable ? UI.Amount(app.Prices.Summarize(entries)) : "—", UFoot, look.Primary, FontWeights.SemiBold); price.HorizontalAlignment = HorizontalAlignment.Right;
        Grid.SetColumn(tokens, 1); Grid.SetColumn(price, 2);
        row.Children.Add(caption); row.Children.Add(tokens); row.Children.Add(price);
        return row;
    }
}
