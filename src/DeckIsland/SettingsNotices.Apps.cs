using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using DeckIsland.Core;
using DeckIsland.Core.Notices;
using DeckIsland.Native;

namespace DeckIsland;

// Ported from DeckIsland (Apache-2.0), SettingsNotices.Apps.cs and the apps' helpers of SettingsNotices.cs: the Apps page of the
// "通知" group (NoticeAppsSettingsPage). First whether Windows lets DeckIsland read notifications (NoticeAccessSection), then
// "其他应用": the Windows applications set apart from the rest, listed by "添加应用" from those that have sent notices, the running
// programs or a chosen file (NoticeSenderIds), each with its island, receive and Windows banner switches and its own looks. Any
// other application's notices are received without a row. Last the command line's sources ("命令行与程序"), with the switch that lets
// brim list and remove every notice. BrimDeck's "Common apps" table (WeChat, QQ, DingTalk, Feishu) is not ported.
public sealed partial class SettingsWindow
{
    internal const int NoticeAppsSettingsPage = 34;

    // Each shown banner switch's reading of Windows (BannerSwitch); filled as the page is built, emptied with it.
    private readonly List<Action> _bannerSwitches = [];

    // The applications whose rows are open (their own looks shown).
    private readonly HashSet<string> _noticeAppsOpen = new(StringComparer.Ordinal);

    // The icon of an application that has not given one through its notices: its Start menu entry.
    private static string? NoticeAppIconRef(string appKey)
        => appKey.StartsWith("windows:", StringComparison.Ordinal) && appKey != NoticeKeys.UnknownWindowsApp ? "aumid:" + appKey["windows:".Length..] : null;

    private void NoticeAppsPage()
    {
        var center = _app.Notices;
        _noticeStatusLines.Clear();
        _bannerSwitches.Clear();
        NoticesOffRow();
        NoticeAccessSection(center);
        OtherAppsSection(center);
        // step 13: the WSL section (one switch per distribution) goes here, before the command line's sources.
        ProgramSourcesSection(center);
        ModuleSourcesSection(center);
        WatchNotices(center);
    }

    private void ModuleSourcesSection(NoticeCenter center)
    {
        var sources = center.Hub.KnownApps.Where(app => app.Origin == NoticeOrigin.Module)
            .ToDictionary(app => app.Key, app => app.Name, StringComparer.Ordinal);
        foreach (var module in _app.ExternalModules.Where(module => module.Manifest.Permissions.Contains(DeckIsland.Modules.ModuleApi.NotificationsShow, StringComparer.Ordinal)))
            sources[NoticeKeys.Module(module.Manifest.Id)] = module.Manifest.Name;
        foreach (var rule in S.NoticeApps.Where(rule => NoticeKeys.IsModule(rule.Key)))
            sources.TryAdd(rule.Key, rule.Name);
        if (sources.Count == 0) return;

        SectionTitle(Loc.T("插件", "Plugins"));
        var rows = new List<FrameworkElement> { AppColumns(windows: false) };
        foreach (var (key, name) in sources.OrderBy(pair => pair.Value, StringComparer.CurrentCultureIgnoreCase).ThenBy(pair => pair.Key, StringComparer.Ordinal))
            rows.Add(NoticeAppRow(center, key, string.IsNullOrWhiteSpace(name) ? key : name, windows: false));
        GroupShown([.. rows]);
    }

    // Whether Windows lets DeckIsland read notifications: first on the page, as it holds back every Windows application below.
    private void NoticeAccessSection(NoticeCenter center)
    {
        SectionTitle(Loc.T("Windows 通知", "Windows notifications"), description: Loc.T("灵动岛读取的 Windows 应用通知。", "The Windows apps' notifications the island reads."));
        var receiving = StatusLine(() => _app.NotificationAccess == NotificationAccess.Ready ? (Loc.T("正在接收 Windows 应用通知", "Receiving Windows notifications"), false) : ("", false));
        var status = new Border { Child = receiving, Padding = new Thickness(0, 12, 0, 12) };
        void Follow() => status.Visibility = receiving.Visibility;
        Follow(); _noticeStatusLines.Add(Follow);
        Group(AccessRow(center), status,
            Row(Loc.T("系统横幅", "System banners"),
                Outline(ActionButton(Loc.T("打开 Windows 设置", "Open Windows settings"), () => UI.OpenUrl("ms-settings:notifications"))),
                TextLine(Loc.T("Windows 仍会为每个应用显示自己的横幅。在下面添加应用后，可以单独关闭它的系统横幅，也可以在 Windows 的通知设置中关闭“显示通知横幅”。",
                    "Windows still shows its own banner for each app. Add an app below to switch its system banner off, or turn off Show notification banners for it in Windows' notification settings."), 11, TextSecondary)));
    }

    // The applications set apart from the rest: added from the ones that have sent notices, each with its own island, receive and
    // banner switches; removing one gives it back the defaults.
    private void OtherAppsSection(NoticeCenter center)
    {
        var add = AddAppButton(Loc.T("添加应用", "Add app"), AddNoticeAppMenu, Loc.T("添加应用", "Add app"));
        SectionTitle(Loc.T("其他应用", "Other apps"), add, () => Loc.T("通知开启时，DeckIsland 接收所有应用发送的 Windows 通知，并按“通知 › 通用”中的设置在岛上提示。不发送 Windows 通知的应用不会在岛上提示。\n添加应用后，可以单独关闭它的岛上提示、接收或系统横幅；移除后恢复默认设置。",
            "While notices are on, DeckIsland receives the Windows notifications every app sends and shows them on the island as Notices › General sets. An app that sends no Windows notifications does not show on the island.\nOnce added, an app can be kept off the island, stop being received or have its system banner switched; removing it goes back to the default settings."));
        var listed = S.NoticeApps.Where(rule => NoticeKeys.OnAppList(rule.Key)).ToList();
        var rows = new List<FrameworkElement>();
        if (listed.Count == 0)
        {
            var none = TextLine(Loc.T("其他应用发送的 Windows 通知都会接收，并按“通知 › 通用”中的设置显示。要单独关闭或调整某个应用，请点击“添加应用”。",
                "The Windows notifications other apps send are all received and show as Notices › General sets. To turn one off or set it apart, click Add app."), 12, TextSecondary);
            none.TextWrapping = TextWrapping.Wrap;
            rows.Add(new Border { Child = none, Padding = new Thickness(0, 13, 0, 13) });
        }
        else
        {
            rows.Add(AppColumns(windows: true));
            foreach (var rule in listed) rows.Add(NoticeAppRow(center, rule.Key, AppName(center, rule), windows: true));
        }
        if (_noticeAddNote is { } note)
        {
            _noticeAddNote = null;
            var said = StatusLine(() => (note, true));
            rows.Add(new Border { Child = said, Padding = new Thickness(0, 10, 0, 10) });
        }
        GroupShown([.. rows]);
    }

