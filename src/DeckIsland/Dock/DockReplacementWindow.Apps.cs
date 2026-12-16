using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using DeckIsland.Core;
using DeckIsland.Native;

namespace DeckIsland;

// The live bar's apps (Step 13): the pinned apps (Settings → Dock → Apps & windows) and the running ones, from the same window
// enumeration, identity and icons as the legacy Dock (DockAppWindows, DockApps), each bar listing the windows "Show apps on" gives
// it. Windows' shell hook says when windows come, go, come to the front or ask for attention; a slow timer covers the rest.
internal sealed partial class DockReplacementWindow
{
    private const int HshellWindowCreated = 1, HshellWindowDestroyed = 2, HshellWindowActivated = 4, HshellRedraw = 6, HshellFlash = 0x8006, HshellRudeActivated = 0x8004;
    private const uint MonitorDefaultToNearest = 2;
    private const int IconPixels = 48;
    [DllImport("user32.dll")] private static extern bool RegisterShellHookWindow(IntPtr window);
    [DllImport("user32.dll")] private static extern bool DeregisterShellHookWindow(IntPtr window);

    private readonly DispatcherTimer _appTimer = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly Dictionary<string, ImageSource?> _icons = [];
    private readonly HashSet<long> _flashing = [];
    private List<string> _order = [];
    private IReadOnlyList<DockBarApp> _apps = [];
    private IReadOnlyList<DockBarApp>? _perWindow;
    private string _appSignature = "";
    private uint _shellMessage;
    private bool _appsStarted, _refreshQueued;

    private bool AppsAskAttention => _apps.Any(a => a.Flashing);

    private void StartApps()
    {
        if (_appsStarted) return;
        _appsStarted = true;
        _shellMessage = RegisterWindowMessage("SHELLHOOK");
        RegisterShellHookWindow(_handle);
        _appTimer.Tick += (_, _) => RefreshApps();
        _appTimer.Start();
        RefreshApps();
    }

    private void StopApps()
    {
        _appTimer.Stop();
        if (_appsStarted && _handle != IntPtr.Zero) DeregisterShellHookWindow(_handle);
    }

    // From Hook: windows came or went, one came to the front or asks for attention.
    private bool ShellMessage(int message, IntPtr wParam, IntPtr lParam)
    {
        if (_shellMessage == 0 || message != _shellMessage) return false;
        long window = lParam;
        switch ((int)wParam)
        {
            case HshellFlash: _flashing.Add(window); break;
            case HshellWindowActivated or HshellRudeActivated or HshellWindowDestroyed: _flashing.Remove(window); break;
            case HshellWindowCreated or HshellRedraw: break;
            default: return true;
        }
        RefreshSoon();
        return true;
    }

    private void RefreshSoon()
    {
        if (_refreshQueued) return;
        _refreshQueued = true;
        Dispatcher.BeginInvoke(() => { _refreshQueued = false; RefreshApps(); }, DispatcherPriority.Background);
    }

    // The apps this bar lists, drawn again only when what shows changed, and never under a drag or an open menu.
    private void RefreshApps()
    {
        if (_handle == IntPtr.Zero || Mouse.Captured is not null || _menu is { IsOpen: true } || AnyPopupOpen()) return;
        var s = Settings;
        var pins = PinKeys();
        long foreground = DockAppWindows.Foreground;
        var windows = DockAppWindows.Collect(s.AllVirtualDesktops);
        (var all, _order) = DockApps.Build(pins, windows, _order, foreground, DockAppWindows.AppName);
        var bars = _app.LiveDockMonitors;
        var mine = DockReplacementApps.ForBar(all, w =>
            DockReplacementApps.Shows(s.AppsOn, Primary, MonitorFromWindow((nint)w.Handle, MonitorDefaultToNearest), Monitor, bars));
        _flashing.RemoveWhere(h => windows.All(w => w.Handle != h));
        var places = DockReplacementApps.Places(mine, pins, PinSet().Folders);
        _apps = places.Select(p => Shown(p, s)).ToList();
        _perWindow = s.Combine == DockAppCombining.Always ? null : DockReplacementApps.WindowButtons(places, foreground).Select(p => Shown(p, s)).ToList();
        string signature = string.Join(";", (_perWindow ?? _apps).Select(a =>
            $"{a.App.Key},{a.App.Name},{a.Title},{a.App.Pinned},{a.App.Windows.Count},{a.App.Active},{a.Flashing},{string.Join("|", a.FolderApps?.Select(f => f.App.Key) ?? [])}"));
        if (signature == _appSignature) return;
        _appSignature = signature;
        Redraw();
    }

