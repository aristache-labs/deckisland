namespace DeckIsland.Core;

// The rules of the replacement Dock's Auto-hide, after Crest's autoHide.ts and taskbar/front.rs: when a bar slides off its screen,
// what holds it up, and where it never slides. Pure, so they are tested without a screen; DockReplacementWindow follows them.

/// <summary>The foreground window as the rules see it: the desktop, a window with a taskbar button (or the app whose dialog it is), or
/// anything else (Start, a shell flyout, a menu, DeckIsland's own windows).</summary>
public abstract record DockFront
{
    public sealed record Desktop : DockFront;
    public sealed record Listed(nint Window) : DockFront;
    public sealed record Other : DockFront;
}

/// <summary>What is kept between polls: the last foreground that was not Other, and the monitor the pointer was on when the desktop came to the front.</summary>
public readonly record struct DockFrontSeen(DockFront? Front, nint? DesktopOn)
{
    public DockFrontSeen Next(DockFront now, nint? pointer) => now switch
    {
        DockFront.Other => this,
        DockFront.Desktop when Front is DockFront.Desktop => this,
        DockFront.Desktop => new(now, pointer),
        _ => new(now, null),
    };
}

public static class DockAutoHide
{
    /// <summary>The strip along the screen's edge that brings a slid-away bar back, in pixels.</summary>
    public const int Strip = 2;
    /// <summary>The wait before a bar slides away: a pointer that just left, or a window passing over it, does not send it down.</summary>
    public static readonly TimeSpan SlideDelay = TimeSpan.FromMilliseconds(300);
    /// <summary>How long a click on Start or the clock holds the bar up while Windows' surface comes to the front.</summary>
    public static readonly TimeSpan BriefHold = TimeSpan.FromMilliseconds(800);
    /// <summary>How long Windows' search panel must cover the bar before it steps aside.</summary>
    public static readonly TimeSpan AsideDelay = TimeSpan.FromMilliseconds(80);

    /// <summary>The window in front overlaps the bar by at least a pixel; edges that only meet do not touch.</summary>
    public static bool Touches(PixelRect? front, PixelRect band) =>
        front is { } f && f.Left < band.Right && band.Left < f.Right && f.Top < band.Bottom && band.Top < f.Bottom;

    /// <summary>Whatever Auto-hide says, the bar steps aside once Windows' search panel has covered it for AsideDelay, the pointer
    /// included; not while Start shows, which is the same window on recent builds and brings the bar up as Windows' own taskbar.</summary>
    public static bool Aside(PixelRect? panel, PixelRect band, bool startShows, TimeSpan coveredFor) =>
        Touches(panel, band) && !startShows && coveredFor >= AsideDelay;

    /// <summary>Auto-hide on and the window in front touching the bar, with neither the pointer, an open menu, an app asking for
    /// attention nor one of Windows' own surfaces holding it up.</summary>
    public static bool Slides(bool on, bool covered, bool pointer, bool open, bool attention, bool held) =>
        on && covered && !pointer && !open && !attention && !held;

    /// <summary>The window in front of a monitor: the app when it is on this monitor; none on the monitor where the desktop came to
    /// the front; otherwise the first of this monitor's windows with a button, front to back.</summary>
    public static nint? Front(DockFront? front, bool frontHere, bool desktopHere, IReadOnlyList<nint> stack) => front switch
    {
        DockFront.Listed l when frontHere => l.Window,
        DockFront.Desktop when desktopHere => null,
        _ => stack.Count > 0 ? stack[0] : null,
    };

    /// <summary>"Only on the screen in use": only the bar of the monitor where the app in front is may slide.</summary>
    public static bool MaySlide(bool activeOnly, DockFront? front, bool listedHere) => !activeOnly || front is DockFront.Listed && listedHere;

    /// <summary>Start, or a window in front with no button that is not DeckIsland's (Win+X, the calendar, a tray menu), holds the bars up.</summary>
    public static bool Held(bool startOpen, bool other, bool own) => startOpen || other && !own;

    /// <summary>A window with no button holds the bars, unless it is the app in front's own context menu not opened from a bar.</summary>
    public static bool HoldsOther(bool other, bool sameApp, bool fromBar) => other && (!sameApp || fromBar);

    /// <summary>Always hide: the monitor stands in for the window in front, so it always touches the bar.</summary>
    public static PixelRect? SlideFrame(bool always, PixelRect monitor, PixelRect? window) => always ? monitor : window;

    /// <summary>A bar hides over a full-screen app on its monitor, except while Start shows there or while it is being used.</summary>
    public static bool HidesOverFullScreen(bool full, nint? startOn, nint monitor, bool kept) => full && startOn != monitor && !kept;

    /// <summary>A bar up over a full-screen app stays while the pointer is on it or one of DeckIsland's windows is in front.</summary>
    public static bool Kept(bool up, bool pointerOn, bool ownFront) => up && (pointerOn || ownFront);

    /// <summary>Another monitor shares part of this one's bottom edge, where the pointer passes on instead of stopping.</summary>
    public static bool Below(PixelRect monitor, IEnumerable<PixelRect> all) =>
        all.Any(o => o.Top == monitor.Bottom && o.Left < monitor.Right && o.Right > monitor.Left);

    /// <summary>The pointer could not bring the bar back here, so it never slides: the work area ends above the bottom edge, or a monitor is below.</summary>
    public static bool StaysUp(PixelRect monitor, PixelRect work, IEnumerable<PixelRect> all) => work.Bottom < monitor.Bottom || Below(monitor, all);

    /// <summary>The work area with the Dock's own reserved strip given back.</summary>
    public static PixelRect OwnBandOff(PixelRect work, IEnumerable<PixelRect> strips) =>
        strips.FirstOrDefault(s => s.Top == work.Bottom && s.Left < work.Right && s.Right > work.Left) is var s && s != default ? work with { Bottom = s.Bottom } : work;

    /// <summary>Mirrored top to bottom for a top bar, so the bottom edge's rules read its top edge.</summary>
    public static PixelRect Flip(bool top, PixelRect r) => top ? r with { Top = -r.Bottom, Bottom = -r.Top } : r;
}
