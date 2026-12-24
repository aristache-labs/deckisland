namespace DeckIsland.Core;

public enum DockKeyMods { Plain, Shift, Ctrl, CtrlShift, Alt }
public enum DockKeyAction { None, Click, NewInstance, NewInstanceAdmin, Activate, Menu }

// The bar's motion and keys, after Crest's look.ts (magnify), model.ts (numberKey, cycleKey, barArrow), folderModel.ts (pinOver)
// and genie/motion.rs (a window going into its button). Pure.
public static class DockReplacementMotion
{
    /// <summary>How much the icon under the pointer grows, as a dock's.</summary>
    public const double Magnify = 1.5;
    /// <summary>A minimize or restore from the bar plays this long.</summary>
    public static readonly TimeSpan GenieTime = TimeSpan.FromMilliseconds(420);
    /// <summary>How long a pinned app dragged over another rests there before a drop makes a folder.</summary>
    public static readonly TimeSpan FolderRest = TimeSpan.FromMilliseconds(500);

    /// <summary>An icon's scale with the pointer <paramref name="d"/> from its centre, <paramref name="unit"/> the pitch between
    /// buttons: Magnify right under it, about 1.33 one place away, 1 from two and a half on (and off the bar).</summary>
    public static double Scale(double d, double unit, int size = DefaultMagnifySize, int reach = DefaultMagnifyReach)
    {
        double r = (Math.Clamp(reach, MinMagnifyReach, MaxMagnifyReach) + 0.5) * unit;
        if (!(Math.Abs(d) < r)) return 1;
        double c = Math.Cos(Math.PI / 2 * (Math.Abs(d) / r));
        return 1 + (Math.Clamp(size, MinMagnifySize, MaxMagnifySize) / 100.0 - 1) * c * c;
    }

    public const int DefaultMagnifySize = 150, MinMagnifySize = 120, MaxMagnifySize = 200;
    public const int DefaultMagnifyReach = 2, MinMagnifyReach = 1, MaxMagnifyReach = 4;

    /// <summary>The spring the icons follow the pointer with: Snappy is Crest's; Smooth slower without a bounce; Bouncy overshoots.</summary>
    public static (double Visual, double Bounce) MagnifySpring(DockMagnifyFeel feel) => feel switch
    {
        DockMagnifyFeel.Smooth => (0.36, 0),
        DockMagnifyFeel.Bouncy => (0.32, 0.35),
        _ => (0.24, 0.12),
    };

    /// <summary>What Win+n does to its button: what a click with the same keys does; Alt opens the app's menu. Ctrl goes to the
    /// window after the one in front (a plain click without windows).</summary>
    public static (DockKeyAction Action, long Window) NumberKey(DockApp? app, DockKeyMods mods, long active)
    {
        if (app is null) return (DockKeyAction.None, 0);
        if (mods == DockKeyMods.Alt) return (DockKeyAction.Menu, 0);
        if (mods == DockKeyMods.Shift) return (DockKeyAction.NewInstance, 0);
        if (mods == DockKeyMods.CtrlShift) return (DockKeyAction.NewInstanceAdmin, 0);
        if (mods == DockKeyMods.Ctrl && app.Windows.Count > 0)
        {
            int at = app.Windows.ToList().FindIndex(w => w.Handle == active);
            return (DockKeyAction.Activate, app.Windows[(at + 1) % app.Windows.Count].Handle);
        }
        return (DockKeyAction.Click, 0);
    }

    /// <summary>Win+T among <paramref name="count"/> buttons from <paramref name="at"/> (-1: none focused): the first (by 1) or the last (by -1), then round.</summary>
    public static int CycleKey(int at, int count, int by) => at < 0 ? (by > 0 ? 0 : count - 1) : ((at + by) % count + count) % count;

    /// <summary>The bar's arrows: back or on one, Home and End to the ends, no wrap; null for any other key or no buttons.</summary>
    public static int? BarArrow(string key, int at, int count)
    {
        if (count <= 0) return null;
        if (key == "Home") return 0;
        if (key == "End") return count - 1;
        int by = key is "Left" or "Up" ? -1 : key is "Right" or "Down" ? 1 : 0;
        return by == 0 ? null : Math.Clamp(at + by, 0, count - 1);
    }