    private DockBarApp Shown(DockBarPlace place, DockReplacementSettings s)
    {
        bool Flashing(DockApp app) => s.Flashing && app.Windows.Any(w => _flashing.Contains(w.Handle));
        if (place.FolderApps is { } inside)
        {
            var apps = inside.Select(a => new DockBarApp(a, IconOf(a), Flashing(a))).ToList();
            var folder = place.App with { Name = place.App.Name.Length > 0 ? place.App.Name : FolderLabel(1) };
            return new DockBarApp(folder, null, false, FolderApps: apps);
        }
        return new DockBarApp(place.App, IconOf(place.App), Flashing(place.App), place.Title);
    }

    private static string FolderLabel(int n) => n == 1 ? Loc.T("文件夹", "Folder") : Loc.T($"文件夹 {n}", $"Folder {n}");

    private ImageSource? IconOf(DockApp app)
    {
        string key = DockReplacementApps.AppKey(app.Key);
        if (!_icons.TryGetValue(key, out var icon)) _icons[key] = icon = DockAppWindows.Icon(app, IconPixels);
        return icon;
    }

    private static bool AnyPopupOpen() => PresentationSource.CurrentSources.OfType<System.Windows.Interop.HwndSource>()
        .Any(p => p.RootVisual?.GetType().Name == "PopupRoot" && IsWindowVisible(p.Handle));

    private void WireApps(DockReplacementBar bar)
    {
        bar.AppClicked += app => DockAppWindows.Act(app, DockApps.Click(app, DockAppWindows.Foreground));
        bar.AppMiddleClicked += app =>
        {
            switch (Settings.MiddleClick)
            {
                case DockMiddleClick.NewInstance: DockAppWindows.Launch(app.Launch); break;
                case DockMiddleClick.Close: foreach (var w in app.Windows) DockAppWindows.Close((nint)w.Handle); break;
            }
        };
        bar.AppMenu += OpenAppMenu;
        bar.AppMoved += MoveApp;
    }

    private List<(DockPin Pin, string Key)> PinKeys() => DockReplacementPins.Shown(Settings).Select(pin => (pin, DockAppWindows.PinKey(pin))).ToList();

    // The pins and their folders, the folders repaired against the pins as Crest does on every draw.
    private DockPinSet PinSet()
    {
        var pins = DockReplacementPins.Shown(Settings);
        return new DockPinSet([.. pins], DockReplacementFolders.Normalize(Settings.Folders, pins));
    }

    private void EditPins(DockPinSet set)
    {
        var folders = DockReplacementFolders.Normalize(set.Folders, set.Pinned);
        _app.DockReplacement.Edit(s => { s.Pins = set.Pinned; s.Folders = folders; });
    }

    private void EditPins(List<DockPin> pins) => EditPins(new DockPinSet(pins, PinSet().Folders));

    // A pinned app's path, from its key (a window's button names its app).
    private string? PinPath(DockApp app)
    {
        string key = DockReplacementApps.AppKey(app.Key);
        return PinKeys().FirstOrDefault(p => p.Key == key).Pin?.Path;
    }

    // What a place on the bar is called in the folder model: a folder's key, a pinned app's path; null for a running app.
    private string? PlaceId(DockApp app) => app.Key.StartsWith(DockReplacementFolders.KeyPrefix, StringComparison.Ordinal) ? app.Key : PinPath(app);

    // Dropped before another place: a pin or a folder moves there, an app leaves its folder, a running app is pinned there.
    private void MoveApp(DockApp app, DockApp? before)
    {
        var set = PinSet();
        string? id = PlaceId(app);
        if (id is null)
        {
            var pin = new DockPin(app.Launch, app.Name);
            set = set with { Pinned = DockApps.Pin(set.Pinned, pin) };
            id = pin.Path;
        }
        // Before a running app that is not pinned: after the pins.
        string? to = before is null ? null : PlaceId(before);
        var moved = DockReplacementFolders.DropOnBar(set, id, to);
        if (!ReferenceEquals(moved, set) || PlaceId(app) is null) EditPins(moved);
    }

    private static string NewFolderId() => Guid.NewGuid().ToString("N")[..8];

