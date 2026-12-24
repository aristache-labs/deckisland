using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;
using DeckIsland.Core;

namespace DeckIsland;

// The "面板主题" page: the basic themes, the built-in extensions, and the user's own themes (the files in the themes folder),
// which can be opened or deleted here. Each card shows the collapsed capsule in its theme, as the collapsed view's style cards
// do: a fixed miniature that does not follow later changes to the panel. Choosing a card applies it at once and holds the panel
// open as a preview; what the user changed under the theme being left is kept for it (ThemeChoices). While the page is shown,
// saving a file in the themes folder reloads it, so a theme can be edited with the panel beside it.
public sealed partial class SettingsWindow
{
    internal const int ThemePage = 8, MonitorSettingsPage = 9;
    private FileSystemWatcher? _themeWatcher;
    private DispatcherTimer? _themeReload;
    // The themes folder as last read (file names, sizes and times), so a watcher event that changed nothing reloads nothing.
    private string _themeStamp = "";
    // A stamp no folder has, so the next watcher tick reloads.
    private const string UnknownStamp = "?";
    // Set when the folder needs no new read for this rebuild: the theme changed without the page, or the page just read it.
    // Saved files are covered by the watcher, and the Reload button reads it again.
    private bool _themesFresh;
    // The "当前主题" card and the colors under it, filled again alone when a theme is chosen.
    private Border? _themeDetails;
    private StackPanel? _themeColors;
    // Each card's miniature, kept while its palette stays the same; a file theme gets a new palette each time it is read.
    private readonly Dictionary<(string Card, string Language), (PanelPalette Palette, FrameworkElement Preview)> _themePreviews = [];

    private void ThemesPage()
    {
        WatchThemeFolder(true);
        // The stamp is taken just before the read, so a write during the read still differs from it.
        if (!_themesFresh) { _themeStamp = ThemeFolderStamp(); _app.ApplyPanelTheme(reload: true); }
        _themesFresh = false;
        var chosen = PanelThemes.NormalizeId(S.PanelTheme);
        var users = PanelTheme.UserThemes;
        ThemeSection(Loc.T("基础", "Basics"), Loc.T("深色、浅色、液态玻璃，或跟随 Windows。", "Dark, light, Liquid Glass, or follow Windows."));
        ThemeCards([(PanelThemes.SystemId, Loc.T("跟随系统", "System"), PanelTheme.Find(PanelThemes.SystemId)),
            .. WithGlassAuto(PanelThemes.BuiltIns.Where(t => t.Kind == PanelThemeKind.Basic).Select(Card).ToList())], chosen);
        ThemeSection(Loc.T("更多主题", "More themes"), Loc.T("带有自己配色和效果的主题。", "Themes with colors and effects of their own."));
        ThemeCards([.. PanelThemes.BuiltIns.Where(t => t.Kind == PanelThemeKind.Extension).Select(Card)], chosen);
        CustomSection(users, chosen);
        // Its card stands beside Custom; choosing a theme fills it again without rebuilding the page (_themeDetails).
        _themeDetails = new Border { Tag = ReferenceCardTag }; _themeColors = new StackPanel();
        FillThemeDetails(chosen, users);
        _content.Children.Add(_themeDetails); _content.Children.Add(_themeColors);
        // Miniatures of cards no longer on the page (a theme file renamed or removed) are let go.
        var cards = new[] { PanelThemes.SystemId, PanelThemes.GlassAuto }.Concat(PanelThemes.BuiltIns.Select(t => t.Id)).Concat(users.Where(t => t.Usable).Select(t => t.Id)).ToHashSet();
        foreach (var key in _themePreviews.Keys.Where(key => !cards.Contains(key.Card) || key.Language != Loc.Language).ToList()) _themePreviews.Remove(key);
        static (string Id, string Name, PanelThemeInfo Theme) Card(PanelThemeInfo theme) => (theme.Id, theme.DisplayName, theme);
    }

    private static List<(string Id, string Name, PanelThemeInfo Theme)> WithGlassAuto(List<(string Id, string Name, PanelThemeInfo Theme)> basics)
    {
        basics.RemoveAll(card => card.Id is PanelThemes.GlassLight or PanelThemes.GlassDark);
        basics.Add((PanelThemes.GlassAuto, Loc.T("液态玻璃", "Liquid Glass"), PanelTheme.Find(PanelThemes.GlassAuto)));
        return basics;
    }

