using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using DeckIsland.Core;
using DeckIsland.Core.Agents;
using DeckIsland.Native;
using H = DeckIsland.Core.DockReplacementHardware;

namespace DeckIsland;

// The taskbar's AI usage widget ("rings"): the focused AI app's shortest and longest quota as two bars, each with its quota share and
// the time left to reset. It follows focus between the AI apps' windows, keeps the last one while another window is in front, and
// is hidden (null face) while none is open. The readings are the same as the island's rings (QuotaRing.Choices).
internal sealed partial class DockReplacementBar
{
    private ProviderId? _focusedAgent;

    private static ProviderId? ProviderOf(string? appId) => AgentApps.Harness(appId) switch
    {
        "claude" => ProviderId.Claude, "codex" => ProviderId.Codex, "cursor" => ProviderId.Cursor, "antigravity" => ProviderId.Antigravity,
        "kimi" => ProviderId.Kimi, "opencode" => ProviderId.OpenCode, "zcode" => ProviderId.ZCode, "commandcode" => ProviderId.CommandCode,
        "workbuddy" => ProviderId.WorkBuddy, _ => null,
    };

    // shortcut: only desktop apps with a registered app id count as open; a CLI in a terminal does not, add its process name when wanted.
    private string? _focusedAppId;

    private ProviderId? FocusedAgent()
    {
        var windows = DockAppWindows.Collect();
        long front = DockAppWindows.Foreground;
        var open = windows.Select(w => (w.Handle, w.AppId, Provider: ProviderOf(w.AppId))).Where(w => w.Provider is not null).ToList();
        if (open.FirstOrDefault(w => w.Handle == front) is { Provider: { } now } hit) (_focusedAgent, _focusedAppId) = (now, hit.AppId);
        else if (_focusedAgent is not { } last || !open.Any(w => w.Provider == last)) (_focusedAgent, _focusedAppId) = open.Count > 0 ? (open[0].Provider, open[0].AppId) : Showcase.On ? (ProviderId.Claude, null) : (null, null);
        return _focusedAgent;
    }

    private (FrameworkElement?, string?, string) AgentQuotaFace()
    {
        if (Application.Current is not App { Deck: { } deck } app || FocusedAgent() is not { } provider) return (null, null, "");
        var entry = app.DataSettings().EnabledApps.FirstOrDefault(a => a.QuotaSource == provider);
        if (entry is null) return (null, null, "");
        var snapshot = DashboardUsage.Quota(entry, deck.Snapshots);
        var rows = QuotaRing.Choices(snapshot).Take(2).Where(m => QuotaRing.Used(m, entry) is not null).ToList();
        if (rows.Count == 0) return (null, null, "");
        // icon | the two rows, the icon centred against both.
        var grid = new Grid { VerticalAlignment = VerticalAlignment.Center };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        if (DockAppWindows.AppIdIcon(_focusedAppId, 96) is { } icon)
            grid.Children.Add(new Image { Source = icon, Width = 24 * K, Height = 24 * K, SnapsToDevicePixels = true, Margin = new Thickness(0, 0, 8 * K, 0), VerticalAlignment = VerticalAlignment.Center });
        if (grid.Children.Count > 0 && grid.Children[0] is Image img) RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
        var column = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        Grid.SetColumn(column, 1);
        grid.Children.Add(column);
        bool remaining = _settings.UsageWidgetRemaining;
        var words = new List<string>();
        foreach (var metric in rows)
        {
            double used = QuotaRing.Used(metric, entry)!.Value;
            string label = WindowLabel(metric), reset = ResetLeft(metric.ResetAt);
            double shown = remaining ? 100 - used : used;
            column.Children.Add(QuotaBar(label + (reset.Length > 0 ? $" ({reset})" : ""), used, shown));
            string percent = remaining ? Loc.T($"剩余 {shown:0}%", $"{shown:0}% left") : Loc.T($"已用 {shown:0}%", $"{shown:0}% used");
            words.Add($"{label} {percent}" + (reset.Length > 0 ? " · " + reset : ""));
        }
        grid.Opacity = snapshot.LastSeenAt is not null ? 0.5 : 1;
        string key = $"{provider}|{remaining}|" + string.Join("|", rows.Select(m => $"{Math.Round(QuotaRing.Used(m, entry)!.Value)}{ResetLeft(m.ResetAt)}"));
        return (grid, entry.Name + ": " + string.Join(", ", words), key);
    }

    private FrameworkElement SampleAgentQuota(bool remaining)
    {
        var column = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        column.Children.Add(QuotaBar(Loc.T("会话 (1h)", "Session (1h)"), 51, remaining ? 49 : 51));
        column.Children.Add(QuotaBar(Loc.T("每周 (5d2h)", "Weekly (5d2h)"), 71, remaining ? 29 : 71));
        var row = Row(8);
        row.Children.Add(MediaGlyph(DockItemInfo.Glyph("rings"), 22));
        row.Children.Add(column);
        return row;
    }

    // Keep warning colors tied to consumption when the bar shows the remaining share.
    private FrameworkElement QuotaBar(string label, double used, double shown)
    {
        double width = 60 * K, height = 5 * K;
        var ink = Level(H.OfShare(used));
        var bar = new Grid { Width = width, Height = height, VerticalAlignment = VerticalAlignment.Center };
        bar.Children.Add(new Border { Background = _ink, Opacity = 0.2, CornerRadius = new CornerRadius(height / 2) });
        bar.Children.Add(new Border { Background = ink, Width = width * shown / 100, HorizontalAlignment = HorizontalAlignment.Left, CornerRadius = new CornerRadius(height / 2) });
        var row = Row(6 * K);
        row.Children.Add(Small(label, 11, _ink, null, 92 * K));
        row.Children.Add(bar);
        row.Children.Add(Small($"{shown:0}%", 11, ink, FontWeights.Medium, 32 * K));
        return row;
    }

    // "Session" for a window of a day or less, "Weekly" for a longer one; a source without a window keeps its own label's first word.
    private static string WindowLabel(UsageMetric metric) => metric.Window switch
    {
        { } minutes when minutes <= 1440 => Loc.T("会话", "Session"),
        { } => Loc.T("每周", "Weekly"),
        _ => metric.Label.Split(' ', '·')[0],
    };

    // "2h", "5d22h", "14m".
    internal static string ResetLeft(DateTimeOffset? at)
    {
        if (at is not { } reset || reset <= DateTimeOffset.Now) return "";
        var left = reset - DateTimeOffset.Now;
        return left.TotalDays >= 1 ? $"{(int)left.TotalDays}d{left.Hours}h" : left.TotalHours >= 1 ? $"{(int)left.TotalHours}h" : $"{Math.Max(1, left.Minutes)}m";
    }
}
