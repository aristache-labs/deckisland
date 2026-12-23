using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using DeckIsland.Core;
using DeckIsland.Core.Notices;
using DeckIsland.Native;
using A = DeckIsland.Core.DockReplacementActivity;
using Path = System.Windows.Shapes.Path;

namespace DeckIsland;

// Unread's WhatsApp card: how many messages wait and who wrote last, and the panel with the newest ones. All of it from the Windows
// notifications DeckIsland already keeps (NoticeHub); nothing is read from WhatsApp itself.
internal sealed partial class DockReplacementBar
{
    private const string WhatsAppId = "5319275A.WhatsAppDesktop_cv1g1gvanyjgm!App";
    private const double WhatsAppCardWidth = 112, WhatsAppWidth = 380, WhatsAppHeight = 480;
    private static readonly Brush WhatsAppGreen = Frozen(Color.FromRgb(0x25, 0xD3, 0x66));
    private static readonly Geometry WhatsAppBubble = Geometry.Parse("M16,7.5 a8.5,8.5 0 0 0 -7.4,12.7 L7.5,24.5 l4.4,-1.1 A8.5,8.5 0 1 0 16,7.5 z");

    private static readonly Notice[] SampleMessages =
    [
        new() { AppId = WhatsAppId, AppName = "WhatsApp", Title = "Anna", Body = "See you at seven?", ReceivedAt = DateTimeOffset.Now.AddMinutes(-4) },
        new() { AppId = WhatsAppId, AppName = "WhatsApp", Title = "Family", Body = "Mum: Dinner is on Sunday, bring the big table and a few chairs if you still have them in the garage.", ReceivedAt = DateTimeOffset.Now.AddMinutes(-38) },
        new() { AppId = WhatsAppId, AppName = "WhatsApp", Title = "Leo", Body = "Photo", ReceivedAt = DateTimeOffset.Now.AddHours(-3) },
    ];

    /// <summary>Whether Unread is drawn as the WhatsApp card, whose click opens its panel.</summary>
    public bool UnreadIsWhatsApp => Variant("unread") == "whatsapp";

    private IReadOnlyList<Notice> WhatsAppMessages => Invented ? SampleMessages
        : [.. Host.Notices.Hub.Notices.Where(n => !n.Unlisted && A.IsWhatsApp(n.AppId, n.AppName)).OrderByDescending(n => n.ReceivedAt)];

    // The Store app, or any WhatsApp that has notified (one installed from a browser).
    private static bool WhatsAppFound(IReadOnlyList<Notice> messages) => messages.Count > 0 || DockAppWindows.AppIdIcon(WhatsAppId, 64) is not null;

    // ---- The card ----

    private (FrameworkElement?, string?) WhatsAppFace()
    {
        var messages = WhatsAppMessages;
        return WhatsAppCard(messages, WhatsAppFound(messages));
    }

    private (FrameworkElement?, string?) WhatsAppCard(IReadOnlyList<Notice> messages, bool found)
    {
        int unread = messages.Count(n => !n.Viewed);
        string count = found ? A.CountBadge(unread) ?? "0" : "–";
        string line = !found ? Loc.T("未找到", "Not found") : messages.FirstOrDefault(n => !n.Viewed)?.Title is { Length: > 0 } who ? who : Loc.T("未读", "Unread");
        var name = CardText(line, 9.5, CardTone(CardGrey), FontWeights.SemiBold);
        name.MaxWidth = WhatsAppCardWidth - 2 - 39 - 7;
        name.TextTrimming = TextTrimming.CharacterEllipsis;
        var logo = WhatsAppLogo(27);
        if (!found) logo.Opacity = DockReplacementWindowsButtons.Dim;
        var body = new Canvas();
        body.Children.Add(Placed(logo, 5, 4.5));
        body.Children.Add(Placed(CardText(count, 15, _ink, FontWeights.Bold), 39, 1));
        body.Children.Add(Placed(name, 39, 20));
        return (Card(WhatsAppCardWidth, body), found ? $"WhatsApp {unread}, {line}" : $"WhatsApp, {line}");
    }