    // The column headings over the rows: the island and receive switches, and for Windows applications the banner switch.
    private FrameworkElement AppColumns(bool windows)
    {
        var row = AppGrid();
        row.MinHeight = 28;
        row.Children.Add(Heading(2, Loc.T("岛上提示", "Island"), () => Loc.T("关闭后，通知只进入通知页，不在岛上提示。", "When off, notices only go to the notices page and do not show on the island.")));
        row.Children.Add(Heading(3, Loc.T("接收", "Receive"), () => windows
            ? Loc.T("关闭后，DeckIsland 不再显示这个应用的通知。Windows 自己的通知不受影响。",
                "When off, DeckIsland no longer shows this app's notices. Windows' own notifications are not affected.")
            : Loc.T("关闭后，DeckIsland 不再显示这个来源的提示。", "When off, DeckIsland no longer shows this source's notices.")));
        if (windows)
        {
            row.Children.Add(Heading(4, Loc.T("系统横幅", "System banner"), () => Loc.T("与 Windows 设置中这个应用的“显示通知横幅”是同一个开关，显示的是它现在的状态，在这里切换会直接修改 Windows 设置，退出 DeckIsland 后仍然保持。关闭后，通知不再从屏幕右下角弹出，仍会进入 Windows 通知中心，Windows 的通知提示音照常播放。",
                "The same switch as this app's \"Show notification banners\" in Windows Settings, shown as it is now; switching it here changes Windows Settings and stays after DeckIsland exits. When off, notices no longer pop up in the corner of the screen; they still go to Windows' notification center, and Windows still plays their sound.")));
        }
        return row;

        FrameworkElement Heading(int column, string title, Func<string> help)
        {
            // The mark's own box leaves room around it; no more is added between it and the heading. The room after the mark is
            // left out of the heading's width, so that the words and the mark, not their box, are centered over the switch.
            var info = HelpIcon(title, help, 12);
            info.Margin = new Thickness(0, 0, -4, 0);
            var heading = new HelpHeading(TextLine(title, 11, TextTertiary), info) { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            Grid.SetColumn(heading, column);
            return heading;
        }
    }

    // icon · name · island · receive · banner · remove
    private static Grid AppGrid()
    {
        var row = new Grid { MinHeight = 44, Background = Brushes.Transparent };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition());
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(80) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(72) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(96) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(24) });
        return row;
    }

    // An application's name as the settings show it: the one it was listed under, else the one its notices carry, else its key.
    private static string AppName(NoticeCenter center, NoticeAppRule rule)
        => rule.Name.Length > 0 ? rule.Name : center.Hub.KnownApps.FirstOrDefault(app => app.Key == rule.Key)?.Name ?? rule.Key;

    // One application or source: its icon, its name with the arrow that opens it, a line on how it goes, its island and receive
    // switches, for a Windows application Windows' own banner switch, and for one set apart the cross that takes it off the list
    // (back to the defaults).
    private FrameworkElement NoticeAppRow(NoticeCenter center, string key, string name, bool windows)
    {
        var rule = S.NoticeRule(key);
        var known = center.Hub.KnownApps.FirstOrDefault(app => app.Key == key);
        bool receives = S.NoticeReceives(key);
        var row = AppGrid();
        var icon = NoticeAppIcon(name, known?.IconRef ?? NoticeAppIconRef(key), 20, center); icon.Margin = new Thickness(0, 0, 12, 0); icon.VerticalAlignment = VerticalAlignment.Center;
        row.Children.Add(icon);
        bool open = _noticeAppsOpen.Contains(key);
        void Flip() { if (!_noticeAppsOpen.Remove(key)) _noticeAppsOpen.Add(key); ShowPage(_page); }
        var title = TextLine(name, 13, receives ? TextPrimary : TextSecondary); title.TextTrimming = TextTrimming.CharacterEllipsis; title.VerticalAlignment = VerticalAlignment.Center; title.ToolTip = name;
        var heading = new DockPanel { LastChildFill = false };
        var arrow = ChevronButton(Loc.T("提示样式：", "Notice style: ") + name, Flip);
        PointArrow(arrow, open); arrow.Margin = new Thickness(2, 0, 0, 0);
        title.MaxWidth = 200;
        heading.Children.Add(title); heading.Children.Add(arrow);
        var labels = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 7, 12, 7) };
        labels.Children.Add(heading);
        labels.Children.Add(StatusLine(() => AppNote(center, key, rule)));
        Grid.SetColumn(labels, 1); row.Children.Add(labels);
        var island = IslandSwitch(key, name, rule);
        island.IsEnabled = receives;
        Grid.SetColumn(island, 2); row.Children.Add(island);
        var receive = NoticeToggle(name + " · " + Loc.T("接收", "Receive"), receives, value =>
        {
            EditRule(key, name, r => r.Enabled = value); island.IsEnabled = value;
            title.SetResourceReference(TextBlock.ForegroundProperty, value ? "SettingsTextPrimary" : "SettingsTextSecondary");
            foreach (var line in _noticeStatusLines.ToList()) line();
            if (_noticeAppsOpen.Contains(key)) ShowPage(_page);
        });
        CenterInColumn(receive);
        Grid.SetColumn(receive, 3); row.Children.Add(receive);
        if (windows && key.StartsWith("windows:", StringComparison.Ordinal) && BannerSwitch(center, key["windows:".Length..], name) is { } banner)
        {
            Grid.SetColumn(banner, 4); row.Children.Add(banner);
        }
        var cross = RemoveButton(name, () => { Change(s => s.NoticeApps.RemoveAll(r => r.Key == key)); _noticeAppsOpen.Remove(key); ShowPage(_page); });
        Grid.SetColumn(cross, 5); row.Children.Add(cross);
        if (!open) return row;
        var stack = new StackPanel(); stack.Children.Add(row);
        stack.Children.Add(OwnLooks(key, name, known?.IconRef ?? NoticeAppIconRef(key)));
        return stack;
    }

    // What to know about a row set apart: what went wrong with its banner, that it is not received, what the Clock's notices are,
    // that it has its own looks, and when its last notice came.
    private (string, bool) AppNote(NoticeCenter center, string key, NoticeAppRule? rule)
    {
        string appId = key.StartsWith("windows:", StringComparison.Ordinal) ? key["windows:".Length..] : "";
        if (appId.Length > 0 && _bannerNotes.TryGetValue(appId, out var problem)) return (problem, true);
        var known = center.Hub.KnownApps.FirstOrDefault(app => app.Key == key);
        string last = known is null ? "" : Loc.T("最近收到：", "Last notice: ") + NoticeText.Relative(known.LastSeen, DateTimeOffset.UtcNow);
        string Joined(string first) => last.Length > 0 ? first + " · " + last : first;
        if (!S.NoticeReceives(key)) return (Joined(Loc.T("已关闭接收", "Receiving is off")), false);
        if (appId.Length > 0 && NoticeTimeSources.ForApp(appId) is { Role: NoticeTimeRole.Clock }) return (Loc.T("闹钟、计时器结束", "Alarms and finished timers"), false);
        if (rule?.Styles is not null) return (Joined(Loc.T("已自定义样式", "Custom style")), false);
        return (last, false);
    }

    // "添加应用": the applications that have sent notices, latest first, each with when and the title of its last notice, so
    // that the sender itself is listed and can be told apart (a program whose notices Windows names after a helper, a browser's
    // sites); then the running programs, and a program chosen as a file, by the id their notices are most likely sent under
    // (NoticeSenderIds). Those already listed show as added. Typing filters by name; the list scrolls past what fits.
    private void AddNoticeAppMenu(Button anchor)
    {
        var popup = new Popup { PlacementTarget = anchor, Placement = PlacementMode.Bottom, StaysOpen = false, AllowsTransparency = true, VerticalOffset = 4 };
        var (content, search) = NoticeAppPicker(() => popup.IsOpen = false);
        popup.Child = content;
        popup.Opened += (_, _) => Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Input, () => { search.Focus(); Keyboard.Focus(search); });
        popup.IsOpen = true;
    }

    // The running programs the menu lists. The rendering of this page for checking puts its own in its place.
    internal Func<IReadOnlyList<(string AppId, string Name, string Path)>> RunningSenders =
        () => [.. NoticeSenderIds.Running().Select(sender => (sender.AppId, sender.Name, sender.Path))];
    // Said under the other apps once, after a chosen program's id could not be found.
    private string? _noticeAddNote;

    // The menu's content, apart from its popup so that the rendering of this page for checking can draw it. close runs before a
    // chosen application is added.
    private (Border Content, TextBox Search) NoticeAppPicker(Action close)
    {
        var center = _app.Notices;
        var search = new TextBox { Style = (Style)FindResource("SettingsField"), Height = 28, FontSize = 12.5, Padding = new Thickness(8, 0, 8, 0), Margin = new Thickness(2, 2, 2, 6) };
        AutomationProperties.SetName(search, Loc.T("搜索应用", "Search apps"));
        var items = new StackPanel { Width = 340 };
        var list = new ScrollViewer { Style = (Style)FindResource("SettingsScrollViewer"), Content = items, Focusable = false, MaxHeight = 340,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
        var browse = ActionButton(Loc.T("浏览可执行文件…", "Browse for an executable…"), Browse);
        browse.HorizontalAlignment = HorizontalAlignment.Left; browse.Margin = new Thickness(4, 4, 4, 0);
        var footer = TextLine(Loc.T("“最近发送过通知”列出通知开启期间发送过通知的应用。\n从正在运行的应用或可执行文件添加时，实际发送通知的可能是另一个程序，此时设置不会生效。",
            "\"Sent notices lately\" lists the apps that sent notices while notices were on.\nAn app added from the running apps or as an executable may have its notices sent by another program, and its settings then do not apply."), 11, TextTertiary);
        footer.TextWrapping = TextWrapping.Wrap; footer.Width = 324;
        var foot = new Border { Child = footer, BorderBrush = UI.Brush(_palette.RowDivider), BorderThickness = new Thickness(0, 1, 0, 0), Margin = new Thickness(4, 5, 4, 0), Padding = new Thickness(6, 7, 6, 3) };
        var body = new StackPanel(); body.Children.Add(search); body.Children.Add(list); body.Children.Add(browse); body.Children.Add(foot);
        var menu = new Border { Child = body, Background = UI.Brush(_palette.Popup), BorderBrush = UI.Brush(_palette.Border), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8), Padding = new Thickness(5) };
        var now = DateTimeOffset.UtcNow;
        var sent = center.Hub.KnownApps.Where(app => NoticeKeys.OnAppList(app.Key)).ToList();
        var sentKeys = sent.Select(app => app.Key).ToHashSet(StringComparer.Ordinal);
        // A running program that has sent notices is listed once, among those; under its name, its file.
        var running = new List<(NoticeKnownApp App, string File)>();
        foreach (var sender in RunningSenders())
        {
            string key = NoticeKeys.Windows(sender.AppId);
            if (sentKeys.Contains(key)) continue;
            string? icon = sender.Path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? "exe:" + sender.Path : null;
            running.Add((new NoticeKnownApp { Key = key, Name = sender.Name, Origin = NoticeOrigin.Windows, IconRef = icon }, System.IO.Path.GetFileName(sender.Path)));
        }
        var lastTitles = LastTitles(center);
        void Add(string key, string name)
        {
            close();
            Change(s => { if (s.NoticeRule(key) is null) s.NoticeApps.Add(new NoticeAppRule { Key = key, Name = name }); });
            ShowPage(_page);
        }
        async void Browse()
        {
            close();
            if (BrowseExecutable(Loc.T("选择要添加的应用", "Choose an app to add")) is not { } path) return;
            if (await NoticeSenderIds.ForExecutableAsync(path) is { } chosen) { Add(NoticeKeys.Windows(chosen.AppId), chosen.Name); return; }
            _noticeAddNote = Loc.T("无法确定这个程序发送通知时使用的应用标识。请在它发送过通知后，从“最近发送过通知”中添加。",
                "The app id this program sends notices under could not be found. Add it from \"Sent notices lately\" once it has sent a notice.");
            ShowPage(_page);
        }
        bool Added(string key) => S.NoticeRule(key) is not null;
        void Header(string text)
        {
            var header = TextLine(text, 10.5, TextTertiary); header.Margin = new Thickness(10, items.Children.Count == 0 ? 4 : 10, 10, 3);
            items.Children.Add(header);
        }
        void Note(string text)
        {
            var none = TextLine(text, 12, TextTertiary);
            none.TextWrapping = TextWrapping.Wrap; none.Margin = new Thickness(10, 4, 10, 6);
            items.Children.Add(none);
        }
        void Fill()
        {
            items.Children.Clear();
            string filter = search.Text.Trim();
            bool Matches(NoticeKnownApp app) => filter.Length == 0 || app.Name.Contains(filter, StringComparison.CurrentCultureIgnoreCase);
            var shownSent = sent.Where(Matches).ToList();
            var shownRunning = running.Where(entry => Matches(entry.App)).ToList();
            if (filter.Length > 0 && shownSent.Count == 0 && shownRunning.Count == 0)
            {
                Note(Loc.T($"没有找到“{filter}”。", $"Nothing called \"{filter}\"."));
                return;
            }
            if (filter.Length == 0 || shownSent.Count > 0)
            {
                Header(Loc.T("最近发送过通知", "Sent notices lately"));
                foreach (var app in shownSent)
                    items.Children.Add(SentEntry(app, lastTitles.GetValueOrDefault(app.Key, ""), NoticeText.Relative(app.LastSeen, now), Added(app.Key), () => Add(app.Key, app.Name)));
                if (shownSent.Count == 0) Note(Loc.T("通知开启以来，还没有其他应用发送过通知。", "No other app has sent a notice since notices were turned on."));
            }
            if (filter.Length == 0 || shownRunning.Count > 0)
            {
                Header(Loc.T("正在运行的应用", "Running apps"));
                foreach (var (app, file) in shownRunning)
                    items.Children.Add(SentEntry(app, file, "", Added(app.Key), () => Add(app.Key, app.Name)));
                if (shownRunning.Count == 0) Note(Loc.T("没有可添加的应用", "No apps to add"));
            }
        }
        search.TextChanged += (_, _) => Fill();
        Fill();
        return (menu, search);
    }

    // The words of each source's latest notice still in the history, by key: its title, else the first line of its body (codes
    // hidden). They tell the sources apart in the menus that list them.
    private static Dictionary<string, string> LastTitles(NoticeCenter center)
    {
        var titles = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var notice in center.Hub.Notices.OrderByDescending(notice => notice.CreatedAt))
        {
            if (titles.ContainsKey(notice.AppKey)) continue;
            var (title, summary) = NoticeText.Presented(notice, CodeMask.Dots);
            string words = (notice.Title.Length > 0 ? title : summary).Split('\n')[0].Trim();
            if (words.Length > 0) titles[notice.AppKey] = words;
        }
        return titles;
    }

    // "管理来源": the command line's sources that have sent notices, latest first, each with when and the words of its last notice;
    // a coding agent's hook is not among them (AgentSource). Choosing one lists it on the page, or takes a listed one (ticked) off.
    // Typing filters by name; the list scrolls past what fits. Opened under the button, its right edge on the button's.
    private void ProgramSourceMenu(Button anchor)
    {
        var popup = new Popup { PlacementTarget = anchor, Placement = PlacementMode.Custom, StaysOpen = false, AllowsTransparency = true };
        popup.CustomPopupPlacementCallback = (size, target, _) => [new CustomPopupPlacement(new Point(target.Width - size.Width, target.Height + 4), PopupPrimaryAxis.Horizontal)];
        var (content, search) = ProgramSourcePicker(() => popup.IsOpen = false);
        popup.Child = content;
        popup.Opened += (_, _) => Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Input, () => { search.Focus(); Keyboard.Focus(search); });
        popup.IsOpen = true;
    }

    // The menu's content, apart from its popup so that the rendering of this page for checking can draw it. close runs before a
    // source is listed or taken off.
    private (Border Content, TextBox Search) ProgramSourcePicker(Action close)
    {
        var center = _app.Notices;
        var search = new TextBox { Style = (Style)FindResource("SettingsField"), Height = 28, FontSize = 12.5, Padding = new Thickness(8, 0, 8, 0), Margin = new Thickness(2, 2, 2, 6) };
        AutomationProperties.SetName(search, Loc.T("搜索来源", "Search sources"));
        var items = new StackPanel { Width = 340 };
        var list = new ScrollViewer { Style = (Style)FindResource("SettingsScrollViewer"), Content = items, Focusable = false, MaxHeight = 340,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
        var footer = TextLine(Loc.T("程序用 brim 发来提示后，才会出现在这里。", "A program shows here once it has sent a notice through brim."), 11, TextTertiary);
        footer.TextWrapping = TextWrapping.Wrap; footer.Width = 324;
        var foot = new Border { Child = footer, BorderBrush = UI.Brush(_palette.RowDivider), BorderThickness = new Thickness(0, 1, 0, 0), Margin = new Thickness(4, 5, 4, 0), Padding = new Thickness(6, 7, 6, 3) };
        var body = new StackPanel(); body.Children.Add(search); body.Children.Add(list); body.Children.Add(foot);
        var menu = new Border { Child = body, Background = UI.Brush(_palette.Popup), BorderBrush = UI.Brush(_palette.Border), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8), Padding = new Thickness(5) };
        var now = DateTimeOffset.UtcNow;
        var sent = center.Hub.KnownApps.Where(app => ProgramSource(app.Key) && !AgentSource(center, app.Key)).ToList();
        var lastTitles = LastTitles(center);
        void Flip(NoticeKnownApp app)
        {
            close();
            Change(s =>
            {
                if (s.NoticeApps.RemoveAll(rule => rule.Key == app.Key) == 0) s.NoticeApps.Add(new NoticeAppRule { Key = app.Key, Name = app.Name });
            });
            _noticeAppsOpen.Remove(app.Key);
            ShowPage(_page);
        }
        void Note(string text)
        {
            var none = TextLine(text, 12, TextTertiary);
            none.TextWrapping = TextWrapping.Wrap; none.Margin = new Thickness(10, 4, 10, 6);
            items.Children.Add(none);
        }
        void Fill()
        {
            items.Children.Clear();
            string filter = search.Text.Trim();
            var shown = sent.Where(app => filter.Length == 0 || SourceName(app.Key, app.Name).Contains(filter, StringComparison.CurrentCultureIgnoreCase)).ToList();
            if (filter.Length > 0 && shown.Count == 0) { Note(Loc.T($"没有找到“{filter}”。", $"Nothing called \"{filter}\".")); return; }
            var header = TextLine(Loc.T("发来过提示的来源", "Sources that have sent notices"), 10.5, TextTertiary); header.Margin = new Thickness(10, 4, 10, 3);
            items.Children.Add(header);
            if (shown.Count == 0) { Note(Loc.T("还没有程序用 brim 发来提示。", "No program has sent a notice through brim yet.")); return; }
            foreach (var app in shown)
                items.Children.Add(SourceEntry(app, SourceName(app.Key, app.Name), lastTitles.GetValueOrDefault(app.Key, ""), NoticeText.Relative(app.LastSeen, now), S.NoticeRule(app.Key) is not null, () => Flip(app)));
        }
        search.TextChanged += (_, _) => Fill();
        Fill();
        return (menu, search);
    }

    // One source in "管理来源": icon, name and when, and under them its last notice's words; a listed one ticked at the end.
    private Button SourceEntry(NoticeKnownApp app, string name, string words, string when, bool listed, Action flip)
    {
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(22) });
        grid.RowDefinitions.Add(new RowDefinition()); grid.RowDefinitions.Add(new RowDefinition());
        var icon = NoticeAppIcon(app.Name, app.IconRef ?? NoticeAppIconRef(app.Key), 16, _app.Notices); icon.Margin = new Thickness(0, 1, 9, 0); icon.VerticalAlignment = VerticalAlignment.Top;
        Grid.SetRowSpan(icon, 2); grid.Children.Add(icon);
        var title = TextLine(name, 12.5, TextPrimary); title.TextTrimming = TextTrimming.CharacterEllipsis;
        Grid.SetColumn(title, 1); grid.Children.Add(title);
        var time = TextLine(when, 11, TextTertiary); time.Margin = new Thickness(12, 0, 0, 0); time.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(time, 2); grid.Children.Add(time);
        if (words.Length > 0)
        {
            var sample = TextLine(words, 11, TextTertiary); sample.TextTrimming = TextTrimming.CharacterEllipsis; sample.Margin = new Thickness(0, 1, 0, 0);
            Grid.SetColumn(sample, 1); Grid.SetColumnSpan(sample, 2); Grid.SetRow(sample, 1); grid.Children.Add(sample);
        }
        if (listed)
        {
            // Drawn in a fixed 16 by 16 box, its points set about the box's middle, so that it sits where the box does.
            var tick = new System.Windows.Shapes.Path { Data = Geometry.Parse("M3.5,8.2 L6.6,11.2 L12.5,5"), Stroke = UI.Brush(_palette.Accent), StrokeThickness = 1.6,
                StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round, Width = 16, Height = 16, Stretch = Stretch.None,
                HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
            Grid.SetColumn(tick, 3); Grid.SetRowSpan(tick, 2); grid.Children.Add(tick);
        }
        var item = ActionButton("", flip); item.Content = grid;
        item.HorizontalContentAlignment = HorizontalAlignment.Stretch; item.Padding = new Thickness(10, 6, 6, 6); item.Margin = new Thickness(0, 1, 0, 1);
        item.ToolTip = words.Length > 0 ? name + "\n" + words : name;
        AutomationProperties.SetName(item, (listed ? Loc.T("取消选出 ", "Take off ") : Loc.T("选出 ", "Choose ")) + name);
        return item;
    }

    // One application in "添加应用": icon, name and when, and under them its last notice's words (a running program's file); an
    // added one is shown, not chosen.
    private Button SentEntry(NoticeKnownApp app, string words, string when, bool added, Action add)
    {
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); grid.ColumnDefinitions.Add(new ColumnDefinition()); grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition()); grid.RowDefinitions.Add(new RowDefinition());
        var icon = NoticeAppIcon(app.Name, app.IconRef ?? NoticeAppIconRef(app.Key), 16, _app.Notices); icon.Margin = new Thickness(0, 1, 9, 0); icon.VerticalAlignment = VerticalAlignment.Top;
        Grid.SetRowSpan(icon, 2); grid.Children.Add(icon);
        var name = TextLine(app.Name, 12.5, added ? TextSecondary : TextPrimary); name.TextTrimming = TextTrimming.CharacterEllipsis;
        Grid.SetColumn(name, 1); grid.Children.Add(name);
        var time = TextLine(when, 11, TextTertiary); time.Margin = new Thickness(12, 0, 0, 0); time.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(time, 2); grid.Children.Add(time);
        if (words.Length > 0)
        {
            var sample = TextLine(words, 11, TextTertiary); sample.TextTrimming = TextTrimming.CharacterEllipsis; sample.Margin = new Thickness(0, 1, 0, 0);
            Grid.SetColumn(sample, 1); Grid.SetRow(sample, 1); grid.Children.Add(sample);
        }
        if (added)
        {
            var tag = new Border { BorderBrush = UI.Brush(_palette.Border), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(3), Padding = new Thickness(4, 0, 4, 0),
                Margin = new Thickness(12, 2, 0, 0), HorizontalAlignment = HorizontalAlignment.Right, Child = TextLine(Loc.T("已添加", "Added"), 10.5, TextTertiary) };
            Grid.SetColumn(tag, 2); Grid.SetRow(tag, 1); grid.Children.Add(tag);
        }
        var item = ActionButton("", add); item.Content = grid;
        item.HorizontalContentAlignment = HorizontalAlignment.Stretch; item.Padding = new Thickness(10, 6, 10, 6); item.Margin = new Thickness(0, 1, 0, 1);
        item.ToolTip = words.Length > 0 ? app.Name + "\n" + words : app.Name;
        AutomationProperties.SetName(item, (added ? Loc.T("已添加 ", "Added ") : Loc.T("添加 ", "Add ")) + app.Name);
        // An added one stays readable (IsEnabled would dim it to the point of not being read) but does nothing.
        if (added) { item.IsHitTestVisible = false; item.Focusable = false; }
        return item;
    }

    // No switch is on, so no notices are received: said at the top of the apps page, with the pages where the switches are.
    private void NoticesOffRow()
    {
        if (S.NoticesEnabled) return;
        var controls = new StackPanel { Orientation = Orientation.Horizontal };
        controls.Children.Add(ActionButton(Loc.T("收起外观", "Collapsed view"), () => ShowPage(1)));
        var expanded = ActionButton(Loc.T("展开外观", "Expanded view"), () => ShowPage(2)); expanded.Margin = new Thickness(6, 0, 0, 0);
        controls.Children.Add(expanded);
        var note = TextLine(Loc.T("可在“收起外观”或“展开外观”中开启", "Turn it on under Collapsed view or Expanded view"), 11.5, TextSecondary);
        Group(Row(Loc.T("通知未开启", "Notices are off"), controls, note));
    }

    // A group whose rows may hide (a status row with nothing to say): the dividers go with the rows they sit above.
    private void GroupShown(params FrameworkElement[] rows)
    {
        var panel = new StackPanel();
        foreach (var row in rows)
        {
            var divider = new Border { Height = 1, Background = UI.Brush(_palette.RowDivider) };
            if (panel.Children.Count > 0)
            {
                panel.Children.Add(divider);
                void Follow() => divider.Visibility = row.Visibility;
                Follow();
                row.IsVisibleChanged += (_, _) => Follow();
                _noticeStatusLines.Add(Follow);
            }
            panel.Children.Add(row);
        }
        Target.Children.Add(new Border { Child = panel, Background = Brushes.Transparent, BorderBrush = UI.Brush(Divider), BorderThickness = new Thickness(0, 1, 0, 0), Margin = new Thickness(0, 0, 0, 28) });
    }

    // How the settings learn whether brim is found in a terminal and add DeckIsland's folder to PATH; the rendering of this page
    // for checking puts its own in their place, so that it shows every state without reading or writing the registry.
    internal Func<bool> BrimOnPath = BrimCommand.OnPath;
    internal Func<string?> BrimAddToPath = BrimCommand.AddForUser;

    // Shown while DeckIsland's folder is not in PATH (the installer could not add it, or this is a portable copy), laid out as
    // AccessRow is: what is wrong and what follows from it, the button that sets it right for the current user, and behind the
    // info mark how to do the same by hand, with the folder to enter (which the second button copies: a description cannot be
    // copied from). A change that failed says why and points to doing it by hand. Once the folder is in PATH the row only
    // says what is left to do (open a new terminal), and is gone the next time the page is built. The registry is read when
    // the page is built and after the button, not with every refresh.
    private FrameworkElement PathRow()
    {
        bool onPath = BrimOnPath(), added = false;
        string problem = "", folder = BrimCommand.Folder;
        var title = TextLine("", 13, _palette.Negative, FontWeights.SemiBold);
        title.VerticalAlignment = VerticalAlignment.Center;
        var help = HelpIcon(Loc.T("brim 命令未加入 PATH", "brim is not on PATH"), () => Loc.T(
            "手动添加：在开始菜单搜索“环境变量”，打开“编辑账户的环境变量”，在“用户变量”中选中 Path，点“编辑”，再点“新建”，填入下面的目录，确定后重新打开终端。\n",
            "To add it by hand: search the Start menu for \"environment variables\", open \"Edit environment variables for your account\", select Path under \"User variables\", choose Edit, then New, enter the folder below, confirm, and open a new terminal.\n") + folder, 14);
        var heading = new HelpHeading(title, help) { HorizontalAlignment = HorizontalAlignment.Left };
        var detail = StatusLine(() => problem.Length > 0 ? (problem, true)
            : added ? (Loc.T("重新打开终端后生效", "Open a new terminal to use it"), false)
            : onPath ? ("", false)
            : (Loc.T("终端、脚本和 AI 工具的钩子找不到 brim，无法通过它向 DeckIsland 发送提示。", "Terminals, scripts and the hooks of AI tools do not find brim, and cannot send notices to DeckIsland through it."), false));
        var labels = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 10, 12, 10) };
        labels.Children.Add(heading); labels.Children.Add(detail);
        var row = new Grid { MinHeight = 44 };
        row.ColumnDefinitions.Add(new ColumnDefinition()); row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        string copyName = Loc.T("复制目录", "Copy folder");
        Button? copy = null;
        copy = ActionButton(copyName, () =>
        {
            bool done = NoticeCenter.Copy(folder);
            copy!.Content = done ? Loc.T("已复制", "Copied") : Loc.T("复制失败", "Copy failed");
            var back = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
            back.Tick += (_, _) => { back.Stop(); copy.Content = copyName; };
            back.Start();
        });
        copy.ToolTip = folder;
        var add = ActionButton(Loc.T("加入 PATH", "Add to PATH"), () => { });
        // Drawn as a button, with its border and fill ("添加应用" on this page is drawn so): it is what sets the row right, and
        // must not read as one more word beside the title.
        add.Style = (Style)FindResource("SettingsOutlineButton");
        var controls = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        controls.Children.Add(copy); controls.Children.Add(add);
        Grid.SetColumn(controls, 1);
        row.Children.Add(labels); row.Children.Add(controls);
        void Update()
        {
            title.Text = onPath ? added ? Loc.T("brim 命令已加入 PATH", "brim is on PATH now") : "" : Loc.T("brim 命令未加入 PATH", "brim is not on PATH");
            title.Foreground = UI.Brush(onPath ? TextPrimary : _palette.Negative);
            // In PATH there is nothing left to do by hand.
            help.Visibility = controls.Visibility = onPath ? Visibility.Collapsed : Visibility.Visible;
            row.Visibility = title.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        }
        add.Click += (_, _) =>
        {
            string? failed = BrimAddToPath();
            onPath = added = failed is null;
            problem = failed is null ? "" : Loc.T("无法修改 PATH：", "PATH could not be changed: ") + failed.TrimEnd('.', '。', ' ') + Loc.T("。请按标题旁的说明手动添加。", ". Add it by hand as the description beside the title says.");
            foreach (var line in _noticeStatusLines.ToList()) line();
        };
        Update(); _noticeStatusLines.Add(Update);
        return row;
    }

    // Windows' own banner switch of an application, as Windows has it now (NoticeBanners.Shown), read again when the settings window
    // comes forward. Switching it writes Windows' setting at once; one that does not stay is put back and said under the name. Off
    // and unchangeable while the application's notifications are off in Windows; none for an id Windows keeps no setting under.
    private CheckBox? BannerSwitch(NoticeCenter center, string appId, string name)
    {
        if (!NoticeBanners.Usable(appId) || appId == WindowsNoticeSource.OwnAppId) return null;
        bool reading = false;
        CheckBox? toggle = null;
        toggle = NoticeToggle(name + " · " + Loc.T("系统横幅", "System banner"), false, value =>
        {
            if (reading) return;
            if (NoticeBanners.SetShown(center.BannerRegistry, appId, value)) _bannerNotes.Remove(appId);
            else _bannerNotes[appId] = value ? Loc.T("未能打开系统横幅，请在 Windows 设置中打开", "The system banner could not be turned on; turn it on in Windows Settings")
                : Loc.T("未能关闭系统横幅，请在 Windows 设置中关闭", "The system banner could not be turned off; turn it off in Windows Settings");
            Read();
        });
        CenterInColumn(toggle);
        void Read()
        {
            bool? shown;
            try { shown = NoticeBanners.Shown(center.BannerRegistry, appId); }
            catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException or System.Security.SecurityException) { shown = null; }
            if (shown is null) _bannerNotes[appId] = NotificationsOffNote;
            else if (_bannerNotes.TryGetValue(appId, out var note) && note == NotificationsOffNote) _bannerNotes.Remove(appId);
            reading = true;
            toggle!.IsChecked = shown == true;
            toggle.IsEnabled = shown is not null;
            reading = false;
            foreach (var line in _noticeStatusLines.ToList()) line();
        }
        Read();
        _bannerSwitches.Add(Read);
        return toggle;
    }

    // What went wrong with an application's banner switch, said under its name, by application id.
    private readonly Dictionary<string, string> _bannerNotes = new(StringComparer.OrdinalIgnoreCase);
    // The note of an application whose notifications are off in Windows altogether (no banner to switch, nothing reaches DeckIsland).
    private static string NotificationsOffNote => Loc.T("Windows 中已关闭这个应用的通知", "This app's notifications are off in Windows");

    // Whether an application's notices show on the island as they arrive ("岛上提示"); off, they only go to the notices page
    // (NoticeAppRule.Level Silent). The level they show at is fixed (NoticeLevels.Resolve).
    private CheckBox IslandSwitch(string key, string name, NoticeAppRule? rule)
    {
        var toggle = NoticeToggle(name + " · " + Loc.T("岛上提示", "On the island"), rule?.Level != NoticeLevel.Silent, value =>
        {
            EditRule(key, name, r => r.Level = value ? NoticeLevel.Auto : NoticeLevel.Silent);
            foreach (var line in _noticeStatusLines.ToList()) line();
            // The own looks open under the row say whether the notices show.
            if (_noticeAppsOpen.Contains(key)) ShowPage(_page);
        });
        CenterInColumn(toggle);
        return toggle;
    }

    // Changes an application's rule, adding it for a source that had none; a source's rule that no longer differs from having none
    // goes, so the list holds only what the user chose. A rule is what lists a Windows application or a command-line source on
    // the "应用" page, so theirs stays.
    private void EditRule(string key, string name, Action<NoticeAppRule> edit) => Change(s =>
    {
        var rule = s.NoticeRule(key);
        if (rule is null) { rule = new NoticeAppRule { Key = key, Name = name }; s.NoticeApps.Add(rule); }
        edit(rule);
        if (!NoticeKeys.OnAppList(key) && !ProgramSource(key) && rule.Enabled && rule.Level == NoticeLevel.Auto && rule.Styles is null && rule.SavedStyles is null && rule.Calls)
            s.NoticeApps.Remove(rule);
    });

    // One kind of an application's notices that its own looks set apart: its name, what it is, the level it shows at, and its look
    // in NoticeLevelStyles. Shown reads the look; Pick does too, making the calls' own look on their first change.
    private sealed record LookKind(string Name, string About, NoticeLevel Level, Func<NoticeLevelStyles, NoticeStyle> Shown, Func<NoticeLevelStyles, NoticeStyle> Pick);

    // The kinds an application's own looks list: a program's two levels (its messages ask for either); else its notices or
    // messages (level 2), a chat's calls while they are read and shown ("提示来电"), and a clock's, a calendar's or a to-do
    // list's notices that stay until handled.
    private static List<LookKind> LookKinds(string key, string name, NoticeAppRule? rule)
    {
        if (ProgramSource(key))
            return
            [
                new(Loc.T("闪动", "Flash"), Loc.T("用 --level flash 或不指定等级发送时，提示一次。", "Sent with --level flash or no level; shown once."), NoticeLevel.Glow, s => s.Flash, s => s.Flash),
                new(Loc.T("常驻", "Stay"), Loc.T("用 --level persistent 发送或请求审批、回答时，留在岛上直到处理。", "Sent with --level persistent, or asking for an approval or an answer; stays until handled."),
                    NoticeLevel.Persistent, s => s.Stay, s => s.Stay)
            ];
        bool chat = key.StartsWith("flash:", StringComparison.Ordinal) || NoticeGlyphs.App(key, name) is NoticeGlyph.Chat;
        var kinds = new List<LookKind>
        {
            chat ? new(Loc.T("消息", "Messages"), Loc.T("收到新消息时，提示一次后恢复原样。", "When a new message arrives; shown once."), NoticeLevel.Glow, s => s.Flash, s => s.Flash)
                 : new(Loc.T("通知", "Notices"), Loc.T("收到通知时，提示一次后恢复原样。", "When a notice arrives; shown once."), NoticeLevel.Glow, s => s.Flash, s => s.Flash)
        };
        if (key.StartsWith("windows:", StringComparison.Ordinal) && NoticeTimeSources.ForApp(key["windows:".Length..]) is { } source)
            kinds.Add(source.Role switch
            {
                NoticeTimeRole.Clock => new(Loc.T("闹钟与计时器", "Alarms and timers"), Loc.T("闹钟响铃或计时器结束时，留在岛上直到处理。", "When an alarm rings or a timer ends; stays until handled."),
                    NoticeLevel.Persistent, s => s.Stay, s => s.Stay),
                NoticeTimeRole.Reminders => new(Loc.T("提醒", "Reminders"), Loc.T("提醒到时，留在岛上直到处理。", "When a reminder is due; stays until handled."), NoticeLevel.Persistent, s => s.Stay, s => s.Stay),
                _ => new(Loc.T("日程提醒", "Event reminders"), Loc.T("日程开始前，留在岛上直到处理。", "Before an event starts; stays until handled."), NoticeLevel.Persistent, s => s.Stay, s => s.Stay)
            });
        if (NoticeKeys.IsModule(key))
            kinds.Add(new(Loc.T("计时与日程提醒", "Timer and event reminders"),
                Loc.T("倒计时到期或日程提醒时显示，直到处理。", "Shown when a timer ends or an event is due, until handled."),
                NoticeLevel.Persistent, style => style.Stay, style => style.Stay));
        return kinds;
    }

    // A source of the command line or WSL, whose messages may ask for any level.
    private static bool ProgramSource(string key) => key.StartsWith("cli:", StringComparison.Ordinal) || key.StartsWith("wsl:", StringComparison.Ordinal);

    // Under an application's row: "提示来电" for a chat whose calls are read, and "提示样式": the General page's looks, or its own
    // ("自定义", a copy of the General page's the first time; going back puts them aside, and choosing "自定义" again brings them
    // back). Its own looks list each kind of its notices (LookKinds) with a form for its look. While its notices do not show on
    // the island, both are dimmed and its own looks are not listed. A change of either builds this part again, not the page.
    private FrameworkElement OwnLooks(string key, string name, string? iconRef)
    {
        var holder = new Border { Margin = new Thickness(32, 0, 0, 8) };
        void Build()
        {
            var rule = S.NoticeRule(key);
            bool shows = S.NoticeReceives(key) && rule?.Level != NoticeLevel.Silent;
            var panel = new StackPanel();
            void Add(FrameworkElement row)
            {
                panel.Children.Add(new Border { Height = 1, Background = UI.Brush(_palette.RowDivider) });
                panel.Children.Add(row);
            }
            string styleTitle = Loc.T("提示样式", "Notice style");
            var choice = NoticeSegments(name + " · " + styleTitle, "NoticeOwn" + key, rule?.Styles is not null,
                [(false, Loc.T("通用样式", "General style")), (true, Loc.T("自定义", "Custom"))], own =>
                {
                    EditRule(key, name, r =>
                    {
                        if (own) { r.Styles = r.SavedStyles ?? S.NoticeStyles.Copy(); r.SavedStyles = null; }
                        else { r.SavedStyles = r.Styles; r.Styles = null; }
                    });
                    foreach (var line in _noticeStatusLines.ToList()) line();
                    // After the segment has handed its choice over.
                    Dispatcher.BeginInvoke(Build);
                }, Loc.IsEnglish ? 240 : 200);
            choice.IsEnabled = shows;
            var off = shows ? null : TextLine(Loc.T("这个应用的通知不在岛上显示", "This app's notices do not show on the island"), 11.5, TextSecondary);
            Add(Row(styleTitle, choice, off, () => Loc.T("通用样式：按“通知 › 通用”页的闪动、常驻样式显示。\n自定义：只用于这个应用，优先于“通用”页和消息自己指定的样式。",
                "General style: as the Notices › General page shows flash and stay notices.\nCustom: for this app only, before the General page and what a message asks for.")));
            if (shows && rule?.Styles is { } styles)
                foreach (var kind in LookKinds(key, name, rule))
                {
                    Add(LookKindRow(kind.Name, kind.About, () =>
                    {
                        if (S.NoticeRule(key)?.Styles is { } now) _app.Notices.SendLookSample(name, iconRef, kind.Name, kind.Level, kind.Shown(now));
                    }));
                    var look = kind.Shown(styles);
                    void Edit(Action<NoticeStyle> change) => EditRule(key, name, r => { r.Styles ??= S.NoticeStyles.Copy(); change(kind.Pick(r.Styles)); });
                    FrameworkElement? time = null;
                    if (kind.Level != NoticeLevel.Persistent)
                    {
                        string title = Loc.T("停留时间", "Shown for");
                        time = LookCell(title, LookSlider(name + " " + kind.Name + " " + title, look.Seconds, NoticeStyle.SecondsSteps,
                            seconds => seconds.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture) + Loc.T(" 秒", " s"), seconds => Edit(own => own.Seconds = seconds)));
                    }
                    panel.Children.Add(LookForm(time, look, kind.Level, Edit, "NoticeOwn" + key + kind.Name, name + " " + kind.Name, Loc.T("跟随应用图标的颜色", "The app icon's color")));
                }
            holder.Child = panel;
        }
        Build();
        return holder;
    }

    // The sources that send through brim (a script or a program of the user's) and WSL applications' desktop notifications. Each
    // is received without a row; one is listed to be set apart, chosen in "管理来源" from those that have sent, as a source is
    // known only by the name its first notice gives. A coding agent's hook is not one of them (AgentSource). Last, what brim
    // notify list and remove may reach.
    private void ProgramSourcesSection(NoticeCenter center)
    {
        // brim.exe, the command line; a copy without it (an older folder) has brim-notify's program in its place.
        var helper = BrimCommand.File;
        var copy = ActionButton(Loc.T("复制命令行路径", "Copy command line path"), () => { try { Clipboard.SetText(helper); } catch (System.Runtime.InteropServices.ExternalException) { } });
        copy.ToolTip = helper;
        string manageName = Loc.T("管理来源", "Manage sources");
        var manage = AddAppButton(manageName, ProgramSourceMenu, manageName);
        var actions = new StackPanel { Orientation = Orientation.Horizontal };
        actions.Children.Add(copy); actions.Children.Add(manage);
        SectionTitle(Loc.T("命令行与程序", "Command line and programs"), actions, () => Loc.T(
            "DeckIsland 自带命令行工具 brim。自己写的脚本或程序可以用它把提示发到岛上，用法见使用说明。\n程序第一次用 brim 发来提示后，才能在“管理来源”中选出它，单独关闭岛上提示或接收；取消选出后恢复默认设置。",
            "DeckIsland comes with a command line tool, brim. Scripts and programs of your own can use it to show notices on the island; see the documentation for how.\nOnce a program has sent its first notice through brim, it can be chosen in Manage sources and kept off the island or not received; taking it off the list goes back to the default settings."));
        var listed = S.NoticeApps.Where(rule => ProgramSource(rule.Key) && !AgentSource(center, rule.Key)).ToList();
        var rows = new List<FrameworkElement>();
        var pipe = StatusLine(() => center.PipeError is { } error ? (Loc.T("本地通道不可用：", "The local channel is unavailable: ") + error, true) : ("", false));
        var pipeRow = new Border { Child = pipe, Padding = new Thickness(0, 10, 0, 10) };
        void ShowPipe() => pipeRow.Visibility = pipe.Visibility;
        ShowPipe(); _noticeStatusLines.Add(ShowPipe);
        rows.Add(pipeRow);
        // brim is found in a terminal only while DeckIsland's folder is in PATH, where the installer puts it. Where that did not
        // work, or for a portable copy, this row says so and adds it for the current user. The registry is read when the page
        // is built and after the button, not with every refresh of the status lines.
        if (BrimCommand.Installed) rows.Add(PathRow());
        if (listed.Count == 0)
        {
            // What brim is first, since most never use it; then why a program shows here only once it has sent.
            var what = TextLine(Loc.T("DeckIsland 自带命令行工具 brim。自己写的脚本或程序可以用它把提示发到岛上，例如编译完成、备份结束时提醒你。通常无需使用，用法见",
                "DeckIsland comes with a command line tool, brim. Scripts and programs of your own can use it to show notices on the island, such as when a build or a backup finishes. It is not needed otherwise; see "), 12, TextSecondary);
            what.TextWrapping = TextWrapping.Wrap; what.LineHeight = 18;
            what.Inlines.Add(InlineLink(Loc.T("使用说明 ↗", "the documentation ↗"), Updates.GitHubUpdates.RepositoryUrl + Loc.T("/blob/main/docs/zh-CN/notices.md#brim-命令", "/blob/main/docs/en-US/notices.md#the-brim-command")));
            what.Inlines.Add(new System.Windows.Documents.Run(Loc.T("。", ".")));
            var when = TextLine(Loc.T("程序第一次用 brim 发来提示后，这里才能列出它的名称。这些提示默认都会接收；要单独关闭或调整某个程序，请在“管理来源”中选出它。",
                "A program can be listed here only once its first notice through brim has given its name. Its notices are received by default; to turn one off or set it apart, choose it in Manage sources."), 12, TextSecondary);
            when.TextWrapping = TextWrapping.Wrap; when.LineHeight = 18; when.Margin = new Thickness(0, 6, 0, 0);
            var none = new StackPanel(); none.Children.Add(what); none.Children.Add(when);
            rows.Add(new Border { Child = none, Padding = new Thickness(0, 13, 0, 13) });
        }
        else
        {
            rows.Add(AppColumns(windows: false));
            foreach (var rule in listed) rows.Add(NoticeAppRow(center, rule.Key, SourceName(rule.Key, AppName(center, rule)), windows: false));
        }
        // What brim notify list and remove may reach (NoticeEntries): without this, the notices the command line sent only.
        rows.Add(Toggle(Loc.T("允许命令行读取和删除所有通知", "Let the command line list and remove all notices"), S.NoticeCommandAccess, value => Change(s => s.NoticeCommandAccess = value),
            help: Loc.T("关闭时，命令行只能读取和删除它自己发来的提示。\n开启后，可以读取和删除 DeckIsland 收到的所有通知，包括微信、QQ 等应用的通知；删除 Windows 应用的通知时，Windows 通知中心里的也会删除。本机的任何程序都可以使用命令行。",
                "When off, the command line lists and removes only the notices it sent.\nWhen on, it lists and removes every notice DeckIsland receives, WeChat's, QQ's and other apps' included; removing a Windows app's notice also removes it from Windows' notification center. Any program on this PC can use the command line.")));
        GroupShown([.. rows]);
    }

    // A source a coding agent's hook sends under: its tool is set on the "AI 编程工具" page, not among the command line's sources.
    // Known by its notices (NoticeKnownApp.Agent), and a built-in tool by its name before it has sent.
    private static bool AgentSource(NoticeCenter center, string key)
        => center.Hub.KnownApps.Any(app => app.Key == key && app.Agent) || DeckIsland.Core.Agents.AgentHarnesses.All.Any(harness => key == NoticeKeys.Cli(null, harness.Name));

    // A WSL source is named with its distribution, as the same name may send from Windows and from each distribution.
    private static string SourceName(string key, string name)
    {
        string rest = key.StartsWith("cli:", StringComparison.Ordinal) ? key[4..] : key.StartsWith("wsl:", StringComparison.Ordinal) ? key[4..] : "";
        int colon = rest.IndexOf(':');
        return colon > 0 && rest[(colon + 1)..] == name ? name + " · " + rest[..colon] : name;
    }

}
