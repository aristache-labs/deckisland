using System.Runtime.InteropServices;
using DeckIsland.Core;
using ManagedShell.WindowsTray;

namespace DeckIsland;

// The system tray's icons for DeckIsland Dock's Tray widget, gathered by ManagedShell (as RetroBar does): a tray host of its own
// takes the icons apps add with Shell_NotifyIcon, reads the ones Explorer already holds, and forwards everything else to Explorer.
// It runs only while a dock shows the Tray widget, since it puts a Shell_TrayWnd of its own in this process.
public partial class App
{
    private TrayService? _trayService;
    private NotificationArea? _dockTray;

    // Null while no Tray widget is on the dock, or when the tray host could not start.
    internal NotificationArea? DockTray => _dockTray is { IsFailed: false } tray ? tray : null;

    // A bar with the notification area in a zone (Step 19).
    private bool DockWantsTray => (_liveDocks.Count > 0 && DockReplacement.Settings.Zones is var z && z.Left.Concat(z.Center).Concat(z.Right).Contains("tray"));

    /// <summary>The tray's icons came, went or changed (a picture, a tip): the new Dock's bars draw their tray again.</summary>
    internal event Action? DockTrayChanged;
    private System.Windows.Threading.DispatcherTimer? _trayEmit;

    // Changes come in bursts (an app adding then modifying its icon): the bars hear them once, 250 ms after the last, as Crest's EMIT_MS.
    private void TrayChanged()
    {
        _trayEmit ??= new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        _trayEmit.Tick -= EmitTray;
        _trayEmit.Tick += EmitTray;
        _trayEmit.Stop();
        _trayEmit.Start();
    }

    private void EmitTray(object? sender, EventArgs e) { _trayEmit!.Stop(); DockTrayChanged?.Invoke(); }

    private void WatchTray(NotificationArea tray)
    {
        if (tray.TrayIcons is System.Collections.Specialized.INotifyCollectionChanged icons)
            icons.CollectionChanged += (_, e) =>
            {
                foreach (var icon in e.NewItems?.OfType<System.ComponentModel.INotifyPropertyChanged>() ?? []) icon.PropertyChanged += (_, _) => TrayChanged();
                TrayChanged();
            };
        foreach (var icon in tray.TrayIcons.OfType<System.ComponentModel.INotifyPropertyChanged>()) icon.PropertyChanged += (_, _) => TrayChanged();
    }

    private void ApplyDockTray()
    {
        if (DockWantsTray && _dockTray is null)
        {
            _trayService = new TrayService();
            _dockTray = new NotificationArea(NotificationArea.DEFAULT_PINNED, _trayService, new ExplorerTrayService());
            _dockTray.Initialize();
            if (_dockTray.IsFailed) _recordCrash?.Invoke(new InvalidOperationException("The dock's tray host could not start."));
            else WatchTray(_dockTray);
            TrayChanged();
        }
        else if (!DockWantsTray && _dockTray is not null)
        {
            StopTaskband();
            _dockTray.Dispose();
            _dockTray = null; _trayService = null;
        }
        // The taskband service runs with the tray host while a new Dock's bar runs.
        if (_dockTray is { IsFailed: false } && _liveDocks.Count > 0) StartTaskband();
        else StopTaskband();
    }

    // The progress and overlay icons apps report to the taskbar (Step 19). An app's ITaskbarList3 reads the TaskbandHWND property of
    // the first Shell_TrayWnd, which is the tray host's while it runs: StartTaskband points it at ManagedShell's task service, which keeps
    // each window's progress and overlay. Only for the new Dock's bars, and only while the tray host runs, as Crest's spy carries it.
    private ManagedShell.WindowsTasks.TasksService? _taskbandService;
    private ManagedShell.WindowsTasks.Tasks? _taskband;

    /// <summary>Some window's progress or overlay icon changed: the new Dock's bars draw their apps again.</summary>
    internal event Action? DockDecorChanged;

