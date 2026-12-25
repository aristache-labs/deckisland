using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using DeckIsland.Core;
using DeckIsland.Native;

namespace DeckIsland;

// What the live bar's Start, DeckIsland button and empty space do (Step 12), after Crest's TaskbarWindow and BarMenu: Start opens
// Windows' Start and, right-clicked, its Win+X menu; the DeckIsland button and a right click beside the buttons open DeckIsland's
// menu; a double click beside them shows the desktop or opens Task Manager when the setting says so. Windows' surfaces need a moment
// to come to the front, so each of these holds the bar up briefly (DockAutoHide.BriefHold).
internal sealed partial class DockReplacementWindow
{
    private DateTime _heldUntil;
    private ContextMenu? _menu;

    private void HoldBriefly() => _heldUntil = DateTime.UtcNow + DockAutoHide.BriefHold;

    // Start, Win+X and the Windows buttons are Windows-key presses sent to the window in front. One run as administrator (Task
    // Manager) has Windows drop them, so the bar, just clicked and so allowed to, takes the front first; Start then takes it over.
    private void TakeKeys()
    {
        if (PasteInput.HasMoreRights(GetForegroundWindow())) SetForegroundWindow(_handle);
    }
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr window);
    private bool BrieflyHeld => DateTime.UtcNow < _heldUntil;

    // Start and its menu are Explorer's: the bar, just clicked and so allowed to, takes the front and passes that right on, or
    // they only take the focus on a second click. Off the UI thread: asking through automation can take a moment.
    private async void OpenStartHere(Func<IntPtr, bool> open, Action otherwise)
    {
        var bar = _handle;
        SetForegroundWindow(bar);
        AllowSetForegroundWindow(-1);
        if (!await Task.Run(() => open(bar))) otherwise();
    }
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern bool AllowSetForegroundWindow(int process);

    private void WireActions(DockReplacementBar bar)
    {
        bar.ItemClicked += (id, element) =>
        {
            if (id == "start") { HoldBriefly(); TakeKeys(); if (Primary) DockShell.OpenStart(); else OpenStartHere(DockTaskbar.OpenStartOn, DockShell.OpenStart); }
            else if (id == "deckisland") OpenMenu(element);
            else if (id == "tray") bar.ToggleTray();
            else if (id == "status") bar.ToggleQuick();
            else if (id == "clock") bar.ClockClick();
            else if (id is "progress" or "date") bar.ToggleClock(element);
            else if (id == "world") bar.ToggleWorld(element);
            else if (id == "weather") bar.ToggleWeather();
            else if (id == "rings") bar.AgentQuotaClick(element);
            else if (id is "readings" or "disk" or "processes" or "temps" or "cpuram" or "battery") bar.ToggleHardware(element, disk: id == "disk");
            else if (id is "title" or "mic") bar.MediaClick(id);
            else if (id == "stopwatch") bar.StopwatchClick();
            else if (id == "timer") bar.TimerClick();
            else if (id == "todo") bar.ToggleTodos(element);
            else if (id == "calendar") bar.ToggleCalendar(element);
            else if (id == "note") bar.ToggleNote(element);
            else if (id == "unread" && bar.UnreadIsWhatsApp) bar.ToggleWhatsApp(element);
            else if (id == "unread") { HoldBriefly(); bar.UnreadClick(); }
            else if (id == "currency") bar.ToggleConverter(element);
            else if (id == "bluetooth") bar.ToggleDevices(element);
            else if (id == DockReplacementItems.ToolPrefix + "media") bar.ToggleNowPlaying(element);
            else if (id == DockReplacementItems.ToolPrefix + "todos") bar.ToggleTodos(element);
            else if (id == DockReplacementItems.ToolPrefix + "convert") bar.ToggleConverter(element);
            else if (id == DockReplacementItems.ToolPrefix + "usage") bar.ToggleUsage(element);
            else if (id == DockReplacementItems.ToolPrefix + "system") bar.ToggleHardware(element);
            else if (DockReplacementTools.PageOf(id) is { } page) _app.Deck.TogglePageFromDock(page);
            else if (id == "github") { if (!bar.GithubClick(element)) _app.OpenSettingsPage(SettingsWindow.DockWidgetsPage); }
            else if (id == "wallpaper") bar.WallpaperClick();
            else if (id == "downloads") bar.ToggleShelf(element);
            else if (id is "screentime" or "timeline") bar.ToggleScreenTime(element);
            else if (id == "keepawake") bar.SetAwake(!DeckIsland.Native.QuickSystem.KeepingAwake);
            else if (id == DockReplacementItems.WindowsPrefix + "searchbox") ToggleSearch(element);
            else if (id == DockReplacementItems.WindowsPrefix + "recent") OpenRecent(element);
            else if (id == DockReplacementItems.WindowsPrefix + "eject") OpenEject(bar, element);
            else if (id.StartsWith(DockReplacementItems.WindowsPrefix, StringComparison.Ordinal)) { HoldBriefly(); TakeKeys(); bar.WindowsClick(id[DockReplacementItems.WindowsPrefix.Length..], element); }
        };
        bar.ItemMenu += (id, element) =>
        {
            if (id == "start") { HoldBriefly(); TakeKeys(); if (Primary) DockShell.OpenPowerMenu(); else OpenStartHere(DockTaskbar.ShowStartMenuOn, DockShell.OpenPowerMenu); }
            // Widget and Windows-button rows over DeckIsland's, as Crest's WidgetMenu / RecycleMenu / HotspotMenu.
            else if (id == "title") OpenMenu(null, (Loc.T("打开正在播放", "Open Now Playing"), () => _app.Deck.TogglePageFromDock(DeckPage.Music)));
            else if (id == "todo") OpenMenu(null, bar.TodoRows());
            else if (id == "stopwatch") OpenMenu(null, bar.StopwatchRows());
            else if (id == "keepawake") OpenMenu(null, bar.AwakeRows());
            else if (id == "unread") OpenMenu(null, bar.UnreadRows());
            else if (id == "wallpaper") OpenMenu(null, bar.WallpaperRows());
            else if (id == "downloads") OpenMenu(null, (Loc.T("打开下载文件夹", "Open Downloads folder"), DockReplacementBar.OpenDownloads));
            else if (id == "status") OpenMenu(null, bar.StatusRows());
            else if (id is "clock" or "date")
            {
                (string, Action?)[] weather = bar.HasWeather ? [(Loc.T("打开天气", "Open Weather"), bar.ToggleWeather)] : [];
                OpenMenu(null, [.. weather, (Loc.T("调整日期和时间", "Adjust date and time"), () => QuickSystem.OpenSettings("dateandtime")),
                    (Loc.T("通知设置", "Notification settings"), () => QuickSystem.OpenSettings("notifications"))]);
            }
            else if (id == DockReplacementItems.WindowsPrefix + "recycle") OpenRecycleMenu(bar, element);
            else if (id == DockReplacementItems.WindowsPrefix + "hotspot")
                OpenMenu(null, (Loc.T("热点设置", "Hotspot settings"), () => { HoldBriefly(); QuickSystem.OpenSettings("network-mobilehotspot"); }));
            else OpenMenu(null);
        };
        bar.EmptyMenu += () => OpenMenu(null);
        bar.EmptyDoubleClick += () =>
        {
            switch (Settings.EmptySpaceDoubleClick)
            {
                case DockEmptySpaceAction.ShowDesktop: HoldBriefly(); DockShell.ToggleDesktop(); break;
                case DockEmptySpaceAction.TaskManager: HoldBriefly(); DockAppWindows.Launch("taskmgr.exe"); break;
            }
        };
    }

    // DeckIsland's menu, over the button it came from or the pointer: the island, Task Manager, the Dock's settings and items,
    // Start with Windows and Auto-hide (ticked as they are now) and Quit.
    // `first`: a widget's own rows over the bar's (Crest's WidgetMenu), "✓ " before a checked one; null Click disables the row.
    private void OpenMenu(FrameworkElement? anchor, params (string Header, Action? Click)[] first)
    {
        _menu ??= DockMenus.Create();
        var menu = _menu;
        menu.Items.Clear();
        foreach (var row in first)
        {
            bool check = row.Header.StartsWith("✓ ", StringComparison.Ordinal);
            var item = new MenuItem { Header = check ? row.Header[2..] : row.Header, IsCheckable = check, IsChecked = check, IsEnabled = row.Click is not null };
            if (row.Click is { } click) item.Click += (_, _) => click();
            menu.Items.Add(item);
        }
        if (first.Length > 0) menu.Items.Add(new Separator());
        void Add(string header, Action action, bool? check = null)
        {
            var item = new MenuItem { Header = header };
            if (check is { } on) { item.IsCheckable = true; item.IsChecked = on; }
            item.Click += (_, _) => action();
            menu.Items.Add(item);
        }
        Add(Loc.T("打开 DeckIsland", "Open DeckIsland"), () => _app.Deck.OpenFromHotkey(byKey: false));
        Add(Loc.T("任务管理器", "Task Manager"), () => DockAppWindows.Launch("taskmgr.exe"));
        Add(Loc.T("设置…", "Settings…"), () => _app.OpenSettingsPage(SettingsWindow.DockSettingsPage));
        Add(Loc.T("添加小组件…", "Add widget…"), () => _app.OpenSettingsPage(SettingsWindow.DockWidgetsPage));
        Add(Loc.T("开机自启动", "Start with Windows"), ToggleStartup, StartupRegistration.IsEnabled());
        Add(Loc.T("自动隐藏", "Auto-hide"), () => _app.DockReplacement.Edit(s => s.AutoHide = !s.AutoHide), Settings.AutoHide);
        menu.Items.Add(new Separator());
        Add(Loc.T("退出 DeckIsland", "Quit DeckIsland"), _app.ExitApplication);
        menu.PlacementTarget = anchor ?? this;
        menu.Placement = anchor is null ? PlacementMode.MousePoint : Settings.Edge == DockEdge.Top ? PlacementMode.Bottom : PlacementMode.Top;
        // The bar never takes focus; the menu needs it, or a click elsewhere would not close it.
        DockAppWindows.Focus(_handle);
        menu.IsOpen = true;
    }

    // The Recycle Bin's menu only (Crest's RecycleMenu): Open, and Empty while it holds anything (opens the confirmation panel).
    private void OpenRecycleMenu(DockReplacementBar bar, FrameworkElement anchor)
    {
        long items = WindowsButtons.RecycleBin()?.Items ?? 0;
        _menu ??= DockMenus.Create();
        _menu.Items.Clear();
        var open = new MenuItem { Header = Loc.T("打开", "Open") };
        open.Click += (_, _) => { HoldBriefly(); DockShell.OpenRecycleBin(); };
        _menu.Items.Add(open);
        var empty = new MenuItem { Header = Loc.T("清空回收站", "Empty Recycle Bin"), IsEnabled = items > 0 };
        empty.Click += (_, _) => bar.WindowsClick("recycle", anchor);
        _menu.Items.Add(empty);
        Show(_menu, anchor);
    }

    // A menu drawn as the legacy Dock's (DockMenu.xaml), dark as the bar's ink is light.
    internal static class DockMenus
    {
        private static ResourceDictionary? _styles;
        public static ContextMenu Create()
        {
            _styles ??= new ResourceDictionary { Source = new Uri("/DeckIsland;component/Dock/DockMenu.xaml", UriKind.Relative) };
            var menu = new ContextMenu { Style = (Style)_styles["DockMenu"] };
            menu.Resources[typeof(MenuItem)] = _styles["DockMenuItem"];
            menu.Resources[MenuItem.SeparatorStyleKey] = _styles["DockMenuSeparator"];
            menu.Resources["DockMenuBack"] = UI.Brush("#F51E1E21");
            menu.Resources["DockMenuRim"] = UI.Brush("#1FFFFFFF");
            menu.Resources["DockMenuHover"] = UI.Brush("#1AFFFFFF");
            menu.Resources["DockMenuText"] = UI.Brush("#F2F2F4");
            menu.Resources["DockMenuDim"] = UI.Brush("#99F2F2F4");
            menu.Resources["DockMenuAccent"] = UI.Brush("#0A84FF");
            return menu;
        }
    }

    // As Settings → General's switch does; Windows may refuse, and the tick shows the real state the next time.
    private void ToggleStartup()
    {
        bool on = !StartupRegistration.IsEnabled();
        try { StartupRegistration.SetEnabled(on); }
        catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or System.IO.IOException) { return; }
        var copy = _app.Settings.Copy(); copy.LaunchAtStartup = on; _app.UpdateSettings(copy);
    }

    // A menu of rows over a button (Recently opened, Eject): one disabled row says why there is none.
    private void OpenRows(FrameworkElement anchor, IReadOnlyList<(string Label, Action Click)> rows, string none)
    {
        _menu ??= DockMenus.Create();
        _menu.Items.Clear();
        if (rows.Count == 0) _menu.Items.Add(new MenuItem { Header = none, IsEnabled = false });
        foreach (var (label, click) in rows)
        {
            var item = new MenuItem { Header = label };
            item.Click += (_, _) => click();
            _menu.Items.Add(item);
        }
        _menu.PlacementTarget = anchor;
        _menu.PlacementRectangle = Rect.Empty;
        _menu.Placement = Settings.Edge == DockEdge.Top ? PlacementMode.Bottom : PlacementMode.Top;
        DockAppWindows.Focus(_handle);
        _menu.IsOpen = true;
    }

    // The files and folders Windows recorded as opened last, newest first; a row opens it as Explorer would.
    private void OpenRecent(FrameworkElement anchor)
    {
        var recent = WindowsButtons.Recent(DockReplacementWindowsButtons.RecentRows);
        OpenRows(anchor, recent is null ? [] : [.. recent.Select(r => (r.Title, (Action)(() => WindowsButtons.Open(r.Path))))],
            recent is null ? Loc.T("Windows 未记录最近打开的项目", "Windows keeps no list of opened items") : Loc.T("最近没有打开任何内容", "Nothing opened recently"));
    }

    // The drives that plug in, one row each; a row ejects it and says how it went over the button. A click on the button alone
    // never ejects anything.
    private void OpenEject(DockReplacementBar bar, FrameworkElement anchor)
    {
        OpenRows(anchor, [.. WindowsButtons.Removables().Select(d => (d.Name, (Action)(async () =>
        {
            bar.Say(anchor, Loc.T("正在弹出…", "Ejecting…"));
            bool ok = await WindowsButtons.Eject(d.Letter);
            bar.Say(anchor, ok ? Loc.T($"可以安全移除 {d.Name}", $"{d.Name} can be removed") : Loc.T($"{d.Name} 仍在使用中", $"{d.Name} is still in use"));
            bar.RereadWindows("eject");
        })))], Loc.T("没有 USB 驱动器", "No USB drive"));
    }

    private DockReplacementSearchPanel? _search;
    private DateTime _searchClosed;

    // The search panel over the search box; a second click closes it (the click that took the focus from it already did).
    private void ToggleSearch(FrameworkElement box)
    {
        if (_search is not null || DateTime.UtcNow - _searchClosed < TimeSpan.FromMilliseconds(300)) { _search?.Close(); return; }
        var topLeft = box.PointToScreen(new Point(0, 0));
        var bottomRight = box.PointToScreen(new Point(box.ActualWidth, box.ActualHeight));
        _search = new DockReplacementSearchPanel(_app, new Rect(topLeft, bottomRight), Settings.Edge == DockEdge.Top, Settings.SearchGlow);
        _search.Closed += (_, _) => { _search = null; _searchClosed = DateTime.UtcNow; };
        _search.Show();
    }
}
