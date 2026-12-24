using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using DeckIsland.Core;
using DeckIsland.Core.Agents;
using DeckIsland.Native;

namespace DeckIsland;

// The taskbar quota widget shares its quota sources with the island and its rendering with the Settings preview.
internal sealed partial class DockReplacementBar
{
    private ProviderId? _shownQuotaProvider;

    private static ProviderId? ProviderOf(string? harness) => harness switch
    {
        "claude" => ProviderId.Claude, "codex" => ProviderId.Codex, "cursor" => ProviderId.Cursor, "antigravity" => ProviderId.Antigravity,
        "kimi" => ProviderId.Kimi, "opencode" => ProviderId.OpenCode, "zcode" => ProviderId.ZCode, "commandcode" => ProviderId.CommandCode,
        "workbuddy" => ProviderId.WorkBuddy, _ => null,
    };

    // The open windows of the AI tools' apps. The dock reads an app id only for packaged apps; a desktop install such as
    // Cursor names itself on its window.
    private static IEnumerable<(DockWindowInfo Window, ProviderId? Provider, string? AppId)> AgentWindows() => DockAppWindows.Collect()
        .Select(w => (Window: w, AppId: w.AppId ?? AppIdentity.WindowId((nint)w.Handle)))
        .Select(w => (w.Window, ProviderOf(AgentApps.Harness(w.AppId)), w.AppId))
        .Where(w => w.Item2 is not null);

    private (FrameworkElement?, string?, string) AgentQuotaFace()
    {
        if (Application.Current is not App { Deck: { } deck } app) return (null, null, "");
        var apps = app.DataSettings().EnabledApps;
        var windows = AgentWindows().ToList();
        var front = DockAppWindows.Foreground;
        var focusedWindow = windows.FirstOrDefault(w => w.Window.Handle == front);
        if (focusedWindow.Provider is not { } focusedProvider)
        {
            _shownQuotaProvider = null;
            return (null, null, "");
        }

        var provider = _settings.UsageWidgetProvider ?? focusedProvider;
        _shownQuotaProvider = provider;
        if (_settings.UsageWidgetHideIdle && !app.Agents.Active.Any(a =>
            (a.State is AgentState.Working or AgentState.Approval or AgentState.Question) && ProviderOf(a.Harness) == provider))
            return (null, null, "");

        var entry = apps.FirstOrDefault(a => a.QuotaSource == provider);
        if (entry is null) return MissingQuota(provider);
        var snapshot = DashboardUsage.Quota(entry, deck.Snapshots);
        var metrics = QuotaRing.Choices(snapshot).Where(metric => QuotaRing.Used(metric, entry) is not null).ToList();
        var shortQuota = metrics.FirstOrDefault(metric => metric.Window is <= 1440)
            ?? metrics.FirstOrDefault(metric => metric.Window is null);
        var longQuota = metrics.FirstOrDefault(metric => metric.Window is > 1440)
            ?? metrics.FirstOrDefault(metric => metric.Window is null && metric != shortQuota);
        var rows = new[] { _settings.UsageWidgetSession ? shortQuota : null, _settings.UsageWidgetWeekly ? longQuota : null }
            .OfType<UsageMetric>().ToList();
        if (rows.Count == 0) return MissingQuota(entry.QuotaSource);

        var appId = windows.FirstOrDefault(w => w.Provider == entry.QuotaSource && w.Window.Handle == front).AppId
            ?? windows.FirstOrDefault(w => w.Provider == entry.QuotaSource).AppId;
        var row = Row(8 * K);
        row.Children.Add(QuotaIcon(entry.QuotaSource, appId));
        var column = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        Grid.SetIsSharedSizeScope(column, true);
        row.Children.Add(column);
        var words = new List<string>();
        var levels = new List<int>();
        foreach (var metric in rows)
        {
            double used = QuotaRing.Used(metric, entry)!.Value;
            string label = WindowLabel(metric);
            string reset = _settings.UsageWidgetResetTime ? ResetLeft(metric.ResetAt) : "";
            double shown = _settings.UsageWidgetRemaining ? 100 - used : used;
            int level = QuotaWarningLevel(_settings, used);
            column.Children.Add(QuotaBar(label + (reset.Length > 0 ? $" ({reset})" : ""), shown, level));
            string percent = _settings.UsageWidgetRemaining ? Loc.T($"剩余 {shown:0}%", $"{shown:0}% left") : Loc.T($"已用 {shown:0}%", $"{shown:0}% used");
            words.Add($"{label} {percent}" + (reset.Length > 0 ? " · " + reset : ""));
            levels.Add(level);
        }
        bool stale = snapshot.LastSeenAt is not null;
        row.Opacity = stale ? 0.5 : 1;
        string detail = entry.Name + ": " + string.Join(", ", words);
        return (row, detail, $"{entry.QuotaSource}|{appId}|{stale}|{string.Join(",", levels)}|{detail}");
    }

