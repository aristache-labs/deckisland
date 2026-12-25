using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using DeckIsland.Core;
using DeckIsland.Native;

namespace DeckIsland;

// The replacement Dock's bar on one screen (Step 9): a borderless, never-activated, topmost strip across the screen's edge holding a
// DockReplacementBar. It is registered as an AppBar, and reserves its strip, so maximized windows stop above it, when the shape is
// Docked or Keep room for the bar is on, as Crest's; never while Auto-hide is on. Hiding the Windows taskbar, giving it back and the
// watchdog are DockTaskbar's, shared with the legacy Dock. Ctrl+Alt+Shift+Q switches the Dock off from anywhere.
internal sealed partial class DockReplacementWindow : Window
{
    private const int GwlExStyle = -20, ExNoActivate = 0x08000000, ExToolWindow = 0x80;
    private const uint AbmNew = 0, AbmRemove = 1, AbmQueryPos = 2, AbmSetPos = 3, AbeTop = 1, AbeBottom = 3;
    private const int AbnPosChanged = 1, AbnFullscreenApp = 2;
    private const int WmEndSession = 0x16, WmDisplayChange = 0x7E, WmDpiChanged = 0x2E0, WmHotkey = 0x312;
    private const int PanicHotkey = 0x4443;
    private const uint ModAlt = 1, ModControl = 2, ModShift = 4, ModNoRepeat = 0x4000, VkQ = 0x51;
    private const uint SwpNoMove = 0x2, SwpNoSize = 0x1, SwpNoActivate = 0x10, SwpShowWindow = 0x40;
    // Room above the bar for what is drawn past it while an item is dragged (the trash); see-through, so clicks pass to the windows under it.
    private const int DragRoom = 72;
    private static readonly IntPtr HwndTopmost = new(-1), HwndNoTopmost = new(-2);

