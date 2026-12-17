using DeckIsland.Core;

// Crest's autoHide.test.ts and taskbar/front.rs tests, case for case where they are pure.
internal static class DockAutoHideTests
{
    private static PixelRect R(int l, int t, int r, int b) => new(l, t, r, b);
    private static PixelRect Box(int x, int y, int w, int h) => new(x, y, x + w, y + h);

    public static void Run(Action<string, bool> check)
    {
        void Is(string name, bool ok) => check("Dock auto-hide: " + name, ok);
        var band = Box(4, 556, 1912, 76);
        Is("no window, no touch", !DockAutoHide.Touches(null, band));
        Is("maximized touches", DockAutoHide.Touches(Box(0, 0, 1920, 632), band));
        Is("edges meeting do not touch", !DockAutoHide.Touches(Box(0, 0, 1920, 556), band));
        Is("one pixel in touches", DockAutoHide.Touches(Box(0, 0, 1920, 557), band));
        var panel = Box(600, 100, 720, 520);
        Is("search panel over the bar steps it aside after 80 ms", DockAutoHide.Aside(panel, band, false, TimeSpan.FromMilliseconds(80)));
        Is("search panel waits out the 80 ms", !DockAutoHide.Aside(panel, band, false, TimeSpan.FromMilliseconds(79)));
        Is("Start in that window keeps the bar up", !DockAutoHide.Aside(panel, band, true, TimeSpan.FromSeconds(1)));
        Is("search panel clear of the bar leaves it", !DockAutoHide.Aside(Box(600, 100, 720, 456), band, false, TimeSpan.FromSeconds(1)));
        Is("no search panel, no step aside", !DockAutoHide.Aside(null, band, false, TimeSpan.FromSeconds(1)));
        Is("beside does not touch", !DockAutoHide.Touches(Box(1916, 300, 400, 400), band));

        Is("slides when nothing holds", DockAutoHide.Slides(true, true, false, false, false, false));
        Is("pointer holds", !DockAutoHide.Slides(true, true, true, false, false, false));
        Is("menu holds", !DockAutoHide.Slides(true, true, false, true, false, false));
        Is("attention holds", !DockAutoHide.Slides(true, true, false, false, true, false));
        Is("Windows surface holds", !DockAutoHide.Slides(true, true, false, false, false, true));
        Is("off never slides", !DockAutoHide.Slides(false, true, false, false, false, false));
        Is("uncovered never slides", !DockAutoHide.Slides(true, false, false, false, false, false));

        nint[] stack = [7, 8];
        Is("front: app here", DockAutoHide.Front(new DockFront.Listed(5), true, false, stack) == 5);
        Is("front: app elsewhere", DockAutoHide.Front(new DockFront.Listed(5), false, true, stack) == 7);
        Is("front: desktop here", DockAutoHide.Front(new DockFront.Desktop(), true, true, stack) is null);
        Is("front: desktop elsewhere", DockAutoHide.Front(new DockFront.Desktop(), false, false, stack) == 7);
        Is("front: other", DockAutoHide.Front(new DockFront.Other(), true, true, stack) == 7);
        Is("front: nothing", DockAutoHide.Front(new DockFront.Other(), true, true, []) is null);

        var app = default(DockFrontSeen).Next(new DockFront.Listed(5), 1);
        Is("seen: Start keeps the app", app.Next(new DockFront.Other(), 2) == app);
        var desktop = app.Next(new DockFront.Desktop(), 1);
        Is("seen: desktop on m1", desktop == new DockFrontSeen(new DockFront.Desktop(), 1));
        Is("seen: pointer moves, still m1", desktop.Next(new DockFront.Desktop(), 2) == desktop);
        Is("seen: Start after desktop", desktop.Next(new DockFront.Other(), 2) == desktop);
        Is("seen: app then desktop from m2", desktop.Next(new DockFront.Listed(5), 1).Next(new DockFront.Desktop(), 2).DesktopOn == 2);
        Is("seen: nothing before", default(DockFrontSeen).Next(new DockFront.Other(), 1) == default);

        Is("full screen hides", DockAutoHide.HidesOverFullScreen(true, null, 1, false));
        Is("Start brings it up", !DockAutoHide.HidesOverFullScreen(true, 1, 1, false));
        Is("Start elsewhere", DockAutoHide.HidesOverFullScreen(true, 2, 1, false));
        Is("not full", !DockAutoHide.HidesOverFullScreen(false, null, 1, false));
        Is("kept while used", !DockAutoHide.HidesOverFullScreen(true, null, 1, true));
        Is("hidden is not kept", !DockAutoHide.Kept(false, true, false));
        Is("kept by pointer or own window", DockAutoHide.Kept(true, true, false) && DockAutoHide.Kept(true, false, true));
        Is("left alone hides", !DockAutoHide.Kept(true, false, false));

        Is("active only off: any", DockAutoHide.MaySlide(false, new DockFront.Listed(5), false) && DockAutoHide.MaySlide(false, new DockFront.Desktop(), false));
        Is("active only: app's screen", DockAutoHide.MaySlide(true, new DockFront.Listed(5), true));
        Is("active only: other screen", !DockAutoHide.MaySlide(true, new DockFront.Listed(5), false));
        Is("active only: desktop", !DockAutoHide.MaySlide(true, new DockFront.Desktop(), true));
        Is("active only: other", !DockAutoHide.MaySlide(true, new DockFront.Other(), true));

        Is("held: Start", DockAutoHide.Held(true, false, false));
        Is("held: Windows menu", DockAutoHide.Held(false, true, false));
        Is("held: not own window", !DockAutoHide.Held(false, true, true));
        Is("held: nothing", !DockAutoHide.Held(false, false, false));
        Is("app's own menu", !DockAutoHide.HoldsOther(true, true, false));
        Is("app's tray menu from bar", DockAutoHide.HoldsOther(true, true, true));
        Is("other process menu", DockAutoHide.HoldsOther(true, false, false));
        Is("no menu", !DockAutoHide.HoldsOther(false, false, true));

        var monitor = R(0, 0, 1920, 1080); var window = R(400, 200, 1200, 700);
        Is("always: monitor", DockAutoHide.SlideFrame(true, monitor, window) == monitor && DockAutoHide.SlideFrame(true, monitor, null) == monitor);
        Is("not always: window", DockAutoHide.SlideFrame(false, monitor, window) == window && DockAutoHide.SlideFrame(false, monitor, null) is null);

        var (topM, laptop) = (R(0, -1080, 1920, 0), R(320, 0, 1760, 900));
        Is("below: external above laptop", DockAutoHide.Below(topM, [topM, laptop]));
        Is("below: laptop", !DockAutoHide.Below(laptop, [topM, laptop]));
        Is("below: side by side", !DockAutoHide.Below(monitor, [monitor, R(1920, 0, 3840, 1080)]));
        Is("below: past its edge", !DockAutoHide.Below(topM, [topM, R(1920, 0, 2560, 900)]));
        Is("stays up: free", !DockAutoHide.StaysUp(monitor, monitor, [monitor]));
        Is("stays up: left appbar", !DockAutoHide.StaysUp(monitor, R(64, 0, 1920, 1080), [monitor]));
        Is("stays up: band at bottom", DockAutoHide.StaysUp(monitor, R(0, 0, 1920, 1032), [monitor]));
        Is("stays up: monitor below", DockAutoHide.StaysUp(topM, topM, [topM, laptop]));
        var own = R(0, 1036, 1920, 1080);
        Is("own band off", DockAutoHide.OwnBandOff(R(0, 0, 1920, 1036), [own]) == monitor);
        Is("other band below counts", DockAutoHide.StaysUp(monitor, DockAutoHide.OwnBandOff(R(0, 0, 1920, 992), [R(0, 992, 1920, 1036)]), [monitor]));
        Is("another monitor's strip", DockAutoHide.OwnBandOff(R(0, 0, 1920, 1036), [R(1920, 1036, 3840, 1080)]) == R(0, 0, 1920, 1036));
        PixelRect F(PixelRect r) => DockAutoHide.Flip(true, r);
        Is("flip: monitor above laptop's top bar", DockAutoHide.StaysUp(F(laptop), F(laptop), [F(topM), F(laptop)]));
        Is("flip: top monitor", !DockAutoHide.StaysUp(F(topM), F(topM), [F(topM), F(laptop)]));
        Is("flip: band at top", DockAutoHide.StaysUp(F(monitor), F(R(0, 48, 1920, 1080)), [F(monitor)]));
        Is("flip: band at bottom", !DockAutoHide.StaysUp(F(monitor), F(R(0, 0, 1920, 1032)), [F(monitor)]));
        Is("flip: own top strip", DockAutoHide.OwnBandOff(F(R(0, 44, 1920, 1080)), [F(R(0, 0, 1920, 44))]) == F(monitor));
        Is("no flip", DockAutoHide.Flip(false, monitor) == monitor);
    }
}