    private static FrameworkElement WhatsAppLogo(double size)
    {
        var art = new Canvas { Width = 32, Height = 32 };
        art.Children.Add(new System.Windows.Shapes.Rectangle { Width = 32, Height = 32, RadiusX = 8, RadiusY = 8, Fill = WhatsAppGreen });
        art.Children.Add(new Path { Data = WhatsAppBubble, Stroke = Brushes.White, StrokeThickness = 2, StrokeLineJoin = PenLineJoin.Round });
        return new Viewbox { Width = size, Height = size, Child = art };
    }

    // ---- The panel ----

    public void ToggleWhatsApp(FrameworkElement from) =>
        Panel.Toggle("whatsapp", from, WhatsAppSize(), WhatsAppView, focus: from.IsKeyboardFocused, opened: FollowWhatsApp);

    private (double W, double H) WhatsAppSize() => (WhatsAppWidth, Math.Min(WhatsAppHeight, SystemParameters.WorkArea.Height - Height - 2 * DockReplacementPanels.Pad));

    // New messages show while the panel is open; what it showed counts as seen once it closes.
    private void FollowWhatsApp()
    {
        void Again() { if (Panel.OpenKey == "whatsapp") Panel.Swap(WhatsAppSize(), WhatsAppView(), quiet: true); }
        void Changed() => Dispatcher.BeginInvoke(Again, DispatcherPriority.Background);
        Host.Notices.Hub.Changed += Changed;
        void Closed()
        {
            Host.Notices.Hub.Changed -= Changed;
            Panel.Closed -= Closed;
            if (!Invented) Host.Notices.Hub.MarkViewed(WhatsAppMessages.Select(n => n.Id).ToList());
        }
        Panel.Closed += Closed;
    }

    private FrameworkElement WhatsAppView()
    {
        var messages = WhatsAppMessages;
        return WhatsAppView(messages, WhatsAppFound(messages), Invented || Host.Notices.Enabled);
    }

    private FrameworkElement WhatsAppView(IReadOnlyList<Notice> messages, bool found, bool enabled)
    {
        var part = new DockPanel { Height = WhatsAppSize().H - 2 * DockReplacementPanels.Pad - 2 };

        var head = new DockPanel { Height = 32, Margin = new Thickness(4, 0, 0, 8) };
        var close = QuickButton(QuickGlyph("\uE8BB", 10, QuickInk), Loc.T("关闭", "Close"), Panel.Close);
        close.Width = 32;
        DockPanel.SetDock(close, Dock.Right);
        head.Children.Add(close);
        head.Children.Add(WhatsAppLogo(24));
        var title = QuickText("WhatsApp", 14, FontWeights.SemiBold);
        title.Margin = new Thickness(10, 0, 8, 0);
        head.Children.Add(title);
        if (A.CountBadge(messages.Count(n => !n.Viewed)) is { } count)
            head.Children.Add(new Border
            {
                // Black on the green: white on it is too faint to read at this size.
                Background = WhatsAppGreen, CornerRadius = new CornerRadius(8), Height = 16, MinWidth = 16, Padding = new Thickness(5, 0, 5, 0),
                HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center,
                Child = new TextBlock { Text = count, FontSize = 10, FontWeight = FontWeights.Bold, Foreground = Brushes.Black, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center },
            });
        else head.Children.Add(new Border());
        Put(head, Dock.Top);
        Put(Rule(), Dock.Top);

        var foot = new DockPanel { Height = 32, Margin = new Thickness(4, 6, 0, 0) };
        var open = PillButton(Loc.T("打开 WhatsApp", "Open WhatsApp"), OpenWhatsApp);
        DockPanel.SetDock(open, Dock.Right);
        foot.Children.Add(open);
        foot.Children.Add(QuickText(Loc.T("来自 Windows 通知 · 只留在这台电脑上", "From Windows notifications · stays on this PC"), 11, opacity: 0.6, trim: true));
        Put(foot, Dock.Bottom);
        Put(Rule(), Dock.Bottom);

        if (messages.Count == 0) { part.Children.Add(WhatsAppEmpty(found, enabled)); return part; }
        var rows = new StackPanel { Margin = new Thickness(0, 4, 0, 4) };
        var now = DateTime.Now;
        foreach (var n in messages.Take(NoticeRows)) rows.Children.Add(WhatsAppRow(n, now));
        part.Children.Add(new ScrollViewer { Content = rows, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false });
        return part;

        void Put(UIElement child, Dock side) { DockPanel.SetDock(child, side); part.Children.Add(child); }
        Border Rule() => new() { Height = 1, Background = MediaFill(0.12) };
    }

