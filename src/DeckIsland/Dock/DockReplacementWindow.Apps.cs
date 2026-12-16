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
        var pins = DockReplacementPins.Shown(s).Select(pin => (pin, DockAppWindows.PinKey(pin))).ToList();
        long foreground = DockAppWindows.Foreground;
        var windows = DockAppWindows.Collect();
        (var all, _order) = DockApps.Build(pins, windows, _order, foreground, DockAppWindows.AppName);
        var bars = _app.LiveDockMonitors;
        var mine = DockReplacementApps.ForBar(all, w =>
            DockReplacementApps.Shows(s.AppsOn, Primary, MonitorFromWindow((nint)w.Handle, MonitorDefaultToNearest), Monitor, bars));
        _flashing.RemoveWhere(h => windows.All(w => w.Handle != h));
        _apps = mine.Select(app => new DockBarApp(app, IconOf(app), s.Flashing && app.Windows.Any(w => _flashing.Contains(w.Handle)))).ToList();
        string signature = string.Join(";", _apps.Select(a => $"{a.App.Key},{a.App.Pinned},{a.App.Windows.Count},{a.App.Active},{a.Flashing}"));
        if (signature == _appSignature) return;
        _appSignature = signature;
        Redraw();
    }

    private ImageSource? IconOf(DockApp app)
    {
        if (!_icons.TryGetValue(app.Key, out var icon)) _icons[app.Key] = icon = DockAppWindows.Icon(app, IconPixels);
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

    private void EditPins(List<DockPin> pins) => _app.DockReplacement.Edit(s => s.Pins = pins);

    // Dropped before another app: a pinned one moves there among the pins, a running one is pinned there.
    private void MoveApp(DockApp app, DockApp? before)
    {
        var keyed = PinKeys();
        var pins = keyed.Where(p => p.Key != app.Key).ToList();
        var pin = keyed.FirstOrDefault(p => p.Key == app.Key).Pin ?? new DockPin(app.Launch, app.Name);
        int at = before is null ? pins.Count : pins.FindIndex(p => p.Key == before.Key);
        // Before a running app that is not pinned: after the pins.
        pins.Insert(at < 0 ? pins.Count : at, (pin, app.Key));
        EditPins(pins.Select(p => p.Pin).ToList());
    }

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
        menu.Items.Add(new MenuItem { Header = app.Name, IsEnabled = false });
        menu.Items.Add(new Separator());
        if (app.Pinned) Add(Loc.T("从任务栏取消固定", "Unpin from taskbar"), () => EditPins(DockApps.Unpin(PinKeys(), app.Key)));
        else Add(Loc.T("固定到任务栏", "Pin to taskbar"), () => EditPins(DockApps.Pin(DockReplacementPins.Shown(Settings), new DockPin(app.Launch, app.Name))));
        if (!app.Open) Add(Loc.T("打开", "Open"), () => DockAppWindows.Launch(app.Launch));
        else Add(Loc.T("新窗口", "New window"), () => DockAppWindows.Launch(app.Launch));
        if (app.Open && Settings.EndTask) Add(Loc.T("结束任务", "End task"), () => DockAppWindows.EndTask(app));
        if (app.Open) Add(app.Windows.Count > 1 ? Loc.T("关闭所有窗口", "Close all windows") : Loc.T("关闭窗口", "Close window"),
            () => { foreach (var w in app.Windows) DockAppWindows.Close((nint)w.Handle); });
        menu.PlacementTarget = anchor;
        menu.Placement = Settings.Edge == DockEdge.Top ? PlacementMode.Bottom : PlacementMode.Top;
        DockAppWindows.Focus(_handle);
        menu.IsOpen = true;
    }
}