    // A section title with a divider under it, as the other pages' groups start.
    private void ThemeSection(string title, string description) => SectionTitle(title, description: description);

    private void Note(string text, double size, string color, Thickness margin)
    {
        var note = TextLine(text, size, color);
        note.TextWrapping = TextWrapping.Wrap; note.Margin = margin; _content.Children.Add(note);
    }

    // Four cards to a row where they fit, each the collapsed capsule and a corner of the open panel in that theme. A user's own theme can be renamed by clicking its name and
    // carries a delete button on its preview (OwnThemeCard).
    private void ThemeCards(IReadOnlyList<(string Id, string Name, PanelThemeInfo Theme)> themes, string chosen)
    {
        var grid = new UniformGrid { Columns = 4, Margin = new Thickness(-6, -3, -6, 4) };
        foreach (var (id, name, theme) in themes)
        {
            bool own = theme.Path is not null;
            // The chosen theme of the user's with unsaved changes offers to save them over it in place of its card.
            if (own && id == chosen && !PanelTheme.KeptLastGood && PanelTheme.DraftOf(id) is not null) { grid.Children.Add(OverwriteCard(theme)); continue; }
            var card = KeepPreview(new RadioButton { Style = (Style)FindResource("SettingsChoice"), Content = ThemePreview(id, theme),
                Margin = new Thickness(6, 3, 6, 6), Tag = own ? "" : name, GroupName = "PanelTheme", IsChecked = id == chosen });
            AutomationProperties.SetName(card, Loc.T("面板主题 ", "Panel theme ") + name);
            AutomationProperties.SetAutomationId(card, "panel-theme-" + id);
            card.Checked += (_, _) =>
            {
                if (PanelThemes.NormalizeId(S.PanelTheme) == id) return;
                Change(s => ChooseTheme(s, id));
                _preview = true; _app.PreviewDeck.Preview(true);
                // The cards stay as they are, the radio group moving the check; only the details change. A choice that did not
                // take (the settings could not be updated) rebuilds the page to show what is saved.
                if (PanelThemes.NormalizeId(S.PanelTheme) != id || _themeDetails is not { IsLoaded: true }) { _themesFresh = true; ShowPage(ThemePage); return; }
                FillThemeDetails(id, PanelTheme.UserThemes);
            };
            grid.Children.Add(own ? OwnThemeCard(card, theme) : card);
        }
        // Into the card the section title above opened (Group, Card).
        var body = Target;
        body.Children.Add(grid);
        void ResizeCards()
        {
            if (body.ActualWidth > 0) grid.Columns = Math.Max(1, (int)(body.ActualWidth / 240));
        }
        body.SizeChanged += (_, _) => ResizeCards();
        grid.Loaded += (_, _) => ResizeCards();
    }

    // A theme and what goes with it: what the user changed under the theme being left is kept for it, and the theme chosen brings
    // back what was changed under it, or else its own app colors and suggested clock (PanelThemes.SwitchTheme). Restore defaults
    // on this page goes through here too.
    private static void ChooseTheme(DeckSettings settings, string id)
        => PanelThemes.SwitchTheme(settings, settings.PanelTheme, PanelTheme.Current, id, PanelThemes.Resolve(PanelTheme.Find(id)));

    private FrameworkElement ThemePreview(string card, PanelThemeInfo theme)
    {
        var palette = PanelThemes.Resolve(theme);
        var key = (card, Loc.Language);
        if (_themePreviews.TryGetValue(key, out var kept) && ReferenceEquals(kept.Palette, palette))
        {
            // The miniature may still belong to a card of the page this one replaces.
            if (kept.Preview.Parent is ContentControl previous) previous.Content = null;
            return kept.Preview;
        }
        // The collapsed capsule with its quota rings and clock, at its real size, and a corner of the open panel, in this theme's colors.
        var preview = CompactStylePreview.Theme(palette);
        _themePreviews[key] = (palette, preview);
        return preview;
    }

    private void FillThemeDetails(string chosen, IReadOnlyList<PanelThemeInfo> users)
    {
        PanelThemeInfo? edited = null;
        _themeDetails!.Child = Collect(() => edited = ThemeDetails(chosen, users));
        // The host carries the gap between cards, as every other card's border does.
        if (((StackPanel)_themeDetails.Child).Children[0] is FrameworkElement card) card.Margin = new Thickness(0);
        _themeColors!.Children.Clear();
        if (edited is not null) _themeColors.Children.Add(Collect(() => ThemeEditor(edited)));
    }

