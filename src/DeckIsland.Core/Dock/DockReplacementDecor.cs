namespace DeckIsland.Core;

public enum DockProgressState { Normal, Paused, Error, Indeterminate }

/// <summary>An app's progress as it reports it to the taskbar; <c>Value</c> from 0 to 1.</summary>
public sealed record DockProgress(DockProgressState State, double Value);

/// <summary>One window's decorations: its progress, and whether it has an overlay icon (with its text).</summary>
public sealed record DockDecor(long Window, DockProgress? Progress, bool Overlay, string Tip);

// The progress and overlay icons apps report to the taskbar through ITaskbarList3 (Step 19), as a button shows them, after Crest's
// decorModel.ts. Pure.
public static class DockReplacementDecor
{
    // ITaskbarList3's TBPFLAG.
    private const int Indeterminate = 1, Normal = 2, Error = 4, Paused = 8;

    /// <summary>How long a value reported without a state counts as running after the last report.</summary>
    public static readonly TimeSpan ValueOnlyLasts = TimeSpan.FromSeconds(5);

    /// <summary>A window's progress from its TBPFLAG state and value (0 to 65535, as ManagedShell scales it); none for TBPF_NOPROGRESS or an
    /// unknown state. Windows turns a value set without a state into normal progress, which ManagedShell leaves as TBPF_NOPROGRESS:
    /// <paramref name="valueRecent"/> says one was reported lately, so it shows as normal.</summary>
    public static DockProgress? Progress(int state, int value, bool valueRecent = false)
    {
        DockProgressState? s = state switch { Normal => DockProgressState.Normal, Paused => DockProgressState.Paused, Error => DockProgressState.Error, Indeterminate => DockProgressState.Indeterminate,
            0 when valueRecent && value > 0 => DockProgressState.Normal, _ => null };
        return s is { } known ? new DockProgress(known, Math.Clamp(value, 0, 65535) / 65535.0) : null;
    }

    /// <summary>Normal progress from a progress bar's value over its span; with no span (still counting) it is indeterminate.</summary>
    public static DockProgress FromRange(double value, double span) =>
        span > 0 ? new DockProgress(DockProgressState.Normal, Math.Clamp(value / span, 0, 1)) : new DockProgress(DockProgressState.Indeterminate, 0);

    /// <summary>What a button shows: the overlay of the window in front if it has one, else of the first that has one; the first window's progress.</summary>
    public static (DockDecor? Overlay, DockProgress? Progress) ForButton(IEnumerable<long> windows, IReadOnlyDictionary<long, DockDecor> decor, long active)
    {
        var of = windows.Select(w => decor.GetValueOrDefault(w)).OfType<DockDecor>().ToList();
        var overlay = of.FirstOrDefault(d => d.Window == active && d.Overlay) ?? of.FirstOrDefault(d => d.Overlay);
        return (overlay, of.FirstOrDefault(d => d.Progress is not null)?.Progress);
    }

    /// <summary>The progress line takes the running mark's place, unless the app asks for attention.</summary>
    public static bool LineIsProgress(bool flashing, DockProgress? progress) => progress is not null && !flashing;
}
