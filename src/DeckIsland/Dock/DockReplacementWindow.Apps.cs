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
    // Large enough for a 1.5x magnified icon on a 200% screen; drawn down with high-quality scaling.
    private const int IconPixels = 96;
    [DllImport("user32.dll")] private static extern bool RegisterShellHookWindow(IntPtr window);
    [DllImport("user32.dll")] private static extern bool DeregisterShellHookWindow(IntPtr window);

    private readonly DispatcherTimer _appTimer = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly Dictionary<string, ImageSource?> _icons = [];
    private readonly HashSet<long> _flashing = [];
    private List<string> _order = [];
    private IReadOnlyList<DockBarApp> _apps = [];
    private IReadOnlyList<DockBarApp>? _perWindow;
    private DockPreview? _preview;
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
    // A progress or overlay changed: the apps again (the signature redraws only what differs).
    private void DecorChanged() => Dispatcher.BeginInvoke(RefreshApps);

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
        _decor = _app.DockDecor();
        _apps = places.Select(p => Shown(p, s)).ToList();
        _perWindow = s.Combine == DockAppCombining.Always ? null : DockReplacementApps.WindowButtons(places, foreground).Select(p => Shown(p, s)).ToList();
        string signature = string.Join(";", (_perWindow ?? _apps).Select(a =>
            $"{a.App.Key},{a.App.Name},{a.Title},{a.App.Pinned},{a.App.Windows.Count},{a.App.Active},{a.App.Hung},{a.Flashing},{string.Join("|", a.FolderApps?.Select(f => f.App.Key) ?? [])},{a.Progress},{a.Overlay?.GetHashCode()},{a.OverlayTip}"));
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
            return new DockBarApp(folder, null, apps.Any(a => a.Flashing), FolderApps: apps);
        }
        var (overlay, progress) = DockReplacementDecor.ForButton(place.App.Windows.Select(w => w.Handle), _decor.Decor, DockAppWindows.Foreground);
        var picture = overlay is null ? default : _decor.Overlays.GetValueOrDefault(overlay.Window);
        return new DockBarApp(place.App, IconOf(place.App), Flashing(place.App), place.Title, Progress: progress, Overlay: picture.Icon, OverlayTip: picture.Tip);
    }

    private (IReadOnlyDictionary<long, DockDecor> Decor, IReadOnlyDictionary<long, (ImageSource Icon, string Tip)> Overlays) _decor =
        (new Dictionary<long, DockDecor>(), new Dictionary<long, (ImageSource, string)>());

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
        bar.AppClicked += ClickApp;
        bar.AppMiddleClicked += app =>
        {
            switch (Settings.MiddleClick)
            {
                case DockMiddleClick.NewInstance: ExpectWindow(app); DockAppWindows.Launch(app); break;
                case DockMiddleClick.Close: foreach (var w in app.Windows) DockAppWindows.Close((nint)w.Handle); break;
            }
        };
        bar.AppHovered += (app, element) =>
        {
            _preview ??= new DockPreview(() => Settings.Edge, crest: true);
            if (app is not null && element is not null && app.Open) _preview.Show(app, element);
            else _preview.HideSoon();
        };
        bar.AppMenu += (app, anchor) =>
        {
            _preview?.HideNow();
            if (Keyboard.Modifiers.HasFlag(ModifierKeys.Shift)) OpenShiftMenu(app, anchor);
            else OpenAppMenu(app, anchor);
        };
        bar.AppMoved += MoveApp;
        bar.AppFolded += FoldApp;
        bar.KeysDone += GiveKeyboardBack;
        bar.MouseWheel += (_, e) => Wheel(bar, e);
    }

    private int _wheelRest;

    // "Mouse wheel changes the volume": over an app's button that app's own level, elsewhere on the bar Windows' volume, which
    // also takes it for an app that plays nothing. A panel over the bar keeps its wheel.
    private void Wheel(DockReplacementBar bar, MouseWheelEventArgs e)
    {
        if (!Settings.WheelVolume) return;
        DockApp? app = null;
        for (var at = e.OriginalSource as DependencyObject; at is Visual && app is null; at = VisualTreeHelper.GetParent(at))
            app = (at as Button)?.Tag as DockApp;
        if (app is null && (e.OriginalSource is not Visual source || PresentationSource.FromVisual(source) != PresentationSource.FromVisual(bar))) return;
        e.Handled = true;
        // A touchpad sends parts of a notch; they add up to a whole one.
        if (Math.Sign(e.Delta) != Math.Sign(_wheelRest)) _wheelRest = 0;
        _wheelRest += e.Delta;
        int notches = _wheelRest / Mouse.MouseWheelDeltaForOneLine;
        if (notches == 0) return;
        _wheelRest -= notches * Mouse.MouseWheelDeltaForOneLine;
        // 2% a notch, as a press of the volume key.
        if (app is null || !AudioMixer.StepAppLevel(app.Windows.Select(w => (nint)w.Handle), notches * 0.02f))
            VolumeKeys.Press(notches > 0, Math.Abs(notches));
    }

    // A click on an app: with Window animation on, a minimize or a restore from the bar plays the genie into or out of its button.
    private void ClickApp(DockApp app)
    {
        var click = DockApps.Click(app, DockAppWindows.Foreground);
        if (Settings.WindowAnimation == DockWindowAnimation.Genie && !DockReplacementBar.ReducedMotion && ButtonRect(app) is { } button)
        {
            nint window = (nint)click.Handle;
            if (click.Kind == DockClickKind.Minimize && DockGenie.Minimize(window, button)) return;
            if (click.Kind == DockClickKind.Launch) DockGenie.ExpectLaunch(button);
            if (click.Kind == DockClickKind.Focus && app.Windows.FirstOrDefault(w => w.Handle == click.Handle) is { Minimized: true })
            {
                _ = RestoreWithGenie(app, click, window, button);
                return;
            }
        }
        DockAppWindows.Act(app, click);
    }

    // A new window of the app grows out of its button (Crest's launch animation), with Window animation on.
    private void ExpectWindow(DockApp app)
    {
        if (Settings.WindowAnimation == DockWindowAnimation.Genie && !DockReplacementBar.ReducedMotion && ButtonRect(app) is { } button) DockGenie.ExpectLaunch(button);
    }

    private static async Task RestoreWithGenie(DockApp app, DockClick click, nint window, Rect button)
    {
        if (!await DockGenie.Restore(window, button, () => DockAppWindows.Focus(window))) DockAppWindows.Act(app, click);
    }

    // The app's button on the screen, in pixels.
    private Rect? ButtonRect(DockApp app)
    {
        if (_bar?.AppButton(app.Key) is not { IsLoaded: true } button) return null;
        return new Rect(button.PointToScreen(new Point(0, 0)), button.PointToScreen(new Point(button.ActualWidth, button.ActualHeight)));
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

    // A pinned app held over another pinned app or a folder, then dropped: into that folder, or a new one of the two (Crest's intoFolder).
    private void FoldApp(DockApp app, DockApp target)
    {
        if (PinPath(app) is not { } path || PlaceId(target) is not { } onto) return;
        var set = PinSet();
        var folded = DockReplacementFolders.IntoFolder(set, path, onto, NewFolderId(), DockReplacementFolders.NextName(set.Folders, FolderLabel));
        if (!ReferenceEquals(folded, set)) EditPins(folded);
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
        if (folder)
        {
            string id = app.Key[DockReplacementFolders.KeyPrefix.Length..];
            Add(Loc.T("重命名", "Rename"), () => RenameFolder(id, app.Name));
            Add(Loc.T("取消分组", "Ungroup"), () => EditPins(DockReplacementFolders.Ungroup(PinSet(), id)));
            Show(menu, anchor);
            return;
        }
        // The app's jump list first, its groups under their headings, as Crest's and Windows' menus; then the app's name starts a new instance.
        if (!folder) JumpRows(menu, app);
        Add(app.Name, () => DockAppWindows.Launch(app));
        if (PinPath(app) is { } path)
            Add(Loc.T("移到文件夹…", "Move to folder …"), () =>
            {
                // Let the app menu finish closing before reopening it over the same button.
                Dispatcher.BeginInvoke(() => OpenMoveMenu(menu, anchor, path));
            });
        if (app.Pinned) Add(Loc.T("从任务栏取消固定", "Unpin from taskbar"), () => EditPins(DockApps.Unpin(PinKeys(), DockReplacementApps.AppKey(app.Key))));
        else Add(Loc.T("固定到任务栏", "Pin to taskbar"), () => EditPins(DockApps.Pin(DockReplacementPins.Shown(Settings), new DockPin(app.Launch, app.Name))));
        if (app.Open) Add(Loc.T("打开文件位置", "Open file location"), () => DockAppWindows.OpenFileLocation(app.Windows[0].Exe));
        if (app.Open && (Settings.EndTask || app.Hung)) Add(Loc.T("结束任务", "End task"), () => DockAppWindows.EndTask(app));
        if (app.Open) Add(app.Windows.Count > 1 ? Loc.T("关闭所有窗口", "Close all windows") : Loc.T("关闭窗口", "Close window"),
            () => { foreach (var w in app.Windows) DockAppWindows.Close((nint)w.Handle); });
        Show(menu, anchor);
    }

    private static void JumpRows(ContextMenu menu, DockApp app)
    {
        List<DockJumpLists.Section> sections;
        try { sections = DockJumpLists.For(app); }
        catch (Exception ex) when (ex is COMException or UnauthorizedAccessException or System.IO.IOException) { return; }
        foreach (var section in sections)
        {
            menu.Items.Add(new MenuItem { Header = section.Title, IsEnabled = false, FontSize = 11.5 });
            foreach (var row in section.Items)
            {
                var item = new MenuItem { Header = row.Title };
                if (ShellIcons.ForItem(row.Target, 16) is { } icon) item.Icon = new Image { Source = icon, Width = 16, Height = 16 };
                item.Click += (_, _) => row.Open();
                menu.Items.Add(item);
            }
            menu.Items.Add(new Separator());
        }
    }

    // Shift+right-click: the window's own menu with one window, the group's with several, else the app's (Crest's shiftMenu).
    private void OpenShiftMenu(DockApp app, FrameworkElement anchor)
    {
        bool folder = app.Key.StartsWith(DockReplacementFolders.KeyPrefix, StringComparison.Ordinal);
        var kind = DockReplacementPreviews.ShiftMenu(folder, app.Windows.Count);
        if (kind is DockShiftMenu.App or DockShiftMenu.Folder) { OpenAppMenu(app, anchor); return; }
        _menu ??= DockMenus.Create();
        var menu = _menu;
        menu.Items.Clear();
        void Add(string header, bool enabled, Action action)
        {
            var item = new MenuItem { Header = header, IsEnabled = enabled };
            item.Click += (_, _) => action();
            menu.Items.Add(item);
        }
        if (kind == DockShiftMenu.Window)
        {
            nint window = (nint)app.Windows[0].Handle;
            foreach (var (entry, enabled) in DockReplacementPreviews.WindowMenu(DockWindowMenus.State(window)))
            {
                if (entry == DockWindowEntry.Close) menu.Items.Add(new Separator());
                Add(WindowEntryName(entry), enabled, () => DockWindowMenus.Do(window, entry));
            }
        }
        else
        {
            var windows = app.Windows.Select(w => (nint)w.Handle).ToList();
            foreach (var entry in DockReplacementPreviews.GroupMenu)
            {
                if (entry is DockGroupEntry.RestoreAll or DockGroupEntry.CloseAll) menu.Items.Add(new Separator());
                Add(GroupEntryName(entry), true, () => DockWindowMenus.Do(windows, entry));
            }
        }
        Show(menu, anchor);
    }

    private static string WindowEntryName(DockWindowEntry entry) => entry switch
    {
        DockWindowEntry.Restore => Loc.T("还原", "Restore"), DockWindowEntry.Move => Loc.T("移动", "Move"), DockWindowEntry.Size => Loc.T("大小", "Size"),
        DockWindowEntry.Minimize => Loc.T("最小化", "Minimize"), DockWindowEntry.Maximize => Loc.T("最大化", "Maximize"), _ => Loc.T("关闭", "Close"),
    };

    private static string GroupEntryName(DockGroupEntry entry) => entry switch
    {
        DockGroupEntry.Cascade => Loc.T("层叠窗口", "Cascade windows"), DockGroupEntry.Stack => Loc.T("堆叠显示窗口", "Show windows stacked"),
        DockGroupEntry.Side => Loc.T("并排显示窗口", "Show windows side by side"), DockGroupEntry.RestoreAll => Loc.T("还原所有窗口", "Restore all windows"),
        DockGroupEntry.MinimizeAll => Loc.T("最小化所有窗口", "Minimize all windows"), _ => Loc.T("关闭所有窗口", "Close all windows"),
    };

    private void Show(ContextMenu menu, FrameworkElement anchor)
    {
        // Anchored to the bar window at the button's rect, not to the button: an app whose windows change when the bar takes
        // focus (Snipping Tool) redraws the bar, and a menu on a removed button jumps to the middle of the screen.
        if (Window.GetWindow(anchor) is { } bar && anchor.IsDescendantOf(bar))
        {
            menu.PlacementTarget = bar;
            menu.PlacementRectangle = anchor.TransformToAncestor(bar).TransformBounds(new Rect(anchor.RenderSize));
        }
        else
        {
            menu.PlacementTarget = anchor;
            menu.PlacementRectangle = Rect.Empty;
        }
        menu.Placement = Settings.Edge == DockEdge.Top ? PlacementMode.Bottom : PlacementMode.Top;
        DockAppWindows.Focus(_handle);
        menu.IsOpen = true;
    }

    // A pinned app's folder rows: a new folder of it, into each other folder, out of its own.
    private void OpenMoveMenu(ContextMenu menu, FrameworkElement anchor, string path)
    {
        if (!anchor.IsLoaded) return;
        menu.Items.Clear();
        var set = PinSet();
        var own = set.Folders.FirstOrDefault(f => f.Apps.Contains(path, StringComparer.OrdinalIgnoreCase));
        void Add(string header, Func<DockPinSet, DockPinSet> change)
        {
            var item = new MenuItem { Header = header };
            item.Click += (_, _) => EditPins(change(PinSet()));
            menu.Items.Add(item);
        }
        Add(Loc.T("新建文件夹", "New folder"), p => DockReplacementFolders.NewFolder(p, path, NewFolderId(), DockReplacementFolders.NextName(p.Folders, FolderLabel)));
        foreach (var f in set.Folders.Where(f => f != own))
            Add(f.Name.Length > 0 ? f.Name : FolderLabel(1), p => DockReplacementFolders.IntoFolder(p, path, DockReplacementFolders.Key(f.Id), NewFolderId(), ""));
        if (own is not null) Add(Loc.T("移出文件夹", "Take out of folder"), p => DockReplacementFolders.TakeOut(p, path));
        Show(menu, anchor);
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

    private IntPtr _keysFrom;

    // A Windows key for this bar (App.DockLive routes it to the bar of the screen in front): Win+number acts on the n-th app button as
    // a click with the same keys, Win+T and Win+B take the keyboard to the bar until Esc gives it back.
    internal void BarKey(DockBarKey key)
    {
        if (_bar is not { } bar) return;
        long foreground = DockAppWindows.Foreground;
        switch (key)
        {
            case DockBarKey.Number(var n, var mods):
                var laid = bar.Laid;
                var app = n <= laid.Count ? laid[n - 1].App : null;
                var (action, window) = DockReplacementMotion.NumberKey(app, mods, foreground);
                var button = app is null ? null : bar.AppButton(app.Key);
                switch (action)
                {
                    case DockKeyAction.Click when button is not null: button.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent)); break;
                    case DockKeyAction.Click: DockAppWindows.Act(app!, DockApps.Click(app!, foreground)); break;
                    case DockKeyAction.NewInstance: DockAppWindows.Launch(app!); break;
                    case DockKeyAction.NewInstanceAdmin: LaunchAsAdministrator(app!.Launch); break;
                    case DockKeyAction.Activate: DockAppWindows.Focus((nint)window); break;
                    case DockKeyAction.Menu: TakeKeyboard(); OpenAppMenu(app!, (FrameworkElement?)button ?? bar); break;
                }
                break;
            case DockBarKey.Apps(var by): TakeKeyboard(); bar.FocusApp(by); break;
            case DockBarKey.Tray: TakeKeyboard(); bar.FocusTray(); break;
        }
    }

    private void TakeKeyboard()
    {
        var front = (IntPtr)DockAppWindows.Foreground;
        if (front != _handle) _keysFrom = front;
        DockAppWindows.Focus(_handle);
        Activate();
    }

    // Esc: back to the app that had the keyboard, when it is still there.
    private void GiveKeyboardBack()
    {
        Keyboard.ClearFocus();
        if (_keysFrom != IntPtr.Zero && IsWindowVisible(_keysFrom)) DockAppWindows.Focus(_keysFrom);
        _keysFrom = IntPtr.Zero;
    }

    private static void LaunchAsAdministrator(string path)
    {
        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(path) { UseShellExecute = true, Verb = "runas" })?.Dispose(); }
        // The UAC prompt was declined, or the target cannot be elevated.
        catch (System.ComponentModel.Win32Exception) { }
    }
}
