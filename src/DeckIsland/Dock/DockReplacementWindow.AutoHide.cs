using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Interop;
using System.Windows.Threading;
using DeckIsland.Core;
using DeckIsland.Native;

namespace DeckIsland;

// Auto-hide on the live bar (Step 10), after Crest's useAutoHide and taskbar/front.rs, following DockAutoHide's rules: a poll reads
// the window in front of this bar's screen, and the bar slides (or fades) away SlideDelay after that window comes to touch it with
// nothing holding it up, and back at once when the pointer reaches the screen's edge or something holds it again.
internal sealed partial class DockReplacementWindow
{
    private const int GwOwner = 4, GaRootOwner = 3, WsExToolWindow = 0x80, DwmCloaked = 14, DwmExtendedFrameBounds = 9;
    private const uint MonitorDefaultToNull = 0;
    private const uint SwpHideWindow = 0x80;
    private const int GwlStyle = -16, WsCaption = 0x00C00000, WsExTopmost = 0x8;
    // Crest's slide: springs.snappy (0.24 s, a small bounce).
    private const double SlideVisual = 0.24, SlideBounce = 0.12;
    private static readonly TimeSpan SlideTime = DockReplacementMotion.SpringTime(SlideVisual);

    [StructLayout(LayoutKind.Sequential)] private struct Point32 { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] private struct Rect32 { public int Left, Top, Right, Bottom; }
    private delegate bool EnumWindowsProc(IntPtr window, IntPtr param);
    [DllImport("user32.dll")] private static extern bool GetCursorPos(out Point32 point);
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern IntPtr GetWindow(IntPtr window, int command);
    [DllImport("user32.dll")] private static extern IntPtr GetAncestor(IntPtr window, int flags);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr window);
    [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr window);
    [DllImport("user32.dll")] private static extern bool IsZoomed(IntPtr window);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr window, out Rect32 rect);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr window, out int process);
    [DllImport("user32.dll")] private static extern IntPtr MonitorFromWindow(IntPtr window, uint flags);
    [DllImport("user32.dll")] private static extern IntPtr MonitorFromPoint(Point32 point, uint flags);
    [DllImport("user32.dll")] private static extern bool EnumWindows(EnumWindowsProc callback, IntPtr param);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr window, StringBuilder name, int capacity);
    [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(IntPtr window, int attribute, out Rect32 value, int size);
    [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(IntPtr window, int attribute, out int value, int size);

    // Above Background, so the glass, the weather and other drawing never hold the watch back.
    private readonly DispatcherTimer _hideWatch = new(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(16) };
    private PixelRect _screen, _band, _windowRect;
    private DockFrontSeen _seen;
    private (IntPtr Window, bool FromBar)? _firstOther;
    // How far the bar is shown (1 in place, 0 away), where it is going, and since when it has been wanting to slide.
    private double _reveal = 1, _target = 1, _slideStart;
    private DateTime _slideWanted = DateTime.MaxValue, _polled;
    // The slide is stepped once a drawn frame: the time of it played, and the last frame's.
    private bool _sliding;
    private TimeSpan _slid, _frameAt;
    private bool _hideWired, _staysUp, _slide, _aside, _asideWait;
    // Since when Windows' search panel has shown (MaxValue while it does not).
    private DateTime _searchSince = DateTime.MaxValue;
    // How often the windows are read; by the clock, as timer ticks come further apart than asked.
    private static readonly TimeSpan PollEvery = TimeSpan.FromMilliseconds(80);
    // A stalled frame stretches the slide instead of jumping to its end.
    private static readonly TimeSpan MaxStep = TimeSpan.FromMilliseconds(34);

    // Started while Auto-hide is on or Windows' search panel shows; otherwise the bar is put back where it belongs at once.
    private void WatchAutoHide()
    {
        _staysUp = StaysUp();
        if (!_hideWired) { _hideWired = true; _hideWatch.Tick += (_, _) => AutoHideTick(); }
        if (Settings.AutoHide || DockSearchPanel.IsOpen || _shellFullscreen) { if (!_hideWatch.IsEnabled) _hideWatch.Start(); return; }
        _hideWatch.Stop();
        StopSlide();
        _reveal = _target = 1; _slideWanted = DateTime.MaxValue;
        _desktop.Opacity = 1;
    }

    private void AutoHideTick()
    {
        // Away, only the edge is watched every tick, so the bar comes back at once without reading every window 60 times a second.
        var now = DateTime.UtcNow;
        if (now - _polled >= PollEvery) { _polled = now; _slide = Settings.AutoHide && ShouldSlide(); (_aside, _asideWait) = SearchCovers(); ApplyFullscreen(); }
        else if (_reveal == 0 && AtEdge()) _slide = false;
        if (!_slide) _slideWanted = DateTime.MaxValue;
        else if (_slideWanted == DateTime.MaxValue) _slideWanted = now;
        // While the search panel's cover waits out AsideDelay the bar stays where it is, as Crest's: Search counts as Start, whose
        // hold would otherwise lift it for that moment before it steps aside.
        double target = _asideWait ? _target : _aside || _slide && now - _slideWanted >= DockAutoHide.SlideDelay ? 0 : 1;
        if (target != _target)
        {
            _target = target; _slid = TimeSpan.Zero; _slideStart = _reveal;
            if (!_sliding) { _sliding = true; _frameAt = TimeSpan.Zero; CompositionTarget.Rendering += SlideStep; }
        }
        // Back in place with Auto-hide off and the search panel gone: nothing left to watch.
        if (!_sliding && _reveal == 1 && !Settings.AutoHide && !DockSearchPanel.IsOpen && !_shellFullscreen) _hideWatch.Stop();
    }

    private void SlideStep(object? sender, EventArgs e)
    {
        var at = ((RenderingEventArgs)e).RenderingTime;
        if (at == _frameAt) return;
        var step = _frameAt == TimeSpan.Zero || at - _frameAt > MaxStep ? MaxStep / 2 : at - _frameAt;
        _frameAt = at;
        _slid += step;
        double progress = Math.Clamp(_slid / SlideTime, 0, 1);
        // Never below 0, so the bar is not hidden and shown again while the spring passes its end.
        _reveal = progress >= 1 ? _target : Math.Max(0, _slideStart + (_target - _slideStart) * DockReplacementMotion.Spring(progress * SlideTime.TotalSeconds, SlideVisual, SlideBounce));
        Move();
        if (progress >= 1) StopSlide();
    }

    private void StopSlide()
    {
        if (!_sliding) return;
        _sliding = false;
        CompositionTarget.Rendering -= SlideStep;
    }

    // Windows also reports a screen as full-screen for a maximized window when no room is reserved (Chrome), and goes on saying so
    // while other windows come in front. So the bar drops only while the window in front there really is full-screen: over the whole
    // screen, and not a maximized one, which keeps its caption. Windows kept on top (a video in a corner) are passed over.
    private void ApplyFullscreen()
    {
        bool full = _shellFullscreen && Stack().FirstOrDefault(w => (GetWindowLong(w, GwlExStyle) & WsExTopmost) == 0) is var front && front != 0
            && !(IsZoomed(front) && (GetWindowLong(front, GwlStyle) & WsCaption) == WsCaption)
            && Frame(front) is { } f && f.Left <= _screen.Left && f.Top <= _screen.Top && f.Right >= _screen.Right && f.Bottom >= _screen.Bottom;
        TraceFullscreen(full);
        // The window's own flag is read too: in the run of notices round F11 it can lose "on top" with the bar not meaning it to.
        bool topmost = (GetWindowLong(_handle, GwlExStyle) & WsExTopmost) != 0;
        if (full == _fullscreen && topmost != full) return;
        _fullscreen = full; Topmost = !full;
        SetWindowPos(_handle, full ? HwndBottom : HwndTopmost, 0, 0, 0, 0, SwpNoMove | SwpNoSize | SwpNoActivate);
    }

    // TEMPORARY: what the bar decided and why, to find the monitor 2 full-screen bug. Remove once found.
    private string _traced = "";
    private void TraceFullscreen(bool full)
    {
        var w = Stack().FirstOrDefault(w => (GetWindowLong(w, GwlExStyle) & WsExTopmost) == 0);
        string line = $"mon={Monitor} shell={_shellFullscreen} was={_fullscreen} full={full} topmost={(GetWindowLong(_handle, GwlExStyle) & WsExTopmost) != 0} " +
            $"reveal={_reveal:0.##} screen={_screen.Left},{_screen.Top},{_screen.Right},{_screen.Bottom} front={(w == 0 ? "none" : ClassOf(w) + " pid=" + ProcessOf(w) + " zoom=" + IsZoomed(w) + " style=" + GetWindowLong(w, GwlStyle).ToString("X8") + " frame=" + Frame(w))}";
        var key = line[..line.IndexOf(" reveal=", StringComparison.Ordinal)] + line[line.IndexOf(" front=", StringComparison.Ordinal)..];
        if (key == _traced) return;
        _traced = key;
        try { System.IO.File.AppendAllText(System.IO.Path.Combine(Core.Showcase.DataFolder, "dock-fullscreen.log"), $"{DateTime.Now:HH:mm:ss.fff} {line}{Environment.NewLine}"); }
        catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException) { }
    }

    // Windows' search panel showed or went (Crest's taskbar/search.rs): the bars it covers step aside whatever Auto-hide says,
    // and come back at once when it goes.
    private void SearchPanelChanged()
    {
        _searchSince = DockSearchPanel.IsOpen ? DateTime.UtcNow : DateTime.MaxValue;
        if (!DockSearchPanel.IsOpen) _aside = _asideWait = false;
        // Read at the next tick, before Search's hold can lift the bar.
        _polled = default;
        if (_hideWired && !_hideWatch.IsEnabled) _hideWatch.Start();
    }

    // Whether the search panel steps this bar aside, and whether it covers the bar but still waits out AsideDelay.
    private (bool Aside, bool Waiting) SearchCovers()
    {
        if (!DockSearchPanel.IsOpen) return (false, false);
        var panel = DockSearchPanel.Rect;
        bool start = DockSearchPanel.StartShows();
        bool aside = DockAutoHide.Aside(panel, _band, start, DateTime.UtcNow - _searchSince);
        return (aside, !aside && !start && DockAutoHide.Touches(panel, _band));
    }

    private bool AtEdge()
    {
        GetCursorPos(out var cursor);
        if (MonitorFromPoint(cursor, MonitorDefaultToNull) != Monitor) return false;
        return Settings.Edge == DockEdge.Top ? cursor.Y < _screen.Top + DockAutoHide.Strip : cursor.Y >= _screen.Bottom - DockAutoHide.Strip;
    }

    private bool ShouldSlide()
    {
        var s = Settings;
        GetCursorPos(out var cursor);
        var pointerMonitor = MonitorFromPoint(cursor, MonitorDefaultToNull);
        bool onScreen = pointerMonitor == Monitor;
        bool top = s.Edge == DockEdge.Top;
        bool atEdge = onScreen && (top ? cursor.Y < _screen.Top + DockAutoHide.Strip : cursor.Y >= _screen.Bottom - DockAutoHide.Strip);
        bool pointer = atEdge || (_reveal > 0 && Contains(_band, cursor));

        var foreground = GetForegroundWindow();
        var front = Classify(foreground);
        _seen = _seen.Next(front, pointerMonitor);
        var stack = Stack();
        nint? listed = _seen.Front is DockFront.Listed l ? l.Window : null;
        bool listedHere = listed is { } w && MonitorFromWindow(w, MonitorDefaultToNull) == Monitor;
        var ahead = DockAutoHide.Front(_seen.Front, listedHere, _seen.DesktopOn == Monitor, stack);
        var frame = DockAutoHide.SlideFrame(s.AlwaysHide, _screen, ahead is { } a ? Frame(a) : null);

        // A window in front without a button: Win+X, the calendar, a tray menu hold the bar, the app in front's own menu does not.
        bool other = front is DockFront.Other && foreground != IntPtr.Zero;
        bool own = other && ProcessOf(foreground) == Environment.ProcessId;
        bool fromBar = FromBarAtFirst(other ? foreground : IntPtr.Zero, pointer);
        bool sameApp = other && listed is { } app && ProcessOf(app) == ProcessOf(foreground);
        bool held = BrieflyHeld || DockAutoHide.Held(StartOpen(foreground), DockAutoHide.HoldsOther(other, sameApp, fromBar), own);
        // Its own menus, panels and a drag hold it as Crest's open menus do.
        bool open = Mouse.Captured is not null || _preview is { IsVisible: true } || PresentationSource.CurrentSources.OfType<HwndSource>()
            .Any(p => p.RootVisual?.GetType().Name == "PopupRoot" && IsWindowVisible(p.Handle));

        bool covered = !_staysUp && DockAutoHide.Touches(frame, _band) && DockAutoHide.MaySlide(s.AutoHideOnlyOnActiveScreen, _seen.Front, listedHere);
        return DockAutoHide.Slides(true, covered, pointer, open, AppsAskAttention, held);
    }

    // The window where it belongs, part of the way off the screen while it slides (or faded), hidden once all the way out.
    private void Move()
    {
        if (_handle == IntPtr.Zero) return;
        var after = _fullscreen ? HwndBottom : HwndTopmost;
        if (_reveal <= 0) { SetWindowPos(_handle, after, 0, 0, 0, 0, SwpNoMove | SwpNoSize | SwpNoActivate | SwpHideWindow); return; }
        bool fade = Settings.HideMotion == DockHideMotion.Fade;
        _desktop.Opacity = fade ? _reveal : 1;
        bool top = Settings.Edge == DockEdge.Top;
        int away = fade ? 0 : (int)Math.Round((1 - _reveal) * (top ? _band.Bottom - _screen.Top : _screen.Bottom - _band.Top));
        SetWindowPos(_handle, after, _windowRect.Left, _windowRect.Top + (top ? -away : away), _windowRect.Width, _windowRect.Height, SwpNoActivate | SwpShowWindow);
    }

    // Where the pointer could not bring the bar back (a band below it, a monitor beyond its edge), it never slides.
    private bool StaysUp()
    {
        bool top = Settings.Edge == DockEdge.Top;
        PixelRect F(PixelRect r) => DockAutoHide.Flip(top, r);
        var all = Native.Displays.Current().Select(d => F(new PixelRect((int)d.Bounds.Left, (int)d.Bounds.Top, (int)d.Bounds.Right, (int)d.Bounds.Bottom))).ToList();
        if (WindowsHost.MonitorScreen(Monitor) is not { } screen) return false;
        var work = new PixelRect((int)screen.Work.Left, (int)screen.Work.Top, (int)screen.Work.Right, (int)screen.Work.Bottom);
        return DockAutoHide.StaysUp(F(_screen), DockAutoHide.OwnBandOff(F(work), _reserved ? [F(_band)] : []), all);
    }

    private bool FromBarAtFirst(IntPtr now, bool pointerOnBar)
    {
        if (now == IntPtr.Zero) { _firstOther = null; return false; }
        if (_firstOther is { } first && first.Window == now) return first.FromBar;
        _firstOther = (now, pointerOnBar);
        return pointerOnBar;
    }

    private static DockFront Classify(IntPtr window)
    {
        if (window == IntPtr.Zero) return new DockFront.Other();
        if (ClassOf(window) is "Progman" or "WorkerW") return new DockFront.Desktop();
        if (Listable(window)) return new DockFront.Listed(window);
        // A dialog stands for the app that has the button.
        var owner = GetAncestor(window, GaRootOwner);
        return Listable(owner) ? new DockFront.Listed(owner) : new DockFront.Other();
    }

    // A window Windows' taskbar would give a button: visible, unowned, not a tool window, not cloaked.
    internal static bool Listable(IntPtr window)
    {
        if (window == IntPtr.Zero || !IsWindowVisible(window) || GetWindow(window, GwOwner) != IntPtr.Zero) return false;
        if ((GetWindowLong(window, GwlExStyle) & WsExToolWindow) != 0) return false;
        if (ProcessOf(window) == Environment.ProcessId) return false;
        return DwmGetWindowAttribute(window, DwmCloaked, out int cloaked, sizeof(int)) != 0 || cloaked == 0;
    }

    // This screen's windows with a button, not minimized, front to back.
    private List<nint> Stack()
    {
        var found = new List<nint>();
        EnumWindows((window, _) =>
        {
            if (Listable(window) && !IsIconic(window) && MonitorFromWindow(window, MonitorDefaultToNull) == Monitor) found.Add(window);
            return true;
        }, IntPtr.Zero);
        return found;
    }

    private static PixelRect? Frame(nint window)
    {
        if (DwmGetWindowAttribute(window, DwmExtendedFrameBounds, out Rect32 r, Marshal.SizeOf<Rect32>()) != 0 && !GetWindowRect(window, out r)) return null;
        return new PixelRect(r.Left, r.Top, r.Right, r.Bottom);
    }

    // Start (and Search, the same host on recent builds) is in front.
    private static bool StartOpen(IntPtr window)
    {
        if (window == IntPtr.Zero || ClassOf(window) != "Windows.UI.Core.CoreWindow") return false;
        try { using var process = Process.GetProcessById(ProcessOf(window)); return process.ProcessName is "StartMenuExperienceHost" or "SearchHost" or "SearchApp"; }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException) { return false; }
    }

    private static int ProcessOf(IntPtr window) { GetWindowThreadProcessId(window, out int process); return process; }

    private static string ClassOf(IntPtr window)
    {
        var name = new StringBuilder(64); GetClassName(window, name, name.Capacity);
        return name.ToString();
    }

    private static bool Contains(PixelRect r, Point32 p) => p.X >= r.Left && p.X < r.Right && p.Y >= r.Top && p.Y < r.Bottom;
}