    /// <summary>The place (a key) whose middle half holds x, never the dragged one's own; null for a folder dragged, which never goes into another.</summary>
    public static string? PinOver(IReadOnlyList<(string Id, double X, double W)> slots, string id, double x)
    {
        if (id.StartsWith(DockReplacementFolders.KeyPrefix, StringComparison.Ordinal)) return null;
        var s = slots.FirstOrDefault(s => x >= s.X + s.W / 4 && x <= s.X + 3 * s.W / 4);
        return s.Id is not null && s.Id != id ? s.Id : null;
    }

    /// <summary>A strip of a window's copy going into its button at progress <paramref name="t"/> (0: the window, 1: the button),
    /// <paramref name="v"/> the strip's place from the window's top (0) to its edge by the bar (1): the edge narrows first and the
    /// rest follows, while the whole slides toward the button. A restore plays it backwards.</summary>
    public static (double Left, double Right, double Top) Genie(double t, double v, (double L, double T, double R, double B) window, (double L, double T, double R, double B) button)
    {
        t = Math.Clamp(t, 0, 1);
        double Smooth(double x) { x = Math.Clamp(x, 0, 1); return x * x * (3 - 2 * x); }
        double squeeze = Smooth((t - 0.5 * (1 - v)) / 0.5);
        double slide = Smooth(t);
        double left = window.L + (button.L - window.L) * squeeze, right = window.R + (button.R - window.R) * squeeze;
        double from = window.T + v * (window.B - window.T), to = button.T + v * (button.B - button.T);
        return (left, right, from + (to - from) * slide);
    }

    /// <summary>DeckSettings.Bounce of the profile in use, set by the app. Off, every spring but the magnifier's (SpringStep) ends without passing its end.</summary>
    public static bool Bounces { get; set; } = true;

    /// <summary>A spring's way from 0 to 1 after <paramref name="seconds"/>, set as Crest's springs are, by a visual duration and a
    /// bounce (SwiftUI's spring(duration:bounce:)): with a bounce it passes 1 by about that much and comes back.</summary>
    public static double Spring(double seconds, double visual, double bounce)
    {
        if (seconds <= 0) return 0;
        if (!Bounces) bounce = 0;
        double w = 2 * Math.PI / visual, z = 1 - bounce, t = seconds;
        if (z >= 1) return 1 - Math.Exp(-w * t) * (1 + w * t);
        double wd = w * Math.Sqrt(1 - z * z);
        return 1 - Math.Exp(-z * w * t) * (Math.Cos(wd * t) + z * w / wd * Math.Sin(wd * t));
    }

    /// <summary>One frame of the same spring that keeps its speed when its target moves (Crest's icons following the pointer):
    /// <paramref name="x"/> and <paramref name="v"/> move on by <paramref name="dt"/> seconds; true once at rest on the target.</summary>
    public static bool SpringStep(ref double x, ref double v, double target, double dt, double visual, double bounce)
    {
        double w = 2 * Math.PI / visual, z = Math.Min(1, 1 - bounce);
        // Steps of at most 4 ms keep the spring steady on a slow frame.
        for (double left = Math.Min(dt, 0.1); left > 0; left -= 0.004)
        {
            double h = Math.Min(0.004, left);
            v += (-w * w * (x - target) - 2 * z * w * v) * h;
            x += v * h;
        }
        if (Math.Abs(x - target) > 0.001 || Math.Abs(v) > 0.01) return false;
        x = target; v = 0;
        return true;
    }

    /// <summary>How long a spring runs before it is put at rest: by then it is within a thousandth of its end.</summary>
    public static TimeSpan SpringTime(double visual) => TimeSpan.FromSeconds(visual * 1.5);

    /// <summary>The copy's opacity: a minimize fades to 0.6 over its last 30 %.</summary>
    public static double GenieOpacity(double t) => t <= 0.7 ? 1 : 1 - 0.4 * Math.Clamp((t - 0.7) / 0.3, 0, 1);
}