    private void StartTaskband()
    {
        if (_liveDocks.Count == 0) return;
        if (_taskband is not null) { StartExplorerOps(); return; }
        try
        {
            // ManagedShell's task service registers its dependency properties when made, so a second one in the same run throws:
            // the one made first is kept for the whole run and taken up again.
            _taskbandService ??= new ManagedShell.WindowsTasks.TasksService();
            _taskband = new ManagedShell.WindowsTasks.Tasks(_taskbandService);
            _taskband.Initialize(false);
            // The first Shell_TrayWnd's TaskbandHWND must name the task service's hook window, which handles ITaskbarList3's
            // progress and overlays; ManagedShell only sets it when it runs as the shell, so the internal call is made here.
            const System.Reflection.BindingFlags Hidden = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
            var tasks = typeof(ManagedShell.WindowsTasks.TasksService);
            if (tasks.GetField("_HookWin", Hidden)?.GetValue(_taskbandService) is System.Windows.Forms.NativeWindow hook)
                tasks.GetMethod("setTaskbarListHwnd", Hidden)?.Invoke(_taskbandService, [hook.Handle]);
            if (_taskband.GroupedWindows.SourceCollection is System.Collections.Specialized.INotifyCollectionChanged windows)
                windows.CollectionChanged += (_, e) =>
                {
                    foreach (var w in e.NewItems?.OfType<ManagedShell.WindowsTasks.ApplicationWindow>() ?? []) w.PropertyChanged += DecorChanged;
                };
            foreach (var w in TaskbandWindows()) w.PropertyChanged += DecorChanged;
            StartExplorerOps();
        }
        catch (Exception ex) when (ex is InvalidOperationException or ArgumentException or System.ComponentModel.Win32Exception or COMException)
        {
            // Without it the bars simply show no progress.
            _recordCrash?.Invoke(ex);
            StopTaskband();
        }
    }

    private void DecorChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName is not ("ProgressState" or "ProgressValue" or "OverlayIcon" or "OverlayIconDescription")) return;
        if (e.PropertyName == "ProgressValue" && sender is ManagedShell.WindowsTasks.ApplicationWindow w)
        {
            _valueReported[w.Handle] = DateTime.UtcNow;
            // Once the reports stop, the value-only progress lapses and the bars draw again without it.
            _valueLapse ??= new System.Windows.Threading.DispatcherTimer(DockReplacementDecor.ValueOnlyLasts, System.Windows.Threading.DispatcherPriority.Background,
                (_, _) => { _valueLapse!.Stop(); DockDecorChanged?.Invoke(); }, Dispatcher);
            _valueLapse.Stop(); _valueLapse.Start();
        }
        DockDecorChanged?.Invoke();
    }

    // When each window last reported a progress value; ManagedShell keeps a value-only report (Chrome's) as TBPF_NOPROGRESS.
    private readonly Dictionary<IntPtr, DateTime> _valueReported = [];
    private System.Windows.Threading.DispatcherTimer? _valueLapse;

    private List<ManagedShell.WindowsTasks.ApplicationWindow> TaskbandWindows() =>
        _taskband?.GroupedWindows.SourceCollection.OfType<ManagedShell.WindowsTasks.ApplicationWindow>().ToList() ?? [];

    private void StopTaskband()
    {
        StopExplorerOps();
        // ManagedShell's task list cannot be made twice in a run (StartTaskband), so it is kept until DeckIsland exits.
        if (!Exiting) return;
        _taskband?.Dispose(); _taskband = null; _taskbandService = null;
    }

    /// <summary>Each window's progress and overlay, by handle, with the overlays' pictures.</summary>
    internal (IReadOnlyDictionary<long, DockDecor> Decor, IReadOnlyDictionary<long, (System.Windows.Media.ImageSource Icon, string Tip)> Overlays) DockDecor()
    {
        var decor = new Dictionary<long, DockDecor>();
        var overlays = new Dictionary<long, (System.Windows.Media.ImageSource, string)>();
        foreach (var w in TaskbandWindows())
        {
            bool recent = _valueReported.TryGetValue(w.Handle, out var at) && DateTime.UtcNow - at < DockReplacementDecor.ValueOnlyLasts;
            var progress = DockReplacementDecor.Progress((int)w.ProgressState, w.ProgressValue, recent);
            bool overlay = w.OverlayIcon is not null;
            if (progress is null && !overlay) continue;
            long handle = w.Handle;
            decor[handle] = new DockDecor(handle, progress, overlay, w.OverlayIconDescription ?? "");
            if (overlay) overlays[handle] = (w.OverlayIcon!, w.OverlayIconDescription ?? "");
        }
        foreach (var (handle, progress) in _explorerOps.Current)
            decor[handle] = decor.TryGetValue(handle, out var d) ? d with { Progress = progress } : new DockDecor(handle, progress, false, "");
        return (decor, overlays);
    }
}