    private FrameworkElement WhatsAppEmpty(bool found, bool enabled)
    {
        var (title, line) = !enabled ? (Loc.T("通知已关闭", "Notifications are off"), Loc.T("在设置中打开通知，新消息会显示在这里。", "Turn them on in Settings to see new messages here."))
            : found ? (Loc.T("没有新消息", "No new messages"), Loc.T("WhatsApp 发出通知时，新消息会显示在这里。", "New messages show here as WhatsApp notifies you."))
            : (Loc.T("未找到 WhatsApp", "WhatsApp not found"), Loc.T("打开 WhatsApp 并允许它显示通知，新消息和未读数会显示在这里。", "Open WhatsApp and let it show notifications. New messages and your unread count show here."));
        var logo = WhatsAppLogo(48);
        var words = Empty("", title, line);
        var stack = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(36, 0, 36, 0), Children = { logo, words } };
        return stack;
    }

    private FrameworkElement WhatsAppRow(Notice n, DateTime now)
    {
        var row = new DockPanel { Margin = new Thickness(4, 7, 4, 7) };
        string letter = n.Title.FirstOrDefault(char.IsLetterOrDigit) is var c and not '\0' ? char.ToUpperInvariant(c).ToString() : "?";
        var face = new Border
        {
            Width = 36, Height = 36, CornerRadius = new CornerRadius(18), Background = Frozen(NoticeIcons.Fallback(n.Title)), Margin = new Thickness(0, 0, 10, 0), VerticalAlignment = VerticalAlignment.Top,
            Child = new TextBlock { Text = letter, FontSize = 14, FontWeight = FontWeights.SemiBold, Foreground = Brushes.Black, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center },
        };
        DockPanel.SetDock(face, Dock.Left);
        row.Children.Add(face);
        var top = new DockPanel();
        var when = QuickText(DockReplacementClock.ShortTime(n.ReceivedAt.LocalDateTime, now, ClockCulture, Loc.T), 11, opacity: 0.6);
        DockPanel.SetDock(when, Dock.Right);
        top.Children.Add(when);
        top.Children.Add(QuickText(n.Title, 13, FontWeights.SemiBold, trim: true));
        var words = new StackPanel { Children = { top } };
        if (n.Body.Length > 0)
        {
            var body = QuickText(n.Body, 12, opacity: 0.75);
            body.TextWrapping = TextWrapping.Wrap;
            body.TextTrimming = TextTrimming.CharacterEllipsis;
            body.MaxHeight = 34;
            words.Children.Add(body);
        }
        row.Children.Add(words);
        return QuickButton(row, $"{n.Title}, {n.Body}", () => OpenMessage(n));
    }

    // The conversation, as its notification opens it; else WhatsApp.
    private async void OpenMessage(Notice n)
    {
        if (!Invented && Host.Notices.CanOpen(n) && await Host.Notices.OpenAsync(n)) Panel.Close();
        else OpenWhatsApp();
    }

    private void OpenWhatsApp()
    {
        Panel.Close();
        string? id = Invented ? null : WhatsAppMessages.FirstOrDefault(n => n.Origin == NoticeOrigin.Windows && n.AppId.Length > 0)?.AppId;
        id ??= DockAppWindows.AppIdIcon(WhatsAppId, 64) is null ? null : WhatsAppId;
        try
        {
            Process.Start(id is null ? new ProcessStartInfo("whatsapp:") { UseShellExecute = true }
                : new ProcessStartInfo("explorer.exe", $"shell:AppsFolder\\{id}") { UseShellExecute = true });
        }
        // Nothing on this PC opens whatsapp: links.
        catch (System.ComponentModel.Win32Exception) { }
    }
}
