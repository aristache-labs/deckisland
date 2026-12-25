using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Effects;
using DeckIsland.Core;
using DeckIsland.Native;

namespace DeckIsland;

// The new Dock's search (Step 16), after Crest's SearchPanel: the field at the bar's side of a panel over the search box, the rows
// above it (below on a top bar) grouped as Crest groups them, Enter runs the selected row and Ctrl+Enter its other action (a file's
// folder), the arrows move, Esc or a click elsewhere closes. With nothing typed it lists the recent searches and a few to try.
internal sealed class DockReplacementSearchPanel : Window
{
    private const double PanelWidth = 560, RowHeight = 40;
    private static readonly string RecentPath = Path.Combine(Core.Showcase.DataFolder, "dock-search-recent.json");
    private readonly App _app;
    private readonly bool _top, _aiReady;
    private readonly TextBox _box = new() { FontSize = 15, BorderThickness = new Thickness(0), Background = Brushes.Transparent, Foreground = UI.Brush("#F2F2F4"), CaretBrush = UI.Brush("#F2F2F4"), Padding = new Thickness(4, 8, 4, 8) };
    private readonly StackPanel _rows = new();
    private readonly TextBlock _status = new() { FontSize = 11.5, Foreground = UI.Brush("#99F2F2F4"), Margin = new Thickness(6, 2, 6, 0), TextTrimming = TextTrimming.CharacterEllipsis };
    private List<DockSearchHit> _hits = [];
    private List<(string Name, string Path, bool Folder)> _files = [];
    private List<(string Name, string Path)> _apps = [];
    private List<DockSearchRecent> _recent;
    private CancellationTokenSource? _fileSearch;
    // "Ask AI" under way, and the command it named that waits for a yes.
    private static readonly DockAiCommands Ai = new();
    private CancellationTokenSource? _asking;
    private DockAiCommand? _asked;
    private readonly Image _preview = new() { Width = 176, MaxHeight = 240, Stretch = Stretch.Uniform };
    private Border _previewFrame = null!;
    private CancellationTokenSource? _previewLoad;
    private string? _previewed;
    private (Rect Bounds, Rect Work, double Scale)? _screen;
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int width, int height, uint flags);
    private int _selected = -1;
    private bool _picked;

    public DockReplacementSearchPanel(App app, Rect anchor, bool top, bool glow)
    {
        _app = app; _top = top; _aiReady = app.DockReplacement.Settings.SearchAi && DockAiRun.Setup(app) is not null;
        WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent; ShowInTaskbar = false; Topmost = true;
        ResizeMode = ResizeMode.NoResize; Width = PanelWidth; SizeToContent = SizeToContent.Height; FontFamily = UI.PanelFont;
        Title = Loc.T("搜索或打开", "Search or open");
        _recent = ReadRecent();
        AutomationProperties.SetName(_box, Loc.T("应用、文件、小组件、算式，或告诉 DeckIsland 做什么", "Apps, files, widgets, sums, or tell DeckIsland what to do"));
        AutomationProperties.SetName(_rows, Loc.T("搜索结果", "Search results"));
        var field = new DockPanel { Margin = new Thickness(4, 0, 4, 0) };
        var lens = new TextBlock { Text = "", FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontSize = 15, Foreground = UI.Brush("#99F2F2F4"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(2, 0, 6, 0) };
        DockPanel.SetDock(lens, System.Windows.Controls.Dock.Left);
        field.Children.Add(lens); field.Children.Add(_box);
        var fieldFrame = new Border { CornerRadius = new CornerRadius(10), Background = UI.Brush("#14FFFFFF"), Child = field };
        var list = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, MaxHeight = 440, Content = _rows, Margin = new Thickness(0, 4, 0, 4) };
        // The picture of the photo or video selected, beside the rows.
        _previewFrame = new Border { Child = _preview, CornerRadius = new CornerRadius(8), Padding = new Thickness(6), Margin = new Thickness(6, 4, 0, 4), Background = UI.Brush("#14FFFFFF"), VerticalAlignment = VerticalAlignment.Top, Visibility = Visibility.Collapsed };
        var results = new DockPanel();
        DockPanel.SetDock(_previewFrame, System.Windows.Controls.Dock.Right);
        results.Children.Add(_previewFrame); results.Children.Add(list);
        AutomationProperties.SetLiveSetting(_status, AutomationLiveSetting.Polite);
        var stack = new StackPanel();
        // The field at the bar's side, as Crest's: under the rows on a bottom bar, over them on a top one.
        if (top) { stack.Children.Add(fieldFrame); stack.Children.Add(results); stack.Children.Add(_status); }
        else { stack.Children.Add(results); stack.Children.Add(_status); stack.Children.Add(fieldFrame); }
        var card = new Border
        {
            CornerRadius = new CornerRadius(14), Padding = new Thickness(8), Background = UI.Brush("#F21C1C1E"), BorderThickness = new Thickness(1),
            BorderBrush = glow ? new LinearGradientBrush(Color.FromArgb(0x99, 0x8E, 0x7C, 0xFF), Color.FromArgb(0x99, 0x2E, 0xC5, 0xFF), 0) : UI.Brush("#33FFFFFF"),
            Effect = glow ? new DropShadowEffect { Color = Color.FromRgb(0x7C, 0x8C, 0xFF), BlurRadius = 24, ShadowDepth = 0, Opacity = 0.45 } : null,
            Child = stack, Margin = new Thickness(12),
        };
        Content = card;
        _box.TextChanged += (_, _) => { StopAsking(); _picked = false; Fill(); FindFiles(); NeedRates(_box.Text); };
        PreviewKeyDown += Keys;
        Deactivated += (_, _) => { if (IsVisible) Close(); };
        Closed += (_, _) => { _fileSearch?.Cancel(); _previewLoad?.Cancel(); StopAsking(); };
        Loaded += (_, _) => { Place(anchor); _box.Focus(); Activate(); };
        SizeChanged += (_, _) => Place(anchor);
        // Arriving on a screen scaled differently changes its size in pixels: placed again once WPF has resized it.
        DpiChanged += (_, _) => Dispatcher.BeginInvoke(() => Place(anchor));
        Fill();
        _ = LoadApps();
    }

    // Rates are kept a day; asked for once here when a line needs them and they are older, or there are none.
    private bool _ratesAsked;
    private async void NeedRates(string text)
    {
        string home = _app.Settings.ConverterBaseCurrency;
        if (_ratesAsked || !_app.Rates.IsStale(home) || !DockSearchQuestions.AsksRates(text)) return;
        _ratesAsked = true;
        if (await _app.Rates.RefreshAsync(home) && IsVisible) Fill();
    }

    private void Place(Rect anchor)
    {
        // The screen of what it opens over, wherever the pointer is by now.
        var (_, work, scale) = _screen ??= WindowsHost.ScreenAt(new Point(anchor.Left + anchor.Width / 2, anchor.Top + anchor.Height / 2));
        // Placed in screen pixels: WPF's Left and Top are read at the scale of the screen the window is on now, not the one it goes to.
        double width = ActualWidth * scale, height = ActualHeight * scale;
        double left = Math.Clamp(anchor.Left + anchor.Width / 2 - width / 2, work.Left, Math.Max(work.Left, work.Right - width));
        double top = _top ? anchor.Bottom - 4 * scale : anchor.Top - height + 4 * scale;
        // No resize, no new place in the z-order, no activation.
        SetWindowPos(new WindowInteropHelper(this).Handle, IntPtr.Zero, (int)Math.Round(left), (int)Math.Round(top), 0, 0, 0x1 | 0x4 | 0x10);
    }

    private async Task LoadApps()
    {
        _apps = await DockShared.StartApps();
        if (IsLoaded && _box.Text.Trim().Length > 0) Fill();
    }

    // Files a moment after the typing pauses; only the answer for the last text shows.
    private async void FindFiles()
    {
        _fileSearch?.Cancel();
        var cancel = (_fileSearch = new CancellationTokenSource()).Token;
        string text = _box.Text.Trim();
        if (text.Length < 2) { _files = []; return; }
        try
        {
            await Task.Delay(120, cancel);
            var found = await DockFileSearch.Find(text, cancel);
            if (cancel.IsCancellationRequested) return;
            _files = found;
            Fill();
        }
        catch (OperationCanceledException) { }
    }

    private static string T(string zh, string en) => Loc.T(zh, en);

    private void Fill()
    {
        // A question to the AI, or its answer, is on show: files or apps that arrive late do not replace it.
        if (_asking is not null) return;
        string text = _box.Text.Trim();
        string? key = _picked && _selected >= 0 && _selected < _hits.Count ? _hits[_selected].Key : null;
        var hits = new List<DockSearchHit>();
        if (text.Length > 0)
        {
            if (DockReplacementSearch.Answer(text, DockSmart.Sum) is { } answer) hits.Add(answer);
            if (DockSearchQuestions.Convert(text, _app.Rates.Convert, _app.Rates.DateFor, T) is { } converted) hits.Add(converted);
            if (DockSearchQuestions.Time(text, DateTimeOffset.Now, T) is { } time) hits.Add(time);
            var open = DockAppWindows.Collect(_app.DockReplacement.Settings.AllVirtualDesktops);
            var running = open.Select(w => w.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
            hits.AddRange(DockReplacementSearch.AppHits(_apps, text, path => running.Contains(DockAppWindows.PinKey(new DockPin(path, ""))), T));
            hits.AddRange(DockReplacementSearch.WindowHits(open.Select(w => (w.Handle, w.Title, AppName(w), w.Exe)), text));
            hits.AddRange(DockReplacementSearch.SettingHits(text, T));
            var zones = _app.DockReplacement.Settings.Zones;
            var onBar = zones.Left.Concat(zones.Center).Concat(zones.Right).ToHashSet();
            hits.AddRange(DockReplacementSearch.WidgetHits(text, DockReplacementItems.Widgets.Concat(DockReplacementItems.Tools.Select(tool => DockReplacementItems.ToolPrefix + tool).Where(id => DockReplacementTools.Shown(id, _app.Settings))).Select(id => (id, WidgetName(id, true), WidgetName(id, false))), onBar, T));
            hits.AddRange(DockReplacementSearch.FileHits(_files, text));
            // A switch said with on or off has its own row above.
            if (!hits.Any(h => h.Action is { Do: DockSearchDo.Set, Setting: DockSettingId.AutoHide }) && CommandHit(text) is { } command) hits.Add(command);
            hits.Add(DockReplacementSearch.SettingsSearch(text, T));
            if (_aiReady && DockReplacementSearch.AskAi(text, T) is { } ai) hits.Add(ai);
            if (DockReplacementSearch.WebOrPath(text, T) is { } web) hits.Add(web);
        }
        _hits = DockReplacementSearch.Arrange(hits);
        _selected = _picked ? DockReplacementSearch.KeepSelected(key, _hits) : DockReplacementSearch.FirstSelected(_hits);
        Draw(text);
    }

    // Read from the program's file once per program while the search is open.
    private readonly Dictionary<string, string> _appNames = new(StringComparer.OrdinalIgnoreCase);
    private string AppName(DockWindowInfo window)
        => _appNames.TryGetValue(window.Exe, out var name) ? name : _appNames[window.Exe] = DockAppWindows.AppName(window);

    // DockItemInfo names in the interface's language; the search reads both.
    private static string WidgetName(string id, bool chinese)
    {
        var was = Loc.Language;
        try { Loc.Use(chinese ? Loc.Chinese : Loc.English); return DockItemInfo.Name(id); }
        finally { Loc.Use(was); }
    }

    // A command said in plain words (DockSmart, the legacy search's): what DeckIsland does in place of Crest's Ask.
    private static DockSearchHit? CommandHit(string text)
    {
        var c = DockSmart.Parse(text);
        string? title = c.Kind switch
        {
            DockCommandKind.Edge => c.Edge == DockEdge.Top ? T("把 Dock 移到顶部", "Move the Dock to the top") : T("把 Dock 移到底部", "Move the Dock to the bottom"),
            DockCommandKind.Bigger => T("让 Dock 变大", "Make the Dock bigger"),
            DockCommandKind.Smaller => T("让 Dock 变小", "Make the Dock smaller"),
            DockCommandKind.AutoHide => c.On ? T("开启自动隐藏", "Turn auto-hide on") : T("关闭自动隐藏", "Turn auto-hide off"),
            DockCommandKind.OpenSettings => T("打开 Dock 设置", "Open the Dock settings"),
            DockCommandKind.OpenWidgets => T("添加小组件", "Add a widget"),
            DockCommandKind.TaskManager => T("打开任务管理器", "Open Task Manager"),
            DockCommandKind.Mute => c.On ? T("静音", "Mute the sound") : T("取消静音", "Unmute the sound"),
            DockCommandKind.Brightness => T($"亮度设为 {c.Number}%", $"Set the brightness to {c.Number}%"),
            DockCommandKind.Volume => T($"音量设为 {c.Number}%", $"Set the volume to {c.Number}%"),
            _ => null,
        };
        return title is null ? null : new DockSearchHit("command", DockHitKind.Command, title, new(DockSearchDo.Command, text), T("命令", "Command"), "sparkle");
    }

    private void Draw(string text)
    {
        _rows.Children.Clear();
        ShowPreview(text.Length > 0 && _selected >= 0 && _selected < _hits.Count && _hits[_selected] is { Kind: DockHitKind.File } file ? file.Action.Text : null);
        if (text.Length == 0) { DrawEmpty(); return; }
        DockHitKind? group = null;
        for (int i = 0; i < _hits.Count; i++)
        {
            var hit = _hits[i];
            if (hit.Kind != group && i > 0) _rows.Children.Add(new Border { Height = 1, Background = UI.Brush("#1AFFFFFF"), Margin = new Thickness(6, 3, 6, 3) });
            group = hit.Kind;
            _rows.Children.Add(Row(hit, i));
        }
        // The question about the AI's command stays until it is answered.
        if (_asked is null) _status.Text = _selected >= 0 && _hits[_selected].Alt is not null ? T("Ctrl+Enter 打开所在文件夹", "Ctrl+Enter opens its folder") : "";
    }

    private void DrawEmpty()
    {
        _status.Text = "";
        void Heading(string title) => _rows.Children.Add(new TextBlock { Text = title, FontSize = 11.5, Foreground = UI.Brush("#99F2F2F4"), Margin = new Thickness(8, 4, 8, 2) });
        void Suggestion(string q, string glyph)
        {
            var row = Frame(q, null, glyph, null, false);
            row.MouseLeftButtonUp += (_, _) => { _box.Text = q; _box.CaretIndex = q.Length; };
            _rows.Children.Add(row);
        }
        if (_recent.Count > 0)
        {
            Heading(T("最近搜索", "Recent searches"));
            foreach (var r in _recent) Suggestion(r.Text, "");
        }
        if (!_app.DockReplacement.Settings.SearchAi && _app.DockReplacement.Settings.SearchAiOffer) _rows.Children.Add(AiOffer());
        Heading(T("试试", "Try"));
        foreach (var q in new[] { "12*8.5", T("天气", "weather"), T("音量 30", "volume 30"), T("高度 44", "height 44"), T("把 Dock 移到顶部", "dock to the top") }) Suggestion(q, "");
    }

    private static string Glyph(string? icon) => icon switch
    {
        "calc" => "", "setting" => "", "sparkle" => "", "web" => "", "gear" => "", "path" => "", _ => "",
    };

    private FrameworkElement Row(DockSearchHit hit, int index)
    {
        ImageSource? image = hit.Kind is DockHitKind.App or DockHitKind.Window or DockHitKind.File && hit.Icon is { } path ? ShellIcons.ForItem(path, 32) : null;
        var row = Frame(hit.Title, hit.Subtitle, image is null ? Glyph(hit.Icon) : null, image, index == _selected);
        AutomationProperties.SetName(row, hit.Subtitle is null ? hit.Title : $"{hit.Title}, {hit.Subtitle}");
        row.MouseLeftButtonUp += (_, _) => Execute(index, Keyboard.Modifiers.HasFlag(ModifierKeys.Control));
        row.MouseEnter += (_, _) => { if (_selected != index) { _selected = index; _picked = true; Draw(_box.Text.Trim()); } };
        return row;
    }

    private static Border Frame(string title, string? subtitle, string? glyph, ImageSource? image, bool selected)
    {
        FrameworkElement icon = image is not null
            ? new Image { Source = image, Width = 22, Height = 22 }
            : new TextBlock { Text = glyph, FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontSize = 16, Foreground = UI.Brush("#D9F2F2F4"), HorizontalAlignment = HorizontalAlignment.Center };
        var iconBox = new Grid { Width = 26, Margin = new Thickness(0, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center, Children = { icon } };
        var lines = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        lines.Children.Add(new TextBlock { Text = title, FontSize = 13.5, Foreground = UI.Brush("#F2F2F4"), TextTrimming = TextTrimming.CharacterEllipsis });
        if (subtitle is not null) lines.Children.Add(new TextBlock { Text = subtitle, FontSize = 11.5, Foreground = UI.Brush("#99F2F2F4"), TextTrimming = TextTrimming.CharacterEllipsis });
        var content = new DockPanel { LastChildFill = true };
        DockPanel.SetDock(iconBox, System.Windows.Controls.Dock.Left);
        content.Children.Add(iconBox); content.Children.Add(lines);
        return new Border
        {
            CornerRadius = new CornerRadius(8), Padding = new Thickness(8, 4, 8, 4), MinHeight = RowHeight, Child = content, Cursor = Cursors.Hand,
            Background = UI.Brush(selected ? "#2EFFFFFF" : "#00FFFFFF"),
        };
    }

    private void Keys(object sender, KeyEventArgs e)
    {
        int count = _hits.Count;
        switch (e.Key)
        {
            case Key.Escape: Close(); break;
            // Up and Down wrap, as Crest's menuKey.
            case Key.Down when count > 0: _selected = (_selected + 1) % count; _picked = true; Draw(_box.Text.Trim()); break;
            case Key.Up when count > 0: _selected = ((_selected < 0 ? count : _selected) - 1 + count) % count; _picked = true; Draw(_box.Text.Trim()); break;
            case Key.Enter: Execute(_selected, Keyboard.Modifiers.HasFlag(ModifierKeys.Control)); break;
            default: return;
        }
        e.Handled = true;
    }

    private void Execute(int index, bool alt)
    {
        if (index < 0 || index >= _hits.Count) return;
        var hit = _hits[index];
        var action = alt && hit.Alt is not null ? hit.Alt : hit.Action;
        switch (action.Do)
        {
            case DockSearchDo.Ai: Ask(action.Text); return;
            case DockSearchDo.AiYes: Do(_asked!); return;
            case DockSearchDo.AiNo: StopAsking(); Fill(); return;
        }
        _recent = DockReplacementSearch.Remember(_recent, _box.Text);
        SaveRecent(_recent);
        Close();
        DockReplacementSearchRun.Run(_app, action);
    }

    private void StopAsking() { _asking?.Cancel(); _asking = null; _asked = null; }

    // Shows a line in place of the rows, or the question with its two answers. Typing or closing ends it.
    private void Tell(string line, params DockSearchHit[] answers)
    {
        _hits = [.. answers]; _selected = answers.Length > 0 ? 0 : -1; _picked = false;
        if (answers.Length > 0) Draw(_box.Text.Trim()); else { _rows.Children.Clear(); ShowPreview(null); }
        _status.Text = line;
    }

    // Only the sentence and the fixed list of commands are sent (DockAiCommands).
    private async void Ask(string sentence)
    {
        if (DockAiRun.Setup(_app) is not { } setup) return;
        StopAsking();
        var mine = _asking = new CancellationTokenSource();
        Tell(T("正在询问 AI…", "Asking the AI…"));
        DockAiAnswer answer;
        try { answer = await Ai.AskAsync(setup.Address, setup.Model, setup.Key, sentence, mine.Token); }
        catch (OperationCanceledException) { return; }
        if (mine != _asking) return;
        if (answer.Command is not { } command) { Tell(DockAiRun.Problem(answer.Problem)); return; }
        if (command.Kind == DockAiKind.OpenApp)
        {
            if (DockAiCommands.App(command.Text, _apps) is not { } found) { Tell(T($"没有找到应用“{command.Text}”。", $"No app called “{command.Text}” was found.")); return; }
            command = command with { Text = found.Name };
        }
        if (!DockAiCommands.Asks(command)) { Do(command); return; }
        _asked = command;
        Tell(command.Kind == DockAiKind.OpenApp ? T("AI 建议执行此操作。", "The AI suggests this.") : T("这可能会断开连接。", "This can cut your connection."),
            new DockSearchHit("ai:yes", DockHitKind.Command, DockAiRun.Say(command), new(DockSearchDo.AiYes), T("回车确认", "Enter confirms"), "sparkle"),
            new DockSearchHit("ai:no", DockHitKind.Command, T("取消", "Cancel"), new(DockSearchDo.AiNo)));
    }

    private async void Do(DockAiCommand command)
    {
        var mine = _asking;
        _asked = null;
        if (command.Kind == DockAiKind.Weather) { Tell(DockAiRun.WeatherLine(_app)); return; }
        // These bring another window up, which closes this one.
        if (command.Kind is DockAiKind.OpenApp or DockAiKind.OpenSettings) { var apps = _apps; Close(); await DockAiRun.Run(_app, command, apps); return; }
        Tell(DockAiRun.Say(command) + "…");
        bool done = await DockAiRun.Run(_app, command, _apps);
        if (mine is not null && mine == _asking) Tell(done ? T("已完成：", "Done: ") + DockAiRun.Say(command) : T("未能完成：", "That did not work: ") + DockAiRun.Say(command));
    }

    private FrameworkElement AiOffer()
    {
        var row = Frame(T("开启 AI", "Turn on AI"), T("用任何语言说出要做的事，使用你自己的服务", "Say what to do in any language, with a service of your own"), Glyph("sparkle"), null, false);
        var no = new Button { Content = T("不再显示", "Don’t show"), FontSize = 11.5, Foreground = UI.Brush("#99F2F2F4"), Background = Brushes.Transparent, BorderThickness = new Thickness(0), Padding = new Thickness(8, 4, 8, 4), Cursor = Cursors.Hand };
        no.Click += (_, e) => { e.Handled = true; _app.DockReplacement.Edit(s => s.SearchAiOffer = false); Fill(); };
        var content = (DockPanel)row.Child;
        DockPanel.SetDock(no, System.Windows.Controls.Dock.Right);
        content.Children.Insert(0, no);
        row.MouseLeftButtonUp += (_, e) => { if (e.Handled) return; Close(); _app.OpenSettingsPage(SettingsWindow.DockWidgetsPage); };
        return row;
    }

    // After a short rest on the row, off this thread; a selection that moves on cancels it.
    private async void ShowPreview(string? path)
    {
        if (path == _previewed) return;
        _previewed = path;
        _previewLoad?.Cancel();
        _previewFrame.Visibility = Visibility.Collapsed; _preview.Source = null;
        if (path is null) return;
        var cancel = (_previewLoad = new CancellationTokenSource()).Token;
        try
        {
            await Task.Delay(180, cancel);
            var picture = await Task.Run(() => DockAiRun.Preview(path), cancel);
            if (cancel.IsCancellationRequested || picture is null) return;
            _preview.Source = picture; _previewFrame.Visibility = Visibility.Visible;
        }
        catch (OperationCanceledException) { }
    }

    private static List<DockSearchRecent> ReadRecent()
    {
        try { return DockReplacementSearch.ReadRecent(File.Exists(RecentPath) ? File.ReadAllText(RecentPath) : null); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return []; }
    }

    private static void SaveRecent(List<DockSearchRecent> recent)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(RecentPath)!);
            File.WriteAllText(RecentPath, System.Text.Json.JsonSerializer.Serialize(recent));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }
}