    private FrameworkElement QuotaIcon(ProviderId? provider, string? appId = null)
    {
        if (DockAppWindows.AppIdIcon(appId, 96) is { } icon)
        {
            var image = new Image { Source = icon, Width = 24 * K, Height = 24 * K, SnapsToDevicePixels = true, VerticalAlignment = VerticalAlignment.Center };
            RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
            return image;
        }
        return provider is { } id
            ? Small(AppPresets.Name(id), 11, _ink, FontWeights.SemiBold)
            : MediaGlyph(DockItemInfo.Glyph("rings"), 18 * K);
    }

    private (FrameworkElement?, string?, string) MissingQuota(ProviderId? provider)
    {
        var row = Row(6 * K);
        row.Children.Add(QuotaIcon(provider));
        string message = Loc.T("配额不可用", "Quota unavailable");
        row.Children.Add(Small("–", 11, _ink));
        return (row, provider is { } id ? AppPresets.Name(id) + " · " + message : message, $"none|{provider}");
    }

    public void AgentQuotaClick(FrameworkElement from)
    {
        if (_settings.UsageWidgetClick == DockQuotaClick.Usage) { ToggleUsage(from); return; }
        if (_settings.UsageWidgetClick != DockQuotaClick.App || _shownQuotaProvider is not { } provider) return;

        var window = AgentWindows().FirstOrDefault(w => w.Provider == provider).Window;
        if (window is not null) DockAppWindows.Focus((nint)window.Handle);
        else if (AgentApps.Ids(provider.ToString().ToLowerInvariant()).FirstOrDefault() is { } appId)
            DockAppWindows.Launch(@"shell:AppsFolder\" + appId);
    }

    private FrameworkElement SampleAgentQuota(DockReplacementSettings settings)
    {
        var column = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        Grid.SetIsSharedSizeScope(column, true);
        void Add(string label, string reset, double used) => column.Children.Add(QuotaBar(
            settings.UsageWidgetResetTime ? $"{label} ({reset})" : label,
            settings.UsageWidgetRemaining ? 100 - used : used, QuotaWarningLevel(settings, used)));

        if (settings.UsageWidgetSession) Add(Loc.T("会话", "Session"), "1h", 51);
        if (settings.UsageWidgetWeekly) Add(Loc.T("每周", "Weekly"), "5d2h", 78);
        var row = Row(8);
        row.Children.Add(QuotaIcon(settings.UsageWidgetProvider ?? ProviderId.Claude));
        row.Children.Add(column);
        return row;
    }

    private static int QuotaWarningLevel(DockReplacementSettings settings, double used) =>
        !settings.UsageWidgetWarningColors || used < settings.UsageWidgetWarnAt ? 0
            : used >= Math.Max(90, settings.UsageWidgetWarnAt + 5) ? 2 : 1;

    private FrameworkElement QuotaBar(string label, double? shown, int level, double labelWidth = 92, FontWeight? weight = null, Brush? fill = null)
    {
        double width = 60 * K, height = 5 * K;
        var ink = Level(level);
        var bar = new Grid { Width = width, Height = height, VerticalAlignment = VerticalAlignment.Center };
        bar.Children.Add(new Border { Background = _ink, Opacity = 0.2, CornerRadius = new CornerRadius(height / 2) });
        bar.Children.Add(new Border { Background = fill ?? ink, Width = width * Math.Clamp(shown ?? 0, 0, 100) / 100, HorizontalAlignment = HorizontalAlignment.Left, CornerRadius = new CornerRadius(height / 2) });
        var text = Small(label, 11, _ink, weight);
        text.TextWrapping = TextWrapping.NoWrap;
        text.HorizontalAlignment = HorizontalAlignment.Left;
        text.Margin = new Thickness(0, 0, 6 * K, 0);
        var values = Row(6 * K);
        values.Children.Add(bar);
        values.Children.Add(Small(shown is null ? "–" : $"{shown:0}%", 11, ink, FontWeights.Medium, 32 * K));
        // The label stays on one line; the rows of a widget share its width, so their bars line up.
        var row = new Grid();
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto, MinWidth = labelWidth * K, SharedSizeGroup = "QuotaLabel" });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Grid.SetColumn(values, 1);
        row.Children.Add(text);
        row.Children.Add(values);
        return row;
    }

    // Windowless quotas keep their provider's label.
    private static string WindowLabel(UsageMetric metric) => metric.Window switch
    {
        { } minutes when minutes <= 1440 => Loc.T("会话", "Session"),
        { } => Loc.T("每周", "Weekly"),
        _ => UI.QuotaLabel(new Quota(metric.Label, 0, null, metric.Window)),
    };

    // "2h", "5d22h", "14m".
    internal static string ResetLeft(DateTimeOffset? at)
    {
        if (at is not { } reset || reset <= DateTimeOffset.Now) return "";
        var left = reset - DateTimeOffset.Now;
        return left.TotalDays >= 1 ? $"{(int)left.TotalDays}d{left.Hours}h" : left.TotalHours >= 1 ? $"{(int)left.TotalHours}h" : $"{Math.Max(1, left.Minutes)}m";
    }
}