    [StructLayout(LayoutKind.Sequential)]
    private struct AppBarData
    {
        public int Size; public IntPtr Window; public uint CallbackMessage; public uint Edge;
        public int Left, Top, Right, Bottom; public IntPtr Param;
    }
    [DllImport("shell32.dll")] private static extern UIntPtr SHAppBarMessage(uint message, ref AppBarData data);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern uint RegisterWindowMessage(string name);
    [DllImport("user32.dll")] private static extern int GetWindowLong(IntPtr window, int index);
    [DllImport("user32.dll")] private static extern int SetWindowLong(IntPtr window, int index, int value);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int width, int height, uint flags);
    [DllImport("user32.dll")] private static extern bool RegisterHotKey(IntPtr window, int id, uint modifiers, uint key);
    [DllImport("user32.dll")] private static extern bool UnregisterHotKey(IntPtr window, int id);

    private readonly App _app;
    private readonly Grid _desktop = new();
    private readonly DockPreviewScene _scene = new();
    private readonly DispatcherTimer _glassTimer = new(DispatcherPriority.Background);
    internal bool SamplesDesktop => Settings.Glass != DockBarGlass.Off && PanelTheme.GlassAvailable && !SystemParameters.HighContrast;

    private void CaptureGlass()
    {
        if (!SamplesDesktop || _reveal <= 0 || _fullscreen || !IsVisible || _desktop.ActualWidth <= 0 || _desktop.ActualHeight <= 0 ||
            !ScreenShots.IsExcluded(_handle))
        {
            _scene.Show(null);
            return;
        }
        var from = _desktop.PointToScreen(new Point());
        var to = _desktop.PointToScreen(new Point(_desktop.ActualWidth, _desktop.ActualHeight));
        int width = (int)Math.Round(to.X - from.X), height = (int)Math.Round(to.Y - from.Y);
        if (width <= 0 || height <= 0) { _scene.Show(null); return; }
        // Reading the screen takes about 16 ms: done off the UI thread, one at a time, so the bar never waits for it.
        if (Interlocked.Exchange(ref _grabbing, 1) == 1) return;
        int x = (int)Math.Round(from.X), y = (int)Math.Round(from.Y);
        double shrink = Math.Max(1, width / 960.0);
        double radius = DockGlassBlur.Radius(Settings.GlassFrost) * width / _desktop.ActualWidth / shrink;
        Task.Run(() =>
        {
            bool? frame = null;
            // Whatever fails, the bar shows its plain fill and the next tick tries again.
            try { frame = _scene.Prepare(GlassCapture.Grab(x, y, width, height, shrink), radius); }
            catch (Exception error) { System.Diagnostics.Debug.WriteLine(error); }
            Dispatcher.BeginInvoke(() =>
            {
                Volatile.Write(ref _grabbing, 0);
                if (!SamplesDesktop) { _scene.Show(null); return; }
                // Still desktop: after a moment, look only a few times a second and draw nothing; movement brings the fast rate back.
                _stillFrames = _scene.Show(frame) ? 0 : _stillFrames + 1;
                var wait = TimeSpan.FromSeconds(1.0 / (_stillFrames >= StillAfter ? StillFps : GlassFps));
                if (_glassTimer.Interval != wait) _glassTimer.Interval = wait;
            }, DispatcherPriority.Render);
        });
    }

    private int _grabbing, _stillFrames;
    private const int StillAfter = 15, StillFps = 4;
    // Below 30 the glass steps visibly behind a moving window.
    private const int GlassFps = 30;

    private void ConfigureGlass()
    {
        _app.ApplyCaptureExclusion();
        _glassTimer.Interval = TimeSpan.FromSeconds(1.0 / GlassFps);
        _glassTimer.IsEnabled = Settings.Glass != DockBarGlass.Off;
        if (!_glassTimer.IsEnabled) _scene.Show(null);
    }
    private IntPtr _handle;
    private uint _callbackMessage, _taskbarCreated;
    private bool _registered, _reserved, _fullscreen, _shellFullscreen;
    private DockFit? _fit;

    public IntPtr Monitor { get; }
    public string Device { get; }
    public bool Primary { get; set; }

    public DockReplacementWindow(App app, IntPtr monitor, string device, bool primary)
    {
        _app = app; Monitor = monitor; Device = device; Primary = primary;
        WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = null; ShowInTaskbar = false;
        Topmost = true; ShowActivated = false; ResizeMode = ResizeMode.NoResize; Focusable = false;
        Title = "DeckIsland Dock"; FontFamily = UI.PanelFont; UseLayoutRounding = true;
        Content = _desktop;
        _desktop.SizeChanged += (_, _) => Redraw();
        SourceInitialized += (_, _) => Start();
        // Closing, not Closed: the AppBar must be removed while its window still exists.
        Closing += (_, _) => Stop();
        _app.DockTrayChanged += TrayChanged;
        _app.DockDecorChanged += DecorChanged;
        _app.DockStatusChanged += StatusChanged;
        Closed += (_, _) => { _app.DockTrayChanged -= TrayChanged; _app.DockDecorChanged -= DecorChanged; _app.DockStatusChanged -= StatusChanged; };
    }

    // The tray's icons changed: the bar draws its tray again, unless an icon is being dragged or the panel shows them.
    private void TrayChanged()
    {
        if (System.Windows.Input.Mouse.LeftButton == System.Windows.Input.MouseButtonState.Pressed || _bar?.Panel.IsOpen == true)
        {
            _trayStale = true;
            // While the button is held (an icon dragged), again in a moment.
            if (_bar?.Panel.IsOpen != true) Dispatcher.InvokeAsync(async () => { await Task.Delay(500); TrayChanged(); });
            return;
        }
        // Only icons coming, going or moving draw the bar again: a picture or tip changing updates its own button.
        string signature = string.Join(";", Tray()?.Icons.Select(i => i.Info.Key) ?? []);
        if (signature == _traySignature) return;
        _traySignature = signature;
        Redraw();
    }

    private bool _trayStale;
    private string? _traySignature;

    // The network, volume or battery changed: the status item redraws in place (Step 20).
    private void StatusChanged() => _bar?.UpdateStatus(_app.DockStatus);

    // The tray's icons for the bar, Windows' own volume, network and power icons left out (the bar's status item shows those).
    private DockBarTray? Tray()
    {
        if (_app.DockTray is not { } tray) return null;
        var icons = DockShared.VisibleTrayIcons(tray.AllIcons.OfType<ManagedShell.WindowsTray.NotifyIcon>())
            .Where(i => !DockReplacementTray.WindowsOwn(i.GUID))
            .Select(i => (new DockTrayIcon(DockReplacementTray.Id(i.GUID, i.Path, i.UID), i.GUID != Guid.Empty ? "g:" + i.GUID : $"w:{i.HWnd}:{i.UID}", i.Title ?? ""), i))
            .ToList();
        return new DockBarTray(icons, (shown, hidden) => _app.DockReplacement.Edit(s => { s.TrayShown = shown; s.TrayHidden = hidden; }));
    }

    private DockReplacementSettings Settings => _app.DockReplacement.Settings;

    private void Start()
    {
        _handle = new WindowInteropHelper(this).Handle;
        SetWindowLong(_handle, GwlExStyle, GetWindowLong(_handle, GwlExStyle) | ExNoActivate | ExToolWindow);
        HwndSource.FromHwnd(_handle)?.AddHook(Hook);
        _callbackMessage = RegisterWindowMessage("DeckIsland.DockReplacement.AppBarCallback");
        _taskbarCreated = RegisterWindowMessage("TaskbarCreated");
        ClaimPanicKey();
        Place();
        _glassTimer.Tick += (_, _) => CaptureGlass();
        ConfigureGlass();
        StartApps();
        DockSearchPanel.Listen(SearchPanelChanged);
    }

    // One bar holds the key; on the others the registration fails and is not needed. App.SyncLiveDocks asks every bar again.
    public void ClaimPanicKey()
    {
        if (_handle != IntPtr.Zero) RegisterHotKey(_handle, PanicHotkey, ModControl | ModAlt | ModShift | ModNoRepeat, VkQ);
    }

    private void Stop()
    {
        DockSearchPanel.Stop(SearchPanelChanged);
        _hideWatch.Stop();
        StopSlide();
        _glassTimer.Stop();
        StopApps();
        _preview?.Close();
        if (_handle == IntPtr.Zero) return;
        UnregisterHotKey(_handle, PanicHotkey);
        if (_registered) { var data = Data(); SHAppBarMessage(AbmRemove, ref data); _registered = _reserved = false; }
    }

    private AppBarData Data() => new() { Size = Marshal.SizeOf<AppBarData>(), Window = _handle, CallbackMessage = _callbackMessage };

    /// <summary>Whether maximized windows stop above the bar: Docked always, the other shapes with Keep room; never with Auto-hide.</summary>
    // For Settings' warnings, as Crest's: auto-hide on where this bar cannot slide away; a strip asked for that Windows did not give.
    internal bool SlideBlocked => Settings.AutoHide && _staysUp;
    // Read from the screen, not this bar's own record: the strip is kept when the screen's work area stops at the bar.
    internal bool ReserveFailed => Reserves(Settings) && WindowsHost.MonitorScreen(Monitor) is { } m
        && (Settings.Edge == DockEdge.Top ? m.Work.Top < _band.Bottom - 1 : m.Work.Bottom > _band.Top + 1);
    internal static bool Reserves(DockReplacementSettings s) => !s.AutoHide && (s.Shape == DockBarShape.Docked || s.KeepRoom);

    // After a settings change: the strip is asked for again and the bar drawn again.
    public void Apply()
    {
        ConfigureGlass();
        Place();
        // The pins or "Show apps on" may have changed: the apps are read again, and the bar drawn again either way.
        _appSignature = "";
        RefreshApps();
        if (_appSignature == "") Redraw();
    }

    // The window across the screen's edge, the bar's strip reserved with the shell when it should be.
    public void Place()
    {
        if (_handle == IntPtr.Zero) return;
        var s = Settings;
        var (bounds, _, scale) = WindowsHost.MonitorScreen(Monitor) ?? WindowsHost.PrimaryScreen();
        var screen = new PixelRect((int)bounds.Left, (int)bounds.Top, (int)bounds.Right, (int)bounds.Bottom);
        bool top = s.Edge == DockEdge.Top;
        int strip = (int)Math.Round((s.Height + DockReplacementLayout.EdgeGap(s.Shape)) * scale);
        // Registering fails when the window is still registered, as after the "taskbar recreated" Windows sends when the Dock
        // hides its taskbar: the bar is then registered still, and goes on to reserve its strip.
        if (!_registered) { var data = Data(); SHAppBarMessage(AbmNew, ref data); _registered = true; }
        var area = DockGeometry.Strip(screen, s.Edge, strip);
        if (_registered && Reserves(s))
        {
            var data = Data();
            data.Edge = top ? AbeTop : AbeBottom;
            (data.Left, data.Top, data.Right, data.Bottom) = (area.Left, area.Top, area.Right, area.Bottom);
            SHAppBarMessage(AbmQueryPos, ref data);
            area = DockGeometry.KeepHeight(new PixelRect(data.Left, data.Top, data.Right, data.Bottom), s.Edge, strip);
            (data.Left, data.Top, data.Right, data.Bottom) = (area.Left, area.Top, area.Right, area.Bottom);
            SHAppBarMessage(AbmSetPos, ref data);
            area = new PixelRect(data.Left, data.Top, data.Right, data.Bottom);
            _reserved = true;
        }
        else if (_reserved)
        {
            // Room given back: removed and registered again, which reserves nothing but keeps the full-screen notices.
            // The shell ignores the strip this window asks for again after this: App.LiveDockSettingsChanged opens new bars instead.
            var data = Data(); SHAppBarMessage(AbmRemove, ref data);
            data = Data(); _registered = SHAppBarMessage(AbmNew, ref data) != UIntPtr.Zero;
            _reserved = false;
        }
        int room = (int)Math.Round(DragRoom * scale);
        _screen = screen; _band = area;
        _windowRect = top ? area with { Bottom = area.Bottom + room } : area with { Top = area.Top - room };
        WatchAutoHide();
        Move();
    }

    private DockReplacementBar? _bar;

    public void Redraw()
    {
        if (_desktop.ActualWidth <= 0) return;
        var was = _desktop.Children.OfType<DockReplacementBar>().FirstOrDefault()?.AppPositions();
        _desktop.Children.Clear();
        var bar = new DockReplacementBar(Settings, _desktop, _scene, false,
            zones => _app.DockReplacement.Edit(s => s.SetZones(Primary, Device, zones), fromBar: true), _fit, primary: Primary, realApps: _apps, perWindow: _perWindow, tray: Tray(), status: _app.DockStatus, monitor: Device);
        _fit = bar.Fit;
        WireActions(bar);
        WireApps(bar);
        _desktop.Children.Add(bar);
        _bar = bar;
        _trayStale = false;
        // Icons that changed while the tray panel was open come in once it closes.
        bar.Panel.Closed += () => { if (_trayStale && !bar.Panel.IsOpen && ReferenceEquals(_bar, bar)) Dispatcher.BeginInvoke(Redraw); };
        if (was is not null) bar.SlideFrom(was);
    }

    internal static bool KeepsOpen(int message, IntPtr wParam) => message == 0x112 && (wParam.ToInt64() & 0xFFF0) == 0xF060; // WM_SYSCOMMAND, SC_CLOSE

    private IntPtr Hook(IntPtr window, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (ShellMessage(message, wParam, lParam)) return IntPtr.Zero;
        if (_callbackMessage != 0 && message == _callbackMessage)
        {
            switch ((int)wParam)
            {
                case AbnPosChanged: Place(); break;
                // A full-screen app covers the screen: the bar drops behind it and comes back after.
                case AbnFullscreenApp:
                    _shellFullscreen = lParam != IntPtr.Zero;
                    // Posted: moving the window here, inside Explorer's notice, brings further notices in the middle of it.
                    Dispatcher.BeginInvoke(ApplyFullscreen);
                    // Watched while Windows says full-screen, with Auto-hide off too.
                    if (_shellFullscreen && _hideWired) _hideWatch.Start();
                    break;
            }
            handled = true;
        }
        else if (_taskbarCreated != 0 && message == _taskbarCreated)
        {
            // Explorer restarted, showing its taskbar and forgetting every AppBar.
            DockTaskbar.TaskbarRecreated();
            _registered = _reserved = false; Place();
        }
        else if (message == WmEndSession && wParam != IntPtr.Zero) DockTaskbar.Restore();
        // Alt+F4 while the bar has the keyboard (Win+T, Win+B) would leave neither taskbar.
        else if (KeepsOpen(message, wParam)) handled = true;
        else if (message == WmHotkey && (int)wParam == PanicHotkey) { _app.TurnOffDock(); handled = true; }
        else if (message == WmDisplayChange) Dispatcher.BeginInvoke(_app.SyncLiveDocks, DispatcherPriority.Background);
        else if (message == WmDpiChanged) Dispatcher.BeginInvoke(Place, DispatcherPriority.Background);
        return IntPtr.Zero;
    }
}
