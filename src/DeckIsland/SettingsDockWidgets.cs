using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using DeckIsland.Core;
using G = DeckIsland.Core.DockReplacementWidgetGallery;

namespace DeckIsland;

public partial class SettingsWindow
{
    private const string DockSearchWidget = DockReplacementItems.WindowsPrefix + "searchbox";
    private string _widgetQuery = "";
    private string _widgetCategory = "all";

    private void DockWidgetsPageRows(DockReplacementSettings d)
    {
        string searchName = Loc.T("搜索小组件", "Search widgets");
        var search = new TextBox
        {
            Style = (Style)FindResource("SettingsField"), Text = _widgetQuery,
            Height = 38, Padding = new Thickness(38, 0, 12, 0), VerticalContentAlignment = VerticalAlignment.Center,
        };
        AutomationProperties.SetName(search, searchName);
        var icon = new TextBlock
        {
            Text = DockItemInfo.Glyph(DockSearchWidget), FontFamily = DockSymbols, FontSize = 15,
            Foreground = UI.Brush(TextSecondary), VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(13, 0, 0, 0), IsHitTestVisible = false,
        };
        var placeholder = TextLine(searchName, 13, TextSecondary);
        placeholder.VerticalAlignment = VerticalAlignment.Center;
        placeholder.Margin = new Thickness(38, 0, 12, 0);
        placeholder.IsHitTestVisible = false;
        Outer.Children.Add(new Grid { Margin = new Thickness(0, 0, 0, 12), Children = { search, icon, placeholder } });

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
        foreach (var (id, label) in categories)
        {
            var tab = new RadioButton
            {
                Style = (Style)FindResource("SettingsQuickSize"), GroupName = "DockWidgetCategories", Content = label,
                IsChecked = id == _widgetCategory, Margin = new Thickness(0, 0, 6, 6), Padding = new Thickness(12, 5, 12, 5),
            };
            tab.Checked += (_, _) => { _widgetCategory = id; Fill(); };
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
            var hint = id switch
            {
                DockSearchWidget => Loc.T("应用、文件、计算和设置", "Apps, files, sums and settings"),
                "rings" => Loc.T("跟随当前 AI 应用的会话和每周额度", "Session and weekly quota for the active AI app"),
                _ => WidgetNeeds(d, id),
            };
            var overview = new StackPanel { Children = { DockWidgetRow(d, id, hint) } };
            var rows = new List<FrameworkElement> { overview };
            if (G.HasVersions(id)) overview.Children.Add(DockVersions(d, id));
            else if (id == "downloads" && VersionSample(id, null) is { } during)
            {
                var pair = new WrapPanel { Margin = new Thickness(0, 0, 0, 12) };
                var idle = new TextBlock
                {
                    Text = DockItemInfo.Glyph(id), FontFamily = DockSymbols, FontSize = 18, Foreground = Brushes.White,
                    Opacity = DockReplacementWindowsButtons.Dim, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center,
                };
                foreach (var (face, caption) in new[] { (during, Loc.T("下载时", "During a download")), ((FrameworkElement)idle, Loc.T("没有下载", "No download")) })
                {
                    var label = TextLine(caption, 12, TextSecondary);
                    label.HorizontalAlignment = HorizontalAlignment.Center;
                    label.Margin = new Thickness(0, 6, 0, 0);
                    pair.Children.Add(new StackPanel
                    {
                        Margin = new Thickness(0, 0, 10, 0), Children = { DockPreviewSurface(face), label },
                    });
                }
                overview.Children.Add(pair);
            }
            else if (VersionSample(id, null, quotaRemaining: d.UsageWidgetRemaining) is { } sample)
            {
                var preview = DockPreviewSurface(sample);
                preview.HorizontalAlignment = HorizontalAlignment.Left;
                preview.Margin = new Thickness(0, 0, 0, 12);
                overview.Children.Add(preview);
                if (id == "rings")
                {
                    rows.Add(MusicChoice(Loc.T("显示已用或剩余", "Used or left"), d.UsageWidgetRemaining,
                        [(false, Loc.T("已用额度", "Used")), (true, Loc.T("剩余额度", "Left"))], remaining =>
                        {
                            DockEdit(s => s.UsageWidgetRemaining = remaining);
                            preview.Child = VersionSample(id, null, quotaRemaining: remaining);
                        }, help: Loc.T("在 Dock 小组件中显示已用额度或剩余额度。颜色表示已用额度。", "Show used or remaining quota on the Dock widget. Colors indicate how much has been used."), width: 160));
                }
            }
            if (id == DockSearchWidget)
                rows.Add(DockSwitch(Loc.T("搜索框彩色像素", "Coloured pixels in the search box"), d.SearchGlow, v => d.SearchGlow = v));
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
            if (id == "unread")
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
            DockCard(rows);
        }

        var buttons = DockReplacementItems.WindowsButtons.Select(b => DockReplacementItems.WindowsPrefix + b)
            .Where(id => id != DockSearchWidget && Matches(id)).Select(id => DockWidgetRow(d, id, null)).ToList();
        if (buttons.Count > 0)
        {
            SectionTitle(Loc.T("Windows 按钮", "Windows buttons"));
            DockCard(buttons);
        }
        if (ids.Count == 0 && buttons.Count == 0)
            DockCard([DockNote(Loc.T("没有匹配的小组件", "No matching widgets"), Loc.T("换个词或选择其他类别。", "Try another search or category."))]);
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
        bool onBar = DockReplacementItems.OnBar(d.Zones, id);
        string actionLabel = onBar ? Loc.T("移除", "Remove") : Loc.T("添加", "Add");
        var action = onBar
            ? ActionButton(actionLabel, () => DockEdit(s => s.Zones = DockReplacementItems.Remove(s.Zones, id), rebuild: true))
            : DockMenuButton(actionLabel, Enum.GetValues<DockZone>().Select(z => (DockZoneName(z),
                (Action)(() => DockEdit(s => s.Zones = DockReplacementItems.Add(s.Zones, id, z), rebuild: true)))).ToList());
        action.Style = (Style)FindResource("SettingsOutlineButton");
        AutomationProperties.SetAutomationId(action, "dock-widget-action:" + id);
        AutomationProperties.SetName(action, Loc.T($"{actionLabel}{name}", $"{actionLabel} {name}"));
        var row = new Grid { MinHeight = 62 };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition());
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var glyph = new TextBlock
        {
            Text = DockItemInfo.Glyph(id), FontFamily = DockSymbols, FontSize = 22,
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
        };
        glyph.SetResourceReference(TextBlock.ForegroundProperty, "SettingsAccentText");
        row.Children.Add(new Border
        {
            Width = 40, Height = 40, CornerRadius = new CornerRadius(10), Background = UI.Brush(Inset),
            Margin = new Thickness(0, 0, 12, 0), VerticalAlignment = VerticalAlignment.Center, Child = glyph,
        });
        var labels = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 8, 12, 8) };
        var title = TextLine(name, 16, TextPrimary, FontWeights.SemiBold);
        title.TextWrapping = TextWrapping.Wrap;
        AutomationProperties.SetHeadingLevel(title, AutomationHeadingLevel.Level2);
        labels.Children.Add(title);
        if (hint is not null) labels.Children.Add(DockCaption(hint));
        Grid.SetColumn(labels, 1);
        row.Children.Add(labels);
        action.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(action, 2);
        row.Children.Add(action);
        return row;
    }

    // A widget's own switches, as Crest's WidgetOptions: the Widgets page draws them as rows, Items beside the item's name.
    private static List<(string Name, bool Value, Action<bool> Set, bool Enabled)> WidgetToggles(DockReplacementSettings d, string id)
    {
        switch (id)
        {
            case "clock" when G.VariantOf(d.WidgetVariants, "clock") == "digital":
                return [(Loc.T("秒", "Seconds"), d.ClockSeconds, v => d.ClockSeconds = v, true)];
            case "readings":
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

    // What a widget shows nothing without, as Crest's widgetNeeds; null when it has it.
    private string? WidgetNeeds(DockReplacementSettings d, string id) => id switch
    {
        "github" when d.GithubUser.Trim().Length == 0 => Loc.T("需要你的 GitHub 用户名", "Needs your GitHub username"),
        "world" when (_app.Settings.DockWorldCities ?? _app.Settings.WorldClocks).Count == 0 => Loc.T("需要在“时钟”中添加城市", "Needs a city in Clock settings"),
        "unread" when d.UnreadApps.Count == 0 => Loc.T("未选择应用", "No app chosen"),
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
        var choices = G.Choices(id, zones: (_app.Settings.DockWorldCities ?? _app.Settings.WorldClocks).Count > 0);
        int chosen = G.Chosen(id, d.WidgetVariants, d.ClockDate, zones: (_app.Settings.DockWorldCities ?? _app.Settings.WorldClocks).Count > 0);
        var group = new WrapPanel { Margin = new Thickness(0, 0, 0, 4) };
        AutomationProperties.SetName(group, Loc.T($"{DockItemInfo.Name(id)}版本", $"{DockItemInfo.Name(id)} version"));
        void Pick(int i) => DockEdit(s =>
        {
            if (G.Apply(s.WidgetVariants, s.ClockDate, id, choices[i]) is { } next) { s.WidgetVariants = next.Variants; s.ClockDate = next.Date; }
        }, rebuild: true);
        for (int i = 0; i < choices.Count; i++)
        {
            int at = i;
            string label = G.Label(choices[i], Loc.T);
            var face = VersionSample(id, choices[i].Variant, choices[i].Date != false) ?? new TextBlock
            {
                Text = DockItemInfo.Glyph(id), FontFamily = DockSymbols, FontSize = 18,
                Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            };
            var caption = TextLine(label, 12, TextPrimary, at == chosen ? FontWeights.SemiBold : FontWeights.Normal);
            caption.HorizontalAlignment = HorizontalAlignment.Center;
            caption.Margin = new Thickness(0, 6, 0, 0);
            var card = new RadioButton
            {
                Style = (Style)FindResource("SettingsTile"), GroupName = "DockWidgetVariant:" + id, IsChecked = at == chosen,
                Margin = new Thickness(0, 0, 8, 8),
                Content = new StackPanel { Children = { DockPreviewSurface(face), caption } },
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
    private static FrameworkElement? VersionSample(string id, string? variant, bool date = true, bool quotaRemaining = false) => id switch
    {
        "github" when variant == "overview" => DockGithubFaces.Overview(1240, 3, 18, Brushes.White, 1),
        "github" => DockGithubFaces.Today(7, 2, Brushes.White, 1, false),
        "currency" => DockCurrencyFace.Build(DeckIsland.Core.DockReplacementCurrency.RateText(1.18354m, System.Globalization.CultureInfo.CurrentCulture), "GBP", "EUR", Brushes.White, 1),
        _ => DockReplacementBar.SampleFace(id, variant, date, quotaRemaining),
    } is { } face ? face.Also(f => { f.HorizontalAlignment = HorizontalAlignment.Center; f.VerticalAlignment = VerticalAlignment.Center; }) : null;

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