    // Returns the theme shown when its colors can be edited.
    private PanelThemeInfo? ThemeDetails(string chosen, IReadOnlyList<PanelThemeInfo> users)
    {
        bool kept = PanelTheme.KeptLastGood;
        bool automaticGlass = chosen == PanelThemes.GlassAuto;
        var theme = kept || automaticGlass ? PanelTheme.ShownTheme : PanelTheme.Find(chosen);
        bool missing = !kept && !automaticGlass && chosen != PanelThemes.SystemId && !PanelThemes.IsBuiltIn(chosen) && users.All(t => !t.Usable || t.Id != chosen);
        SectionTitle(Loc.T("当前主题", "Current theme"), description: Loc.T("所选主题的详细信息。", "About the chosen theme."));
        var rows = new List<FrameworkElement>();
        string title = chosen == PanelThemes.SystemId ? Loc.T("跟随系统（当前：", "System (now: ") + theme.DisplayName + Loc.T("）", ")") : theme.DisplayName;
        if (automaticGlass) title = Loc.T("液态玻璃", "Liquid Glass");
        rows.Add(Fact(Loc.T("名称", "Name"), Description(title)));
        string description = chosen == PanelThemes.SystemId ? Loc.T("跟随 Windows 的应用主题，在深色与浅色之间切换。", "Follows the Windows app theme, switching between dark and light.") : theme.DisplayDescription;
        if (automaticGlass) description = Loc.T("随背景调整玻璃材质。展开过程中会完成已经开始的换色，展开后保持文字配色稳定。",
            "Adapts the glass to the backdrop. A palette change already in progress completes as the panel opens, then text colors stay stable.");
        if (description.Length > 0) rows.Add(Fact(Loc.T("说明", "About"), Description(description)));
        if (theme.BuiltIn && PanelThemes.Resolve(theme).Effects.Glass is not null)
        {
            // Stored as GlassTransparency (0-100, default 50); read as the clarity (GlassClarityPolicy).
            var glass = SliderRow(Loc.T("玻璃清透度", "Glass clarity"), S.GlassTransparency, 0, 100, 1, "",
                value => Change(settings => settings.GlassTransparency = (int)value),
                help: Loc.T("0 阅读优先 · 50 平衡（推荐） · 100 光学优先。越清透，背景的颜色和变化越明显，文字在某些背景上可能不清楚。背景始终经过系统模糊，清透度不会让它变清晰。",
                    "0 favors reading · 50 balanced (recommended) · 100 favors the glass. Clearer glass shows more of the backdrop's colour and motion; text may be hard to read on some backdrops. The backdrop stays blurred by Windows; clarity does not sharpen it."));
            glass.IsEnabled = MainWindow.GlassAvailable;
            rows.Add(glass);
        }
        if (theme.File.Night is not null) rows.AddRange(DaylightRows(theme.File));
        rows.Add(Describe(Toggle(Loc.T("强调色跟随壁纸", "Accent from wallpaper"), S.AccentFromWallpaper, value => Change(s => s.AccentFromWallpaper = value)),
            Loc.T("岛和任务栏的强调色取自桌面图片，并调整到看得清。纯色桌面或灰色图片保留主题自己的颜色。",
                "The island and taskbar take their accent from the desktop picture, adjusted to stay readable. A plain-colour desktop or a grey picture keeps the theme's own.")));
        // A file that carries the chosen id (or is named after it) but cannot be used is there, with its error listed below.
        bool broken = missing && users.Any(t => !t.Usable && (PanelThemes.NormalizeId(t.File.Id) == chosen || t.Path is { } file && PanelThemes.NormalizeId(PanelThemes.FileName(file)) == chosen));
        if (missing)
            rows.Add(Row(Loc.T("提示", "Note"), Wrapped(broken
                ? Loc.T("主题文件有错误（见下方），暂时显示为深色；修正并保存后即可恢复。", "The theme file has an error (see below) and the dark theme is shown meanwhile. Fix and save the file to restore it.")
                : Loc.T($"找不到主题“{chosen}”，暂时显示为深色。放回主题文件并重新加载后即可恢复。",
                    $"The theme \"{chosen}\" was not found and the dark theme is shown meanwhile. Put the theme file back and reload to restore it."), true)));
        if (kept)
            rows.Add(Row(Loc.T("提示", "Note"), Wrapped(Loc.T("主题文件现在有错误（见下方），面板暂时保留它上次正确的版本；修正并保存后即恢复同步。",
                "The theme file has an error now (see below). The panel keeps its last good version until the file is fixed and saved."), true)));
        // A user's own theme file says who made it and where it comes from; the built-in themes' notices are in ThirdPartyNotices.txt.
        if (!theme.BuiltIn)
        {
            if (theme.File.Author.Length > 0) rows.Add(Row(Loc.T("作者", "Author"), TextLine(theme.File.Author, 12, TextSecondary)));
            if (theme.File.Homepage.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) rows.Add(Row(Loc.T("来源", "Source"), Link(Loc.T("主页 ↗", "Homepage ↗"), theme.File.Homepage)));
        }
        if (theme.Path is { } path)
        {
            var open = ActionButton(Path.GetFileName(path) + " ↗", () => OpenThemeFile(path)); open.Style = (Style)FindResource("SettingsLink"); open.ToolTip = path;
            rows.Add(Row(Loc.T("文件", "File"), open));
        }
        // The colors moved to stay readable, counted here and listed once opened; with unsaved changes, those of the theme as
        // it would be saved.
        rows.AddRange(ReadabilityRows(PanelTheme.PaletteOf(theme).Adjustments));
        rows.Add(Describe(Toggle(Loc.T("彩色图标", "Coloured icons"), S.ColouredIcons, value => { Change(s => s.ColouredIcons = value); Dispatcher.BeginInvoke(() => ShowPage(_page)); }),
            Loc.T("页面切换栏和设置侧栏的图标使用各自的颜色。", "The page switch's and the settings sidebar's icons each in a colour of its own.")));
        Group([.. rows]);
        // A theme shown in place of a missing or broken one is not the one chosen, so it is not offered for editing.
        return !missing && !kept ? theme : null;
    }

