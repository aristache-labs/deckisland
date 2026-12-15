using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media.Imaging;
using DeckIsland.Core;

namespace DeckIsland;

public partial class MainWindow
{
    private static readonly Dictionary<string, BitmapImage> QuotaIcons = [];
    private Guid? _widgetQuotaId;

    private Border QuotasWidget(Border frame, bool detailed)
    {
        frame.CornerRadius = new CornerRadius(Corner(16));
        frame.Padding = new Thickness(14, 5, 14, 5);
        var heading = new DockPanel { Height = 24 };
        var body = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { heading } };
        var link = WidgetSurface(body, WidgetLayout.Name(WidgetKind.Quotas), () =>
        {
            if (Settings.ConfiguredApps.Count == 0) _app.OpenSettingsPage(3); // Quotas and usage
            else if (detailed) SelectPage(DeckPage.Usage);
            else _app.OpenSettingsPage(2); // Expanded view: Show AI usage
        }, frame.CornerRadius);
        link.Padding = new Thickness(0);
        var pager = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Top };
        var position = WeatherText("", 11);
        position.Foreground = UI.Brush(Look.Secondary);
        (DeckSettings, DateTimeOffset?, long, bool)? previous = null;
        Guid? selected = _widgetQuotaId;
        pager.Children.Add(Arrow(-1));
        pager.Children.Add(position);
        pager.Children.Add(Arrow(1));
        var surface = new Grid { Children = { link, pager }, VerticalAlignment = VerticalAlignment.Center };
        frame.Child = surface;

        Button Arrow(int step)
        {
            string glyph = step < 0 ? "M15 5L8 12L15 19" : "M9 5L16 12L9 19";
            string label = step < 0 ? Loc.T("上一个应用", "Previous provider") : Loc.T("下一个应用", "Next provider");
            var button = WidgetSurface(AgendaDraw.CentredIcon(glyph, 15, Look.Primary), label, () => Refresh(step));
            button.Width = button.Height = 24;
            button.Padding = new Thickness(0);
            button.ToolTip = label;
            return button;
        }

        void Refresh(int step)
        {
            var now = DateTimeOffset.Now;
            bool left = Settings.QuotaRingRemaining;
            var key = (Settings, _updatedAt, now.Ticks / TimeSpan.TicksPerMinute, left);
            if (step == 0 && previous == key) return;
            previous = key;
            var apps = Settings.ConfiguredApps;
            if (apps.Count == 0)
            {
                pager.Visibility = Visibility.Collapsed;
                heading.Children.Clear();
                body.Children.Clear();
                var setup = WeatherText(Loc.T("配置 AI 用量", "Configure AI usage"), 13);
                setup.Foreground = UI.Brush(Look.Readable("#62B5FF"));
                body.Children.Add(WeatherText(WidgetLayout.Name(WidgetKind.Quotas), 14));
                body.Children.Add(setup);
                AutomationProperties.SetName(link, setup.Text);
                link.ToolTip = setup.Text;
                return;
            }

            // Start with a running agent, then keep the selected account stable as processes start and stop.
            var current = apps.FirstOrDefault(a => a.InstanceId == selected) ?? RunningQuotaApps().FirstOrDefault() ?? apps[0];
            int index = (apps.TakeWhile(a => a.InstanceId != current.InstanceId).Count() + step + apps.Count) % apps.Count;
            var entry = apps[index];
            selected = entry.InstanceId;
            if (step != 0) _widgetQuotaId = selected;
            var snapshot = DashboardUsage.Quota(entry, Snapshots);
            var metrics = QuotaRing.Choices(snapshot).Take(2).ToList();
            if (metrics.Count == 0) metrics.AddRange(snapshot.Metrics.Where(m => m.Kind == MetricKind.Text).Take(2));
            bool stale = snapshot.LastSeenAt is not null || snapshot.IsStale;
            string mode = metrics.Any(m => m.Kind is MetricKind.Percent or MetricKind.Count)
                ? left ? Loc.T("剩余", "Left") : Loc.T("已用", "Used") : "";
            if (stale) mode = mode.Length == 0 ? Loc.T("旧数据", "Stale") : mode + " *";
            string detail = snapshot.Metrics.Count == 0 ? snapshot.StatusLabel : string.Join("\n\n", snapshot.Metrics.Select(m => m.Description));
            if (snapshot.LastSeenAt is { } seen) detail += "\n" + UsageLastSeen.Label(seen, now);
            else if (stale) detail += "\n" + Loc.T("数据未更新", "Data is stale");
            var resets = metrics.Select(m => m.ResetAt is null ? m.ResetText : UI.ShortReset(m.ResetAt)).ToArray();
            pager.Visibility = apps.Count > 1 ? Visibility.Visible : Visibility.Collapsed;
            position.Text = $"{index + 1}/{apps.Count}";
            heading.Margin = new Thickness(0, 0, apps.Count > 1 ? 74 : 0, 0);
            heading.Children.Clear();
            body.Children.Clear();
            body.Children.Add(heading);
            var state = WeatherText(mode, 11);
            state.Foreground = UI.Brush(stale ? Look.Readable("#FFB866") : Look.Secondary);
            state.Margin = new Thickness(4, 0, 0, 0);
            DockPanel.SetDock(state, System.Windows.Controls.Dock.Right);
            heading.Children.Add(state);
            heading.Children.Add(QuotaBadge(entry));
            var name = WeatherText(entry.Name, 14);
            name.FontWeight = FontWeights.SemiBold;
            heading.Children.Add(name);

            string summary = mode.Length == 0 ? entry.Name : $"{entry.Name} · {mode}";
            if (stale) summary += " · " + Loc.T("数据未更新", "Data is stale");
            if (metrics.Count == 0)
            {
                var status = WeatherText(snapshot.StatusLabel, 12);
                status.Margin = new Thickness(0, 8, 0, 0);
                status.Foreground = UI.Brush(Look.Secondary);
                body.Children.Add(status);
            }
            for (int i = 0; i < metrics.Count; i++)
            {
                var metric = metrics[i];
                var used = QuotaRing.Used(metric, entry);
                double? shown = left && used.HasValue ? 100 - used : used;
                string value = metric.Kind is MetricKind.Percent or MetricKind.Count && shown.HasValue
                    ? $"{shown:0.#}%" : metric.ValueText;
                string color = Look.Readable(used.HasValue ? Look.QuotaColor(entry, used.Value) : Look.QuotaTheme(entry), 4.5);
                string label = MetricLabel(metric);
                var row = new DockPanel { Height = 21, Margin = new Thickness(0, 4, 0, 0) };
                var amount = WeatherText(value, 13);
                amount.FontWeight = FontWeights.SemiBold;
                amount.Foreground = UI.Brush(color);
                Typography.SetNumeralAlignment(amount, FontNumeralAlignment.Tabular);
                DockPanel.SetDock(amount, System.Windows.Controls.Dock.Right);
                row.Children.Add(amount);
                if (resets[i].Length > 0)
                {
                    var reset = WeatherText(resets[i], 11);
                    reset.Foreground = UI.Brush(Look.Secondary);
                    reset.Margin = new Thickness(3, 0, 0, 0);
                    var countdown = new DockPanel { MaxWidth = 82, Margin = new Thickness(4, 0, 8, 0) };
                    if (metric.ResetAt is not null)
                        countdown.Children.Add(AgendaDraw.CentredIcon("M3 11a9 9 0 1 1 2 7 M3 4v7h7 M12 7v5l3 2", 12, Look.Secondary));
                    countdown.Children.Add(reset);
                    DockPanel.SetDock(countdown, System.Windows.Controls.Dock.Right);
                    row.Children.Add(countdown);
                }
                row.Children.Add(WeatherText(label, 12));
                body.Children.Add(row);
                if (shown.HasValue)
                    body.Children.Add(new QuotaBar($"widget:{entry.InstanceId}:{metric.Id}:{i}", shown.Value / 100, color, Animates)
                        { Height = 4, Margin = new Thickness(0, 1, 0, 1) });
                summary += $" · {label} {value} {resets[i]}";
            }
            link.ToolTip = $"{summary}\n{detail}" + (detailed ? "" : "\n" + Loc.T("打开设置以显示 AI 用量", "Open settings to enable Show AI usage"));
            AutomationProperties.SetName(link, metrics.Count == 0 ? $"{entry.Name} · {detail}" : summary);
        }
        _widgetUpdates.Add(() => Refresh(0));
        return frame;
    }

    private FrameworkElement QuotaBadge(AppEntry entry)
    {
        FrameworkElement badge;
        if (QuotaAgentIcon(entry) is { } icon && !Look.HighContrast)
        {
            if (!QuotaIcons.TryGetValue(icon, out var bitmap))
            {
                bitmap = new BitmapImage(new Uri($"pack://application:,,,/DeckIsland;component/Assets/QuotaAgents/{icon}.png"));
                bitmap.Freeze();
                QuotaIcons[icon] = bitmap;
            }
            badge = new Image { Source = bitmap, Height = 20, Width = 20, Stretch = System.Windows.Media.Stretch.Uniform };
        }
        else
            badge = new Border
            {
                Width = 20, Height = 20, CornerRadius = new CornerRadius(5), Background = UI.Brush(Look.Hex("fillSelected")),
                Child = UI.Centered(CompactMusicLayout.RingLetterFor(true, entry.Name), 11, Look.Primary, FontWeights.SemiBold)
            };
        badge.Margin = new Thickness(0, 0, 7, 0);
        return badge;
    }

    private string? QuotaAgentIcon(AppEntry entry)
    {
        string variant = Look.Current.IsDark ? "dark" : "light";
        return entry.QuotaSource switch
        {
            ProviderId.Codex => $"codex-{variant}",
            ProviderId.Claude => "claude",
            ProviderId.Cursor => $"cursor-{variant}",
            ProviderId.Antigravity => "antigravity",
            ProviderId.GrokBot => $"grok-{variant}",
            ProviderId.DeepSeek or ProviderId.Dsh => "deepseek",
            ProviderId.Kimi or ProviderId.KimiApi or ProviderId.KimiPlatform => "kimi",
            ProviderId.Custom when entry.Name.Contains("Gemini", StringComparison.OrdinalIgnoreCase) => "gemini",
            ProviderId.Custom when entry.Name.Contains("Hermes", StringComparison.OrdinalIgnoreCase) => $"hermes-{variant}",
            _ => null
        };
    }
}
