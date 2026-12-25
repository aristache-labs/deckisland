using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using DeckIsland.Core;
using G = DeckIsland.Core.DockReplacementWidgetGallery;

namespace DeckIsland;

public partial class SettingsWindow
{
    private const string DockSearchWidget = DockReplacementItems.WindowsPrefix + "searchbox";
    private TextBox? _pageSearch; // Ctrl K goes to it; only the page that has one sets it.
    private string _widgetQuery = "";
    private string _widgetCategory = "all";

    private void DockWidgetsPageRows(DockReplacementSettings d)
    {
        var opacity = DockSliderRow(Loc.T("展开页面的不透明度", "Expanded page opacity"), Loc.T("点击小组件后打开的页面的背景。", "The background of the page a widget opens when you click it."),
            d.WidgetOpacity, 0, 100, 1, " %", v => d.WidgetOpacity = v);
        opacity.Tag = null;
        opacity.IsEnabled = !d.WidgetOpacityFollowsBar;
        if (d.WidgetOpacityFollowsBar) opacity.Opacity = 0.45;
        DockGeneralSection(Loc.T("小组件设置", "Widget settings"), Loc.T("小组件展开的页面以及如何在栏上移动。", "The pages widgets open and how widgets move along the bar."),
        [
            opacity,
            DockSwitch(Loc.T("使用外观的透明度", "Use Appearance transparency"), d.WidgetOpacityFollowsBar, v => d.WidgetOpacityFollowsBar = v,
                Loc.T("展开的页面使用外观 > 背景与玻璃中的透明度，与栏一致。", "Expanded pages follow Transparency under Background and glass in Appearance, the same as the bar."), rebuild: true),
            DockSwitch(Loc.T("随时拖动", "Drag and drop at any time"), d.DragWithoutSettings, v => d.DragWithoutSettings = v,
                Loc.T("关闭后，只有在设置打开时才能拖动。", "Off, widgets move only while Settings is open.")),
        ]);
        string searchName = Loc.T("搜索小组件", "Search widgets");
        var search = new TextBox
        {
            Style = (Style)FindResource("SettingsField"), Text = _widgetQuery,
            Height = 52, FontSize = 15, Padding = new Thickness(46, 0, 72, 0), VerticalContentAlignment = VerticalAlignment.Center,
        };
        search.Loaded += (_, _) => { if (search.Template?.FindName("Chrome", search) is Border chrome) chrome.CornerRadius = new CornerRadius(14); };
        AutomationProperties.SetName(search, searchName); AutomationProperties.SetAcceleratorKey(search, "Ctrl+K");
        _pageSearch = search;
        var icon = new TextBlock
        {
            Text = DockItemInfo.Glyph(DockSearchWidget), FontFamily = DockSymbols, FontSize = 18,
            Foreground = UI.Brush(TextSecondary), VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(18, 0, 0, 0), IsHitTestVisible = false,
        };
        var placeholder = TextLine(Loc.T("搜索小组件 — 试试时钟、CPU 或天气", "Search widgets — try clock, CPU or weather"), 15, TextSecondary);
        placeholder.VerticalAlignment = VerticalAlignment.Center;
        placeholder.Margin = new Thickness(46, 0, 72, 0);
        placeholder.IsHitTestVisible = false;
        var keyHint = new Border
        {
            Height = 26, Padding = new Thickness(8, 0, 8, 0), CornerRadius = new CornerRadius(7), Background = UI.Brush(_palette.Tile),
            BorderBrush = UI.Brush(_palette.ButtonBorder), BorderThickness = new Thickness(1), Margin = new Thickness(0, 0, 12, 0),
            HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false,
            Child = TextLine("Ctrl K", 11.5, TextSecondary, FontWeights.SemiBold).Also(t => t.VerticalAlignment = VerticalAlignment.Center),
        };
        Outer.Children.Add(new Grid { Margin = new Thickness(0, 0, 0, 14), Children = { search, icon, placeholder, keyHint } });

        var tabs = new WrapPanel { Margin = new Thickness(0, 0, 0, 14) };
        AutomationProperties.SetName(tabs, Loc.T("小组件类别", "Widget categories"));
        Outer.Children.Add(tabs);
        var list = new StackPanel();
        Outer.Children.Add(list);
        void Fill()
        {
            placeholder.Visibility = search.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            list.Children.Clear();
            var previous = _target;
            _target = list;
            try { DockWidgetCards(d); }
            finally { _target = previous; }
        }

        (string Id, string Label)[] categories =
        [
            ("all", Loc.T("全部", "All")), ("search", Loc.T("搜索", "Search")),
            ("timer", Loc.T("计时器", "Timer")), ("usage", DockItemInfo.Name("rings")),
            ("media", Loc.T("媒体", "Media")), ("system", Loc.T("系统", "System")),
            ("plan", Loc.T("时间与计划", "Time & plan")), ("tools", Loc.T("工具", "Tools")), ("windows", "Windows"),
        ];
        var everything = DockReplacementItems.Widgets.Prepend(DockSearchWidget)
            .Concat(DockReplacementItems.WindowsButtons.Select(b => DockReplacementItems.WindowsPrefix + b)).Distinct().ToList();
        foreach (var (id, label) in categories)
        {
            int count = id == "all" ? everything.Count : everything.Count(w => DockWidgetCategory(w) == id);
            bool chosen = id == _widgetCategory;
            var badge = new Border
            {
                MinWidth = 18, Height = 18, Padding = new Thickness(5, 0, 5, 0), CornerRadius = new CornerRadius(9), Margin = new Thickness(8, 0, 0, 0),
                Background = UI.Brush(_palette.Dark ? chosen ? "#111114" : "#26262D" : chosen ? "#FFFFFF" : "#E8EAF1"), VerticalAlignment = VerticalAlignment.Center,
                Child = TextLine(count.ToString(), 11, chosen ? _palette.Dark ? "#ECECF1" : "#17181C" : TextSecondary, FontWeights.SemiBold).Also(t => t.HorizontalAlignment = HorizontalAlignment.Center),
            };
            var tab = new RadioButton
            {
                Style = (Style)FindResource("DockWidgetChip"), GroupName = "DockWidgetCategories", IsChecked = chosen,
                Content = new StackPanel { Orientation = Orientation.Horizontal, Children = { new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center }, badge } },
            };
            AutomationProperties.SetName(tab, $"{label} {count}");
            tab.Checked += (_, _) => { _widgetCategory = id; ShowPage(_page); };
            tabs.Children.Add(tab);
        }
        search.TextChanged += (_, _) => { _widgetQuery = search.Text; Fill(); };
        Fill();
    }

    private static string DockWidgetCategory(string id) => id switch
    {
        DockSearchWidget or "sys:search" => "search",
        "timer" or "stopwatch" => "timer",
        "rings" => "usage",
        "title" or "mic" => "media",
        "readings" or "disk" or "processes" or "battery" or "temps" or "cpuram" or "bluetooth" or "keepawake" => "system",
        "clock" or "calendar" or "weather" or "todo" or "progress" or "date" or "world" => "plan",
        _ when id.StartsWith(DockReplacementItems.WindowsPrefix, StringComparison.Ordinal) => "windows",
        _ => "tools",
    };

    private void DockWidgetCards(DockReplacementSettings d)
    {
        bool Matches(string id) => (_widgetCategory == "all" || DockWidgetCategory(id) == _widgetCategory) &&
            G.Matches(id, DockItemInfo.Name(id), _widgetQuery, Loc.T);

        var ids = DockReplacementItems.Widgets.Prepend(DockSearchWidget).Where(Matches).ToList();
        foreach (var id in ids)
        {
            var hint = WidgetNeeds(d, id) ?? WidgetAbout(id);
            var header = DockWidgetRow(d, id, hint);
            var overview = new WrapPanel();
            var rows = new List<FrameworkElement>();
            if (G.HasVersions(id)) overview.Children.Add(DockVersions(d, id));
            else if (id == "downloads" && VersionSample(id, null) is { } during)
            {
                var idle = new TextBlock
                {
                    Text = DockItemInfo.Glyph(id), FontFamily = DockSymbols, FontSize = 18, Foreground = Brushes.White,
                    Opacity = DockReplacementWindowsButtons.Dim, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center,
                };
                overview.Children.Add(DockStaticTile(during, Loc.T("下载时", "During a download")));
                overview.Children.Add(DockStaticTile(idle, Loc.T("没有下载", "No download")));
            }
            else if (VersionSample(id, null, quotaSettings: d) is { } sample)
            {
                overview.Children.Add(DockStaticTile(sample, DockItemInfo.Name(id)));
                if (id == "rings") rows.AddRange(DockQuotaOptions(d));
            }
            if (id == DockSearchWidget)
            {
                rows.Add(DockSwitch(Loc.T("搜索框彩色像素", "Coloured pixels in the search box"), d.SearchGlow, v => d.SearchGlow = v,
                    Loc.T("搜索框等待输入时的柔和闪光。", "A soft animated shimmer while the box waits for input.")));
                AddSearchAi(rows, d);
            }
            if (id == "wallpaper")
            {
                rows.Add(DockField(Loc.T("Pixabay API 密钥", "Pixabay API key"), DockWallpapers.Key, "key", v => v.Length <= 120 && v.All(c => c is not (' ' or '"' or '&')) ? v : null,
                    v => DockWallpapers.SetKey(v), Loc.T("图库需要你自己的免费密钥：在 pixabay.com/api/docs 登录后可见。普通密钥下载 1280 像素宽的图片，申请完整 API 权限可得原图。密钥加密保存在这台电脑上。",
                        "The Collection needs a free key of your own, shown at pixabay.com/api/docs once you sign in. A plain key downloads 1280 px wide pictures; ask Pixabay for full API access for the originals. The key is kept encrypted on this PC.")));
                var wall = DockWallpapers.State;
                rows.Add(Row(Loc.T("图库内容", "Collection shows"), ProfileCombo(Loc.T("图库内容", "Collection shows"), [.. DockWallpapers.Feeds.Select(f => Loc.T(f.Zh, f.En))],
                    Math.Max(0, Array.FindIndex(DockWallpapers.Feeds, f => f.Code == wall.Feed)), i => DockWallpapers.Save(DockWallpapers.State with { Feed = DockWallpapers.Feeds[i].Code })), null));
                rows.Add(Row(Loc.T("图库分类", "Category"), ProfileCombo(Loc.T("图库分类", "Category"), [.. DockWallpapers.Categories.Select(c => Loc.T(c.Zh, c.En))],
                    Math.Max(0, Array.FindIndex(DockWallpapers.Categories, c => c.Code == wall.Category)), i => DockWallpapers.Save(DockWallpapers.State with { Category = DockWallpapers.Categories[i].Code })), null));
            }
            // The widget's own switches, with Crest's notes under the first.
            var toggles = WidgetToggles(d, id);
            for (int i = 0; i < toggles.Count; i++)
            {
                var (name, value, set, enabled) = toggles[i];
                rows.Add(DockSwitch(name, value, set, i == 0 ? ToggleNote(id) : null, rebuild: true, enabled: enabled));
            }
            if (id == "clock" && G.VariantOf(d.WidgetVariants, "clock") == "zones") rows.Add(DockSecondCity(d));
            // The WhatsApp card counts WhatsApp alone.
            if (id == "unread" && G.VariantOf(d.WidgetVariants, "unread") != "whatsapp")
                foreach (var app in UnreadChoices(d))
                    rows.Add(DockSwitch(app.Name, app.On, on => d.UnreadApps = UnreadPick(d.UnreadApps, app.Id, on),
                        app.First ? Loc.T("最多三个。通知中心里还在的通知会被计数。", "Up to three. What is still in the notification centre counts.") : null, rebuild: true,
                        enabled: app.On || d.UnreadApps.Count < MaxUnread));
            if (id == "github")
            {
                rows.Add(DockField(Loc.T("用户名", "Username"), d.GithubUser, "octocat", v => DeckIsland.Core.DockReplacementGithub.ValidUser(v) || v.Length == 0 ? v : null,
                    v => d.GithubUser = v, Loc.T("每小时读取一次公开的贡献页面。", "Reads the public contributions page once an hour.")));
                rows.Add(DockField(Loc.T("概览的仓库", "Repository for the overview"), d.GithubRepo, Loc.T("你的全部仓库", "All your repositories"),
                    v => v.Length == 0 ? "" : DeckIsland.Core.DockReplacementGithub.CleanRepo(v) is { Length: > 0 } r ? r : null,
                    v => d.GithubRepo = v, Loc.T("概览版本的星标、拉取请求和议题。留空：你的全部仓库。", "Stars, pull requests and issues for the Overview version. Empty: all your repositories.")));
            }
            DockWidgetCard(id, header, overview.Children.Count > 0 ? overview : null, rows);
        }

        var buttons = DockReplacementItems.WindowsButtons.Select(b => DockReplacementItems.WindowsPrefix + b)
            .Where(id => id != DockSearchWidget && Matches(id)).ToList();
        if (buttons.Count > 0) DockWindowsButtonsCard(d, buttons);
        if (ids.Count == 0 && buttons.Count == 0)
            Outer.Children.Add(StatusBox(BoxTone.Neutral, Loc.T("没有匹配的小组件", "No matching widgets"), Loc.T("换个词或选择其他类别。", "Try another search or category.")));
    }

    private IEnumerable<FrameworkElement> DockQuotaOptions(DockReplacementSettings d)
    {
        FrameworkElement Choice<T>(string title, string description, T selected, (T Value, string Label)[] options,
            Action<DockReplacementSettings, T> set, bool enabled = true)
        {
            int index = Array.FindIndex(options, option => EqualityComparer<T>.Default.Equals(option.Value, selected));
            var combo = ProfileCombo(title, options.Select(option => option.Label).ToList(), index,
                i => DockEdit(s => set(s, options[i].Value), rebuild: true));
            combo.IsEnabled = enabled;
            return Row(title, combo, DockCaption(description));
        }

        yield return MusicChoice(Loc.T("配额显示方式", "Show quota as"), d.UsageWidgetRemaining,
            [(false, Loc.T("已用额度", "Used")), (true, Loc.T("剩余额度", "Left"))],
            remaining => DockEdit(s => s.UsageWidgetRemaining = remaining, rebuild: true), width: 200,
            help: Loc.T("已用比例随用量增加，剩余比例随用量减少。", "Used counts up as you consume quota. Left shows what remains."));
        yield return Choice<ProviderId?>(Loc.T("跟随的应用", "App to follow"),
            Loc.T("聚焦 AI 应用时，显示该应用或固定提供商的配额。", "While an AI app is focused, show its quota or the quota for a pinned provider."),
            d.UsageWidgetProvider, [(null, Loc.T("活动 AI 应用", "Active AI app")), (ProviderId.Claude, "Claude"), (ProviderId.Codex, "Codex")],
            (s, provider) => s.UsageWidgetProvider = provider);
        yield return DockSwitch(Loc.T("会话限额", "Session limit"), d.UsageWidgetSession, v => d.UsageWidgetSession = v,
            Loc.T("显示较短的滚动配额。", "Show the short rolling quota."), rebuild: true, enabled: !d.UsageWidgetSession || d.UsageWidgetWeekly);
        yield return DockSwitch(Loc.T("每周限额", "Weekly limit"), d.UsageWidgetWeekly, v => d.UsageWidgetWeekly = v,
            Loc.T("显示较长的配额窗口。", "Show the longer quota window."), rebuild: true, enabled: !d.UsageWidgetWeekly || d.UsageWidgetSession);
        yield return DockSwitch(Loc.T("距重置时间", "Time until reset"), d.UsageWidgetResetTime, v => d.UsageWidgetResetTime = v,
            Loc.T("在配额名称旁显示倒计时。", "Show the countdown next to each quota."), rebuild: true);
        yield return DockSwitch(Loc.T("空闲时隐藏", "Hide when idle"), d.UsageWidgetHideIdle, v => d.UsageWidgetHideIdle = v,
            Loc.T("仅在代理报告正在工作或等待你的回复时显示。", "Show only while an agent reports work or is waiting for your input."), rebuild: true);
        yield return DockSwitch(Loc.T("警告颜色", "Warning colours"), d.UsageWidgetWarningColors, v => d.UsageWidgetWarningColors = v,
            Loc.T("接近限额时用琥珀色和红色标记。", "Use amber and red as usage approaches the limit."), rebuild: true);
        yield return Choice(Loc.T("警告阈值", "Warn at"), Loc.T("达到此已用比例时开始警告。", "Start warning when this much quota is used."),
            d.UsageWidgetWarnAt, [(75, Loc.T("已用 75%", "75% used")), (80, Loc.T("已用 80%", "80% used")), (90, Loc.T("已用 90%", "90% used"))],
            (s, threshold) => s.UsageWidgetWarnAt = threshold, enabled: d.UsageWidgetWarningColors);
        yield return Choice(Loc.T("点击时打开", "Click opens"), Loc.T("点击 Dock 上的小组件时执行的操作。", "Choose what a click on the Dock widget does."),
            d.UsageWidgetClick, [(DockQuotaClick.Usage, Loc.T("配额与用量", "Quotas and usage")), (DockQuotaClick.App, Loc.T("AI 应用", "The AI app")),
                (DockQuotaClick.Nothing, Loc.T("无操作", "Nothing"))], (s, action) => s.UsageWidgetClick = action);
    }

    private const string DockOnBarGreen = "#3ECF8E";

    // The design's icon colour per kind of widget.
    private static string DockWidgetTint(string id) => DockWidgetCategory(id) switch
    {
        "search" => "#7FB0FF", "timer" => "#FFB547", "usage" => "#B9A4FF", "media" => "#F58CC4",
        "system" => "#4FE0C9", "plan" => "#6EE79A", "windows" => "#6CD0FB", _ => "#C2CCD9",
    };

    private TextBlock DockOverline(string text) => new()
    {
        Text = text.ToUpperInvariant(), FontSize = 11.5, FontWeight = FontWeights.SemiBold, Foreground = UI.Brush(TextTertiary), Margin = new Thickness(0, 0, 0, 10),
    };

    // A widget with one look: the sample in a chosen tile that cannot be clicked.
    private RadioButton DockStaticTile(FrameworkElement face, string label) => new()
    {
        Style = (Style)FindResource("DockVersionTile"), IsChecked = true, IsHitTestVisible = false, Focusable = false,
        MinWidth = 164, Margin = new Thickness(0, 0, 12, 12), Tag = label, Content = face, GroupName = "DockStatic:" + label,
    };

    // The design's widget card: header, a Style block of versions, and the settings in a darker band below.
    private void DockWidgetCard(string id, FrameworkElement header, FrameworkElement? styles, List<FrameworkElement> settings)
    {
        var body = new StackPanel();
        header.Margin = new Thickness(20);
        body.Children.Add(header);
        if (styles is not null)
            body.Children.Add(new StackPanel { Margin = new Thickness(20, 0, 8, 8), Children = { DockOverline(Loc.T("样式", "Style")), styles } });
        if (settings.Count > 0)
        {
            var tiles = new StackPanel { Margin = new Thickness(20, 10, 20, 10) };
            CardRows(tiles, settings);
            var band = new StackPanel { Children = { DockOverline(Loc.T("设置", "Settings")).Also(t => t.Margin = new Thickness(20, 14, 20, 0)), tiles } };
            body.Children.Add(new Border
            {
                Background = UI.Brush(_palette.Dark ? "#151519" : _palette.Card), BorderBrush = UI.Brush(_palette.RowDivider), BorderThickness = new Thickness(0, 1, 0, 0),
                CornerRadius = new CornerRadius(0, 0, 15, 15), Child = band,
            });
        }
        Outer.Children.Add(new Border
        {
            Background = UI.Brush(_palette.Card), BorderBrush = UI.Brush(_palette.Border), BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(16), Margin = new Thickness(0, 0, 0, 20), Child = body,
        });
    }

    // Windows buttons, as the design's grid: one tile per button with its own small Add.
    private void DockWindowsButtonsCard(DockReplacementSettings d, List<string> ids)
    {
        int added = ids.Count(id => DockReplacementItems.OnBar(d.Zones, id));
        var head = new Grid();
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        head.ColumnDefinitions.Add(new ColumnDefinition());
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var icon = new TextBlock { Text = DockItemInfo.Glyph(ids[0]), FontFamily = DockSymbols, FontSize = 22, Foreground = UI.Brush(_palette.Dark ? "#6CD0FB" : TextSecondary), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        head.Children.Add(new Border { Width = 44, Height = 44, CornerRadius = new CornerRadius(12), Background = UI.Brush("#1F6CD0FB"), BorderBrush = UI.Brush("#476CD0FB"), BorderThickness = new Thickness(1), Margin = new Thickness(0, 0, 16, 0), Child = icon });
        var title = TextLine(Loc.T("Windows 按钮", "Windows buttons"), 18, TextPrimary, FontWeights.Bold);
        AutomationProperties.SetHeadingLevel(title, AutomationHeadingLevel.Level2);
        var labels = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { title, TextLine(Loc.T("一键打开 Windows 功能。", "One-click shortcuts to Windows features."), 13, TextSecondary).Also(t => t.Margin = new Thickness(0, 3, 0, 0)) } };
        Grid.SetColumn(labels, 1);
        head.Children.Add(labels);
        var count = new Border { CornerRadius = new CornerRadius(13), Height = 26, Padding = new Thickness(10, 0, 10, 0), Background = UI.Brush(_palette.Dark ? "#222228" : "#E8EAF1"), VerticalAlignment = VerticalAlignment.Center,
            Child = TextLine(Loc.T($"已添加 {added} 个", $"{added} added"), 12, TextSecondary, FontWeights.SemiBold).Also(t => t.VerticalAlignment = VerticalAlignment.Center) };
        Grid.SetColumn(count, 2);
        head.Children.Add(count);

        var grid = new UniformGrid { Columns = 1, Margin = new Thickness(15, 0, 15, 15) };
        grid.SizeChanged += (_, e) =>
        {
            if (e.WidthChanged) grid.Columns = Math.Clamp((int)(e.NewSize.Width / 270), 1, ids.Count);
        };
        foreach (var id in ids)
        {
            bool on = DockReplacementItems.OnBar(d.Zones, id);
            string name = DockItemInfo.Name(id);
            var row = (Grid)DockWidgetRow(d, id, null);
            // The tile is the row: icon, name and the Add or Remove button, smaller.
            var tile = new Border
            {
                Height = 56, Margin = new Thickness(5), Padding = new Thickness(10, 0, 10, 0), CornerRadius = new CornerRadius(12),
                Background = UI.Brush(on ? "#120A84FF" : _palette.Tile), BorderBrush = UI.Brush(on ? "#730A84FF" : _palette.Border), BorderThickness = new Thickness(1),
                Child = row,
            };
            row.MinHeight = 0;
            var parts = row.Children.OfType<FrameworkElement>()
                .SelectMany(c => c is StackPanel { Orientation: Orientation.Horizontal } end ? end.Children.OfType<FrameworkElement>() : [c]);
            foreach (var child in parts.ToList())
            {
                if (child is Border { Child: StackPanel }) child.Visibility = Visibility.Collapsed; // the On the bar badge: the tile's tint says it
                if (child is Border { Child: TextBlock g } box) { box.Width = box.Height = 36; box.CornerRadius = new CornerRadius(10); box.Background = UI.Brush(_palette.Dark ? "#222228" : "#E8EAF1"); box.BorderThickness = new Thickness(0); box.Margin = new Thickness(0, 0, 12, 0); g.FontSize = 18; g.Foreground = UI.Brush(TextPrimary); }
                if (child is StackPanel s && s.Children.Count > 0 && s.Children[0] is TextBlock t && t.Text == name) { t.FontSize = 14; t.FontWeight = FontWeights.Medium; t.TextWrapping = TextWrapping.NoWrap; t.TextTrimming = TextTrimming.CharacterEllipsis; }
                if (child is Button b) { b.Height = 32; b.Padding = new Thickness(12, 0, 12, 0); if (!on && b.Content is StackPanel { Children: [_, TextBlock addText] }) addText.Text = Loc.T("添加", "Add"); }
            }
            grid.Children.Add(tile);
        }
        Outer.Children.Add(new Border
        {
            Background = UI.Brush(_palette.Card), BorderBrush = UI.Brush(_palette.Border), BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(16), Margin = new Thickness(0, 0, 0, 20),
            Child = new StackPanel { Children = { head.Also(h => h.Margin = new Thickness(20)), grid } },
        });
    }

    private Border DockOnBarBadge()
    {
        var text = TextLine(Loc.T("在栏上", "On the bar"), 12, _palette.Positive, FontWeights.SemiBold);
        text.VerticalAlignment = VerticalAlignment.Center;
        var dot = new System.Windows.Shapes.Ellipse { Width = 6, Height = 6, Fill = UI.Brush(DockOnBarGreen), Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center };
        return new Border
        {
            Height = 28, CornerRadius = new CornerRadius(8), Padding = new Thickness(12, 0, 12, 0), Margin = new Thickness(0, 0, 10, 0),
            Background = UI.Brush("#1A3ECF8E"), BorderBrush = UI.Brush("#473ECF8E"), BorderThickness = new Thickness(1), VerticalAlignment = VerticalAlignment.Center, Child = new StackPanel { Orientation = Orientation.Horizontal, Children = { dot, text } },
        };
    }

    // The design's summary: "● N of M on the bar".
    private FrameworkElement DockBarSummary(DockReplacementSettings d)
    {
        var widgets = DockReplacementItems.Widgets.Prepend(DockSearchWidget).ToList();
        var onBar = widgets.Where(id => DockReplacementItems.OnBar(d.Zones, id)).ToList();

        return new Border
        {
            Height = 34, Padding = new Thickness(12, 0, 12, 0), CornerRadius = new CornerRadius(17), Background = UI.Brush(_palette.Card),
            BorderBrush = UI.Brush(_palette.Border), BorderThickness = new Thickness(1), VerticalAlignment = VerticalAlignment.Center,
            Child = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Children =
                {
                    new System.Windows.Shapes.Ellipse { Width = 7, Height = 7, Fill = UI.Brush(DockOnBarGreen), Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center },
                    TextLine(onBar.Count.ToString(), 13, TextPrimary, FontWeights.SemiBold).Also(t => { t.VerticalAlignment = VerticalAlignment.Center; t.Margin = new Thickness(0, 0, 4, 0); }),
                    TextLine(Loc.T($"/ {widgets.Count} 在栏上", $"of {widgets.Count} on the bar"), 13, TextSecondary).Also(t => t.VerticalAlignment = VerticalAlignment.Center),
                },
            },
        };
    }

    private static Border DockPreviewSurface(FrameworkElement face) => new()
    {
        Height = 46, MinWidth = 72, CornerRadius = new CornerRadius(8), Background = UI.Brush("#1C1C1E"),
        Padding = new Thickness(12, 0, 12, 0), Child = face,
    };

    // A widget's icon and name, and Remove while it is on the bar or Add with the three zones while it is not.
    private FrameworkElement DockWidgetRow(DockReplacementSettings d, string id, string? hint)
    {
        string name = DockItemInfo.Name(id);
        // The screens with a bar: the main one, then the others while the Dock shows on every display.
        var screens = new List<(string? Device, string Name)> { (null, Loc.T("主屏幕", "Main screen")) };
        if (d.Displays == DockDisplays.All)
            screens.AddRange(Native.Displays.Current().Where(display => !display.Primary).Select(display => ((string?)display.Device, display.Name)));
        var devices = screens.Skip(1).Select(screen => screen.Device!).ToList();
        bool onBar = screens.Any(screen => DockReplacementItems.OnBar(d.ShownOn(screen.Device), id));
        string actionLabel = screens.Count > 1 ? onBar ? Loc.T("管理", "Manage") : Loc.T("添加", "Add") : onBar ? Loc.T("移除", "Remove") : Loc.T("添加", "Add");
        void Change(string? screen, Func<DockZones, DockZones> change) => DockEdit(s =>
        {
            // Choosing for another screen gives the screens layouts of their own.
            if (screen is not null) s.ArrangeSeparately(devices);
            s.SetZones(screen is null, screen ?? "", change(s.ShownOn(screen)));
        }, rebuild: true);
        var choices = new List<(string, Action)>();
        foreach (var (screen, screenName) in screens)
        {
            string where = screens.Count > 1 ? screenName + " · " : "";
            if (DockReplacementItems.OnBar(d.ShownOn(screen), id))
                choices.Add((where + Loc.T("移除", "Remove"), () => Change(screen, z => DockReplacementItems.Remove(z, id))));
            else
                foreach (var zone in Enum.GetValues<DockZone>())
                    choices.Add((where + DockZoneName(zone), () => Change(screen, z => DockReplacementItems.Add(z, id, zone))));
        }
        var action = screens.Count == 1 && onBar ? ActionButton(actionLabel, choices[0].Item2) : DockMenuButton(actionLabel, choices);
        action.Style = (Style)FindResource(onBar ? "SettingsOutlineButton" : "SettingsPrimaryButton");
        action.Height = 36;
        action.Padding = new Thickness(14, 0, 14, 0);
        if (!onBar && action.Content is StackPanel { Children: [_, TextBlock addText] }) addText.Text = Loc.T("添加到栏", "Add to bar");
        // The menu's plus does not fit "Manage".
        if (onBar && action.Content is StackPanel { Children: [TextBlock plus, _] }) plus.Visibility = Visibility.Collapsed;
        AutomationProperties.SetAutomationId(action, "dock-widget-action:" + id);
        AutomationProperties.SetName(action, Loc.T($"{actionLabel}{name}", $"{actionLabel} {name}"));
        var row = new Grid { MinHeight = 44 };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition());
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var glyph = new TextBlock
        {
            Text = DockItemInfo.Glyph(id), FontFamily = DockSymbols, FontSize = 22,
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
        };
        string tint = DockWidgetTint(id);
        glyph.Foreground = UI.Brush(_palette.Dark ? tint : TextSecondary);
        row.Children.Add(new Border
        {
            Width = 44, Height = 44, CornerRadius = new CornerRadius(12), Background = UI.Brush("#1F" + tint[1..]),
            BorderBrush = UI.Brush("#47" + tint[1..]), BorderThickness = new Thickness(1),
            Margin = new Thickness(0, 0, 16, 0), VerticalAlignment = VerticalAlignment.Center, Child = glyph,
        });
        var labels = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0) };
        var title = TextLine(name, 18, TextPrimary, FontWeights.Bold);
        title.TextWrapping = TextWrapping.Wrap;
        AutomationProperties.SetHeadingLevel(title, AutomationHeadingLevel.Level2);
        labels.Children.Add(title);
        if (hint is not null) labels.Children.Add(TextLine(hint, 13, TextSecondary).Also(t => { t.TextWrapping = TextWrapping.Wrap; t.Margin = new Thickness(0, 3, 0, 0); }));
        Grid.SetColumn(labels, 1);
        row.Children.Add(labels);
        action.VerticalAlignment = VerticalAlignment.Center;
        FrameworkElement end = action;
        if (onBar)
            end = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Children = { DockOnBarBadge(), action } };
        Grid.SetColumn(end, 2);
        row.Children.Add(end);
        return row;
    }

    // A widget's own switches, as Crest's WidgetOptions: the Widgets page draws them as rows, Items beside the item's name.
    private static List<(string Name, bool Value, Action<bool> Set, bool Enabled)> WidgetToggles(DockReplacementSettings d, string id)
    {
        switch (id)
        {
            case "clock" when G.ShowsSeconds(G.VariantOf(d.WidgetVariants, "clock")):
                return [(Loc.T("秒", "Seconds"), d.ClockSeconds, v => d.ClockSeconds = v, true)];
            // Card Network shows the network alone, whatever readings are on.
            case "readings" when G.VariantOf(d.WidgetVariants, "readings") != "netcard":
                // The last reading on cannot be turned off.
                int on = new[] { d.ReadCpu, d.ReadRam, d.ReadGpu, d.ReadNet }.Count(x => x);
                return [("CPU", d.ReadCpu, v => d.ReadCpu = v, !d.ReadCpu || on > 1), ("RAM", d.ReadRam, v => d.ReadRam = v, !d.ReadRam || on > 1),
                    ("GPU", d.ReadGpu, v => d.ReadGpu = v, !d.ReadGpu || on > 1), ("NET", d.ReadNet, v => d.ReadNet = v, !d.ReadNet || on > 1)];
            case "title":
                var list = new List<(string, bool, Action<bool>, bool)>();
                // Lyrics only for the scrolling line, the version that sings.
                if (G.VariantOf(d.WidgetVariants, "title") == "text") list.Add((Loc.T("歌词", "Lyrics"), d.TitleLyrics, v => d.TitleLyrics = v, true));
                list.Add((Loc.T("无限滚动", "Endless scrolling"), d.TitleLoop, v => d.TitleLoop = v, true));
                return list;
            default:
                return [];
        }
    }

    private static string? ToggleNote(string id) => id switch
    {
        "readings" => Loc.T("系统负载显示的读数。", "The readings System load shows."),
        "title" => Loc.T("歌词：播放时显示当前歌词行，从下一首歌开始。无限滚动关闭时，标题滚动三圈后停在开头。",
            "Lyrics shows the line being sung while a song plays, from the next song. With Endless scrolling off, the title scrolls three times, then rests at its start."),
        _ => null,
    };

    // What a widget is for, under its name.
    private static string? WidgetAbout(string id) => id switch
    {
        DockSearchWidget => Loc.T("在一个框里查找应用、文件、计算和设置。", "Apps, files, sums and settings from one box."),
        "timer" => Loc.T("从栏上启动的倒计时。", "A countdown you start from the bar."),
        "discord" => Loc.T("当前的 Discord 语音通话。", "The Discord voice call you are in."),
        "rings" => Loc.T("当前 AI 应用的会话和每周额度。", "Session and weekly quota for the active AI app."),
        "title" => Loc.T("任何播放器正在播放的内容。", "What is playing now, from any player."),
        "readings" => Loc.T("实时 CPU、内存、显卡和网络读数。", "Live CPU, memory, graphics and network readings."),
        "equalizer" => Loc.T("随播放的声音跳动的条形。", "Bars that move with the sound that plays."),
        "clock" => Loc.T("时间，可带日期。", "The time, with the date if you like."),
        "github" => Loc.T("今天的 GitHub 贡献。", "Your GitHub contributions today."),
        "leetcode" => Loc.T("今天的 LeetCode 进度。", "Your LeetCode progress today."),
        "calendar" => Loc.T("日历中的下一个日程。", "What comes next in your calendar."),
        "script" => Loc.T("脚本用 brim notify 发送的内容。", "What your scripts send with brim notify."),
        "downloads" => Loc.T("正在进行的下载。", "Downloads in progress."),
        "weather" => Loc.T("所在地点的当前天气。", "The weather now at your location."),
        "disk" => Loc.T("磁盘的可用空间。", "The space left on your disk."),
        "processes" => Loc.T("占用处理器最多的应用。", "The apps that use the processor most."),
        "battery" => Loc.T("这台电脑的电量。", "This PC's battery level."),
        "mic" => Loc.T("麦克风是否静音。", "Whether the microphone is muted."),
        "stopwatch" => Loc.T("从栏上启动的秒表。", "A stopwatch you start from the bar."),
        "todo" => Loc.T("列表中的下一个待办。", "The next to-do on your list."),
        "note" => Loc.T("笔记的开头。", "The start of your note."),
        "progress" => Loc.T("一段时间已经过去了多少。", "How much of a period has passed."),
        "date" => Loc.T("今天的日期。", "Today's date."),
        "world" => Loc.T("其他城市的时间。", "The time in other cities."),
        "currency" => Loc.T("两种货币之间的汇率。", "The rate between two currencies."),
        "crypto" => Loc.T("加密货币的价格。", "Cryptocurrency prices."),
        "temps" => Loc.T("硬件的温度。", "How hot the hardware is."),
        "cpuram" => Loc.T("处理器和内存的使用率。", "Processor and memory use."),
        "bluetooth" => Loc.T("已连接设备的电量。", "Battery levels of your connected devices."),
        "keepawake" => Loc.T("阻止电脑进入睡眠。", "Keeps the PC from going to sleep."),
        "unread" => Loc.T("所选应用的未读通知数。", "Unread notices from the apps you choose."),
        "screentime" => Loc.T("今天使用电脑的时间。", "How long you have used the PC today."),
        "timeline" => Loc.T("一天中的日程。", "Your day's events along a line."),
        "wallpaper" => Loc.T("更换桌面壁纸。", "Changes the desktop wallpaper."),
        _ => null,
    };

    // What a widget shows nothing without, as Crest's widgetNeeds; null when it has it.
    private string? WidgetNeeds(DockReplacementSettings d, string id) => id switch
    {
        "github" when d.GithubUser.Trim().Length == 0 => Loc.T("需要你的 GitHub 用户名", "Needs your GitHub username"),
        "world" when (_app.Settings.DockWorldCities ?? _app.Settings.WorldClocks).Count == 0 => Loc.T("需要在“时钟”中添加城市", "Needs a city in Clock settings"),
        "unread" when d.UnreadApps.Count == 0 && G.VariantOf(d.WidgetVariants, "unread") != "whatsapp" => Loc.T("未选择应用", "No app chosen"),
        _ => null,
    };

    private const int MaxUnread = 3;
    private const string WhatsAppId = "5319275a.whatsappdesktop_cv1g1gvanyjgm!app";

    // The apps the Unread widget can count: WhatsApp first, then the apps the notification centre has shown, then picks no longer among
    // them (by their id), once each (Crest's unreadChoices).
    private List<(string Id, string Name, bool On, bool First)> UnreadChoices(DockReplacementSettings d)
    {
        var seen = new Dictionary<string, string>();
        foreach (var n in _app.Notices.Hub.Notices)
            if (n.AppId is { Length: > 0 } id && n.AppName.Trim() is { Length: > 0 } name) seen.TryAdd(id.ToLowerInvariant(), name.Trim());
        var list = new List<(string, string)> { (WhatsAppId, seen.GetValueOrDefault(WhatsAppId, "WhatsApp")) };
        list.AddRange(seen.Where(p => p.Key != WhatsAppId).OrderBy(p => p.Value, StringComparer.CurrentCultureIgnoreCase).Select(p => (p.Key, p.Value)));
        list.AddRange(d.UnreadApps.Where(id => id != WhatsAppId && !seen.ContainsKey(id)).Select(id => (id, ReadableAppId(id))));
        return [.. list.Select((app, i) => (app.Item1, app.Item2, d.UnreadApps.Contains(app.Item1), i == 0))];
    }

    // A picked app with no notice left to name it: "pkg_hash!microsoft.outlookforwindows" reads "Outlookforwindows". shortcut: no real display-name lookup, add one if names matter.
    private static string ReadableAppId(string id)
    {
        var app = id[(id.LastIndexOf('!') + 1)..];
        if (app.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) app = app[..^4];
        app = app[(app.LastIndexOf('.') + 1)..];
        int hash = app.IndexOf('_');
        if (hash > 0) app = app[..hash];
        return app.Length == 0 ? id : char.ToUpperInvariant(app[0]) + app[1..];
    }

    private static List<string> UnreadPick(List<string> picks, string id, bool on)
        => on ? picks.Where(x => x != id).Append(id).Take(MaxUnread).ToList() : picks.Where(x => x != id).ToList();

    // Each widget has its own radio group so selecting a variant keeps the other widgets' selections.
    private FrameworkElement DockVersions(DockReplacementSettings d, string id)
    {
        var choices = G.Choices(id, zones: true);
        int chosen = G.Chosen(id, d.WidgetVariants, d.ClockDate, zones: true);
        var group = new WrapPanel();
        AutomationProperties.SetName(group, Loc.T($"{DockItemInfo.Name(id)}版本", $"{DockItemInfo.Name(id)} version"));
        void Pick(int i) => DockEdit(s =>
        {
            if (G.Apply(s.WidgetVariants, s.ClockDate, id, choices[i]) is { } next) { s.WidgetVariants = next.Variants; s.ClockDate = next.Date; }
        }, rebuild: true);
        for (int i = 0; i < choices.Count; i++)
        {
            int at = i;
            string label = G.Label(choices[i], Loc.T);
            var face = VersionSample(id, choices[i].Variant, choices[i].Date != false, d) ?? new TextBlock
            {
                Text = DockItemInfo.Glyph(id), FontFamily = DockSymbols, FontSize = 18,
                Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            };
            var card = new RadioButton
            {
                Style = (Style)FindResource("DockVersionTile"), GroupName = "DockWidgetVariant:" + id, IsChecked = at == chosen,
                MinWidth = 164, Margin = new Thickness(0, 0, 12, 12), Tag = label, Content = face,
            };
            AutomationProperties.SetName(card, Loc.T($"{DockItemInfo.Name(id)}：{label}", $"{DockItemInfo.Name(id)}, {label}"));
            card.Checked += (_, _) => Pick(at);
            card.PreviewKeyDown += (_, e) =>
            {
                if (G.Step(e.Key.ToString(), at, choices.Count) is not { } next) return;
                ((RadioButton)group.Children[next]).Focus();
                ((RadioButton)group.Children[next]).IsChecked = true;
                e.Handled = true;
            };
            group.Children.Add(card);
        }
        return group;
    }

    // A version's face with a sample, as Crest's Widgets page draws it; null where the card still shows the widget's icon.
    private static FrameworkElement? VersionSample(string id, string? variant, bool date = true, DockReplacementSettings? quotaSettings = null) => id switch
    {
        "github" when variant == "overview" => DockGithubFaces.Overview(1240, 3, 18, Brushes.White, 1),
        "github" => DockGithubFaces.Today(7, 2, Brushes.White, 1, false),
        "currency" => DockCurrencyFace.Build(DeckIsland.Core.DockReplacementCurrency.RateText(1.18354m, System.Globalization.CultureInfo.CurrentCulture), "GBP", "EUR", Brushes.White, 1),
        _ => DockReplacementBar.SampleFace(id, variant, date, quotaSettings),
    } is { } face ? face.Also(f => { f.HorizontalAlignment = HorizontalAlignment.Center; f.VerticalAlignment = VerticalAlignment.Center; }) : null;

    private const int CityHits = 6;

    // The Two time zones clock's second city: a search over every city with a time zone, its matches under the field. A click or Enter
    // picks one, Up and Down move the choice, and Esc or leaving the field puts the shown city back.
    private FrameworkElement DockSecondCity(DockReplacementSettings d)
    {
        string current = DockReplacementBar.SecondCity(d), title = Loc.T("第二个时钟的城市", "Second clock's city");
        var box = new TextBox { Style = (Style)FindResource("SettingsField"), Text = current, Width = 180, Height = 30, ToolTip = Loc.T("搜索城市或时区，例如 Tokyo", "Search for a city or time zone, e.g. Tokyo") };
        AutomationProperties.SetName(box, title);
        var list = new StackPanel();
        var hits = new List<(string City, Border Face)>();
        int chosen = 0;
        void Pick(string city) => DockEdit(s => s.ClockCity = city, rebuild: true);
        void Choose(int index)
        {
            chosen = index;
            for (int i = 0; i < hits.Count; i++)
                if (i == chosen) hits[i].Face.SetResourceReference(Border.BackgroundProperty, "SettingsFillHover"); else hits[i].Face.Background = Brushes.Transparent;
            if (chosen < hits.Count) AutomationProperties.SetHelpText(box, hits[chosen].City);
        }
        void Clear() { hits.Clear(); list.Children.Clear(); }
        void Fill()
        {
            Clear();
            foreach (var (city, _) in WorldClocks.Search(box.Text).Take(CityHits))
            {
                if (WorldClocks.Zone(city) is not { } zone) continue;
                var line = new DockPanel { Height = 30 };
                var offset = TextLine(DockReplacementBar.Offset(zone), 11.5, TextTertiary); offset.VerticalAlignment = VerticalAlignment.Center;
                DockPanel.SetDock(offset, Dock.Right); line.Children.Add(offset);
                var name = TextLine(city, 13, TextPrimary); name.VerticalAlignment = VerticalAlignment.Center; line.Children.Add(name);
                var region = TextLine(DockReplacementBar.Region(zone), 11.5, TextTertiary); region.VerticalAlignment = VerticalAlignment.Center; region.Margin = new Thickness(8, 0, 8, 0);
                line.Children.Add(region);
                var face = new Border { Child = line, Padding = new Thickness(8, 0, 8, 0), CornerRadius = new CornerRadius(6), Cursor = Cursors.Hand };
                int at = hits.Count;
                face.MouseEnter += (_, _) => Choose(at);
                // At the press: EmptyClickFocus then takes the field's focus, which empties the list before a release could count.
                face.MouseLeftButtonDown += (_, _) => Pick(city);
                hits.Add((city, face)); list.Children.Add(face);
            }
            if (hits.Count > 0) Choose(0);
            else if (box.Text.Trim().Length > 0) list.Children.Add(DockCaption(Loc.T("没有找到。请试试同一时区的大城市。", "Not found. Try a larger city in the same time zone.")));
        }
        box.TextChanged += (_, _) => { if (box.IsKeyboardFocused) Fill(); };
        box.GotKeyboardFocus += (_, _) => box.SelectAll();
        box.LostKeyboardFocus += (_, _) => { box.Text = current; Clear(); };
        box.PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape && box.Text != current) { box.Text = current; box.SelectAll(); Clear(); e.Handled = true; }
            if (hits.Count == 0) return;
            if (e.Key == Key.Enter) { Pick(hits[chosen].City); e.Handled = true; }
            else if (e.Key is Key.Down or Key.Up) { Choose(Math.Clamp(chosen + (e.Key == Key.Down ? 1 : -1), 0, hits.Count - 1)); e.Handled = true; }
        };
        var row = Row(title, box, DockCaption(Loc.T("输入以搜索。你的时间在上，这个城市的时间在下。", "Type to search. Your time is on top, this city's below.")));
        return new StackPanel { Children = { row, list } };
    }

    // A text row saved on Enter or on leaving it, as `clean` makes it; null from `clean` keeps the saved text and says it is not valid.
    private FrameworkElement DockField(string title, string value, string placeholder, Func<string, string?> clean, Action<string> set, string description)
    {
        var box = new TextBox { Style = (Style)FindResource("SettingsField"), Text = value, Width = 180, Height = 30, ToolTip = placeholder };
        AutomationProperties.SetName(box, title);
        var note = DockCaption(description);
        void Save()
        {
            if (clean(box.Text.Trim()) is not { } cleaned) { note.Text = Loc.T("无效。", "Not valid.") + " " + description; return; }
            note.Text = description;
            box.Text = cleaned;
            if (cleaned != value) { value = cleaned; DockEdit(_ => set(cleaned)); }
        }
        box.LostKeyboardFocus += (_, _) => Save();
        box.KeyDown += (_, e) => { if (e.Key == System.Windows.Input.Key.Enter) { Save(); e.Handled = true; } };
        return Row(title, box, note);
    }
}