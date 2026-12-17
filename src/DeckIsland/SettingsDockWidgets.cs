using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using DeckIsland.Core;
using G = DeckIsland.Core.DockReplacementWidgetGallery;

namespace DeckIsland;

// Settings → Dock → Widgets (Step 24), after Crest's WidgetsPage.tsx: a search over the widgets; the search box first, with its glow;
// every widget with Add (to a zone) or Remove and its versions as cards, the saved one ringed, the arrows moving between them; then
// Windows' own buttons. Picking saves at once and the bar redraws, as the other Dock pages. Each card shows the widget's icon on the
// bar's surface until its own face comes with its step (25-31).
public partial class SettingsWindow
{
    private string _widgetQuery = "";

    private void DockWidgetsPageRows(DockReplacementSettings d)
    {
        var search = new TextBox { Style = (Style)FindResource("SettingsField"), Text = _widgetQuery, Margin = new Thickness(0, 0, 0, 16), Height = 32 };
        AutomationProperties.SetName(search, Loc.T("搜索小组件", "Search widgets"));
        Outer.Children.Add(search);
        var list = new StackPanel();
        Outer.Children.Add(list);
        void Fill()
        {
            list.Children.Clear();
            var previous = _target;
            // The cards go into the list, not the page, so typing keeps the search box.
            _target = list;
            try { DockWidgetCards(_app.DockReplacement.Settings); }
            finally { _target = previous; }
        }
        search.TextChanged += (_, _) => { _widgetQuery = search.Text; Fill(); };
        Fill();
        if (_widgetQuery.Length > 0) Dispatcher.BeginInvoke(() => { search.Focus(); search.CaretIndex = search.Text.Length; });
    }

