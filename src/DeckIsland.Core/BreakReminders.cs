namespace DeckIsland.Core;

public enum BreakKind { Eyes, Rest }

// When to remind of a break: the eyes every so many minutes in use, a longer rest every so many. Time away from the keyboard and
// mouse is a break already taken, so both counts start over. Pure: fed on a tick, it says when one is due.
public sealed class BreakReminders
{
    // Without input for this long the user is away, not reading.
    public static readonly TimeSpan Away = TimeSpan.FromMinutes(3);
    public const int DefaultEyes = 20, MinEyes = 10, MaxEyes = 60, DefaultRest = 60, MinRest = 30, MaxRest = 180;

    private TimeSpan _eyes, _rest;

    // passed: since the last tick; a sleep in between makes it long, which is time away too. held: asked only when one is due
    // (a full-screen app, a call, a recording or Do not disturb); the reminder then waits rather than being lost.
    public BreakKind? Tick(TimeSpan passed, TimeSpan idle, int eyesMinutes, int restMinutes, Func<bool> held)
    {
        if (idle >= Away || passed >= Away) { Reset(); return null; }
        if (passed > TimeSpan.Zero) { _eyes += passed; _rest += passed; }
        BreakKind? due = _rest >= TimeSpan.FromMinutes(restMinutes) ? BreakKind.Rest : _eyes >= TimeSpan.FromMinutes(eyesMinutes) ? BreakKind.Eyes : null;
        if (due is null || held()) return null;
        // A rest is one for the eyes too.
        _eyes = TimeSpan.Zero;
        if (due == BreakKind.Rest) _rest = TimeSpan.Zero;
        return due;
    }

    public void Reset() => _eyes = _rest = TimeSpan.Zero;
}