    // A theme with a night look: whether it follows Windows' dark and light mode, and otherwise when its day begins and ends, in
    // half hours. The theme's own choice is saved as no setting, so a later change to the theme's mode or hours still reaches
    // those who never moved them. A time between the half hours (a theme file's 06:45) is listed as it is, so moving the other
    // box does not round it. While the theme follows Windows the hours stay listed but cannot be changed.
    private IEnumerable<FrameworkElement> DaylightRows(PanelThemeFile file)
    {
        var (day, night) = PanelThemes.DaylightHours(file, S.ThemeDaylight);
        bool ownSystem = PanelThemes.DaylightModeOf(file) == DaylightMode.System;
        var steps = Enumerable.Range(0, 48).Select(i => TimeSpan.FromMinutes(30 * i)).ToList();
        (ComboBox Box, List<TimeSpan> Times) Pick(TimeSpan value, string name)
        {
            var times = steps.Contains(value) ? steps : [.. steps.Append(value).Order()];
            // The time stands in the middle of its box and of the list; the list opens on the chosen time, a few rows down.
            var box = new ComboBox { Width = 84, Style = (Style)FindResource("SettingsCombo"), ItemsSource = times.Select(PanelThemes.FormatTimeOfDay).ToList(),
                SelectedIndex = times.IndexOf(value) is var at and >= 0 ? at : 0, HorizontalContentAlignment = HorizontalAlignment.Center };
            box.DropDownOpened += (_, _) => box.Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () => ShowChosen(box));
            AutomationProperties.SetName(box, name); PopupMotion.Attach(box);
            return (box, times);
        }
        var (from, fromTimes) = Pick(day, Loc.T("白天开始", "Day begins"));
        var (to, toTimes) = Pick(night, Loc.T("夜晚开始", "Night begins"));
        // A day of no length would never end, so it is no choice: the box just changed goes back to what it showed, and the row
        // never shows unsaved hours. Going back changes the selection again, which saves nothing.
        int shownFrom = from.SelectedIndex, shownTo = to.SelectedIndex;
        bool reverting = false;
        void Save(ComboBox changed)
        {
            if (reverting) return;
            var (d, n) = (fromTimes[Math.Max(0, from.SelectedIndex)], toTimes[Math.Max(0, to.SelectedIndex)]);
            if (d == n)
            {
                reverting = true;
                changed.SelectedIndex = ReferenceEquals(changed, from) ? shownFrom : shownTo;
                reverting = false;
                return;
            }
            shownFrom = from.SelectedIndex; shownTo = to.SelectedIndex;
            // The theme's own hours are no setting only while the theme itself goes by the clock.
            Change(s => s.ThemeDaylight = !ownSystem && (d, n) == PanelThemes.DaylightHours(file) ? "" : PanelThemes.FormatDaylight(d, n));
        }
        from.SelectionChanged += (_, _) => Save(from); to.SelectionChanged += (_, _) => Save(to);
        var dash = TextLine("–", 12, TextSecondary);
        dash.Margin = new Thickness(8, 0, 8, 0); dash.VerticalAlignment = VerticalAlignment.Center;
        var pair = new StackPanel { Orientation = Orientation.Horizontal, IsEnabled = PanelThemes.DaylightModeOf(file, S.ThemeDaylight) == DaylightMode.Clock };
        pair.Children.Add(from); pair.Children.Add(dash); pair.Children.Add(to);
        // Going back to the hours takes the ones shown.
        var modes = new[] { DaylightMode.Clock, DaylightMode.System, DaylightMode.Sun };
        yield return PickRow(Loc.T("昼夜切换", "Day and night"), [Loc.T("固定时段", "Set hours"), Loc.T("跟随 Windows", "Follow Windows"), Loc.T("日出日落", "Sunrise and sunset")],
            Array.IndexOf(modes, PanelThemes.DaylightModeOf(file, S.ThemeDaylight)), index =>
        {
            pair.IsEnabled = modes[index] == DaylightMode.Clock;
            var (d, n) = (fromTimes[Math.Max(0, from.SelectedIndex)], toTimes[Math.Max(0, to.SelectedIndex)]);
            Change(s => s.ThemeDaylight = modes[index] switch
            {
                DaylightMode.System => ownSystem ? "" : PanelThemes.SystemDaylight,
                DaylightMode.Sun => PanelThemes.SunDaylight,
                _ => !ownSystem && (d, n) == PanelThemes.DaylightHours(file) ? "" : PanelThemes.FormatDaylight(d, n)
            });
        }, Loc.T("跟随 Windows：深色模式显示夜间外观，浅色模式显示白天外观。日出日落：按天气页所选城市的时间；没有城市或极昼极夜时使用主题自己的时段。",
            "Follow Windows: the night look in dark mode, the day look in light mode. Sunrise and sunset: by the city on the weather page; without one, or where the sun does not rise or set, the theme's own hours."));
        yield return Row(Loc.T("白天时段", "Daytime"), pair, help: () => Loc.T("在这段时间内使用白天外观，其余时间使用夜间外观；到点时自动渐变切换。",
            "The day look is shown between these times and the night look the rest of the day; it changes over by itself, with a slow fade."));
    }

    // Scrolls an open list so its chosen item stands about a third of the way down, with the times before it in view.
    private static void ShowChosen(ComboBox box)
    {
        if (box.ItemContainerGenerator.ContainerFromIndex(box.SelectedIndex) is not FrameworkElement item
            || FindParent<ScrollViewer>(item) is not { } scroll) return;
        double top = item.TransformToAncestor(scroll).Transform(new Point()).Y + scroll.VerticalOffset;
        scroll.ScrollToVerticalOffset(Math.Max(0, top - (scroll.ViewportHeight - item.ActualHeight) / 3));
    }

    private static T? FindParent<T>(DependencyObject child) where T : DependencyObject
    {
        for (var node = System.Windows.Media.VisualTreeHelper.GetParent(child); node is not null; node = System.Windows.Media.VisualTreeHelper.GetParent(node))
            if (node is T found) return found;
        return null;
    }

    private TextBlock Wrapped(string text, bool error)
    {
        var block = TextLine(text, 11.5, error ? (_palette.Dark ? "#F0A6AA" : "#B12E3A") : TextSecondary);
        block.TextWrapping = TextWrapping.Wrap; block.TextTrimming = TextTrimming.None; block.MaxWidth = 460; block.TextAlignment = CardPage ? TextAlignment.Left : TextAlignment.Right;
        return block;
    }

    // The custom section: a button that makes a new theme from the current one, the themes folder and the guide; the user's
    // themes as cards, each renamed by clicking its name and deleted from its preview. Files that cannot be used are listed under it with their errors.
    private void CustomSection(IReadOnlyList<PanelThemeInfo> users, string chosen)
    {
        // The folder holds the theme files, so it is opened from the section's title row, beside the guide to writing them.
        var folder = ActionButton(Loc.T("打开主题文件夹", "Open themes folder"), () =>
        {
            try { Directory.CreateDirectory(PanelTheme.Folder); Process.Start(new ProcessStartInfo("explorer.exe", "\"" + PanelTheme.Folder + "\"") { UseShellExecute = true }); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or Win32Exception) { SaveStatus(ex.Message, true); }
        });
        folder.ToolTip = Loc.T("主题文件放在这里：*.json，或子文件夹中的 theme.json。", "Theme files live here: *.json, or theme.json in a subfolder.");

        SectionTitle(Loc.T("自定义", "Custom"), description: Loc.T("你自己的主题文件。点击名称可重命名。", "Your own theme files. Click a name to rename it."));
        var guide = ActionButton(Loc.T("主题制作指南 ↗", "Theme guide ↗"), () => UI.OpenUrl(Updates.GitHubUpdates.RepositoryUrl + Loc.T("/blob/main/docs/zh-CN/themes.md", "/blob/main/docs/en-US/themes.md")));
        var actions = new WrapPanel { Tag = NoDivider, Margin = new Thickness(0, -6, 0, 8) };
        foreach (var button in new[] { NewThemeButton(), Outline(folder), Outline(guide), IconButton(ResetIcon, Loc.T("重新加载主题文件", "Reload theme files"), () => ShowPage(ThemePage)) })
        { button.Margin = new Thickness(0, 0, 8, 8); actions.Children.Add(button); }
        Group(actions);
        // In the order they were added, so a new theme comes last.
        var own = PanelThemes.InAddedOrder(users.Where(t => t.Usable)).ToList();
        if (own.Count == 0) Group(EmptyBox(Loc.T("还没有自定义主题", "No custom themes yet")));
        else ThemeCards([.. own.Select(t => (t.Id, t.DisplayName, t))], chosen);
        var broken = users.Where(t => !t.Usable).ToList();
        if (broken.Count > 0)
            Group([.. broken.Select(t => (FrameworkElement)Row(t.Path is { } file ? PanelThemes.DisplayFileName(file) : t.Id, Wrapped(Loc.T("无法使用：", "Cannot be used: ") + t.Error, true)))]);
    }

    // The new theme starts as a copy of the current one and is chosen at once. While the current theme has unsaved changes, the
    // button saves the theme as changed as a new theme instead.
    private Button NewThemeButton()
    {
        if (!PanelTheme.KeptLastGood && PanelTheme.DraftOf(PanelTheme.ShownTheme.Id) is not null)
        {
            var save = ActionButton(Loc.T("保存当前主题", "Save current theme"), SaveThemeDraftAsNew, primary: true);
            save.ToolTip = Loc.T("把当前主题连同尚未保存的修改保存为一个新的自定义主题，并切换到它。",
                "Saves the current theme with its unsaved changes as a new custom theme and switches to it.");
            AutomationProperties.SetName(save, Loc.T("保存当前主题为新主题", "Save current theme as a new theme"));
            return save;
        }
        var create = ActionButton(Loc.T("以当前主题新建", "New from current theme"), () =>
        {
            try
            {
                // The theme on screen, which is the last good version while the chosen file has an error.
                var current = PanelTheme.ShownTheme;
                // A theme with a night look starts from its day look and carries its night look along, whichever is on screen.
                var path = PanelThemes.CreateFromTemplate(PanelTheme.Folder, current.File.Night is null ? PanelTheme.Current : PanelThemes.Resolve(current), current.BuiltIn ? current.Id : null, current.File);
                PanelTheme.Reload();
                // The new theme copies the current one, so it starts with what was changed under the current one.
                ChooseOwnTheme(path);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { SaveStatus(Loc.T("无法创建主题文件：", "Could not create the theme file: ") + ex.Message, true); }
            _themesFresh = true; ShowPage(ThemePage);
        }, primary: true);
        create.ToolTip = Loc.T("把当前主题的全部颜色写入一个新的自定义主题，并切换到它。", "Writes every color of the current theme into a new custom theme and switches to it.");
        AutomationProperties.SetName(create, Loc.T("以当前主题新建主题", "New theme from current theme"));
        return create;
    }

    // A user theme's card with what only a user's theme has. Its name (the card's own is left empty) renames the theme when
    // clicked: a text box takes its place, Enter or leaving it renames the file's theme (its name only, PanelThemes.RenameFile),
    // Esc keeps the name. Each card renames its own file, so choosing another card meanwhile still renames this one. On the
    // preview's top right corner, shown while the pointer is on the card or the button has focus, a delete button asks first.
    private FrameworkElement OwnThemeCard(RadioButton card, PanelThemeInfo theme)
    {
        var path = theme.Path!;
        var cell = new Grid(); cell.Children.Add(card);
        // The name row is the card's: under the preview at its left, clear of the radio mark at its right.
        var row = new Grid { Height = 26, Margin = new Thickness(6 + 8, 0, 6 + 8 + 28, 6 + 6), VerticalAlignment = VerticalAlignment.Bottom };
        var name = new Button { Content = theme.DisplayName, Style = (Style)FindResource("SettingsCardName"), HorizontalAlignment = HorizontalAlignment.Left,
            ToolTip = Loc.T("单击重命名", "Click to rename") };
        // The name looks as the card's own name would: brighter and bolder once chosen or under the pointer.
        name.SetBinding(ForegroundProperty, new System.Windows.Data.Binding(nameof(Foreground)) { Source = card });
        name.SetBinding(FontWeightProperty, new System.Windows.Data.Binding(nameof(FontWeight)) { Source = card });
        name.SetBinding(FontSizeProperty, new System.Windows.Data.Binding(nameof(FontSize)) { Source = card });
        AutomationProperties.SetName(name, Loc.T("重命名主题 ", "Rename theme ") + theme.DisplayName);
        var box = new TextBox { Style = (Style)FindResource("SettingsField"), Height = 26, FontSize = 12, Padding = new Thickness(6, 0, 6, 0),
            Visibility = Visibility.Collapsed, MaxLength = 60 };
        AutomationProperties.SetName(box, Loc.T("主题名称", "Theme name"));
        bool editing = false;
        void Finish(bool keep)
        {
            if (!editing) return;
            editing = false;
            string text = box.Text.Trim();
            box.Visibility = Visibility.Collapsed; name.Visibility = Visibility.Visible;
            if (!keep || text.Length == 0 || text == theme.DisplayName) return;
            try { PanelThemes.RenameFile(path, text); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { SaveStatus(Loc.T("无法重命名主题：", "Could not rename the theme: ") + ex.Message, true); return; }
            name.Content = text;
            // The page is read again once the click that ended the edit (on another card, say) has been handled, not under it.
            Dispatcher.BeginInvoke(DispatcherPriority.Background, () => { if (IsLoaded && _page == ThemePage) { _themesFresh = false; ShowPage(ThemePage); } });
        }
        name.Click += (_, _) =>
        {
            editing = true; box.Text = theme.DisplayName;
            name.Visibility = Visibility.Collapsed; box.Visibility = Visibility.Visible;
            box.Focus(); box.SelectAll();
        };
        box.KeyDown += (_, e) =>
        {
            if (e.Key == System.Windows.Input.Key.Enter) { Finish(true); card.Focus(); e.Handled = true; }
            else if (e.Key == System.Windows.Input.Key.Escape) { Finish(false); card.Focus(); e.Handled = true; }
        };
        box.LostKeyboardFocus += (_, _) => Finish(true);
        row.Children.Add(name); row.Children.Add(box);
        cell.Children.Add(row);

        var delete = new Button { Style = (Style)FindResource("SettingsCardDelete"), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(0, 3 + 8, 6 + 8, 0), Opacity = 0, ToolTip = Loc.T("删除主题", "Delete theme") };
        AutomationProperties.SetName(delete, Loc.T("删除主题 ", "Delete theme ") + theme.DisplayName);
        void Show() => delete.Opacity = cell.IsMouseOver || delete.IsKeyboardFocused ? 1 : 0;
        cell.MouseEnter += (_, _) => Show(); cell.MouseLeave += (_, _) => Show();
        delete.GotKeyboardFocus += (_, _) => Show(); delete.LostKeyboardFocus += (_, _) => Show();
        delete.Click += (_, _) =>
        {
            if (Confirm(Loc.T("删除主题", "Delete theme"),
                Loc.T($"确定删除“{theme.DisplayName}”吗？主题文件会移到回收站，为它记住的配色也会一并清除。",
                    $"Delete \"{theme.DisplayName}\"? The theme file goes to the Recycle Bin, and the colors remembered for it are cleared."),
                Loc.T("删除", "Delete")))
                DeleteOwnTheme(theme);
        };
        cell.Children.Add(delete);
        return cell;
    }

    // A theme in its own folder (theme.json) takes the folder with it; a single file goes alone. The theme in use gives way to
    // the dark theme first, and the theme's saved choices go with it.
    private void DeleteOwnTheme(PanelThemeInfo theme)
    {
        var path = theme.Path!;
        var target = string.Equals(Path.GetFileName(path), "theme.json", StringComparison.OrdinalIgnoreCase) ? Path.GetDirectoryName(path)! : path;
        if (!Native.RecycleBin.Send(target)) { SaveStatus(Loc.T("无法删除主题文件：", "Could not delete the theme file: ") + target, true); return; }
        string id = theme.Id;
        PanelTheme.Discard(id);
        Change(s =>
        {
            if (PanelThemes.NormalizeId(s.PanelTheme) == id) ChooseTheme(s, PanelThemes.Dark);
            PanelThemes.ForgetTheme(s, id);
        });
        _themesFresh = false; ShowPage(ThemePage);
    }

    private void OpenThemeFile(string path)
    {
        if (!File.Exists(path)) { SaveStatus(Loc.T("主题文件不存在：", "The theme file does not exist: ") + path, true); return; }
        try { Process.Start(new ProcessStartInfo(path) { UseShellExecute = true }); }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException)
        {
            // No program is set for .json files.
            try { Process.Start(new ProcessStartInfo("notepad.exe", "\"" + path + "\"") { UseShellExecute = true }); }
            catch (Win32Exception error) { SaveStatus(error.Message, true); }
        }
    }

    // The panel theme changed without this page, or Windows switched between light and dark (the "System" card shows it).
    // The collapsed view (style cards, clock tiles) and the quotas page (default color swatches) show theme colors too.
    internal void PanelThemeChanged(bool onlyThemePage = false)
    {
        if (!IsLoaded || (onlyThemePage ? _page != ThemePage : _page is not (1 or 3 or ThemePage or MonitorSettingsPage))) return;
        _themesFresh = _page == ThemePage; ShowPage(_page);
    }

    // Names, sizes and times of the files LoadFolder reads: a file's content cannot change without one of them changing.
    private static string ThemeFolderStamp()
    {
        try
        {
            var folder = new DirectoryInfo(PanelTheme.Folder);
            if (!folder.Exists) return "";
            return string.Join("|", folder.EnumerateFiles("*.json").Concat(folder.EnumerateDirectories().Select(dir => new FileInfo(Path.Combine(dir.FullName, "theme.json"))).Where(file => file.Exists))
                .OrderBy(file => file.FullName, StringComparer.OrdinalIgnoreCase).Select(file => $"{file.FullName}:{file.Length}:{file.LastWriteTimeUtc.Ticks}"));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return Guid.NewGuid().ToString(); }
    }

    // Saving a theme file while the page is shown reloads the themes; editors write a file in several steps, so changes are
    // gathered for a moment first.
    private void WatchThemeFolder(bool on)
    {
        if (!on) { _themeWatcher?.Dispose(); _themeWatcher = null; _themeReload?.Stop(); return; }
        if (_themeWatcher is not null) return;
        try
        {
            Directory.CreateDirectory(PanelTheme.Folder);
            if (_themeReload is null)
            {
                _themeReload = new DispatcherTimer(DispatcherPriority.Background, Dispatcher) { Interval = TimeSpan.FromMilliseconds(400) };
                _themeReload.Tick += (_, _) =>
                {
                    _themeReload.Stop();
                    if (IsLoaded && _page == ThemePage && ThemeFolderStamp() != _themeStamp) ShowPage(ThemePage);
                };
            }
            void Restart() { _themeReload.Stop(); _themeReload.Start(); }
            var watcher = new FileSystemWatcher(PanelTheme.Folder) { IncludeSubdirectories = true, NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite | NotifyFilters.Size };
            void Changed(object? _, FileSystemEventArgs e)
            {
                if (!e.FullPath.EndsWith(".json", StringComparison.OrdinalIgnoreCase) && e.ChangeType != WatcherChangeTypes.Deleted && e.ChangeType != WatcherChangeTypes.Renamed) return;
                Dispatcher.BeginInvoke(Restart);
            }
            watcher.Changed += Changed; watcher.Created += Changed; watcher.Deleted += Changed; watcher.Renamed += Changed;
            // A burst of changes can overflow the watcher's buffer, and a removed folder stops it; the rebuild that follows makes a
            // new one and reads whatever was missed.
            watcher.Error += (_, _) => Dispatcher.BeginInvoke(() =>
            {
                if (!ReferenceEquals(_themeWatcher, watcher)) return;
                _themeWatcher = null; watcher.Dispose(); _themeStamp = UnknownStamp;
                Restart();
            });
            watcher.EnableRaisingEvents = true;
            _themeWatcher = watcher;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) { _themeWatcher = null; }
    }
}