    private void DockWidgetCards(DockReplacementSettings d)
    {
        var rows = new List<FrameworkElement>();
        string box = DockReplacementItems.WindowsPrefix + "searchbox";
        if (G.Matches(box, DockItemInfo.Name(box), _widgetQuery, Loc.T))
        {
            rows.Add(DockWidgetRow(d, box, Loc.T("应用、文件、计算和设置", "Apps, files, sums and settings")));
            if (VersionSample(box, null) is { } sample)
                rows.Add(new Border
                {
                    Height = 44, CornerRadius = new CornerRadius(10), Background = UI.Brush("#1C1C1E"), Padding = new Thickness(12, 0, 12, 0),
                    Margin = new Thickness(30, 0, 0, 12), HorizontalAlignment = HorizontalAlignment.Left, Child = sample,
                });
            rows.Add(DockSwitch(Loc.T("搜索框彩色像素", "Coloured pixels in the search box"), d.SearchGlow, v => d.SearchGlow = v));
        }
        foreach (var id in DockReplacementItems.Widgets.Where(id => G.Matches(id, DockItemInfo.Name(id), _widgetQuery, Loc.T)))
        {
            var block = new StackPanel();
            block.Children.Add(DockWidgetRow(d, id, WidgetNeeds(d, id)));
            if (G.HasVersions(id)) block.Children.Add(DockVersions(d, id));
            // Downloads shows itself during a download and with none, as Crest's: between downloads the bar draws its dimmed icon.
            else if (id == "downloads" && VersionSample(id, null) is { } during)
            {
                var pair = new WrapPanel { Margin = new Thickness(30, 0, 0, 12) };
                var idle = new TextBlock { Text = DockItemInfo.Glyph(id), FontFamily = DockSymbols, FontSize = 18, Foreground = Brushes.White, Opacity = DockReplacementWindowsButtons.Dim, VerticalAlignment = VerticalAlignment.Center };
                foreach (var (face, caption) in new[] { (during, Loc.T("下载时", "During a download")), ((FrameworkElement)idle, Loc.T("没有下载", "No download")) })
                {
                    var label = TextLine(caption, 11.5, TextSecondary); label.HorizontalAlignment = HorizontalAlignment.Center; label.Margin = new Thickness(0, 4, 0, 0);
                    pair.Children.Add(new StackPanel
                    {
                        Margin = new Thickness(0, 0, 12, 0),
                        Children = { new Border { Height = 44, MinWidth = 56, CornerRadius = new CornerRadius(10), Background = UI.Brush("#1C1C1E"), Padding = new Thickness(12, 0, 12, 0), Child = face }, label },
                    });
                }
                block.Children.Add(pair);
            }
            // A widget with one look shows it once, on the bar's surface, with a sample.
            else if (VersionSample(id, null) is { } sample)
                block.Children.Add(new Border
                {
                    Height = 44, CornerRadius = new CornerRadius(10), Background = UI.Brush("#1C1C1E"), Padding = new Thickness(12, 0, 12, 0),
                    Margin = new Thickness(30, 0, 0, 12), HorizontalAlignment = HorizontalAlignment.Left, Child = sample,
                });
            if (id == "wallpaper")
            {
                block.Children.Add(DockField(Loc.T("Pixabay API 密钥", "Pixabay API key"), DockWallpapers.Key, "key", v => v.Length <= 120 && v.All(c => c is not (' ' or '"' or '&')) ? v : null,
                    v => DockWallpapers.SetKey(v), Loc.T("图库需要你自己的免费密钥：在 pixabay.com/api/docs 登录后可见。普通密钥下载 1280 像素宽的图片，申请完整 API 权限可得原图。密钥加密保存在这台电脑上。",
                        "The Collection needs a free key of your own, shown at pixabay.com/api/docs once you sign in. A plain key downloads 1280 px wide pictures; ask Pixabay for full API access for the originals. The key is kept encrypted on this PC.")));
                var wall = DockWallpapers.State;
                block.Children.Add(Row(Loc.T("图库内容", "Collection shows"), ProfileCombo(Loc.T("图库内容", "Collection shows"), [.. DockWallpapers.Feeds.Select(f => Loc.T(f.Zh, f.En))],
                    Math.Max(0, Array.FindIndex(DockWallpapers.Feeds, f => f.Code == wall.Feed)), i => DockWallpapers.Save(DockWallpapers.State with { Feed = DockWallpapers.Feeds[i].Code })), null));
                block.Children.Add(Row(Loc.T("图库分类", "Category"), ProfileCombo(Loc.T("图库分类", "Category"), [.. DockWallpapers.Categories.Select(c => Loc.T(c.Zh, c.En))],
                    Math.Max(0, Array.FindIndex(DockWallpapers.Categories, c => c.Code == wall.Category)), i => DockWallpapers.Save(DockWallpapers.State with { Category = DockWallpapers.Categories[i].Code })), null));
            }
            if (id == "readings")
            {
                int on = new[] { d.ReadCpu, d.ReadRam, d.ReadGpu, d.ReadNet }.Count(x => x);
                // As Crest's: the last reading on cannot be turned off.
                foreach (var (name, value, set, first) in new (string, bool, Action<bool>, bool)[]
                {
                    ("CPU", d.ReadCpu, v => d.ReadCpu = v, true), ("RAM", d.ReadRam, v => d.ReadRam = v, false),
                    ("GPU", d.ReadGpu, v => d.ReadGpu = v, false), ("NET", d.ReadNet, v => d.ReadNet = v, false),
                })
                    block.Children.Add(DockSwitch(name, value, set, first ? Loc.T("系统负载显示的读数。", "The readings System load shows.") : null,
                        rebuild: true, enabled: !value || on > 1));
            }
            if (id == "title")
            {
                // As Crest's: Lyrics only for the scrolling line, the version that sings.
                if (G.VariantOf(d.WidgetVariants, "title") == "text")
                    block.Children.Add(DockSwitch(Loc.T("歌词", "Lyrics"), d.TitleLyrics, v => d.TitleLyrics = v,
                        Loc.T("播放时显示当前歌词行。从下一首歌开始。", "Shows the line being sung while a song plays. Starts with the next song.")));
                block.Children.Add(DockSwitch(Loc.T("无限滚动", "Endless scrolling"), d.TitleLoop, v => d.TitleLoop = v,
                    Loc.T("关闭时，标题滚动三圈后停在开头。", "Off, the title scrolls three times, then rests at its start.")));
            }
            if (id == "unread")
                foreach (var app in UnreadChoices(d))
                    block.Children.Add(DockSwitch(app.Name, app.On, on => d.UnreadApps = UnreadPick(d.UnreadApps, app.Id, on),
                        app.First ? Loc.T("最多三个。通知中心里还在的通知会被计数。", "Up to three. What is still in the notification centre counts.") : null, rebuild: true,
                        enabled: app.On || d.UnreadApps.Count < MaxUnread));
            // As Crest's: only for the version that draws seconds.
            if (id == "clock" && G.VariantOf(d.WidgetVariants, "clock") == "digital")
                block.Children.Add(DockSwitch(Loc.T("秒", "Seconds"), d.ClockSeconds, v => d.ClockSeconds = v));
            if (id == "github")
            {
                block.Children.Add(DockField(Loc.T("用户名", "Username"), d.GithubUser, "octocat", v => DeckIsland.Core.DockReplacementGithub.ValidUser(v) || v.Length == 0 ? v : null,
                    v => d.GithubUser = v, Loc.T("每小时读取一次公开的贡献页面。", "Reads the public contributions page once an hour.")));
                block.Children.Add(DockField(Loc.T("概览的仓库", "Repository for the overview"), d.GithubRepo, Loc.T("你的全部仓库", "All your repositories"),
                    v => v.Length == 0 ? "" : DeckIsland.Core.DockReplacementGithub.CleanRepo(v) is { Length: > 0 } r ? r : null,
                    v => d.GithubRepo = v, Loc.T("概览版本的星标、拉取请求和议题。留空：你的全部仓库。", "Stars, pull requests and issues for the Overview version. Empty: all your repositories.")));
            }
            rows.Add(block);
        }
        if (rows.Count > 0) DockCard(rows);

        var buttons = DockReplacementItems.WindowsButtons.Where(b => b != "searchbox").Select(b => DockReplacementItems.WindowsPrefix + b)
            .Where(id => G.Matches(id, DockItemInfo.Name(id), _widgetQuery, Loc.T)).Select(id => DockWidgetRow(d, id, null)).ToList();
        if (buttons.Count > 0)
        {
            SectionTitle(Loc.T("Windows 按钮", "Windows buttons"));
            DockCard(buttons);
        }
        if (rows.Count == 0 && buttons.Count == 0) DockCard([DockNote(Loc.T("没有结果", "No results"), Loc.T("换个词试试。", "Try another word."))]);
    }