    // The app's menu over its button: pin or unpin, close its windows, end its task when the setting allows.
    private void OpenAppMenu(DockApp app, FrameworkElement anchor)
    {
        _menu ??= DockMenus.Create();
        var menu = _menu;
        menu.Items.Clear();
        void Add(string header, Action action)
        {
            var item = new MenuItem { Header = header };
            item.Click += (_, _) => action();
            menu.Items.Add(item);
        }
        bool folder = app.Key.StartsWith(DockReplacementFolders.KeyPrefix, StringComparison.Ordinal);
        menu.Items.Add(new MenuItem { Header = app.Name, IsEnabled = false });
        menu.Items.Add(new Separator());
        if (folder)
        {
            string id = app.Key[DockReplacementFolders.KeyPrefix.Length..];
            Add(Loc.T("重命名文件夹…", "Rename folder…"), () => RenameFolder(id, app.Name));
            Add(Loc.T("取消分组", "Ungroup"), () => EditPins(DockReplacementFolders.Ungroup(PinSet(), id)));
            Show(menu, anchor);
            return;
        }
        if (PinPath(app) is { } path) FolderItems(menu, path);
        if (app.Pinned) Add(Loc.T("从任务栏取消固定", "Unpin from taskbar"), () => EditPins(DockApps.Unpin(PinKeys(), DockReplacementApps.AppKey(app.Key))));
        else Add(Loc.T("固定到任务栏", "Pin to taskbar"), () => EditPins(DockApps.Pin(DockReplacementPins.Shown(Settings), new DockPin(app.Launch, app.Name))));
        if (!app.Open) Add(Loc.T("打开", "Open"), () => DockAppWindows.Launch(app.Launch));
        else Add(Loc.T("新窗口", "New window"), () => DockAppWindows.Launch(app.Launch));
        if (app.Open && Settings.EndTask) Add(Loc.T("结束任务", "End task"), () => DockAppWindows.EndTask(app));
        if (app.Open) Add(app.Windows.Count > 1 ? Loc.T("关闭所有窗口", "Close all windows") : Loc.T("关闭窗口", "Close window"),
            () => { foreach (var w in app.Windows) DockAppWindows.Close((nint)w.Handle); });
        Show(menu, anchor);
    }

    private void Show(ContextMenu menu, FrameworkElement anchor)
    {
        menu.PlacementTarget = anchor;
        menu.Placement = Settings.Edge == DockEdge.Top ? PlacementMode.Bottom : PlacementMode.Top;
        DockAppWindows.Focus(_handle);
        menu.IsOpen = true;
    }

    // A pinned app's folder rows: a new folder of it, into each other folder, out of its own.
    private void FolderItems(ContextMenu menu, string path)
    {
        var set = PinSet();
        var own = set.Folders.FirstOrDefault(f => f.Apps.Contains(path, StringComparer.OrdinalIgnoreCase));
        var move = new MenuItem { Header = Loc.T("移到文件夹", "Move to folder") };
        void Add(string header, Func<DockPinSet, DockPinSet> change)
        {
            var item = new MenuItem { Header = header };
            item.Click += (_, _) => EditPins(change(PinSet()));
            move.Items.Add(item);
        }
        Add(Loc.T("新建文件夹", "New folder"), p => DockReplacementFolders.NewFolder(p, path, NewFolderId(), DockReplacementFolders.NextName(p.Folders, FolderLabel)));
        foreach (var f in set.Folders.Where(f => f != own))
            Add(f.Name.Length > 0 ? f.Name : FolderLabel(1), p => DockReplacementFolders.IntoFolder(p, path, DockReplacementFolders.Key(f.Id), NewFolderId(), ""));
        if (own is not null) Add(Loc.T("移出文件夹", "Take out of folder"), p => DockReplacementFolders.TakeOut(p, path));
        menu.Items.Add(move);
    }

    private void RenameFolder(string id, string name)
    {
        var box = new TextBox { Text = name, MaxLength = DockReplacementFolders.NameMax, MinWidth = 220, Margin = new Thickness(12) };
        var dialog = new Window
        {
            Title = Loc.T("重命名文件夹", "Rename folder"), Content = box, SizeToContent = SizeToContent.WidthAndHeight,
            WindowStartupLocation = WindowStartupLocation.CenterScreen, ResizeMode = ResizeMode.NoResize, Topmost = true, ShowInTaskbar = false,
        };
        box.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter) { dialog.DialogResult = true; }
            else if (e.Key == Key.Escape) dialog.DialogResult = false;
        };
        dialog.Loaded += (_, _) => { box.SelectAll(); box.Focus(); };
        if (dialog.ShowDialog() != true) return;
        var set = PinSet();
        var folders = DockReplacementFolders.Rename(set.Folders, id, box.Text);
        if (!ReferenceEquals(folders, set.Folders)) EditPins(set with { Folders = folders });
    }
}
