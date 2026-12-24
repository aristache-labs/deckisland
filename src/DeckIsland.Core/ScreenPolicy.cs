namespace DeckIsland.Core;

public static class ScreenPolicy
{
    // What changed between two polls of the foreground window: the context itself, only the app behind it, or nothing.
    // The panel folds away only for a context change; an app change under the same context re-resolves the app rules
    // without touching its shape.
    public enum ForegroundChange { None, Context, App }

    // taken: the context the panel last read for itself between two polls (as it starts, or as it applies its settings), when it
    // did. A poll that finds another context reports a change even if the last poll found the same: the panel is laid out for
    // a context that no poll saw (the lock screen still up as DeckIsland starts and gone before the first poll), and with nothing
    // reported it kept that context's rule for good.
    public static ForegroundChange WhatChanged(ScreenContext context, string appName, string appPath,
        ScreenContext previousContext, string previousName, string previousPath, ScreenContext? taken = null)
        => context != previousContext || taken is { } own && own != context ? ForegroundChange.Context
         : appName != previousName || appPath != previousPath ? ForegroundChange.App
         : ForegroundChange.None;

    /// <summary>The context for how the panel opens and whether it stays open: a full-screen window that is not the foreground one still
    /// fills the panel's screen, so it counts as when it is (backgroundKind); any other context counts as it is.</summary>
    public static ScreenContext Filled(ScreenContext context, ScreenContext backgroundKind)
        => context == ScreenContext.BackgroundFullscreen && IsFullScreen(backgroundKind) ? backgroundKind : context;

    /// <summary>What one island sees on its monitor: the context, the app behind it, and the kind of a background window.</summary>
    public readonly record struct Seen(ScreenContext Context, string App, string Path, ScreenContext Kind);

    /// <summary>With the window rules the same on all monitors (DeckSettings.SameRuleOnAll), what the rules go by on each: the
    /// strongest of what its own monitor and the others show, its own on a tie. A window over one island concerns that island only.</summary>
    public static Seen Strongest(Seen own, IEnumerable<Seen> others)
    {
        static int Rank(ScreenContext context, ScreenContext kind) => context switch
        {
            ScreenContext.Exclusive => 3, ScreenContext.Borderless => 2, ScreenContext.Maximized => 1,
            ScreenContext.BackgroundFullscreen when kind != ScreenContext.BackgroundFullscreen => Rank(kind, kind),
            _ => 0
        };
        var strongest = own;
        foreach (var other in others) if (Rank(other.Context, other.Kind) > Rank(strongest.Context, strongest.Kind)) strongest = other;
        return strongest;
    }

    public static bool IsFullScreen(ScreenContext context) => context is ScreenContext.Borderless or ScreenContext.Exclusive;

    /// <summary>How the collapsed panel opens in this context: only on a click, or after the pointer has rested on it for DelayMs;
    /// Hold when that is the full-screen hold, which shows its progress. Opening on a click everywhere comes before the rest.</summary>
    public static (bool ClickOnly, int DelayMs, bool Hold) Opening(ScreenContext context, bool clickToExpand, int openDelay, FullScreenOpen fullScreen, int fullScreenHold)
    {
        if (clickToExpand) return (true, openDelay, false);
        if (!IsFullScreen(context)) return (false, openDelay, false);
        return fullScreen switch
        {
            FullScreenOpen.Click => (true, openDelay, false),
            FullScreenOpen.Hold => (false, Math.Max(openDelay, fullScreenHold), true),
            _ => (false, openDelay, false),
        };
    }

    public static ScreenContext Classify(bool exclusive, bool coversMonitor, bool hasCaption, bool maximized)
    {
        if (exclusive) return ScreenContext.Exclusive;
        if (coversMonitor && !hasCaption) return ScreenContext.Borderless;
        if (maximized) return ScreenContext.Maximized;
        return coversMonitor ? ScreenContext.Borderless : ScreenContext.Desktop;
    }

    // Whether a saved rule is about the app the context was detected for. The name is the process name and the path the
    // executable; either one saved in a rule is enough. A rule that names a path also matches by name, so it keeps
    // working when the executable's path cannot be read, for example for a process running as administrator.
    public static bool Matches(FullscreenRule? exception, string? processName, string? imagePath)
    {
        if (exception is null) return false;
        if (NormalizePath(exception.Path).Length > 0 && NormalizePath(imagePath).Length > 0 &&
            string.Equals(NormalizePath(exception.Path), NormalizePath(imagePath), StringComparison.OrdinalIgnoreCase)) return true;
        return SameName(exception.Name, processName);
    }

    // The setting list's identity: the path when one is saved, the process name otherwise. Case and slash direction do not
    // make a second entry.
    public static string Key(FullscreenRule exception)
        => NormalizePath(exception.Path) is { Length: > 0 } path
            ? "path:" + path.ToLowerInvariant()
            : "name:" + NormalizeName(exception.Name).ToLowerInvariant();

    // Process names are compared without the .exe suffix, so an entry may be saved either way.
    public static string NormalizeName(string? name)
    {
        var text = (name ?? "").Trim();
        return text.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? text[..^4].Trim() : text;
    }

    public static string NormalizePath(string? path) => (path ?? "").Trim().Replace('/', '\\');

    private static bool SameName(string? left, string? right)
    {
        var name = NormalizeName(left);
        return name.Length > 0 && string.Equals(name, NormalizeName(right), StringComparison.OrdinalIgnoreCase);
    }
}