    // A widget's icon and name, and Remove while it is on the bar or Add with the three zones while it is not.
    private FrameworkElement DockWidgetRow(DockReplacementSettings d, string id, string? hint)
    {
        Control action;
        if (DockReplacementItems.OnBar(d.Zones, id))
            action = DockGlyphButton("", Loc.T("移除", "Remove"), true, () => DockEdit(s => s.Zones = DockReplacementItems.Remove(s.Zones, id), rebuild: true));
        else
            action = DockMenuButton(Loc.T("添加", "Add"), Enum.GetValues<DockZone>().Select(z => (DockZoneName(z),
                (Action)(() => DockEdit(s => s.Zones = DockReplacementItems.Add(s.Zones, id, z), rebuild: true)))).ToList());
        var row = new Grid { MinHeight = 44 };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition());
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var glyph = new TextBlock { Text = DockItemInfo.Glyph(id), FontFamily = DockSymbols, FontSize = 16, Foreground = UI.Brush(TextSecondary), Margin = new Thickness(0, 0, 12, 0), VerticalAlignment = VerticalAlignment.Center };
        row.Children.Add(glyph);
        var labels = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 6, 12, 6) };
        labels.Children.Add(TextLine(DockItemInfo.Name(id), 13, TextPrimary));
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

    // A widget's versions as a radio group: a card each, the saved one ringed in the accent; a click or the arrows pick.
    private FrameworkElement DockVersions(DockReplacementSettings d, string id)
    {
        var choices = G.Choices(id, zones: (_app.Settings.DockWorldCities ?? _app.Settings.WorldClocks).Count > 0);
        int chosen = G.Chosen(id, d.WidgetVariants, d.ClockDate, zones: (_app.Settings.DockWorldCities ?? _app.Settings.WorldClocks).Count > 0);
        var group = new WrapPanel { Margin = new Thickness(28, 0, 0, 12) };
        AutomationProperties.SetName(group, Loc.T($"{DockItemInfo.Name(id)}版本", $"{DockItemInfo.Name(id)} version"));
        void Pick(int i) => DockEdit(s =>
        {
            if (G.Apply(s.WidgetVariants, s.ClockDate, id, choices[i]) is { } next) { s.WidgetVariants = next.Variants; s.ClockDate = next.Date; }
        }, rebuild: true);
        var accent = (Brush)FindResource("SettingsAccent");
        for (int i = 0; i < choices.Count; i++)
        {
            int at = i;
            string label = G.Label(choices[i], Loc.T);
            var surface = new Border
            {
                Height = 44, MinWidth = 72, CornerRadius = new CornerRadius(10), Background = UI.Brush("#1C1C1E"), Padding = new Thickness(14, 0, 14, 0),
                Child = VersionSample(id, choices[i].Variant, choices[i].Date != false) ?? new TextBlock { Text = DockItemInfo.Glyph(id), FontFamily = DockSymbols, FontSize = 18, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center },
            };
            if (surface.Child is not TextBlock) { surface.MinWidth = 0; surface.Padding = new Thickness(12, 0, 12, 0); }
            var caption = TextLine(label, 11.5, at == chosen ? TextPrimary : TextSecondary);
            caption.HorizontalAlignment = HorizontalAlignment.Center;
            caption.Margin = new Thickness(6, 4, 6, 4);
            var card = new Border
            {
                CornerRadius = new CornerRadius(12), Padding = new Thickness(2), Margin = new Thickness(0, 0, 10, 10), Cursor = Cursors.Hand,
                BorderThickness = new Thickness(2), BorderBrush = at == chosen ? accent : Brushes.Transparent, Background = Brushes.Transparent,
                Focusable = true, FocusVisualStyle = null, Child = new StackPanel { Children = { surface, caption } },
            };
            AutomationProperties.SetName(card, label);
            AutomationProperties.SetItemStatus(card, at == chosen ? Loc.T("已选择", "Selected") : "");
            KeyboardNavigation.SetIsTabStop(card, at == chosen);
            card.MouseLeftButtonUp += (_, _) => Pick(at);
            card.KeyDown += (_, e) =>
            {
                if (e.Key is Key.Enter or Key.Space) { Pick(at); e.Handled = true; return; }
                if (G.Step(e.Key.ToString(), at, choices.Count) is { } next) { Pick(next); e.Handled = true; }
            };
            card.GotKeyboardFocus += (_, _) => card.BorderBrush = accent;
            card.LostKeyboardFocus += (_, _) => card.BorderBrush = at == chosen ? accent : Brushes.Transparent;
            group.Children.Add(card);
        }
        return group;
    }

    // A version's face with a sample, as Crest's Widgets page draws it; null where the card still shows the widget's icon.
    private static FrameworkElement? VersionSample(string id, string? variant, bool date = true) => id switch
    {
        "github" when variant == "overview" => DockGithubFaces.Overview(1240, 3, 18, Brushes.White, 1),
        "github" => DockGithubFaces.Today(7, 2, Brushes.White, 1, false),
        "currency" => DockCurrencyFace.Build(DeckIsland.Core.DockReplacementCurrency.RateText(1.18354m, System.Globalization.CultureInfo.CurrentCulture), "GBP", "EUR", Brushes.White, 1),
        _ => DockReplacementBar.SampleFace(id, variant, date),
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